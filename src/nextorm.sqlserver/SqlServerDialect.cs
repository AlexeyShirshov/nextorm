using System.Data.Common;
using System.Globalization;
using System.Text;
using NextORM.Core;

namespace NextORM.SqlServer;

/// <summary>
/// SQL Server dialect: bracket-quoted identifiers, <c>@name</c> parameters, <c>offset/fetch</c> paging
/// (which requires an ORDER BY), <c>count_big</c> and a boolean-less rendering of subquery predicates.
/// </summary>
public sealed class SqlServerDialect : SqlDialectBase
{
    /// <summary>The shared SQL Server dialect instance.</summary>
    public static readonly SqlServerDialect Instance = new();

    internal override bool SupportsBoundedDelete => true;

    internal override bool SupportsSqlServerSpatial => true;

    internal override object NormalizeSpatialParameterValue(object value) => value switch
    {
        SqlServerGeometry geometry => geometry.Bytes,
        SqlServerGeography geography => geography.ToParameterBytes(),
        _ => value
    };

    internal override string FormatValueParameter(string placeholder, object? value) =>
        value is SqlServerGeography
            ? $"(CASE WHEN {placeholder} IS NULL THEN CAST(NULL AS geography) ELSE geography::STGeomFromWKB(SUBSTRING({placeholder}, 5, 2147483647), CONVERT(int, SUBSTRING({placeholder}, 1, 4))) END)"
            : placeholder;

    // SqlClient sends parameterized text through sp_executesql, which uses two RPC slots itself.
    internal override int GetParameterLimit(DbConnection connection) => 2100 - 2;

    /// <summary>
    /// SQL Server supports <c>SAVE TRANSACTION</c> and <c>ROLLBACK TRANSACTION &lt;name&gt;</c>; its ADO.NET
    /// release is a driver no-op, which this capability still reports as supported.
    /// </summary>
    public override bool SupportsSavepoints => true;

    private readonly IPivotRenderer _pivot;
    private readonly SqlServerSpecificFunctions _sqlServerFunctions;
    private readonly int? _serverMajorVersion;
    private readonly SqlServerEngineEdition? _engineEdition;
    private readonly SqlServerVectorSearchSyntax _vectorSearchSyntax;

    /// <summary>The declared server major version, or <see langword="null"/> when unset.</summary>
    internal int? DeclaredMajorVersion => _serverMajorVersion;

    /// <summary>
    /// Creates the version-agnostic dialect and its capability renderers. Every version-dependent
    /// capability stays at its historical value, so SQL declared by this dialect keeps working on every
    /// supported server.
    /// </summary>
    public SqlServerDialect()
        : this(null, null, SqlServerVectorSearchSyntax.TopN)
    {
    }

    /// <summary>
    /// Creates a dialect bound to an explicitly declared server version. The version is the only input:
    /// neither the connection nor <c>sys.databases.compatibility_level</c> is inspected, so the emitted
    /// SQL is a function of the caller's declaration alone.
    /// </summary>
    /// <param name="serverVersion">The SQL Server version the context declared.</param>
    /// <exception cref="ArgumentNullException"><paramref name="serverVersion"/> is <see langword="null"/>.</exception>
    internal SqlServerDialect(Version serverVersion)
        : this(ValidateServerVersion(serverVersion), engineEdition: null, SqlServerVectorSearchSyntax.TopN)
    {
    }

    /// <summary>
    /// Creates a dialect from the immutable declaration its context was built with: an optional server
    /// version and an optional engine edition. Both are caller declarations — neither the connection nor
    /// any server property is read, so the emitted SQL is a function of the declaration alone.
    /// </summary>
    /// <param name="serverVersion">The declared server version, or <see langword="null"/> when unset.</param>
    /// <param name="engineEdition">The declared engine edition, or <see langword="null"/> when unset.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="engineEdition"/> is not a defined <see cref="SqlServerEngineEdition"/> value.</exception>
    internal SqlServerDialect(Version? serverVersion, SqlServerEngineEdition? engineEdition)
        : this(serverVersion, engineEdition, SqlServerVectorSearchSyntax.TopN)
    {
    }

    /// <summary>
    /// Creates a dialect from the immutable server declaration and the explicitly selected
    /// <c>VECTOR_SEARCH</c> grammar.
    /// </summary>
    /// <param name="serverVersion">The declared server version, or <see langword="null"/> when unset.</param>
    /// <param name="engineEdition">The declared engine edition, or <see langword="null"/> when unset.</param>
    /// <param name="vectorSearchSyntax">The SQL grammar to emit for approximate vector search.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="engineEdition"/> or <paramref name="vectorSearchSyntax"/> is undefined.</exception>
    internal SqlServerDialect(
        Version? serverVersion,
        SqlServerEngineEdition? engineEdition,
        SqlServerVectorSearchSyntax vectorSearchSyntax)
    {
        ValidateEngineEdition(engineEdition);
        ValidateVectorSearchSyntax(vectorSearchSyntax);
        _serverMajorVersion = serverVersion?.Major;
        _engineEdition = engineEdition;
        _vectorSearchSyntax = vectorSearchSyntax;
        PlanDialectIdentity.Register(this, (typeof(SqlServerDialect), _serverMajorVersion, _engineEdition, _vectorSearchSyntax));
        _pivot = new SqlServerPivotRenderer(this);
        _sqlServerFunctions = new SqlServerSpecificFunctions(this);
    }

    private static void ValidateVectorSearchSyntax(SqlServerVectorSearchSyntax vectorSearchSyntax)
    {
        if (!Enum.IsDefined(vectorSearchSyntax))
        {
            throw new ArgumentOutOfRangeException(
                nameof(vectorSearchSyntax), vectorSearchSyntax, "Undefined SqlServerVectorSearchSyntax value.");
        }
    }

    private static Version ValidateServerVersion(Version serverVersion)
    {
        ArgumentNullException.ThrowIfNull(serverVersion);
        return serverVersion;
    }

    private static void ValidateEngineEdition(SqlServerEngineEdition? engineEdition)
    {
        if (engineEdition is { } edition && !Enum.IsDefined(edition))
        {
            throw new ArgumentOutOfRangeException(
                nameof(engineEdition), edition, "Undefined SqlServerEngineEdition value.");
        }
    }

    /// <summary>Renders a positional parameter as <c>@name</c>.</summary>
    public override string MakeParam(string name) => $"@{name}";

    /// <summary>
    /// SQL Server returns the generated identity through the <c>OUTPUT inserted.&lt;column&gt;</c>
    /// clause of the insert (preferred over the session-scoped <c>SCOPE_IDENTITY()</c>).
    /// </summary>
    public override bool SupportsOutput => true;

    /// <summary>Microsoft.Data.SqlClient streams LOB columns through <c>GetStream</c>/<c>GetTextReader</c> when the reader is opened with <see cref="System.Data.CommandBehavior.SequentialAccess"/>.</summary>
    public override bool SupportsSequentialAccess => true;

    /// <inheritdoc/>
    public override bool SupportsRangeColumns => true;

    /// <summary>
    /// SQL Server writes the modified rows into an existing table through the
    /// <c>OUTPUT ... INTO &lt;target&gt;(columns)</c> form of a data-modifying statement.
    /// </summary>
    public override bool SupportsOutputInto => true;

    /// <summary>
    /// SQL Server reads the last generated identity through the batch-scoped <c>SCOPE_IDENTITY()</c>.
    /// The identity-function terminal appends it to the insert as a single batch, which keeps
    /// <c>SCOPE_IDENTITY()</c> in scope and unaffected by triggers.
    /// </summary>
    public override bool SupportsIdentityFunction => true;

    /// <summary>SQL Server supports <c>INSERT ... DEFAULT VALUES</c> for an all-defaults row.</summary>
    public override bool SupportsDefaultValues => true;

    /// <summary>SQL Server accepts <c>DEFAULT</c> as a value in the <c>VALUES</c> list.</summary>
    public override bool SupportsColumnDefault => true;

    /// <summary>SQL Server has a native bulk path (<c>SqlBulkCopy</c>).</summary>
    public override bool SupportsBulkCopy => true;

    /// <summary>SQL Server batches through <c>SqlBatch</c>.</summary>
    public override bool SupportsBatch => true;

    /// <summary>SQL Server executes a stored procedure by name with <c>CommandType.StoredProcedure</c>.</summary>
    public override bool SupportsStoredProcedures => true;

    /// <summary>SQL Server binds a table-valued parameter natively through a user-defined table type.</summary>
    public override bool SupportsTableValuedParameters => true;

    /// <summary><c>SqlBatch</c> runs each command in its own scope, so a <c>#temp</c> created by one command is not visible to the next; the joined command keeps them in one batch scope.</summary>
    public override bool BatchUsesJoinedCommand => true;

    /// <summary>SQL Server writes explicit identity values only inside <c>SET IDENTITY_INSERT ... ON/OFF</c>.</summary>
    public override bool RequiresIdentityInsertToggle => true;

    /// <summary>SQL Server has a native <c>TRUNCATE TABLE</c>.</summary>
    public override bool SupportsTruncate => true;

    /// <summary>SQL Server deletes rows based on a join through the <c>DELETE &lt;alias&gt; FROM ... JOIN</c> extension.</summary>
    public override bool SupportsDeleteJoin => true;

    /// <summary>SQL Server updates rows based on a join through the <c>UPDATE &lt;alias&gt; ... FROM ... JOIN</c> extension.</summary>
    public override bool SupportsUpdateJoin => true;

    /// <summary>SQL Server materialises a query into a table through <c>SELECT ... INTO</c>.</summary>
    public override bool SupportsCreateTableAsSelect => true;

    /// <summary>SQL Server has no <c>CREATE TEMPORARY TABLE ... AS SELECT</c>; a session-scoped table is <c>ToTable("#name")</c>.</summary>
    public override bool SupportsTemporaryCreateTableAsSelect => false;

    /// <summary>SQL Server's <c>SELECT ... INTO</c> has no <c>IF NOT EXISTS</c> clause.</summary>
    public override bool SupportsCreateTableAsSelectIfNotExists => false;

    /// <summary>SQL Server renders the materialisation as <c>SELECT ... INTO</c> rather than <c>CREATE TABLE ... AS SELECT</c>.</summary>
    public override bool CreateTableAsSelectUsesSelectInto => true;

    /// <summary>Renders the SQL Server <c>INTO &lt;table&gt;</c> clause inserted into the top-level select list.</summary>
    public override string MakeCreateTableAsSelectInto(CreateTableAsClause clause, KeywordCase keywordCase = KeywordCase.Lower)
        => Kw(keywordCase, " into ") + clause.Table;

    /// <summary>
    /// Renders the SQL Server multi-table update: the <c>SET</c> list is qualified by the target alias and
    /// the target is named again (with its joins) in the <c>FROM</c> clause.
    /// </summary>
    public override string MakeUpdateJoin(
        string target,
        string targetAlias,
        string assignments,
        string fromAndJoins,
        string usingSources,
        string joinConditions,
        string? whereSql,
        KeywordCase keywordCase = KeywordCase.Lower)
    {
        var sql = Kw(keywordCase, "update ") + targetAlias + Kw(keywordCase, " set ") + assignments + Kw(keywordCase, " from ") + fromAndJoins;
        return string.IsNullOrEmpty(whereSql) ? sql : sql + Kw(keywordCase, " where ") + whereSql;
    }

    /// <summary>SQL Server expresses a key upsert as a <c>MERGE</c> over a <c>VALUES</c> derived source.</summary>
    public override bool SupportsMerge => true;

    /// <summary>SQL Server renders a general, multi-branch <c>MERGE</c>.</summary>
    public override bool SupportsMergeStatement => true;

    /// <summary>SQL Server <c>MERGE</c> supports a <c>WHEN MATCHED THEN DELETE</c> branch.</summary>
    public override bool SupportsMergeDelete => true;

    /// <summary>SQL Server is the only supported provider with <c>WHEN NOT MATCHED BY SOURCE</c>.</summary>
    public override bool SupportsMergeBySourceDelete => true;

