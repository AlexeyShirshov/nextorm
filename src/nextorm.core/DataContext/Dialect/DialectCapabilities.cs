namespace NextORM.Core;

/// <summary>
/// A dialect's renderer for the conditional <c>iif(condition, whenTrue, whenFalse)</c>. The object's
/// presence is the capability: a dialect whose provider has a native spelling exposes a stateless
/// singleton, while a dialect without one returns <c>null</c> from <see cref="ISqlDialect.Iif"/> and
/// the expression translator rejects the call instead of emitting SQL the provider cannot execute.
/// </summary>
public interface IIifRenderer
{
    /// <summary>
    /// Renders the conditional over the already-rendered <paramref name="condition"/>,
    /// <paramref name="whenTrue"/> and <paramref name="whenFalse"/> operands.
    /// </summary>
    string Render(string condition, string whenTrue, string whenFalse);
}

/// <summary>
/// How one form of the explicit null-safe comparison (<c>is distinct from</c> /
/// <c>is not distinct from</c>) can be rendered by a dialect.
/// </summary>
public enum NullSafeComparisonDisposition
{
    /// <summary>The dialect cannot render this form; calling the helper is rejected.</summary>
    Unsupported = 0,
    /// <summary>The provider has a native spelling for this form.</summary>
    Native = 1,
    /// <summary>The form is expressed portably over the provider's ordinary equality primitives.</summary>
    Emulated = 2,
}

/// <summary>
/// A dialect's renderer for the explicit null-safe comparison helpers
/// (<see cref="CommonFunctions.is_distinct_from{T}(T, T)"/> and
/// <see cref="CommonFunctions.is_not_distinct_from{T}(T, T)"/>). Each form carries its own
/// disposition, so a provider can support one form and reject the other, and every disposition other
/// than <see cref="NullSafeComparisonDisposition.Unsupported"/> has its rendering on the same object.
/// </summary>
/// <remarks>
/// The capability is absent by default: <see cref="ISqlDialect.NullSafeComparison"/> returns
/// <see langword="null"/> for a provider that has not opted in, and the translator then rejects the
/// helper with an exception naming the provider and the form instead of emitting SQL the provider
/// cannot execute. Both renderings return a two-valued predicate; the caller lowers it to a scalar
/// value through <see cref="ISqlDialect.MakeBooleanPredicate(string, bool)"/>.
/// </remarks>
public interface INullSafeComparisonRenderer
{
    /// <summary>How the <c>is distinct from</c> form is expressed; the default rejects it.</summary>
    NullSafeComparisonDisposition DistinctDisposition => NullSafeComparisonDisposition.Unsupported;

    /// <summary>How the <c>is not distinct from</c> form is expressed; the default rejects it.</summary>
    NullSafeComparisonDisposition NotDistinctDisposition => NullSafeComparisonDisposition.Unsupported;

    /// <summary>True when <see cref="DistinctDisposition"/> is not <see cref="NullSafeComparisonDisposition.Unsupported"/>.</summary>
    bool SupportsDistinct => DistinctDisposition != NullSafeComparisonDisposition.Unsupported;

    /// <summary>True when <see cref="NotDistinctDisposition"/> is not <see cref="NullSafeComparisonDisposition.Unsupported"/>.</summary>
    bool SupportsNotDistinct => NotDistinctDisposition != NullSafeComparisonDisposition.Unsupported;

    /// <summary>
    /// True when the provider cannot bind a captured comparison operand without an explicit SQL type,
    /// so every captured operand of the helper must resolve one from the compared column's metadata
    /// (converter/provider mapping first) or from the CLR-type mapping. When neither yields a mapping
    /// the helper is rejected before execution instead of emitting an untyped comparison operand.
    /// SQL Server opts in; the default is <see langword="false"/>, which keeps the provider's
    /// value-based parameter inference.
    /// </summary>
    bool RequiresTypedNullOperands => false;

    /// <summary>
    /// Renders <c>left is distinct from right</c> over the already-rendered operands. Reached only
    /// when <see cref="SupportsDistinct"/> is true.
    /// </summary>
    /// <param name="left">The already-rendered left operand.</param>
    /// <param name="right">The already-rendered right operand.</param>
    /// <returns>The two-valued predicate.</returns>
    string RenderDistinct(string left, string right);

