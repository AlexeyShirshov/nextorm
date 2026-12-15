using System.Data.Common;
using System.Text;
using NextORM.Core;

namespace NextORM.MySql;

/// <summary>
/// MySQL dialect: backtick-quoted identifiers, <c>@name</c> parameters, <c>concat(...)</c>
/// concatenation (the <c>||</c> operator is logical OR by default in MySQL), <c>limit/offset</c>
/// paging and the standard-deviation/variance aggregate name mapping.
/// <para>
/// Declared non-sealed so that <c>NextORM.MariaDb</c> can derive its dialect from it.
/// </para>
/// </summary>
public class MySqlDialect : SqlDialectBase
{
    internal override int GetParameterLimit(DbConnection connection) => ushort.MaxValue;

    /// <summary>Gets the shared MySQL dialect instance.</summary>
    public static readonly MySqlDialect Instance = new();

    /// <summary>Creates the MySQL dialect.</summary>
    public MySqlDialect()
    {
        if (GetType() == typeof(MySqlDialect))
            PlanDialectIdentity.Register(this, typeof(MySqlDialect));
    }

    internal override bool SupportsBoundedDelete => true;

    /// <summary>
    /// MySQL supports <c>SAVEPOINT</c>/<c>ROLLBACK TO SAVEPOINT</c>/<c>RELEASE SAVEPOINT</c>; MariaDB
    /// inherits this value from its MySQL dialect base.
    /// </summary>
    public override bool SupportsSavepoints => true;

    /// <summary>A MySQL derived table (subquery in FROM) must have an alias.</summary>
    public override bool RequireSubqueryAlias => true;

    /// <summary>
    /// MySQL has no <c>RETURNING</c>; the generated identity is read back with a separate
    /// <c>SELECT LAST_INSERT_ID()</c>.
    /// </summary>
    public override bool SupportsLastInsertId => true;

    /// <inheritdoc/>
    public override bool SupportsRangeColumns => true;
    /// <inheritdoc/>
    public override string MakeLastInsertId(KeywordCase keywordCase = KeywordCase.Lower) => Kw(keywordCase, "select last_insert_id()");

    // MySQL/MariaDB insert an all-defaults row with the empty-column-list form and accept DEFAULT as a
    // value in the VALUES list.
    /// <inheritdoc/>
    public override bool SupportsDefaultValues => true;
    /// <inheritdoc/>
    public override string MakeDefaultValues(KeywordCase keywordCase = KeywordCase.Lower) => Kw(keywordCase, " () values ()");
    /// <inheritdoc/>
    public override bool SupportsColumnDefault => true;

    /// <summary>
    /// MySQL has a native bulk path: <c>MySqlBulkCopy</c> loads through <c>LOAD DATA LOCAL INFILE</c>,
    /// which requires <c>AllowLoadLocalInfile=true</c> on the connection and <c>local_infile</c> enabled
    /// on the server. Both are read-only preflight checks: a missing permission is never changed by
    /// nextorm, the portable <c>INSERT ... VALUES</c> path is used in <see cref="BulkInsertMode.Auto"/>,
    /// and <see cref="BulkInsertMode.Native"/> refuses by name instead of replaying through the portable
    /// path after a failed load.
    /// </summary>
    public override bool SupportsBulkCopy => true;

    /// <summary>MySQL/MariaDB batches through <c>MySqlBatch</c>.</summary>
    public override bool SupportsBatch => true;

    /// <summary>MySqlConnector maps <c>CommandType.StoredProcedure</c> to <c>CALL name(...)</c>.</summary>
    public override bool SupportsStoredProcedures => true;

    /// <summary>MySQL/MariaDB emulate a table-valued parameter with a JSON document (<c>JSON_TABLE</c>).</summary>
    public override bool SupportsTableValuedParameters => true;

    /// <summary>MySQL skips conflicting rows with the <c>INSERT IGNORE</c> head.</summary>
    public override bool SupportsInsertIgnore => true;

    /// <inheritdoc/>
    public override string MakeInsertIgnoreInto(KeywordCase keywordCase = KeywordCase.Lower) => Kw(keywordCase, "insert ignore into ");

    /// <summary>MySQL and MariaDB have a native <c>TRUNCATE TABLE</c>.</summary>
    public override bool SupportsTruncate => true;

    /// <summary>MySQL and MariaDB delete rows based on a join through the multi-table <c>DELETE &lt;alias&gt; FROM ... JOIN</c> form.</summary>
    public override bool SupportsDeleteJoin => true;

    /// <summary>MySQL and MariaDB update rows based on a join through the multi-table <c>UPDATE ... JOIN ... SET</c> form.</summary>
    public override bool SupportsUpdateJoin => true;