    /// <summary>SQL Server <c>MERGE</c> supports an explicit <c>ON &lt;condition&gt;</c> and <c>WHEN ... AND &lt;condition&gt;</c>.</summary>
    public override bool SupportsMergeConditionalBranches => true;

    /// <summary>
    /// SQL Server requires a recursive CTE body to use <c>UNION ALL</c>; a distinct <c>UNION</c> is rejected
    /// by the server, so preparation rejects it locally before execution and before the plan cache.
    /// </summary>
    public override bool RequiresRecursiveCteUnionAll => true;

    /// <summary>SQL Server requires a terminating semicolon after <c>MERGE</c>.</summary>
    public override string MakeMergeStatementTerminator(KeywordCase keywordCase = KeywordCase.Lower) => ";";

    /// <summary>Renders the key-upsert <c>MERGE ... USING (VALUES ...) AS source (...) ON ...</c> statement, optionally followed by an <c>OUTPUT inserted.&lt;column&gt;</c> clause (T-SQL requires the terminating semicolon).</summary>
    public override string MakeMerge(
        string target,
        IReadOnlyList<string> columns,
        IReadOnlyList<string> keys,
        IReadOnlyList<string> updateColumns,
        string valuesRows,
        KeywordCase keywordCase = KeywordCase.Lower,
        IReadOnlyList<string>? returningColumns = null)
    {
        var columnList = string.Join(", ", columns);
        var match = string.Join(Kw(keywordCase, " and "), keys.Select(static k => "target." + k + " = source." + k));
        var updates = string.Join(", ", updateColumns.Select(static c => "target." + c + " = source." + c));
        var insertValues = string.Join(", ", columns.Select(static c => "source." + c));
        var output = returningColumns is { Count: > 0 }
            ? MakeOutput(returningColumns, keywordCase)
            : string.Empty;

        return Kw(keywordCase, "merge into ") + target
            + Kw(keywordCase, " as target using (values ") + valuesRows
            + Kw(keywordCase, ") as source (") + columnList
            + Kw(keywordCase, ") on ") + match
            + Kw(keywordCase, " when matched then update set ") + updates
            + Kw(keywordCase, " when not matched then insert (") + columnList
            + Kw(keywordCase, ") values (") + insertValues
            + ")" + output + ";";
    }

    /// <summary>Renders the identity-function query <c>select scope_identity()</c>.</summary>
    public override string MakeIdentityFunction(KeywordCase keywordCase = KeywordCase.Lower) => Kw(keywordCase, "select scope_identity()");

    /// <summary>
    /// SQL Server bracket-quotes identifiers, doubling an embedded <c>]</c> so the result is a single
    /// safe identifier (the same bracket semantics as <see cref="QuoteIdentifier"/>). Single quoted
    /// aliases (the base default) are accepted for columns but produce a syntax error for table and
    /// derived table aliases.
    /// </summary>
    public override string Escape(string keyword) => QuoteIdentifier(keyword);

    /// <summary>SQL Server quotes a physical identifier with brackets, doubling an embedded <c>]</c>.</summary>
    public override string QuoteIdentifier(string name) => "[" + name.Replace("]", "]]") + "]";

    /// <summary>SQL Server qualifies a table with a database name (<c>[db].[schema].[table]</c>).</summary>
    public override bool SupportsCrossDatabase => true;

    /// <summary>SQL Server qualifies a table with a linked server name (<c>[server].[db].[schema].[table]</c>).</summary>
    public override bool SupportsLinkedServer => true;

    /// <summary>
    /// Renders the SQL Server four-part name <c>[server].[database].[schema].[table]</c>, omitting the
    /// parts that are <c>null</c>. Quoting is applied later by the SQL builder.
    /// </summary>
    public override string MakeQualifiedTableName(string? server, string? database, string? schema, string table)
    {
        if (server is null && database is null)
            return JoinTableQualifier(schema, table);

        var builder = new StringBuilder();
        if (server is not null)
            builder.Append(server).Append('.');
        if (database is not null)
            builder.Append(database).Append('.');
        if (schema is not null)
            builder.Append(schema).Append('.');
        return builder.Append(table).ToString();
    }

    /// <summary>
    /// SQL Server uses a bracket-quoted identifier for references as well, so that aliases that
    /// collide with a T-SQL keyword (e.g. "double") stay usable from an outer query.
    /// </summary>
    public override string MakeColumnReference(string name) => Escape(name);

    /// <summary>A SQL Server derived table (subquery in FROM) must have an alias.</summary>
    public override bool RequireSubqueryAlias => true;

    /// <summary>SQL Server spells a lateral source as <c>CROSS APPLY</c>/<c>OUTER APPLY</c>.</summary>
    public override bool SupportsApply => true;

    /// <summary><c>CROSS APPLY</c>/<c>OUTER APPLY</c> accept a plain table name, unlike a <c>LATERAL</c> reference.</summary>
    public override bool SupportsApplyOnPlainTable => true;

    /// <summary>SQL Server supports <c>GROUP BY ROLLUP (...)</c> and <c>GROUP BY CUBE (...)</c>.</summary>
    public override bool SupportsRollup => true;

    /// <summary>SQL Server supports <c>GROUP BY CUBE (...)</c>.</summary>
    public override bool SupportsCube => true;
    /// <summary>SQL Server supports <c>GROUP BY GROUPING SETS (...)</c>.</summary>
    public override bool SupportsGroupingSets => true;

    /// <summary>SQL Server 2016+ renders the JSON-as-text functions (<c>json_value</c>, ...) over nvarchar.</summary>
    public override bool SupportsTextJson => true;

    /// <summary>
    /// True when the declared state says the server has a native <c>json</c> type: the declared major
    /// version is 17 or higher, or the declared engine edition is one of the products that has the type
    /// while reporting a lower version — <see cref="SqlServerEngineEdition.SqlDatabase"/> (5),
    /// <see cref="SqlServerEngineEdition.AzureSqlManagedInstance"/> (8) or
    /// <see cref="SqlServerEngineEdition.MicrosoftFabricSqlDatabase"/> (12). Edition 11
    /// (<see cref="SqlServerEngineEdition.AzureSynapseServerlessSqlPoolOrMicrosoftFabric"/>) is deliberately
    /// excluded: its serverless pool has no <c>json</c> column type. The decision is a pure function of the
    /// declared state — the connection, the database compatibility level and
    /// <c>SERVERPROPERTY('EngineEdition')</c> are never probed, and the version-only gate is unchanged.
    /// The unversioned, edition-less dialect keeps <c>false</c>, so an existing <c>nvarchar</c>-backed
    /// <c>[JsonColumn]</c> mapping is never retargeted by Auto.
    /// </summary>
    public override bool SupportsJson =>
        _serverMajorVersion >= 17
        || _engineEdition is SqlServerEngineEdition.SqlDatabase
            or SqlServerEngineEdition.AzureSqlManagedInstance
            or SqlServerEngineEdition.MicrosoftFabricSqlDatabase;

    // Why these gates are version-only while SupportsJson above also consults the edition:
    // SupportsJson answers "does the server have the native json column type", and a few
    // Azure/Fabric products have that type while reporting a lower ProductMajorVersion, so the
    // edition allowlist is a deliberate exception for storage. Function availability is a property
    // of the engine major version itself: no edition adds REGEXP_COUNT, REGEXP_SPLIT_TO_TABLE,
    // PRODUCT or LEFT_SHIFT to a major version that lacks it. An edition declaration therefore
    // never substitutes for a version here, and the unversioned dialect keeps every flag false.

    /// <summary>
    /// True when the declared server major version is 17 or later: the 2025 function surface
    /// (<c>REGEXP_COUNT</c>, <c>REGEXP_SPLIT_TO_TABLE</c>, <c>PRODUCT</c>) is available.
    /// </summary>
    public override bool SupportsSqlServer2025Functions => _serverMajorVersion >= 17;

    /// <summary>True when the declared SQL Server major version is 17 or later and vector search is available.</summary>
    public override bool SupportsVectorSearch => _serverMajorVersion >= 17;

    /// <summary>
    /// True when the declared server major version is 16 or later: the 2022 function surface
    /// (<c>LEFT_SHIFT</c>/<c>RIGHT_SHIFT</c>) is available.
    /// </summary>
    public override bool SupportsSqlServer2022Functions => _serverMajorVersion >= 16;

    /// <summary>The <c>PRODUCT</c> aggregate arrived with SQL Server 2025, so it follows that gate.</summary>
    public override bool SupportsProductAggregate => SupportsSqlServer2025Functions;

    /// <summary>
    /// <see cref="CommonFunctions.any_agg"/> stays gated off on SQL Server: the T-SQL <c>ANY_VALUE</c>
    /// aggregate does not exist on the recorded engine build <c>17.0.5005.3</c> (<c>Msg 195</c> in the
    /// aggregate and <c>OVER ()</c> forms, at compatibility levels 160 and 170 and with
    /// <c>PREVIEW_FEATURES = ON</c>), so there is no execution contract to enable. The
    /// <see cref="SqlServerFunctions.any_value"/> member is a deterministic refusal, not this
    /// aggregate's replacement; the providers that do enable <c>any_agg</c> keep their dispatch.
    /// </summary>
    public override bool SupportsAnyValueAggregate => false;

    /// <summary>
    /// <c>APPROX_COUNT_DISTINCT</c> arrived with SQL Server 2019 (major version 15). Version-only, like
    /// every other function-availability gate here: no edition substitutes for a major version.
    /// </summary>
    public override bool SupportsApproxCountDistinctAggregate => _serverMajorVersion >= 15;

    /// <summary><c>CHECKSUM_AGG</c> has no version floor: every declared SQL Server major version has it.</summary>
    public override bool SupportsChecksumAggregate => true;

    /// <summary><c>GROUPING_ID</c> has no version floor: every declared SQL Server major version has it.</summary>
    public override bool SupportsGroupingIdAggregate => true;

    /// <summary>
    /// The approximate ordered-set percentiles arrived with SQL Server 2022 (major version 16).
    /// Name-specific by design: the broad ordered-aggregate and interpolating-percentile flags stay
    /// untouched, because SQL Server expresses those only as window functions.
    /// </summary>
    public override bool SupportsApproxPercentileCont => _serverMajorVersion >= 16;

    /// <summary>
    /// <c>APPROX_PERCENTILE_DISC</c> arrived with SQL Server 2022 (major version 16); name-specific for
    /// the same reason as <see cref="SupportsApproxPercentileCont"/>.
    /// </summary>
    public override bool SupportsApproxPercentileDisc => _serverMajorVersion >= 16;

    /// <summary>
    /// The native <c>json</c> column is transported as the plain CLR <see cref="string"/>: SqlClient has
    /// no DOM representation that binds and reads both a <c>json</c> and an <c>nvarchar(max)</c> column,
    /// so the native storage resolves to the existing text converter with an inferred
    /// <c>nvarchar</c> parameter (no <c>SqlDbType.Json</c>, no double serialization).
    /// </summary>
    public override Type NativeJsonProviderType => typeof(string);

    /// <summary>T-SQL <c>isjson</c> returns an <c>int</c>: <c>1</c>/<c>0</c>, so a value context casts it to <c>bit</c>.</summary>
    public override string MakeIsJson(string value, bool asPredicate) =>
        asPredicate ? $"(isjson({value})) = 1" : $"cast(isjson({value}) as bit)";

    /// <summary>SQL Server is the only provider with the postfix XML data-type methods.</summary>
    public override IXmlFunctions XmlFunctions => SqlServerXmlFunctions.Instance;

    /// <summary>SQL Server renders the full-text predicates <c>contains</c>/<c>freetext</c>.</summary>
    public override bool SupportsFullText => true;

    /// <summary>Renders the full-text predicate <c>contains(column, search)</c> or <c>freetext(column, search)</c>.</summary>
    public override string MakeFullText(string functionName, string column, string search) =>
        $"{functionName}({column}, {search})";

    /// <summary>SQL Server supports the <c>TABLESAMPLE</c> table modifier; only the <c>SYSTEM</c> method exists.</summary>
    public override ITableSampleMethods TableSample => SqlServerTableSampleMethods.Instance;