    /// <summary>
    /// Renders <c>left is not distinct from right</c> over the already-rendered operands. Reached only
    /// when <see cref="SupportsNotDistinct"/> is true.
    /// </summary>
    /// <param name="left">The already-rendered left operand.</param>
    /// <param name="right">The already-rendered right operand.</param>
    /// <returns>The two-valued predicate.</returns>
    string RenderNotDistinct(string left, string right);
}

/// <summary>
/// A dialect's session/information function surface (<c>current_user</c>, <c>session_user</c>,
/// <c>current_schema</c>, <c>current_database</c>, <c>version</c>). The predicate and the renderer live
/// on one object, so a name the dialect reports as supported always has a rendering; a provider that
/// can express only part of the family (ClickHouse, SQLite) exposes the same object and answers
/// <see cref="Supports"/> per name.
/// </summary>
public interface ISessionInfoFunctions
{
    /// <summary>True when the session/information function <paramref name="name"/> can be rendered.</summary>
    bool Supports(string name);

    /// <summary>Renders the session/information function <paramref name="name"/>.</summary>
    string Render(string name);
}

/// <summary>
/// A dialect's UUID generator surface (<c>gen_random_uuid</c>, <c>uuidv7</c>). The predicate and the
/// renderer live on one object, so a generator the dialect reports as supported always has a
/// rendering; a provider with only one of the two (SQL Server, MariaDB) answers
/// <see cref="Supports"/> per name.
/// </summary>
public interface IUuidGenerators
{
    /// <summary>True when the UUID generator <paramref name="name"/> can be rendered.</summary>
    bool Supports(string name);

    /// <summary>Renders the UUID generator <paramref name="name"/>.</summary>
    string Render(string name);
}

/// <summary>
/// A dialect's formatting surface for the culture-invariant subset of CLR format specifiers used by
/// <c>string.Format</c>/<c>$"...{x:fmt}"</c>/<c>x.ToString(fmt)</c>. The object also answers whether a
/// given specifier is expressible exactly, so a provider that can render <c>F</c>/<c>D</c> but not
/// <c>N</c> rejects the latter instead of dropping the group separators. The object's presence is the
/// capability; <see langword="null"/> means the provider cannot render CLR format specifiers at all.
/// </summary>
public interface IStringFormatFunctions
{
    /// <summary>True when the numeric standard specifier <paramref name="specifier"/> (<c>N</c>, <c>F</c>, <c>D</c>, <c>X</c>) can be rendered exactly.</summary>
    bool SupportsNumber(char specifier);

    /// <summary>
    /// Renders the numeric standard specifier <paramref name="specifier"/> with
    /// <paramref name="precision"/> fractional (or minimum integral) digits over the already-rendered
    /// <paramref name="value"/>.
    /// </summary>
    string RenderNumber(string value, char specifier, int precision);

    /// <summary>True when the CLR custom date/time format <paramref name="clrFormat"/> can be rendered exactly.</summary>
    bool SupportsDateFormat(string clrFormat);

    /// <summary>Renders the CLR custom date/time format <paramref name="clrFormat"/> over the already-rendered <paramref name="value"/>.</summary>
    string RenderDate(string value, string clrFormat);
}

/// <summary>
/// A dialect's renderer for the ClickHouse <c>LIMIT [offset, ]n BY expr, ...</c> modifier that keeps
/// the first <c>n</c> rows per group. The object's presence is the capability; only ClickHouse exposes
/// it today.
/// </summary>
public interface ILimitByRenderer
{
    /// <summary>
    /// Renders the <c>limit [offset, ]n by col1, col2</c> clause over the already-rendered
    /// <paramref name="columns"/>.
    /// </summary>
    /// <paramref name="keywordCase"/> selects the letter case of the emitted SQL keywords.
    string Render(int limit, int offset, IReadOnlyList<string> columns, KeywordCase keywordCase = KeywordCase.Lower);
}

/// <summary>
/// A dialect's surface for the postfix XML data-type methods on a SQL Server <c>xml</c> column
/// (<c>operand.value('xpath', 'sqltype')</c>, <c>operand.query('xpath')</c>,
/// <c>operand.exist('xpath')</c> and the <c>operand.nodes('xpath')</c> rowset). The predicate and the
/// renderer live on one object, so a method the dialect reports as supported always has a rendering;
/// <c>null</c> is the capability being absent.
/// </summary>
public interface IXmlFunctions
{
    /// <summary>True when the XML data-type method <paramref name="name"/> can be rendered.</summary>
    bool Supports(string name);