    /// <summary>
    /// Renders the MySQL/MariaDB multi-table update: the join specification sits between <c>UPDATE</c> and
    /// <c>SET</c>, and any filter follows the <c>SET</c> list. The <c>SET</c> list names the target through
    /// its alias.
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
        var sql = Kw(keywordCase, "update ") + fromAndJoins + Kw(keywordCase, " set ") + assignments;
        return string.IsNullOrEmpty(whereSql) ? sql : sql + Kw(keywordCase, " where ") + whereSql;
    }

    // MySQL/MariaDB express a key upsert as INSERT ... ON DUPLICATE KEY UPDATE, assigning the incoming
    // value through the VALUES(<column>) function (MariaDB has no `AS new` row alias).
    /// <inheritdoc/>
    public override bool SupportsOnDuplicateKey => true;
    /// <inheritdoc/>
    public override string MakeUpsertValueReference(string column, KeywordCase keywordCase = KeywordCase.Lower) => Kw(keywordCase, "values(") + column + ")";

    // MySQL 8.0.14+ spells the APPLY surface as an ANSI lateral join, which is the SqlDialectBase
    // default. MySQL only: MariaDB rejects the generated lateral syntax, so MariaDbDialect overrides
    // this to false rather than inheriting it.
    /// <inheritdoc/>
    public override bool SupportsApply => true;

    /// <summary>
    /// MySQL and MariaDB correlate a table function in <c>FROM</c> with the tables that precede it
    /// implicitly, so a bounded correlated <c>JSON_TABLE</c> APPLY renders the function itself as the join
    /// source. The derived wrapper cannot be used: MySQL rejects an outer reference inside a table function
    /// under <c>LATERAL</c> and MariaDB has no <c>LATERAL</c> keyword at all.
    /// </summary>
    public override bool SupportsDirectApplyTableFunction => true;

    /// <summary>MySQL/MariaDB support a raw SQL derived table (<c>FROM (&lt;sql&gt;) AS alias</c>).</summary>
    public override bool SupportsRawSqlSource => true;

    /// <summary>MySQL 5.7+ (and MariaDB 10.2+) render statement-level hints as inline optimizer hints.</summary>
    public override bool SupportsQueryHints => true;

    /// <summary>MySQL renders join/subquery/tables-in-scope hints as one <c>/*+ ... */</c> comment.</summary>
    public override bool SupportsInlineHints => true;

    /// <summary>MySQL expresses the subquery hint through the same <c>/*+ ... */</c> comment.</summary>
    public override bool SupportsSubQueryHints => true;

    /// <summary>
    /// Renders the statement-level hints as a <c>/*+ ... */</c> optimizer-hint comment immediately after
    /// the top-level <c>select</c> (the position MySQL and MariaDB require; a <c>WITH</c> prefix and
    /// subqueries are skipped). Neither has a <c>maxrecursion</c> option, so
    /// <paramref name="maxRecursionOption"/> is ignored.
    /// </summary>
    public override string RenderQueryHints(string sql, IReadOnlyList<string> hints, string? maxRecursionOption, KeywordCase keywordCase = KeywordCase.Lower)
    {
        var depth = 0;
        for (var i = 0; i < sql.Length; i++)
        {
            var c = sql[i];
            if (c is '\'' or '"' or '`')
            {
                var quote = c;
                for (i++; i < sql.Length; i++)
                {
                    if (sql[i] != quote) continue;
                    if (quote == '\'' && i + 1 < sql.Length && sql[i + 1] == '\'') { i++; continue; }
                    break;
                }

                continue;
            }

            if (c == '(') { depth++; continue; }
            if (c == ')') { if (depth > 0) depth--; continue; }
            if (depth != 0 || !MatchesSelect(sql, i)) continue;

            return sql.Insert(i + "select".Length, $" /*+ {string.Join(" ", hints)} */");
        }

        return sql;
    }

    private static bool MatchesSelect(string sql, int index)
    {
        const string keyword = "select";
        if (index + keyword.Length > sql.Length) return false;
        if (string.Compare(sql, index, keyword, 0, keyword.Length, StringComparison.OrdinalIgnoreCase) != 0) return false;
        if (index > 0 && IsIdentifierChar(sql[index - 1])) return false;
        var end = index + keyword.Length;
        return end >= sql.Length || !IsIdentifierChar(sql[end]);
    }

    private static bool IsIdentifierChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    // MySQL/MariaDB have a right join but no full join.
    /// <inheritdoc/>
    public override bool SupportsFullJoin => false;

    // MySQL/MariaDB render greatest(...)/least(...) (NULL when any argument is NULL).
    /// <inheritdoc/>
    public override bool SupportsGreatestLeast => true;

    /// <summary>MySQL renders the portable <c>iif</c> as <c>if(condition, whenTrue, whenFalse)</c>.</summary>
    public override IIifRenderer Iif => MySqlIifRenderer.Instance;

    /// <summary>MySQL (and MariaDB) render the null-safe comparison over the native <c>&lt;=&gt;</c> equality primitive.</summary>
    public override INullSafeComparisonRenderer? NullSafeComparison => MySqlNullSafeComparisonRenderer.Instance;

    /// <summary>MySQL 8.0+ (and MariaDB 10.2+) support the ANSI <c>percent_rank</c>/<c>cume_dist</c> window functions.</summary>
    public override bool SupportsPercentRankCumeDist => true;

    /// <summary>MySQL 8.0+ supports <c>nth_value(value, n)</c> as a window function.</summary>
    public override bool SupportsNthValue => true;

    /// <summary>MySQL 8.0+ declares named windows (the <c>WINDOW</c> clause) and references them with <c>OVER w</c>.</summary>
    public override bool SupportsNamedWindows => true;

    // MySQL/MariaDB full-text search matches against a FULLTEXT index; contains uses boolean mode,
    // freetext natural-language mode. The relevance score is turned into a boolean.
    /// <inheritdoc/>
    public override bool SupportsFullText => true;

    /// <inheritdoc/>
    public override string MakeFullText(string functionName, string column, string search) =>
        functionName == "contains"
            ? $"(match({column}) against({search} in boolean mode) > 0)"
            : $"(match({column}) against({search}) > 0)";

    // MySQL/MariaDB store JSON in text columns; the SQL/JSON-shaped surface is expressed through the
    // JSON_EXTRACT/JSON_SET family. json_value unpacks a scalar (JSON_UNQUOTE), json_query keeps the
    // fragment, json_modify maps onto JSON_SET (insert-or-replace, matching JSON_MODIFY's lax path).
    /// <inheritdoc/>
    public override bool SupportsTextJson => true;

    /// <summary>MySQL 5.7+/MariaDB render the arbitrary-value aggregate as <c>ANY_VALUE(x)</c>.</summary>
    public override bool SupportsAnyValueAggregate => true;

    /// <summary>MySQL/MariaDB render the whole session/information family.</summary>
    public override ISessionInfoFunctions SessionInfoFunctions => MySqlSessionInfoFunctions.Instance;

    /// <summary>MySQL/MariaDB render the cross-provider scalar functions except <c>translate</c>, which neither has.</summary>
    public override IScalarFunctions ScalarFunctions => MySqlScalarFunctions.Instance;

    /// <summary>MySQL and MariaDB (through the inherited dialect) render the native MySQL function surface.</summary>
    public override IMySqlFunctions MySqlFunctions => MySqlNativeFunctions.Instance;

    /// <summary>MySQL encodes base64 through <c>TO_BASE64</c>; its CRLF wrapping is stripped explicitly.</summary>
    public override bool SupportsBase64Encode => true;

    /// <inheritdoc/>
    public override string MakeBase64Encode(string value) =>
        $"CAST(REPLACE(REPLACE(TO_BASE64({TypedNull(value, "BINARY")}), CHAR(13), ''), CHAR(10), '') AS CHAR)";

    /// <summary>MySQL decodes base64 through <c>FROM_BASE64</c>.</summary>
    public override bool SupportsBase64Decode => true;

    /// <inheritdoc/>
    public override string MakeBase64Decode(string value) =>
        $"FROM_BASE64({TypedNull(value, "CHAR")})";

    /// <summary>MySQL generates random bytes through <c>RANDOM_BYTES</c>.</summary>
    public override bool SupportsCryptGenRandom => true;

    /// <inheritdoc/>
    public override string MakeCryptGenRandom(string length)
    {
        var argument = TypedNull(length, "SIGNED");
        return $"CASE WHEN {argument} IS NULL THEN CAST(NULL AS BINARY) ELSE RANDOM_BYTES({argument}) END";
    }

    /// <summary>
    /// Replaces the bare <c>null</c> token of a literal NULL argument with the provider's typed NULL,
    /// so the function keeps the SQL input type instead of receiving an untyped literal.
    /// </summary>
    private static string TypedNull(string value, string sqlType) =>
        value == "null" ? $"CAST(NULL AS {sqlType})" : value;

    /// <inheritdoc/>
    public override string MakeTextJsonFunction(string name, IReadOnlyList<string> args) => name switch
    {
        "json_value" => $"json_unquote(json_extract({args[0]}, {args[1]}))",
        "json_query" => $"json_extract({args[0]}, {args[1]})",
        "json_modify" => $"json_set({args[0]}, {args[1]}, {args[2]})",
        _ => base.MakeTextJsonFunction(name, args)
    };

    // JSON_VALID returns 1/0; a predicate compares it with 1, a value context keeps the 0/1 integer.
    /// <inheritdoc/>
    public override string MakeIsJson(string value, bool asPredicate) =>
        asPredicate ? $"(json_valid({value})) = 1" : $"json_valid({value})";

    // MySQL/MariaDB aggregate strings through group_concat (there is no array_agg).
    /// <inheritdoc/>
    public override bool SupportsStringAgg => true;

    /// <inheritdoc/>
    public override string MakeStringAgg(string value, string delimiter) =>
        $"group_concat({value} separator {delimiter})";

    // MySQL/MariaDB express interval arithmetic through date_add/date_sub and timestampdiff.
    /// <inheritdoc/>
    public override bool SupportsDateArithmetic => true;

    /// <inheritdoc/>
    public override string MakeDateAdd(string field, string amount, string value)
    {
        // There is no millisecond unit, so it is expressed in microseconds; decade/century/millennium
        // have no unit either and fold onto a scaled year.
        var (unit, factor) = field switch
        {
            "microseconds" => ("microsecond", 1),
            "milliseconds" => ("microsecond", 1000),
            "second" => ("second", 1),
            "minute" => ("minute", 1),
            "hour" => ("hour", 1),
            "day" => ("day", 1),
            "week" => ("week", 1),
            "month" => ("month", 1),
            "quarter" => ("quarter", 1),
            "year" => ("year", 1),
            "decade" => ("year", 10),
            "century" => ("year", 100),
            "millennium" => ("year", 1000),
            _ => throw new NotSupportedException($"MySQL date_add does not support the '{field}' field.")
        };

        var scaled = factor == 1 ? amount : $"({amount}) * {factor}";

        return $"date_add({value}, interval {scaled} {unit})";
    }

    /// <summary>
    /// MySQL stores a <see cref="System.DateTimeOffset"/> as a <c>datetime(6)</c> wall time and does not
    /// preserve the original offset; the value is still produced and manipulated server-side.
    /// </summary>
    public override bool SupportsDateTimeOffsetTranslation => true;

    /// <summary>
    /// Renders the UTC server clock at microsecond precision. MySQL/MariaDB do not store an offset, so
    /// a materialized <see cref="System.DateTimeOffset"/> canonicalises to +00:00.
    /// </summary>
    public override string MakeDateTimeOffsetNow(bool utc) => "utc_timestamp(6)";

    /// <summary>
    /// <c>date_add</c> rounds a fractional amount in the requested unit for day/hour/minute, so a
    /// <see cref="System.DateTimeOffset"/> amount is scaled to the next finer unit; the sub-second
    /// units already keep the fraction through the base implementation.
    /// </summary>
    public override string MakeDateAdd(string field, string amount, string value, bool isDateTimeOffset)
    {
        if (!isDateTimeOffset)
            return MakeDateAdd(field, amount, value);

        var (unit, factor) = field switch
        {
            "day" => ("hour", 24),
            "hour" => ("minute", 60),
            "minute" => ("second", 60),
            _ => (null!, 1)
        };

        if (unit is null)
            return MakeDateAdd(field, amount, value);

        return $"date_add({value}, interval ({amount}) * {factor} {unit})";
    }

    /// <inheritdoc/>
    public override string MakeDateDiff(string field, string start, string end)
    {
        var (unit, factor) = field switch
        {
            "microseconds" => ("microsecond", 1),
            "milliseconds" => ("microsecond", 1000),
            "second" => ("second", 1),
            "minute" => ("minute", 1),
            "hour" => ("hour", 1),
            "day" => ("day", 1),
            "week" => ("week", 1),
            "month" => ("month", 1),
            "quarter" => ("quarter", 1),
            "year" => ("year", 1),
            _ => throw new NotSupportedException($"MySQL date_diff does not support the '{field}' field.")
        };

        var diff = $"timestampdiff({unit}, {start}, {end})";

        return factor == 1 ? diff : $"cast(({diff} / {factor}) as signed)";
    }

    /// <inheritdoc/>
    public override string MakeEndOfMonth(string value) => $"last_day({value})";

    /// <inheritdoc/>
    public override string MakeDateFromParts(string year, string month, string day) =>
        $"str_to_date(concat_ws('-', {year}, {month}, {day}), '%Y-%m-%d')";

    // MySQL/MariaDB spell the super-aggregate as a trailing modifier (GROUP BY a, b WITH ROLLUP) and
    // have no CUBE.
    /// <inheritdoc/>
    public override bool SupportsRollup => true;

    /// <inheritdoc/>
    public override string MakeGrouping(string columns, GroupingType groupingType, KeywordCase keywordCase = KeywordCase.Lower) => groupingType switch
    {
        GroupingType.Rollup => columns + Kw(keywordCase, " with rollup"),
        _ => columns
    };

    // MySQL's infix || is a logical OR unless PIPES_AS_CONCAT is set, so concatenation is rendered
    // as the concat function instead of an operator.
    /// <inheritdoc/>
    public override string MakeConcat(IReadOnlyList<string> parts) => $"concat({string.Join(", ", parts)})";

    // MySQL quotes identifiers with backticks; single-quoted aliases are syntax errors.
    /// <inheritdoc/>
    public override string Escape(string keyword) => "`" + keyword + "`";

    /// <summary>MySQL quotes a physical identifier with backticks, doubling an embedded backtick.</summary>
    public override string QuoteIdentifier(string name) => "`" + name.Replace("`", "``") + "`";

    /// <summary>MySQL qualifies a table with a database name (<c>`db`.`table`</c>); the database is what MySQL calls a schema.</summary>
    public override bool SupportsCrossDatabase => true;

    /// <summary>
    /// Renders the MySQL single-qualifier form <c>database.table</c>. A database and a schema are the
    /// same concept here, so the two overrides are mutually exclusive; a linked server is unsupported.
    /// </summary>
    public override string MakeQualifiedTableName(string? server, string? database, string? schema, string table)
    {
        if (server is not null)
            throw new NotSupportedException("A linked-server table qualifier is not supported by this SQL dialect.");

        if (database is not null && schema is not null)
            throw new NotSupportedException("MySQL treats the database and the schema as the same qualifier; set only one of them.");

        return JoinTableQualifier(database ?? schema, table);
    }

    /// <inheritdoc/>
    public override string MakeColumnReference(string name) => Escape(name);

    /// <summary>Renders the MySQL column store type for a mapped property, unwrapping 
    /// <c>Nullable&lt;T&gt;</c> and enums. This closed map is the single DDL storage-type definition
    /// for the provider; migration generators delegate here instead of keeping their own copy.</summary>
    /// <param name="type">The provider (storage) CLR type of the column.</param>
    /// <returns>The DDL column type name, without nullability decoration.</returns>
    public override string MakeColumnType(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsEnum)
            type = Enum.GetUnderlyingType(type);
        if (type == typeof(byte[])) return "longblob";
        if (type == typeof(bool)) return "tinyint(1)";
        if (type == typeof(short) || type == typeof(byte) || type == typeof(sbyte)) return "smallint";
        if (type == typeof(int) || type == typeof(ushort)) return "int";
        if (type == typeof(long) || type == typeof(uint)) return "bigint";
        if (type == typeof(float)) return "float";
        if (type == typeof(double)) return "double";
        if (type == typeof(decimal)) return "decimal(65,30)";
        if (type == typeof(string) || type == typeof(char)) return "text";
        if (type == typeof(DateOnly)) return "date";
        if (type == typeof(TimeOnly)) return "time(6)";
        if (type == typeof(DateTime)) return "datetime(6)";
        throw new NotSupportedException($"MySQL Initial has no storage mapping for provider type '{type}'.");
    }

    // MySQL's CAST target has its own type names (there is no cast(... as bigint/integer)); the CLR
    // numeric types map onto the signed/unsigned integer targets instead.
    /// <inheritdoc/>
    public override string MakeTypeName(Type type) => type switch
    {
        _ when type == typeof(byte) => "unsigned",
        _ when type == typeof(short) => "signed",
        _ when type == typeof(int) => "signed",
        _ when type == typeof(long) => "signed",
        _ when type == typeof(uint) => "bigint",
        _ when type == typeof(float) => "float",
        _ when type == typeof(double) => "double",
        _ when type == typeof(decimal) => "decimal(65,30)",
        _ when type == typeof(string) => "char",
        _ when type == typeof(bool) => "signed",
        _ when type == typeof(DateTime) => "datetime",
        _ when type == typeof(DateTimeOffset) => "datetime",
        _ when type == typeof(TimeSpan) => "time",
        _ => type.Name
    };

    /// <summary>MySQL has a native duration/time-of-day type (<c>TIME</c>), so a <see cref="TimeSpan"/> is stored natively.</summary>
    public override bool SupportsNativeDuration => true;

    /// <summary>MySQL's native duration type is <c>TIME</c>, optionally with fractional-second precision.</summary>
    public override string MakeDurationType(DurationUnit? unit, int precision = 0)
        => precision > 0 ? $"time({precision})" : "time";

    /// <inheritdoc/>
    public override string MakeParam(string name) => $"@{name}";

    /// <summary>
    /// MySQL has <c>dayofyear()</c>/<c>quarter()</c>/<c>weekofyear()</c>; the generic <c>extract()</c>
    /// spelling is avoided for these parts. <c>weekofyear</c> is ISO 8601 (<c>EXTRACT(WEEK ...)</c>
    /// depends on <c>default_week_format</c>).
    /// </summary>
    public override string MakeDatePart(string part, string value) => part switch
    {
        "doy" => $"dayofyear({value})",
        "quarter" => $"quarter({value})",
        "week" => $"weekofyear({value})",
        "dow" => $"(dayofweek({value}) - 1)",
        "isodow" => $"(weekday({value}) + 1)",
        "epoch" => $"cast(unix_timestamp({value}) as double)",
        _ => base.MakeDatePart(part, value)
    };

    /// <summary>MySQL/MariaDB additionally accept the normalised weekday and epoch date parts.</summary>
    public override bool SupportsDatePart(string part) =>
        part is "dow" or "isodow" or "epoch" || base.SupportsDatePart(part);

    /// <inheritdoc/>
    public override string MakeCoalesce(string v1, string v2) => $"coalesce({v1}, {v2})";

    // length() counts bytes in MySQL; char_length() counts characters, matching string.Length.
    /// <inheritdoc/>
    public override string MakeStringLength(string value) => $"char_length({value})";

    /// <inheritdoc/>
    protected override string MakeStringPosition(string value, string substring) =>
        $"instr({value}, {substring})";

    /// <inheritdoc/>
    protected override string MakeStringPosition(string value, string substring, string start) =>
        $"locate({substring}, {value}, {start} + 1)";

    /// <inheritdoc/>
    public override string MakeRepeat(string value, string count) => $"repeat({value}, {count})";

    /// <inheritdoc/>
    protected override string MakeStringReverse(string value) => $"reverse({value})";

    /// <summary>MySQL/MariaDB render CLR format specifiers through <c>FORMAT</c>/<c>DATE_FORMAT</c>.</summary>
    public override IStringFormatFunctions? StringFormats => MySqlStringFormats.Instance;

    /// <summary>MySQL/MariaDB support a per-expression <c>COLLATE</c> clause.</summary>
    public override bool SupportsCollation => true;

    /// <inheritdoc/>
    public override string MakeCollate(string value, string collation, KeywordCase keywordCase = KeywordCase.Lower) =>
        value + Kw(keywordCase, " collate ") + collation;

    /// <summary>MySQL/MariaDB can express ordinal comparison through the <c>utf8mb4_bin</c> collation.</summary>
    public override bool SupportsOrdinalComparison => true;

    /// <inheritdoc/>
    public override string MakeOrdinal(string value, bool ignoreCase)
    {
        const string Binary = "utf8mb4_bin";
        return ignoreCase ? $"lower({value}) collate {Binary}" : $"{value} collate {Binary}";
    }

    /// <summary>MySQL 8.0.4+ matches with <c>REGEXP_LIKE</c> and replaces with <c>REGEXP_REPLACE</c>.</summary>
    public override bool SupportsRegex => true;

    /// <inheritdoc/>
    public override string MakeRegexMatch(string value, string pattern, bool ignoreCase) =>
        $"regexp_like({value}, {QuoteStringLiteral(pattern, escapeBackslash: true)}, {(ignoreCase ? "'i'" : "'c'")})";

    /// <inheritdoc/>
    public override string MakeRegexReplace(string value, string pattern, string replacement, bool ignoreCase) =>
        $"regexp_replace({value}, {QuoteStringLiteral(pattern, escapeBackslash: true)}, {QuoteStringLiteral(replacement, escapeBackslash: true)}, 1, 0, {(ignoreCase ? "'i'" : "'c'")})";

    /// <inheritdoc/>
    public override string MakeStuff(string value, string start, string? count, string newValue) =>
        count is null
            ? $"substring({value}, 1, {start})"
            : $"insert({value}, {start} + 1, {count}, {newValue})";

    // now() is the session time zone; utc_timestamp() is UTC regardless of it.
    /// <inheritdoc/>
    public override string MakeNow(bool utc) => utc ? "utc_timestamp()" : "now()";

    /// <inheritdoc/>
    public override string MakeAggregate(string name) => name switch
    {
        "stdev" => "stddev_samp",
        "stdevp" => "stddev_pop",
        "var" => "var_samp",
        "varp" => "var_pop",
        "any_agg" => "ANY_VALUE",
        _ => name
    };

    // MySQL's ~ yields an unsigned 64-bit value, which overflows the signed CLR integer the
    // projection expects; -(x) - 1 keeps the two's-complement result signed.
    /// <inheritdoc/>
    public override string MakeOnesComplement(string operand) => $"(-({operand}) - 1)";

    /// <inheritdoc/>
    public override void MakePage(Paging paging, StringBuilder sqlBuilder, KeywordCase keywordCase = KeywordCase.Lower)
    {
        // MySQL requires LIMIT before OFFSET, and OFFSET is only valid together with LIMIT, so an
        // offset-only page uses the maximum unsigned bigint as the limit.
        if (paging.Limit > 0)
            sqlBuilder.Append(Kw(keywordCase, "limit ")).Append(paging.Limit);
        else if (paging.Offset > 0)
            sqlBuilder.Append(Kw(keywordCase, "limit 18446744073709551615"));

        if (paging.Offset > 0)
            sqlBuilder.Append(Kw(keywordCase, " offset ")).Append(paging.Offset);
    }

    /// <summary>MySQL/MariaDB support <c>USE INDEX</c>/<c>FORCE INDEX</c>/<c>IGNORE INDEX</c>.</summary>
    public override IIndexHintRenderer? IndexHints => MySqlIndexHintRenderer.Instance;

    /// <summary>MySQL/MariaDB support the trailing row-locking clause.</summary>
    public override ILockRenderer Lock => MySqlLockRenderer.Instance;

    /// <summary>MySQL/MariaDB support <c>CREATE [TEMPORARY] TABLE ... AS SELECT</c>.</summary>
    public override bool SupportsCreateTableAsSelect => true;

    /// <summary>MySQL/MariaDB accept <c>IF NOT EXISTS</c> on <c>CREATE TABLE ... AS SELECT</c>.</summary>
    public override bool SupportsCreateTableAsSelectIfNotExists => true;

    /// <summary>MySQL/MariaDB accept a column list on <c>CREATE TABLE ... AS SELECT</c>.</summary>
    public override bool SupportsCreateTableAsSelectColumnList => true;

    /// <summary>
    /// MySQL and MariaDB (through the inherited dialect) reject a bare <c>*</c> mixed with explicit
    /// select expressions, so a dynamic-columns read qualifies the appended star with the source alias.
    /// </summary>
    public override bool RequiresQualifiedSelectStar => true;

    /// <summary>
    /// MySQL/MariaDB have no server-side row type, but the flat row constructor <c>(a, b)</c> is a valid
    /// operand of a row comparison (<c>(a, b) = (c, d)</c>); element access is not offered.
    /// </summary>
    public override ITupleRenderer? Tuple => MySqlTupleRenderer.Instance;
}