    /// <summary>SQL Server supports the <c>FOR SYSTEM_TIME</c> temporal-table clause, including <c>CONTAINED IN</c>.</summary>
    public override bool SupportsTemporalTable => true;

    /// <summary>SQL Server supports every <c>FOR SYSTEM_TIME</c> kind.</summary>
    public override bool SupportsTemporalKind(TemporalKind kind) => true;

    /// <summary>SQL Server supports the native <c>PIVOT</c>/<c>UNPIVOT</c> source constructs.</summary>
    public override IPivotRenderer Pivot => _pivot;

    /// <summary>
    /// SQL Server exposes <c>string_split</c>, <c>openjson</c>, <c>containstable</c> and
    /// <c>freetexttable</c> on every supported version, and <c>regexp_split_to_table</c>/
    /// <c>regexp_matches</c> from 2025 (declared major version 17) on. The 2025 names are additionally
    /// usable only at database compatibility level 170, which the dialect cannot inspect; that
    /// prerequisite is documented and asserted live rather than silently assumed.
    /// </summary>
    public override bool SupportsTableFunction(string name) =>
        name is "string_split" or "openjson" or "containstable" or "freetexttable"
        || ((name is "regexp_split_to_table" or "regexp_matches") && SupportsSqlServer2025Functions);

    /// <summary>
    /// Rewrites the <c>regexp_matches</c> match-type argument to <c>varchar</c>. The native third
    /// argument is varchar-only: an nvarchar literal, NULL or parameter is Msg 8116 ("Argument data
    /// type nvarchar is invalid for argument 3"), while a cast to varchar is accepted for every shape
    /// (probe <c>matches_nvarchar</c>/<c>cast_lit_matches</c>/<c>cast_param_matches</c>). Only the SQL
    /// type changes; the value is never validated client-side.
    /// </summary>
    public override string WrapTableFunction(string name, string call, IReadOnlyList<string> arguments)
    {
        if (name != "regexp_matches" || arguments.Count != 3)
            return call;

        return $"{name}({arguments[0]}, {arguments[1]}, cast({arguments[2]} as varchar(4000)))";
    }

    /// <summary>SQL Server supports a raw SQL derived table (<c>FROM (&lt;sql&gt;) AS alias</c>).</summary>
    public override bool SupportsRawSqlSource => true;

    /// <summary>SQL Server renders table hints as <c>with (hint, ...)</c> after the table name.</summary>
    public override bool SupportsTableHints => true;

    /// <summary>Renders the hints as a <c>with (hint, ...)</c> suffix.</summary>
    public override string MakeTableHints(IReadOnlyList<string> hints, KeywordCase keywordCase = KeywordCase.Lower)
        => Kw(keywordCase, " with (") + string.Join(", ", hints) + ")";

    /// <summary>SQL Server renders a join hint inside the join clause, between the join kind and <c>JOIN</c>.</summary>
    public override bool SupportsJoinHints => true;

    /// <summary>
    /// Inserts the join <paramref name="hint"/> before the <c>JOIN</c> keyword of the already-rendered
    /// keyword, e.g. <c>inner join</c> with <c>loop</c> becomes <c>inner loop join</c>. A <c>null</c>
    /// hint delegates to the plain keyword.
    /// </summary>
    public override string MakeJoinKeyword(JoinType joinType, JoinStrictness strictness, bool isGlobal, string? hint, KeywordCase keywordCase = KeywordCase.Lower)
    {
        var keyword = MakeJoinKeyword(joinType, strictness, isGlobal, keywordCase);

        if (hint is null)
            return keyword;

        // The ANSI form omits INNER; the hinted form spells it out (INNER LOOP JOIN).
        if (joinType == JoinType.Inner)
            keyword = Kw(keywordCase, " inner join ");

        var index = keyword.LastIndexOf("join", StringComparison.OrdinalIgnoreCase);
        if (index < 0)
            throw new NotSupportedException($"A join hint cannot be applied to the {joinType} join");

        return keyword[..index] + hint + " " + keyword[index..];
    }

    /// <summary>SQL Server renders tables-in-scope hints as a <c>WITH (...)</c> table hint on every table.</summary>
    public override bool SupportsTablesInScopeHints => true;

    /// <summary>Renders the tables-in-scope hints as a <c>with (hint, ...)</c> suffix on a table.</summary>
    public override string MakeTablesInScopeHints(IReadOnlyList<string> hints, KeywordCase keywordCase = KeywordCase.Lower)
        => Kw(keywordCase, " with (") + string.Join(", ", hints) + ")";

    /// <summary>SQL Server renders index hints as a <c>WITH (INDEX(...))</c> table hint.</summary>
    public override IIndexHintRenderer? IndexHints => SqlServerIndexHintRenderer.Instance;

    /// <summary>SQL Server supports row locking through the <c>updlock</c>/<c>holdlock</c> table hints.</summary>
    public override ILockRenderer Lock => SqlServerLockRenderer.Instance;

    /// <summary>SQL Server renders the result set as JSON through a trailing <c>FOR JSON</c> clause.</summary>
    public override bool SupportsForJson => true;

    /// <summary>Renders the trailing <c>FOR JSON</c> clause with its mode, root and null-value options.</summary>
    public override string MakeForJson(ForJsonClause clause, KeywordCase keywordCase = KeywordCase.Lower)
    {
        var sqlBuilder = new StringBuilder(Kw(keywordCase, "for json "));
        sqlBuilder.Append(Kw(keywordCase, clause.Mode == ForJsonMode.Auto ? "auto" : "path"));

        if (!string.IsNullOrEmpty(clause.Root))
            sqlBuilder.Append(Kw(keywordCase, ", root('")).Append(clause.Root.Replace("'", "''")).Append("')");

        if (clause.IncludeNullValues)
            sqlBuilder.Append(Kw(keywordCase, ", include_null_values"));

        return sqlBuilder.ToString();
    }

    /// <summary>SQL Server renders the result set as XML through a trailing <c>FOR XML</c> clause.</summary>
    public override bool SupportsForXml => true;

    /// <summary>Renders the trailing <c>FOR XML</c> clause with its mode, element name, root and elements options.</summary>
    public override string MakeForXml(ForXmlClause clause, KeywordCase keywordCase = KeywordCase.Lower)
    {
        var sqlBuilder = new StringBuilder(Kw(keywordCase, "for xml "));
        sqlBuilder.Append(Kw(keywordCase, clause.Mode switch
        {
            ForXmlMode.Raw => "raw",
            ForXmlMode.Auto => "auto",
            ForXmlMode.Explicit => "explicit",
            _ => "path"
        }));

        if (!string.IsNullOrEmpty(clause.ElementName))
            sqlBuilder.Append("('").Append(clause.ElementName.Replace("'", "''")).Append("')");

        if (!string.IsNullOrEmpty(clause.Root))
            sqlBuilder.Append(Kw(keywordCase, ", root('")).Append(clause.Root.Replace("'", "''")).Append("')");

        if (clause.Elements)
            sqlBuilder.Append(Kw(keywordCase, ", elements"));

        return sqlBuilder.ToString();
    }

    /// <summary>
    /// SQL Server 2022 introduced <c>greatest()</c>/<c>least()</c> with the standard syntax, so the
    /// base rendering applies. The functions are unavailable on older servers, but the dialect cannot
    /// detect the server version at SQL-generation time.
    /// </summary>
    public override bool SupportsGreatestLeast => true;

    // SQL Server 2012+ supports the ANSI percent_rank()/cume_dist() window functions.
    /// <summary>SQL Server 2012+ implements the <c>percent_rank</c>/<c>cume_dist</c> window functions.</summary>
    public override bool SupportsPercentRankCumeDist => true;

    /// <summary>SQL Server renders percentiles as the <c>PERCENTILE_CONT</c>/<c>PERCENTILE_DISC</c> analytic functions (no exact ordered-set aggregate form).</summary>
    public override bool SupportsPercentileWindow => true;

    /// <summary>SQL Server 2017 introduced <c>string_agg</c>; it has no array type, so <c>array_agg</c> stays unavailable.</summary>
    public override bool SupportsStringAgg => true;

    /// <summary>Renders a lateral source as <c>CROSS APPLY</c> or <c>OUTER APPLY</c>.</summary>
    public override string MakeApply(JoinType applyType, string source, KeywordCase keywordCase = KeywordCase.Lower) => applyType switch
    {
        JoinType.CrossApply => Kw(keywordCase, " cross apply ") + source,
        JoinType.OuterApply => Kw(keywordCase, " outer apply ") + source,
        _ => base.MakeApply(applyType, source, keywordCase)
    };

