using System.Collections;
using System.Data;
using System.Data.Common;
using System.Globalization;

namespace NextORM.Core;

/// <summary>
/// Execution role of a database-backed context for multi-statement batches (see the public
/// <c>BatchExtensions.Batch</c> entry). Kept out of
/// <see cref="IDataContext"/> like the mutation role, so the in-memory context is not forced to
/// implement it and the public entry points reject a context that does not implement the role.
/// <para>
/// Rendering lives on the context (it owns the planner and the dialect); the primitive that turns a
/// rendered plan into one round trip lives on <c>QueryExecutor</c>.
/// </para>
/// </summary>
internal interface IBatchExecutor
{
    /// <summary>
    /// Renders every step with one shared parameter provider so placeholder names do not collide across
    /// statements, and validates the batch against the dialect's capability flags.
    /// </summary>
    /// <param name="steps">The steps in execution order; the result-bearing query is last.</param>
    /// <returns>The rendered statements and the result-bearing query.</returns>
    /// <exception cref="NotSupportedException">
    /// The dialect has no batch form, a materialisation option is unsupported, or the steps resolve to
    /// different topologies or mapping variants (a batch runs on one host).
    /// </exception>
    BatchPlan RenderBatch(IReadOnlyList<BatchStepSpec> steps);

    /// <summary>Renders an explicit batch once, retaining indexed runtime placeholders in result queries.</summary>
    BatchPlan RenderPreparedBatch(IReadOnlyList<BatchStepSpec> steps);

    /// <summary>
    /// Renders one execution of a prepared batch whose plan depends on a deferred bulk-insert source.
    /// The decision for the complete batch is demanded on this context before the source is materialized,
    /// and the returned plan carries that execution-local grant.
    /// </summary>
    /// <param name="steps">The steps in execution order.</param>
    /// <param name="frozenCaptures">
    /// The capture values frozen at preparation time, keyed by slot descriptor, or
    /// <see langword="null"/> when the execution reads its captures live.
    /// </param>
    BatchPlan RenderPreparedBatchExecution(IReadOnlyList<BatchStepSpec> steps,
        IReadOnlyDictionary<ParameterSlotKey, object?>? frozenCaptures);

    /// <summary>
    /// Renders the batch that creates the deferred temporary tables and views read by
    /// <paramref name="command"/>, executes the read, and drops the generated views.
    /// </summary>
    /// <param name="command">The command that reads the temporary sources.</param>
    /// <returns>The rendered batch.</returns>
    /// <exception cref="InvalidOperationException">The command reads no deferred temporary source.</exception>
    /// <exception cref="NotSupportedException">The dialect has no batch form or cannot express a temporary materialisation.</exception>
    BatchPlan RenderTemporarySourceBatch(QueryCommand command);

    /// <summary>Builds the row mapper for the plan's result-bearing query.</summary>
    /// <typeparam name="TResult">The projected row type.</typeparam>
    /// <param name="plan">The rendered plan.</param>
    /// <returns>The compiled row mapper.</returns>
    Func<IDataRecord, TResult> BuildBatchMapper<TResult>(BatchPlan plan);

    /// <summary>Builds the row mapper for the result set at <paramref name="resultIndex"/>.</summary>
    /// <typeparam name="TResult">The projected row type of that result set.</typeparam>
    /// <param name="plan">The rendered plan.</param>
    /// <param name="resultIndex">The zero-based position of the result set in <see cref="BatchPlan.Results"/>.</param>
    /// <returns>The compiled row mapper.</returns>
    /// <exception cref="InvalidOperationException">The result set at <paramref name="resultIndex"/> does not project <typeparamref name="TResult"/>.</exception>
    Func<IDataRecord, TResult> BuildBatchMapper<TResult>(BatchPlan plan, int resultIndex);