    /// <summary>
    /// Renders the XML data-type method <paramref name="name"/> as a postfix call over the
    /// already-rendered <paramref name="operand"/>, with the already-rendered <paramref name="args"/>.
    /// </summary>
    string Render(string name, string operand, IReadOnlyList<string> args);
}

/// <summary>
/// A dialect's renderer for the ClickHouse sequence/funnel aggregates (<c>windowFunnel</c>,
/// <c>sequenceMatch</c>, <c>retention</c>). The object's presence is the capability.
/// </summary>
public interface ISequenceAggregateRenderer
{
    /// <summary>
    /// Renders the sequence aggregate <paramref name="name"/> with the already-rendered
    /// <paramref name="parameters"/> (contents of the first parenthesis pair, or <c>null</c> for the
    /// single-pair form) and <paramref name="arguments"/> (the second pair).
    /// </summary>
    string Render(string name, string? parameters, string arguments);
}

/// <summary>
/// A dialect's renderer for the ClickHouse distinct-count family (<c>uniq</c>, <c>uniqExact</c>,
/// <c>uniqCombined</c>, <c>uniqHLL12</c>). The object's presence is the capability.
/// </summary>
public interface IUniqAggregateRenderer
{
    /// <summary>Renders the distinct-count aggregate <paramref name="name"/> over <paramref name="argument"/>.</summary>
    string Render(string name, string argument);
}

/// <summary>
/// A dialect's renderer for the ClickHouse parameterised quantile aggregates
/// (<c>quantile(level)(value)</c>, <c>median(value)</c>). The object's presence is the capability.
/// </summary>
public interface IQuantileAggregateRenderer
{
    /// <summary>Renders the quantile aggregate <paramref name="name"/> over <paramref name="level"/> and <paramref name="value"/>.</summary>
    string Render(string name, string level, string value);

    /// <summary>Renders the multi-level quantile aggregate <paramref name="name"/> over <paramref name="levels"/> and <paramref name="value"/>.</summary>
    string RenderLevels(string name, string levels, string value);

    /// <summary>Renders the <c>median</c> aggregate over <paramref name="value"/>.</summary>
    string RenderMedian(string value);
}

/// <summary>
/// A dialect's renderer for the ClickHouse parameterised top-K aggregates
/// (<c>topK(N)(value)</c>, <c>topKWeighted(N)(value, weight)</c>). The object's presence is the capability.
/// </summary>
public interface ITopKAggregateRenderer
{
    /// <summary>Renders the top-K aggregate <paramref name="name"/> over <paramref name="k"/> and <paramref name="value"/>.</summary>
    string Render(string name, string k, string value);

    /// <summary>Renders the weighted top-K aggregate <paramref name="name"/> over <paramref name="k"/>, <paramref name="value"/> and <paramref name="weight"/>.</summary>
    string RenderWeighted(string name, string k, string value, string weight);
}

/// <summary>
/// A dialect's renderer for the ClickHouse aggregate catalogue that has no cross-provider spelling
/// (the statistical/probability aggregates, the parameterised quantile algorithms, the array- and
/// tuple-returning aggregates, the sequence aggregates and the time-series grid aggregates). The
/// object's presence is the capability, so a name the dialect reports as supported always has a
/// rendering; every other provider fails closed instead of emitting invalid SQL.
/// </summary>
public interface IClickHouseAggregateRenderer
{
    /// <summary>True when the aggregate <paramref name="name"/> can be rendered.</summary>
    bool Supports(string name);

    /// <summary>
    /// Renders the aggregate <paramref name="name"/> over the already-rendered
    /// <paramref name="arguments"/>; <paramref name="resultType"/> is the declared CLR result type,
    /// used to normalise the native result (signed/int/array/tuple casts).
    /// </summary>
    string Render(string name, IReadOnlyList<string> arguments, Type resultType);

    /// <summary>
    /// Renders the parameterised aggregate <paramref name="name"/> in the two-parenthesis form
    /// <c>name(parameters)(arguments)</c>; <paramref name="resultType"/> is the declared CLR result
    /// type, used to normalise the native result.
    /// </summary>
    string RenderParameterised(string name, IReadOnlyList<string> parameters, IReadOnlyList<string> arguments, Type resultType);
}