    /// <summary>Renders the SQL Server column store type for a mapped property, unwrapping 
    /// <c>Nullable&lt;T&gt;</c> and enums. This closed map is the single DDL storage-type definition
    /// for the provider; migration generators delegate here instead of keeping their own copy.</summary>
    /// <param name="type">The provider (storage) CLR type of the column.</param>
    /// <returns>The DDL column type name, without nullability decoration.</returns>
    public override string MakeColumnType(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsEnum)
            type = Enum.GetUnderlyingType(type);
        if (type == typeof(byte[])) return "varbinary(max)";
        if (type == typeof(bool)) return "bit";
        if (type == typeof(byte)) return "tinyint";
        if (type == typeof(short) || type == typeof(sbyte)) return "smallint";
        if (type == typeof(int) || type == typeof(ushort)) return "int";
        if (type == typeof(long) || type == typeof(uint)) return "bigint";
        if (type == typeof(float)) return "real";
        if (type == typeof(double)) return "float";
        if (type == typeof(decimal)) return "decimal(38,18)";
        if (type == typeof(string) || type == typeof(char)) return "nvarchar(max)";
        if (type == typeof(Guid)) return "uniqueidentifier";
        if (type == typeof(DateOnly)) return "date";
        if (type == typeof(TimeOnly) || type == typeof(TimeSpan)) return "time(7)";
        if (type == typeof(DateTime)) return "datetime2(7)";
        if (type == typeof(DateTimeOffset)) return "datetimeoffset(7)";
        throw new NotSupportedException($"SQL Server Initial has no storage mapping for provider type '{type}'.");
    }

    /// <summary>Maps the CLR type to its SQL Server column type (<c>tinyint</c>, <c>smallint</c>, <c>int</c>, <c>bigint</c>, <c>real</c>, <c>float</c>, <c>decimal</c>).</summary>
    public override string MakeTypeName(Type type) => type switch
    {
        _ when type == typeof(SqlServerGeometry) => "geometry",
        _ when type == typeof(SqlServerGeography) => "geography",
        _ when typeof(IVectorValue).IsAssignableFrom(type) => throw new NotSupportedException(
            $"SQL Server cannot generate a vector column for CLR type '{type.Name}' without a declared dimension. Create the column explicitly as VECTOR(n)."),
        _ when type == typeof(byte) => "tinyint",
        _ when type == typeof(short) => "smallint",
        _ when type == typeof(int) => "int",
        _ when type == typeof(long) => "bigint",
        _ when type == typeof(float) => "real",
        _ when type == typeof(double) => "float",
        _ when type == typeof(decimal) => "decimal(38,18)",
        _ when type == typeof(DateTimeOffset) => "datetimeoffset",
        _ => base.MakeTypeName(type)
    };

    /// <summary>
    /// Renders <c>try_cast(expression as &lt;type&gt;)</c> through the closed conversion map. The map is
    /// deliberately separate from <see cref="MakeTypeName"/>: that one falls back to <c>type.Name</c>,
    /// which is invalid T-SQL for <c>bool</c>/<c>Guid</c>/<c>DateTime</c>/<c>string</c> and wrong for
    /// <c>TimeSpan</c> (ticks). Lengths and precisions are fixed in the map (no configurable
    /// length/precision yet); the server applies its native truncation and rounding. An unmapped target
    /// is refused before the command is prepared.
    /// </summary>
    /// <exception cref="NotSupportedException">The target has no entry in the closed map.</exception>
    public override string MakeTryCast(string expression, Type targetType) =>
        $"try_cast({expression} as {TryConversionTypeName("TRY_CAST", targetType)})";

    /// <summary>
    /// Renders <c>try_convert(&lt;type&gt;, expression[, style])</c> through the same closed map. A
    /// <see langword="null"/> <paramref name="style"/> omits the argument; a supplied style (including a
    /// typed SQL NULL) is the native style argument and keeps the server's NULL-style semantics, which is
    /// a NULL result even for a convertible value.
    /// </summary>
    /// <exception cref="NotSupportedException">The target has no entry in the closed map.</exception>
    public override string MakeTryConvert(string expression, Type targetType, string? style)
    {
        var sqlType = TryConversionTypeName("TRY_CONVERT", targetType);
        return style is null
            ? $"try_convert({sqlType}, {expression})"
            : $"try_convert({sqlType}, {expression}, {style})";
    }

    /// <summary>
    /// The closed CLR-to-SQL Server conversion map shared by <c>TRY_CAST</c> and <c>TRY_CONVERT</c>. It
    /// never falls through to a CLR type name: an unmapped target is an explicit refusal naming the
    /// calling member and the target.
    /// </summary>
    private static string TryConversionTypeName(string member, Type targetType)
    {
        var type = Nullable.GetUnderlyingType(targetType) ?? targetType;

        return type switch
        {
            _ when type == typeof(byte) => "tinyint",
            _ when type == typeof(short) => "smallint",
            _ when type == typeof(int) => "int",
            _ when type == typeof(long) => "bigint",
            _ when type == typeof(float) => "real",
            _ when type == typeof(double) => "float(53)",
            _ when type == typeof(decimal) => "decimal(38,18)",
            _ when type == typeof(bool) => "bit",
            _ when type == typeof(Guid) => "uniqueidentifier",
            _ when type == typeof(DateTime) => "datetime2(7)",
            _ when type == typeof(DateTimeOffset) => "datetimeoffset(7)",
            _ when type == typeof(TimeSpan) => "time(7)",
            _ when type == typeof(string) => "nvarchar(4000)",
            _ => throw new NotSupportedException(
                $"The {member} function cannot map CLR target '{type.Name}' to a supported SQL Server conversion type.")
        };
    }

    /// <summary>
    /// SQL Server evaluates <c>avg</c> over an integer column as an integer and truncates the
    /// fractional part. Widen the argument to <c>float</c> inside the aggregate; casting the
    /// aggregate result cannot recover the discarded fraction.
    /// </summary>
    public override string MakeAverageArgument(string argument, Type inputType)
    {
        var type = Nullable.GetUnderlyingType(inputType) ?? inputType;
        return type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
            || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong)
            ? $"cast({argument} as float)"
            : argument;
    }

    // SQL Server has no length(); its equivalent is len().
    /// <summary>SQL Server has no <c>length</c>; it renders <c>len(value)</c>.</summary>
    public override string MakeStringLength(string value) => $"len({value})";

    /// <summary>Renders the one-based position through <c>charindex(substring, value)</c> (0 when absent).</summary>
    protected override string MakeStringPosition(string value, string substring) =>
        $"charindex({substring}, {value})";

    /// <summary>Renders the one-based position from a zero-based start through <c>charindex(substring, value, start + 1)</c>.</summary>
    protected override string MakeStringPosition(string value, string substring, string start) =>
        $"charindex({substring}, {value}, {start} + 1)";

    /// <summary>Renders <c>replicate(value, count)</c>.</summary>
    public override string MakeRepeat(string value, string count) => $"replicate({value}, {count})";

    /// <summary>Renders <c>reverse(value)</c>.</summary>
    protected override string MakeStringReverse(string value) => $"reverse({value})";

    /// <summary>SQL Server renders CLR format specifiers through <c>FORMAT</c> (a .NET formatter).</summary>
    public override IStringFormatFunctions? StringFormats => SqlServerStringFormats.Instance;

    /// <summary>SQL Server supports a per-expression <c>COLLATE</c> clause.</summary>
    public override bool SupportsCollation => true;

    /// <inheritdoc/>
    public override string MakeCollate(string value, string collation, KeywordCase keywordCase = KeywordCase.Lower) =>
        value + Kw(keywordCase, " collate ") + collation;

    /// <summary>SQL Server can express ordinal comparison through the <c>Latin1_General_100_BIN2</c> collation.</summary>
    public override bool SupportsOrdinalComparison => true;

    /// <inheritdoc/>
    public override string MakeOrdinal(string value, bool ignoreCase)
    {
        const string Binary = "Latin1_General_100_BIN2";
        return ignoreCase ? $"lower({value}) collate {Binary}" : $"{value} collate {Binary}";
    }

    /// <summary>
    /// SQL Server 2025 matches with the RE2-based <c>REGEXP_LIKE</c>/<c>REGEXP_REPLACE</c>. The capability
    /// is unconditional: the static dialect cannot see the server version or
    /// <c>sys.databases.compatibility_level</c>, so translation targets 2025+ and SQL Server 2019/2022
    /// rejects the emitted call at execution. On 2025 the match additionally requires database
    /// compatibility level 170, while <c>REGEXP_REPLACE</c> is available at every level. Flags: <c>c</c>
    /// (case-sensitive, the default) or <c>i</c>.
    /// </summary>
    public override bool SupportsRegex => true;

    /// <inheritdoc/>
    public override string MakeRegexMatch(string value, string pattern, bool ignoreCase) =>
        $"regexp_like({value}, {SqlStringLiteralPolicy.SqlServer.Render(pattern, SqlStringLiteralRole.RegexPattern)}, {(ignoreCase ? "'i'" : "'c'")})";

    /// <inheritdoc/>
    public override string MakeRegexReplace(string value, string pattern, string replacement, bool ignoreCase) =>
        $"regexp_replace({value}, {SqlStringLiteralPolicy.SqlServer.Render(pattern, SqlStringLiteralRole.RegexPattern)}, {SqlStringLiteralPolicy.SqlServer.Render(replacement, SqlStringLiteralRole.RegexReplacement)}, 1, 0, {(ignoreCase ? "'i'" : "'c'")})";

    /// <summary>Renders <c>stuff(value, start + 1, count, newValue)</c>, or the truncated prefix when the count is <c>null</c>.</summary>
    public override string MakeStuff(string value, string start, string? count, string newValue) =>
        count is null
            ? $"substring({value}, 1, {start})"
            : $"stuff({value}, {start} + 1, {count}, {newValue})";

    /// <summary>
    /// SQL Server extracts date parts through <c>datepart(part, value)</c>; T-SQL spells day-of-year
    /// as <c>dayofyear</c>. The ISO week is <c>isowk</c>; dow/isodow are normalised against the
    /// session DATEFIRST through <c>datepart(weekday)</c> and <c>@@datefirst</c>.
    /// </summary>
    public override string MakeDatePart(string part, string value) => part switch
    {
        "doy" => $"datepart(dayofyear, {value})",
        "week" => $"datepart(isowk, {value})",
        "dow" => $"((datepart(weekday, {value}) + @@datefirst - 1) % 7)",
        "isodow" => $"(((datepart(weekday, {value}) + @@datefirst - 2) % 7) + 1)",
        "epoch" => $"cast(datediff_big(millisecond, '19700101', {value}) as float) / 1000.0",
        _ => $"datepart({part}, {value})"
    };

    /// <summary>SQL Server additionally accepts the normalised weekday and epoch date parts.</summary>
    public override bool SupportsDatePart(string part) =>
        part is "dow" or "isodow" or "epoch" || base.SupportsDatePart(part);

    /// <summary>
    /// SQL Server 2022 introduced <c>datetrunc(datepart, date)</c>. It takes an unquoted part name and
    /// uses singular spellings (the ANSI/PostgreSQL <c>microseconds</c>/<c>milliseconds</c> are mapped);
    /// <c>decade</c>/<c>century</c>/<c>millennium</c> have no T-SQL equivalent.
    /// </summary>
    public override bool SupportsDateTrunc => true;

    /// <summary>Accepts the date-trunc fields except <c>decade</c>, <c>century</c> and <c>millennium</c>, which T-SQL <c>datetrunc</c> lacks.</summary>
    public override bool SupportsDateTruncField(string field) =>
        field is not ("decade" or "century" or "millennium") && base.SupportsDateTruncField(field);

    /// <summary>Renders <c>datetrunc(part, value)</c>, mapping the plural ANSI sub-second names to the singular T-SQL ones.</summary>
    public override string MakeDateTrunc(string field, string value)
    {
        var part = field switch
        {
            "microseconds" => "microsecond",
            "milliseconds" => "millisecond",
            "decade" or "century" or "millennium" =>
                throw new NotSupportedException($"SQL Server datetrunc does not support the '{field}' field."),
            _ => field
        };

        return $"datetrunc({part}, {value})";
    }

    /// <summary>
    /// SQL Server has no interval arithmetic; addition is exposed through <c>dateadd</c> and the last
    /// day of the month through <c>eomonth</c>.
    /// </summary>
    public override bool SupportsDateArithmetic => true;

    /// <summary>Renders <c>dateadd(part, amount, value)</c>, folding <c>decade</c>/<c>century</c>/<c>millennium</c> onto a scaled <c>year</c>.</summary>
    public override string MakeDateAdd(string field, string amount, string value)
    {
        // T-SQL dateadd has no decade/century/millennium parts (datepart has them, dateadd does not),
        // so they are folded into a scaled year add; plural ANSI parts map to the singular T-SQL names.
        var (part, factor) = field switch
        {
            "microseconds" => ("microsecond", 1),
            "milliseconds" => ("millisecond", 1),
            "decade" => ("year", 10),
            "century" => ("year", 100),
            "millennium" => ("year", 1000),
            _ => (field, 1)
        };

        var scaled = factor == 1 ? amount : $"({amount}) * {factor}";

        return $"dateadd({part}, {scaled}, {value})";
    }

    /// <summary>SQL Server has a native <c>datetimeoffset</c>, so DTO operations are supported and preserve the value's offset.</summary>
    public override bool SupportsDateTimeOffsetTranslation => true;

    /// <summary>Renders the native offset-bearing <c>sysdatetimeoffset()</c>, or a zero-offset value built from the UTC clock.</summary>
    public override string MakeDateTimeOffsetNow(bool utc) =>
        utc ? "todatetimeoffset(sysutcdatetime(), '+00:00')" : "sysdatetimeoffset()";

    /// <summary>
    /// <c>dateadd</c> truncates a fractional amount in the requested unit, so a
    /// <see cref="System.DateTimeOffset"/> amount is scaled to the next finer unit that keeps the
    /// fraction. A ×1000 scale (seconds→milliseconds, milliseconds→microseconds) is an <c>int</c>
    /// product that overflows <c>dateadd</c>'s 32-bit amount for a large whole value (for example
    /// <c>AddSeconds(2_200_000)</c>), so the whole part is added in the requested unit and only the
    /// fractional remainder is scaled into the finer unit. Year/month amounts are CLR <c>int</c> and
    /// unchanged; the <c>datetimeoffset</c> operand is used directly so its offset is preserved.
    /// </summary>
    public override string MakeDateAdd(string field, string amount, string value, bool isDateTimeOffset)
    {
        if (!isDateTimeOffset)
            return MakeDateAdd(field, amount, value);

        // The ×1000 scaling is split so the emitted amount always fits the int parameter of dateadd:
        // the whole part stays in the coarse unit and only the fraction (< 1) is scaled, so even a
        // large literal amount such as AddSeconds(2_200_000) compiles to dateadd(second, 2200000, ...).
        if (field is "second" or "milliseconds")
        {
            var (coarse, fine) = field == "second" ? ("second", "millisecond") : ("millisecond", "microsecond");
            var whole = $"cast(floor({amount}) as int)";
            var remainder = $"cast(({amount} - floor({amount})) * 1000 as int)";

            return $"dateadd({coarse}, {whole}, dateadd({fine}, {remainder}, {value}))";
        }

        var (part, factor) = field switch
        {
            "day" => ("hour", 24),
            "hour" => ("minute", 60),
            "minute" => ("second", 60),
            _ => (field, 1)
        };

        var scaled = factor == 1 ? amount : $"({amount}) * {factor}";

        return $"dateadd({part}, {scaled}, {value})";
    }

    /// <summary>Renders <c>datediff(part, start, end)</c> with the singular T-SQL part names.</summary>
    public override string MakeDateDiff(string field, string start, string end) =>
        $"datediff({TSqlDatePart(field)}, {start}, {end})";

    /// <summary>Renders the 64-bit <c>datediff_big(part, start, end)</c> with the singular T-SQL part names.</summary>
    public override string MakeDateDiffBig(string field, string start, string end) =>
        $"datediff_big({TSqlDatePart(field)}, {start}, {end})";

    // T-SQL datediff uses the singular part names; plural ANSI parts map onto them.
    private static string TSqlDatePart(string field) => field switch
    {
        "microseconds" => "microsecond",
        "milliseconds" => "millisecond",
        _ => field
    };

    /// <summary>
    /// T-SQL <c>dateadd</c> on a <c>date</c> operand for a sub-day part drops the time of day (and
    /// <c>datediff</c> cannot see it), so a sub-day operand is promoted to <c>datetime2</c>.
    /// </summary>
    public override string PromoteDateOperand(string field, string value) =>
        IsSubDayField(field) ? $"cast({value} as datetime2)" : value;

    /// <summary>Renders <c>eomonth(value)</c>.</summary>
    public override string MakeEndOfMonth(string value) => $"eomonth({value})";

    /// <summary>Renders <c>datefromparts(year, month, day)</c>.</summary>
    public override string MakeDateFromParts(string year, string month, string day) =>
        $"datefromparts({year}, {month}, {day})";

    /// <summary>Renders <c>getutcdate()</c> for UTC or <c>getdate()</c> for local time.</summary>
    public override string MakeNow(bool utc) => utc ? "getutcdate()" : "getdate()";

    // T-SQL has no trunc; the 3-argument round(number, length, function) truncates when function is
    // non-zero. Its round() also requires the length argument, unlike the ANSI/Math single-argument form.
    /// <summary>Renders <c>round(number, 0, 1)</c> for <c>trunc</c> and <c>round(number, 0)</c> for the one-argument <c>round</c>.</summary>
    public override string MakeMathFunction(string name, IReadOnlyList<string> args) => (name, args.Count) switch
    {
        ("trunc", 1) => $"round({args[0]}, 0, 1)",
        ("round", 1) => $"round({args[0]}, 0)",
        // T-SQL has no POW; Math.Pow must render as POWER.
        ("pow", 2) => $"power({args[0]}, {args[1]})",
        // T-SQL names the two-argument arctangent ATN2, not ATAN2.
        ("atan2", 2) => $"atn2({args[0]}, {args[1]})",
        _ => base.MakeMathFunction(name, args)
    };

    /// <summary>T-SQL has no boolean type: a scalar boolean is materialised as <c>cast(case when ... then 1 else 0 end as bit)</c>.</summary>
    public override string MakeBooleanPredicate(string predicate, bool asPredicate)
    {
        // T-SQL has no boolean type: a predicate is valid only as a condition, so a scalar use has to
        // be materialised as a bit value (which keeps GetBoolean working).
        return asPredicate
            ? predicate
            : $"cast(case when {predicate} then 1 else 0 end as bit)";
    }

    /// <summary>
    /// T-SQL has no <c>IS [NOT] DISTINCT FROM</c> before SQL Server 2022, so both forms are emulated
    /// over the ordinary equality primitives as a two-valued guarded predicate. Captured operands need
    /// an explicit SQL type, which is resolved from the compared column's metadata.
    /// </summary>
    public override INullSafeComparisonRenderer? NullSafeComparison => SqlServerNullSafeComparisonRenderer.Instance;

    /// <summary>A bit value is not a valid T-SQL predicate, so it is compared with its true literal (<c>(value) = 1</c>).</summary>
    public override string MakeBooleanValuePredicate(string value)
    {
        // A bit value is not a valid predicate in T-SQL, so it has to be compared with its true
        // literal before it can be used in a condition context (WHERE, CASE test, AND/OR, NOT).
        return $"({value}) = 1";
    }

    /// <summary>T-SQL has no boolean type: <c>exists</c>/<c>any</c>/<c>all</c> are materialised as a bit scalar in a projection.</summary>
    public override string MakeSubqueryPredicate(string keyword, string query, bool asPredicate)
    {
        // SQL Server has no boolean type: EXISTS/ANY/ALL are valid only as a predicate, while a
        // scalar projection needs a CASE (a comparison is not a valid select list entry in T-SQL).
        if (keyword is "exists" or "any" or "all")
            return asPredicate
                ? base.MakeSubqueryPredicate(keyword, query, true)
                // The CASE literals are ints, so it is cast to bit to keep GetBoolean working.
                : $"cast(case when {base.MakeSubqueryPredicate(keyword, query, false)} then 1 else 0 end as bit)";

        return base.MakeSubqueryPredicate(keyword, query, asPredicate);
    }

    // T-SQL has both isnull and coalesce; isnull is kept as the historical rendering.
    /// <summary>T-SQL has both <c>isnull</c> and <c>coalesce</c>; this renders the historical <c>isnull(v1, v2)</c>.</summary>
    public override string MakeCoalesce(string v1, string v2) => $"isnull({v1},{v2})";

    /// <summary>Renders the boolean coalesce as <c>(isnull(v1, v2)) = 1</c> so it stays usable as a predicate.</summary>
    public override string MakeBoolCoalesce(string v1, string v2)
    {
        // A bit expression is not a valid predicate in T-SQL, so compare it with 1; the result is
        // still a bit value and therefore remains usable as a projection.
        return $"({MakeCoalesce(v1, v2)}) = 1";
    }

    /// <summary>Materialises a boolean-valued CASE as a <c>bit</c> scalar, compared with <c>1</c> in a predicate context.</summary>
    public override string MakeCase(string caseExpression, bool isBooleanResult, bool asPredicate, KeywordCase keywordCase = KeywordCase.Lower)
    {
        if (!isBooleanResult)
            return caseExpression;

        // T-SQL has no boolean type: a boolean-valued CASE has to be materialised as a bit scalar.
        var bitValue = Kw(keywordCase, "cast(") + caseExpression + Kw(keywordCase, " as bit)");

        // A bit scalar is not a valid predicate, so a condition context compares it with 1. The
        // result of that comparison is boolean, which is exactly what the predicate needs.
        return asPredicate ? bitValue + " = 1" : bitValue;
    }

    /// <summary>Renders <c>count_big(...)</c> for the large form (<c>count</c> otherwise), preserving the <c>distinct</c> modifier.</summary>
    public override string MakeCount(bool distinct, bool big)
    {
        // count_big returns bigint while count returns int; the SQL Server provider can express both.
        if (big)
            return distinct ? "count_big(distinct " : "count_big(";

        return base.MakeCount(distinct, false);
    }

    /// <summary>Renders <c>offset n rows</c> and an optional <c>fetch next m rows only|with ties</c>.</summary>
    public override void MakePage(Paging paging, StringBuilder sqlBuilder, KeywordCase keywordCase = KeywordCase.Lower)
    {
        // T-SQL accepts WITH TIES only in TOP(n); OFFSET/FETCH permits ONLY. Refuse the combination before
        // any fragment is appended so preparation fails closed instead of the server rejecting invalid SQL.
        if (paging.HasWithTies && paging.Offset > 0)
            throw new NotSupportedException("SQL Server does not support WITH TIES with a non-zero OFFSET. Use WithTies() without OFFSET.");

        sqlBuilder.Append(Kw(keywordCase, "offset ")).Append(paging.Offset).Append(Kw(keywordCase, " rows"));

        if (paging.Limit > 0)
            sqlBuilder.Append(SqlText.NewLine).Append(Kw(keywordCase, "fetch next ")).Append(paging.Limit)
                .Append(Kw(keywordCase, paging.HasWithTies ? " rows with ties" : " rows only"));
    }

    /// <summary>SQL Server supports <c>TOP(n) WITH TIES</c> and <c>FETCH NEXT ... WITH TIES</c>.</summary>
    public override bool SupportsWithTies => true;

    // SQL Server rejects OFFSET/FETCH without ORDER BY, so a constant sort has to be injected.
    /// <summary>Injects a constant sort because SQL Server rejects <c>OFFSET</c>/<c>FETCH</c> without an <c>ORDER BY</c>.</summary>
    public override string? GetPagingOrderBy(QueryCommand queryCommand)
        => queryCommand.Paging.IsEmpty ? null : "(select null as anyorder)";

    /// <summary>SQL Server renders the inline limit as <c>top(n)</c>, or <c>top(n) with ties</c>.</summary>
    public override bool MakeTop(int limit, bool withTies, out string? topStmt, KeywordCase keywordCase = KeywordCase.Lower)
    {
        topStmt = Kw(keywordCase, withTies ? $"top({limit}) with ties" : $"top({limit})");
        return true;
    }

    /// <summary>Returns <c>TOP_N</c> when the selected approximate vector-search grammar needs it.</summary>
    public override string? ApproximateVectorSearchTopNArgumentName
        => _vectorSearchSyntax == SqlServerVectorSearchSyntax.TopN ? "TOP_N" : null;

    /// <summary>Renders the explicitly selected SQL Server approximate vector-search TOP form.</summary>
    public override string MakeApproximateTop(string limitSql, KeywordCase keywordCase = KeywordCase.Lower)
    {
        var top = Kw(keywordCase, "top (") + limitSql + ")";
        return _vectorSearchSyntax == SqlServerVectorSearchSyntax.WithApproximate
            ? top + Kw(keywordCase, " with approximate")
            : top;
    }

    // T-SQL has no RECURSIVE keyword: a recursive CTE is declared with `with` alone, so the flag is
    // intentionally ignored.
    /// <summary>T-SQL has no <c>RECURSIVE</c> keyword, so the flag is ignored and <c>with</c> is always rendered.</summary>
    public override string MakeWith(bool recursive, KeywordCase keywordCase = KeywordCase.Lower) => Kw(keywordCase, "with ");

    // MAXRECURSION overrides the 100-level default. The option is appended at the end of the
    // statement; the builder supplies the depth requested by the CTE declaration.
    /// <summary>Renders the trailing <c>option (maxrecursion n)</c> clause.</summary>
    public override string? MakeMaxRecursion(int maxRecursion, KeywordCase keywordCase = KeywordCase.Lower) =>
        Kw(keywordCase, "option (maxrecursion ") + maxRecursion + ")";

    /// <summary>SQL Server renders statement-level hints as a trailing <c>OPTION (...)</c> clause.</summary>
    public override bool SupportsQueryHints => true;

    /// <summary>SQL Server implements the <c>iif</c> conditional function and the <c>choose</c> value picker.</summary>
    public override IIifRenderer Iif => SqlServerIifRenderer.Instance;

    /// <summary>SQL Server is the only provider with the <c>choose</c> value-picker function.</summary>
    public override bool SupportsChoose => true;

    /// <summary>
    /// SQL Server renders <c>current_user</c>/<c>session_user</c> as the ANSI keywords and the
    /// database/schema/version information through <c>db_name()</c>/<c>schema_name()</c>/<c>@@version</c>.
    /// </summary>
    public override ISessionInfoFunctions SessionInfoFunctions => SqlServerSessionInfoFunctions.Instance;

    /// <summary>SQL Server can generate a random UUID through <c>newid()</c>; it has no v7 generator.</summary>
    public override IUuidGenerators UuidGenerators => SqlServerUuidGenerators.Instance;

    /// <summary>SQL Server renders every cross-provider scalar function (<c>lpad</c>/<c>rpad</c> through <c>replicate</c>).</summary>
    public override IScalarFunctions ScalarFunctions => SqlServerScalarFunctions.Instance;

    /// <summary>
    /// SQL Server renders the T-SQL-only scalar functions (<c>patindex</c>, <c>quotename</c>, the
    /// trigonometric functions, the SQL/JSON constructors and aggregates, …). The renderer is bound to
    /// this dialect instance so the version-gated names answer from the caller's declaration and never
    /// from the version-blind singleton.
    /// </summary>
    public override ISqlServerFunctions? SqlServerFunctions => _sqlServerFunctions;

    /// <summary>SQL Server 2025 has the native <c>BASE64_ENCODE</c> function over <c>varbinary</c>.</summary>
    public override bool SupportsBase64Encode => true;

    /// <inheritdoc/>
    public override string MakeBase64Encode(string value) =>
        $"BASE64_ENCODE({TypedNull(value, "varbinary(8000)")})";

    /// <summary>SQL Server 2025 has the native <c>BASE64_DECODE</c> function returning <c>varbinary</c>.</summary>
    public override bool SupportsBase64Decode => true;

    /// <inheritdoc/>
    public override string MakeBase64Decode(string value) =>
        $"BASE64_DECODE({TypedNull(value, "varchar(8000)")})";

    /// <summary>SQL Server has the <c>CRYPT_GEN_RANDOM</c> cryptographic generator over a constant or variable length.</summary>
    public override bool SupportsCryptGenRandom => true;

    /// <inheritdoc/>
    public override string MakeCryptGenRandom(string length)
    {
        var argument = TypedNull(length, "int");
        return $"CASE WHEN {argument} IS NULL THEN CAST(NULL AS varbinary(8000)) ELSE CRYPT_GEN_RANDOM({argument}) END";
    }

    /// <summary>
    /// Replaces the bare <c>null</c> token of a literal NULL argument with the provider's typed NULL,
    /// so the argument keeps the SQL input type the function declares instead of relying on an
    /// implicit conversion SQL Server does not perform.
    /// </summary>
    private static string TypedNull(string value, string sqlType) =>
        value == "null" ? $"CAST(NULL AS {sqlType})" : value;


    /// <summary>Appends the hints as an <c>option (...)</c> clause, folding an existing <c>maxrecursion</c> option into it.</summary>
    public override string RenderQueryHints(string sql, IReadOnlyList<string> hints, string? maxRecursionOption, KeywordCase keywordCase = KeywordCase.Lower)
    {
        // T-SQL allows only one OPTION clause per statement. When the query also declared a CTE
        // maxrecursion option, fold it into the same clause instead of emitting a second one. The
        // option text is produced by MakeMaxRecursion, so extracting its body stays local to this
        // dialect and the caller does not append it separately.
        var option = Kw(keywordCase, " option (");
        if (maxRecursionOption is not null)
        {
            var open = maxRecursionOption.IndexOf('(');
            var body = maxRecursionOption[(open + 1)..^1];
            return sql + option + body + ", " + string.Join(", ", hints) + ")";
        }

        return sql + option + string.Join(", ", hints) + ")";
    }
}

