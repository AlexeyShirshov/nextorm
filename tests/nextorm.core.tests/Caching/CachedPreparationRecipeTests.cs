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
    // T201 D201-3 — standard preparation IR for every command (differential + cache-lifetime cases).
    // The standalone raw-descriptor primitives below are exercised directly; every execution case
    // goes through ordinary preparation and asserts the retained IR, the actual shared (or distinct)
    // plan, the per-invocation values and the SQL — never a shortcut-specific counter.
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
    }

    /// <summary>The SQL text of a retained plan, normalised like <c>PrepareSql</c>.</summary>
    private static string SqlText<T>(DbPreparedQueryCommand<T> plan)
        => plan.DbCommand.CommandText.Replace("\r\n", "\n");

    /// <summary>
    /// The standard preparation IR every prepared command carries: preparation is not skipped for a
    /// cache hit, a cache-disabled preparation, or any particular shape, so after preparation the
    /// command always has its analysis (<c>Prep.Analysis</c>) with the live capture handles, the
    /// capture slots and the packed shape tokens.
    /// </summary>
    private static void AssertStandardIr(QueryCommand command)
    {
        command.IsPrepared.Should().BeTrue("standard preparation builds IR for every command");
        command.Prep.Should().NotBeNull("a prepared command carries its preparation payload");
        var analysis = command.Prep!.Analysis;
        analysis.Should().NotBeNull("standard preparation records its IR analysis for every command, cacheable or not");
        analysis!.Handles.Should().NotBeNull();
        analysis.Captures.Should().NotBeNull();
        analysis.Shape.Should().NotBeNull("the prepared shape is captured as packed tokens");
    }

    /// <summary>Asserts two commands built the same standard preparation IR (tokens and capture slots).</summary>
    private static void AssertSameIr(QueryCommand left, QueryCommand right)
    {
        AssertStandardIr(left);
        AssertStandardIr(right);

        var leftShape = left.Prep!.Analysis!.Shape!;
        var rightShape = right.Prep!.Analysis!.Shape!;
        rightShape.Matches(leftShape).Should().BeTrue("equivalent commands build the same standard preparation IR");
        rightShape.Fingerprint.Should().Be(leftShape.Fingerprint);

        var leftCaptures = left.Prep!.Analysis!.Captures!;
        var rightCaptures = right.Prep!.Analysis!.Captures!;
        rightCaptures.Should().HaveCount(leftCaptures.Length);
        for (var i = 0; i < leftCaptures.Length; i++)
        {
            rightCaptures[i].ClosureType.Should().Be(leftCaptures[i].ClosureType);
            rightCaptures[i].ValueType.Should().Be(leftCaptures[i].ValueType);
            rightCaptures[i].Name.Should().Be(leftCaptures[i].Name);
        }

        left.Prep!.Analysis!.Handles.Should().HaveCount(right.Prep!.Analysis!.Handles!.Length);
    }

    /// <summary>Asserts two commands built different standard preparation IR.</summary>
    private static void AssertDifferentIr(QueryCommand left, QueryCommand right)
    {
        AssertStandardIr(left);
        AssertStandardIr(right);
        right.Prep!.Analysis!.Shape!.Matches(left.Prep!.Analysis!.Shape!)
            .Should().BeFalse("different graphs build different standard preparation IR");
    }

    private static object?[] HandlesOf(QueryCommand command)
    {
        AssertStandardIr(command);
        return command.Prep!.Analysis!.Handles!;
    }

    private static ShapeCapture[] CapturesOf(QueryCommand command)
    {
        AssertStandardIr(command);
        return command.Prep!.Analysis!.Captures!;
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

    private static QueryCommand<int> JoinShape(IDataContext ctx)
        => ctx.From<SimpleEntity>()
            .Join<SimpleEntity>((a, b) => a.Id == b.Id)
            .Select(p => p.Item1.Id);

    private sealed class GroupCountRow
    {
        public int Id { get; set; }
        public int Cnt { get; set; }
    }

    private static QueryCommand<GroupCountRow> GroupCountShape(IDataContext ctx)
        => ctx.From<SimpleEntity>().GroupBy(x => x.Id)
            .Select(x => new GroupCountRow { Id = x.Id, Cnt = SqlFunctions.Sql.count() });

    private static QueryCommand<GroupCountRow> GroupHavingShape(IDataContext ctx)
        => ctx.From<SimpleEntity>().GroupBy(x => x.Id)
            .Having(x => SqlFunctions.Sql.count() > 1)
            .Select(x => new GroupCountRow { Id = x.Id, Cnt = SqlFunctions.Sql.count() });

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

    [Fact]
    public void Capture_FilterValueList_IsIneligibleForRawRecipe()
    {
        using var ctx = CreateSqlServerContext();
        _ = ctx.From<SimpleEntity>();

        QueryCommand.CaptureRawShape(
                ctx.From<SimpleEntity>().Where(x => new int[] { 1, 3, 10 }.Contains(x.Id)).Select(x => x.Id))
            .Should().BeNull("a filter value list can never be published by the raw-recipe gate");

        var values = new int[] { 1, 3, 10 };
        QueryCommand.CaptureRawShape(
                ctx.From<SimpleEntity>().Where(x => values.Contains(x.Id)).Select(x => x.Id))
            .Should().BeNull("a captured filter list can never be published by the raw-recipe gate");

        QueryCommand.CaptureRawShape(ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => x.Id))
            .Should().NotBeNull("a non-value-list filter remains eligible");

        QueryCommand.CaptureRawShape(ctx.From<SortProbeEntity>().Where(x => x.Name!.Contains("df")).Select(x => x.Id))
            .Should().NotBeNull("a scalar string Contains is not a value-list membership");

        QueryCommand.CaptureRawShape(
                ctx.From<SimpleEntity>().Select(x => new { Has = new int[] { 1, 3 }.Contains(x.Id) }))
            .Should().NotBeNull("an inline scalar list in the projection is keyed and remains publishable");
    }

    [Fact]
    public void Capture_CapturedQueryCommand_IsIneligibleForRawRecipe()
    {
        using var ctx = CreateSqlServerContext();
        var subquery = ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => x.Id);
        subquery.PrepareCommand(false, TestContext.Current.CancellationToken);

        QueryCommand.CaptureRawShape(
                ctx.From<SimpleEntity>().Where(x => SqlFunctions.Sql.exists(subquery)).Select(x => x.Id))
            .Should().BeNull("the raw recipe cannot describe a captured command that changes the statement");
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
    /// The negative case for the prepared IR: the token stream is built from the whole prepared
    /// graph, so a difference that exists only in the raw predicate lambda still produces a
    /// different IR, a different plan and different SQL — prepared-form equality of the projection
    /// alone must never share a plan across it.
    /// </summary>
    [Fact]
    public void PreparedIr_DifferentRawPredicate_DoesNotSharePlan()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var firstCommand = SimpleShape(ctx);
        var firstPlan = PrepareCommand(ctx, firstCommand);
        var first = SqlText(firstPlan);
        AssertStandardIr(firstCommand);

        // Same projection, different predicate: different IR, no shared plan, and the SQL differs.
        var otherCommand = ctx.From<SimpleEntity>().Where(x => x.Id > 11).Select(x => x.Id);
        var secondPlan = PrepareCommand(ctx, otherCommand);
        var second = SqlText(secondPlan);

        AssertStandardIr(otherCommand);
        AssertDifferentIr(firstCommand, otherCommand);
        secondPlan.Should().NotBeSameAs(firstPlan,
            "a different predicate must not reuse the first command's plan");
        second.Should().NotBe(first);
        second.Should().Contain("11");
    }

    [Fact]
    public void StandardPreparation_EquivalentFreshCommand_SharesPlanAndIr()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var firstCommand = SimpleShape(ctx);
        var firstPlan = PrepareCommand(ctx, firstCommand);
        var first = SqlText(firstPlan);
        AssertStandardIr(firstCommand);

        var secondCommand = SimpleShape(ctx);
        var secondPlan = PrepareCommand(ctx, secondCommand);
        var second = SqlText(secondPlan);

        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);
        secondPlan.Should().BeSameAs(firstPlan, "an equivalent fresh command reuses the cached plan");
        second.Should().Be(first);
        SqlText(firstPlan).Should().Be(first, "the retained plan's SQL is not disturbed by the later preparation");
    }

    /// <summary>
    /// A sorted query shares its plan like an unsorted one. Preparation fills
    /// <c>Sorting.PreparedExpression</c> in place, and that field is part of the prepared IR, so the
    /// fresh command's IR must adopt the prepared sort keys — its token stream can never differ
    /// from the stored one merely because the raw sort keys were left in place.
    /// </summary>
    [Fact]
    public void StandardPreparation_SortedPageShape_SharesPlanWithMatchingIr()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var firstCommand = SortedPageShape(ctx);
        var firstPlan = PrepareCommand(ctx, firstCommand);
        var first = SqlText(firstPlan);
        AssertStandardIr(firstCommand);

        var secondCommand = SortedPageShape(ctx);
        var secondPlan = PrepareCommand(ctx, secondCommand);
        var second = SqlText(secondPlan);

        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);
        secondPlan.Should().BeSameAs(firstPlan,
            "the fresh command's IR adopts the prepared sort keys and matches the stored shape");
        second.Should().Be(first);
        second.Should().ContainEquivalentOf("order by").And.ContainEquivalentOf("offset 10");
    }

    /// <summary>
    /// Two same-shaped commands over DIFFERENT named raw sources must never share a plan: the
    /// source identity is part of the prepared IR, so the source binding/table is compared from
    /// the IR itself, not inferred from the (overwritten) prepared state.
    /// </summary>
    [Fact]
    public void StandardPreparation_DifferentNamedSources_HaveDifferentIrAndPlans()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var aCommand = ctx.From("t201_recipe_a").Select(x => x["id"].AsInt);
        var aPlan = PrepareCommand(ctx, aCommand);
        var a1 = SqlText(aPlan);
        AssertStandardIr(aCommand);

        var bCommand = ctx.From("t201_recipe_b").Select(x => x["id"].AsInt);
        var bPlan = PrepareCommand(ctx, bCommand);
        var b1 = SqlText(bPlan);

        AssertStandardIr(bCommand);
        AssertDifferentIr(aCommand, bCommand);
        bPlan.Should().NotBeSameAs(aPlan, "a different named source is a different prepared graph");
        b1.Should().NotBe(a1);
        b1.Should().Contain("t201_recipe_b");
        a1.Should().Contain("t201_recipe_a");

        // ...and the same source still shares its plan and IR.
        var a2Command = ctx.From("t201_recipe_a").Select(x => x["id"].AsInt);
        PrepareCommand(ctx, a2Command).Should().BeSameAs(aPlan);
        AssertSameIr(aCommand, a2Command);
    }

    // --- 2. CurrentGraphBinding ----------------------------------------------------------------------

    [Fact]
    public void StandardPreparation_WholeGraphCte_SharesPlanAndMatchesOrdinaryPreparation()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var firstCommand = CteShape(ctx);
        var firstPlan = PrepareCommand(ctx, firstCommand);
        var first = SqlText(firstPlan);
        AssertStandardIr(firstCommand);

        var secondCommand = CteShape(ctx);
        var secondPlan = PrepareCommand(ctx, secondCommand);
        var second = SqlText(secondPlan);

        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);
        secondPlan.Should().BeSameAs(firstPlan);
        second.Should().Be(first);
        second.Should().Contain("recent");
        second.Should().StartWith("with");

        // Differential against ordinary cache-disabled preparation of the same shape: the IR is
        // still built (and identical), only the plan lookup/publication is skipped.
        using var fresh = CreateSqlServerContext();
        var ordinaryCommand = CteShape(fresh);
        var ordinary = PrepareSql(fresh, ordinaryCommand, storeInCache: false);
        AssertStandardIr(ordinaryCommand);
        AssertSameIr(firstCommand, ordinaryCommand);
        ordinary.Should().Be(second);
    }

    [Fact]
    public void StandardPreparation_SinglePlainCte_SharesPlan()
    {
        using var ctx = CreateSqlServerContext();
        AssertStandardReuse(ctx, () => CteShape(ctx), "recent");
    }

    [Fact]
    public void StandardPreparation_RecursiveCte_PreparesEveryCommandAndSharesPlan()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var firstCommand = RecursiveCteShape(ctx);
        var firstPlan = PrepareCommand(ctx, firstCommand);
        var first = SqlText(firstPlan);
        AssertStandardIr(firstCommand);

        var command = RecursiveCteShape(ctx);
        PrepareCommand(ctx, command).Should().BeSameAs(firstPlan);
        AssertStandardIr(command);
        AssertSameIr(firstCommand, command);
        SqlText(firstPlan).Should().Be(first, "the retained plan is not disturbed by the recursive shape's reuse");
    }

    [Fact]
    public void StandardPreparation_RecursiveCte_SharesPlanAndMatchesOrdinaryPreparation()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var firstCommand = RecursiveCteShape(ctx);
        var firstPlan = PrepareCommand(ctx, firstCommand);
        var first = SqlText(firstPlan);
        AssertStandardIr(firstCommand);

        var secondCommand = RecursiveCteShape(ctx);
        var secondPlan = PrepareCommand(ctx, secondCommand);
        var second = SqlText(secondPlan);

        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);
        secondPlan.Should().BeSameAs(firstPlan);
        second.Should().Be(first);
        first.Should().Contain("nums");

        using var fresh = CreateSqlServerContext();
        var ordinaryCommand = RecursiveCteShape(fresh);
        PrepareSql(fresh, ordinaryCommand, storeInCache: false).Should().Be(first);
        AssertStandardIr(ordinaryCommand);
        AssertSameIr(firstCommand, ordinaryCommand);
    }

    [Fact]
    public void StandardPreparation_SetOperationKindAndOperandOrder_ArePartOfTheIr()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var exceptCommand = SetOperationShape(ctx, except: true);
        var exceptPlan = PrepareCommand(ctx, exceptCommand);
        var except = SqlText(exceptPlan);
        AssertStandardIr(exceptCommand);

        // Same operands, same order, different set-operation kind: different IR, different plan, different SQL.
        var intersectCommand = SetOperationShape(ctx, except: false);
        var intersectPlan = PrepareCommand(ctx, intersectCommand);
        var intersect = SqlText(intersectPlan);

        AssertStandardIr(intersectCommand);
        AssertDifferentIr(exceptCommand, intersectCommand);
        intersectPlan.Should().NotBeSameAs(exceptPlan);
        intersect.Should().NotBe(except);

        // Operand order matters too.
        var reversedCommand = ReverseSetOperation(ctx);
        var reversedPlan = PrepareCommand(ctx, reversedCommand);
        var reversed = SqlText(reversedPlan);

        AssertStandardIr(reversedCommand);
        AssertDifferentIr(exceptCommand, reversedCommand);
        reversedPlan.Should().NotBeSameAs(exceptPlan);
        reversed.Should().NotBe(except);
    }

    private static QueryCommand<int> ReverseSetOperation(IDataContext ctx)
    {
        var left = ctx.From<SimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id);
        var right = ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => x.Id);
        return left.Except(right);
    }

    [Fact]
    public void StandardPreparation_SubquerySource_PreparesThroughStandardIr()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var inner = ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => new { x.Id });
        var fromSubquery = ctx.From(inner).Select(t => t.Id);

        var plan = PrepareCommand(ctx, fromSubquery);
        var sql = SqlText(plan);
        sql.Should().NotBeNullOrWhiteSpace();
        // A derived-table source has no provable raw identity (standalone raw primitive), but the
        // standard preparation IR is still built for the command and matches ordinary preparation.
        QueryCommand.CaptureRawShape(fromSubquery).Should().BeNull("a derived-table source has no provable raw identity");
        AssertStandardIr(fromSubquery);

        using var fresh = CreateSqlServerContext();
        var ordinaryInner = fresh.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => new { x.Id });
        var ordinaryCommand = fresh.From(ordinaryInner).Select(t => t.Id);
        PrepareSql(fresh, ordinaryCommand, storeInCache: false).Should().Be(sql);
        AssertStandardIr(ordinaryCommand);
        AssertSameIr(fromSubquery, ordinaryCommand);
    }

    // --- 3. FreshClosureValues -----------------------------------------------------------------------

    [Fact]
    public void StandardPreparation_ChangedClosureValuesAreFresh_NoStaleCapture()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var threshold = 10;
        var firstCommand = ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            firstCommand, false, true, CancellationToken.None);
        first.Values.Should().Equal([10]);
        AssertStandardIr(firstCommand);
        CapturesOf(firstCommand).Should().ContainSingle("the captured threshold is one capture slot");
        HandlesOf(firstCommand).Should().ContainSingle("the slot's source is this call's closure");

        // The shape carries the closure slot, not its value: the same closure instance now reads 99,
        // so the shared plan must bind the fresh capture — never the stale first value.
        threshold = 99;
        var secondCommand = ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            secondCommand, false, true, CancellationToken.None);
        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);
        HandlesOf(secondCommand)[0].Should().BeSameAs(HandlesOf(firstCommand)[0],
            "both commands read the same live closure instance through their own slot");
        second.Plan.Should().BeSameAs(first.Plan, "the same IR serves the same cached plan");
        second.Values.Should().Equal([99], "the shared plan must bind the fresh capture");
        first.Values.Should().Equal([10], "the retained first invocation keeps its own values");
    }

    /// <summary>
    /// Ownership across preparations: each command retains its own standard IR and invocation
    /// values. A different raw graph builds its own IR and plan without aliasing the captured
    /// graph's retained shape, and the captured graph still binds its fresh value afterwards.
    /// The negated projection keeps the shape non-trivial.
    /// </summary>
    [Fact]
    public void StandardPreparation_LaterPreparations_DoNotAliasRetainedIrOrValues()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();
        var threshold = 10;
        QueryCommand<int> CapturedShape()
            => ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => -x.Id);

        var firstCommand = CapturedShape();
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            firstCommand, false, true, CancellationToken.None);
        first.Values.Should().Equal([10]);
        AssertStandardIr(firstCommand);

        threshold = 99;
        var secondCommand = CapturedShape();
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            secondCommand, false, true, CancellationToken.None);
        second.Values.Should().Equal([99], "the shared plan must bind the fresh capture");
        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);
        second.Plan.Should().BeSameAs(first.Plan);

        var differentCommand = ctx.From<SimpleEntity>().Where(x => x.Id > 11).Select(x => -x.Id);
        var differentPlan = PrepareCommand(ctx, differentCommand);
        SqlText(differentPlan).Should().Contain("11");
        AssertStandardIr(differentCommand);
        AssertDifferentIr(firstCommand, differentCommand);
        differentPlan.Should().NotBeSameAs(first.Plan, "a different graph must not alias the captured graph's plan");
        AssertSameIr(firstCommand, secondCommand);

        threshold = 42;
        var fourthCommand = CapturedShape();
        var fourth = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            fourthCommand, false, true, CancellationToken.None);
        fourth.Values.Should().Equal([42]);
        fourth.Plan.Should().BeSameAs(first.Plan);
        AssertSameIr(firstCommand, fourthCommand);
        second.Values.Should().Equal([99], "a later preparation must not overwrite a retained invocation");
        first.Values.Should().Equal([10], "a later preparation must not overwrite a retained invocation");
    }

    /// <summary>
    /// The folded result belongs to the invocation. Changing a captured input updates the
    /// parameter without changing the method or the structure of the shared plan.
    /// </summary>
    [Fact]
    public void StandardPreparation_ClientEvaluatedValue_IsReboundOnTheSharedPlan()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var offset = 5;
        var firstCommand = ctx.From<SimpleEntity>().Where(x => x.Id > ThresholdPlus(offset)).Select(x => x.Id);
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            firstCommand, false, true, CancellationToken.None);
        first.Values.Should().Equal([6]);
        AssertStandardIr(firstCommand);

        offset = 50;
        var secondCommand = ctx.From<SimpleEntity>().Where(x => x.Id > ThresholdPlus(offset)).Select(x => x.Id);
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            secondCommand, false, true, CancellationToken.None);
        second.Values.Should().Equal([51], "the folded client-evaluated result is re-evaluated for this call");
        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);
        second.Plan.Should().BeSameAs(first.Plan, "the folded parameter is not part of the plan identity");
        first.Values.Should().Equal([6], "the retained first invocation keeps its own folded value");
    }

    /// <summary>A client-evaluated call: folded into one parameter with no captured key.</summary>
    private static int ThresholdPlus(int offset) => offset + 1;

    // --- 4. lifetime: Clear and thread hops -----------------------------------------------------------

    [Fact]
    public void StandardPreparation_ClearDropsThePlanCache()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var firstCommand = SimpleShape(ctx);
        var firstPlan = PrepareCommand(ctx, firstCommand);
        var first = SqlText(firstPlan);
        AssertStandardIr(firstCommand);

        var secondCommand = SimpleShape(ctx);
        PrepareCommand(ctx, secondCommand).Should().BeSameAs(firstPlan,
            "the second equivalent command shares the cached plan");
        AssertSameIr(firstCommand, secondCommand);

        // Clear drops the cached plan under the one generation transition: the next preparation
        // recompiles (a distinct plan instance) with identical IR and SQL, then shares again.
        QueryPlanStore.Clear();

        var afterClearCommand = SimpleShape(ctx);
        var afterClearPlan = PrepareCommand(ctx, afterClearCommand);
        AssertStandardIr(afterClearCommand);
        AssertSameIr(firstCommand, afterClearCommand);
        afterClearPlan.Should().NotBeSameAs(firstPlan, "Clear drops the alias; the next preparation recompiles");
        SqlText(afterClearPlan).Should().Be(first);

        var afterClearSecondCommand = SimpleShape(ctx);
        PrepareCommand(ctx, afterClearSecondCommand).Should().BeSameAs(afterClearPlan,
            "the recompiled plan is cached again");
        AssertSameIr(afterClearCommand, afterClearSecondCommand);
    }

    [Fact]
    public async Task StandardPreparation_SharesPlanAcrossThreads()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var onThisThreadCommand = SimpleShape(ctx);
        var onThisThreadPlan = PrepareCommand(ctx, onThisThreadCommand);
        var onThisThread = SqlText(onThisThreadPlan);
        AssertStandardIr(onThisThreadCommand);

        var token = TestContext.Current.CancellationToken;
        Task<(string Sql, QueryCommand<int> Command, DbPreparedQueryCommand<int> Plan)> turn;
        using (ExecutionContext.SuppressFlow())
        {
            turn = Task.Factory.StartNew(() =>
            {
                using var other = CreateSqlServerContext();
                var command = SimpleShape(other);
                var plan = PrepareCommand(other, command);
                return (SqlText(plan), command, plan);
            }, token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
        var (onOtherThread, otherCommand, otherPlan) = await turn.WaitAsync(TimeSpan.FromSeconds(10), token);

        onOtherThread.Should().Be(onThisThread);
        AssertStandardIr(otherCommand);
        AssertSameIr(onThisThreadCommand, otherCommand);
        otherPlan.Should().BeSameAs(onThisThreadPlan, "the other thread shares the cached plan");
    }

    // --- shared AnyCommand route + later cacheable hits ----------------------------------------------

    [Fact]
    public void StandardPreparation_SharedAnyCommandInstance_AndLaterCacheableQueriesSharePlans()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var predicate = ctx.From<SimpleEntity>().Where(x => x.Id > 1).Select(x => x.Id);
        var shared = EntityBuilderExtensions.GetAnyCommand(ctx, predicate);
        shared.Should().NotBeNull();

        // The shared AnyCommand instance prepares through the same standard route as any other
        // command: it carries its own IR analysis after preparation.
        PrepareSql(ctx, shared);
        AssertStandardIr(shared!);

        // A later ordinary cacheable query is unaffected and shares its plan normally.
        var firstCommand = SimpleShape(ctx);
        var firstPlan = PrepareCommand(ctx, firstCommand);
        var first = SqlText(firstPlan);
        AssertStandardIr(firstCommand);

        var secondCommand = SimpleShape(ctx);
        var secondPlan = PrepareCommand(ctx, secondCommand);
        var second = SqlText(secondPlan);

        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);
        secondPlan.Should().BeSameAs(firstPlan);
        second.Should().Be(first);
    }

    // --- 5. the five arm families all prepare through standard IR and share plans ---------------------

    [Fact]
    public void StandardPreparation_AllFiveArmShapes_SharePlanAndIr()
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

            var firstCommand = build(armContext);
            var firstPlan = PrepareCommand(armContext, firstCommand);
            var first = SqlText(firstPlan);
            AssertStandardIr(firstCommand);

            var secondCommand = build(armContext);
            var secondPlan = PrepareCommand(armContext, secondCommand);
            var second = SqlText(secondPlan);

            AssertStandardIr(secondCommand);
            AssertSameIr(firstCommand, secondCommand);
            secondPlan.Should().BeSameAs(firstPlan, $"{name} shares the cached plan");
            second.Should().Be(first, $"{name} is differential-equal to its ordinary preparation");
        }
    }

    // -------------------------------------------------------------------------------------------
    // CCORR-201 D01 — a global/builder query filter must never be transferred across contexts: the
    // filter is resolved during preparation, so each context's command builds its own standard IR
    // carrying its own resolved predicate. All cases are differential against ordinary cache-disabled
    // preparation (storeInCache false), the design's oracle, and assert the actual plans and IR.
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
    /// AC01 (permissive -> restrictive). Context 1 resolves a permissive filter; context 2 resolves a
    /// restrictive filter for the same fluent shape. Context 2 builds its own IR with its own
    /// resolved predicate — it must never inherit the permissive predicate prepared for context 1.
    /// </summary>
    [Fact]
    public void StandardPreparation_ContextDependentFilter_ResolvesPerContext_PermissiveThenRestrictive()
    {
        ResetRecipeCache();

        using var permissive = CreateRecipeContext(1, RegisterContextFilter);
        var permissiveCommand = CtxShape(permissive);
        var permissivePlan = PrepareCommand(permissive, permissiveCommand);
        AssertStandardIr(permissiveCommand);

        using var restrictive = CreateRecipeContext(2, RegisterContextFilter);
        var restrictiveCommand = CtxShape(restrictive);
        var reused = PrepareCommand(restrictive, restrictiveCommand);
        var oracleCommand = CtxShape(restrictive);
        var oracle = PrepareCommand(restrictive, oracleCommand, storeInCache: false);

        AssertStandardIr(restrictiveCommand);
        AssertStandardIr(oracleCommand);
        AssertSameIr(restrictiveCommand, oracleCommand);
        AssertDifferentIr(permissiveCommand, restrictiveCommand);
        reused.Should().NotBeSameAs(permissivePlan,
            "an applicable context-dependent filter is part of the prepared IR, so the contexts cannot share a plan");
        DescribePrepared(reused).Should().Be(DescribePrepared(oracle),
            "the second context must resolve its own filter, never a stale predicate prepared for another context");
        DescribePrepared(reused).Should().Contain("TenantId = 2", "the restrictive context must not inherit the permissive predicate");
        DescribePrepared(reused).Should().NotContain("TenantId > 0");
    }

    /// <summary>AC01 (reverse ordering: restrictive -> permissive).</summary>
    [Fact]
    public void StandardPreparation_ContextDependentFilter_ResolvesPerContext_RestrictiveThenPermissive()
    {
        ResetRecipeCache();

        using var restrictive = CreateRecipeContext(2, RegisterContextFilter);
        var restrictiveCommand = CtxShape(restrictive);
        var restrictivePlan = PrepareCommand(restrictive, restrictiveCommand);
        AssertStandardIr(restrictiveCommand);

        using var permissive = CreateRecipeContext(1, RegisterContextFilter);
        var permissiveCommand = CtxShape(permissive);
        var reused = PrepareCommand(permissive, permissiveCommand);
        var oracleCommand = CtxShape(permissive);
        var oracle = PrepareCommand(permissive, oracleCommand, storeInCache: false);

        AssertStandardIr(permissiveCommand);
        AssertStandardIr(oracleCommand);
        AssertSameIr(permissiveCommand, oracleCommand);
        AssertDifferentIr(restrictiveCommand, permissiveCommand);
        reused.Should().NotBeSameAs(restrictivePlan,
            "an applicable context-dependent filter is part of the prepared IR, so the contexts cannot share a plan");
        DescribePrepared(reused).Should().Be(DescribePrepared(oracle));
        DescribePrepared(reused).Should().Contain("TenantId > 0", "the permissive context must not inherit the restrictive predicate");
        DescribePrepared(reused).Should().NotContain("TenantId = 2");
    }

    /// <summary>
    /// AC03. A disabled filter contributes nothing to the prepared graph: <c>IgnoreFilters()</c>
    /// (scope All) and a selective named disable both produce the unfiltered SQL, identical
    /// standard IR and a shared plan, even though each <c>IgnoreFilters([key])</c> call builds a
    /// fresh <see cref="QueryFilterScope"/> instance — the prepared IR records the resolved
    /// (absent) predicate, not the scope instance. A plain active filter, by contrast, is part of
    /// the IR and of the SQL.
    /// </summary>
    [Fact]
    public void StandardPreparation_IgnoredOrSelectivelyDisabledFilters_KeepUnfilteredIrAndPlan()
    {
        ResetRecipeCache();
        using var ctx = CreateRecipeContext(1, RegisterScopeFilter);

        // scope All: every filter is disabled, so the prepared graph is filter-free.
        var allFirstCommand = ScopeShape(ctx, all: true);
        var allFirstPlan = PrepareCommand(ctx, allFirstCommand);
        var allFirst = SqlText(allFirstPlan);
        AssertStandardIr(allFirstCommand);

        var allSecondCommand = ScopeShape(ctx, all: true);
        var allSecondPlan = PrepareCommand(ctx, allSecondCommand);
        var allSecond = SqlText(allSecondPlan);

        AssertStandardIr(allSecondCommand);
        AssertSameIr(allFirstCommand, allSecondCommand);
        allSecondPlan.Should().BeSameAs(allFirstPlan, "an all-disabled scope leaves the graph filter-free and shareable");
        allSecond.Should().Be(allFirst);
        allSecond.Should().NotContain("TenantId", "IgnoreFilters() must leave the predicate out");

        // selective named disable: the only filter is dropped, so the prepared graph is likewise
        // filter-free; the distinct per-command scope instances contribute nothing to the IR.
        ResetRecipeCache();
        var namedFirstCommand = ScopeShape(ctx, disabledKey: "tenant");
        var namedFirstPlan = PrepareCommand(ctx, namedFirstCommand);
        var namedFirst = SqlText(namedFirstPlan);
        AssertStandardIr(namedFirstCommand);

        var namedSecondCommand = ScopeShape(ctx, disabledKey: "tenant");
        var namedSecondPlan = PrepareCommand(ctx, namedSecondCommand);
        var namedSecond = SqlText(namedSecondPlan);

        AssertStandardIr(namedSecondCommand);
        AssertSameIr(namedFirstCommand, namedSecondCommand);
        namedSecondPlan.Should().BeSameAs(namedFirstPlan,
            "a selectively disabled filter leaves the graph filter-free and shareable");
        namedSecond.Should().Be(namedFirst);
        namedSecond.Should().NotContain("TenantId");

        // control: with the filter active its predicate is part of the IR and of the SQL.
        ResetRecipeCache();
        var activeCommand = ScopeShape(ctx);
        var activeSql = PrepareSql(ctx, activeCommand);
        AssertStandardIr(activeCommand);
        activeSql.Should().Contain("TenantId = 1", "an active filter must be resolved into the prepared SQL");
    }

    /// <summary>
    /// AC02 negative. A filter that applies only to a JOIN, a CTE body or a set-operation operand is
    /// resolved into the whole graph's prepared IR and SQL — it is never bypassed or left to a
    /// value-free shortcut. Each case is differential against cache-disabled preparation.
    /// </summary>
    [Fact]
    public void StandardPreparation_FilterOnlyInJoinCteOrUnionSource_AppliesInPreparedSql()
    {
        using var ctx = CreateRecipeContext(1, RegisterScopeFilter);

        ResetRecipeCache();
        var joinShape = ctx.From<RecipePlainEntity>()
            .Join(ctx.From<RecipeScopeEntity>(), (a, b) => a.Id == b.Id)
            .Select(p => p.Item1.Id);
        var joinSql = PrepareSql(ctx, joinShape);
        AssertStandardIr(joinShape);
        joinSql.Should().Contain("TenantId = 1", "a filter on a joined source must be resolved into the SQL");
        var joinOracle = ctx.From<RecipePlainEntity>()
            .Join(ctx.From<RecipeScopeEntity>(), (a, b) => a.Id == b.Id)
            .Select(p => p.Item1.Id);
        PrepareSql(ctx, joinOracle, storeInCache: false).Should().Be(joinSql);
        AssertSameIr(joinShape, joinOracle);

        ResetRecipeCache();
        var cteBody = ctx.From<RecipeScopeEntity>().Where(x => x.Id > 1).Select(x => new { x.Id });
        var cteShape = ctx.With("ccorr201_recipe_cte", cteBody)
            .From("ccorr201_recipe_cte")
            .Select(t => t["id"].AsInt);
        var cteSql = PrepareSql(ctx, cteShape);
        AssertStandardIr(cteShape);
        cteSql.Should().Contain("TenantId = 1", "a filter inside a CTE body must be resolved into the SQL");
        var cteOracleBody = ctx.From<RecipeScopeEntity>().Where(x => x.Id > 1).Select(x => new { x.Id });
        var cteOracle = ctx.With("ccorr201_recipe_cte", cteOracleBody)
            .From("ccorr201_recipe_cte")
            .Select(t => t["id"].AsInt);
        PrepareSql(ctx, cteOracle, storeInCache: false).Should().Be(cteSql);
        AssertSameIr(cteShape, cteOracle);

        ResetRecipeCache();
        var unionShape = ctx.From<RecipePlainEntity>().Select(x => x.Id)
            .Union(ctx.From<RecipeScopeEntity>().Select(x => x.Id));
        var unionSql = PrepareSql(ctx, unionShape);
        AssertStandardIr(unionShape);
        unionSql.Should().Contain("TenantId = 1", "a filter on a set-operation operand must be resolved into the SQL");
        var unionOracle = ctx.From<RecipePlainEntity>().Select(x => x.Id)
            .Union(ctx.From<RecipeScopeEntity>().Select(x => x.Id));
        PrepareSql(ctx, unionOracle, storeInCache: false).Should().Be(unionSql);
        AssertSameIr(unionShape, unionOracle);
    }

    /// <summary>
    /// AC02. Filter resolution is part of the single standard preparation: it must not run as a
    /// separate metadata probe before preparation. The invocation count of two cached preparations
    /// must equal an independent cache-disabled preparation reference — exactly once per
    /// preparation in both routes — and every command carries the same IR (with its resolved
    /// filter) in both routes.
    /// </summary>
    [Fact]
    public void StandardPreparation_FilterFunctionRunsOncePerPreparation()
    {
        ResetRecipeCache();
        Volatile.Write(ref _ctxFilterInvocations, 0);
        QueryCommand<int>[] cachedCommands;
        using (var ctx = CreateRecipeContext(1, RegisterCountingFilter))
        {
            var first = CounterShape(ctx);
            var firstPlan = PrepareCommand(ctx, first);
            var second = CounterShape(ctx);
            var secondPlan = PrepareCommand(ctx, second);
            secondPlan.Should().BeSameAs(firstPlan, "the filtered shape still shares its cached plan");
            AssertStandardIr(first);
            AssertStandardIr(second);
            AssertSameIr(first, second);
            SqlText(firstPlan).Should().Contain("TenantId = 1");
            cachedCommands = [first, second];
        }
        var cached = Volatile.Read(ref _ctxFilterInvocations);
        cachedCommands.Should().HaveCount(2);

        ResetRecipeCache();
        Volatile.Write(ref _ctxFilterInvocations, 0);
        using (var fresh = CreateRecipeContext(1, RegisterCountingFilter))
        {
            var first = CounterShape(fresh);
            PrepareCommand(fresh, first, storeInCache: false);
            AssertStandardIr(first);
            AssertSameIr(cachedCommands[0], first);
            var second = CounterShape(fresh);
            PrepareCommand(fresh, second, storeInCache: false);
            AssertStandardIr(second);
            AssertSameIr(cachedCommands[1], second);
        }
        var ordinary = Volatile.Read(ref _ctxFilterInvocations);

        cached.Should().Be(2, "the filter function runs exactly once per preparation, never for a separate probe");
        cached.Should().Be(ordinary, "standard preparation must not add an invocation over cache-disabled preparation");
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
    /// CCORR-201 D01c. The raw-graph filter guard is defined fail-closed: a source whose effective
    /// entity type cannot be determined must be reported as filter-bearing, so
    /// <c>QueryFilterResolver.GetFilters(null, …)</c> returning an empty list must never be read as
    /// "no filters". The synthetic raw <c>TableAlias</c> source, by contrast, is a proven filter-free
    /// shape (it resolves no metadata by design, <c>QueryFilterResolver.cs:33-37</c>) and prepares
    /// through the standard route with a shared plan and unfiltered SQL.
    /// </summary>
    /// <remarks>
    /// Reachability is measured, not assumed: on a fresh command <c>_srcType</c> is always <c>null</c>
    /// (it is only assigned during preparation), so <c>RawShape.EntityType</c> is <c>null</c> for every
    /// captured graph and the effective type is taken from the projection parameter — which is always a
    /// concrete type through the public builder surface. The null-entity arm of the guard is therefore a
    /// defensive (fail-closed) arm; it is closed on the captured descriptor directly (standalone raw
    /// primitive), while the end-to-end behaviour is asserted through the standard preparation IR.
    /// </remarks>
    [Fact]
    public void StandardPreparation_NamedRawSource_SharesPlan_AndIndeterminableTypeStaysFailClosed()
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

        // End-to-end: the unfiltered shape prepares through standard IR, shares its plan, and the
        // SQL is unchanged.
        var firstCommand = GuardRawShape(ctx);
        var firstPlan = PrepareCommand(ctx, firstCommand);
        var first = SqlText(firstPlan);
        AssertStandardIr(firstCommand);

        var secondCommand = GuardRawShape(ctx);
        var secondPlan = PrepareCommand(ctx, secondCommand);
        var second = SqlText(secondPlan);

        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);
        secondPlan.Should().BeSameAs(firstPlan, "an unfiltered named raw source keeps its shared plan");
        second.Should().Be(first);
        second.Should().Contain("ccorr201_guard_raw");

        // Fail-closed arm: with no determinable effective entity type the graph is reported
        // filter-bearing, so no optimistic reuse of a value-free descriptor is ever derived from it;
        // standard preparation decides the semantics instead.
        var indeterminable = QueryCommand.CaptureRawShape(GuardRawShape(ctx))!;
        indeterminable.EntityType = null;
        indeterminable.Exp = null;
        QueryCommand.HasApplicableFiltersInRawGraph(indeterminable, ctx).Should().BeTrue(
            "an entity type that cannot be determined must be treated as filter-bearing (fail closed)");

        // The same query still prepares correctly through the cache-disabled route (differential oracle).
        using var fresh = CreateSqlServerContext();
        var ordinaryCommand = GuardRawShape(fresh);
        var ordinary = PrepareSql(fresh, ordinaryCommand, storeInCache: false);
        ordinary.Should().NotBeNullOrWhiteSpace();
        ordinary.Should().Contain("ccorr201_guard_raw");
        AssertStandardIr(ordinaryCommand);
        AssertSameIr(firstCommand, ordinaryCommand);
    }

    // --- Standard preparation: every command is prepared and carries IR; plans are shared by IR ----

    /// <summary>
    /// The Parameter placeholder shape prepares like every other command: the exact token stream
    /// proves the graph, the cached plan is shared, and every caller's command is prepared and
    /// carries the same IR. A third fresh command reuses the plan safely. A placeholder binds no
    /// captured value, so its capture slots and handles are empty.
    /// </summary>
    [Fact]
    public void StandardPreparation_ParameterShape_SharesPlanAndPreparesEveryCommand()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        QueryCommand<int> Build() => ctx.From<SimpleEntity>()
            .Where(x => x.Id == SqlFunctions.Parameter<int>(0)).Select(x => x.Id);

        var firstCommand = Build();
        var first = PrepareCommand(ctx, firstCommand);
        AssertStandardIr(firstCommand);
        CapturesOf(firstCommand).Should().BeEmpty("a parameter placeholder captures no closure value");
        HandlesOf(firstCommand).Should().BeEmpty();

        var secondCommand = Build();
        var second = PrepareCommand(ctx, secondCommand);
        second.Should().BeSameAs(first, "equivalent commands share the cached plan");
        second.DbCommand.CommandText.Should().Be(first.DbCommand.CommandText);
        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);

        var thirdCommand = Build();
        var third = PrepareCommand(ctx, thirdCommand);
        third.Should().BeSameAs(first, "a third fresh command reuses the same plan");
        AssertStandardIr(thirdCommand);
        AssertSameIr(firstCommand, thirdCommand);
    }

    [Fact]
    public void DirectRawHit_ExactComparisonDistinguishesSlotOperatorAndLiteral()
    {
        using var ctx = CreateSqlServerContext();
        var stored = QueryCommand.CaptureRawShape(ctx.From<SimpleEntity>()
            .Where(x => x.Id == SqlFunctions.Parameter<int>(0)).Select(x => x.Id))!;

        // Compare the streams directly, as if every candidate shared the same bucket.
        QueryCommand.CaptureRawShape(ctx.From<SimpleEntity>()
            .Where(y => y.Id == SqlFunctions.Parameter<int>(0)).Select(y => y.Id))!
            .MatchesStored(stored).Should().BeTrue();
        QueryCommand.CaptureRawShape(ctx.From<SimpleEntity>()
            .Where(x => x.Id == SqlFunctions.Parameter<int>(1)).Select(x => x.Id))!
            .MatchesStored(stored).Should().BeFalse();
        QueryCommand.CaptureRawShape(ctx.From<SimpleEntity>()
            .Where(x => x.Id != SqlFunctions.Parameter<int>(0)).Select(x => x.Id))!
            .MatchesStored(stored).Should().BeFalse();
        QueryCommand.CaptureRawShape(ctx.From<SimpleEntity>()
            .Where(x => x.Id == 0).Select(x => x.Id))!
            .MatchesStored(stored).Should().BeFalse();
    }

    [Fact]
    public void RawIdentity_IntComparison_PreservesOperatorOrderAndOperandKind()
    {
        using var ctx = CreateSqlServerContext();
        QueryCommand<int> Literal() => ctx.From<SimpleEntity>().Where(x => x.Id == 7).Select(x => x.Id);
        QueryCommand<int> Slot() => ctx.From<SimpleEntity>()
            .Where(x => x.Id == SqlFunctions.Parameter<int>(7)).Select(x => x.Id);
        var stored = QueryCommand.CaptureRawShape(Literal());
        stored.Should().NotBeNull();

        void Check(QueryCommand<int> command, bool expected)
        {
            var candidate = QueryCommand.CaptureRawShape(command);
            candidate.Should().NotBeNull();
            if (expected)
                candidate!.Fingerprint.Should().Be(stored!.Fingerprint);
            candidate!.Matches(stored!, command).Should().Be(expected);
            candidate.MatchesStored(stored!).Should().Be(expected);
        }

        Check(Literal(), true);
        Check(Slot(), false);
        Check(ctx.From<SimpleEntity>().Where(x => 7 == x.Id).Select(x => x.Id), false);
        Check(ctx.From<SimpleEntity>().Where(x => x.Id == 8).Select(x => x.Id), false);
        Check(ctx.From<SimpleEntity>().Where(x => x.Id == -7).Select(x => x.Id), false);
        Check(ctx.From<SimpleEntity>().Where(x => x.Id != 7).Select(x => x.Id), false);
    }

    [Fact]
    public void StandardPreparation_SameReceiver_BindsChangedFieldThroughSharedPlan()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var threshold = 10;
        QueryCommand<int> Build() => ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);

        var firstCommand = Build();
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(firstCommand, false, true, CancellationToken.None);
        first.Values.Should().Equal([10]);
        AssertStandardIr(firstCommand);
        CapturesOf(firstCommand).Should().ContainSingle();

        threshold = 99;
        var secondCommand = Build();
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(secondCommand, false, true, CancellationToken.None);
        second.Plan.Should().BeSameAs(first.Plan);
        second.Values.Should().Equal([99]);
        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);
        HandlesOf(secondCommand)[0].Should().BeSameAs(HandlesOf(firstCommand)[0],
            "both commands read the same live closure through their own capture slot");
        first.Values.Should().Equal([10], "the retained first invocation keeps its own value");
    }

    /// <summary>
    /// A different literal builds different IR: it neither matches nor shares the first command's
    /// plan, its own ordinary preparation compiles and caches a distinct plan, and a later
    /// equivalent command shares that second plan.
    /// </summary>
    [Fact]
    public void StandardPreparation_DifferentLiteral_BuildsItsOwnPlan()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var firstCommand = SimpleShape(ctx);
        var firstPlan = PrepareCommand(ctx, firstCommand);
        var first = SqlText(firstPlan);
        AssertStandardIr(firstCommand);

        var otherCommand = ctx.From<SimpleEntity>().Where(x => x.Id > 11).Select(x => x.Id);
        var secondPlan = PrepareCommand(ctx, otherCommand);
        var second = SqlText(secondPlan);
        second.Should().NotBe(first);
        second.Should().Contain("11");
        AssertStandardIr(otherCommand);
        AssertDifferentIr(firstCommand, otherCommand);
        secondPlan.Should().NotBeSameAs(firstPlan, "a different literal must not share the first plan");

        var repeatCommand = ctx.From<SimpleEntity>().Where(x => x.Id > 11).Select(x => x.Id);
        PrepareCommand(ctx, repeatCommand).Should().BeSameAs(secondPlan,
            "the second graph's own preparation is cached and shared");
        AssertSameIr(otherCommand, repeatCommand);
    }

    /// <summary>
    /// A sorted closure shape shares its plan like an unsorted one: preparation mutates the sort
    /// keys in place on each command, and each command's IR (built after that preparation) still
    /// matches, while the captured value is bound fresh per invocation.
    /// </summary>
    [Fact]
    public void StandardPreparation_SortedClosureShape_SharesPlanWithFreshValue()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var threshold = 10;
        QueryCommand<int> Build() => ctx.From<SimpleEntity>()
            .Where(x => x.Id > threshold).Select(x => x.Id).OrderBy(x => x).Limit(5);

        var firstCommand = Build();
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(firstCommand, false, true, CancellationToken.None);
        first.Values.Should().Equal([10]);
        AssertStandardIr(firstCommand);

        threshold = 42;
        var secondCommand = Build();
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(secondCommand, false, true, CancellationToken.None);
        second.Plan.Should().BeSameAs(first.Plan, "the sorted shape shares its cached plan");
        second.Values.Should().Equal([42]);
        second.Plan.DbCommand.CommandText.Should().Be(first.Plan.DbCommand.CommandText);
        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);
        first.Values.Should().Equal([10], "the retained first invocation keeps its own value");
    }

    // --- E3: widened shapes all prepare through standard IR and share their plans ---

    private static void AssertStandardReuse<T>(IDataContext ctx, Func<QueryCommand<T>> build, string? sqlFragment = null)
    {
        ResetRecipeCache();
        var firstCommand = build();
        var first = PrepareCommand(ctx, firstCommand);
        AssertStandardIr(firstCommand);

        var secondCommand = build();
        var second = PrepareCommand(ctx, secondCommand);
        second.Should().BeSameAs(first, "equivalent commands share the cached plan");
        if (sqlFragment is not null)
            second.DbCommand.CommandText.Should().ContainEquivalentOf(sqlFragment);
        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);

        var thirdCommand = build();
        PrepareCommand(ctx, thirdCommand).Should().BeSameAs(first, "a third fresh command shares the same plan");
        AssertStandardIr(thirdCommand);
        AssertSameIr(firstCommand, thirdCommand);

        // Plain set-operation / single-CTE shapes carry a nested body command, independently owned
        // per caller and prepared with its own IR; flat shapes have no nested body.
        var secondBody = NestedBody(secondCommand);
        var thirdBody = NestedBody(thirdCommand);
        if (secondBody is not null)
        {
            thirdBody.Should().NotBeNull("both callers prepare the nested body");
            secondBody.Should().NotBeSameAs(thirdBody, "each command owns its mutable nested command");
            secondBody.Should().NotBeSameAs(NestedBody(firstCommand), "a later command must not share the first caller's nested command");
            AssertStandardIr(secondBody);
            AssertStandardIr(thirdBody!);
            secondBody.ResetPreparation();
            secondBody.IsPrepared.Should().BeFalse();
            thirdBody!.IsPrepared.Should().BeTrue("resetting one caller's nested body must not reset another's");
        }
    }

    private static QueryCommand? NestedBody(QueryCommand command)
        => command.UnionQuery ?? (command.Ctes is { Count: 1 } ctes ? ctes[0].Query : null);

    private static void AssertPreparedPlanSharing<T>(IDataContext ctx, Func<QueryCommand<T>> build)
    {
        ResetRecipeCache();
        var firstCommand = build();
        var first = PrepareCommand(ctx, firstCommand);
        AssertStandardIr(firstCommand);

        var secondCommand = build();
        PrepareCommand(ctx, secondCommand).Should().BeSameAs(first);
        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);
    }

    private static void AssertCapturedStandardReuse(IDataContext ctx, Func<QueryCommand<int>> build, int firstValue, int secondValue, Action change)
    {
        ResetRecipeCache();
        var firstCommand = build();
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(firstCommand, false, true, CancellationToken.None);
        first.Values.Should().Equal([firstValue]);
        AssertStandardIr(firstCommand);
        CapturesOf(firstCommand).Should().ContainSingle("the captured threshold is one capture slot");

        change();
        var secondCommand = build();
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(secondCommand, false, true, CancellationToken.None);
        second.Plan.Should().BeSameAs(first.Plan);
        second.Values.Should().Equal([secondValue], "the shared plan binds the fresh capture");
        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);
        first.Values.Should().Equal([firstValue], "the retained first invocation keeps its own value");
    }

    [Fact]
    public void StandardPreparation_WidenedClosureFreeShapes_SharePlanAndIr()
    {
        using var ctx = CreateSqlServerContext();
        AssertStandardReuse(ctx, () => JoinShape(ctx), "join");
        AssertStandardReuse(ctx, () => SortedPageShape(ctx), "order by");
        AssertStandardReuse(ctx, () => GroupCountShape(ctx), "group by");
        AssertStandardReuse(ctx, () => SetOperationShape(ctx, except: true), "except");
        AssertStandardReuse(ctx, () => SetOperationShape(ctx, except: false), "intersect");
    }

    [Fact]
    public void StandardPreparation_CapturedWidenedAndSetOperandShapes_BindFreshValuesThroughSharedPlan()
    {
        using var ctx = CreateSqlServerContext();
        var threshold = 10;
        AssertCapturedStandardReuse(ctx, () => ctx.From<SimpleEntity>()
            .Join<SimpleEntity>((a, b) => a.Id == b.Id && b.Id > threshold).Select(p => p.Item1.Id), 10, 99, () => threshold = 99);
        threshold = 10;
        AssertCapturedStandardReuse(ctx, () => ctx.From<SimpleEntity>()
            .Where(x => x.Id > threshold).Select(x => x.Id).OrderBy(x => x).Limit(5), 10, 42, () => threshold = 42);
        threshold = 0;
        AssertCapturedStandardReuse(ctx, () => ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id)
            .Except(ctx.From<SimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id)), 0, 99, () => threshold = 99);
    }

    [Fact]
    public void StandardPreparation_NonPlainShapes_SharePlanAndIr()
    {
        using var ctx = CreateSqlServerContext();
        AssertPreparedPlanSharing(ctx, () => DistinctShape(ctx));
        AssertPreparedPlanSharing(ctx, () => GroupHavingShape(ctx));
        AssertPreparedPlanSharing(ctx, () => ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => x.Id)
            .UnionAll(ctx.From<SimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id)));
        AssertPreparedPlanSharing(ctx, () => ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => x.Id)
            .Except(ctx.From<SimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id).Distinct()));
    }

    [Fact]
    public void ProbeView_WidenedJoinShape_BorrowsArraysAndDetachesWithoutLosingClosures()
    {
        using var ctx = CreateSqlServerContext();
        var joinCommand = JoinShape(ctx);
        QueryCommand.RawShape? owned = null;
        JoinExpression[]? borrowed = null;
        try
        {
            var view = QueryCommand.CaptureRawShapeViewForProbe(joinCommand, out var attempted);
            attempted.Should().BeTrue();
            view.Should().NotBeNull();
            view!.StructuralClosureMarkers.Should().BeFalse();
            view.DirectClosureFreeOnly.Should().BeTrue();
            (view.Closures is null or { Length: 0 }).Should().BeTrue();
            borrowed = view.Joins;
            ((object)borrowed!).Should().BeSameAs((object)joinCommand.Joins!);
            owned = view.ToOwnedProbeShape();
        }
        finally { QueryCommand.ReleaseRawShapeView(); }

        ((object)owned!.Joins!).Should().NotBeSameAs((object)borrowed!);
        owned.Joins![0].Should().BeSameAs(joinCommand.Joins![0]);
        owned.Matches(QueryCommand.CaptureRawShape(JoinShape(ctx))!, joinCommand).Should().BeTrue();

        var threshold = 10;
        var captured = ctx.From<SimpleEntity>()
            .Join<SimpleEntity>((a, b) => a.Id == b.Id && b.Id > threshold).Select(p => p.Item1.Id);
        QueryCommand.RawShape? capturedOwned = null;
        object? receiver = null, token = null;
        try
        {
            var view = QueryCommand.CaptureRawShapeViewForProbe(captured, out _);
            view!.Handles.Should().HaveCount(1);
            receiver = view.Handles![0];
            token = view.Closures![0];
            capturedOwned = view.ToOwnedProbeShape();
        }
        finally { QueryCommand.ReleaseRawShapeView(); }

        capturedOwned!.Handles![0].Should().BeSameAs(receiver, "conversion must not lose the captured receiver");
        capturedOwned.Closures![0].Should().BeSameAs(token);
    }

    /// <summary>
    /// Reentrancy: a captured getter that itself prepares a query on the same thread runs while the
    /// outer preparation reads the slot. The nested preparation builds its own IR and shares its
    /// plan, and the outer command's retained handles keep the outer bind correct with the fresh
    /// value — the nested work must not disturb the outer command's IR, plan or values.
    /// </summary>
    [Fact]
    public void StandardPreparation_ReentrantGetter_DuringBind_KeepsOuterBindAndFreshValue()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();
        var holder = new ReentrantThresholdHolder { Context = ctx };

        QueryCommand<int> Build() => ctx.From<SimpleEntity>().Where(x => x.Id > holder.Threshold).Select(x => x.Id);

        var firstCommand = Build();
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(firstCommand, false, true, CancellationToken.None);
        first.Values.Should().Equal([10]);
        AssertStandardIr(firstCommand);
        CapturesOf(firstCommand).Should().ContainSingle("the holder property read is one capture slot");
        holder.NestedSql.Should().NotBeNullOrWhiteSpace("the nested query prepared during the first getter read");
        holder.NestedSql.Should().Contain("5");

        holder.Value = 99;
        holder.NestedSql = null;
        var readsBefore = holder.Reads;
        var secondCommand = Build();
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(secondCommand, false, true, CancellationToken.None);

        second.Plan.Should().BeSameAs(first.Plan);
        second.Values.Should().Equal([99], "the outer bind reads the fresh value even though the getter ran a nested query");
        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);
        (holder.Reads - readsBefore).Should().Be(1,
            "the outer preparation reads the captured slot exactly once; the nested preparation does not re-read the outer getter");
        holder.NestedSql.Should().NotBeNullOrWhiteSpace("the nested query prepared correctly during the outer bind");
        holder.NestedSql.Should().Contain("5");
        first.Values.Should().Equal([10], "the retained first invocation keeps its own value");
    }

    /// <summary>One helper call site: every invocation captures a fresh receiver of the same closure type.</summary>
    private static QueryCommand<int> CapturedScalarShape(IDataContext ctx, int threshold)
        => ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);

    /// <summary>
    /// Two fresh commands over DISTINCT closure receiver instances of the same type build the same
    /// standard IR and share the plan, while each binds its own receiver's value through its own
    /// capture slot — and both callers are fully prepared with their own retained IR.
    /// </summary>
    [Fact]
    public void StandardPreparation_DistinctReceivers_BindCorrectValuesThroughSharedPlan()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var firstCommand = CapturedScalarShape(ctx, 10);
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(firstCommand, false, true, CancellationToken.None);
        first.Values.Should().Equal([10]);
        AssertStandardIr(firstCommand);
        CapturesOf(firstCommand).Should().ContainSingle();
        HandlesOf(firstCommand).Should().ContainSingle();

        var secondCommand = CapturedScalarShape(ctx, 99);
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(secondCommand, false, true, CancellationToken.None);
        second.Plan.Should().BeSameAs(first.Plan, "the same IR serves the shared cached plan");
        second.Values.Should().Equal([99], "the bind reads the second receiver's own field, not the first");
        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);
        HandlesOf(secondCommand)[0].Should().NotBeSameAs(HandlesOf(firstCommand)[0],
            "each command owns its receiver handle; the distinct receivers are not aliased");
        ((object)HandlesOf(secondCommand)).Should().NotBeSameAs((object)HandlesOf(firstCommand),
            "each command retains its own handles array");

        var thirdCommand = CapturedScalarShape(ctx, 7);
        var third = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(thirdCommand, false, true, CancellationToken.None);
        third.Plan.Should().BeSameAs(first.Plan);
        third.Values.Should().Equal([7], "each fresh receiver binds its own current field value");
        second.Values.Should().Equal([99], "a later preparation must not overwrite a pending invocation");
        AssertStandardIr(thirdCommand);
        AssertSameIr(firstCommand, thirdCommand);
        HandlesOf(thirdCommand)[0].Should().NotBeSameAs(HandlesOf(secondCommand)[0]);
    }

    private sealed class ThresholdPropertyHolder
    {
        public int Threshold { get; set; }
    }

    private static QueryCommand<int> PropertyCapturedShape(IDataContext ctx, ThresholdPropertyHolder holder)
        => ctx.From<SimpleEntity>().Where(x => x.Id > holder.Threshold).Select(x => x.Id);

    /// <summary>
    /// A captured PROPERTY read (getter, two-level path) is one capture slot in the standard IR:
    /// distinct receivers build the same IR and share the plan, while each command binds its own
    /// receiver's current value through its own handles.
    /// </summary>
    [Fact]
    public void StandardPreparation_PropertyCapture_DistinctReceiversSharePlanWithOwnValues()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var firstHolder = new ThresholdPropertyHolder { Threshold = 10 };
        var firstCommand = PropertyCapturedShape(ctx, firstHolder);
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            firstCommand, false, true, CancellationToken.None);
        first.Values.Should().Equal([10]);
        AssertStandardIr(firstCommand);
        CapturesOf(firstCommand).Should().ContainSingle("the property read is one capture slot");
        HandlesOf(firstCommand).Should().ContainSingle();

        var secondHolder = new ThresholdPropertyHolder { Threshold = 99 };
        var secondCommand = PropertyCapturedShape(ctx, secondHolder);
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            secondCommand, false, true, CancellationToken.None);
        second.Values.Should().Equal([99], "the shared plan binds the second receiver's own value");
        second.Plan.Should().BeSameAs(first.Plan, "the same property-capture IR serves the shared plan");
        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);
        HandlesOf(secondCommand)[0].Should().NotBeSameAs(HandlesOf(firstCommand)[0],
            "each command owns its receiver handle");
        first.Values.Should().Equal([10], "the retained first invocation keeps its own value");
    }

    private static QueryCommand<int> TwoCapturedScalarsShape(IDataContext ctx, int low, int high)
        => ctx.From<SimpleEntity>().Where(x => x.Id > low && x.Id < high).Select(x => x.Id);

    /// <summary>
    /// Two captured scalars (compound condition) are two capture slots in the standard IR: distinct
    /// receivers build the same IR and share the plan, while each command binds both of its own
    /// receivers' current values.
    /// </summary>
    [Fact]
    public void StandardPreparation_TwoCaptures_DistinctReceiversSharePlanWithOwnValues()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var firstCommand = TwoCapturedScalarsShape(ctx, 0, 10);
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(firstCommand, false, true, CancellationToken.None);
        first.Values.Should().Equal([0, 10]);
        AssertStandardIr(firstCommand);
        CapturesOf(firstCommand).Should().HaveCount(2, "both scalars are capture slots");
        HandlesOf(firstCommand).Should().HaveCount(2);

        var secondCommand = TwoCapturedScalarsShape(ctx, 5, 50);
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(secondCommand, false, true, CancellationToken.None);
        second.Values.Should().Equal([5, 50], "the shared plan binds the second call's own captures");
        second.Plan.Should().BeSameAs(first.Plan, "the same two-capture IR serves the shared plan");
        AssertStandardIr(secondCommand);
        AssertSameIr(firstCommand, secondCommand);
        HandlesOf(secondCommand)[0].Should().NotBeSameAs(HandlesOf(firstCommand)[0],
            "each command owns its receiver handles");
        ((object)HandlesOf(secondCommand)).Should().NotBeSameAs((object)HandlesOf(firstCommand),
            "each command retains its own handles array");
        first.Values.Should().Equal([0, 10], "the retained first invocation keeps its own values");
    }

    /// <summary>
    /// Structural probe-view lease regression: a single-field structural capture reuses the
    /// borrowed view's single-element closure/handle arrays across probes (no per-hit 32 B
    /// arrays), releasing the view clears the leased elements, a reentrant view probe is rejected
    /// without disturbing the lease, and the owned miss conversion (<c>ToOwnedProbeShape</c>)
    /// detaches its own copies so later probes never overwrite the owned receiver identity.
    /// </summary>
    [Fact]
    public void StructuralProbeView_SingleArraysAreLeasedClearedAndDetachedOnOwnership()
    {
        using var ctx = CreateSqlServerContext();

        object?[]? firstClosures = null;
        object?[]? firstHandles = null;
        object? firstToken = null;
        object? firstReceiver = null;
        QueryCommand.RawShape? owned = null;
        try
        {
            var firstView = QueryCommand.CaptureRawShapeViewForProbe(CapturedScalarShape(ctx, 10), out var attempted);
            attempted.Should().BeTrue();
            firstView.Should().NotBeNull();
            firstView!.StructuralClosureMarkers.Should().BeTrue(
                "the single scalar field capture is the structural direct shape");
            firstClosures = firstView.Closures;
            firstHandles = firstView.Handles;
            firstHandles.Should().NotBeNull();
            firstHandles!.Should().HaveCount(1);
            firstToken = firstClosures![0];
            firstReceiver = firstHandles[0];
            firstReceiver.Should().NotBeNull();
            owned = firstView.ToOwnedProbeShape();
        }
        finally
        {
            QueryCommand.ReleaseRawShapeView();
        }

        firstHandles![0].Should().BeNull("releasing the probe view clears the leased handle");
        firstClosures![0].Should().BeNull("releasing the probe view clears the leased closure token");
        owned.Should().NotBeNull();
        ((object)owned!.Handles!).Should().NotBeSameAs(firstHandles,
            "the owned miss copy detaches from the leased arrays");
        ((object)owned.Closures!).Should().NotBeSameAs(firstClosures);
        owned.Handles![0].Should().BeSameAs(firstReceiver, "the owned copy keeps the exact receiver identity");
        owned.Closures![0].Should().BeSameAs(firstToken, "the owned copy keeps the exact closure token");

        object?[]? secondClosures = null;
        object?[]? secondHandles = null;
        object? secondReceiver = null;
        try
        {
            var secondView = QueryCommand.CaptureRawShapeViewForProbe(CapturedScalarShape(ctx, 99), out _);
            secondView.Should().NotBeNull();
            secondView!.StructuralClosureMarkers.Should().BeTrue();
            secondClosures = secondView.Closures;
            secondHandles = secondView.Handles;
            secondReceiver = secondHandles![0];
            ((object)secondHandles!).Should().BeSameAs(firstHandles,
                "the structural probe reuses the view's leased single-element handle array");
            ((object)secondClosures!).Should().BeSameAs(firstClosures,
                "the structural probe reuses the view's leased single-element closure array");
            secondReceiver.Should().NotBeSameAs(firstReceiver, "each probe carries its own fresh receiver");

            var nested = QueryCommand.CaptureRawShapeViewForProbe(CapturedScalarShape(ctx, 7), out var nestedAttempted);
            nested.Should().BeNull("a reentrant probe cannot take the leased view");
            nestedAttempted.Should().BeFalse();
            secondHandles[0].Should().BeSameAs(secondReceiver,
                "the rejected reentrant probe must not overwrite the leased element");
            owned.Handles![0].Should().BeSameAs(firstReceiver,
                "later probes never overwrite the detached owned copy");
        }
        finally
        {
            QueryCommand.ReleaseRawShapeView();
        }

        secondHandles![0].Should().BeNull("releasing the second probe clears the leased handle again");
        secondClosures![0].Should().BeNull("releasing the second probe clears the leased closure token again");
    }

    /// <summary>
    /// The reusable single-element arrays are structural-only: a non-structural (exact-identity)
    /// probe view keeps allocating fresh closure/handle arrays per probe, so the fallback keeps
    /// its exact per-probe receiver identities.
    /// </summary>
    [Fact]
    public void ProbeView_NonStructuralCapture_AllocatesFreshExactArrays()
    {
        using var ctx = CreateSqlServerContext();

        object?[]? firstHandles = null;
        try
        {
            var firstView = QueryCommand.CaptureRawShapeViewForProbe(TwoCapturedScalarsShape(ctx, 0, 10), out var attempted);
            attempted.Should().BeTrue();
            firstView.Should().NotBeNull();
            firstView!.StructuralClosureMarkers.Should().BeFalse("two captures are outside the structural proof");
            firstHandles = firstView.Handles;
            firstHandles.Should().NotBeNull();
            firstHandles!.Should().HaveCount(2);
        }
        finally
        {
            QueryCommand.ReleaseRawShapeView();
        }

        object?[]? secondHandles = null;
        try
        {
            var secondView = QueryCommand.CaptureRawShapeViewForProbe(TwoCapturedScalarsShape(ctx, 5, 50), out _);
            secondView.Should().NotBeNull();
            secondHandles = secondView.Handles;
        }
        finally
        {
            QueryCommand.ReleaseRawShapeView();
        }

        ((object)secondHandles!).Should().NotBeSameAs(firstHandles,
            "only structural single-field probes reuse the leased single-element arrays");
    }

    private sealed class ReentrantThresholdHolder
    {
        private int _value = 10;

        internal IDataContext Context = null!;

        internal string? NestedSql;

        internal int Reads;

        internal int Value
        {
            set => _value = value;
        }

        public int Threshold
        {
            get
            {
                Reads++;
                var nested = Context.From<SimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id);
                var prepared = ((DataContext)Context).GetPreparedQueryCommand(
                    nested, createEnumerator: false, storeInCache: true, CancellationToken.None);
                NestedSql = BoundQueryInvocation<int>.GetPlan(prepared)!.DbCommand.CommandText;
                return _value;
            }
        }
    }

    // --- Owned probe recycling: structural lease, nested isolation, published exclusion ---
    /// <summary>Recycling another owned descriptor must not clear the active structural lease's handles.</summary>
    [Fact]
    public void OwnedProbeRecycling_StructuralLeaseSurvivesRecyclingAnotherOwnedDescriptor()
    {
        using var ctx = CreateSqlServerContext();
        QueryCommand.RawShape? view = null;
        try
        {
            view = QueryCommand.CaptureRawShapeViewForProbe(CapturedScalarShape(ctx, 10), out var attempted);
            attempted.Should().BeTrue();
            view.Should().NotBeNull();
            view!.StructuralClosureMarkers.Should().BeTrue();
            var handles = view.Handles;
            var closures = view.Closures;
            handles.Should().NotBeNull();
            var receiver = handles![0];
            receiver.Should().NotBeNull();
            var token = closures![0];
            var owned = QueryCommand.CaptureRawShapeForProbe(SimpleShape(ctx));
            owned.Should().NotBeNull();
            QueryCommand.RawShape.RecycleOwnedProbeShape(owned);
            owned!.Exp.Should().BeNull("recycling clears the owned descriptor");
            handles[0].Should().BeSameAs(receiver, "the active lease's handles survive an owned return");
            closures![0].Should().BeSameAs(token, "the active lease's closure token survives an owned return");
        }
        finally
        {
            QueryCommand.ReleaseRawShapeView();
        }
    }

    /// <summary>Held nested descriptors are not overwritten by a second nested capture; a returned tree refills.</summary>
    [Fact]
    public void OwnedProbeRecycling_NestedDescriptorsStayIsolatedAndRefillAfterReturn()
    {
        using var ctx = CreateSqlServerContext();
        var unionCommand = SetOperationShape(ctx, except: true);
        var held = QueryCommand.CaptureRawShapeForProbe(unionCommand);
        held.Should().NotBeNull();
        var heldUnion = held!.Union;
        heldUnion.Should().NotBeNull();
        heldUnion!.Should().NotBeSameAs(held);
        var heldExp = heldUnion.Exp;
        heldExp.Should().NotBeNull();
        var cteCommand = CteShape(ctx);
        var other = QueryCommand.CaptureRawShapeForProbe(cteCommand);
        other.Should().NotBeNull();
        other!.Ctes.Should().NotBeNull();
        other.Ctes![0].Body.Should().NotBeSameAs(other);
        other.Ctes[0].Body.Should().NotBeSameAs(heldUnion);
        heldUnion.Exp.Should().BeSameAs(heldExp, "a second nested capture must not overwrite the held operand");
        held!.Matches(QueryCommand.CaptureRawShape(SetOperationShape(ctx, except: true))!, unionCommand).Should().BeTrue();
        other.Matches(QueryCommand.CaptureRawShape(CteShape(ctx))!, cteCommand).Should().BeTrue();
        QueryCommand.RawShape.RecycleOwnedProbeShape(held);
        held!.Union.Should().BeNull();
        heldUnion.Exp.Should().BeNull("returning the tree clears the nested operand too");
        var freshCommand = SetOperationShape(ctx, except: true);
        var fresh = QueryCommand.CaptureRawShapeForProbe(freshCommand);
        fresh.Should().NotBeNull();
        fresh!.Union.Should().NotBeNull();
        fresh.Union!.Should().NotBeSameAs(fresh);
        fresh!.Matches(QueryCommand.CaptureRawShape(SetOperationShape(ctx, except: true))!, freshCommand).Should().BeTrue();
    }

    /// <summary>
    /// Retained shape ownership: the first command's packed IR survives later preparations
    /// untouched (warm hits build their own IR and share the plan; nothing is recycled into the
    /// retained snapshot), and after a cache Clear the next preparation recompiles with identical
    /// IR and SQL and caches its plan again.
    /// </summary>
    [Fact]
    public void StandardPreparation_RetainedIrSurvivesWarmHits_AndClearRecompiles()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var firstCommand = CteShape(ctx);
        var firstPlan = PrepareCommand(ctx, firstCommand);
        var firstSql = SqlText(firstPlan);
        AssertStandardIr(firstCommand);
        var retainedShape = firstCommand.Prep!.Analysis!.Shape!;
        var retainedFingerprint = retainedShape.Fingerprint;

        for (var i = 0; i < 3; i++)
        {
            var warmCommand = CteShape(ctx);
            PrepareCommand(ctx, warmCommand).Should().BeSameAs(firstPlan, "warm hits share the cached plan");
            AssertStandardIr(warmCommand);
            AssertSameIr(firstCommand, warmCommand);
            SqlText(firstPlan).Should().Be(firstSql, "warm hits must never disturb the retained plan");
        }

        retainedShape.Fingerprint.Should().Be(retainedFingerprint,
            "the retained packed shape is not recycled or overwritten by warm hits");
        retainedShape.Matches(retainedShape).Should().BeTrue();

        var laterCommand = CteShape(ctx);
        PrepareCommand(ctx, laterCommand).Should().BeSameAs(firstPlan);
        AssertSameIr(firstCommand, laterCommand);

        QueryPlanStore.Clear();
        var afterClearCommand = CteShape(ctx);
        var afterClearPlan = PrepareCommand(ctx, afterClearCommand);
        AssertStandardIr(afterClearCommand);
        AssertSameIr(firstCommand, afterClearCommand);
        afterClearPlan.Should().NotBeSameAs(firstPlan, "Clear drops the alias; the next preparation recompiles");
        SqlText(afterClearPlan).Should().Be(firstSql);

        var afterClearSecondCommand = CteShape(ctx);
        PrepareCommand(ctx, afterClearSecondCommand).Should().BeSameAs(afterClearPlan,
            "the recompiled plan is cached again");
        AssertSameIr(afterClearCommand, afterClearSecondCommand);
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
