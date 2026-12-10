using System.ComponentModel.DataAnnotations;
using System.Data.Common;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using FluentAssertions;
using NextORM.SqlServer;

namespace NextORM.Core.Tests;

/// <summary>
/// T201 (#201) cached-path parity — unit D201-2. In this unit the file carries the
/// <b>public-surface export</b> mechanism only.
///
/// <para>
/// It reflects over the compiler-emitted metadata of the NextORM assemblies this test project
/// references and writes a canonical, order-stable JSON inventory to the path selected by the
/// <c>T201_API_EXPORT_PATH</c> environment variable (repository-relative default
/// <c>artifacts/pdca/T201/rv1/api/baseline.json</c>). DO captures the <i>baseline</i> export before
/// any production edit and the <i>candidate</i> export after them; the diff of the two inventories
/// is the R201-API evidence (<c>api/baseline.json</c>, <c>api/candidate.json</c>, <c>api/diff.json</c>).
/// </para>
/// <para>
/// D201-2 asserts nothing about a candidate inventory: no production source was edited, so
/// <c>baseline == candidate</c> is trivially true and is not claimed here (plan §D201-2 negative:
/// "no assertion yet that candidate API is equal").
/// </para>
/// <para>
/// The exported document also carries <c>sha256</c>, the digest of its own canonical (compact) form
/// computed before the digest field is appended. The evidence wrapper owns the surrounding
/// <c>capture</c> block (tree identity, command, wall time) and records the file hash of the artifact.
/// </para>
/// </summary>
[Collection("Query cache controls")] // clears the process-wide plan store; see Caching/QueryCacheControlsTests
public sealed class CachedPreparationRecipeTests
{
    private const string ExportPathEnv = "T201_API_EXPORT_PATH";
    private const string ExportLabelEnv = "T201_API_EXPORT_LABEL";
    private const string DefaultExportRelative = "artifacts/pdca/T201/rv1/api/baseline.json";

    /// <summary>Simple names of the NextORM assemblies this test project has a compile reference to.</summary>
    private static readonly string[] NextormAssemblies =
    [
        "nextorm.core",
        "nextorm.postgres",
        "nextorm.sqlserver",
        "nextorm.clickhouse",
    ];