internal sealed class SqlServerIifRenderer : IIifRenderer
{
    public static readonly SqlServerIifRenderer Instance = new();

    public string Render(string condition, string whenTrue, string whenFalse) =>
        $"iif({condition}, {whenTrue}, {whenFalse})";
}

internal sealed class SqlServerSessionInfoFunctions : ISessionInfoFunctions
{
    public static readonly SqlServerSessionInfoFunctions Instance = new();

    public bool Supports(string name) =>
        name is "current_user" or "session_user" or "current_schema" or "current_database" or "version"
            or "sqlserver.server_name" or "sqlserver.host_id" or "sqlserver.host_name"
            or "sqlserver.app_name" or "sqlserver.suser_name" or "sqlserver.original_login" or "sqlserver.spid";

    public string Render(string name) => name switch
    {
        "current_user" => "current_user",
        "session_user" => "session_user",
        "current_schema" => "schema_name()",
        "current_database" => "db_name()",
        "version" => "@@version",
        "sqlserver.server_name" => "@@SERVERNAME",
        "sqlserver.host_id" => "HOST_ID()",
        "sqlserver.host_name" => "HOST_NAME()",
        "sqlserver.app_name" => "APP_NAME()",
        "sqlserver.suser_name" => "SUSER_NAME()",
        "sqlserver.original_login" => "ORIGINAL_LOGIN()",
        "sqlserver.spid" => "@@SPID",
        _ => throw new NotSupportedException($"The {name} session information function is not supported by SQL Server.")
    };
}

