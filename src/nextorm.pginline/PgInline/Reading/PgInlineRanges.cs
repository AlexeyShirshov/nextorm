using System.Globalization;
using NextORM.Core;

namespace NextORM.Postgres;

internal static class PgInlineRanges
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    internal static object Read(uint oid, string text) => oid switch
    {
        3904 => Parse<int>(text, Integer),
        3906 => Parse<decimal>(text, Numeric),
        3908 => Parse<DateTime>(text, Timestamp),
        3910 => Parse<DateTimeOffset>(text, TimestampWithZone),
        3912 => Parse<DateOnly>(text, Date),
        3926 => Parse<long>(text, BigInteger),
        4451 => ParseMany<int>(text, Integer),
        4532 => ParseMany<decimal>(text, Numeric),
        4533 => ParseMany<DateTime>(text, Timestamp),
        4534 => ParseMany<DateTimeOffset>(text, TimestampWithZone),
        4535 => ParseMany<DateOnly>(text, Date),
        4536 => ParseMany<long>(text, BigInteger),
        _ => throw new ArgumentOutOfRangeException(nameof(oid)),
    };

    internal static Type? FieldType(uint oid) => oid switch
    {
        3904 => typeof(Range<int>),
        3906 => typeof(Range<decimal>),
        3908 => typeof(Range<DateTime>),
        3910 => typeof(Range<DateTimeOffset>),
        3912 => typeof(Range<DateOnly>),
        3926 => typeof(Range<long>),
        4451 => typeof(Range<int>[]),
        4532 => typeof(Range<decimal>[]),
        4533 => typeof(Range<DateTime>[]),
        4534 => typeof(Range<DateTimeOffset>[]),
        4535 => typeof(Range<DateOnly>[]),
        4536 => typeof(Range<long>[]),
        _ => null,
    };

    private delegate T ParseBound<T>(ReadOnlySpan<char> text);

    private static Range<T> Parse<T>(ReadOnlySpan<char> text, ParseBound<T> parseBound)
        where T : struct, IComparable<T>
    {
        if (text.SequenceEqual("empty"))
            return Range<T>.Empty;
        if (text.Length < 3 || text[0] is not ('[' or '(') || text[^1] is not (']' or ')'))
            throw InvalidRange();

        var bounds = text[1..^1];
        var separator = FindUnquoted(bounds, ',');
        if (separator < 0)
            throw InvalidRange();

        var lower = bounds[..separator];
        var upper = bounds[(separator + 1)..];
        return new Range<T>(
            lower.IsEmpty ? null : ParseValue(lower, parseBound),
            upper.IsEmpty ? null : ParseValue(upper, parseBound),
            text[0] == '[', text[^1] == ']', lower.IsEmpty, upper.IsEmpty, isEmpty: false);
    }

    private static Range<T>[] ParseMany<T>(ReadOnlySpan<char> text, ParseBound<T> parseBound)
        where T : struct, IComparable<T>
    {
        if (text.Length < 2 || text[0] != '{' || text[^1] != '}')
            throw InvalidRange();

        var remaining = text[1..^1];
        if (remaining.IsEmpty)
            return [];

        var ranges = new List<Range<T>>();
        while (true)
        {
            var end = FindUnquoted(remaining, ')', ']');
            if (end < 0)
                throw InvalidRange();
            ranges.Add(Parse(remaining[..(end + 1)], parseBound));
            remaining = remaining[(end + 1)..];
            if (remaining.IsEmpty)
                return [.. ranges];
            if (remaining[0] != ',')
                throw InvalidRange();
            remaining = remaining[1..];
        }
    }

    private static int FindUnquoted(ReadOnlySpan<char> text, char first, char? second = null)
    {
        var quoted = false;
        for (var index = 0; index < text.Length; index++)
        {
            var c = text[index];
            if (c == '\\')
                index++;
            else if (c == '"')
                quoted = !quoted;
            else if (!quoted && (c == first || c == second))
                return index;
        }
        return -1;
    }

    private static T ParseValue<T>(ReadOnlySpan<char> text, ParseBound<T> parseBound)
    {
        // PostgreSQL output quotes timestamp bounds and escapes embedded quote/backslash.
        if (text[0] != '"')
            return parseBound(text);
        if (text.Length < 2 || text[^1] != '"')
            throw InvalidRange();
        text = text[1..^1];
        if (text.IndexOf('\\') < 0)
            return parseBound(text);

        var unescaped = new char[text.Length];
        var count = 0;
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == '\\' && ++index == text.Length)
                throw InvalidRange();
            unescaped[count++] = text[index];
        }
        return parseBound(unescaped.AsSpan(0, count));
    }

    private static int Integer(ReadOnlySpan<char> text) => int.Parse(text, NumberStyles.Integer, Invariant);
    private static long BigInteger(ReadOnlySpan<char> text) => long.Parse(text, NumberStyles.Integer, Invariant);
    private static decimal Numeric(ReadOnlySpan<char> text) => decimal.Parse(text, NumberStyles.Float, Invariant);

    // A temporal infinity is a bound value (as on the default Npgsql path), not an omitted bound.
    private static DateOnly Date(ReadOnlySpan<char> text) => text switch
    {
        "-infinity" => DateOnly.MinValue,
        "infinity" => DateOnly.MaxValue,
        _ => DateOnly.ParseExact(text, "yyyy-MM-dd", Invariant),
    };

    private static DateTime Timestamp(ReadOnlySpan<char> text) => text switch
    {
        "-infinity" => DateTime.MinValue,
        "infinity" => DateTime.MaxValue,
        _ => DateTime.Parse(text, Invariant, DateTimeStyles.None),
    };

    private static DateTimeOffset TimestampWithZone(ReadOnlySpan<char> text) => text switch
    {
        "-infinity" => DateTimeOffset.MinValue,
        "infinity" => DateTimeOffset.MaxValue,
        _ => DateTimeOffset.Parse(text, Invariant, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal),
    };

    private static FormatException InvalidRange() => new("Invalid PostgreSQL range text.");
}