    /// <summary>
    /// Executes the batch in one round trip and eagerly materialises every result set. Each
    /// <paramref name="resultMaterializers"/> entry reads the reader positioned on its result set and
    /// returns the materialised rows as a non-generic <see cref="IList"/>.
    /// </summary>
    /// <param name="plan">The rendered plan.</param>
    /// <param name="resultMaterializers">One materialiser per result set, in result-set order.</param>
    /// <returns>The eagerly materialised result sets.</returns>
    BatchResult ExecuteBatchResults(BatchPlan plan, IReadOnlyList<IBatchResultMaterializer> resultMaterializers);

    /// <summary>
    /// Asynchronously executes the batch in one round trip and eagerly materialises every result set.
    /// </summary>
    /// <param name="plan">The rendered plan.</param>
    /// <param name="resultMaterializers">One materialiser per result set, in result-set order.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the eagerly materialised result sets.</returns>
    Task<BatchResult> ExecuteBatchResultsAsync(BatchPlan plan, IReadOnlyList<IBatchResultMaterializer> resultMaterializers, CancellationToken cancellationToken);

    /// <summary>Executes the batch in one round trip and materialises the result rows.</summary>
    /// <typeparam name="TResult">The projected row type.</typeparam>
    /// <param name="plan">The rendered plan.</param>
    /// <param name="mapper">The compiled row mapper.</param>
    /// <returns>The materialised result rows.</returns>
    List<TResult> ExecuteBatch<TResult>(BatchPlan plan, Func<IDataRecord, TResult> mapper);

    /// <summary>Asynchronously executes the batch in one round trip and materialises the result rows.</summary>
    /// <typeparam name="TResult">The projected row type.</typeparam>
    /// <param name="plan">The rendered plan.</param>
    /// <param name="mapper">The compiled row mapper.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the materialised result rows.</returns>
    Task<List<TResult>> ExecuteBatchAsync<TResult>(BatchPlan plan, Func<IDataRecord, TResult> mapper, CancellationToken cancellationToken);

    /// <summary>Streams the batch's result rows asynchronously.</summary>
    /// <typeparam name="TResult">The projected row type.</typeparam>
    /// <param name="plan">The rendered plan.</param>
    /// <param name="mapper">The compiled row mapper.</param>
    /// <param name="cancellationToken">Cancels enumeration.</param>
    /// <returns>An asynchronous sequence over the result rows.</returns>
    IAsyncEnumerable<TResult> StreamBatch<TResult>(BatchPlan plan, Func<IDataRecord, TResult> mapper, CancellationToken cancellationToken);
}

/// <summary>
/// One requested batch step. A step is the result-bearing read query, a
/// <c>CREATE [TEMPORARY] TABLE ... AS SELECT</c> materialisation, a side-effecting DML command
/// (<c>INSERT</c>/<c>UPDATE</c>/<c>DELETE</c>/<c>TRUNCATE</c>), or a DML command whose output rows are
/// captured into a same-batch table variable. Result-bearing steps must be the trailing group of steps:
/// no side-effecting step may follow a result.
/// </summary>
internal sealed class BatchStepSpec
{
    private BatchStepSpec(QueryCommand? query, CreateTableAsCommand? createTableAs, MutationCommand? mutation, string? rawSql,
        BatchCaptureStep? capture, (CreateTableAsCommand Create, string Sql)? deferredTableDrop = null,
        BatchStatement? tableVariableStatement = null, QueryCommand? tableVariableQuery = null,
        bool tableVariablePredicate = false, string? tableVariableDeclaration = null,
        IReadOnlyList<ProcedureParameter>? rawParameters = null)
    {
        Query = query;
        CreateTableAs = createTableAs;
        Mutation = mutation;
        RawSql = rawSql;
        RawParameters = rawParameters;
        Capture = capture;
        DeferredTableDrop = deferredTableDrop;
        TableVariableStatement = tableVariableStatement;
        TableVariableQuery = tableVariableQuery;
        TableVariablePredicate = tableVariablePredicate;
        TableVariableDeclaration = tableVariableDeclaration;
    }