/// <summary>
/// Renders the MySQL/MariaDB flat row constructor <c>(a, b)</c>. Element access returns <see langword="null"/>:
/// neither provider has a server-side row field access, so <c>.ItemN</c> is valid only on an inline
/// constructor (folded by <c>TupleSqlTranslator</c>).
/// </summary>
internal sealed class MySqlTupleRenderer : ITupleRenderer
{
    public static readonly MySqlTupleRenderer Instance = new();

    public string RenderConstructor(IReadOnlyList<string> fields) => "(" + string.Join(", ", fields) + ")";

    public string? RenderElement(string row, int oneBasedIndex) => null;
}

internal sealed class MySqlIifRenderer : IIifRenderer
{
    public static readonly MySqlIifRenderer Instance = new();

    public string Render(string condition, string whenTrue, string whenFalse) =>
        $"if({condition}, {whenTrue}, {whenFalse})";
}

internal sealed class MySqlSessionInfoFunctions : ISessionInfoFunctions
{
    public static readonly MySqlSessionInfoFunctions Instance = new();

    public bool Supports(string name) =>
        name is "current_user" or "session_user" or "current_schema" or "current_database" or "version"
            or "connection_id" or "user";

    public string Render(string name) => name switch
    {
        "current_user" => "current_user()",
        "session_user" => "session_user()",
        "current_schema" => "schema()",
        "current_database" => "database()",
        "version" => "version()",
        "connection_id" => "CAST(CONNECTION_ID() AS UNSIGNED)",
        "user" => "USER()",
        _ => throw new NotSupportedException($"The {name} session information function is not supported by MySQL/MariaDB.")
    };
}

