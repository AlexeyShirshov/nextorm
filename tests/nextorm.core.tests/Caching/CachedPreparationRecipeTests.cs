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
    /// The negative case for <see cref="PreparedPlanComparer"/>: it compares only the prepared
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
    public void Recipe_SinglePlainCte_ServesHolderDirectly()
    {
        using var ctx = CreateSqlServerContext();
        AssertDirect(ctx, () => CteShape(ctx), "recent");
    }

    [Fact]
    public void Recipe_RecursiveCte_DoesNotServeHolderDirectly()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var first = PrepareSql(ctx, RecursiveCteShape(ctx));
        QueryPlanner.RecipePublishes.Should().Be(1);

        var command = RecursiveCteShape(ctx);
        PrepareSql(ctx, command).Should().Be(first);
        QueryPlanner.RecipeReuses.Should().Be(1, "the recursive shape keeps the staged route");
        command.IsPrepared.Should().BeTrue("a staged hit adopts prepared state, unlike a direct hit");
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
    /// The warm staged hit transfers the leased probe view itself (no clone). The next probe on this
    /// thread rents the recycled descriptor, so it must not alias the transferred shape: a different
    /// raw graph builds its own plan, and the captured graph still binds its fresh value afterwards.
    /// The negated projection keeps the shape non-structural, which is the transfer-eligible form.
    /// </summary>
    [Fact]
    public void Recipe_TransferredProbeView_DoesNotAliasNextProbe()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();
        var threshold = 10;
        QueryCommand<int> CapturedShape()
            => ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => -x.Id);

        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedShape(), false, true, CancellationToken.None);
        first.Values.Should().Equal([10]);
        QueryPlanner.RecipePublishes.Should().Be(1);

        threshold = 99;
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedShape(), false, true, CancellationToken.None);
        second.Values.Should().Equal([99], "the warm hit must bind the fresh capture");
        QueryPlanner.RecipeReuses.Should().Be(1);

        var different = PrepareSql(ctx, ctx.From<SimpleEntity>().Where(x => x.Id > 11).Select(x => -x.Id));
        different.Should().Contain("11");
        QueryPlanner.RecipeReuses.Should().Be(1, "a different raw graph must not alias the transferred probe");

        threshold = 42;
        var fourth = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedShape(), false, true, CancellationToken.None);
        fourth.Values.Should().Equal([42]);
        QueryPlanner.RecipeReuses.Should().Be(2);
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

    // --- Direct raw hit (probe view, no staging, no temporary plan key) ----------------------------

    /// <summary>
    /// The Parameter placeholder shape is served by the direct raw hit: the exact token stream
    /// proves the graph, the compiled holder is returned as-is, and the caller's command is not
    /// staged into prepared state. A third fresh command reuses the same view slot safely.
    /// </summary>
    [Fact]
    public void DirectRawHit_ParameterShape_ServesHolderWithoutPreparingCaller()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        QueryCommand<int> Build() => ctx.From<SimpleEntity>()
            .Where(x => x.Id == SqlFunctions.Parameter<int>(0)).Select(x => x.Id);

        var firstCommand = Build();
        var first = PrepareCommand(ctx, firstCommand);
        QueryPlanner.RecipePublishes.Should().Be(1);
        firstCommand.IsPrepared.Should().BeTrue("the publishing miss prepares its own command ordinarily");

        var secondCommand = Build();
        var second = PrepareCommand(ctx, secondCommand);
        second.Should().BeSameAs(first, "the direct raw hit serves the published holder");
        second.DbCommand.CommandText.Should().Be(first.DbCommand.CommandText);
        secondCommand.IsPrepared.Should().BeFalse(
            "the direct hit must not stage prepared state (or build a temporary plan key) onto the caller");
        QueryPlanner.RecipeReuses.Should().Be(1);

        var thirdCommand = Build();
        var third = PrepareCommand(ctx, thirdCommand);
        third.Should().BeSameAs(first, "the reused probe view is overwritten cleanly for the next fresh command");
        thirdCommand.IsPrepared.Should().BeFalse();
        QueryPlanner.RecipeReuses.Should().Be(2);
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
    public void DirectRawHit_SameReceiver_BindsChangedField()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var threshold = 10;
        QueryCommand<int> Build() => ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);

        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(Build(), false, true, CancellationToken.None);
        first.Values.Should().Equal([10]);
        QueryPlanner.RecipePublishes.Should().Be(1);

        threshold = 99;
        var secondCommand = Build();
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(secondCommand, false, true, CancellationToken.None);
        second.Plan.Should().BeSameAs(first.Plan);
        second.Values.Should().Equal([99]);
        secondCommand.IsPrepared.Should().BeFalse();
        QueryPlanner.RecipeReuses.Should().Be(1);
    }

    /// <summary>
    /// The view-to-owned conversion on a miss publishes exactly the descriptor the owned probe used
    /// to publish: a different literal neither matches the first holder nor is served directly, and
    /// its own ordinary preparation publishes a second candidate.
    /// </summary>
    [Fact]
    public void DirectRawMiss_DifferentLiteral_DoesNotShareHolderAndPublishesItsOwnCandidate()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var first = PrepareSql(ctx, SimpleShape(ctx));
        QueryPlanner.RecipePublishes.Should().Be(1);

        var otherCommand = ctx.From<SimpleEntity>().Where(x => x.Id > 11).Select(x => x.Id);
        var second = PrepareSql(ctx, otherCommand);
        second.Should().NotBe(first);
        second.Should().Contain("11");
        otherCommand.IsPrepared.Should().BeTrue("a raw miss keeps the ordinary preparation route");
        QueryPlanner.RecipeReuses.Should().Be(0);
        QueryPlanner.RecipePublishes.Should().Be(2, "the miss converts the view to an owned descriptor and publishes it");
    }

    /// <summary>
    /// A sorted closure shape still reuses after the view conversion: sorting arrays are borrowed by
    /// the view and cloned into the owned descriptor before preparation mutates them in place.
    /// </summary>
    [Fact]
    public void DirectRawHit_SortedClosureShape_StillReusesWithFreshValue()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var threshold = 10;
        QueryCommand<int> Build() => ctx.From<SimpleEntity>()
            .Where(x => x.Id > threshold).Select(x => x.Id).OrderBy(x => x).Limit(5);

        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(Build(), false, true, CancellationToken.None);
        first.Values.Should().Equal([10]);
        QueryPlanner.RecipePublishes.Should().Be(1);

        threshold = 42;
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(Build(), false, true, CancellationToken.None);
        QueryPlanner.RecipeReuses.Should().Be(1, "the sorted shape reuses its published candidate");
        second.Plan.Should().BeSameAs(first.Plan);
        second.Values.Should().Equal([42]);
        second.Plan.DbCommand.CommandText.Should().Be(first.Plan.DbCommand.CommandText);
    }

    // --- E3: widened closure-free direct hits ---

    private static void AssertDirect<T>(IDataContext ctx, Func<QueryCommand<T>> build, string? sqlFragment = null)
    {
        ResetRecipeCache();
        var firstCommand = build();
        var first = PrepareCommand(ctx, firstCommand);
        QueryPlanner.RecipePublishes.Should().Be(1);
        firstCommand.IsPrepared.Should().BeTrue();
        var secondCommand = build();
        var second = PrepareCommand(ctx, secondCommand);
        second.Should().BeSameAs(first);
        if (sqlFragment is not null)
            second.DbCommand.CommandText.Should().ContainEquivalentOf(sqlFragment);
        secondCommand.IsPrepared.Should().BeFalse("a closure-free direct hit stages nothing onto the caller");
        var thirdCommand = build();
        PrepareCommand(ctx, thirdCommand).Should().BeSameAs(first, "probe reuse/recycling must not disturb the published holder");
        thirdCommand.IsPrepared.Should().BeFalse();
        QueryPlanner.RecipeReuses.Should().Be(2);

        // Proven plain set-operation / single-CTE direct hits restore only the nested body,
        // independently owned per caller; flat shapes have no nested body to restore.
        var secondBody = NestedBody(secondCommand);
        var thirdBody = NestedBody(thirdCommand);
        if (secondBody is not null)
        {
            thirdBody.Should().NotBeNull("both direct callers restore the nested body");
            secondBody.Should().NotBeSameAs(thirdBody, "a direct hit must own its mutable nested command");
            secondBody.Should().NotBeSameAs(NestedBody(firstCommand), "a direct hit must not share the first caller's nested command");
            secondBody.IsPrepared.Should().BeTrue("a direct hit restores the prepared nested body without staging the outer command");
            thirdBody!.IsPrepared.Should().BeTrue("a direct hit restores the prepared nested body without staging the outer command");
            secondBody.ResetPreparation();
            secondBody.IsPrepared.Should().BeFalse();
            thirdBody.IsPrepared.Should().BeTrue("resetting one caller's nested body must not reset another's");
        }
    }

    private static QueryCommand? NestedBody(QueryCommand command)
        => command.UnionQuery ?? (command.Ctes is { Count: 1 } ctes ? ctes[0].Query : null);

    private static void AssertStaged<T>(IDataContext ctx, Func<QueryCommand<T>> build)
    {
        ResetRecipeCache();
        var first = PrepareCommand(ctx, build());
        var secondCommand = build();
        PrepareCommand(ctx, secondCommand).Should().BeSameAs(first);
        secondCommand.IsPrepared.Should().BeTrue("outside the direct guard: the staged route prepares the caller");
    }

    private static void AssertCapturedStaged(IDataContext ctx, Func<QueryCommand<int>> build, int firstValue, int secondValue, Action change)
    {
        ResetRecipeCache();
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(build(), false, true, CancellationToken.None);
        first.Values.Should().Equal([firstValue]);
        change();
        var secondCommand = build();
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(secondCommand, false, true, CancellationToken.None);
        second.Plan.Should().BeSameAs(first.Plan);
        second.Values.Should().Equal([secondValue]);
        secondCommand.IsPrepared.Should().BeTrue("captured widened/set shapes keep the staged route");
    }

    [Fact]
    public void DirectRawHit_WidenedClosureFreeShapes_ServeHolderWithoutPreparingCaller()
    {
        using var ctx = CreateSqlServerContext();
        AssertDirect(ctx, () => JoinShape(ctx), "join");
        AssertDirect(ctx, () => SortedPageShape(ctx), "order by");
        AssertDirect(ctx, () => GroupCountShape(ctx), "group by");
        AssertDirect(ctx, () => SetOperationShape(ctx, except: true), "except");
        AssertDirect(ctx, () => SetOperationShape(ctx, except: false), "intersect");
    }

    [Fact]
    public void DirectRawHit_CapturedWidenedAndSetOperandShapes_KeepStagedRouteWithFreshValues()
    {
        using var ctx = CreateSqlServerContext();
        var threshold = 10;
        AssertCapturedStaged(ctx, () => ctx.From<SimpleEntity>()
            .Join<SimpleEntity>((a, b) => a.Id == b.Id && b.Id > threshold).Select(p => p.Item1.Id), 10, 99, () => threshold = 99);
        threshold = 10;
        AssertCapturedStaged(ctx, () => ctx.From<SimpleEntity>()
            .Where(x => x.Id > threshold).Select(x => x.Id).OrderBy(x => x).Limit(5), 10, 42, () => threshold = 42);
        threshold = 0;
        AssertCapturedStaged(ctx, () => ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id)
            .Except(ctx.From<SimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id)), 0, 99, () => threshold = 99);
    }

    [Fact]
    public void DirectHit_NonPlainShapes_KeepTheStagedRoute()
    {
        using var ctx = CreateSqlServerContext();
        AssertStaged(ctx, () => DistinctShape(ctx));
        AssertStaged(ctx, () => GroupHavingShape(ctx));
        AssertStaged(ctx, () => ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => x.Id)
            .UnionAll(ctx.From<SimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id)));
        AssertStaged(ctx, () => ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => x.Id)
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
    /// (staged) binder reads the slot. The nested probe runs after the outer view lease was released
    /// and reset, and the binder's staged handles keep the outer bind correct with the fresh value.
    /// </summary>
    [Fact]
    public void RawFallback_ReentrantGetter_DuringBind_KeepsOuterBindAndFreshValue()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();
        var holder = new ReentrantThresholdHolder { Context = ctx };

        QueryCommand<int> Build() => ctx.From<SimpleEntity>().Where(x => x.Id > holder.Threshold).Select(x => x.Id);

        var publishesBeforeFirst = QueryPlanner.RecipePublishes;
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(Build(), false, true, CancellationToken.None);
        first.Values.Should().Equal([10]);
        (QueryPlanner.RecipePublishes - publishesBeforeFirst).Should().Be(2,
            "the cold outer publish plus the nested literal shape's cold publish from the getter during render");

        holder.Value = 99;
        holder.NestedSql = null;
        var readsBefore = holder.Reads;
        var publishesBeforeSecond = QueryPlanner.RecipePublishes;
        var reusesBeforeSecond = QueryPlanner.RecipeReuses;
        var secondCommand = Build();
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(secondCommand, false, true, CancellationToken.None);

        second.Plan.Should().BeSameAs(first.Plan);
        second.Values.Should().Equal([99], "the outer bind reads the fresh value even though the getter ran a nested query");
        secondCommand.IsPrepared.Should().BeTrue("the replay-transformed shape takes the staged route");
        (holder.Reads - readsBefore).Should().Be(1,
            "the staged binder reads the captured slot exactly once; the nested preparation does not re-read the outer getter");
        (QueryPlanner.RecipePublishes - publishesBeforeSecond).Should().Be(0,
            "nested policy: the already-published nested shape is reused inside the getter, never republished");
        (QueryPlanner.RecipeReuses - reusesBeforeSecond).Should().BeGreaterThan(0,
            "the outer staged reuse (and the nested reuse inside the getter) engage the recipe reuse path");
        holder.NestedSql.Should().NotBeNullOrWhiteSpace("the nested query prepared correctly during the outer bind");
        holder.NestedSql.Should().Contain("5");
    }

    /// <summary>One helper call site: every invocation captures a fresh receiver of the same closure type.</summary>
    private static QueryCommand<int> CapturedScalarShape(IDataContext ctx, int threshold)
        => ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);

    /// <summary>
    /// Structural direct hit: two fresh commands over DISTINCT closure receiver instances of the
    /// same type bind their own values through the published structural alias, without staging
    /// prepared state onto either caller and without any new publication.
    /// </summary>
    [Fact]
    public void StructuralDirect_DistinctReceivers_BindCorrectValuesWithoutStaging()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var firstCommand = CapturedScalarShape(ctx, 10);
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(firstCommand, false, true, CancellationToken.None);
        first.Values.Should().Equal([10]);
        QueryPlanner.RecipePublishes.Should().Be(1);

        var publishesBefore = QueryPlanner.RecipePublishes;
        var reusesBefore = QueryPlanner.RecipeReuses;
        var secondCommand = CapturedScalarShape(ctx, 99);
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(secondCommand, false, true, CancellationToken.None);
        second.Plan.Should().BeSameAs(first.Plan, "the structural alias serves the published holder");
        second.Values.Should().Equal([99], "the direct bind reads the second receiver's own field, not the first");
        secondCommand.IsPrepared.Should().BeFalse("the structural direct hit stages nothing onto the caller");
        (QueryPlanner.RecipePublishes - publishesBefore).Should().Be(0);
        (QueryPlanner.RecipeReuses - reusesBefore).Should().Be(1);

        var thirdCommand = CapturedScalarShape(ctx, 7);
        var third = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(thirdCommand, false, true, CancellationToken.None);
        third.Plan.Should().BeSameAs(first.Plan);
        third.Values.Should().Equal([7], "each fresh receiver binds its own current field value");
        second.Values.Should().Equal([99], "a later probe must not overwrite a pending invocation");
        thirdCommand.IsPrepared.Should().BeFalse();
    }

    private sealed class ThresholdPropertyHolder
    {
        public int Threshold { get; set; }
    }

    private static QueryCommand<int> PropertyCapturedShape(IDataContext ctx, ThresholdPropertyHolder holder)
        => ctx.From<SimpleEntity>().Where(x => x.Id > holder.Threshold).Select(x => x.Id);

    /// <summary>
    /// Negative guard: a captured PROPERTY read (getter, two-level path) is outside the narrow
    /// proof, so distinct receivers keep the ordinary routes — correct values, no structural reuse.
    /// </summary>
    [Fact]
    public void StructuralDirect_PropertyCapture_DistinctReceiversDoNotReuseStructurally()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            PropertyCapturedShape(ctx, new ThresholdPropertyHolder { Threshold = 10 }), false, true, CancellationToken.None);
        first.Values.Should().Equal([10]);

        var publishesBefore = QueryPlanner.RecipePublishes;
        var reusesBefore = QueryPlanner.RecipeReuses;
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            PropertyCapturedShape(ctx, new ThresholdPropertyHolder { Threshold = 99 }), false, true, CancellationToken.None);
        second.Values.Should().Equal([99], "the ordinary route still binds the second receiver's value");
        (QueryPlanner.RecipeReuses - reusesBefore).Should().Be(0,
            "a property capture never matches the structural alias and never reuses the raw recipe across instances");
        (QueryPlanner.RecipePublishes - publishesBefore).Should().Be(0);
    }

    private static QueryCommand<int> TwoCapturedScalarsShape(IDataContext ctx, int low, int high)
        => ctx.From<SimpleEntity>().Where(x => x.Id > low && x.Id < high).Select(x => x.Id);

    /// <summary>
    /// Negative guard: two captured scalars (and a compound condition) are outside the narrow
    /// proof — distinct receivers bind correctly through the ordinary route with no structural reuse.
    /// </summary>
    [Fact]
    public void StructuralDirect_TwoCaptures_DistinctReceiversDoNotReuseStructurally()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();

        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(TwoCapturedScalarsShape(ctx, 0, 10), false, true, CancellationToken.None);
        first.Values.Should().Equal([0, 10]);

        var publishesBefore = QueryPlanner.RecipePublishes;
        var reusesBefore = QueryPlanner.RecipeReuses;
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(TwoCapturedScalarsShape(ctx, 5, 50), false, true, CancellationToken.None);
        second.Values.Should().Equal([5, 50]);
        (QueryPlanner.RecipeReuses - reusesBefore).Should().Be(0,
            "two captures are outside the single-field narrow proof");
        (QueryPlanner.RecipePublishes - publishesBefore).Should().Be(0);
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

    /// <summary>Warm hits recycle only fresh probes: the published snapshot survives them and Clear republishes.</summary>
    [Fact]
    public void OwnedProbeRecycling_PublishedSnapshotSurvivesWarmHitsAndClearRepublishes()
    {
        ResetRecipeCache();
        using var ctx = CreateSqlServerContext();
        var firstSql = PrepareSql(ctx, CteShape(ctx));
        QueryPlanner.RecipePublishes.Should().Be(1);
        var probeCommand = CteShape(ctx);
        var probe = QueryCommand.CaptureRawShapeForProbe(probeCommand);
        probe.Should().NotBeNull();
        QueryPlanStore.TryGetRaw(ctx.GetType(), probe!, probeCommand, out var candidate).Should().BeTrue();
        var published = candidate!.Shape;
        published.Tokens.Should().NotBeNull("the published snapshot materialised its stream");
        for (var i = 0; i < 3; i++)
            PrepareSql(ctx, CteShape(ctx)).Should().Be(firstSql);
        QueryPlanner.RecipeReuses.Should().Be(3);
        QueryPlanner.RecipePublishes.Should().Be(1);
        published.Tokens.Should().NotBeNull("warm hits must never recycle the published snapshot");
        published.Exp.Should().NotBeNull();
        var laterProbe = QueryCommand.CaptureRawShapeForProbe(CteShape(ctx));
        laterProbe.Should().NotBeSameAs(published);
        QueryPlanStore.Clear();
        QueryPlanner.ResetCounters();
        PrepareSql(ctx, CteShape(ctx)).Should().Be(firstSql);
        QueryPlanner.RecipeReuses.Should().Be(0, "Clear drops the alias; the next preparation republishes");
        QueryPlanner.RecipePublishes.Should().Be(1);
        PrepareSql(ctx, CteShape(ctx)).Should().Be(firstSql);
        QueryPlanner.RecipeReuses.Should().Be(1);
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
