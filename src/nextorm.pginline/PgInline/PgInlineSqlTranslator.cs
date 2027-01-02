using System.Data;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NextORM.Core;
using PgInline;
using PgParameter = PgInline.PgParameter;

namespace NextORM.Postgres;

/// <summary>
/// Translates the PostgreSQL statement text the Nextorm planner renders for the Npgsql path
/// (named <c>@name</c> placeholders, the <see cref="PostgresDialect.MakeParam(string)"/> form) into
/// the positional <c>$1</c>, <c>$2</c>, ... form the standalone PgInline engine binds, and converts
/// the planned ADO.NET parameter values into PgInline parameters. The translation is a single
/// tokenising pass: it never rewrites inside string literals, quoted identifiers, comments or
/// dollar-quoted strings, and it fails loudly on a placeholder the plan did not declare instead of
/// guessing a binding.
/// </summary>
internal static class PgInlineSqlTranslator
{
    /// <summary>
    /// Rewrites every <c>@name</c> placeholder outside literals, quoted identifiers and comments to
    /// the 1-based positional placeholder of its binding in <paramref name="parameterNames"/>
    /// (binding order; a leading <c>@</c> or <c>:</c> on a name is ignored).
    /// </summary>
    /// <param name="sql">The rendered PostgreSQL statement text.</param>
    /// <param name="parameterNames">The planned parameter names, in binding order.</param>
    /// <returns>The statement text with positional PgInline placeholders.</returns>
    /// <exception cref="NotSupportedException">A placeholder has no planned binding.</exception>
    public static string Translate(string sql, IReadOnlyList<string> parameterNames)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(parameterNames);

        var positions = new Dictionary<string, int>(parameterNames.Count, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < parameterNames.Count; i++)
        {
            var name = NormalizeName(parameterNames[i]);
            if (!positions.TryAdd(name, i + 1))
                throw new NotSupportedException($"The PgInline query path received two planned parameters named '{name}'.");
        }

        var result = new StringBuilder(sql.Length);
        var pos = 0;
        while (pos < sql.Length)
        {
            var c = sql[pos];
            switch (c)
            {
                case '\'':
                    pos = CopyQuoted(sql, pos, '\'', result, escapeWithBackslash: IsEscapeStringStart(sql, pos));
                    break;
                case '"':
                    pos = CopyQuoted(sql, pos, '"', result, escapeWithBackslash: false);
                    break;
                case '-':
                    if (pos + 1 < sql.Length && sql[pos + 1] == '-')
                        pos = CopyLineComment(sql, pos, result);
                    else
                    {
                        result.Append(c);
                        pos++;
                    }
                    break;
                case '/':
                    if (pos + 1 < sql.Length && sql[pos + 1] == '*')
                        pos = CopyBlockComment(sql, pos, result);
                    else
                    {
                        result.Append(c);
                        pos++;
                    }
                    break;
                case '$':
                    if (CopyDollarQuoted(sql, pos, result) is { } afterDollar)
                        pos = afterDollar;
                    else
                    {
                        result.Append(c);
                        pos++;
                    }
                    break;
                case '@':
                    if (pos + 1 < sql.Length && IsIdentifierStart(sql[pos + 1]))
                    {
                        var end = pos + 1;
                        while (end < sql.Length && IsIdentifierPart(sql[end]))
                            end++;

                        var name = sql[(pos + 1)..end];
                        if (!positions.TryGetValue(name, out var position))
                            throw new NotSupportedException(
                                $"The PgInline query path cannot bind placeholder '@{name}': the prepared plan declares no parameter with that name.");

                        result.Append('$').Append(position.ToString(CultureInfo.InvariantCulture));
                        pos = end;
                    }
                    else
                    {
                        result.Append(c);
                        pos++;
                    }
                    break;
                default:
                    result.Append(c);
                    pos++;
                    break;
            }
        }

