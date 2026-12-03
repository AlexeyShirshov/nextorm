using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace NextORM.Valkey;

internal static class ValkeyGrammar
{
    internal static string FieldName(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        foreach (var character in name)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '_')
                throw new ArgumentException("Expected an ASCII field alias containing only letters, digits, or underscores.", nameof(name));
        }

        return name;
    }

    internal static string Tag(string value) => EscapeLiteral(value, allowSpaces: true, escapeSpaces: true);

    internal static string Term(string value) => EscapeLiteral(value, allowSpaces: false, escapeSpaces: false);

    internal static string Phrase(string value) => "\"" + EscapeLiteral(value, allowSpaces: true, escapeSpaces: false) + "\"";

    internal static string Prefix(string value) => Term(value) + "*";

    internal static string Number(double value)
    {
        if (!double.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value), "Expected a finite NUMERIC value.");

        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    internal static string NumericRange(double? lower, bool lowerInclusive, double? upper, bool upperInclusive)
    {
        var start = lower.HasValue ? (lowerInclusive ? "" : "(") + Number(lower.Value) : "-inf";
        var end = upper.HasValue ? (upperInclusive ? "" : "(") + Number(upper.Value) : "+inf";
        return $"[{start} {end}]";
    }

    internal static byte[] VectorBytes(ReadOnlySpan<float> values, int dimension)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dimension);
        if (values.Length != dimension)
            throw new ArgumentException("Vector length must match the index dimension.", nameof(values));

        var bytes = new byte[checked(dimension * sizeof(float))];
        for (var i = 0; i < values.Length; i++)
        {
            if (!float.IsFinite(values[i]))
                throw new ArgumentException("Vector elements must be finite.", nameof(values));

            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(i * sizeof(float), sizeof(float)), values[i]);
        }

        return bytes;
    }

    private static string EscapeLiteral(string value, bool allowSpaces, bool escapeSpaces)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var literal = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (char.IsControl(character) || (char.IsWhiteSpace(character) && (!allowSpaces || character != ' ')))
                throw new ArgumentException("The literal contains unsupported whitespace or control characters.", nameof(value));

            if ((character == ' ' && escapeSpaces) ||
                (character is > ' ' and <= '~' && !char.IsAsciiLetterOrDigit(character) && character != '_'))
                literal.Append('\\');

            literal.Append(character);
        }

        return literal.ToString();
    }
}