internal sealed class SqlServerUuidGenerators : IUuidGenerators
{
    public static readonly SqlServerUuidGenerators Instance = new();

    public bool Supports(string name) => name is "gen_random_uuid";

    public string Render(string name) => name switch
    {
        "gen_random_uuid" => "newid()",
        _ => throw new NotSupportedException($"The {name} UUID generator function is not supported by SQL Server.")
    };
}

internal sealed class SqlServerXmlFunctions : IXmlFunctions
{
    public static readonly SqlServerXmlFunctions Instance = new();

    public bool Supports(string name) => name is "value" or "query" or "exist" or "nodes";

    public string Render(string name, string operand, IReadOnlyList<string> args) =>
        $"{operand}.{name}({string.Join(", ", args)})";
}

internal sealed class SqlServerTableSampleMethods : ITableSampleMethods
{
    public static readonly SqlServerTableSampleMethods Instance = new();

    public bool Supports(TableSampleMethod method) => method == TableSampleMethod.System;

    public string Render(TableSampleMethod method, double percent, double? seed, KeywordCase keywordCase = KeywordCase.Lower)
    {
        var text = SqlKeywords.Of(keywordCase, " tablesample (") + percent.ToString(System.Globalization.CultureInfo.InvariantCulture) + SqlKeywords.Of(keywordCase, " percent)");
        return seed is { } value
            ? text + SqlKeywords.Of(keywordCase, " repeatable (") + value.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")"
            : text;
    }
}

internal sealed class SqlServerPivotRenderer(SqlServerDialect dialect) : IPivotRenderer
{
    public string RenderPivot(PivotExpression pivot, string source, string aggregateColumn, string forColumn, string alias, KeywordCase keywordCase = KeywordCase.Lower)
    {
        var sb = new StringBuilder(source);
        sb.Append(SqlKeywords.Of(keywordCase, " pivot (")).Append(pivot.Aggregate.ToString().ToLowerInvariant()).Append('(')
          .Append(aggregateColumn).Append(SqlKeywords.Of(keywordCase, ") for ")).Append(forColumn).Append(SqlKeywords.Of(keywordCase, " in ("));

        for (var i = 0; i < pivot.Values.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(dialect.Escape(pivot.Values[i].Value));
        }

        sb.Append("))").Append(dialect.MakeTableAlias(alias, keywordCase));
        return sb.ToString();
    }

    public string RenderUnpivot(PivotExpression pivot, string source, string alias, KeywordCase keywordCase = KeywordCase.Lower)
    {
        var sb = new StringBuilder(source);
        sb.Append(SqlKeywords.Of(keywordCase, " unpivot (")).Append(dialect.Escape(pivot.UnpivotValueColumn!)).Append(SqlKeywords.Of(keywordCase, " for "))
          .Append(dialect.Escape(pivot.UnpivotNameColumn!)).Append(SqlKeywords.Of(keywordCase, " in ("));

        for (var i = 0; i < pivot.Columns.Count; i++)
        {
            if (i > 0) sb.Append(", ");
            sb.Append(dialect.Escape(pivot.Columns[i].Column));
        }

        sb.Append("))").Append(dialect.MakeTableAlias(alias, keywordCase));
        return sb.ToString();
    }
}

internal sealed class SqlServerLockRenderer : ILockRenderer
{
    public static readonly SqlServerLockRenderer Instance = new();

    public bool UsesTableHints => true;

    /// <summary>SQL Server supports a per-source lock as a table hint placed on the chosen source.</summary>
    public bool SupportsSourceLocks => true;

    public string Render(LockMode mode, KeywordCase keywordCase = KeywordCase.Lower) =>
        Render(mode, LockWaitMode.Wait, keywordCase);

    public string Render(LockMode mode, LockWaitMode wait, KeywordCase keywordCase = KeywordCase.Lower) =>
        SqlKeywords.Of(keywordCase, (mode == LockMode.Share ? "holdlock" : "updlock") + wait switch
        {
            LockWaitMode.Wait => "",
            LockWaitMode.NoWait => ", nowait",
            LockWaitMode.SkipLocked => ", readpast",
            _ => throw new ArgumentOutOfRangeException(nameof(wait), wait, "Unknown locking wait mode.")
        });

    /// <summary>
    /// The table-hint token is placed on the chosen source by the builder, so the resolved target alias
    /// does not change the token; the overload is additive and never widens a targeted lock.
    /// </summary>
    public string Render(LockMode mode, LockWaitMode wait, KeywordCase keywordCase, string? targetAlias)
        => Render(mode, wait, keywordCase);
}

internal sealed class SqlServerIndexHintRenderer : IIndexHintRenderer
{
    public static readonly SqlServerIndexHintRenderer Instance = new();

    public bool MergesWithTableHints => true;

    public string? RenderIndexHint(IReadOnlyList<string> indexes, IndexHintKind kind, KeywordCase keywordCase = KeywordCase.Lower)
    {
        if (kind == IndexHintKind.Ignore)
            throw new NotSupportedException("SQL Server has no index-ignore hint; only INDEX(...) is supported.");

        if (indexes.Count == 0)
            throw new NotSupportedException("SQL Server index hints require at least one index name.");

        return SqlKeywords.Of(keywordCase, "index(") + string.Join(", ", indexes) + ")";
    }
}

/// <summary>
/// SQL Server rendering of the culture-invariant CLR format specifiers through the CLR-based
/// <c>FORMAT</c> function, which accepts the same <c>N</c>/<c>F</c>/<c>D</c>/<c>X</c> specifiers and
/// custom date/time format strings. The current language is assumed to be invariant (see the
/// limitations guide); only the portable token subset is validated.
/// </summary>
internal sealed class SqlServerStringFormats : IStringFormatFunctions
{
    internal static readonly SqlServerStringFormats Instance = new();

    public bool SupportsNumber(char specifier) => specifier is 'N' or 'F' or 'D' or 'X';

    public string RenderNumber(string value, char specifier, int precision)
    {
        var clr = precision < 0 ? specifier.ToString() : $"{specifier}{precision}";
        return $"format({value}, '{clr}')";
    }

    public bool SupportsDateFormat(string clrFormat) => TryMapDate(clrFormat, out _);

    public string RenderDate(string value, string clrFormat) =>
        TryMapDate(clrFormat, out var native)
            ? $"format({value}, '{native}')"
            : throw new NotSupportedException($"The date/time format string '{clrFormat}' is not supported by SQL Server.");

    private static bool TryMapDate(string format, out string native)
    {
        var sb = new StringBuilder(format.Length);
        var i = 0;

        while (i < format.Length)
        {
            if (Match(format, i, "yyyy")) { sb.Append("yyyy"); i += 4; }
            else if (Match(format, i, "yy")) { sb.Append("yy"); i += 2; }
            else if (Match(format, i, "MM")) { sb.Append("MM"); i += 2; }
            else if (Match(format, i, "dd")) { sb.Append("dd"); i += 2; }
            else if (Match(format, i, "HH")) { sb.Append("HH"); i += 2; }
            else if (Match(format, i, "mm")) { sb.Append("mm"); i += 2; }
            else if (Match(format, i, "ss")) { sb.Append("ss"); i += 2; }
            else if (format[i] is '-' or '/' or '.' or ':' or ' ') { sb.Append(format[i]); i++; }
            else { native = string.Empty; return false; }
        }

        native = sb.ToString();
        return true;
    }

    private static bool Match(string value, int index, string token) =>
        index + token.Length <= value.Length && string.CompareOrdinal(value, index, token, 0, token.Length) == 0;
}

/// <summary>
/// Renders the cross-provider scalar functions of <see cref="CommonFunctions"/> on SQL Server. The
/// string functions are native (<c>LEFT</c>/<c>RIGHT</c>, <c>REPLICATE</c>, <c>REVERSE</c>,
/// <c>CONCAT_WS</c>, <c>TRANSLATE</c>, <c>ASCII</c>, <c>CHAR</c>, <c>SPACE</c>); <c>lpad</c>/<c>rpad</c>
/// are emulated because T-SQL has no such functions.
/// </summary>
internal sealed class SqlServerScalarFunctions : IScalarFunctions
{
    internal static readonly SqlServerScalarFunctions Instance = new();