internal sealed class MySqlLockRenderer : ILockRenderer
{
    public static readonly MySqlLockRenderer Instance = new();

    public bool UsesTableHints => false;

    /// <summary>MySQL supports the targeted <c>FOR UPDATE OF &lt;alias&gt;</c>/<c>FOR SHARE OF &lt;alias&gt;</c> form.</summary>
    public bool SupportsSourceLocks => true;

    public string Render(LockMode mode, KeywordCase keywordCase = KeywordCase.Lower) =>
        Render(mode, LockWaitMode.Wait, keywordCase);

    public string Render(LockMode mode, LockWaitMode wait, KeywordCase keywordCase = KeywordCase.Lower) =>
        SqlKeywords.Of(keywordCase, MySqlLockRenderer.RenderToken(mode, wait));

    public string Render(LockMode mode, LockWaitMode wait, KeywordCase keywordCase, string? targetAlias)
    {
        // LOCK IN SHARE MODE (the whole-query shared form) has no OF variant, so a source-level share
        // always uses the newer FOR SHARE OF spelling; the whole-query behaviour is unchanged.
        if (targetAlias is null)
            return Render(mode, wait, keywordCase);

        ArgumentException.ThrowIfNullOrWhiteSpace(targetAlias);

        // Case-fold only the keyword prefix and wait suffix: the target is an already-resolved,
        // already-quoted alias and must stay verbatim (a case-folded backticked alias is a different,
        // non-existent identifier under KeywordCase.Upper).
        var prefix = SqlKeywords.Of(keywordCase, mode == LockMode.Share ? " for share of " : " for update of ");
        return prefix + targetAlias + SqlKeywords.Of(keywordCase, LockWaitSuffix(wait));
    }