    private static readonly JsonSerializerOptions CanonicalOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private const BindingFlags DeclaredMembers =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "nextorm.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? Directory.GetCurrentDirectory();
    }

    private static string ExportPath()
    {
        var configured = Environment.GetEnvironmentVariable(ExportPathEnv);
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var value = configured!;
            return Path.IsPathRooted(value) ? value : Path.Combine(RepoRoot(), value);
        }

        var preferred = Path.Combine(RepoRoot(), DefaultExportRelative);
        // A captured export (written by the evidence wrapper and carrying the tree identity of the
        // pre-production tree) must never be clobbered by a bare `dotnet test` run of this file: the
        // wrapper's `--stage api` would then re-capture it *after* production edits and silently
        // replace the baseline.  Fall back to a side artefact instead.
        if (File.Exists(preferred)
            && File.ReadAllText(preferred).Contains("\"capture\"", StringComparison.Ordinal))
        {
            return Path.Combine(
                Path.GetDirectoryName(preferred)!, "baseline-unconfigured-run.json");
        }
        return preferred;
    }

    private static string ExportLabel()
    {
        var configured = Environment.GetEnvironmentVariable(ExportLabelEnv);
        return string.IsNullOrWhiteSpace(configured) ? "baseline" : configured!;
    }

    // -------------------------------------------------------------------------------------------
    // Inventory construction (compiler metadata, deterministic formatting)
    // -------------------------------------------------------------------------------------------

    private static string FormatType(Type type)
    {
        if (type.IsByRef)
            return FormatType(type.GetElementType()!) + "&";
        if (type.IsPointer)
            return FormatType(type.GetElementType()!) + "*";
        if (type.IsArray)
            return FormatType(type.GetElementType()!) + "[" + new string(',', type.GetArrayRank() - 1) + "]";
        if (type.IsGenericParameter)
            return type.Name;
        if (type.IsGenericType)
        {
            var definition = type.GetGenericTypeDefinition();
            var name = (definition.FullName ?? definition.Name).Split('`')[0];
            var arguments = string.Join(", ", type.GetGenericArguments().Select(FormatType));
            return name + "<" + arguments + ">";
        }
        return type.FullName ?? type.Name;
    }

    private static string? Visibility(MethodBase method) => method switch
    {
        { IsPublic: true } => "public",
        { IsFamily: true } => "protected",
        { IsFamilyOrAssembly: true } => "protected internal",
        _ => null,
    };

    private static string? Visibility(FieldInfo field) => field switch
    {
        { IsPublic: true } => "public",
        { IsFamily: true } => "protected",
        { IsFamilyOrAssembly: true } => "protected internal",
        _ => null,
    };

    private static string FormatParameter(ParameterInfo parameter)
    {
        var type = parameter.ParameterType;
        var byRef = type.IsByRef;
        var core = byRef ? type.GetElementType()! : type;
        var modifier = parameter.IsOut ? "out " : byRef ? "ref " : "";
        var optional = parameter.HasDefaultValue ? " = default" : "";
        return modifier + FormatType(core) + " " + (parameter.Name ?? "arg") + optional;
    }

    private static string FormatMethod(MethodInfo method)
    {
        var modifiers = new StringBuilder();
        if (method.IsStatic)
            modifiers.Append("static ");
        if (method.IsAbstract)
            modifiers.Append("abstract ");
        else if (method.IsVirtual && !method.IsFinal)
            modifiers.Append("virtual ");
        var generic = method.IsGenericMethodDefinition
            ? "<" + string.Join(", ", method.GetGenericArguments().Select(argument => argument.Name)) + ">"
            : "";
        var parameters = string.Join(", ", method.GetParameters().Select(FormatParameter));
        return $"{Visibility(method)} method {modifiers}{FormatType(method.ReturnType)} {method.Name}{generic}({parameters})";
    }

    private static ApiType BuildTypeInventory(Type type)
    {
        var members = new SortedSet<string>(StringComparer.Ordinal);
        var accessors = new HashSet<MethodInfo>();

        foreach (var property in type.GetProperties(DeclaredMembers))
        {
            var getter = property.GetMethod;
            var setter = property.SetMethod;
            if (getter is not null)
                accessors.Add(getter);
            if (setter is not null)
                accessors.Add(setter);
            if (getter is null || Visibility(getter) is null)
                continue;
            var access = getter.IsPublic ? "get;" : "";
            if (setter is not null && setter.IsPublic)
                access += " set;";
            var indexParameters = property.GetIndexParameters();
            var name = indexParameters.Length == 0
                ? property.Name
                : "this[" + string.Join(", ", indexParameters.Select(parameter => FormatType(parameter.ParameterType))) + "]";
            members.Add($"property {name} : {FormatType(property.PropertyType)} {{ {access.Trim()} }}");
        }

        foreach (var eventInfo in type.GetEvents(DeclaredMembers))
        {
            var adder = eventInfo.AddMethod;
            var remover = eventInfo.RemoveMethod;
            if (adder is not null)
                accessors.Add(adder);
            if (remover is not null)
                accessors.Add(remover);
            if (adder is null || Visibility(adder) is null || eventInfo.EventHandlerType is null)
                continue;
            members.Add($"event {FormatType(eventInfo.EventHandlerType)} {eventInfo.Name}");
        }

        foreach (var field in type.GetFields(DeclaredMembers))
        {
            if (Visibility(field) is null)
                continue;
            var modifiers = field.IsLiteral ? "const " : field.IsInitOnly ? "readonly " : field.IsStatic ? "static " : "";
            members.Add($"field {modifiers}{FormatType(field.FieldType)} {field.Name}");
        }

        foreach (var constructor in type.GetConstructors(DeclaredMembers))
        {
            if (Visibility(constructor) is null)
                continue;
            var parameters = string.Join(", ", constructor.GetParameters().Select(FormatParameter));
            members.Add($"{Visibility(constructor)} ctor({parameters})");
        }

        foreach (var method in type.GetMethods(DeclaredMembers))
        {
            if (accessors.Contains(method) || Visibility(method) is null)
                continue;
            members.Add(FormatMethod(method));
        }

        var typeKind = type.IsEnum
            ? "enum"
            : type.IsValueType
                ? "struct"
                : type.IsInterface
                    ? "interface"
                    : typeof(Delegate).IsAssignableFrom(type)
                        ? "delegate"
                        : "class";
        var typeModifiers = new List<string> { "public" };
        if (type.IsAbstract && type.IsSealed)
            typeModifiers.Add("static");
        else
        {
            if (type.IsAbstract)
                typeModifiers.Add("abstract");
            if (type.IsSealed)
                typeModifiers.Add("sealed");
            if (type.IsValueType)
                typeModifiers.Add("readonly-if-annotated");
        }

        return new ApiType(
            type.FullName ?? type.Name,
            typeKind,
            string.Join(" ", typeModifiers),
            type.BaseType is null ? null : FormatType(type.BaseType),
            type.GetInterfaces().Select(FormatType).OrderBy(name => name, StringComparer.Ordinal).ToArray(),
            members.ToArray());
    }

    private static ApiAssembly BuildAssemblyInventory(string simpleName)
    {
        // Presence is decided by the emitted artifact next to the test assembly, so an assembly that
        // this project does not reference is recorded as absent instead of failing the export.
        var artifact = Path.Combine(AppContext.BaseDirectory, simpleName + ".dll");
        if (!File.Exists(artifact))
            return new ApiAssembly(simpleName, null, false, 0, []);

        var assembly = Assembly.Load(new AssemblyName(simpleName));
        var types = assembly.GetExportedTypes()
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
            .Select(BuildTypeInventory)
            .ToArray();
        return new ApiAssembly(
            assembly.GetName().Name ?? simpleName,
            assembly.GetName().Version?.ToString() ?? "unknown",
            true,
            types.Length,
            types);
    }

    private static ApiInventory BuildInventory() => new(
        "T201",
        "compiler-metadata-public-surface",
        ExportLabel(),
        NextormAssemblies,
        NextormAssemblies.Select(BuildAssemblyInventory).ToArray());

    /// <summary>Canonical (compact) inventory JSON plus the sha256 digest of exactly that text.</summary>
    private static (string Canonical, string Digest) CanonicalInventory()
    {
        var canonical = JsonSerializer.Serialize(BuildInventory(), CanonicalOptions);
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
        return (canonical, digest);
    }

    /// <summary>The exported document: canonical inventory plus the trailing <c>sha256</c> field.</summary>
    private static string ExportJson()
    {
        var (canonical, digest) = CanonicalInventory();
        using var document = JsonDocument.Parse(canonical);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            foreach (var property in document.RootElement.EnumerateObject())
                property.WriteTo(writer);
            writer.WriteString("sha256", digest);
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // -------------------------------------------------------------------------------------------
    // Facts
    // -------------------------------------------------------------------------------------------

    [Fact]
    public void Public_surface_inventory_is_deterministic()
    {
        var (first, firstDigest) = CanonicalInventory();
        var (second, secondDigest) = CanonicalInventory();

        firstDigest.Should().Be(secondDigest);
        second.Should().Be(first);
    }

    [Fact]
    public void Public_surface_inventory_is_exported_and_nonempty()
    {
        var path = ExportPath();
        var text = ExportJson();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text + Environment.NewLine, new UTF8Encoding(false));

        File.Exists(path).Should().BeTrue();
        File.ReadAllText(path).Should().Be(text + Environment.NewLine);

        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        root.GetProperty("task").GetString().Should().Be("T201");
        root.GetProperty("kind").GetString().Should().Be("compiler-metadata-public-surface");
        root.GetProperty("label").GetString().Should().Be(ExportLabel());
        root.GetProperty("sha256").GetString().Should().HaveLength(64);

        var presentTypes = 0;
        foreach (var assembly in root.GetProperty("assemblies").EnumerateArray())
        {
            if (!assembly.GetProperty("present").GetBoolean())
                continue;
            assembly.GetProperty("public_types").EnumerateArray().Should().NotBeEmpty();
            presentTypes += assembly.GetProperty("public_type_count").GetInt32();
        }

        presentTypes.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Public_surface_inventory_covers_the_referenced_nextorm_assemblies()
    {
        var (canonical, _) = CanonicalInventory();
        using var document = JsonDocument.Parse(canonical);
        var names = document.RootElement.GetProperty("assemblies")
            .EnumerateArray()
            .ToDictionary(
                assembly => assembly.GetProperty("name").GetString()!,
                assembly => assembly.GetProperty("present").GetBoolean());

        foreach (var expected in NextormAssemblies)
        {
            names.Should().ContainKey(expected);
            names[expected].Should().BeTrue($"the test project compiles against {expected}");
        }
    }

    // -------------------------------------------------------------------------------------------
    // T201 D201-3 — specialized top-level preparation reuse (differential + cache-lifetime cases)
    // -------------------------------------------------------------------------------------------

    private const string SqlServerPlaceholder =
        "Server=localhost,1433;Database=nextorm;User Id=sa;Password=nextorm!Passw0rd;TrustServerCertificate=True";

    private static SqlServerDataContext CreateSqlServerContext()
        => new(SqlServerPlaceholder, new DataContextBuilder());

    /// <summary>Builds a placeholder-connection context. No connection is ever opened.</summary>
    private static string PrepareSql<T>(IDataContext ctx, QueryCommand<T> command, bool storeInCache = true)
        => BoundQueryInvocation<T>.GetPlan(ctx.GetPreparedQueryCommand(command, false, storeInCache, CancellationToken.None))!
            .DbCommand.CommandText.Replace("\r\n", "\n");

    private static DbPreparedQueryCommand<T> PrepareCommand<T>(IDataContext ctx, QueryCommand<T> command, bool storeInCache = true)
        => BoundQueryInvocation<T>.GetPlan(ctx.GetPreparedQueryCommand(command, false, storeInCache, CancellationToken.None))!;

    private static void ResetRecipeCache()
    {
        QueryPlanStore.Clear();
        QueryPlanner.ResetCounters();
    }

    // --- shape builders (runtime-equivalent forms of the five approved Category B arms) -------------

    private static QueryCommand<int> SimpleShape(IDataContext ctx)
        => ctx.From<SimpleEntity>().Where(x => x.Id > 10).Select(x => x.Id);

    /// <summary>B_Cte arm shape: a CTE read by name joined to an entity.</summary>
    private static QueryCommand<int> CteShape(IDataContext ctx)
    {
        var recent = ctx.From<SimpleEntity>().Where(c => c.Id > 1).Select(c => new { c.Id });
        return ctx.With("recent", recent)
            .From("recent")
            .Join(ctx.From<SimpleEntity>(), (r, s) => r["id"].AsInt == s.Id)
            .Select(p => p.Item1["id"].AsInt);
    }

    /// <summary>B_RecursiveCte arm shape: a recursive CTE over anchor UNION ALL step.</summary>
    private static QueryCommand<int> RecursiveCteShape(IDataContext ctx)
    {
        var anchor = ctx.From<SimpleEntity>().Where(s => s.Id == 1).Select(s => s.Id);
        var step = ctx.From("nums").Where(t => t["n"].AsInt < 5).Select(t => t["n"].AsInt + 1);
        return ctx.WithRecursive("nums", anchor.UnionAll(step)).From("nums").Select(t => t["n"].AsInt);
    }

    private static QueryCommand<int> SetOperationShape(IDataContext ctx, bool except)
    {
        var left = ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => x.Id);
        var right = ctx.From<SimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id);
        return except ? left.Except(right) : left.Intersect(right);
    }

    private static QueryCommand<int> DistinctShape(IDataContext ctx)
        => ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => x.Id).Distinct();

    /// <summary>
    /// The fingerprint must hash the RAW sort key. A fresh command's <c>Sorting.PreparedExpression</c>
    /// is still null, so hashing the prepared form would put two different <c>ORDER BY</c> members into
    /// one bucket and let an invalid member match a valid plan.
    /// </summary>
    [Fact]
    public void Fingerprint_DistinguishesDifferentOrderByMembers()
    {
        using var ctx = CreateSqlServerContext();
        _ = ctx.From<SortProbeEntity>();

        var byIdCommand = ctx.From<SortProbeEntity>().Select(x => new { x.Id }).OrderBy(x => x.Id);
        var byNameCommand = ctx.From<SortProbeEntity>().Select(x => new { Name = x.Name }).OrderBy(x => x.Name);
        var byId = QueryCommand.CaptureRawShape(byIdCommand);
        var byName = QueryCommand.CaptureRawShape(byNameCommand);

        byId.Should().NotBeNull();
        byName.Should().NotBeNull();
        byId!.Fingerprint.Should().NotBe(byName!.Fingerprint,
            "two different ORDER BY members are two different raw graphs");
        byId.Matches(byName, byIdCommand).Should().BeFalse(
            "the token stream itself must distinguish the two ORDER BY members");
    }

    [Fact]
    public void LegacyFingerprint_DescriptorDerived_ShouldMatchTheCommandWalk()
    {
        using var ctx = CreateSqlServerContext();

        LegacyFingerprintMatches(SimpleShape(ctx));
        LegacyFingerprintMatches(SortedPageShape(ctx));
        LegacyFingerprintMatches(DistinctShape(ctx));
        LegacyFingerprintMatches(SetOperationShape(ctx, except: true));
        LegacyFingerprintMatches(CteShape(ctx));
        LegacyFingerprintMatches(RecursiveCteShape(ctx));
        LegacyFingerprintMatches(ctx.From<SortProbeEntity>().Select(x => new { x.Id }).OrderBy(x => x.Id));
    }

    private static void LegacyFingerprintMatches(QueryCommand command)
    {
        var shape = QueryCommand.CaptureRawShape(command);
        shape.Should().NotBeNull("the arm must be an eligible raw graph");
        var walked = QueryCommand.ComputeRawFingerprint(command);
        walked.Should().NotBeNull("the command-walk fingerprint must describe the same graph");
        shape!.ComputeLegacyFingerprint(command).Should().Be(walked!.Value,
            "the descriptor-derived legacy fingerprint and the command walk must partition the same bucket");
    }

    /// <summary>
    /// Phase-2b differential: the canonical token stream must agree with the original comparer-based
    /// <c>Matches</c> on every representative shape, both equal and unequal. The old path stays as the
    /// oracle until the stream has proven equivalent.
    /// </summary>
    [Fact]
    public void Tokens_ShouldAgreeWithTheLegacyComparerOnTheCorpus()
    {
        using var ctx = CreateSqlServerContext();

        AssertSameRawVerdict(ctx, SimpleShape(ctx), SimpleShape(ctx));
        AssertSameRawVerdict(ctx, SimpleShape(ctx), SortedPageShape(ctx));
        AssertSameRawVerdict(ctx, SortedPageShape(ctx), SortedPageShape(ctx));
        AssertSameRawVerdict(ctx, SimpleShape(ctx), DistinctShape(ctx));
        AssertSameRawVerdict(ctx, DistinctShape(ctx), DistinctShape(ctx));
        AssertSameRawVerdict(ctx, SetOperationShape(ctx, except: true), SetOperationShape(ctx, except: true));
        AssertSameRawVerdict(ctx, SetOperationShape(ctx, except: true), SetOperationShape(ctx, except: false));
        AssertSameRawVerdict(ctx, CteShape(ctx), CteShape(ctx));
        AssertSameRawVerdict(ctx, CteShape(ctx), RecursiveCteShape(ctx));

        AssertSameRawVerdict(ctx, SimpleShape(ctx), SimpleShape(ctx).WithCommandTimeout(42));
        AssertSameRawVerdict(ctx, SimpleShape(ctx), SimpleShape(ctx).WithQuotedIdentifiers());
        AssertSameRawVerdict(ctx, SimpleShape(ctx), SimpleShape(ctx).WithKeywordCase(KeywordCase.Lower));
        AssertSameRawVerdict(ctx, SimpleShape(ctx), SimpleShape(ctx).WithNamingConvention(new SnakeCaseNamingConvention()));
        AssertSameRawVerdict(ctx,
            ctx.From<SimpleEntity>().Where(x => x.Id > 10).Select(x => x.Id),
            ctx.From<SimpleEntity>().Where(x => x.Id > 11).Select(x => x.Id));

        AssertSameRawVerdict(ctx,
            ctx.From<SortProbeEntity>().Select(x => new { x.Id }).OrderBy(x => x.Id),
            ctx.From<SortProbeEntity>().Select(x => new { x.Id }).OrderByDescending(x => x.Id));
        AssertSameRawVerdict(ctx,
            ctx.From<SortProbeEntity>().Select(x => new { x.Id }).OrderBy(x => x.Id),
            ctx.From<SortProbeEntity>().Select(x => new { Name = x.Name }).OrderBy(x => x.Name));

        // The same closure instance is one raw key; a fresh display class (one per call) is another.
        var threshold = 5;
        QueryCommand<int> SameClosure() => ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);
        AssertSameRawVerdict(ctx, SameClosure(), SameClosure());
        AssertSameRawVerdict(ctx, CapturedShape(ctx, 5), CapturedShape(ctx, 5));

        AssertSameRawVerdict(ctx,
            ctx.From<SimpleEntity>().Join(ctx.From<SortProbeEntity>(), (a, b) => a.Id == b.Id).Select(p => p.Item1.Id),
            ctx.From<SimpleEntity>().LeftJoin(ctx.From<SortProbeEntity>(), (a, b) => a.Id == b.Id).Select(p => p.Item1.Id));
    }

    private static QueryCommand<int> CapturedShape(IDataContext ctx, int threshold)
        => ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);

    [Fact]
    public void ProbeShape_ShouldStreamAgainstTheStoredStreamWithoutMaterializingTokens()
    {
        using var ctx = CreateSqlServerContext();

        AssertProbeMatchesStored(SimpleShape(ctx), SimpleShape(ctx));
        AssertProbeMatchesStored(SortedPageShape(ctx), SortedPageShape(ctx));
        AssertProbeMatchesStored(DistinctShape(ctx), DistinctShape(ctx));
        AssertProbeMatchesStored(SetOperationShape(ctx, except: true), SetOperationShape(ctx, except: true));
        AssertProbeMatchesStored(CteShape(ctx), CteShape(ctx));
        AssertProbeMatchesStored(RecursiveCteShape(ctx), RecursiveCteShape(ctx));

        var stored = QueryCommand.CaptureRawShape(SimpleShape(ctx));
        stored.Should().NotBeNull();
        var differentCommand = ctx.From<SimpleEntity>().Where(x => x.Id > 11).Select(x => x.Id);
        var different = QueryCommand.CaptureRawShapeForProbe(differentCommand);
        different.Should().NotBeNull();
        different!.Tokens.Should().BeNull();
        different.Matches(stored!, differentCommand).Should().BeFalse(
            "a different literal streams a different token");
    }

    private static void AssertProbeMatchesStored(QueryCommand storedCommand, QueryCommand probeCommand)
    {
        var stored = QueryCommand.CaptureRawShape(storedCommand);
        stored.Should().NotBeNull("the publish form materialises the stream");
        stored!.Tokens.Should().NotBeNull();

        var probe = QueryCommand.CaptureRawShapeForProbe(probeCommand);
        probe.Should().NotBeNull("the probe form only hashes the stream");
        probe!.Tokens.Should().BeNull("a warm hit must not allocate a token array");
        probe.Fingerprint.Should().Be(stored.Fingerprint, "both forms hash the same canonical stream");
        probe.Matches(stored, probeCommand).Should().BeTrue(
            "the streamed fresh graph must match the stored stream, nested CTE/union included");
    }

    private static void AssertSameRawVerdict(IDataContext ctx, QueryCommand leftCommand, QueryCommand rightCommand)
    {
        var left = QueryCommand.CaptureRawShape(leftCommand);
        var right = QueryCommand.CaptureRawShape(rightCommand);
        left.Should().NotBeNull("the left arm must be an eligible raw graph");
        right.Should().NotBeNull("the right arm must be an eligible raw graph");

        var legacy = left!.MatchesLegacy(right!, leftCommand);
        left.Matches(right!, leftCommand).Should().Be(legacy,
            "the canonical token stream must make the same decision as the legacy comparer");
    }

    [Fact]
    public void Fingerprint_FilterValueList_IsIneligibleForRawRecipe()
    {
        using var ctx = CreateSqlServerContext();
        _ = ctx.From<SimpleEntity>();

        QueryCommand.ComputeRawFingerprint(
                ctx.From<SimpleEntity>().Where(x => new int[] { 1, 3, 10 }.Contains(x.Id)).Select(x => x.Id))
            .Should().BeNull("a filter value list can never be published by the raw-recipe gate");

        var values = new int[] { 1, 3, 10 };
        QueryCommand.ComputeRawFingerprint(
                ctx.From<SimpleEntity>().Where(x => values.Contains(x.Id)).Select(x => x.Id))
            .Should().BeNull("a captured filter list can never be published by the raw-recipe gate");

        QueryCommand.ComputeRawFingerprint(ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => x.Id))
            .Should().NotBeNull("a non-value-list filter remains eligible");

        QueryCommand.ComputeRawFingerprint(ctx.From<SortProbeEntity>().Where(x => x.Name!.Contains("df")).Select(x => x.Id))
            .Should().NotBeNull("a scalar string Contains is not a value-list membership");

        QueryCommand.ComputeRawFingerprint(
                ctx.From<SimpleEntity>().Select(x => new { Has = new int[] { 1, 3 }.Contains(x.Id) }))
            .Should().NotBeNull("an inline scalar list in the projection is keyed and remains publishable");
    }

    /// <summary>Probe entity with two sortable columns (the shared test entity has only <c>Id</c>).</summary>
    private sealed class SortProbeEntity
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    /// <summary>The T7 paging arm shape: projection + ORDER BY + OFFSET/LIMIT.</summary>
    private static QueryCommand<int> SortedPageShape(IDataContext ctx)
        => ctx.From<SimpleEntity>()
            .Select(x => x.Id)
            .OrderBy(x => x)
            .Offset(10)
            .Limit(5);

    // --- 1. RawDescriptorDifferential ----------------------------------------------------------------

    [Fact]
    public void Recipe_BareEntitySelect_IsNotProbed()
    {
        using var ctx = CreateSqlServerContext();

        // A bare projection has no preparation work worth a raw descriptor: probing it would allocate
        // the shape on every fresh-command execution (the Iteration-list regression) and reuse less
        // preparation than the descriptor costs.
        QueryCommand.CaptureRawShape(ctx.From<SimpleEntity>().ToCommand()).Should().BeNull(
            "a bare entity select has no non-trivial preparation to reuse");

        // A condition keeps the recipe: the descriptor can skip real preparation work.
        QueryCommand.CaptureRawShape(SimpleShape(ctx)).Should().NotBeNull();

        // Paging is a real clause, so the shape is not trivial.
        QueryCommand.CaptureRawShape(ctx.From<SimpleEntity>().Page(10, 0).ToCommand()).Should().NotBeNull();
    }

    [Fact]
    public void Recipe_RawDescriptor_DistinguishesTheSevenSettingsAndRawClauses()
    {
        using var ctx = CreateSqlServerContext();

        var baseline = QueryCommand.CaptureRawShape(SimpleShape(ctx));
        baseline.Should().NotBeNull();

        QueryCommand.CaptureRawShape(SimpleShape(ctx))!.Matches(baseline!, SimpleShape(ctx)).Should().BeTrue();

        // Each of the seven raw settings whose Resolved* counterpart an apply overwrites must be part
        // of the descriptor; the post-apply key check cannot see them.
        QueryCommand.CaptureRawShape(SimpleShape(ctx).WithCommandTimeout(42))!
            .Matches(baseline!, SimpleShape(ctx)).Should().BeFalse();
        QueryCommand.CaptureRawShape(SimpleShape(ctx).WithQuotedIdentifiers())!
            .Matches(baseline!, SimpleShape(ctx)).Should().BeFalse();
        QueryCommand.CaptureRawShape(SimpleShape(ctx).WithKeywordCase(KeywordCase.Lower))!
            .Matches(baseline!, SimpleShape(ctx)).Should().BeFalse();
        QueryCommand.CaptureRawShape(SimpleShape(ctx).WithNamingConvention(new SnakeCaseNamingConvention()))!
            .Matches(baseline!, SimpleShape(ctx)).Should().BeFalse();

        // SQL-affecting raw clauses: a different literal is a different raw graph.
        QueryCommand.CaptureRawShape(ctx.From<SimpleEntity>().Where(x => x.Id > 11).Select(x => x.Id))!
            .Matches(baseline!, SimpleShape(ctx)).Should().BeFalse();
        QueryCommand.CaptureRawShape(DistinctShape(ctx))!
            .Matches(baseline!, SimpleShape(ctx)).Should().BeFalse();
    }

    /// <summary>
    /// The negative case for <see cref="QueryPlanEqualityComparer"/>: it compares only the prepared
    /// projection/condition/grouping forms, so prepared-form equality can never substitute for raw
    /// verification. Here the raw descriptor decides, and the recipe must not reuse across a raw
    /// difference even though the two commands differ only in a raw lambda.
    /// </summary>
    [Fact]
    public void Recipe_PreparedFormEqualityCannotMaskARawDifference()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var first = PrepareSql(ctx, SimpleShape(ctx));
        QueryPlanner.RecipePublishes.Should().Be(1);
        QueryPlanner.RecipeReuses.Should().Be(0);

        // Same prepared shape (same projection/columns), different raw predicate: no hit, and the SQL differs.
        var other = ctx.From<SimpleEntity>().Where(x => x.Id > 11).Select(x => x.Id);
        var second = PrepareSql(ctx, other);

        QueryPlanner.RecipeReuses.Should().Be(0);
        second.Should().NotBe(first);
        second.Should().Contain("11");
    }

    [Fact]
    public void Recipe_MissThenHit_ReusesPreparationForAnEquivalentFreshCommand()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var first = PrepareSql(ctx, SimpleShape(ctx));
        QueryPlanner.RecipePublishes.Should().Be(1);
        QueryPlanner.RecipeReuses.Should().Be(0);

        var probeShape = SimpleShape(ctx);
        var storedShape = QueryCommand.CaptureRawShape(SimpleShape(ctx));
        var probedShape = QueryCommand.CaptureRawShape(probeShape);
        probedShape!.Fingerprint.Should().Be(storedShape!.Fingerprint);
        probedShape.Matches(storedShape, probeShape).Should().BeTrue();

        var second = PrepareSql(ctx, SimpleShape(ctx));
        QueryPlanner.RecipeApplyMismatches.Should().Be(0);
        QueryPlanner.RecipeReuses.Should().Be(1);
        second.Should().Be(first);
    }

    /// <summary>
    /// A sorted query must reuse its raw recipe like an unsorted one. Preparation fills
    /// <c>Sorting.PreparedExpression</c> in place, and that field is part of the normalized plan key, so
    /// a staged apply that left the fresh command's raw sort keys in place would produce a key that
    /// differs from the stored one and reject the candidate on every call.
    /// </summary>
    [Fact]
    public void Recipe_SortedPageShape_ReusesInsteadOfRejectingTheStagedKey()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var first = PrepareSql(ctx, SortedPageShape(ctx));
        QueryPlanner.RecipePublishes.Should().Be(1);

        var second = PrepareSql(ctx, SortedPageShape(ctx));

        QueryPlanner.RecipeReuses.Should().Be(1);
        QueryPlanner.RecipeApplyMismatches.Should().Be(0,
            "the staged apply must adopt the prepared sort keys, or the reconciled key can never match");
        second.Should().Be(first);
        second.Should().ContainEquivalentOf("order by").And.ContainEquivalentOf("offset 10");
    }

    /// <summary>
    /// Two same-shaped commands over DIFFERENT named raw sources must never share a plan through the
    /// raw index: the source identity is part of the descriptor and the source binding/table must be
    /// compared explicitly, not inferred from the (overwritten) prepared state.
    /// </summary>
    [Fact]
    public void Recipe_DifferentNamedSourcesAreDistinguished()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var a1 = PrepareSql(ctx, ctx.From("t201_recipe_a").Select(x => x["id"].AsInt));
        QueryPlanner.RecipePublishes.Should().Be(1);

        var b1 = PrepareSql(ctx, ctx.From("t201_recipe_b").Select(x => x["id"].AsInt));
        QueryPlanner.RecipeReuses.Should().Be(0, "a different named source is a different raw graph");
        b1.Should().NotBe(a1);
        b1.Should().Contain("t201_recipe_b");
        a1.Should().Contain("t201_recipe_a");

        // ...and the same source still reuses.
        PrepareSql(ctx, ctx.From("t201_recipe_a").Select(x => x["id"].AsInt));
        QueryPlanner.RecipeReuses.Should().Be(1);
    }

    // --- 2. CurrentGraphBinding ----------------------------------------------------------------------

    [Fact]
    public void Recipe_WholeGraphCte_ReusesAndMatchesOrdinaryPreparation()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var first = PrepareSql(ctx, CteShape(ctx));
        QueryPlanner.RecipePublishes.Should().Be(1);

        var second = PrepareSql(ctx, CteShape(ctx));
        QueryPlanner.RecipeReuses.Should().Be(1);
        second.Should().Be(first);
        second.Should().Contain("recent");
        second.Should().StartWith("with");

        // Differential against ordinary preparation of the same shape (no cache).
        using var fresh = CreateSqlServerContext();
        var ordinary = PrepareSql(fresh, CteShape(fresh), storeInCache: false);
        ordinary.Should().Be(second);
    }

    [Fact]
    public void Recipe_RecursiveCte_ReusesAndMatchesOrdinaryPreparation()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var first = PrepareSql(ctx, RecursiveCteShape(ctx));
        QueryPlanner.RecipePublishes.Should().Be(1);

        var second = PrepareSql(ctx, RecursiveCteShape(ctx));
        QueryPlanner.RecipeReuses.Should().Be(1);
        second.Should().Be(first);
        first.Should().Contain("nums");
    }

    [Fact]
    public void Recipe_SetOperationKindIsPartOfTheRawGraph()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var except = PrepareSql(ctx, SetOperationShape(ctx, except: true));
        QueryPlanner.RecipePublishes.Should().Be(1);

        // Same operands, same order, different set-operation kind: no reuse, different SQL.
        var intersect = PrepareSql(ctx, SetOperationShape(ctx, except: false));
        QueryPlanner.RecipeReuses.Should().Be(0);
        intersect.Should().NotBe(except);

        // Operand order matters too.
        var reversed = PrepareSql(ctx, ReverseSetOperation(ctx));
        QueryPlanner.RecipeReuses.Should().Be(0);
        reversed.Should().NotBe(except);
    }

    private static QueryCommand<int> ReverseSetOperation(IDataContext ctx)
    {
        var left = ctx.From<SimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id);
        var right = ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => x.Id);
        return left.Except(right);
    }

    [Fact]
    public void Recipe_SubquerySourceAndForeignNestedCommandsFallBackWithoutEffects()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var inner = ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => new { x.Id });
        var fromSubquery = ctx.From(inner).Select(t => t.Id);

        var sql = PrepareSql(ctx, fromSubquery);
        sql.Should().NotBeNullOrWhiteSpace();
        QueryCommand.CaptureRawShape(fromSubquery).Should().BeNull("a derived-table source has no provable raw identity");
        QueryPlanner.RecipePublishes.Should().Be(0);
        QueryPlanner.RecipeReuses.Should().Be(0);
    }

    // --- 3. FreshClosureValues -----------------------------------------------------------------------

    [Fact]
    public void Recipe_ChangedClosureValuesAreFresh_NoStaleCapture()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var threshold = 10;
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id), false, true, CancellationToken.None);
        first.Values.Should().Equal([10]);

        // P5a policy: a closure-bearing graph is a provable raw identity — the shape carries the closure
        // instances, so a hit is possible only for those very instances and the captured members are read
        // live. This test still protects FRESHNESS: the reused statement must carry the new value.
        QueryPlanner.RecipePublishes.Should().Be(1);
        QueryPlanner.RecipeReuses.Should().Be(0);
        QueryCommand.CaptureRawShape(ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id))
            .Should().NotBeNull("the closure identity is a provable raw identity");

        threshold = 99;
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id), false, true, CancellationToken.None);
        QueryPlanner.RecipeReuses.Should().Be(1, "the same closure instance reuses the published recipe");
        second.Plan.Should().BeSameAs(first.Plan, "the raw hit serves the published plan");
        second.Values.Should().Equal([99], "the hit must bind the fresh capture");
    }

    /// <summary>
    /// Safety boundary of the P5a policy: a plan is published with a captured closure only when every
    /// refreshed parameter is a captured member (<c>Parameter.CapturedKey</c>), because only those can be
    /// rebound by reading the same closure instance on a hit. A client-evaluated method call is folded
    /// into one parameter with no captured key and is re-evaluated on every render, so the plan must stay
    /// out of the raw store even though the shape carries the closure identity of its argument.
    /// </summary>
    [Fact]
    public void Recipe_RefreshParameterWithoutCapturedKey_IsNotPublished()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var offset = 5;
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            ctx.From<SimpleEntity>().Where(x => x.Id > ThresholdPlus(offset)).Select(x => x.Id), false, true, CancellationToken.None);
        first.Values.Should().Equal([6]);
        QueryCommand.CaptureRawShape(ctx.From<SimpleEntity>().Where(x => x.Id > ThresholdPlus(offset)).Select(x => x.Id))
            .Should().NotBeNull("the closure identity alone is a provable raw identity");
        QueryPlanner.RecipePublishes.Should().Be(
            0, "a refresh parameter with no captured key cannot be rebound by identity");

        offset = 50;
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            ctx.From<SimpleEntity>().Where(x => x.Id > ThresholdPlus(offset)).Select(x => x.Id), false, true, CancellationToken.None);
        second.Values.Should().Equal([51]);
        QueryPlanner.RecipeReuses.Should().Be(0);
    }

    /// <summary>A client-evaluated call: folded into one parameter with no captured key.</summary>
    private static int ThresholdPlus(int offset) => offset + 1;

    // --- 4. lifetime: Clear and thread hops -----------------------------------------------------------

    [Fact]
    public void Recipe_ClearDropsTheRawIndex()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var first = PrepareSql(ctx, SimpleShape(ctx));
        QueryPlanner.RecipePublishes.Should().Be(1);
        PrepareSql(ctx, SimpleShape(ctx));
        QueryPlanner.RecipeReuses.Should().Be(1, "the second equivalent command reuses");

        // Clear must drop both dictionaries under the one generation transition: no usable alias remains.
        QueryPlanStore.Clear();
        QueryPlanner.ResetCounters();

        var afterClear = PrepareSql(ctx, SimpleShape(ctx));
        QueryPlanner.RecipeReuses.Should().Be(0);
        afterClear.Should().Be(first);
    }

    [Fact]
    public async Task Recipe_ReusesAcrossThreads()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var onThisThread = PrepareSql(ctx, SimpleShape(ctx));
        QueryPlanner.RecipePublishes.Should().Be(1);

        var token = TestContext.Current.CancellationToken;
        Task<string> turn;
        using (ExecutionContext.SuppressFlow())
        {
            turn = Task.Factory.StartNew(() =>
            {
                using var other = CreateSqlServerContext();
                return PrepareSql(other, SimpleShape(other));
            }, token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
        var onOtherThread = await turn.WaitAsync(TimeSpan.FromSeconds(10), token);

        onOtherThread.Should().Be(onThisThread);
        QueryPlanner.RecipeReuses.Should().Be(1, "the other thread should reuse the published recipe");
        QueryPlanner.RecipePublishes.Should().Be(1);
    }

    // --- shared AnyCommand route + later cacheable hits ----------------------------------------------

    [Fact]
    public void Recipe_SharedAnyCommandInstanceIsExcluded_AndLaterCacheableQueriesStillHit()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var predicate = ctx.From<SimpleEntity>().Where(x => x.Id > 1).Select(x => x.Id);
        var shared = EntityBuilderExtensions.GetAnyCommand(ctx, predicate);
        shared.Should().NotBeNull();

        PrepareSql(ctx, shared);
        QueryPlanner.RecipePublishes.Should().Be(0, "the actual shared instance is excluded by identity");
        QueryPlanner.RecipeReuses.Should().Be(0);

        // A later ordinary cacheable query is unaffected.
        var first = PrepareSql(ctx, SimpleShape(ctx));
        QueryPlanner.RecipePublishes.Should().Be(1);
        var second = PrepareSql(ctx, SimpleShape(ctx));
        QueryPlanner.RecipeReuses.Should().Be(1);
        second.Should().Be(first);
    }

    // --- 5. the five Category B arm families are eligible and reuse -----------------------------------

    [Fact]
    public void Recipe_AllFiveCategoryBArmShapesAreEligibleAndReuse()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        (string Name, Func<IDataContext, QueryCommand<int>> Build)[] arms =
        [
            ("Cte", CteShape),
            ("RecursiveCte", RecursiveCteShape),
            ("Except", c => SetOperationShape(c, except: true)),
            ("Intersect", c => SetOperationShape(c, except: false)),
            ("Distinct", DistinctShape),
        ];

        foreach (var (name, build) in arms)
        {
            ResetRecipeCache();
            using var armContext = CreateSqlServerContext();

            QueryCommand.CaptureRawShape(build(armContext)).Should().NotBeNull($"{name} must be an eligible raw graph");

            var first = PrepareSql(armContext, build(armContext));
            QueryPlanner.RecipePublishes.Should().Be(1, $"{name} publishes a candidate");

            var second = PrepareSql(armContext, build(armContext));
            QueryPlanner.RecipeReuses.Should().Be(1, $"{name} actually uses the mechanism");
            second.Should().Be(first, $"{name} is differential-equal to its ordinary preparation");
        }
    }

    // -------------------------------------------------------------------------------------------
    // CCORR-201 D01 — a global/builder query filter must never be transferred across contexts by the
    // raw pre-preparation reuse probe (the filter is injected only at preparation and is absent from the
    // value-free raw descriptor). All cases are differential against ordinary preparation (storeInCache
    // false), the design's oracle, and check the raw index directly through the planner counters.
    // -------------------------------------------------------------------------------------------

    private const string RecipeFilterKey = "ccorr201_recipe_tenant";

    /// <summary>Filtered under a context-dependent builder-function (the context property selects the predicate).</summary>
    [SqlTable("ccorr201_ctx_filtered")]
    private sealed class RecipeCtxEntity
    {
        [Key]
        public int Id { get; set; }

        public int TenantId { get; set; }
    }

    /// <summary>A plain, single-property filtered entity for the scope and nested-source cases.</summary>
    [SqlTable("ccorr201_scope_filtered")]
    private sealed class RecipeScopeEntity
    {
        [Key]
        public int Id { get; set; }

        public int TenantId { get; set; }
    }

    /// <summary>An unfiltered entity used as the main/left source in the nested-source cases.</summary>
    [SqlTable("ccorr201_plain")]
    private sealed class RecipePlainEntity
    {
        [Key]
        public int Id { get; set; }
    }

    /// <summary>A dedicated entity for the filter-invocation counter (its own metadata registration).</summary>
    [SqlTable("ccorr201_counter_filtered")]
    private sealed class RecipeCounterEntity
    {
        [Key]
        public int Id { get; set; }

        public int TenantId { get; set; }
    }

    private int _ctxFilterInvocations;

    private static SqlServerDataContext CreateRecipeContext(int tenant, Action<IDataContext>? register = null)
    {
        var ctx = new SqlServerDataContext(SqlServerPlaceholder, new DataContextBuilder());
        ctx.Properties[RecipeFilterKey] = tenant;
        register?.Invoke(ctx);
        return ctx;
    }

    /// <summary>A context-dependent builder filter: property 1 selects a permissive predicate, otherwise a restrictive one.</summary>
    private static void RegisterContextFilter(IDataContext ctx)
        => ctx.From<RecipeCtxEntity>(b => b.HasQueryFilter("ccorr201-ctx", (eb, x) => (int)x.Properties[RecipeFilterKey] == 1
            ? eb.Where(e => e.TenantId > 0)
            : eb.Where(e => e.TenantId == 2)));

    private static void RegisterScopeFilter(IDataContext ctx)
        => ctx.From<RecipeScopeEntity>(b => b.HasQueryFilter("tenant", (e, _) => e.TenantId == 1));

    private static QueryCommand<int> CtxShape(IDataContext ctx)
        => ctx.From<RecipeCtxEntity>().Where(x => x.Id > 10).Select(x => x.Id);

    private static QueryCommand<int> ScopeShape(IDataContext ctx, bool all = false, string? disabledKey = null)
    {
        var builder = ctx.From<RecipeScopeEntity>().Where(x => x.Id > 10);
        if (all)
            builder = builder.IgnoreFilters();
        else if (disabledKey is not null)
            builder = builder.IgnoreFilters([disabledKey]);
        return builder.Select(x => x.Id);
    }

    /// <summary>Renders the prepared command's SQL plus its bound parameter values, so a stale predicate is observable.</summary>
    private static string DescribePrepared<T>(DbPreparedQueryCommand<T> command)
    {
        var text = command.DbCommand.CommandText.Replace("\r\n", "\n");
        var parameters = string.Join(", ", command.DbCommand.Parameters.Cast<DbParameter>()
            .Select(p => $"{p.ParameterName}={p.Value}"));
        return text + " || " + parameters;
    }

    /// <summary>
    /// AC01 (permissive -> restrictive). Context 1 resolves a permissive filter and publishes a raw
    /// candidate; context 2 resolves a restrictive filter for the SAME raw shape. The raw probe must not
    /// hand context 2 the permissive predicate prepared for context 1.
    /// </summary>
    [Fact]
    public void Recipe_ContextDependentFilterIsNotReused_PermissiveThenRestrictive()
    {
        ResetRecipeCache();

        using var permissive = CreateRecipeContext(1, RegisterContextFilter);
        PrepareCommand(permissive, CtxShape(permissive));

        using var restrictive = CreateRecipeContext(2, RegisterContextFilter);
        var reused = PrepareCommand(restrictive, CtxShape(restrictive));
        var oracle = PrepareCommand(restrictive, CtxShape(restrictive), storeInCache: false);

        QueryPlanner.RecipeReuses.Should().Be(0, "an applicable context-dependent filter makes the raw graph ineligible for reuse");
        DescribePrepared(reused).Should().Be(DescribePrepared(oracle),
            "the second context must resolve its own filter, never a stale predicate prepared for another context");
        DescribePrepared(reused).Should().Contain("TenantId = 2", "the restrictive context must not inherit the permissive predicate");
        DescribePrepared(reused).Should().NotContain("TenantId > 0");
    }

    /// <summary>AC01 (reverse ordering: restrictive -> permissive).</summary>
    [Fact]
    public void Recipe_ContextDependentFilterIsNotReused_RestrictiveThenPermissive()
    {
        ResetRecipeCache();

        using var restrictive = CreateRecipeContext(2, RegisterContextFilter);
        PrepareCommand(restrictive, CtxShape(restrictive));

        using var permissive = CreateRecipeContext(1, RegisterContextFilter);
        var reused = PrepareCommand(permissive, CtxShape(permissive));
        var oracle = PrepareCommand(permissive, CtxShape(permissive), storeInCache: false);

        QueryPlanner.RecipeReuses.Should().Be(0, "an applicable context-dependent filter makes the raw graph ineligible for reuse");
        DescribePrepared(reused).Should().Be(DescribePrepared(oracle));
        DescribePrepared(reused).Should().Contain("TenantId > 0", "the permissive context must not inherit the restrictive predicate");
        DescribePrepared(reused).Should().NotContain("TenantId = 2");
    }

    /// <summary>
    /// AC03. A disabled filter is not applicable metadata: <c>IgnoreFilters()</c> (scope All) is
    /// filter-free and keeps the raw publish/reuse, and a selective named disable is likewise accepted by
    /// the eligibility guard (it is not counted as applicable metadata and produces the unfiltered SQL).
    /// A plain active filter, by contrast, is ineligible.
    /// </summary>
    /// <remarks>
    /// The selective named disable does not additionally produce a raw <i>reuse</i>: each
    /// <c>IgnoreFilters([key])</c> call builds a fresh <see cref="QueryFilterScope"/> instance and
    /// <c>RawShape.FilterScopeEqual</c> compares scopes with <c>Equals</c>, which is reference identity
    /// for the (equality-less) scope type. So the two fresh commands are guard-eligible but their raw
    /// descriptors do not match; the second preparation is served by the ordinary normalized plan cache.
    /// This is measured behaviour, not a guard rejection — <c>RecipeRejections</c> stays 0.
    /// </remarks>
    [Fact]
    public void Recipe_IgnoredOrSelectivelyDisabledFilters_KeepUnfilteredReuse()
    {
        ResetRecipeCache();
        using var ctx = CreateRecipeContext(1, RegisterScopeFilter);

        // scope All: every filter is disabled, so the graph is filter-free and stays raw-eligible.
        // IgnoreFilters() returns the QueryFilterScope.AllFilters singleton, so both commands share it.
        var allFirst = PrepareSql(ctx, ScopeShape(ctx, all: true));
        QueryPlanner.RecipePublishes.Should().Be(1, "an all-disabled scope leaves the graph raw-eligible");
        var allSecond = PrepareSql(ctx, ScopeShape(ctx, all: true));
        QueryPlanner.RecipeReuses.Should().Be(1);
        allSecond.Should().Be(allFirst);
        allSecond.Should().NotContain("TenantId", "IgnoreFilters() must leave the predicate out");

        // selective named disable: the only filter is dropped, so the graph is eligible (guard does not
        // fire) and unfiltered; no raw reuse, because the per-command scope instances are not reference
        // equal (measured: fpEq=True, Matches=False, guard=False — artifacts/pdca/CCORR-201/rv1/E/e03-named-scope-diag.log).
        ResetRecipeCache();
        var namedFirst = PrepareSql(ctx, ScopeShape(ctx, disabledKey: "tenant"));
        QueryPlanner.RecipePublishes.Should().Be(1, "a selectively disabled filter leaves the graph raw-eligible");
        var namedSecond = PrepareSql(ctx, ScopeShape(ctx, disabledKey: "tenant"));
        QueryPlanner.RecipeRejections.Should().Be(0, "the eligibility guard must not fire for a disabled filter");
        QueryPlanner.RecipeReuses.Should().Be(0, "distinct scope instances make the raw descriptors unequal");
        QueryPlanner.RecipePublishes.Should().Be(1, "the second preparation is served by the ordinary plan cache, not republished");
        namedSecond.Should().Be(namedFirst);
        namedSecond.Should().NotContain("TenantId");

        // control: with the filter active the graph is ineligible.
        ResetRecipeCache();
        PrepareSql(ctx, ScopeShape(ctx));
        QueryPlanner.RecipePublishes.Should().Be(0);
        QueryPlanner.RecipeReuses.Should().Be(0);
    }

    /// <summary>
    /// AC02 negative. A filter that applies only to a JOIN, a CTE body or a set-operation operand still
    /// makes the whole graph ineligible — it must not be bypassed by the probe.
    /// </summary>
    [Fact]
    public void Recipe_FilterOnlyInJoinCteOrUnionSource_IsNotBypassed()
    {
        using var ctx = CreateRecipeContext(1, RegisterScopeFilter);

        ResetRecipeCache();
        var joinShape = ctx.From<RecipePlainEntity>()
            .Join(ctx.From<RecipeScopeEntity>(), (a, b) => a.Id == b.Id)
            .Select(p => p.Item1.Id);
        PrepareSql(ctx, joinShape);
        QueryPlanner.RecipePublishes.Should().Be(0, "a filter on a joined source must not be bypassed");
        QueryPlanner.RecipeReuses.Should().Be(0);

        ResetRecipeCache();
        var cteBody = ctx.From<RecipeScopeEntity>().Where(x => x.Id > 1).Select(x => new { x.Id });
        var cteShape = ctx.With("ccorr201_recipe_cte", cteBody)
            .From("ccorr201_recipe_cte")
            .Select(t => t["id"].AsInt);
        PrepareSql(ctx, cteShape);
        QueryPlanner.RecipePublishes.Should().Be(0, "a filter inside a CTE body must not be bypassed");
        QueryPlanner.RecipeReuses.Should().Be(0);

        ResetRecipeCache();
        var unionShape = ctx.From<RecipePlainEntity>().Select(x => x.Id)
            .Union(ctx.From<RecipeScopeEntity>().Select(x => x.Id));
        PrepareSql(ctx, unionShape);
        QueryPlanner.RecipePublishes.Should().Be(0, "a filter on a set-operation operand must not be bypassed");
        QueryPlanner.RecipeReuses.Should().Be(0);
    }

    /// <summary>
    /// AC02. The eligibility probe is metadata-only: it must not invoke the builder-function filter. The
    /// invocation count of two cached preparations must equal an independent ordinary-preparation
    /// reference, and raw reuse must be skipped.
    /// </summary>
    [Fact]
    public void Recipe_FilterProbeDoesNotInvokeTheUserFunction()
    {
        ResetRecipeCache();
        Volatile.Write(ref _ctxFilterInvocations, 0);
        using (var ctx = CreateRecipeContext(1, RegisterCountingFilter))
        {
            PrepareCommand(ctx, CounterShape(ctx));
            PrepareCommand(ctx, CounterShape(ctx));
        }
        var cached = Volatile.Read(ref _ctxFilterInvocations);

        ResetRecipeCache();
        Volatile.Write(ref _ctxFilterInvocations, 0);
        using (var fresh = CreateRecipeContext(1, RegisterCountingFilter))
        {
            PrepareCommand(fresh, CounterShape(fresh), storeInCache: false);
            PrepareCommand(fresh, CounterShape(fresh), storeInCache: false);
        }
        var ordinary = Volatile.Read(ref _ctxFilterInvocations);

        QueryPlanner.RecipeReuses.Should().Be(0, "the filtered graph is ineligible for raw reuse");
        cached.Should().Be(2, "the filter function runs exactly once per preparation, never for the probe");
        cached.Should().Be(ordinary, "the eligibility probe must not add an invocation over ordinary preparation");
    }

    private void RegisterCountingFilter(IDataContext ctx)
        => ctx.From<RecipeCounterEntity>(b => b.HasQueryFilter("ccorr201-count", (eb, x) =>
        {
            Interlocked.Increment(ref _ctxFilterInvocations);
            return (int)x.Properties[RecipeFilterKey] == 1 ? eb.Where(e => e.TenantId == 1) : eb.Where(e => e.Id == 1);
        }));

    private static QueryCommand<int> CounterShape(IDataContext ctx)
        => ctx.From<RecipeCounterEntity>().Where(x => x.Id > 10).Select(x => x.Id);

    // --- D01c fail-closed guard: an indeterminable entity type; a raw TableAlias stays eligible ------

    /// <summary>A named raw (untyped) source — read through TableAlias accessors.</summary>
    private static QueryCommand<int> GuardRawShape(IDataContext ctx)
        => ctx.From("ccorr201_guard_raw").Select(x => x["id"].AsInt);

    /// <summary>
    /// CCORR-201 D01c. The raw-preparation eligibility guard is defined fail-closed: a source whose
    /// effective entity type cannot be determined must be reported as filter-bearing, so
    /// <c>QueryFilterResolver.GetFilters(null, …)</c> returning an empty list must never be read as
    /// "no filters". The synthetic raw <c>TableAlias</c> shortcut, by contrast, is a proven filter-free
    /// shape (it resolves no metadata by design, <c>QueryFilterResolver.cs:33-37</c>) and must keep its
    /// unfiltered raw publish/reuse.
    /// </summary>
    /// <remarks>
    /// Reachability is measured, not assumed: on a fresh command <c>_srcType</c> is always <c>null</c>
    /// (it is only assigned during preparation), so <c>RawShape.EntityType</c> is <c>null</c> for every
    /// captured graph and the effective type is taken from the projection parameter — which is always a
    /// concrete type through the public builder surface. The null-entity arm of the guard is therefore a
    /// defensive (fail-closed) arm; it is closed on the captured descriptor directly. Its planner-level
    /// consequence — the raw path is skipped and <c>RecipeRejections</c> is incremented instead of a
    /// publish/reuse — is the branch at <c>QueryPlanner.cs:627-631</c>.
    /// </remarks>
    [Fact]
    public void Recipe_IndeterminableEntityTypeIsFailClosed_RawTableAliasStaysEligible()
    {
        ResetRecipeCache();
        using var ctx = CreateRecipeContext(1, RegisterScopeFilter);

        // The raw named source captures as an eligible graph whose effective type is the synthetic
        // TableAlias: the guard reports no applicable filter (`false` path).
        var rawShape = QueryCommand.CaptureRawShape(GuardRawShape(ctx));
        rawShape.Should().NotBeNull("a named raw source is a describable raw graph");
        rawShape!.EntityType.Should().BeNull("a fresh command carries no source type before preparation");
        QueryCommand.HasApplicableFiltersInRawGraph(rawShape, ctx).Should().BeFalse(
            "a raw TableAlias source resolves no entity metadata and therefore no filters");

        // End-to-end: the unfiltered reuse is retained (publish then reuse) and the SQL is unchanged.
        var first = PrepareSql(ctx, GuardRawShape(ctx));
        QueryPlanner.RecipePublishes.Should().Be(1);
        var second = PrepareSql(ctx, GuardRawShape(ctx));
        QueryPlanner.RecipeRejections.Should().Be(0, "the eligibility guard must not fire for a raw TableAlias source");
        QueryPlanner.RecipeReuses.Should().Be(1, "an unfiltered raw TableAlias source keeps its reuse");
        second.Should().Be(first);
        second.Should().Contain("ccorr201_guard_raw");

        // Fail-closed arm: with no determinable effective entity type the graph is reported
        // filter-bearing, so the planner skips the raw path entirely and the ordinary preparation route
        // decides the semantics — never an optimistic reuse of a value-free descriptor.
        var indeterminable = QueryCommand.CaptureRawShape(GuardRawShape(ctx))!;
        indeterminable.EntityType = null;
        indeterminable.Exp = null;
        QueryCommand.HasApplicableFiltersInRawGraph(indeterminable, ctx).Should().BeTrue(
            "an entity type that cannot be determined must be treated as filter-bearing (fail closed)");

        // The same query still prepares correctly through the ordinary route (differential oracle).
        using var fresh = CreateSqlServerContext();
        var ordinary = PrepareSql(fresh, GuardRawShape(fresh), storeInCache: false);
        ordinary.Should().NotBeNullOrWhiteSpace();
        ordinary.Should().Contain("ccorr201_guard_raw");
    }

    // -------------------------------------------------------------------------------------------
    // Export document model
    // -------------------------------------------------------------------------------------------

    private sealed record ApiType(
        string FullName,
        string TypeKind,
        string Modifiers,
        string? BaseType,
        string[] Interfaces,
        string[] Members);

    private sealed record ApiAssembly(
        string Name,
        string? Version,
        bool Present,
        int PublicTypeCount,
        ApiType[] PublicTypes);

    private sealed record ApiInventory(
        string Task,
        string Kind,
        string Label,
        string[] ReferenceAssemblies,
        ApiAssembly[] Assemblies);
}