/// <summary>
/// A dialect's renderer for the ClickHouse multi-branch conditional
/// <c>multiIf(cond1, then1, ..., else)</c>. The object's presence is the capability.
/// </summary>
public interface IMultiIfRenderer
{
    /// <summary>
    /// Renders <c>multiIf(...)</c> over the already-rendered <paramref name="arguments"/> (condition/value
    /// pairs followed by the else value), casting to the CLR <paramref name="resultType"/> the row reader
    /// must materialise when the common supertype would otherwise differ.
    /// </summary>
    string Render(IReadOnlyList<string> arguments, Type resultType);
}

/// <summary>
/// A dialect's renderer for the PostgreSQL <c>DISTINCT ON (col, ...)</c> modifier. The object's
/// presence is the capability.
/// </summary>
public interface IDistinctOnRenderer
{
    /// <summary>Renders the <c>DISTINCT ON</c> modifier over the already-rendered <paramref name="columns"/>.</summary>
    /// <paramref name="keywordCase"/> selects the letter case of the emitted SQL keywords.
    string Render(IReadOnlyList<string> columns, KeywordCase keywordCase = KeywordCase.Lower);
}

/// <summary>
/// A dialect's renderer for <c>TABLESAMPLE</c>. The predicate and the renderer live on one object, so a
/// sampling method the dialect reports as supported always has a rendering.
/// </summary>
public interface ITableSampleMethods
{
    /// <summary>True when the sampling <paramref name="method"/> can be rendered.</summary>
    bool Supports(TableSampleMethod method);

    /// <summary>Renders the <c>TABLESAMPLE</c> clause for <paramref name="method"/>.</summary>
    /// <paramref name="keywordCase"/> selects the letter case of the emitted SQL keywords.
    string Render(TableSampleMethod method, double percent, double? seed, KeywordCase keywordCase = KeywordCase.Lower);
}

/// <summary>
/// A dialect's renderer for the native <c>PIVOT</c>/<c>UNPIVOT</c> pair (SQL Server). The object's
/// presence is the capability.
/// </summary>
public interface IPivotRenderer
{
    /// <summary>
    /// Renders the native <c>PIVOT</c> construct over the already-rendered <paramref name="source"/>,
    /// with the already-rendered <paramref name="aggregateColumn"/> and <paramref name="forColumn"/>
    /// fragments and the result <paramref name="alias"/>.
    /// </summary>
    /// <paramref name="keywordCase"/> selects the letter case of the emitted SQL keywords.
    string RenderPivot(PivotExpression pivot, string source, string aggregateColumn, string forColumn, string alias, KeywordCase keywordCase = KeywordCase.Lower);

    /// <summary>
    /// Renders the native <c>UNPIVOT</c> construct over the already-rendered <paramref name="source"/>
    /// and the result <paramref name="alias"/>.
    /// </summary>
    /// <paramref name="keywordCase"/> selects the letter case of the emitted SQL keywords.
    string RenderUnpivot(PivotExpression pivot, string source, string alias, KeywordCase keywordCase = KeywordCase.Lower);
}

/// <summary>
/// A dialect's renderer for the ClickHouse <c>ARRAY JOIN</c> clause. The object's presence is the
/// capability.
/// </summary>
public interface IArrayJoinRenderer
{
    /// <summary>Renders the <c>ARRAY JOIN</c> clause over the already-rendered <paramref name="expressions"/>.</summary>
    /// <paramref name="keywordCase"/> selects the letter case of the emitted SQL keywords.
    string Render(ArrayJoinKind kind, IReadOnlyList<string> expressions, KeywordCase keywordCase = KeywordCase.Lower);
}

/// <summary>
/// A dialect's renderer for the ClickHouse date-conversion surface
/// (<c>toDate</c>/<c>toDateTime</c>/<c>toStartOf*</c>/<c>toYYYYMM</c>/<c>toUnixTimestamp</c>). The
/// object's presence is the capability.
/// </summary>
public interface IDateConversionRenderer
{
    /// <summary>Renders the date-conversion function <paramref name="name"/> over the already-rendered <paramref name="args"/>.</summary>
    string Render(string name, IReadOnlyList<string> args);
}