    /// <summary>The result-bearing read query, or <see langword="null"/> for a non-result step.</summary>
    public QueryCommand? Query { get; }

    /// <summary>The materialisation command of the step, or <see langword="null"/> for a result, DML or raw step.</summary>
    public CreateTableAsCommand? CreateTableAs { get; }

    /// <summary>The side-effecting DML command of the step, or <see langword="null"/> for a result, materialisation, capture or raw step.</summary>
    public MutationCommand? Mutation { get; }

    /// <summary>The verbatim SQL supplied by a caller, or <see langword="null"/> for the other step kinds.</summary>
    public string? RawSql { get; }

    /// <summary>
    /// The input parameters bound by name for a parameterized raw step, with names normalized by
    /// stripping one leading provider prefix character, or <see langword="null"/> for the
    /// parameterless raw form and every other step kind.
    /// </summary>
    public IReadOnlyList<ProcedureParameter>? RawParameters { get; }

    internal (CreateTableAsCommand Create, string Sql)? DeferredTableDrop { get; }

    internal BatchStatement? ManagedSql { get; private init; }

    internal static BatchStepSpec ForManagedSql(BatchStatement statement)
        => new(null, null, null, null, null) { ManagedSql = statement };

    internal BatchStatement? TableVariableStatement { get; }

    internal QueryCommand? TableVariableQuery { get; }
    internal bool TableVariablePredicate { get; }

    internal string? TableVariableDeclaration { get; }

    internal static BatchStepSpec ForTableVariable(string sql, IReadOnlyList<Parameter> parameters,
        QueryCommand? query = null, bool predicate = false, string? declaration = null)
        => new(null, null, null, null, null, tableVariableStatement: new BatchStatement(sql, parameters),
            tableVariableQuery: query, tableVariablePredicate: predicate, tableVariableDeclaration: declaration);

    internal static BatchStepSpec ForDeferredTableDrop(CreateTableAsCommand create, string sql)
        => new(null, null, null, null, null, (create, sql));

    /// <summary>The capture descriptor of the step — the DML command, its normalised table-variable name and the caller's column definitions — or <see langword="null"/> for the other step kinds.</summary>
    public BatchCaptureStep? Capture { get; }

    /// <summary>Creates the result-bearing read-query step.</summary>
    /// <param name="query">The query whose rows form the batch result.</param>
    /// <returns>The step.</returns>
    public static BatchStepSpec ForResult(QueryCommand query) => new(query, null, null, null, null);

    /// <summary>Creates a materialisation step.</summary>
    /// <param name="command">The materialisation command.</param>
    /// <returns>The step.</returns>
    public static BatchStepSpec ForCreateTableAs(CreateTableAsCommand command) => new(null, command, null, null, null);

    /// <summary>Creates a side-effecting DML step.</summary>
    /// <param name="command">The DML command.</param>
    /// <returns>The step.</returns>
    public static BatchStepSpec ForMutation(MutationCommand command) => new(null, null, command, null, null);

    /// <summary>Creates a verbatim side-effecting SQL step. The SQL carries no parameters.</summary>
    /// <param name="sql">The statement text.</param>
    /// <returns>The step.</returns>
    public static BatchStepSpec ForRaw(string sql) => new(null, null, null, sql, null);

    /// <summary>
    /// Creates a verbatim side-effecting SQL step whose named placeholders bind
    /// <paramref name="parameters"/> by name, exactly like <c>ExecuteRaw</c>. The SQL text is kept
    /// unchanged; only <see cref="ParameterDirection.Input"/> parameters are accepted.
    /// </summary>
    /// <param name="sql">The statement text, with the caller's named placeholders.</param>
    /// <param name="parameters">The input parameters referenced by <paramref name="sql"/>.</param>
    /// <param name="dialect">The target dialect deciding effective-name identity (prefix preservation and case rules), or <see langword="null"/> for the default strip-and-case-insensitive rules.</param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentException">A parameter name is empty, reserved, or duplicated in the list, or a direction other than <see cref="ParameterDirection.Input"/> is supplied.</exception>
    public static BatchStepSpec ForRaw(string sql, IReadOnlyList<ProcedureParameter> parameters, ISqlDialect? dialect = null)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ValidateRawParameters(parameters, dialect);

