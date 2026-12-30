using System.Data.Common;
using System.Text.Json;

namespace NextORM.Postgres;

/// <summary>
/// ADO.NET reader over one fully buffered PgInline result. Typed accessors delegate to
/// <see cref="PgInlineBufferedRow"/> at the current row, so SQL NULL read as a non-nullable value
/// fails loudly exactly like the materialisation path does; <see cref="GetValue(int)"/> maps the
/// PostgreSQL type oid to the CLR value the ADO.NET contract expects.
/// </summary>
internal sealed class PgInlineDbDataReader : DbDataReader
{
    private readonly global::PgInline.PgResult _result;
    private readonly PgInlineDbConnection? _connection;
    private readonly bool _closeConnectionOnDispose;
    private readonly Func<uint, global::PgInline.PgTypeInfo>? _resolveType;
    private Dictionary<uint, ResultType>? _resultTypes;
    private int _rowIndex = -1;
    private bool _closed;

    internal PgInlineDbDataReader(global::PgInline.PgResult result, PgInlineDbConnection? connection,
        bool closeConnectionOnDispose, Func<uint, global::PgInline.PgTypeInfo>? resolveType = null)
    {
        _result = result ?? throw new ArgumentNullException(nameof(result));
        _connection = connection;
        _closeConnectionOnDispose = closeConnectionOnDispose;
        _resolveType = resolveType;
    }

    /// <inheritdoc/>
    public override int Depth => 0;

    /// <inheritdoc/>
    public override int FieldCount => _result.Fields.Count;

    /// <inheritdoc/>
    public override bool HasRows => _result.Rows.Count > 0;

    /// <inheritdoc/>
    public override bool IsClosed => _closed;

    /// <inheritdoc/>
    public override int RecordsAffected => (int)(_result.AffectedRows ?? -1);

    /// <inheritdoc/>
    public override bool Read()
    {
        ThrowIfClosed();
        _rowIndex++;
        return _rowIndex < _result.Rows.Count;
    }

    /// <inheritdoc/>
    public override bool NextResult() => false;

    /// <inheritdoc/>
    public override void Close()
    {
        if (_closed)
            return;

        _closed = true;
        if (_closeConnectionOnDispose)
            _connection?.Close();
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Close();

        base.Dispose(disposing);
    }

    /// <inheritdoc/>
    public override bool GetBoolean(int ordinal) => CurrentRow.GetBoolean(ordinal);

    /// <inheritdoc/>
    public override byte GetByte(int ordinal)
    {
        var row = CurrentRow;
        var value = GetTypeOid(ordinal) == 21 ? row.GetInt16(ordinal) : row.GetInt32(ordinal);
        return checked((byte)value);
    }

