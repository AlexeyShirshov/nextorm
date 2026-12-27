using System.Data.Common;
using System.Text;
using Microsoft.Data.Sqlite;
using NextORM.Core;

namespace NextORM.Sqlite;

/// <summary>SQLite dialect: <c>||</c> concatenation, <c>$name</c> parameters, <c>limit/offset</c> paging.</summary>
public sealed class SqliteDialect : SqlDialectBase
{
    /// <summary>Gets the shared SQLite dialect instance.</summary>
    public static readonly SqliteDialect Instance = new();

    /// <summary>Creates the SQLite dialect.</summary>
    public SqliteDialect() => PlanDialectIdentity.Register(this, typeof(SqliteDialect));

    /// <summary>Renders the SQLite column store type for a mapped property, unwrapping 
    /// <c>Nullable&lt;T&gt;</c> and enums. This closed map is the single DDL storage-type definition
    /// for the provider; migration generators delegate here instead of keeping their own copy.</summary>
    /// <param name="type">The provider (storage) CLR type of the column.</param>
    /// <returns>The DDL column type name, without nullability decoration.</returns>
    public override string MakeColumnType(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsEnum)
            type = Enum.GetUnderlyingType(type);
        if (type == typeof(byte[]))
            return "BLOB";
        if (type == typeof(bool) || type == typeof(byte) || type == typeof(sbyte) || type == typeof(short)
            || type == typeof(ushort) || type == typeof(int) || type == typeof(uint) || type == typeof(long))
            return "INTEGER";
        if (type == typeof(float) || type == typeof(double))
            return "REAL";
        if (type == typeof(string) || type == typeof(char) || type == typeof(decimal) || type == typeof(Guid)
            || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(TimeSpan)
            || type == typeof(DateOnly) || type == typeof(TimeOnly))
            return "TEXT";
        throw new NotSupportedException($"SQLite Initial has no storage mapping for provider type '{type}'.");
    }

    internal override string TemporaryViewSchema => "temp";

    internal override bool IsBatchReadSchemaIsolatedFromTemporarySources(string schema)
        => !schema.Equals(TemporaryViewSchema, StringComparison.OrdinalIgnoreCase);

    internal override StringComparer BatchTemporaryNameComparer => StringComparer.OrdinalIgnoreCase;

    // Microsoft.Data.Sqlite binds parameter names case-sensitively (probed: @P=1 and @p=2 in one
    // command sum to 3), unlike SQL Server/PostgreSQL.
    internal override StringComparer BatchParameterNameComparer => StringComparer.Ordinal;

    // Microsoft.Data.Sqlite also distinguishes prefixes: explicit @p/$p/:p descriptors bind
    // independently (probed sum 123 for 1/2/3), cross-prefix descriptors do not bind, and an
    // unprefixed descriptor is ambiguous across prefix forms.
    internal override bool BatchRawPreservesParameterPrefix => true;

    internal override bool SupportsEmptyTempTables => true;

    internal override bool SupportsTempTableWithoutRowId => true;

    internal override bool SupportsBoundedDelete => true;

    internal override int GetParameterLimit(DbConnection connection)
        => connection is SqliteConnection { Handle: { } handle }
            ? SQLitePCL.raw.sqlite3_limit(handle, SQLitePCL.raw.SQLITE_LIMIT_VARIABLE_NUMBER, -1)
            : base.GetParameterLimit(connection);

    internal override bool HasPerStatementParameterLimit => true;

    /// <summary>SQLite supports <c>SAVEPOINT</c>/<c>ROLLBACK TO</c>/<c>RELEASE</c> inside a transaction.</summary>
    public override bool SupportsSavepoints => true;

    // Microsoft.Data.Sqlite exposes a blob as a seekable SqliteBlob when it is read through
    // SequentialAccess, but only if the row has a rowid it can address lazily.
    /// <inheritdoc/>
    public override bool SupportsSequentialAccess => true;

    /// <inheritdoc/>
    public override string? LobLocatorColumn => "rowid";

    /// <inheritdoc/>
    public override string ConcatStringOperator => "||";

    /// <summary>SQLite has no stored procedures, so <c>ExecuteProcedure</c> is rejected by the base capability gate.</summary>
    public override bool SupportsStoredProcedures => false;

    /// <summary>SQLite emulates a table-valued parameter with a JSON document (<c>json_each</c>/<c>json_extract</c>).</summary>
    public override bool SupportsTableValuedParameters => true;

    /// <summary>SQLite renders the native <c>NULLS FIRST</c>/<c>NULLS LAST</c> ordering modifier.</summary>
    public override bool SupportsNullsOrdering => true;

    /// <inheritdoc/>
    public override string RenderOrderBy(string expressionSql, OrderDirection direction, NullsPosition nullsPosition)
        => NullsOrderingRenderer.RenderNative(expressionSql, direction, nullsPosition);

    /// <summary>SQLite has no native bulk-copy API: every bulk insert takes the portable <c>INSERT ... VALUES</c> path, so a <c>Mode.Native</c> request is refused instead of silently falling back.</summary>
    public override bool SupportsBulkCopy => false;

    // SQLite 3.35.0+ supports the ANSI INSERT ... RETURNING clause; last_insert_rowid() stays
    // available as a fallback but RETURNING is preferred because it is scoped to the statement.
    /// <inheritdoc/>
    public override bool SupportsReturning => true;

    /// <inheritdoc/>
    public override bool SupportsRangeColumns => true;
    /// <inheritdoc/>
    public override bool SupportsLastInsertId => true;

    // SQLite 3.33+ supports UPDATE ... FROM (compatible with the PostgreSQL spelling); the target stays
    // out of the FROM list and the join conditions are folded into WHERE. The FROM form is rendered by
    // the SqlDialectBase default.
    /// <inheritdoc/>
    public override bool SupportsUpdateJoin => true;
    /// <inheritdoc/>
    public override bool UpdateJoinRequiresFrom => true;

    // SQLite supports INSERT ... DEFAULT VALUES, but not the DEFAULT keyword as a value in a VALUES
    // list: a column's default is applied by omitting the column instead.
    /// <inheritdoc/>
    public override bool SupportsDefaultValues => true;

    // SQLite silently returns the first row of a scalar subquery that produces several rows, so
    // Single/SingleOrDefault inside a scalar subquery cannot be enforced by the engine.
    /// <inheritdoc/>
    public override bool EnforcesScalarSubqueryCardinality => false;

    // SQLite supports a raw SQL derived table (FROM (<sql>) AS alias).
    /// <inheritdoc/>
    public override bool SupportsRawSqlSource => true;

    // SQLite attaches databases as schemas ("main", "temp" or an ATTACHed name); there is no separate
    // schema level, so a schema/database override is a single qualifier rendered as <qualifier>.<table>.
    /// <inheritdoc/>
    public override bool SupportsCrossDatabase => true;

    /// <summary>
    /// Renders the SQLite single-qualifier form <c>database.table</c> (an attached database). A schema
    /// and a database name the same level here, so the two overrides are mutually exclusive.
    /// </summary>
    public override string MakeQualifiedTableName(string? server, string? database, string? schema, string table)
    {
        if (server is not null)
            throw new NotSupportedException("A linked-server table qualifier is not supported by this SQL dialect.");

        if (database is not null && schema is not null)
            throw new NotSupportedException("SQLite treats the database and the schema as the same qualifier; set only one of them.");

        return JoinTableQualifier(database ?? schema, table);
    }

    // SQLite 3.24.0+ expresses a key upsert as INSERT ... ON CONFLICT (<keys>) DO UPDATE SET.
    /// <inheritdoc/>
    public override bool SupportsOnConflict => true;

    // SQLite skips conflicting rows with either the INSERT OR IGNORE head (no conflict target needed)
    // or a trailing ON CONFLICT DO NOTHING when a target is known.
    /// <inheritdoc/>
    public override bool SupportsInsertIgnore => true;
    /// <inheritdoc/>
    public override bool SupportsOnConflictDoNothing => true;

    // SQLite 3.30+ accepts the FILTER (WHERE ...) aggregate clause.
    /// <inheritdoc/>
    public override AggregateFilterStyle AggregateFilterStyle => AggregateFilterStyle.AnsiFilter;

    // SQLite 3.33+ accepts the ANSI GROUP BY ROLLUP (...)/CUBE (...) form.
    /// <inheritdoc/>
    public override bool SupportsRollup => true;
    /// <inheritdoc/>
    public override bool SupportsCube => true;
    /// <inheritdoc/>
    public override bool SupportsGroupingSets => true;

    // SQLite aggregates strings through group_concat (there is no array_agg).
    /// <inheritdoc/>
    public override bool SupportsStringAgg => true;

    /// <inheritdoc/>
    public override string MakeStringAgg(string value, string delimiter) =>
        $"group_concat({value}, {delimiter})";

    /// <summary>SQLite exposes only the library version from the session/information family.</summary>
    public override ISessionInfoFunctions SessionInfoFunctions => SqliteSessionInfoFunctions.Instance;

    /// <summary>SQLite renders <c>left</c>/<c>right</c> through <c>substr</c>, <c>ascii</c> through <c>unicode</c> and gates the functions it lacks.</summary>
    public override IScalarFunctions ScalarFunctions => SqliteScalarFunctions.Instance;

    /// <summary>SQLite exposes its core scalars, JSON1, date helpers and math-extension functions through <see cref="SqliteFunctions"/>.</summary>
    public override ISqliteFunctions SqliteFunctions => SqliteFunctionRenderer.Instance;

    /// <summary>SQLite supports the built-in <c>json_each</c> and <c>json_tree</c> table-valued functions, plus the FTS5 table-valued search placeholder.</summary>
    public override bool SupportsTableFunction(string name) => name is "json_each" or "json_tree" or "fts5";

    // The FTS5 table-valued search is rendered by the generic TvfEntityBuilder<T> factory pipeline as
    // fts5(<table>, <query>) (the table token is a verbatim constant argument), then rewritten here to
    // the native <table>(<query>) form. The table token arrives as its own structured argument and is
    // echoed as one quoted identifier, so a token carrying commas, quotes, semicolons or comment text
    // can never split the call or become SQL fragments; the query stays as it was rendered (a bound
    // parameter for a captured value). This never reparses the serialized call text.
    /// <inheritdoc/>
    public override string WrapTableFunction(string name, string call, IReadOnlyList<string> arguments)
    {
        if (name != "fts5")
            return call;

        if (arguments.Count < 2)
            throw new NotSupportedException("The FTS5 table-valued search requires a table token and a query.");

        var table = arguments[0];
        if (string.IsNullOrEmpty(table))
            throw new NotSupportedException("The FTS5 table-valued search requires a non-empty constant table token.");

        return $"{QuoteIdentifier(table)}({arguments[1]})";
    }

    /// <inheritdoc/>
    public override bool SupportsGreatestLeast => true;

    /// <summary>SQLite 3.32+ renders the portable <c>iif</c> as <c>iif(condition, whenTrue, whenFalse)</c>.</summary>
    public override IIifRenderer Iif => SqliteIifRenderer.Instance;

    /// <summary>SQLite 3.25+ supports the ANSI <c>percent_rank</c>/<c>cume_dist</c> window functions.</summary>
    public override bool SupportsPercentRankCumeDist => true;

    /// <summary>SQLite 3.25+ supports <c>nth_value(value, n)</c> as a window function.</summary>
    public override bool SupportsNthValue => true;

    /// <summary>SQLite 3.25+ declares named windows (<c>WINDOW w AS (...)</c>) and references them with <c>OVER w</c>.</summary>
    public override bool SupportsNamedWindows => true;

    /// <summary>SQLite 3.28+ supports the <c>GROUPS</c> window frame unit.</summary>
    public override bool SupportsWindowFrameGroups => true;

    /// <summary>SQLite renders both null-safe comparison forms natively (<c>IS</c> / <c>IS NOT</c>).</summary>
    public override INullSafeComparisonRenderer? NullSafeComparison => SqliteNullSafeComparisonRenderer.Instance;

    /// <summary>SQLite 3.28+ supports the frame <c>EXCLUDE CURRENT ROW</c>/<c>GROUP</c>/<c>TIES</c>/<c>NO OTHERS</c> clause.</summary>
    public override bool SupportsWindowFrameExclusion => true;

    /// <inheritdoc/>
    public override string MakeGreatest(IReadOnlyList<string> args) =>
        args.Count == 1 ? $"({args[0]})" : $"max({string.Join(", ", args)})";

    /// <inheritdoc/>
    public override string MakeLeast(IReadOnlyList<string> args) =>
        args.Count == 1 ? $"({args[0]})" : $"min({string.Join(", ", args)})";

    // instr() is the one-based position primitive; SQLite has no reverse(), so string.LastIndexOf is
    // not available (the base throws a clear message).
    /// <inheritdoc/>
    protected override string MakeStringPosition(string value, string substring) =>
        $"instr({value}, {substring})";

    // There is no repeat(); a run of the (single-character) value is produced by replacing every '00'
    // of a zero blob's hex representation, whose length in bytes is its character count.
    /// <inheritdoc/>
    public override string MakeRepeat(string value, string count) =>
        $"replace(hex(zeroblob({count})), '00', {value})";

    /// <summary>SQLite renders CLR format specifiers through <c>printf</c>/<c>strftime</c>.</summary>
    public override IStringFormatFunctions? StringFormats => SqliteStringFormats.Instance;

    /// <summary>SQLite supports a per-expression <c>COLLATE</c> clause (built-in collations only).</summary>
    public override bool SupportsCollation => true;

    /// <inheritdoc/>
    public override string MakeCollate(string value, string collation, KeywordCase keywordCase = KeywordCase.Lower) =>
        value + Kw(keywordCase, " collate ") + collation;

    /// <summary>SQLite can express ordinal comparison through the built-in <c>BINARY</c> collation.</summary>
    public override bool SupportsOrdinalComparison => true;

    // SQLite's LIKE is case-insensitive for ASCII no matter the operand's COLLATE, so a byte-order
    // LIKE cannot be expressed; the case-sensitive ordinal Contains/StartsWith/EndsWith therefore
    // render through instr/substr (MakeOrdinalStringMatch) instead of LIKE, and SupportsOrdinalLike
    // stays false so no caller silently takes the LIKE route.
    /// <summary>SQLite's <c>LIKE</c> cannot be made byte-wise; the ordinal forms render through <c>instr</c>/<c>substr</c> instead.</summary>
    public override bool SupportsOrdinalLike => false;

    /// <inheritdoc/>
    public override string? MakeOrdinalStringMatch(string value, string substring, OrdinalStringMatchKind kind) => kind switch
    {
        OrdinalStringMatchKind.Contains => $"instr({value}, {substring}) > 0",
        OrdinalStringMatchKind.StartsWith => $"instr({value}, {substring}) = 1",
        // The suffix starting at length(value) - length(substring) + 1. A pattern longer than the
        // value makes the start 0 or negative, and the shortened suffix can never equal the longer
        // pattern, so the comparison stays false; a NULL operand propagates SQL NULL.
        OrdinalStringMatchKind.EndsWith => $"substr({value}, length({value}) - length({substring}) + 1) collate binary = {substring}",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown ordinal string match kind.")
    };

    /// <inheritdoc/>
    public override string MakeOrdinal(string value, bool ignoreCase) =>
        ignoreCase ? $"lower({value}) collate binary" : $"{value} collate binary";

    /// <summary>SQLite expresses a match with the registered <c>regexp</c> function (the <c>REGEXP</c> operator) and a registered <c>regexp_replace</c>.</summary>
    public override bool SupportsRegex => true;

    /// <inheritdoc/>
    public override string MakeRegexMatch(string value, string pattern, bool ignoreCase) =>
        $"{value} regexp {QuoteStringLiteral((ignoreCase ? "(?i)" : string.Empty) + pattern)}";

    /// <inheritdoc/>
    public override string MakeRegexReplace(string value, string pattern, string replacement, bool ignoreCase) =>
        $"regexp_replace({value}, {QuoteStringLiteral((ignoreCase ? "(?i)" : string.Empty) + pattern)}, {QuoteStringLiteral(replacement)})";

    // SQLite has no dateadd/datediff; it adjusts a date through a modifier string and measures
    // differences in seconds (or months for calendar parts).
    /// <inheritdoc/>
    public override bool SupportsDateArithmetic => true;

    /// <inheritdoc/>
    public override string MakeDateAdd(string field, string amount, string value)
    {
        // The modifier number carries its own sign, so the amount expression is concatenated into
        // the modifier string; there is no millisecond/month-quarter unit, so those fold.
        var (unit, factor, subSecond) = field switch
        {
            "microseconds" => ("seconds", 1_000_000, true),
            "milliseconds" => ("seconds", 1_000, true),
            "second" => ("seconds", 1, false),
            "minute" => ("minutes", 1, false),
            "hour" => ("hours", 1, false),
            "day" => ("days", 1, false),
            "week" => ("days", 7, false),
            "month" => ("months", 1, false),
            "quarter" => ("months", 3, false),
            "year" => ("years", 1, false),
            "decade" => ("years", 10, false),
            "century" => ("years", 100, false),
            "millennium" => ("years", 1000, false),
            _ => throw new NotSupportedException($"SQLite date_add does not support the '{field}' field.")
        };

        var scaled = subSecond
            ? $"({amount}) / {factor}.0"
            : factor == 1 ? amount : $"({amount}) * {factor}";

        var modifier = $"({scaled}) || ' {unit}'";

        // A sub-second shift goes through strftime to keep the fractional seconds.
        return subSecond
            ? $"strftime('%Y-%m-%d %H:%M:%f', {value}, {modifier})"
            : $"datetime({value}, {modifier})";
    }

    /// <inheritdoc/>
    public override string MakeDateDiff(string field, string start, string end)
    {
        var seconds = $"(strftime('%s', {end}) - strftime('%s', {start}))";

        return field switch
        {
            "microseconds" => $"({seconds} * 1000000)",
            "milliseconds" => $"({seconds} * 1000)",
            "second" => seconds,
            "minute" => $"({seconds} / 60)",
            "hour" => $"({seconds} / 3600)",
            "day" => $"({seconds} / 86400)",
            "week" => $"({seconds} / 604800)",
            "month" => MonthsDiff(start, end),
            "quarter" => $"({MonthsDiff(start, end)} / 3)",
            "year" => $"({MonthsDiff(start, end)} / 12)",
            _ => throw new NotSupportedException($"SQLite date_diff does not support the '{field}' field.")
        };
    }

    private static string MonthsDiff(string start, string end) =>
        $"((cast(strftime('%Y', {end}) as integer) * 12 + cast(strftime('%m', {end}) as integer)) - "
        + $"(cast(strftime('%Y', {start}) as integer) * 12 + cast(strftime('%m', {start}) as integer)))";

    /// <inheritdoc/>
    public override string MakeEndOfMonth(string value) =>
        $"date({value}, 'start of month', '+1 month', '-1 day')";

    /// <inheritdoc/>
    public override string MakeDateFromParts(string year, string month, string day) =>
        $"date(printf('%04d-%02d-%02d', {year}, {month}, {day}))";

    /// <inheritdoc/>
    public override string MakeCoalesce(string v1, string v2) => $"ifnull({v1}, {v2})";

    /// <inheritdoc/>
    public override string MakeParam(string name) => $"${name}";

    // SQLite has no now(); datetime('now') is UTC and is used for both local and UTC requests.
    /// <inheritdoc/>
    public override string MakeNow(bool utc) => "datetime('now')";

    /// <summary>SQLite has no native offset type; a <see cref="System.DateTimeOffset"/> is stored and manipulated as UTC text.</summary>
    public override bool SupportsDateTimeOffsetTranslation => true;

    /// <summary>
    /// Renders the UTC server clock with fractional seconds and an explicit <c>+00:00</c> offset. The
    /// value is text and is materialized as an offset-zero <see cref="System.DateTimeOffset"/>.
    /// </summary>
    public override string MakeDateTimeOffsetNow(bool utc) =>
        "strftime('%Y-%m-%d %H:%M:%f','now') || '+00:00'";

    /// <summary>
    /// SQLite extracts date parts through <c>strftime</c>; the result is cast back to an integer so
    /// that it materialises like the C# <c>DateTime.Year</c>/<c>Month</c>/... int properties.
    /// </summary>
    public override string MakeDatePart(string part, string value) => part switch
    {
        "year" => $"cast(strftime('%Y', {value}) as integer)",
        "month" => $"cast(strftime('%m', {value}) as integer)",
        "day" => $"cast(strftime('%d', {value}) as integer)",
        "hour" => $"cast(strftime('%H', {value}) as integer)",
        "minute" => $"cast(strftime('%M', {value}) as integer)",
        "second" => $"cast(strftime('%S', {value}) as integer)",
        "doy" => $"cast(strftime('%j', {value}) as integer)",
        "quarter" => $"cast((cast(strftime('%m', {value}) as integer) + 2) / 3 as integer)",
        // ISO week via the Thursday of the ISO week; %W has a week-0 and is not ISO 8601.
        "week" => $"cast((cast(strftime('%j', date({value}, '-3 days', 'weekday 4')) as integer) + 6) / 7 as integer)",
        "dow" => $"cast(strftime('%w', {value}) as integer)",
        "isodow" => $"((cast(strftime('%w', {value}) as integer) + 6) % 7 + 1)",
        "epoch" => $"((julianday({value}) - 2440587.5) * 86400.0)",
        _ => base.MakeDatePart(part, value)
    };

    /// <summary>SQLite additionally accepts the ISO week, the normalised weekdays and epoch.</summary>
    public override bool SupportsDatePart(string part) =>
        part is "dow" or "isodow" or "epoch" || base.SupportsDatePart(part);

    // SQLite's log() is base 10; the natural logarithm (Math.Log) is ln().
    /// <inheritdoc/>
    public override string MakeMathFunction(string name, IReadOnlyList<string> args) =>
        name == "log" && args.Count == 1
            ? $"ln({args[0]})"
            : base.MakeMathFunction(name, args);

    /// <inheritdoc/>
    public override void MakePage(Paging paging, StringBuilder sqlBuilder, KeywordCase keywordCase = KeywordCase.Lower)
    {
        sqlBuilder.Append(Kw(keywordCase, "limit ")).Append(paging.Limit > 0
            ? paging.Limit
            : -1);

        if (paging.Offset > 0)
            sqlBuilder.Append(Kw(keywordCase, " offset ")).Append(paging.Offset);
    }

    /// <summary>SQLite supports <c>INDEXED BY</c> and <c>NOT INDEXED</c>.</summary>
    public override IIndexHintRenderer? IndexHints => SqliteIndexHintRenderer.Instance;

    /// <summary>SQLite supports <c>CREATE [TEMPORARY] TABLE ... AS SELECT</c>.</summary>
    public override bool SupportsCreateTableAsSelect => true;

    /// <summary>SQLite accepts <c>IF NOT EXISTS</c> on <c>CREATE TABLE ... AS SELECT</c>.</summary>
    public override bool SupportsCreateTableAsSelectIfNotExists => true;

    /// <summary>SQLite has no <c>DbBatch</c>; the statements are joined with <c>;</c> into one command.</summary>
    public override bool SupportsBatch => true;

    /// <summary>
    /// SQLite 3.15+ has no server-side row type but supports the flat row constructor <c>(a, b)</c> as an
    /// operand of a row comparison (<c>(a, b) = (c, d)</c>); element access is not offered.
    /// </summary>
    public override ITupleRenderer? Tuple => SqliteTupleRenderer.Instance;
}