/// <summary>
/// A dialect's renderer for a scalar split of a string (<c>string.Split</c>; ClickHouse
/// <c>splitByChar</c>). The object's presence is the capability.
/// </summary>
public interface IStringSplitRenderer
{
    /// <summary>Renders the split of <paramref name="value"/> by <paramref name="separator"/>.</summary>
    string Render(string separator, string value);
}

/// <summary>
/// A dialect's renderer for row locking. <see cref="UsesTableHints"/> selects the shape of the token
/// <see cref="Render(LockMode, KeywordCase)"/> returns: a trailing <c>FOR UPDATE</c>/<c>FOR SHARE</c> clause, or a bare table
/// hint (the caller wraps it in <c>WITH (...)</c>). The object's presence is the capability, and since
/// one shape is selected by <see cref="UsesTableHints"/> the renderer never has an unreachable method.
/// A dialect that can express <c>NOWAIT</c>/<c>SKIP LOCKED</c> additionally overrides
/// <see cref="Render(LockMode, LockWaitMode, KeywordCase)"/>; the inherited default only supports
/// <see cref="LockWaitMode.Wait"/> and throws <see cref="NotSupportedException"/> for the other modes.
/// </summary>
public interface ILockRenderer
{
    /// <summary>True when the dialect expresses locking as a table hint rather than a trailing clause.</summary>
    bool UsesTableHints { get; }

    /// <summary>
    /// Whether the dialect can lock a single named source (<c>FOR UPDATE OF &lt;alias&gt;</c>/
    /// <c>FOR SHARE OF &lt;alias&gt;</c>, or a per-source table hint on a table-hint dialect). The safe
    /// default is <see langword="false"/>: a dialect that has not implemented source-level locking must
    /// reject it fail-closed instead of silently emitting a whole-query lock. MariaDB overrides it back to
    /// <see langword="false"/> because its grammar has no <c>OF</c> form.
    /// </summary>
    bool SupportsSourceLocks => false;

    /// <summary>
    /// Renders the locking token for <paramref name="mode"/>: the trailing clause when
    /// <see cref="UsesTableHints"/> is <c>false</c>, otherwise the bare table-hint token.
    /// </summary>
    /// <paramref name="keywordCase"/> selects the letter case of the emitted SQL keywords.
    string Render(LockMode mode, KeywordCase keywordCase = KeywordCase.Lower);

    /// <summary>
    /// Renders the locking token for <paramref name="mode"/> with the requested <paramref name="wait"/>
    /// behaviour for rows already locked by another transaction. The default implementation supports only
    /// <see cref="LockWaitMode.Wait"/> (delegating to <see cref="Render(LockMode, KeywordCase)"/>) and rejects
    /// a non-blocking mode with <see cref="NotSupportedException"/>; a dialect whose provider can express
    /// <c>NOWAIT</c>/<c>SKIP LOCKED</c> overrides it.
    /// </summary>
    /// <param name="mode">The row-locking strength.</param>
    /// <param name="wait">How to react to a row already locked by another transaction.</param>
    /// <param name="keywordCase">Selects the letter case of the emitted SQL keywords.</param>
    string Render(LockMode mode, LockWaitMode wait, KeywordCase keywordCase = KeywordCase.Lower) =>
        wait == LockWaitMode.Wait
            ? Render(mode, keywordCase)
            : throw new NotSupportedException("The locking wait mode is not supported by this SQL dialect.");

    /// <summary>
    /// Renders the locking token for <paramref name="mode"/>/<paramref name="wait"/> restricted to the
    /// source declared as <paramref name="targetAlias"/>. A <see langword="null"/> target is the
    /// whole-query rendering and delegates to <see cref="Render(LockMode, LockWaitMode, KeywordCase)"/>.
    /// The default implementation is fail-closed: it rejects any non-null target with
    /// <see cref="NotSupportedException"/> rather than silently widening it to a whole-query lock. A
    /// dialect whose grammar can express a targeted lock overrides it.
    /// </summary>
    /// <param name="mode">The row-locking strength.</param>
    /// <param name="wait">How to react to a row already locked by another transaction.</param>
    /// <param name="keywordCase">Selects the letter case of the emitted SQL keywords.</param>
    /// <param name="targetAlias">The already-resolved, quoted alias of the locked source, or <c>null</c> for a whole-query lock.</param>
    string Render(LockMode mode, LockWaitMode wait, KeywordCase keywordCase, string? targetAlias) =>
        targetAlias is null
            ? Render(mode, wait, keywordCase)
            : throw new NotSupportedException("Source-level row locking (FOR UPDATE OF) is not supported by this SQL dialect.");
}

