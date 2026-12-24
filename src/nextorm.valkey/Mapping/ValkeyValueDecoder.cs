using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;
using NextORM.Core;

namespace NextORM.Valkey;

internal static class ValkeyValueDecoder
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal static string DecodeText(ReadOnlySpan<byte> raw) => Utf8.GetString(raw);

    internal static bool Supports(ValkeyFieldMapping field, Type modelType, ValkeyStorageKind storageKind)
    {
        var type = UnderlyingType(field.Converter?.ProviderType ?? modelType);
        if (field.Vector is { } vector)
        {
            return vector.Dimension > 0
                && !string.IsNullOrWhiteSpace(vector.Metric) && !string.IsNullOrWhiteSpace(vector.Algorithm)
                && string.Equals(vector.ElementType, "FLOAT32", StringComparison.OrdinalIgnoreCase)
                && (!field.Loadable || (vector.StoredPayload && field.Converter is null
                     && (type == typeof(float[]) || type == typeof(ReadOnlyMemory<float>) || type == typeof(Vector))));
        }

        if (field.Converter is not null && type != typeof(string) && type != typeof(byte[])
            && type != typeof(long) && type != typeof(double) && type != typeof(bool))
            return false;

        return field.Kind == ValkeyFieldKind.Numeric
            ? type == typeof(int) || type == typeof(long) || type == typeof(double)
                || type == typeof(decimal) || type == typeof(bool)
            : type == typeof(string) || type == typeof(bool)
                || (storageKind == ValkeyStorageKind.Hash && type == typeof(byte[]));
    }

    // A missing path is absent bytes; an explicit JSON null is the UTF-8 JSON literal null.
    internal static object? Decode(ValkeyStorageKind storageKind, ValkeyFieldMapping field, Type modelType,
        ReadOnlyMemory<byte>? raw)
    {
        var type = UnderlyingType(field.Converter?.ProviderType ?? modelType);
        object? value;
        if (raw is not { } data)
        {
            if (field.NullSemantics is not (ValkeyNullSemantics.HashAbsent or ValkeyNullSemantics.JsonMissing))
                throw new FormatException();
            value = null;
        }
        else if (storageKind == ValkeyStorageKind.Json)
        {
            if (data.Length > SearchPage.MaxFieldBytes)
                throw new FormatException();
            using var document = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 16 });
            var element = document.RootElement;
            value = element.ValueKind == JsonValueKind.Null
                ? field.NullSemantics == ValkeyNullSemantics.JsonNull ? null : throw new FormatException()
                : DecodeJson(field, type, element);
        }
        else if (field.Vector is { } vector)
        {
            value = WrapVector(type, DecodeBlob(data.Span, vector.Dimension));
        }
        else
        {
            value = type == typeof(byte[]) ? data.ToArray() : DecodeScalar(type, DecodeText(data.Span));
        }

        return field.Converter is { } converter && (value is not null || converter.ConvertsNulls)
            ? converter.ConvertFromProvider(value) : value;
    }

    internal static object? DecodeAggregateText(ValkeyFieldMapping field, Type modelType, ReadOnlySpan<byte> raw)
    {
        if (raw.Length > SearchPage.MaxFieldBytes)
            throw new FormatException();
        var value = DecodeScalar(UnderlyingType(field.Converter?.ProviderType ?? modelType), DecodeText(raw));
        return field.Converter is { } converter ? converter.ConvertFromProvider(value) : value;
    }

    internal static object ConvertComputed(double value, Type destinationType)
    {
        if (!double.IsFinite(value))
            throw new OverflowException("Non-finite Valkey computed numeric result.");
        var type = UnderlyingType(destinationType);
        if (type == typeof(double))
            return value;
        if (type == typeof(int))
            return checked((int)value);
        if (type == typeof(long))
            return checked((long)value);
        if (type == typeof(decimal))
            return checked((decimal)value);
        throw new NotSupportedException("Unsupported Valkey computed numeric projection type.");
    }

    private static object DecodeJson(ValkeyFieldMapping field, Type type, JsonElement element)
    {
        if (field.Vector is { } vector)
        {
            if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() != vector.Dimension)
                throw new FormatException();
            var result = new float[vector.Dimension];
            var index = 0;
            foreach (var component in element.EnumerateArray())
            {
                if (component.ValueKind != JsonValueKind.Number || !component.TryGetSingle(out var value)
                    || !float.IsFinite(value))
                    throw new FormatException();
                result[index++] = value;
            }
            return WrapVector(type, result);
        }

        return element.ValueKind switch
        {
            JsonValueKind.String when field.Kind != ValkeyFieldKind.Numeric => DecodeScalar(type, element.GetString()!),
            JsonValueKind.Number when field.Kind == ValkeyFieldKind.Numeric => DecodeScalar(type, element.GetRawText()),
            JsonValueKind.True or JsonValueKind.False when type == typeof(bool) => element.GetBoolean(),
            _ => throw new FormatException()
        };
    }

    private static object DecodeScalar(Type type, string text)
    {
        if (type == typeof(string))
            return text;
        if (type == typeof(int))
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer)
                ? integer : (int)ParseIntegral(text);
        if (type == typeof(long))
            return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var longInteger)
                ? longInteger : (long)ParseIntegral(text);
        if (type == typeof(decimal))
            return decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
        if (type == typeof(double))
        {
            var value = double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
            return double.IsFinite(value) ? value : throw new FormatException();
        }
        if (type == typeof(bool))
        {
            return text switch
            {
                "1" => true,
                "0" => false,
                _ => bool.Parse(text)
            };
        }
        throw new FormatException();
    }

    // Server NUMERIC values are doubles: integral text may arrive as "10.0" or "1e2" (JSON numbers
    // also use exponent form). Accept only integral values within decimal precision; the checked
    // cast by the caller then enforces the int/long range (OverflowException is a decode failure).
    private static decimal ParseIntegral(string text)
    {
        if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            || decimal.Truncate(number) != number)
            throw new FormatException();
        return number;
    }

    private static float[] DecodeBlob(ReadOnlySpan<byte> data, int dimension)
    {
        if (data.Length % sizeof(float) != 0 || data.Length / sizeof(float) != dimension)
            throw new FormatException();
        var result = new float[dimension];
        for (var i = 0; i < result.Length; i++)
        {
            var value = BinaryPrimitives.ReadSingleLittleEndian(data[(i * sizeof(float))..]);
            if (!float.IsFinite(value))
                throw new FormatException();
            result[i] = value;
        }
        return result;
    }

    private static object WrapVector(Type type, float[] values)
    {
        if (type == typeof(float[]))
            return values;
        if (type == typeof(Vector))
            return new Vector(values);
        return new ReadOnlyMemory<float>(values);
    }

    private static Type UnderlyingType(Type type) => Nullable.GetUnderlyingType(type) ?? type;
}