/// <summary>
/// Renders the SQLite flat row constructor <c>(a, b)</c>. Element access returns <see langword="null"/>:
/// SQLite has no server-side row field access, so <c>.ItemN</c> is valid only on an inline constructor
/// (folded by <c>TupleSqlTranslator</c>).
/// </summary>
internal sealed class SqliteTupleRenderer : ITupleRenderer
{
    public static readonly SqliteTupleRenderer Instance = new();

    public string RenderConstructor(IReadOnlyList<string> fields) => "(" + string.Join(", ", fields) + ")";

    public string? RenderElement(string row, int oneBasedIndex) => null;

    // SQLite's row membership grammar requires the VALUES keyword: (a, b) IN (VALUES (@p0, @p1), ...).
    public string RenderInValues(IReadOnlyList<string> rows) => "(VALUES " + string.Join(", ", rows) + ")";
}

internal sealed class SqliteIifRenderer : IIifRenderer
{
    public static readonly SqliteIifRenderer Instance = new();

    public string Render(string condition, string whenTrue, string whenFalse) =>
        $"iif({condition}, {whenTrue}, {whenFalse})";
}

internal sealed class SqliteSessionInfoFunctions : ISessionInfoFunctions
{
    public static readonly SqliteSessionInfoFunctions Instance = new();