    private static string RenderToken(LockMode mode, LockWaitMode wait)
    {
        if (mode == LockMode.Share)
        {
            if (wait == LockWaitMode.Wait)
                return " lock in share mode";

            return " for share" + LockWaitSuffix(wait);
        }

        return " for update" + LockWaitSuffix(wait);
    }

    private static string LockWaitSuffix(LockWaitMode wait) => wait switch
    {
        LockWaitMode.Wait => "",
        LockWaitMode.NoWait => " nowait",
        LockWaitMode.SkipLocked => " skip locked",
        _ => throw new ArgumentOutOfRangeException(nameof(wait), wait, "Unknown locking wait mode.")
    };
}

internal sealed class MySqlIndexHintRenderer : IIndexHintRenderer
{
    public static readonly MySqlIndexHintRenderer Instance = new();

    public bool MergesWithTableHints => false;

    public string? RenderIndexHint(IReadOnlyList<string> indexes, IndexHintKind kind, KeywordCase keywordCase = KeywordCase.Lower)
    {
        if (indexes.Count == 0)
            throw new NotSupportedException("MySQL/MariaDB index hints require at least one index name.");

        return SqlKeywords.Of(keywordCase, kind switch
        {
            IndexHintKind.Force => " force index (",
            IndexHintKind.Ignore => " ignore index (",
            _ => " use index ("
        }) + string.Join(", ", indexes) + ")";
    }
}