    /// <inheritdoc/>
    public bool Supports(string name) => name is
        "left" or "right" or "lpad" or "rpad" or "repeat" or "reverse" or "space" or
        "concat_ws" or "translate" or "ascii" or "char" or
        "bit_length" or "octet_length" or "cot" or "degrees" or "radians" or "pi";

    /// <inheritdoc/>
    public string Render(string name, IReadOnlyList<string> args) => name switch
    {
        "left" => $"left({args[0]}, {args[1]})",
        "right" => $"right({args[0]}, {args[1]})",

        // T-SQL has no lpad/rpad: replicate the fill to the requested length, concatenate on the padded
        // side and take that many characters. `right` also truncates an over-long value, matching lpad.
        "lpad" => $"right(replicate({Pad(args)}, {args[1]}) + {args[0]}, {args[1]})",
        "rpad" => $"left({args[0]} + replicate({Pad(args)}, {args[1]}), {args[1]})",
        "repeat" => $"replicate({args[0]}, {args[1]})",
        "reverse" => $"reverse({args[0]})",
        "space" => $"space({args[0]})",
        "concat_ws" => $"concat_ws({string.Join(", ", args)})",
        "translate" => $"translate({args[0]}, {args[1]}, {args[2]})",
        "ascii" => $"ascii({args[0]})",
        "char" => $"char({args[0]})",

        // T-SQL has no bit_length/octet_length; DATALENGTH returns the byte count.
        "bit_length" => $"datalength({args[0]}) * 8",
        "octet_length" => $"datalength({args[0]})",
        "cot" => $"cot({args[0]})",
        // T-SQL DEGREES/RADIANS return the argument's own type, so an integer literal would truncate
        // (radians(180) is 3); cast to float to keep the fractional result.
        "degrees" => $"degrees(cast({args[0]} as float))",
        "radians" => $"radians(cast({args[0]} as float))",
        "pi" => "pi()",
        _ => throw new NotSupportedException($"The {name} function is not supported by SQL Server.")
    };

    private static string Pad(IReadOnlyList<string> args) => args.Count == 3 ? args[2] : "' '";
}

/// <summary>
/// Renders the SQL Server-only T-SQL scalar functions of <see cref="SqlServerFunctions"/>: the string
/// functions (<c>PATINDEX</c>, <c>QUOTENAME</c>, <c>SOUNDEX</c>, <c>DIFFERENCE</c>,
/// <c>STRING_ESCAPE</c>, <c>UNICODE</c>, <c>NCHAR</c>, <c>FORMAT</c>), the trigonometric functions,
/// the date functions (<c>DATENAME</c>, <c>DATE_BUCKET</c>, the clock/offset/<c>*FROMPARTS</c>
/// family), the binary/system functions (<c>HASHBYTES</c>, <c>NEWSEQUENTIALID</c>, <c>CHECKSUM</c>,
/// <c>COMPRESS</c>, <c>DECOMPRESS</c>), the <c>RAND</c>/<c>STUFF</c> scalars, the metadata
/// functions (<c>COL_LENGTH</c>, <c>OBJECT_ID</c>, <c>DB_ID</c>, <c>SCHEMA_NAME</c>, <c>FILE_ID</c>,
/// <c>ISDATE</c>, <c>STR</c>, <c>FORMATMESSAGE</c> and the rest of the metadata A–D families) and
/// the SQL/JSON constructors, aggregates and predicates. The date part names are emitted unquoted
/// (the T-SQL convention), the alternating
/// <c>json_object</c>/<c>json_objectagg</c> arguments are joined with the <c>:</c> key separator.
/// </summary>
internal sealed class SqlServerSpecificFunctions : ISqlServerFunctions
{
    private readonly SqlServerDialect _dialect;

    internal SqlServerSpecificFunctions(SqlServerDialect dialect) => _dialect = dialect;

    /// <summary>The SQL Server identity surface is exposed next to the T-SQL scalar library.</summary>
    bool ISqlServerFunctions.SupportsSessionIdentity => true;

    /// <inheritdoc/>
    public bool Supports(string name) =>
        (name is
            "patindex" or "quotename" or "soundex" or "difference" or "string_escape" or "unicode" or
            "nchar" or "format" or "acos" or "asin" or "atan" or "atn2" or
            "square" or "datename" or "date_bucket" or "hashbytes" or
            "newsequentialid" or "json_array" or "json_object" or "json_arrayagg" or "json_objectagg" or
            "json_contains" or "json_path_exists" or
            "sysdatetime" or "sysdatetimeoffset" or "sysutcdatetime" or "switchoffset" or
            "todatetimeoffset" or "timefromparts" or "smalldatetimefromparts" or "datetimefromparts" or
            "datetime2fromparts" or "datetimeoffsetfromparts" or
            "checksum" or "binary_checksum" or "compress" or "decompress" or
            "rand" or "stuff" or
            "col_length" or "col_name" or "ident_incr" or "ident_seed" or "index_col" or
            "object_definition" or "object_id" or "object_name" or "object_schema_name" or "stats_date" or
            "db_id" or "db_name" or "original_db_name" or "schema_id" or "schema_name" or
            "type_id" or "type_name" or
            "filegroup_id" or "filegroup_name" or "file_id" or "file_idex" or "file_name" or
            "current_request_id" or "current_timezone" or "current_timezone_id" or
            "current_transaction_id" or
            "formatmessage" or "getansinull" or "ident_current" or
            "isdate" or "isnumeric" or "min_active_rowversion" or
            "parsename" or "publishingservername" or "parse" or "try_parse" or
            "rowcount_big" or "scope_identity" or "str" or "xact_state" or
            "next_value_for" or "nextval" or
            "try_cast" or "try_convert")
        || (name == "regexp_count" && _dialect.SupportsSqlServer2025Functions)
        || (name == "vector_distance" && _dialect.SupportsVectorSearch)
        || ((name is "regexp_substr" or "regexp_instr" or "regexp_matches"
                or "edit_distance" or "edit_distance_similarity"
                or "jaro_winkler_distance" or "jaro_winkler_similarity")
            && _dialect.SupportsSqlServer2025Functions)
        || ((name is "left_shift" or "right_shift" or "bit_count" or "get_bit" or "set_bit")
            && _dialect.SupportsSqlServer2022Functions);

    /// <inheritdoc/>
    public string? GetUnsupportedReason(string name) => name switch
    {
        "vector_distance" => Unsupported("VECTOR_DISTANCE", requiredMajor: 17, _dialect.SupportsVectorSearch),
        "regexp_count" => Unsupported("REGEXP_COUNT", requiredMajor: 17, _dialect.SupportsSqlServer2025Functions),
        "regexp_substr" => Unsupported("REGEXP_SUBSTR", requiredMajor: 17, _dialect.SupportsSqlServer2025Functions),
        "regexp_instr" => Unsupported("REGEXP_INSTR", requiredMajor: 17, _dialect.SupportsSqlServer2025Functions),
        "regexp_matches" => Unsupported("REGEXP_MATCHES", requiredMajor: 17, _dialect.SupportsSqlServer2025Functions),
        "edit_distance" => Unsupported("EDIT_DISTANCE", requiredMajor: 17, _dialect.SupportsSqlServer2025Functions),
        "edit_distance_similarity" => Unsupported("EDIT_DISTANCE_SIMILARITY", requiredMajor: 17, _dialect.SupportsSqlServer2025Functions),
        "jaro_winkler_distance" => Unsupported("JARO_WINKLER_DISTANCE", requiredMajor: 17, _dialect.SupportsSqlServer2025Functions),
        "jaro_winkler_similarity" => Unsupported("JARO_WINKLER_SIMILARITY", requiredMajor: 17, _dialect.SupportsSqlServer2025Functions),
        "regexp_split_to_table" => Unsupported("REGEXP_SPLIT_TO_TABLE", requiredMajor: 17, _dialect.SupportsSqlServer2025Functions),
        "product" => Unsupported("PRODUCT", requiredMajor: 17, _dialect.SupportsProductAggregate),
        "approx_count_distinct" => Unsupported("APPROX_COUNT_DISTINCT", requiredMajor: 15, _dialect.SupportsApproxCountDistinctAggregate),
        "approx_percentile_cont" => Unsupported("APPROX_PERCENTILE_CONT", requiredMajor: 16, _dialect.SupportsApproxPercentileCont),
        "approx_percentile_disc" => Unsupported("APPROX_PERCENTILE_DISC", requiredMajor: 16, _dialect.SupportsApproxPercentileDisc),
        "left_shift" => Unsupported("LEFT_SHIFT", requiredMajor: 16, _dialect.SupportsSqlServer2022Functions),
        "right_shift" => Unsupported("RIGHT_SHIFT", requiredMajor: 16, _dialect.SupportsSqlServer2022Functions),
        "bit_count" => Unsupported("BIT_COUNT", requiredMajor: 16, _dialect.SupportsSqlServer2022Functions),
        "get_bit" => Unsupported("GET_BIT", requiredMajor: 16, _dialect.SupportsSqlServer2022Functions),
        "set_bit" => Unsupported("SET_BIT", requiredMajor: 16, _dialect.SupportsSqlServer2022Functions),
        _ => null
    };

    /// <summary>
    /// Builds the version-specific refusal for a gated name, or <see langword="null"/> when the name
    /// is supported by this dialect's declared state (the caller then keeps its generic message).
    /// </summary>
    private string? Unsupported(string sqlName, int requiredMajor, bool supported) =>
        supported
            ? null
            : $"The {sqlName} function requires SQL Server major version {requiredMajor} or later; "
                + $"declared major version: {_dialect.DeclaredMajorVersion?.ToString(CultureInfo.InvariantCulture) ?? "unspecified"}.";