/// <summary>
/// A dialect's renderer for table index hints (MySQL/MariaDB <c>USE|FORCE|IGNORE INDEX</c>, SQLite
/// <c>INDEXED BY</c>/<c>NOT INDEXED</c>, SQL Server <c>WITH (INDEX(...))</c>). The object's presence
/// is the capability: a dialect that returns <see langword="null"/> rejects a command that carries an
/// index hint.
/// </summary>
public interface IIndexHintRenderer
{
    /// <summary>
    /// True when the hint is rendered as another entry of the table-hint <c>WITH (...)</c> list
    /// (SQL Server) rather than as a standalone clause after the table name.
    /// </summary>
    bool MergesWithTableHints { get; }

    /// <summary>
    /// Renders the index hint for <paramref name="indexes"/> and <paramref name="kind"/>. When
    /// <see cref="MergesWithTableHints"/> is <c>true</c> the returned fragment is the bare table-hint
    /// token (the caller wraps it in <c>WITH (...)</c>); otherwise it is the standalone clause
    /// including its leading separator. Returns <see langword="null"/> when the kind cannot be
    /// expressed (for example <c>FORCE</c> on SQL Server).
    /// </summary>
    string? RenderIndexHint(IReadOnlyList<string> indexes, IndexHintKind kind, KeywordCase keywordCase = KeywordCase.Lower);
}

/// <summary>
/// A dialect's renderer for the cross-provider scalar string/number functions of
/// <see cref="CommonFunctions"/> (<c>left</c>/<c>right</c>, <c>lpad</c>/<c>rpad</c>,
/// <c>repeat</c>/<c>reverse</c>/<c>space</c>, <c>concat_ws</c>, <c>translate</c>, <c>ascii</c>/<c>char</c>,
/// <c>bit_length</c>/<c>octet_length</c>, <c>cot</c>/<c>degrees</c>/<c>radians</c>/<c>pi</c>). The
/// predicate and the renderer live on one object, so a name
/// the dialect reports as supported always has a rendering; a provider that can express only part of
/// the family answers <see cref="Supports"/> per name, and a provider that can express none returns
/// <see langword="null"/> from <see cref="ISqlDialect.ScalarFunctions"/>.
/// </summary>
public interface IScalarFunctions
{
    /// <summary>True when the scalar function <paramref name="name"/> can be rendered.</summary>
    bool Supports(string name);

    /// <summary>
    /// Renders the scalar function <paramref name="name"/> over the already-rendered
    /// <paramref name="args"/>. <paramref name="name"/> is the CLR method name of the
    /// <see cref="CommonFunctions"/> member (for example <c>lpad</c>, <c>concat_ws</c>).
    /// </summary>
    string Render(string name, IReadOnlyList<string> args);

    /// <summary>
    /// The reason the scalar function <paramref name="name"/> is unavailable on this dialect's
    /// declared state (for example a function that requires a later server version), or
    /// <see langword="null"/> when the name is supported, is unknown to the dialect, or the dialect
    /// has no version-specific answer. The caller shows this reason instead of its generic "not
    /// supported" message, so a version-gated name fails closed with the required and the declared
    /// version. Declared as a default interface method returning <see langword="null"/> so an external
    /// <see cref="IScalarFunctions"/> written before the member existed keeps its previous behaviour.
    /// </summary>
    /// <param name="name">The CLR method name of the <see cref="CommonFunctions"/> member.</param>
    string? GetUnsupportedReason(string name) => null;
}