/// <summary>
/// MySQL/MariaDB rendering of the culture-invariant CLR format specifiers: <c>N</c> through
/// <c>format</c> (grouping with the invariant <c>,</c>/<c>.</c> separators), <c>D</c>/<c>X</c> through
/// <c>lpad</c>/<c>hex</c>, and date/time through <c>date_format</c>. The fixed-point <c>F</c> is not
/// offered because MySQL's <c>format</c> always inserts group separators.
/// </summary>
internal sealed class MySqlStringFormats : IStringFormatFunctions
{
    internal static readonly MySqlStringFormats Instance = new();

    public bool SupportsNumber(char specifier) => specifier is 'N' or 'D' or 'X';

    public string RenderNumber(string value, char specifier, int precision) => specifier switch
    {
        'N' => $"format({value}, {Math.Max(precision, 0)})",
        'D' => precision <= 0 ? $"cast({value} as char)" : $"lpad({value}, {precision}, '0')",
        'X' => precision <= 0 ? $"hex({value})" : $"lpad(hex({value}), {precision}, '0')",
        _ => throw new NotSupportedException($"The numeric format specifier '{specifier}' is not supported by MySQL/MariaDB.")
    };

    public bool SupportsDateFormat(string clrFormat) => TryMapDate(clrFormat, out _);

    public string RenderDate(string value, string clrFormat) =>
        TryMapDate(clrFormat, out var native)
            ? $"date_format({value}, '{native}')"
            : throw new NotSupportedException($"The date/time format string '{clrFormat}' is not supported by MySQL/MariaDB.");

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
            else if (Match(format, i, "mm")) { sb.Append("%i"); i += 2; }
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
/// Renders the cross-provider scalar functions of <see cref="CommonFunctions"/> on MySQL/MariaDB. The
/// string functions are native (<c>LEFT</c>/<c>RIGHT</c>, <c>LPAD</c>/<c>RPAD</c>, <c>REPEAT</c>,
/// <c>REVERSE</c>, <c>SPACE</c>, <c>CONCAT_WS</c>, <c>ASCII</c>, <c>CHAR</c>); <c>translate</c> is
/// deliberately unsupported because neither provider has it.
/// </summary>
internal sealed class MySqlScalarFunctions : IScalarFunctions
{
    internal static readonly MySqlScalarFunctions Instance = new();

    /// <inheritdoc/>
    public bool Supports(string name) => name is
        "left" or "right" or "lpad" or "rpad" or "repeat" or "reverse" or "space" or
        "concat_ws" or "ascii" or "char" or
        "bit_length" or "octet_length" or "cot" or "degrees" or "radians" or "pi";

    /// <inheritdoc/>
    public string Render(string name, IReadOnlyList<string> args) => name switch
    {
        "left" => $"left({args[0]}, {args[1]})",
        "right" => $"right({args[0]}, {args[1]})",
        "lpad" => $"lpad({args[0]}, {args[1]}, {Pad(args)})",
        "rpad" => $"rpad({args[0]}, {args[1]}, {Pad(args)})",
        "repeat" => $"repeat({args[0]}, {args[1]})",
        "reverse" => $"reverse({args[0]})",
        "space" => $"space({args[0]})",
        "concat_ws" => $"concat_ws({string.Join(", ", args)})",
        "ascii" => $"ascii({args[0]})",

        // MySQL's CHAR() returns a binary string (VARBINARY), which the driver exposes as byte[];
        // the cast makes it the text value the CLR string return type expects.
        "char" => $"cast(char({args[0]}) as char)",
        "bit_length" => $"bit_length({args[0]})",
        "octet_length" => $"octet_length({args[0]})",
        "cot" => $"cot({args[0]})",
        "degrees" => $"degrees({args[0]})",
        "radians" => $"radians({args[0]})",
        "pi" => "pi()",
        _ => throw new NotSupportedException($"The {name} function is not supported by MySQL/MariaDB.")
    };