    public bool Supports(string name) => name is "version";

    public string Render(string name) =>
        name == "version"
            ? "sqlite_version()"
            : throw new NotSupportedException($"The {name} session information function is not supported by SQLite.");
}

internal sealed class SqliteIndexHintRenderer : IIndexHintRenderer
{
    public static readonly SqliteIndexHintRenderer Instance = new();

    public bool MergesWithTableHints => false;

    public string? RenderIndexHint(IReadOnlyList<string> indexes, IndexHintKind kind, KeywordCase keywordCase = KeywordCase.Lower)
    {
        if (kind == IndexHintKind.Ignore)
            return SqlKeywords.Of(keywordCase, " not indexed");

        if (indexes.Count != 1)
            throw new NotSupportedException("SQLite index hints require exactly one index name (INDEXED BY takes a single index).");

        return SqlKeywords.Of(keywordCase, " indexed by ") + indexes[0];
    }
}

/// <summary>
/// SQLite rendering of the culture-invariant CLR format specifiers: <c>F</c>/<c>D</c>/<c>X</c> through
/// <c>printf</c> and date/time through <c>strftime</c>. The group separator (<c>N</c>) is not offered
/// because <c>printf</c> has no portable thousands grouping.
/// </summary>
internal sealed class SqliteStringFormats : IStringFormatFunctions
{
    internal static readonly SqliteStringFormats Instance = new();