        return result.ToString();
    }

    /// <summary>
    /// Converts one planned parameter value into a PgInline parameter. <see langword="null"/> and
    /// <see cref="DBNull"/> bind as an untyped PgInline NULL and let the server infer the type from
    /// the comparison context. An unsupported CLR type fails loudly instead of being stringified.
    /// </summary>
    /// <param name="value">The planned parameter value.</param>
    /// <returns>The PgInline parameter.</returns>
    /// <exception cref="NotSupportedException">The value type has no PgInline binding on this path.</exception>
    public static PgParameter ToPgParameter(object? value) => ToPgParameter(value, null);

    internal static PgParameter ToPgParameter(object? value, Func<string, PgTypeInfo>? resolveType) => value switch
    {
        null or DBNull => PgParameter.Null(PgInline.PgType.Unknown),
        bool boolean => PgParameter.Boolean(boolean),
        byte uint8 => PgParameter.Int16(uint8),
        sbyte int8 => PgParameter.Int16(int8),
        short int16 => PgParameter.Int16(int16),
        ushort uint16 => PgParameter.Int32(uint16),
        int int32 => PgParameter.Int32(int32),
        long int64 => PgParameter.Int64(int64),
        uint uint32 => PgParameter.Oid(uint32),
        ulong uint64 => PgParameter.Xid8(uint64),
        // An explicitly typed xid8 parameter carries its own type (OID 5069); pass it
        // through unchanged instead of refusing the PgParameter instance by default.
        PgParameter xid8Parameter when xid8Parameter.TypeOid == 5069 => xid8Parameter,
        float single => PgParameter.Float32(single),
        double doubleValue => PgParameter.Float64(doubleValue),
        decimal numeric => PgParameter.Numeric(numeric),
        string text => PgParameter.Text(text),
        Guid uuid => PgParameter.Uuid(uuid),
        DateTime timestamp => PgParameter.Timestamp(timestamp),
        DateTimeOffset timestampTz => PgParameter.TimestampTz(timestampTz),
        DateOnly date => PgParameter.Date(date),
        TimeOnly time => PgParameter.Time(time),
        byte[] bytes => PgParameter.Bytea(bytes),
        JsonDocument document => PgParameter.FromText(PgInline.PgType.Jsonb, document.RootElement.GetRawText()),
        JsonElement element => PgParameter.FromText(PgInline.PgType.Jsonb, element.GetRawText()),
        JsonNode node => PgParameter.FromText(PgInline.PgType.Jsonb, node.ToJsonString()),
        Vector vector => PgParameter.FromText(PgInline.PgType.Unknown, new PgVector(vector.ToArray()).ToString()),
        PgVector vector => PgParameter.FromText(PgInline.PgType.Unknown, vector.ToString()),
        PgHalfVector halfVector => PgParameter.FromText(PgInline.PgType.Unknown, halfVector.ToString()),
        PgSparseVector sparseVector => PgParameter.FromText(PgInline.PgType.Unknown, sparseVector.ToString()),
        PgVector[] vectors => BindVectorArray(vectors, resolveType, "vector", PgCodecs.Vector, static value => value.ToArray()),
        PgHalfVector[] vectors => BindVectorArray(vectors, resolveType, "halfvec", PgCodecs.HalfVector, static value => value.ToArray()),
        PgSparseVector[] vectors => BindVectorArray(vectors, resolveType, "sparsevec", PgCodecs.SparseVector,
            static value => new global::PgInline.PgSparseVector(value.Dimensions, value.Indices.ToArray(), value.Values.ToArray())),
        PgBit bit => PgParameter.FromText(PgInline.PgType.Unknown, bit.ToString()),
        Range<int> range => BindRange(3904, range),
        Range<long> range => BindRange(3926, range),
        Range<decimal> range => BindRange(3906, range),
        Range<DateTime> range => BindRange(3908, range, "\\\"yyyy-MM-dd HH:mm:ss.fffffff\\\""),
        Range<DateTimeOffset> range => BindRange(3910, range, "\\\"yyyy-MM-dd HH:mm:ss.fffffffzzz\\\""),
        Range<DateOnly> range => BindRange(3912, range, "yyyy-MM-dd"),
        // The CLR permits signed/unsigned (and enum/underlying) array casts.
        int[] int32Array when value.GetType() == typeof(int[]) => PgParameter.FromText(PgInline.PgType.Unknown, FormatInt32Array(int32Array)),
        long[] values when value.GetType() == typeof(long[]) => ArrayParameters.Bind(PgInlineArrays.Int64, values),
        short[] values when value.GetType() == typeof(short[]) => ArrayParameters.Bind(ArrayParameters.Int16, values),
        uint[] values when value.GetType() == typeof(uint[]) => ArrayParameters.Bind(ArrayParameters.Oid, values),
        string[] values => ArrayParameters.Bind(PgInlineArrays.Text, values),
        Array values when values.GetType().GetElementType() is { } element && (element == typeof(int) || element == typeof(int?))
            => PgInlineArrays.Bind(PgInlineArrays.Int32, values),
        Array values when values.GetType().GetElementType() is { } element && (element == typeof(long) || element == typeof(long?))
            => PgInlineArrays.Bind(PgInlineArrays.Int64, values),
        Array values when values.GetType().GetElementType() == typeof(string)
            => PgInlineArrays.Bind(PgInlineArrays.Text, values),
        Guid[] values => ArrayParameters.Bind(ArrayParameters.Uuid, values),
        bool[] values => ArrayParameters.Bind(ArrayParameters.Boolean, values),
        float[] values => ArrayParameters.Bind(ArrayParameters.Float32, values),
        double[] values => ArrayParameters.Bind(ArrayParameters.Float64, values),
        decimal[] values => ArrayParameters.Bind(ArrayParameters.Numeric, values),
        DateTime[] values => ArrayParameters.Bind(ArrayParameters.Timestamp, values),
        DateOnly[] values => ArrayParameters.Bind(ArrayParameters.Date, values),
        TimeOnly[] values => ArrayParameters.Bind(ArrayParameters.Time, values),
        DateTimeOffset[] values => ArrayParameters.Bind(ArrayParameters.TimestampTz, values),
        byte[][] values when value.GetType() == typeof(byte[][]) => ArrayParameters.Bind(ArrayParameters.Bytea, values),
        char character => PgParameter.Text(character.ToString()),
        Enum enumValue => ToPgParameter(Convert.ChangeType(enumValue, Enum.GetUnderlyingType(enumValue.GetType()), CultureInfo.InvariantCulture)),
        _ => throw new NotSupportedException(
            $"The PgInline query path cannot bind a parameter of type '{value.GetType().FullName}'. " +
            "Supported value types are the integral, floating-point, decimal, boolean, string, Guid, date/time, byte-array, JSON, supported PostgreSQL ranges and arrays, and pgvector value types."),
    };

    private static PgParameter BindVectorArray<T, TElement>(T[] values,
        Func<string, PgTypeInfo>? resolveType, string typeName, Func<PgTypeInfo, PgCodec<TElement>> elementCodec,
        Func<T, TElement> convert)
    {
        if (resolveType is null)
            throw new NotSupportedException($"Binding '{typeName}[]' requires PgInline type metadata.");

        // Resolve against this session's search path, not a global cache or an assumed extension OID.
        var elementType = resolveType(typeName);
        var arrayType = resolveType(typeName + "[]");
        var codec = PgCodecs.Array(arrayType, elementCodec(elementType));
        var elements = new PgValue<TElement>[values.Length];
        for (var index = 0; index < values.Length; index++)
            elements[index] = new PgValue<TElement>(convert(values[index]));

        return PgParameter.From(codec, PgArray<TElement>.Vector(elements));
    }

    // Timestamp endpoints contain whitespace and must be quoted in the range text, not in SQL.
    private static PgParameter BindRange<T>(uint oid, Range<T> range, string? boundFormat = null)
        where T : struct, IComparable<T>, IFormattable
    {
        if (range.IsEmpty)
            return PgParameter.FromText(oid, "empty");

        var lower = range.Lower?.ToString(boundFormat, CultureInfo.InvariantCulture);
        var upper = range.Upper?.ToString(boundFormat, CultureInfo.InvariantCulture);
        return PgParameter.FromText(oid, $"{(range.LowerInclusive ? '[' : '(')}{lower},{upper}{(range.UpperInclusive ? ']' : ')')}");
    }

    private static class ArrayParameters
    {
        internal static readonly PgCodec<PgArray<short>> Int16 = Create(1005, "_int2", PgCodecs.Int16);
        internal static readonly PgCodec<PgArray<uint>> Oid = Create(1028, "_oid", PgCodecs.Oid);
        internal static readonly PgCodec<PgArray<Guid>> Uuid = Create(2951, "_uuid", PgCodecs.Uuid);
        internal static readonly PgCodec<PgArray<bool>> Boolean = Create(1000, "_bool", PgCodecs.Boolean);
        internal static readonly PgCodec<PgArray<float>> Float32 = Create(1021, "_float4", PgCodecs.Float32);
        internal static readonly PgCodec<PgArray<double>> Float64 = Create(1022, "_float8", PgCodecs.Float64);
        internal static readonly PgCodec<PgArray<decimal>> Numeric = Create(1231, "_numeric", PgCodecs.Numeric);
        internal static readonly PgCodec<PgArray<DateTime>> Timestamp = Create(1115, "_timestamp", PgCodecs.Timestamp);
        internal static readonly PgCodec<PgArray<DateOnly>> Date = Create(1182, "_date", PgCodecs.Date);
        internal static readonly PgCodec<PgArray<TimeOnly>> Time = Create(1183, "_time", PgCodecs.Time);
        internal static readonly PgCodec<PgArray<DateTimeOffset>> TimestampTz = Create(1185, "_timestamptz", PgCodecs.TimestampTz);
        internal static readonly PgCodec<PgArray<byte[]>> Bytea = Create(1001, "_bytea", PgCodecs.Bytea);

        internal static PgParameter Bind<T>(PgCodec<PgArray<T>> codec, T[] values)
        {
            var elements = new PgValue<T>[values.Length];
            for (var i = 0; i < values.Length; i++)
                if (values[i] is { } value)
                    elements[i] = new PgValue<T>(value);

            return PgParameter.From(codec, PgArray<T>.Vector(elements));
        }

        private static PgCodec<PgArray<T>> Create<T>(uint oid, string name, PgCodec<T> element)
            => PgCodecs.Array(new PgTypeInfo(oid, "pg_catalog", name, PgTypeKind.Array,
                element.TypeOid, 0, 0, ',', 0, 0, 0, 0), element);
    }


    private static string FormatInt32Array(int[] values)
    {
        var builder = new StringBuilder();
        builder.Append('{');
        for (var i = 0; i < values.Length; i++)
        {
            if (i > 0)
                builder.Append(',');
            builder.Append(values[i].ToString(CultureInfo.InvariantCulture));
        }

        return builder.Append('}').ToString();
    }

    private static string NormalizeName(string name)
    {
        var trimmed = name.TrimStart('@', ':');
        return trimmed.Length == 0
            ? throw new NotSupportedException("The PgInline query path received a planned parameter with an empty name.")
            : trimmed;
    }

    private static bool IsEscapeStringStart(string sql, int quoteIndex)
        => quoteIndex > 0 && (sql[quoteIndex - 1] is 'E' or 'e')
            && (quoteIndex < 2 || !IsIdentifierPart(sql[quoteIndex - 2]));

    private static int CopyQuoted(string sql, int start, char quote, StringBuilder result, bool escapeWithBackslash)
    {
        result.Append(sql[start]);
        var i = start + 1;
        while (i < sql.Length)
        {
            var c = sql[i];
            result.Append(c);
            i++;

            if (escapeWithBackslash && c == '\\' && i < sql.Length)
            {
                result.Append(sql[i]);
                i++;
                continue;
            }

            if (c != quote)
                continue;

            if (i < sql.Length && sql[i] == quote)
            {
                result.Append(sql[i]);
                i++;
                continue;
            }

            break;
        }

        return i;
    }

    private static int CopyLineComment(string sql, int start, StringBuilder result)
    {
        var i = start;
        while (i < sql.Length && sql[i] != '\n')
        {
            result.Append(sql[i]);
            i++;
        }

        return i;
    }

    private static int CopyBlockComment(string sql, int start, StringBuilder result)
    {
        var depth = 0;
        var i = start;
        while (i < sql.Length)
        {
            if (sql[i] == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                depth++;
                result.Append('/').Append('*');
                i += 2;
                continue;
            }

            if (sql[i] == '*' && i + 1 < sql.Length && sql[i + 1] == '/')
            {
                depth--;
                result.Append('*').Append('/');
                i += 2;
                if (depth == 0)
                    break;

                continue;
            }

            result.Append(sql[i]);
            i++;
        }

        return i;
    }

    private static int? CopyDollarQuoted(string sql, int start, StringBuilder result)
    {
        var tagEnd = start + 1;
        while (tagEnd < sql.Length && IsIdentifierPart(sql[tagEnd]))
            tagEnd++;

        if (tagEnd >= sql.Length || sql[tagEnd] != '$')
            return null;

        // A positional $1 placeholder is never a dollar-quote opening.
        if (tagEnd > start + 1 && char.IsDigit(sql[start + 1]))
            return null;

        var tag = sql[start..(tagEnd + 1)];
        var close = sql.IndexOf(tag, tagEnd + 1, StringComparison.Ordinal);
        if (close < 0)
            return null;

        var end = close + tag.Length;
        result.Append(sql, start, end - start);
        return end;
    }

    private static bool IsIdentifierStart(char c) => char.IsLetter(c) || c == '_';

    private static bool IsIdentifierPart(char c) => char.IsLetterOrDigit(c) || c == '_';
}