    private static string Pad(IReadOnlyList<string> args) => args.Count == 3 ? args[2] : "' '";
}

/// <summary>
/// Renders the MySQL/MariaDB-only functions of <see cref="MySqlFunctions"/> natively. Every member of
/// the surface maps to a full-name swap (MySQL and MariaDB share the spellings), so the renderer reports
/// the whole family and fails for anything else. <c>NextORM.MariaDb</c> does not derive from this type:
/// <c>MariaDbNativeFunctions</c> composes it as its <c>Inner</c> renderer, adds the MariaDB-only names and
/// excludes the names MariaDB does not implement.
/// </summary>
internal class MySqlNativeFunctions : IMySqlFunctions
{
    internal static readonly MySqlNativeFunctions Instance = new();

    /// <inheritdoc/>
    public bool Supports(string name) => name is
        "find_in_set" or "field" or "elt" or "substring_index" or "format" or
        "str_to_date" or "date_format" or "from_unixtime" or "unix_timestamp" or
        "md5" or "sha1" or "sha2" or "inet_aton" or "inet_ntoa" or
        "json_set" or "json_insert" or "json_replace" or "json_remove" or
        "json_merge_patch" or "json_merge_preserve" or "json_array_append" or "json_array_insert" or
        "json_depth" or "json_keys" or "json_length" or "json_type" or
        "json_storage_free" or
        "json_array" or "json_arrayagg" or "json_arrow" or "json_arrow_text" or
        "json_contains" or "json_contains_path" or "json_merge" or "json_object" or
        "json_objectagg" or "json_overlaps" or "json_pretty" or "json_quote" or
        "json_schema_valid" or "json_schema_validation_report" or "json_search" or
        "json_storage_size" or "member_of" or
        "uuid_to_bin" or "bin_to_uuid" or
        "bin" or "export_set" or "hex" or "make_set" or "oct" or "ord" or "quote" or
        "soundex" or "strcmp" or "to_base64" or "from_base64" or "unhex" or "weight_string" or
        "conv" or "crc32" or "log2" or "rand" or "truncate" or
        "bit_count" or "bit_and" or "bit_or" or "bit_xor" or
        "adddate" or "addtime" or "convert_tz" or "dayname" or "from_days" or "get_format" or
        "makedate" or "maketime" or "microsecond" or "monthname" or "period_add" or "period_diff" or
        "sec_to_time" or "subdate" or "subtime" or "time" or "time_format" or "time_to_sec" or
        "timediff" or "timestamp" or "to_days" or "to_seconds" or "yearweek" or
        "aes_encrypt" or "aes_decrypt" or "compress" or "uncompress" or "uncompressed_length" or
        "random_bytes" or "validate_password_strength" or "statement_digest" or "statement_digest_text" or
        "found_rows" or "last_insert_id" or "row_count" or "current_role" or "charset" or "collation" or
        "coercibility" or "benchmark" or "icu_version" or
        "uuid_short" or "is_uuid" or "sleep" or "grouping" or "name_const" or "column_default";