    public bool SupportsNumber(char specifier) => specifier is 'F' or 'D' or 'X';

    public string RenderNumber(string value, char specifier, int precision) => specifier switch
    {
        'F' => $"printf('%.{Math.Max(precision, 0)}f', {value})",
        'D' => precision <= 0 ? $"printf('%d', {value})" : $"printf('%0{precision}d', {value})",
        'X' => precision <= 0 ? $"printf('%x', {value})" : $"printf('%0{precision}x', {value})",
        _ => throw new NotSupportedException($"The numeric format specifier '{specifier}' is not supported by SQLite.")
    };

    public bool SupportsDateFormat(string clrFormat) => TryMapDate(clrFormat, out _);

    public string RenderDate(string value, string clrFormat) =>
        TryMapDate(clrFormat, out var native)
            ? $"strftime('{native}', {value})"
            : throw new NotSupportedException($"The date/time format string '{clrFormat}' is not supported by SQLite.");

    private static bool TryMapDate(string format, out string native)
    {
        var sb = new StringBuilder(format.Length + 6);
        var i = 0;

        while (i < format.Length)
        {
            if (Match(format, i, "yyyy")) { sb.Append("%Y"); i += 4; }
            else if (Match(format, i, "yy")) { sb.Append("%y"); i += 2; }
            else if (Match(format, i, "MM")) { sb.Append("%m"); i += 2; }
            else if (Match(format, i, "dd")) { sb.Append("%d"); i += 2; }
            else if (Match(format, i, "HH")) { sb.Append("%H"); i += 2; }
            else if (Match(format, i, "mm")) { sb.Append("%M"); i += 2; }
            else if (Match(format, i, "ss")) { sb.Append("%S"); i += 2; }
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
/// Renders the cross-provider scalar functions of <see cref="CommonFunctions"/> on SQLite. SQLite has
/// no <c>lpad</c>/<c>rpad</c>, <c>repeat</c>, <c>reverse</c>, <c>space</c> or <c>translate</c>, so
/// those are unsupported; <c>left</c>/<c>right</c> are emulated with <c>substr</c> and <c>ascii</c>
/// maps to <c>unicode</c>.
/// </summary>
internal sealed class SqliteScalarFunctions : IScalarFunctions
{
    internal static readonly SqliteScalarFunctions Instance = new();

    /// <inheritdoc/>
    public bool Supports(string name) => name is
        "left" or "right" or "concat_ws" or "ascii" or "char" or
        "bit_length" or "octet_length" or "degrees" or "radians" or "pi";

    /// <inheritdoc/>
    public string Render(string name, IReadOnlyList<string> args) => name switch
    {
        // substr(X, 1, n) keeps the first n characters. For right, a start of length - n + 1 goes
        // negative once n exceeds the value, and SQLite reads a negative start from the end, so the
        // in-range case is guarded and the whole value is returned instead.
        "left" => $"substr({args[0]}, 1, {args[1]})",
        "right" => $"case when ({args[1]}) >= length({args[0]}) then {args[0]} else substr({args[0]}, length({args[0]}) - ({args[1]}) + 1, {args[1]}) end",
        "concat_ws" => $"concat_ws({string.Join(", ", args)})",
        "ascii" => $"unicode({args[0]})",
        "char" => $"char({args[0]})",

        // SQLite 3.43+ has octet_length(); bit_length is eight times it. There is no cot.
        "bit_length" => $"octet_length({args[0]}) * 8",
        "octet_length" => $"octet_length({args[0]})",
        "degrees" => $"degrees({args[0]})",
        "radians" => $"radians({args[0]})",
        "pi" => "pi()",
        _ => throw new NotSupportedException($"The {name} function is not supported by SQLite.")
    };
}

/// <summary>
/// Renders the explicit null-safe comparison helpers on SQLite, whose <c>IS</c> operator is the
/// native null-safe equality (<c>a IS b</c>, <c>a IS NOT b</c>). Both forms are two-valued, so the
/// result is a plain 0/1 value and needs no scalar legalisation.
/// </summary>
internal sealed class SqliteNullSafeComparisonRenderer : INullSafeComparisonRenderer
{
    internal static readonly SqliteNullSafeComparisonRenderer Instance = new();

    /// <inheritdoc/>
    public NullSafeComparisonDisposition DistinctDisposition => NullSafeComparisonDisposition.Native;

    /// <inheritdoc/>
    public NullSafeComparisonDisposition NotDistinctDisposition => NullSafeComparisonDisposition.Native;

    /// <inheritdoc/>
    public string RenderDistinct(string left, string right) => $"({left} is not {right})";

    /// <inheritdoc/>
    public string RenderNotDistinct(string left, string right) => $"({left} is {right})";
}