/// <summary>
/// A dialect's renderer for the MySQL/MariaDB-only functions of <see cref="MySqlFunctions"/> (the
/// native string/conditional idioms, the <c>%</c>-templated date conversion and Unix-epoch functions,
/// the hexadecimal hashes, the IPv4 conversion pair, the JSON mutation family and the binary UUID
/// pair). The predicate and the renderer live on one object, so a name the dialect reports as
/// supported always has a rendering; a provider with only part of the family (MariaDB) answers
/// <see cref="Supports"/> per name, and a provider with none returns <see langword="null"/> from
/// <see cref="ISqlDialect.MySqlFunctions"/>.
/// </summary>
public interface IMySqlFunctions
{
    /// <summary>True when the MySQL/MariaDB function <paramref name="name"/> can be rendered.</summary>
    bool Supports(string name);

    /// <summary>
    /// Renders the MySQL/MariaDB function <paramref name="name"/> over the already-rendered
    /// <paramref name="args"/>. <paramref name="name"/> is the CLR method name of the
    /// <see cref="MySqlFunctions"/> member (for example <c>find_in_set</c>, <c>json_set</c>).
    /// </summary>
    string Render(string name, IReadOnlyList<string> args);
}

/// <summary>
/// A dialect's surface for the SQL Server-only T-SQL scalar functions that have no cross-provider
/// analog (the string functions <c>PATINDEX</c>/<c>QUOTENAME</c>/<c>SOUNDEX</c>/<c>DIFFERENCE</c>/
/// <c>STRING_ESCAPE</c>/<c>UNICODE</c>/<c>NCHAR</c>/<c>FORMAT</c>, the trigonometric functions, the
/// date functions <c>DATENAME</c>/<c>DATE_BUCKET</c> and the clock/offset/<c>*FROMPARTS</c> family,
/// the binary/system functions <c>HASHBYTES</c>/<c>NEWSEQUENTIALID</c>, the
/// <c>CHECKSUM</c>/<c>COMPRESS</c>/<c>RAND</c>/<c>STUFF</c> scalars, the metadata functions
/// (<c>COL_LENGTH</c>/<c>OBJECT_ID</c>/<c>DB_ID</c>/<c>SCHEMA_NAME</c>/<c>FILE_ID</c>/
/// <c>ISDATE</c>/<c>STR</c>/<c>FORMATMESSAGE</c> and the rest of the A–D metadata families) and the
/// SQL/JSON constructors/aggregates/predicates). The
/// predicate and the renderer live on one object, so a name the dialect reports as supported always
/// has a rendering; <see langword="null"/> is the capability being absent, which makes every other
/// provider reject the members with a clear message.
/// </summary>
/// <remarks>
/// Unlike <see cref="IScalarFunctions"/>, this object is provider-specific and is only reached from
/// the <see cref="SqlServerFunctions"/> members; a name the provider cannot express is gated per
/// function rather than by a family flag.
/// </remarks>
public interface ISqlServerFunctions
{
    /// <summary>True when the SQL Server-only function <paramref name="name"/> can be rendered.</summary>
    bool Supports(string name);

    /// <summary>
    /// Renders the SQL Server-only function <paramref name="name"/> over the already-rendered
    /// <paramref name="args"/>. <paramref name="name"/> is the CLR method name of the
    /// <see cref="SqlServerFunctions"/> member (for example <c>patindex</c>, <c>json_object</c>).
    /// </summary>
    string Render(string name, IReadOnlyList<string> args);

    /// <summary>
    /// The reason the SQL Server-only function <paramref name="name"/> is unavailable on this
    /// dialect's declared state (for example a function that requires a later major version), or
    /// <see langword="null"/> when the name is supported or the dialect has no version-specific
    /// answer. The caller shows this reason instead of its generic "not supported" message, so a
    /// version-gated name fails closed with the required and the declared major version. Declared as
    /// a default interface method returning <see langword="null"/> so an external
    /// <see cref="ISqlServerFunctions"/> written before the member existed keeps its previous
    /// behaviour.
    /// </summary>
    /// <param name="name">The CLR method name of the <see cref="SqlServerFunctions"/> member.</param>
    string? GetUnsupportedReason(string name) => null;