    /// <inheritdoc/>
    public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length)
    {
        var bytes = CurrentRow.GetByteArray(ordinal);
        if (buffer is null)
            return bytes.Length - dataOffset;

        var count = (int)Math.Min(bytes.Length - dataOffset, length);
        Array.Copy(bytes, dataOffset, buffer, bufferOffset, count);
        return count;
    }

    /// <inheritdoc/>
    public override char GetChar(int ordinal)
    {
        var text = CurrentRow.GetString(ordinal);
        return text.Length > 0
            ? text[0]
            : throw new InvalidOperationException($"Column {ordinal} holds an empty string and cannot be read as a char.");
    }

    /// <inheritdoc/>
    public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length)
    {
        var text = CurrentRow.GetString(ordinal);
        if (buffer is null)
            return text.Length - dataOffset;

        var count = (int)Math.Min(text.Length - dataOffset, length);
        text.CopyTo((int)dataOffset, buffer, bufferOffset, count);
        return count;
    }

    /// <inheritdoc/>
    public override string GetDataTypeName(int ordinal) => TypeOidToDataTypeName(GetTypeOid(ordinal));

    /// <inheritdoc/>
    public override DateTime GetDateTime(int ordinal) => CurrentRow.GetDateTime(ordinal);

    /// <summary>Reads the column as a <see cref="DateOnly"/> (no <see cref="DbDataReader"/> member exists for it; typed access goes through <see cref="GetValue(int)"/>).</summary>
    public DateOnly GetDateOnly(int ordinal) => CurrentRow.GetDateOnly(ordinal);

    /// <inheritdoc/>
    public override object this[int ordinal] => GetValue(ordinal);

    /// <inheritdoc/>
    public override object this[string name] => GetValue(GetOrdinal(name));

    /// <inheritdoc/>
    public override System.Collections.IEnumerator GetEnumerator()
    {
        while (Read())
            yield return this;
    }

    /// <inheritdoc/>
    public override decimal GetDecimal(int ordinal) => CurrentRow.GetDecimal(ordinal);

    /// <inheritdoc/>
    public override double GetDouble(int ordinal) => CurrentRow.GetDouble(ordinal);

    /// <inheritdoc/>
    public override Type GetFieldType(int ordinal)
    {
        var oid = GetTypeOid(ordinal);
        var type = TypeOidToFieldType(oid);
        if (type != typeof(object))
            return type;

        return ResolveResultType(oid) switch
        {
            ResultType.Vector => typeof(PgVector),
            ResultType.HalfVector => typeof(PgHalfVector),
            ResultType.SparseVector => typeof(PgSparseVector),
            ResultType.Enum => typeof(string),
            _ => type,
        };
    }

    /// <inheritdoc/>
    public override float GetFloat(int ordinal) => CurrentRow.GetSingle(ordinal);

    /// <inheritdoc/>
    public override Guid GetGuid(int ordinal) => CurrentRow.GetGuid(ordinal);

    /// <inheritdoc/>
    public override short GetInt16(int ordinal) => CurrentRow.GetInt16(ordinal);

    /// <inheritdoc/>
    public override int GetInt32(int ordinal) => CurrentRow.GetInt32(ordinal);

    /// <inheritdoc/>
    public override long GetInt64(int ordinal) => CurrentRow.GetInt64(ordinal);

    /// <inheritdoc/>
    public override string GetName(int ordinal) => _result.Fields[ordinal].Name;

    /// <inheritdoc/>
    public override int GetOrdinal(string name)
    {
        for (var pass = 0; pass < 2; pass++)
        {
            for (var i = 0; i < _result.Fields.Count; i++)
            {
                var comparison = pass == 0 ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                if (string.Equals(_result.Fields[i].Name, name, comparison))
                    return i;
            }
        }

        throw new IndexOutOfRangeException($"No column named '{name}' exists in the PgInline result.");
    }

    /// <inheritdoc/>
    public override string GetString(int ordinal)
    {
        var oid = GetTypeOid(ordinal);
        if (TypeOidToFieldType(oid) == typeof(object) && ResolveResultType(oid) == ResultType.Enum
            && !CurrentRow.IsDBNull(ordinal))
            return _result.GetText(_rowIndex, ordinal)!;

        return CurrentRow.GetString(ordinal);
    }

    /// <inheritdoc/>
    public override object GetValue(int ordinal)
    {
        if (CurrentRow.IsDBNull(ordinal))
            return DBNull.Value;

        return GetTypeOid(ordinal) switch
        {
            16 => CurrentRow.GetBoolean(ordinal),
            17 => CurrentRow.GetByteArray(ordinal),
            18 => CurrentRow.GetString(ordinal),
            20 => CurrentRow.GetInt64(ordinal),
            21 => CurrentRow.GetInt16(ordinal),
            23 => CurrentRow.GetInt32(ordinal),
            25 or 1042 or 1043 => CurrentRow.GetString(ordinal),
            26 => CurrentRow.GetInt32(ordinal),
            700 => CurrentRow.GetSingle(ordinal),
            701 => CurrentRow.GetDouble(ordinal),
            790 or 1700 => CurrentRow.GetDecimal(ordinal),
            1082 => CurrentRow.GetDateOnly(ordinal),
            1083 => CurrentRow.GetTimeOnly(ordinal),
            1114 => CurrentRow.GetDateTime(ordinal),
            1184 => CurrentRow.GetDateTimeOffset(ordinal),
            1186 => PgInlineInterval.Parse(_result.GetText(_rowIndex, ordinal)!),
            1560 or 1562 => PgBit.Parse(_result.GetText(_rowIndex, ordinal)!),
            2950 => CurrentRow.GetGuid(ordinal),
            114 or 3802 => CurrentRow.GetJsonElement(ordinal),
            var oid and (3904 or 3906 or 3908 or 3910 or 3912 or 3926 or 4451 or 4532 or 4533 or 4534 or 4535 or 4536)
                => PgInlineRanges.Read(oid, _result.GetText(_rowIndex, ordinal)!),
            var oid => ReadArray(ordinal, oid, null) ?? ReadOther(ordinal, oid),
        };
    }

    /// <inheritdoc/>
    public override T GetFieldValue<T>(int ordinal)
    {
        if ((typeof(T).IsArray || typeof(T) == typeof(PgInline.PgArray<int>)
            || typeof(T) == typeof(PgInline.PgArray<long>) || typeof(T) == typeof(PgInline.PgArray<string>))
            && !CurrentRow.IsDBNull(ordinal)
            && ReadArray(ordinal, GetTypeOid(ordinal), typeof(T)) is T array)
            return array;

        var target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        if (target.IsEnum && !CurrentRow.IsDBNull(ordinal) && TypeOidToFieldType(GetTypeOid(ordinal)) == typeof(object)
            && ResolveResultType(GetTypeOid(ordinal)) == ResultType.Enum)
            return (T)Enum.Parse(target, _result.GetText(_rowIndex, ordinal)!);

        return base.GetFieldValue<T>(ordinal);
    }

    private object ReadOther(int ordinal, uint oid)
        => ResolveResultType(oid) switch
        {
            ResultType.Vector => PgVector.Parse(_result.GetText(_rowIndex, ordinal)!),
            ResultType.HalfVector => PgHalfVector.Parse(_result.GetText(_rowIndex, ordinal)!),
            ResultType.SparseVector => PgSparseVector.Parse(_result.GetText(_rowIndex, ordinal)!),
            ResultType.Enum => _result.GetText(_rowIndex, ordinal)!,
            _ => _result.Get<object>(_rowIndex, ordinal),
        };

    private ResultType ResolveResultType(uint oid)
    {
        if (_resolveType is null && _connection is null)
            return ResultType.Other;
        if (_resultTypes?.TryGetValue(oid, out var cached) == true)
            return cached;

        // The OID belongs to this result's engine, not to a process-wide type registry.
        var info = _resolveType is null ? _connection!.Engine.GetTypeInfo(oid) : _resolveType(oid);
        var type = info.Kind switch
        {
            global::PgInline.PgTypeKind.Enum => ResultType.Enum,
            global::PgInline.PgTypeKind.Base => info.Name switch
            {
                "vector" => ResultType.Vector,
                "halfvec" => ResultType.HalfVector,
                "sparsevec" => ResultType.SparseVector,
                _ => ResultType.Other,
            },
            _ => ResultType.Other,
        };
        (_resultTypes ??= [])[oid] = type;
        return type;
    }

    private enum ResultType { Other, Vector, HalfVector, SparseVector, Enum }

    internal object ReadMappedArray(int ordinal, Type target)
    {
        if (CurrentRow.IsDBNull(ordinal))
            throw new InvalidCastException($"The PgInline column is SQL NULL and cannot be read as {target}.");
        return ReadArray(ordinal, GetTypeOid(ordinal), target)
            ?? throw new InvalidCastException($"The PgInline column cannot be read as {target}.");
    }

    /// <summary>
    /// Reads a JSON column as a <see cref="JsonElement"/>, matching the buffered-row accessor the
    /// column mapping calls for a JSON target.
    /// </summary>
    public JsonElement GetJsonElement(int ordinal) => CurrentRow.GetJsonElement(ordinal);

    /// <inheritdoc/>
    public override int GetValues(object[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var count = Math.Min(values.Length, FieldCount);
        for (var i = 0; i < count; i++)
            values[i] = GetValue(i);

        return count;
    }

    /// <inheritdoc/>
    public override bool IsDBNull(int ordinal) => CurrentRow.IsDBNull(ordinal);


    /// <summary>
    /// The PgInline engine has no typed codec for array OIDs, so array columns are read through
    /// their PostgreSQL text representation ("{7,8,9}") and parsed element by element.
    /// </summary>
    private object? ReadArray(int ordinal, uint oid, Type? target) => oid switch
    {
        791 => ParseValueArray(ordinal, target, static element => decimal.Parse(element,
            System.Globalization.NumberStyles.Currency, System.Globalization.CultureInfo.GetCultureInfo("en-US"))),
        1000 => ParseValueArray(ordinal, target, static element => element is "t" or "true"),
        1001 => ParseArray<byte[]?>(ordinal, ParseBytea),
        1005 => ParseValueArray(ordinal, target, static element => short.Parse(element, System.Globalization.CultureInfo.InvariantCulture)),
        1007 => PgInlineArrays.Project(_result.Get(_rowIndex, ordinal, PgInlineArrays.Int32), target),
        1009 => PgInlineArrays.Project(_result.Get(_rowIndex, ordinal, PgInlineArrays.Text), target),
        1015 => PgInlineArrays.Project(_result.Get(_rowIndex, ordinal, PgInlineArrays.Varchar), target),
        1016 => PgInlineArrays.Project(_result.Get(_rowIndex, ordinal, PgInlineArrays.Int64), target),
        1021 => ParseValueArray(ordinal, target, static element => float.Parse(element, System.Globalization.CultureInfo.InvariantCulture)),
        1022 => ParseValueArray(ordinal, target, static element => double.Parse(element, System.Globalization.CultureInfo.InvariantCulture)),
        1028 => ParseValueArray(ordinal, target, static element => uint.Parse(element, System.Globalization.CultureInfo.InvariantCulture)),
        1115 => ParseValueArray(ordinal, target, static element => DateTime.Parse(element, System.Globalization.CultureInfo.InvariantCulture)),
        1182 => ParseValueArray(ordinal, target, static element => DateOnly.Parse(element, System.Globalization.CultureInfo.InvariantCulture)),
        1183 => ParseValueArray(ordinal, target, static element => TimeOnly.Parse(element, System.Globalization.CultureInfo.InvariantCulture)),
        1185 when target == typeof(DateTime[]) || target == typeof(DateTime?[]) =>
            ParseValueArray(ordinal, target, static element => DateTimeOffset.Parse(element, System.Globalization.CultureInfo.InvariantCulture).UtcDateTime),
        1185 => ParseValueArray(ordinal, target, static element => DateTimeOffset.Parse(element, System.Globalization.CultureInfo.InvariantCulture)),
        1231 => ParseValueArray(ordinal, target, static element => decimal.Parse(element, System.Globalization.CultureInfo.InvariantCulture)),
        // Match Npgsql's date anchor for a time with offset but no date.
        1270 => ParseValueArray(ordinal, target, static element => DateTimeOffset.Parse("0001-01-02 " + element, System.Globalization.CultureInfo.InvariantCulture)),
        2951 => ParseValueArray(ordinal, target, static element => Guid.Parse(element)),
        _ => null,
    };

    private object ParseValueArray<T>(int ordinal, Type? target, Func<string, T> parseElement) where T : struct
    {
        if (target == typeof(T?[]))
            return ParseArray<T?>(ordinal, element => parseElement(element));

        return ParseArray(ordinal, parseElement);
    }

    private static byte[] ParseBytea(string element)
    {
        if (element.StartsWith("\\x", StringComparison.Ordinal))
            return Convert.FromHexString(element.AsSpan(2));

        // bytea_output=escape leaves ASCII bytes literal and escapes all other bytes.
        var bytes = new List<byte>(element.Length);
        for (var i = 0; i < element.Length; i++)
        {
            var digit = element[i];
            if (digit != '\\')
            {
                bytes.Add(checked((byte)digit));
                continue;
            }

            if (++i < element.Length && element[i] == '\\')
            {
                bytes.Add((byte)'\\');
                continue;
            }

            if (i + 2 >= element.Length || element[i] is < '0' or > '3'
                || element[i + 1] is < '0' or > '7' || element[i + 2] is < '0' or > '7')
                throw new FormatException("Invalid PostgreSQL bytea escape in array element.");

            bytes.Add((byte)(((element[i] - '0') << 6) | ((element[i + 1] - '0') << 3) | (element[i + 2] - '0')));
            i += 2;
        }

        return [.. bytes];
    }

    private T[] ParseArray<T>(int ordinal, Func<string, T> parseElement)
    {
        var elements = ParseArrayElements(_result.GetText(_rowIndex, ordinal) ?? "{}");
        var result = new T[elements.Length];
        for (var i = 0; i < elements.Length; i++)
            if (elements[i] is { } element)
                result[i] = parseElement(element);
            else if (typeof(T).IsValueType && Nullable.GetUnderlyingType(typeof(T)) is null)
                throw new InvalidCastException($"The PgInline array contains NULL elements that cannot be projected into {typeof(T[])}.");

        return result;
    }

    private static string?[] ParseArrayElements(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length < 2 || trimmed[0] != '{' || trimmed[^1] != '}')
            throw new FormatException($"Cannot read PostgreSQL array text '{text}' in the PgInline reader.");

        var elements = new List<string?>();
        var index = 1;
        var end = trimmed.Length - 1;
        while (index < end)
        {
            if (trimmed[index] == '"')
            {
                index++;
                var element = new System.Text.StringBuilder();
                while (index < end)
                {
                    var c = trimmed[index++];
                    if (c == '\\' && index < end)
                        element.Append(trimmed[index++]);
                    else if (c == '"')
                        break;
                    else
                        element.Append(c);
                }

                elements.Add(element.ToString());
            }
            else
            {
                var elementStart = index;
                while (index < end && trimmed[index] != ',')
                {
                    if (trimmed[index] is '{' or '}')
                        throw new InvalidCastException("The PgInline reader cannot project this multidimensional array into a vector.");
                    index++;
                }

                var token = trimmed[elementStart..index];
                elements.Add(string.Equals(token, "NULL", StringComparison.Ordinal) ? null : token);
            }

            if (index < end && trimmed[index] == ',')
                index++;
        }

        return [.. elements];
    }

    private PgInlineBufferedRow CurrentRow
    {
        get
        {
            ThrowIfClosed();
            if (_rowIndex < 0 || _rowIndex >= _result.Rows.Count)
                throw new InvalidOperationException("No current row: call Read() and check its result before reading column values.");

            return new PgInlineBufferedRow(_result, _rowIndex);
        }
    }

    private uint GetTypeOid(int ordinal) => _result.Fields[ordinal].TypeOid;

    private void ThrowIfClosed()
    {
        if (_closed)
            throw new InvalidOperationException("The PgInline reader is closed.");
    }

    private static string TypeOidToDataTypeName(uint typeOid) => typeOid switch
    {
        16 => "bool",
        17 => "bytea",
        18 => "char",
        20 => "int8",
        21 => "int2",
        23 => "int4",
        25 => "text",
        26 => "oid",
        700 => "float4",
        701 => "float8",
        790 or 1700 => "numeric",
        1042 => "bpchar",
        1043 => "varchar",
        1082 => "date",
        1083 => "time",
        1114 => "timestamp",
        1184 => "timestamptz",
        1186 => "interval",
        2950 => "uuid",
        114 => "json",
        3802 => "jsonb",
        3904 => "int4range",
        3906 => "numrange",
        3908 => "tsrange",
        3910 => "tstzrange",
        3912 => "daterange",
        3926 => "int8range",
        4451 => "int4multirange",
        4532 => "nummultirange",
        4533 => "tsmultirange",
        4534 => "tstzmultirange",
        4535 => "datemultirange",
        4536 => "int8multirange",
        _ => "unknown",
    };

    private static Type TypeOidToFieldType(uint typeOid) => typeOid switch
    {
        16 => typeof(bool),
        17 => typeof(byte[]),
        18 => typeof(string),
        20 => typeof(long),
        21 => typeof(short),
        23 => typeof(int),
        25 or 1042 or 1043 => typeof(string),
        26 => typeof(uint),
        700 => typeof(float),
        701 => typeof(double),
        790 or 1700 => typeof(decimal),
        1082 => typeof(DateOnly),
        1083 => typeof(TimeOnly),
        1114 => typeof(DateTime),
        1184 => typeof(DateTimeOffset),
        1186 => typeof(TimeSpan),
        1560 or 1562 => typeof(PgBit),
        2950 => typeof(Guid),
        114 or 3802 => typeof(JsonElement),
        791 or 1231 => typeof(decimal[]),
        1000 => typeof(bool[]),
        1001 => typeof(byte[][]),
        1005 => typeof(short[]),
        1007 => typeof(int[]),
        1009 or 1015 => typeof(string[]),
        1016 => typeof(long[]),
        1021 => typeof(float[]),
        1022 => typeof(double[]),
        1028 => typeof(uint[]),
        1115 => typeof(DateTime[]),
        1182 => typeof(DateOnly[]),
        1183 => typeof(TimeOnly[]),
        1185 or 1270 => typeof(DateTimeOffset[]),
        2951 => typeof(Guid[]),
        _ => PgInlineRanges.FieldType(typeOid) ?? typeof(object),
    };
}