    /// <inheritdoc/>
    public string Render(string name, IReadOnlyList<string> args) => name switch
    {
        "vector_distance" => $"VECTOR_DISTANCE({args[0]}, {args[1]}, {args[2]})",
        // SQL Server 2025 regex scalar: int count of the non-overlapping matches (0 when none, NULL
        // when the input is NULL).
        "regexp_count" => $"regexp_count({args[0]}, {args[1]})",
        // SQL Server 2025 regex scalars with the native optional positional arguments; omitted and
        // supplied-NULL arguments are distinct call shapes and are passed through unchanged.
        "regexp_substr" or "regexp_instr" => $"{name}({string.Join(", ", args)})",
        // SQL Server 2025 fuzzy matching; the optional maximum_distance of edit_distance is passed
        // through as rendered (the translator refuses a wider operand before SQL).
        "edit_distance" or "edit_distance_similarity"
            or "jaro_winkler_distance" or "jaro_winkler_similarity" =>
            $"{name}({string.Join(", ", args)})",
        // Legacy string-only arm: the translator routes the whole bit family through RenderBit, which
        // also knows the operand type. A direct caller of this arm keeps the int operand shape.
        "left_shift" => RenderBit(name, args[0], "int", args[1], null),
        "patindex" => $"patindex({args[0]}, {args[1]})",
        "quotename" => args.Count == 2 ? $"quotename({args[0]}, {args[1]})" : $"quotename({args[0]})",
        "soundex" => $"soundex({args[0]})",
        "difference" => $"difference({args[0]}, {args[1]})",
        "string_escape" => $"string_escape({args[0]}, {args[1]})",
        "unicode" => $"unicode({args[0]})",
        "nchar" => $"nchar({args[0]})",
        "format" => args.Count == 3
            ? $"format({args[0]}, {args[1]}, {args[2]})"
            : $"format({args[0]}, {args[1]})",
        "acos" or "asin" or "atan" or "square" =>
            $"{name}({args[0]})",
        "atn2" => $"atn2({args[0]}, {args[1]})",
        "datename" => $"datename({DatePart(args[0])}, {args[1]})",
        "date_bucket" => args.Count == 4
            ? $"date_bucket({DatePart(args[0])}, {args[1]}, {args[2]}, {args[3]})"
            : $"date_bucket({DatePart(args[0])}, {args[1]}, {args[2]})",
        "hashbytes" => $"hashbytes({args[0]}, {args[1]})",
        "newsequentialid" => "newsequentialid()",
        "json_array" => $"json_array({string.Join(", ", args)})",
        "json_object" => $"json_object({JsonPairs(args)})",
        "json_arrayagg" => $"json_arrayagg({args[0]})",
        "json_objectagg" => $"json_objectagg({args[0]} : {args[1]})",
        "json_contains" => $"json_contains({args[0]}, {args[1]}, {args[2]})",
        "json_path_exists" => $"json_path_exists({args[0]}, {args[1]})",
        "sysdatetime" => "sysdatetime()",
        "sysdatetimeoffset" => "sysdatetimeoffset()",
        "sysutcdatetime" => "sysutcdatetime()",
        "switchoffset" => $"switchoffset({args[0]}, {args[1]})",
        "todatetimeoffset" => $"todatetimeoffset({args[0]}, {args[1]})",
        "timefromparts" => $"timefromparts({string.Join(", ", args)})",
        "smalldatetimefromparts" => $"smalldatetimefromparts({string.Join(", ", args)})",
        "datetimefromparts" => $"datetimefromparts({string.Join(", ", args)})",
        "datetime2fromparts" => $"datetime2fromparts({string.Join(", ", args)})",
        "datetimeoffsetfromparts" => $"datetimeoffsetfromparts({string.Join(", ", args)})",
        "checksum" => $"checksum({string.Join(", ", args)})",
        "binary_checksum" => $"binary_checksum({string.Join(", ", args)})",
        "compress" => $"compress({args[0]})",
        "decompress" => $"decompress({args[0]})",
        "rand" => args.Count == 0 ? "rand()" : $"rand({args[0]})",
        "stuff" => $"stuff({args[0]}, {args[1]}, {args[2]}, {args[3]})",
        "col_length" => $"col_length({args[0]}, {args[1]})",
        "col_name" => $"col_name({args[0]}, {args[1]})",
        "ident_incr" => $"ident_incr({args[0]})",
        "ident_seed" => $"ident_seed({args[0]})",
        "index_col" => $"index_col({args[0]}, {args[1]}, {args[2]})",
        "object_definition" => $"object_definition({args[0]})",
        "object_id" => args.Count == 2
            ? $"object_id({args[0]}, {args[1]})"
            : $"object_id({args[0]})",
        "object_name" => args.Count == 2
            ? $"object_name({args[0]}, {args[1]})"
            : $"object_name({args[0]})",
        "object_schema_name" => args.Count == 2
            ? $"object_schema_name({args[0]}, {args[1]})"
            : $"object_schema_name({args[0]})",
        "stats_date" => $"stats_date({args[0]}, {args[1]})",
        "db_id" => args.Count == 0 ? "db_id()" : $"db_id({args[0]})",
        "db_name" => args.Count == 0 ? "db_name()" : $"db_name({args[0]})",
        "original_db_name" => "original_db_name()",
        "schema_id" => args.Count == 0 ? "schema_id()" : $"schema_id({args[0]})",
        "schema_name" => args.Count == 0 ? "schema_name()" : $"schema_name({args[0]})",
        "type_id" => $"type_id({args[0]})",
        "type_name" => $"type_name({args[0]})",
        "filegroup_id" => $"filegroup_id({args[0]})",
        "filegroup_name" => $"filegroup_name({args[0]})",
        "file_id" => $"file_id({args[0]})",
        "file_idex" => $"file_idex({args[0]})",
        "file_name" => $"file_name({args[0]})",
        "current_request_id" => "current_request_id()",
        "current_timezone" => "current_timezone()",
        "current_timezone_id" => "current_timezone_id()",
        "current_transaction_id" => "current_transaction_id()",
        "formatmessage" => $"formatmessage({string.Join(", ", args)})",
        "getansinull" => args.Count == 0 ? "getansinull()" : $"getansinull({args[0]})",
        "ident_current" => $"ident_current({args[0]})",
        "isdate" => $"isdate({args[0]})",
        "isnumeric" => $"isnumeric({args[0]})",
        "min_active_rowversion" => "min_active_rowversion()",
        "parsename" => $"parsename({args[0]}, {args[1]})",
        "publishingservername" => "publishingservername()",
        "rowcount_big" => "rowcount_big()",
        "scope_identity" => "scope_identity()",
        "str" => $"str({string.Join(", ", args)})",
        "parse" => ParseExpression("PARSE", args[0]),
        "try_parse" => ParseExpression("TRY_PARSE", args[0]),
        "xact_state" => "xact_state()",
        // The sequence name arrives already bracket-quoted by the translator; both aliases render the
        // same T-SQL sequence expression.
        "next_value_for" or "nextval" => $"next value for {args[0]}",
        _ => throw new NotSupportedException($"The {name} function is not supported by SQL Server.")
    };

    /// <summary>
    /// Renders the SQL Server bit-manipulation family with typed arguments and typed-NULL branches. SQL
    /// Server rejects a bare <c>left_shift(null, …)</c> with Msg 8116, so a NULL argument never reaches
    /// the native call: the guard returns a typed NULL of the result type (<c>tinyint</c>/<c>smallint</c>/
    /// <c>int</c>/<c>bigint</c> for the shifts and <c>SET_BIT</c>, <c>bigint</c> for <c>BIT_COUNT</c>,
    /// <c>bit</c> for <c>GET_BIT</c>). The operand keeps its own SQL type, the shift amount is
    /// <c>bigint</c>, the bit offset is <c>int</c> and a supplied <c>SET_BIT</c> value is <c>bit</c>.
    /// </summary>
    public string RenderBit(string name, string operand, string operandType, string? amount, string? value) =>
        name switch
        {
            "left_shift" or "right_shift" => Shift(name, operand, operandType, Require(name, amount)),
            "bit_count" => BitCount(operand, operandType),
            "get_bit" => GetBit(operand, operandType, Require(name, amount)),
            "set_bit" => SetBit(operand, operandType, Require(name, amount), value),
            _ => throw new NotSupportedException($"The {name} function is not a bit-manipulation function.")
        };

    private static string Require(string name, string? amount) =>
        amount ?? throw new NotSupportedException($"The {name} function requires a shift or bit-offset argument.");

    /// <summary>Renders <c>LEFT_SHIFT</c>/<c>RIGHT_SHIFT</c> over a typed operand and a <c>bigint</c> shift.</summary>
    private static string Shift(string name, string operand, string operandType, string amount)
    {
        var value = TypedNull(operand, operandType);
        var shift = TypedNull(amount, "bigint");
        return $"CASE WHEN {value} IS NULL OR {shift} IS NULL THEN CAST(NULL AS {operandType}) "
            + $"ELSE {name}(cast({value} as {operandType}), cast({shift} as bigint)) END";
    }

    /// <summary>Renders <c>BIT_COUNT</c>: the engine returns <c>bigint</c>, so the NULL branch is too.</summary>
    private static string BitCount(string operand, string operandType)
    {
        var value = TypedNull(operand, operandType);
        return $"CASE WHEN {value} IS NULL THEN CAST(NULL AS bigint) "
            + $"ELSE bit_count(cast({value} as {operandType})) END";
    }

    /// <summary>Renders <c>GET_BIT</c>: the engine returns <c>bit</c>, so the NULL branch is too.</summary>
    private static string GetBit(string operand, string operandType, string offset)
    {
        var value = TypedNull(operand, operandType);
        var position = TypedNull(offset, "int");
        return $"CASE WHEN {value} IS NULL OR {position} IS NULL THEN CAST(NULL AS bit) "
            + $"ELSE get_bit(cast({value} as {operandType}), cast({position} as int)) END";
    }

    /// <summary>
    /// Renders <c>SET_BIT</c> with the two- or three-argument native form. An omitted bit value keeps the
    /// native default (1); an explicitly NULL value is guarded into a NULL result instead of silently
    /// becoming the default.
    /// </summary>
    private static string SetBit(string operand, string operandType, string offset, string? bitValue)
    {
        var value = TypedNull(operand, operandType);
        var position = TypedNull(offset, "int");

        if (bitValue is null)
            return $"CASE WHEN {value} IS NULL OR {position} IS NULL THEN CAST(NULL AS {operandType}) "
                + $"ELSE set_bit(cast({value} as {operandType}), cast({position} as int)) END";

        var bit = TypedNull(bitValue, "bit");
        return $"CASE WHEN {value} IS NULL OR {position} IS NULL OR {bit} IS NULL "
            + $"THEN CAST(NULL AS {operandType}) "
            + $"ELSE set_bit(cast({value} as {operandType}), cast({position} as int), cast({bit} as bit)) END";
    }

    /// <summary>Replaces the bare <c>null</c> token with a typed NULL so the argument keeps its type.</summary>
    private static string TypedNull(string value, string sqlType) =>
        value == "null" ? $"CAST(NULL AS {sqlType})" : value;

    /// <summary>Strips the surrounding single quotes a constant date-part string is rendered with.</summary>
    private static string DatePart(string value) =>
        value.Length >= 2 && value[0] == '\'' && value[^1] == '\'' ? value[1..^1] : value;

    /// <summary>
    /// Renders the frozen decimal parsing form: the result is always typed <c>decimal(38,18)</c>, the
    /// culture is the literal <c>en-US</c> and never a parameter, and a literal NULL argument keeps
    /// its text input type.
    /// </summary>
    private static string ParseExpression(string function, string value)
    {
        var input = value == "null" ? "CAST(NULL AS nvarchar(4000))" : value;
        return $"CASE WHEN {input} IS NULL THEN CAST(NULL AS decimal(38,18)) ELSE {function}({input} AS decimal(38,18) USING N'en-US') END";
    }

    /// <summary>Renders the alternating key/value arguments of <c>JSON_OBJECT</c> as <c>key : value</c> pairs.</summary>
    private static string JsonPairs(IReadOnlyList<string> args)
    {
        if (args.Count % 2 != 0)
            throw new NotSupportedException("json_object requires an even number of key/value arguments.");

        var parts = new string[args.Count / 2];
        for (var i = 0; i < parts.Length; i++)
            parts[i] = $"{args[i * 2]} : {args[(i * 2) + 1]}";

        return string.Join(", ", parts);
    }
}

/// <summary>
/// Renders the explicit null-safe comparison helpers on SQL Server, which has no
/// <c>IS [NOT] DISTINCT FROM</c> on the supported version floor. Both forms are emulated over ordinary
/// equality as an always-two-valued guarded predicate:
/// <c>(a is not null and b is not null and a = b) or (a is null and b is null)</c>, with distinct as its
/// logical complement. The result is never UNKNOWN, so a scalar projection only needs the existing
/// Boolean lowering (<c>cast(case when ... then 1 else 0 end as bit)</c>).
/// </summary>
internal sealed class SqlServerNullSafeComparisonRenderer : INullSafeComparisonRenderer
{
    internal static readonly SqlServerNullSafeComparisonRenderer Instance = new();

    /// <inheritdoc/>
    public NullSafeComparisonDisposition DistinctDisposition => NullSafeComparisonDisposition.Emulated;

    /// <inheritdoc/>
    public NullSafeComparisonDisposition NotDistinctDisposition => NullSafeComparisonDisposition.Emulated;

    /// <summary>
    /// A comparison operand that SQL Server cannot bind without an explicit type is rejected instead of
    /// being sent untyped, so this renderer requires the metadata-derived SQL type.
    /// </summary>
    public bool RequiresTypedNullOperands => true;

    /// <inheritdoc/>
    public string RenderDistinct(string left, string right) => $"(not {Guarded(left, right)})";

    /// <inheritdoc/>
    public string RenderNotDistinct(string left, string right) => Guarded(left, right);

    private static string Guarded(string left, string right) =>
        $"(({left} is not null and {right} is not null and {left} = {right}) or ({left} is null and {right} is null))";
}