        var copy = new ProcedureParameter[parameters.Count];
        var preservePrefix = dialect is SqlDialectBase { BatchRawPreservesParameterPrefix: true };
        for (var i = 0; i < copy.Length; i++)
            copy[i] = preservePrefix
                ? parameters[i]
                : parameters[i] with { Name = NormalizeRawParameterName(parameters[i].Name) };

        return new(null, null, null, sql, null, rawParameters: copy);
    }

    /// <summary>Strips one leading provider parameter prefix (<c>@</c>, <c>$</c> or <c>:</c>) from a raw parameter name.</summary>
    internal static string NormalizeRawParameterName(string name)
        => name.Length > 0 && name[0] is '@' or '$' or ':' ? name[1..] : name;

    /// <summary>Splits a raw parameter name into its written prefix (<see langword="null"/> when unprefixed) and the bare remainder.</summary>
    internal static (char? Prefix, string Bare) SplitRawParameterName(string name)
        => name.Length > 0 && name[0] is '@' or '$' or ':' ? (name[0], name[1..]) : (null, name);

    /// <summary>
    /// Whether two SQLite raw bindings (both from parameterized Raw steps) occupy one effective
    /// name under Microsoft.Data.Sqlite binding rules (probed): prefixed descriptors bind only
    /// their own prefix form and are case-sensitive, so distinct prefixes or cases are distinct
    /// bindings; an unprefixed descriptor matches any one prefix form of the same bare name
    /// (ambiguously when several forms appear), so it aliases every prefixed form of that name.
    /// </summary>
    internal static bool SqliteRawNamesAlias(string a, string b)
    {
        var (pa, ba) = SplitRawParameterName(a);
        var (pb, bb) = SplitRawParameterName(b);
        return string.Equals(ba, bb, StringComparison.Ordinal) && (pa == pb || pa is null || pb is null);
    }

    /// <summary>
    /// Validates the descriptors of a parameterized raw step: every name must be non-empty, not in
    /// the reserved runtime-parameter scheme, and unique within the list under the provider's
    /// effective-name rules, and every direction must be <see cref="ParameterDirection.Input"/>.
    /// Providers that preserve prefixes (SQLite) judge duplicates by
    /// <see cref="SqliteRawNamesAlias"/>; all others compare prefix-stripped names with the
    /// dialect's <see cref="SqlDialectBase.BatchParameterNameComparer"/>.
    /// </summary>
    /// <param name="parameters">The descriptors to validate.</param>
    /// <param name="dialect">The target dialect, or <see langword="null"/> for the default rules.</param>
    /// <exception cref="ArgumentException">A name is empty, reserved or duplicated, or a non-input direction is supplied.</exception>
    internal static void ValidateRawParameters(IReadOnlyList<ProcedureParameter> parameters, ISqlDialect? dialect = null)
    {
        var preservePrefix = dialect is SqlDialectBase { BatchRawPreservesParameterPrefix: true };
        var comparer = dialect is SqlDialectBase baseDialect ? baseDialect.BatchParameterNameComparer : StringComparer.OrdinalIgnoreCase;
        HashSet<string>? names = null;
        for (var i = 0; i < parameters.Count; i++)
        {
            var parameter = parameters[i];
            if (string.IsNullOrWhiteSpace(parameter.Name))
                throw new ArgumentException($"Raw parameter at index {i} requires a non-empty name.", nameof(parameters));

            var stripped = NormalizeRawParameterName(parameter.Name);
            if (parameter.Direction != ParameterDirection.Input)
                throw new ArgumentException(
                    $"Raw parameter '{stripped}' has direction {parameter.Direction}; parameterized batch Raw steps accept Input parameters only.",
                    nameof(parameters));
            if (NormParam.IsName(stripped))
                throw new ArgumentException(
                    $"Raw parameter '{stripped}' conflicts with the reserved runtime parameter naming scheme of prepared batches.",
                    nameof(parameters));

            if (preservePrefix)
            {
                for (var j = 0; j < i; j++)
                {
                    if (SqliteRawNamesAlias(parameters[i].Name, parameters[j].Name))
                        throw new ArgumentException(
                            $"Raw parameter '{parameter.Name}' is duplicated in the same parameter list; each effective name may be bound once per physical batch.",
                            nameof(parameters));
                }
            }
            else
            {
                names ??= new HashSet<string>(comparer);
                if (!names.Add(stripped))
                    throw new ArgumentException(
                        $"Raw parameter '{stripped}' is duplicated in the same parameter list; each effective name may be bound once per physical batch.",
                        nameof(parameters));
            }
        }
    }

    /// <summary>
    /// Creates a capture step: the DML statement renders its <c>OUTPUT ... INTO</c> clause against the
    /// same-batch table variable named by <paramref name="variableName"/>, without the automatic
    /// read-back the standalone table-variable form emits.
    /// </summary>
    /// <param name="command">The DML command whose returning columns are captured.</param>
    /// <param name="variableName">The normalised table-variable name, including the leading <c>@</c>.</param>
    /// <param name="columnDefinitions">The caller-supplied, trusted column definitions of the <c>DECLARE</c> text.</param>
    /// <returns>The step.</returns>
    public static BatchStepSpec ForCapture(MutationCommand command, string variableName, string columnDefinitions)
        => new(null, null, null, null, new BatchCaptureStep(command, variableName, columnDefinitions));
}