    /// <inheritdoc/>
    public string Render(string name, IReadOnlyList<string> args) => name switch
    {
        "find_in_set" => $"find_in_set({args[0]}, {args[1]})",
        "field" => $"field({string.Join(", ", args)})",
        "elt" => $"elt({string.Join(", ", args)})",
        "substring_index" => $"substring_index({args[0]}, {args[1]}, {args[2]})",
        "format" => $"format({args[0]}, {args[1]})",
        "str_to_date" => $"str_to_date({args[0]}, {args[1]})",
        "date_format" => $"date_format({args[0]}, {args[1]})",
        "from_unixtime" => $"from_unixtime({args[0]})",
        "unix_timestamp" => $"unix_timestamp({args[0]})",
        "md5" => $"md5({args[0]})",
        "sha1" => $"sha1({args[0]})",
        "sha2" => $"sha2({args[0]}, {args[1]})",
        "inet_aton" => $"inet_aton({args[0]})",
        "inet_ntoa" => $"inet_ntoa({args[0]})",
        "json_set" => $"json_set({args[0]}, {args[1]}, {args[2]})",
        "json_insert" => $"json_insert({args[0]}, {args[1]}, {args[2]})",
        "json_replace" => $"json_replace({args[0]}, {args[1]}, {args[2]})",
        "json_remove" => $"json_remove({args[0]}, {args[1]})",
        "json_merge_patch" => $"json_merge_patch({args[0]}, {args[1]})",
        "json_merge_preserve" => $"json_merge_preserve({args[0]}, {args[1]})",
        "json_array_append" => $"json_array_append({args[0]}, {args[1]}, {args[2]})",
        "json_array_insert" => $"json_array_insert({args[0]}, {args[1]}, {args[2]})",
        "json_depth" => $"json_depth({args[0]})",
        "json_keys" => $"json_keys({args[0]})",
        "json_length" => $"json_length({args[0]})",
        "json_type" => $"json_type({args[0]})",
        "json_storage_free" => $"json_storage_free({args[0]})",
        "json_array" => $"json_array({string.Join(", ", args)})",
        "json_arrayagg" => $"json_arrayagg({args[0]})",
        "json_arrow" => $"{args[0]} -> {args[1]}",
        "json_arrow_text" => $"{args[0]} ->> {args[1]}",
        "json_contains" => $"json_contains({string.Join(", ", args)})",
        "json_contains_path" => $"json_contains_path({string.Join(", ", args)})",
        "json_merge" => $"json_merge({string.Join(", ", args)})",
        "json_object" => $"json_object({string.Join(", ", args)})",
        "json_objectagg" => $"json_objectagg({args[0]}, {args[1]})",
        "json_overlaps" => $"json_overlaps({args[0]}, {args[1]})",
        "json_pretty" => $"json_pretty({args[0]})",
        "json_quote" => $"json_quote({args[0]})",
        "json_schema_valid" => $"json_schema_valid({args[0]}, {args[1]})",
        "json_schema_validation_report" => $"json_schema_validation_report({args[0]}, {args[1]})",
        "json_search" => $"json_search({string.Join(", ", args)})",
        "json_storage_size" => $"json_storage_size({args[0]})",
        "member_of" => $"{args[0]} MEMBER OF ({args[1]})",
        "uuid_to_bin" => $"uuid_to_bin({args[0]})",
        "bin_to_uuid" => $"bin_to_uuid({args[0]})",
        "bin" => $"bin({args[0]})",
        "export_set" => $"export_set({string.Join(", ", args)})",
        "hex" => $"hex({args[0]})",
        "make_set" => $"make_set({string.Join(", ", args)})",
        "oct" => $"oct({args[0]})",
        "ord" => $"ord({args[0]})",
        "quote" => $"quote({args[0]})",
        "soundex" => $"soundex({args[0]})",
        "strcmp" => $"strcmp({args[0]}, {args[1]})",
        "to_base64" => $"to_base64({args[0]})",
        "from_base64" => $"from_base64({args[0]})",
        "unhex" => $"unhex({args[0]})",
        // The cast and length tokens are supplied by the translator from validated constants; the enum
        // is never rendered as a value.
        "weight_string" => args.Count == 3
            ? $"weight_string({args[0]} as {args[1]}({args[2]}))"
            : $"weight_string({args[0]})",
        "conv" => $"conv({args[0]}, {args[1]}, {args[2]})",
        "crc32" => $"crc32({args[0]})",
        "log2" => $"log2({args[0]})",
        "rand" => args.Count == 0 ? "rand()" : $"rand({args[0]})",
        "truncate" => $"truncate({args[0]}, {args[1]})",
        "bit_count" => $"bit_count({args[0]})",
        "bit_and" => $"bit_and({args[0]})",
        "bit_or" => $"bit_or({args[0]})",
        "bit_xor" => $"bit_xor({args[0]})",
        "adddate" => $"adddate({args[0]}, {args[1]})",
        "addtime" => $"addtime({args[0]}, {args[1]})",
        "convert_tz" => $"convert_tz({args[0]}, {args[1]}, {args[2]})",
        "dayname" => $"dayname({args[0]})",
        "from_days" => $"from_days({args[0]})",
        // The family keyword and the quoted format literal are supplied by the translator from
        // validated constants; neither reaches the generic value renderer.
        "get_format" => $"get_format({args[0]}, {args[1]})",
        "makedate" => $"makedate({args[0]}, {args[1]})",
        "maketime" => $"maketime({args[0]}, {args[1]}, {args[2]})",
        "microsecond" => $"microsecond({args[0]})",
        "monthname" => $"monthname({args[0]})",
        "period_add" => $"period_add({args[0]}, {args[1]})",
        "period_diff" => $"period_diff({args[0]}, {args[1]})",
        "sec_to_time" => $"sec_to_time({args[0]})",
        "subdate" => $"subdate({args[0]}, {args[1]})",
        "subtime" => $"subtime({args[0]}, {args[1]})",
        "time" => $"time({args[0]})",
        "time_format" => $"time_format({args[0]}, {args[1]})",
        "time_to_sec" => $"time_to_sec({args[0]})",
        "timediff" => $"timediff({args[0]}, {args[1]})",
        "timestamp" => args.Count == 2
            ? $"timestamp({args[0]}, {args[1]})"
            : $"timestamp({args[0]})",
        "to_days" => $"to_days({args[0]})",
        "to_seconds" => $"to_seconds({args[0]})",
        "yearweek" => args.Count == 2
            ? $"yearweek({args[0]}, {args[1]})"
            : $"yearweek({args[0]})",
        "aes_encrypt" => $"aes_encrypt({string.Join(", ", args)})",
        "aes_decrypt" => $"aes_decrypt({string.Join(", ", args)})",
        "compress" => $"compress({args[0]})",
        "uncompress" => $"uncompress({args[0]})",
        "uncompressed_length" => $"uncompressed_length({args[0]})",
        "random_bytes" => $"random_bytes({args[0]})",
        "validate_password_strength" => $"validate_password_strength({args[0]})",
        "statement_digest" => $"statement_digest({args[0]})",
        "statement_digest_text" => $"statement_digest_text({args[0]})",
        "found_rows" => "found_rows()",
        "last_insert_id" => args.Count == 0 ? "last_insert_id()" : $"last_insert_id({args[0]})",
        "row_count" => "row_count()",
        "current_role" => "current_role()",
        "charset" => $"charset({args[0]})",
        "collation" => $"collation({args[0]})",
        "coercibility" => $"coercibility({args[0]})",
        "benchmark" => $"benchmark({args[0]}, {args[1]})",
        "icu_version" => "icu_version()",
        "uuid_short" => "uuid_short()",
        "is_uuid" => $"is_uuid({args[0]})",
        "sleep" => $"sleep({args[0]})",
        "grouping" => $"grouping({string.Join(", ", args)})",
        "name_const" => $"name_const({args[0]}, {args[1]})",
        "column_default" => $"default({args[0]})",
        _ => throw new NotSupportedException($"The {name} function is not supported by MySQL/MariaDB.")
    };
}


/// <summary>
/// Renders the explicit null-safe comparison helpers on MySQL and MariaDB, which share the
/// null-safe equality operator <c>&lt;=&gt;</c>: <c>a &lt;=&gt; b</c> for not-distinct and its logical
/// complement <c>NOT (a &lt;=&gt; b)</c> for distinct. Both forms are two-valued (1/0), so the result is
/// a plain value and needs no scalar legalisation. MariaDB inherits this renderer unchanged.
/// </summary>
internal sealed class MySqlNullSafeComparisonRenderer : INullSafeComparisonRenderer
{
    internal static readonly MySqlNullSafeComparisonRenderer Instance = new();

    /// <inheritdoc/>
    public NullSafeComparisonDisposition DistinctDisposition => NullSafeComparisonDisposition.Native;

    /// <inheritdoc/>
    public NullSafeComparisonDisposition NotDistinctDisposition => NullSafeComparisonDisposition.Native;

    /// <inheritdoc/>
    public string RenderDistinct(string left, string right) => $"(not ({left} <=> {right}))";

    /// <inheritdoc/>
    public string RenderNotDistinct(string left, string right) => $"({left} <=> {right})";
}