    /// <summary>
    /// Renders a SQL Server bit-manipulation call (<c>LEFT_SHIFT</c>, <c>RIGHT_SHIFT</c>,
    /// <c>BIT_COUNT</c>, <c>GET_BIT</c>, <c>SET_BIT</c>). The SQL depends on the operand's own type, so
    /// the caller passes the T-SQL operand type (<c>tinyint</c>/<c>smallint</c>/<c>int</c>/<c>bigint</c>)
    /// rather than expecting the string-only <see cref="Render"/> to guess it: the operand and the
    /// shift/offset are cast inside the call and a NULL argument yields a typed NULL of the result type,
    /// because a bare <c>left_shift(null, …)</c> is Msg 8116. Declared as a default interface method so
    /// an external <see cref="ISqlServerFunctions"/> written before the member existed keeps compiling
    /// and rejects the family explicitly instead of emitting SQL it cannot render.
    /// </summary>
    /// <param name="name">The CLR method name of the <see cref="SqlServerFunctions"/> member.</param>
    /// <param name="operand">The rendered operand expression.</param>
    /// <param name="operandType">The T-SQL type of the operand.</param>
    /// <param name="amount">The rendered shift or bit-offset expression, or <see langword="null"/>.</param>
    /// <param name="value">The rendered <c>SET_BIT</c> bit value, or <see langword="null"/> when omitted.</param>
    /// <returns>The complete T-SQL expression.</returns>
    string RenderBit(string name, string operand, string operandType, string? amount, string? value) =>
        throw new NotSupportedException($"The {name} function is not supported by this provider.");

    /// <summary>
    /// True when the dialect also exposes the SQL Server session/server identity functions
    /// (<see cref="SqlServerFunctions.server_name"/>, <c>host_id</c>, <c>host_name</c>, <c>app_name</c>,
    /// <c>suser_name</c>, <c>original_login</c>, <c>spid</c>) through its
    /// <see cref="ISqlDialect.SessionInfoFunctions"/> renderer. The default is <see langword="false"/>, so
    /// an external <see cref="ISqlServerFunctions"/> written for the T-SQL scalar library alone does not
    /// silently gain the identity surface.
    /// </summary>
    bool SupportsSessionIdentity => false;
}

/// <summary>
/// A dialect's renderer for row values / composite tuples: the constructor
/// (PostgreSQL <c>ROW(a, b)</c>, ClickHouse <c>tuple(a, b)</c>) and, when supported, positional element
/// access on a server-side row (PostgreSQL <c>(row).fN</c>, ClickHouse <c>tupleElement(row, N)</c>).
/// The object's presence is the capability: a dialect that returns <see langword="null"/> rejects the
/// tuple surface.
/// </summary>
public interface ITupleRenderer
{
    /// <summary>Renders a row constructor from its already-rendered field expressions.</summary>
    string RenderConstructor(IReadOnlyList<string> fields);

    /// <summary>
    /// Renders access to the one-based <paramref name="oneBasedIndex"/> element of a server-side row,
    /// or <see langword="null"/> when the dialect has no positional access (MySQL/MariaDB/SQLite). When
    /// <see langword="null"/>, an inline constructor's element access is folded to the argument instead.
    /// </summary>
    string? RenderElement(string row, int oneBasedIndex);

    /// <summary>
    /// Renders the right-hand value list of a row membership test from the already-rendered row
    /// constructors, including the wrapping parentheses. The default is the ANSI row list
    /// <c>((...), (...))</c> used by MySQL/MariaDB/PostgreSQL/ClickHouse; SQLite overrides it with the
    /// <c>(VALUES (...), (...))</c> grammar.
    /// </summary>
    string RenderInValues(IReadOnlyList<string> rows) => "(" + string.Join(", ", rows) + ")";
}

/// <summary>
/// A dialect's renderer for the SQLite-specific functions exposed through
/// <see cref="SqlFunctions.Sqlite"/> and <see cref="SqliteFunctions"/>, including scalar, JSON, date,
/// math and full-text functions. The predicate and renderer share one object, so every function the
/// dialect reports as supported has a rendering. A provider without this surface returns
/// <see langword="null"/> from <see cref="ISqlDialect.SqliteFunctions"/>.
/// </summary>
public interface ISqliteFunctions
{
    /// <summary>True when the SQLite function <paramref name="name"/> can be rendered.</summary>
    bool Supports(string name);

    /// <summary>
    /// Renders the SQLite function <paramref name="name"/> over the already-rendered
    /// <paramref name="args"/>. <paramref name="name"/> is the CLR method name of the
    /// <see cref="SqliteFunctions"/> member (for example <c>printf</c>, <c>json_extract</c>,
    /// <c>json_get</c>).
    /// </summary>
    string Render(string name, IReadOnlyList<string> args);
}