/// <summary>
/// The descriptor of one batch capture step: a DML command, the normalised table-variable name its output
/// is written into, and the caller-supplied column definitions of the declaration. The mutation kind is
/// derivable from <see cref="Mutation"/>; the captured columns are its returning columns.
/// </summary>
internal sealed class BatchCaptureStep
{
    /// <summary>Creates a capture descriptor.</summary>
    /// <param name="mutation">The DML command whose output rows are captured.</param>
    /// <param name="variableName">The normalised table-variable name, including the leading <c>@</c>.</param>
    /// <param name="columnDefinitions">The trusted column-definition text of the declaration.</param>
    public BatchCaptureStep(MutationCommand mutation, string variableName, string columnDefinitions)
    {
        Mutation = mutation;
        VariableName = variableName;
        ColumnDefinitions = columnDefinitions;
        HasPlainColumnDefinitions = IsPlainColumnList(columnDefinitions, mutation.ReturningColumns?.Count ?? 0);
    }

    /// <summary>The DML command whose returning columns form the captured rows.</summary>
    public MutationCommand Mutation { get; }

    /// <summary>The normalised table-variable name, including the leading <c>@</c>; never quoted.</summary>
    public string VariableName { get; }

    /// <summary>The caller-supplied, trusted column definitions of the <c>DECLARE @t TABLE (...)</c> text.</summary>
    public string ColumnDefinitions { get; }

    internal bool HasPlainColumnDefinitions { get; }

    // This is a cache eligibility check, not a SQL validator. Allow unquoted names and
    // a small set of built-in types, with explicit precision and scale for decimal.
    private static bool IsPlainColumnList(ReadOnlySpan<char> definitions, int columnCount)
    {
        if (definitions.Length > 1024 || columnCount is < 1 or > 32)
            return false;

        for (var i = 0; i < columnCount; i++)
        {
            definitions = definitions.TrimStart();
            var nameEnd = definitions.IndexOfAny(" \t\r\n");
            if (nameEnd < 0 || !BatchReadExpression.IsPlainIdentifier(definitions[..nameEnd]))
            {
                return false;
            }

            definitions = definitions[(nameEnd + 1)..].TrimStart();
            var typeEnd = definitions.IndexOfAny(',', '(');
            if (typeEnd < 0)
                typeEnd = definitions.Length;

            var type = definitions[..typeEnd].TrimEnd();
            definitions = definitions[typeEnd..];
            if (type.Equals("decimal", StringComparison.OrdinalIgnoreCase))
            {
                if (definitions.IsEmpty || definitions[0] != '(')
                    return false;

                var arguments = definitions[1..];
                var close = arguments.IndexOf(')');
                if (close < 0 || !IsPlainDecimalSize(arguments[..close]))
                    return false;

                definitions = arguments[(close + 1)..].TrimStart();
            }
            else if (!type.Equals("int", StringComparison.OrdinalIgnoreCase)
                && !type.Equals("bigint", StringComparison.OrdinalIgnoreCase)
                && !type.Equals("smallint", StringComparison.OrdinalIgnoreCase)
                && !type.Equals("tinyint", StringComparison.OrdinalIgnoreCase)
                && !type.Equals("bit", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (i < columnCount - 1)
            {
                if (definitions.IsEmpty || definitions[0] != ',')
                    return false;
                definitions = definitions[1..];
            }
        }

        return definitions.IsEmpty;
    }

    private static bool IsPlainDecimalSize(ReadOnlySpan<char> arguments)
    {
        var comma = arguments.IndexOf(',');
        if (comma < 0)
            return false;

        var precisionText = arguments[..comma].Trim();
        var scaleText = arguments[(comma + 1)..].Trim();
        return precisionText.IndexOfAnyExceptInRange('0', '9') < 0
            && scaleText.IndexOfAnyExceptInRange('0', '9') < 0
            && int.TryParse(precisionText, NumberStyles.None, CultureInfo.InvariantCulture, out var precision)
            && precision is >= 1 and <= DecimalPrecisionRules.MaxPrecision
            && int.TryParse(scaleText, NumberStyles.None, CultureInfo.InvariantCulture, out var scale)
            && scale >= 0 && scale <= precision;
    }
}

/// <summary>
/// One rendered result set of a batch: its result-bearing query and the SQL that produced it, kept in
/// the order the result queries were added.
/// </summary>
internal sealed class BatchResultSpec
{
    /// <summary>Creates a result spec.</summary>
    /// <param name="query">The result-bearing read query.</param>
    /// <param name="sql">The SQL of that query as rendered within the batch.</param>
    public BatchResultSpec(QueryCommand query, string sql)
    {
        Query = query;
        Sql = sql;
    }

    /// <summary>The result-bearing read query.</summary>
    public QueryCommand Query { get; }

    /// <summary>The SQL of the query as rendered within the batch.</summary>
    public string Sql { get; }
}

/// <summary>
/// The host one rendered batch runs on. A batch is one session and one round trip, so every statement of
/// it must belong to one topology and one mapping variant — the same rule a single statement applies to its
/// sources. The route carries the step that decided it; the context turns it into a connection when it
/// executes the plan, so <c>ToSql</c> can validate the batch without opening anything.
/// </summary>
internal readonly struct BatchRoute
{
    /// <summary>Creates a route decided by one step of the batch.</summary>
    /// <param name="plan">The resolved topology, or none.</param>
    /// <param name="variant">The mapping variant the deciding step runs under.</param>
    /// <param name="sources">The entity types the deciding step reads or writes, or <see langword="null"/>.</param>
    /// <param name="kind">Whether the batch must be served by a writer.</param>
    public BatchRoute(RoutePlan plan, MappingVariant variant, IReadOnlyList<Type>? sources, CommandKind kind)
    {
        Plan = plan;
        Scope = variant;
        Sources = sources;
        Kind = kind;
    }

    /// <summary>No step of the batch belongs to a topology: it runs on the context connection.</summary>
    /// <param name="kind">Whether the batch must be served by a writer.</param>
    /// <returns>The context route.</returns>
    public static BatchRoute OnContext(CommandKind kind)
        => new(RoutePlan.None, MappingVariant.Default, null, kind);

    /// <summary>The topology the batch belongs to, or none.</summary>
    public RoutePlan Plan { get; }

    /// <summary>The mapping variant the deciding step runs under.</summary>
    public MappingVariant Scope { get; }

    /// <summary>The entity types the deciding step reads or writes, or <see langword="null"/>.</summary>
    public IReadOnlyList<Type>? Sources { get; }

    /// <summary>Whether the batch has a side-effecting statement and must be served by a writer.</summary>
    public CommandKind Kind { get; }
}

/// <summary>
/// A rendered batch: the statements with their (globally unique) parameters plus the ordered result
/// specs. Produced by <see cref="IBatchExecutor.RenderBatch"/>. Only the result-bearing queries
/// return rows. Internal cleanup statements can follow the last result-bearing query.
/// <see cref="ResultQuery"/> and <see cref="ResultSql"/> expose the first result so the single-result
/// terminal keeps working unchanged.
/// </summary>
internal sealed class BatchPlan
{
    /// <summary>The memoized process-wide static access decision for this batch.</summary>
    internal StaticAccessGate StaticAccess { get; } = new();

    /// <summary>Creates a rendered plan.</summary>
    /// <param name="statements">The rendered statements, in execution order.</param>
    /// <param name="results">The result specs, in result-set order; at least one.</param>
    /// <param name="route">The host the batch runs on.</param>
    /// <param name="useJoinedCommand">When <see langword="true"/>, execute the statements as one <c>;</c>-joined command even if the connection exposes a <see cref="System.Data.Common.DbBatch"/>.</param>
    /// <param name="multiline">When <see langword="true"/>, <see cref="ToSql"/> places each statement on its own line.</param>
    /// <param name="cacheExecutable">Whether execution may check out a compatible connection-local executable.</param>
    /// <param name="resolvedManager">The common connection already verified for an internal shard read batch.</param>
    /// <param name="joinedParameterCount">The number of bindings in a joined command when it shares runtime placeholders.</param>
    /// <param name="drainTrailingEffects">Whether execution must advance past the last expected result to finish side effects.</param>
    public BatchPlan(IReadOnlyList<BatchStatement> statements, IReadOnlyList<BatchResultSpec> results, BatchRoute route,
        bool useJoinedCommand, bool multiline = false, bool cacheExecutable = false, IConnectionManager? resolvedManager = null,
        int? joinedParameterCount = null, bool drainTrailingEffects = false)
    {
        Statements = statements;
        Results = results;
        Route = route;
        ResultQuery = results[0].Query;
        ResultSql = results[0].Sql;
        UseJoinedCommand = useJoinedCommand;
        Multiline = multiline;
        CacheExecutable = cacheExecutable;
        ResolvedManager = resolvedManager;
        JoinedParameterCount = joinedParameterCount;
        DrainTrailingEffects = drainTrailingEffects;
    }

    /// <summary>The host the batch runs on, resolved while it was rendered.</summary>
    public BatchRoute Route { get; }

    /// <summary>The pre-resolved connection for an internal shard read batch, if any.</summary>
    internal IConnectionManager? ResolvedManager { get; }

    /// <summary>The rendered statements, in execution order.</summary>
    public IReadOnlyList<BatchStatement> Statements { get; }

    /// <summary>The result specs, in result-set order.</summary>
    public IReadOnlyList<BatchResultSpec> Results { get; }

    /// <summary>The first result-bearing query; its <see cref="BatchResultSpec.Sql"/> is <see cref="ResultSql"/>.</summary>
    public QueryCommand ResultQuery { get; }

    /// <summary>The SQL of the first result-bearing statement.</summary>
    public string ResultSql { get; }

    /// <summary>When <see langword="true"/>, the statements execute as one <c>;</c>-joined command regardless of <see cref="System.Data.Common.DbConnection.CanCreateBatch"/>.</summary>
    public bool UseJoinedCommand { get; }

    /// <summary>When <see langword="true"/>, <see cref="ToSql"/> separates statements with a newline instead of a space.</summary>
    public bool Multiline { get; }

    internal bool CacheExecutable { get; }

    internal bool DrainTrailingEffects { get; }

    internal EntityAccessRequirements? AccessRequirements { get; init; }

    /// <summary>
    /// The authorization already taken before rendering a batch that contains a deferred bulk-insert
    /// CTE. It is execution-local and never reused: the batch plan that carries it is rendered fresh
    /// for each execution. A static prepared plan carries <see langword="null"/>; a deferred prepared
    /// batch re-renders per execution.
    /// </summary>
    internal EntityAccessRequirements.Grant? ExecutionGrant { get; set; }

    /// <summary>
    /// True when this is the preparation-shape plan of a prepared batch whose execution re-renders a
    /// deferred bulk-insert CTE. The shape plan validates the batch and supplies the result mappers and
    /// captured values; it is not executed itself.
    /// </summary>
    internal bool PreparedDeferred { get; set; }

    // A bound prepared batch can share an indexed placeholder across several statements.
    internal int? JoinedParameterCount { get; }

    /// <summary>Renders the whole batch as one <c>;</c>-joined SQL string (statements separated by <c>"; "</c>, or <c>";\n"</c> when <see cref="Multiline"/>), for inspection.</summary>
    /// <returns>The joined SQL.</returns>
    public string ToSql()
    {
        if (Statements.Count == 0)
            return string.Empty;

        if (Statements.Count == 1)
            return Statements[0].Sql;

        var length = 2 * (Statements.Count - 1);
        for (var i = 0; i < Statements.Count; i++)
            length += Statements[i].Sql.Length;

        return string.Create(length, (Statements, Multiline), static (span, state) =>
        {
            var (statements, multiline) = state;
            var separator = multiline ? '\n' : ' ';
            var offset = 0;
            for (var i = 0; i < statements.Count; i++)
            {
                if (i > 0)
                {
                    span[offset++] = ';';
                    span[offset++] = separator;
                }

                var sql = statements[i].Sql;
                sql.AsSpan().CopyTo(span[offset..]);
                offset += sql.Length;
            }
        });
    }
}

/// <summary>A single rendered batch statement: its SQL text and the parameters it references.</summary>
internal sealed class BatchStatement
{
    /// <summary>Creates a rendered statement.</summary>
    /// <param name="sql">The parameterised SQL text.</param>
    /// <param name="parameters">The parameters referenced by <paramref name="sql"/>.</param>
    /// <param name="rawParameters">The caller descriptors of a parameterized raw statement, bound through the provider's procedure-parameter hook at execution, or <see langword="null"/> for every other statement kind.</param>
    public BatchStatement(string sql, IReadOnlyList<Parameter> parameters, IReadOnlyList<ProcedureParameter>? rawParameters = null)
    {
        Sql = sql;
        Parameters = parameters;
        RawParameters = rawParameters;
    }

    /// <summary>The parameterised SQL text.</summary>
    public string Sql { get; }

    /// <summary>The parameters referenced by <see cref="Sql"/>.</summary>
    public IReadOnlyList<Parameter> Parameters { get; }

    /// <summary>The caller descriptors of a parameterized raw statement, or <see langword="null"/>.</summary>
    internal IReadOnlyList<ProcedureParameter>? RawParameters { get; }
}
