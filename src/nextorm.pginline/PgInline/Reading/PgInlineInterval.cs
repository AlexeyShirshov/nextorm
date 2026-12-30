using System.Globalization;

namespace NextORM.Postgres;

internal static class PgInlineInterval
{
    public static TimeSpan Parse(string value)
    {
        var text = value.AsSpan();
        if (text.IsEmpty)
            throw InvalidInterval();
        if (text.SequenceEqual("0") || text.SequenceEqual("@ 0"))
            return TimeSpan.Zero;

        // Keep day and sub-day components signed independently. Accumulate before checking
        // the CLR range, since opposing PostgreSQL components can cancel.
        var ticks = text[0] switch
        {
            'P' => ParseIso(text[1..]),
            '@' when text.Length > 2 && text[1] == ' ' => ParseVerbose(text[2..]),
            _ => ParseClockStyle(text),
        };
        if (ticks != decimal.Truncate(ticks))
            throw InvalidInterval();
        return TimeSpan.FromTicks(checked((long)ticks));
    }

    private static decimal ParseClockStyle(ReadOnlySpan<char> text)
    {
        // SQL-standard mixed signs may include an explicit, zero year-month field.
        if (text.StartsWith("+0-0 ", StringComparison.Ordinal))
            text = text[5..];

        var separator = text.IndexOf(' ');
        if (separator < 0)
            return ParseClock(text);

        var day = text[..separator];
        var remainder = text[(separator + 1)..];
        var postgres = remainder.StartsWith("day", StringComparison.Ordinal);
        if (postgres)
        {
            remainder = remainder.StartsWith("days", StringComparison.Ordinal) ? remainder[4..] : remainder[3..];
            if (!remainder.IsEmpty && remainder[0] != ' ')
                throw InvalidInterval();
            if (!remainder.IsEmpty)
                remainder = remainder[1..];
        }

        var ticks = Integer(day) * TimeSpan.TicksPerDay;
        if (remainder.IsEmpty)
            return ticks;
        var clock = ParseClock(remainder);
        // SQL-standard output uses one leading sign when all components share it.
        return ticks + (!postgres && day[0] == '-' && remainder[0] is not ('+' or '-') ? -clock : clock);
    }

    private static decimal ParseClock(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
            throw InvalidInterval();
        var negative = text[0] == '-';
        if (text[0] is '+' or '-')
            text = text[1..];
        var colon = text.IndexOf(':');
        if (colon < 1)
            throw InvalidInterval();
        var hours = Unsigned(text[..colon]);
        text = text[(colon + 1)..];
        if (text.Length < 5 || text[2] != ':')
            throw InvalidInterval();
        var minutes = Unsigned(text[..2]);
        var seconds = Number(text[3..]);
        if (minutes >= 60 || seconds is < 0 or >= 60 || text[3] is '+' or '-')
            throw InvalidInterval();
        var ticks = hours * TimeSpan.TicksPerHour + minutes * TimeSpan.TicksPerMinute + seconds * TimeSpan.TicksPerSecond;
        return negative ? -ticks : ticks;
    }

    private static decimal ParseVerbose(ReadOnlySpan<char> text)
    {
        var ago = text.EndsWith(" ago", StringComparison.Ordinal);
        if (ago)
            text = text[..^4];
        decimal ticks = 0;
        while (!text.IsEmpty)
        {
            var separator = text.IndexOf(' ');
            if (separator < 1)
                throw InvalidInterval();
            var value = text[..separator];
            text = text[(separator + 1)..];
            separator = text.IndexOf(' ');
            var unit = separator < 0 ? text : text[..separator];
            ticks += unit switch
            {
                "day" or "days" => Integer(value) * TimeSpan.TicksPerDay,
                "hour" or "hours" => Integer(value) * TimeSpan.TicksPerHour,
                "min" or "mins" => Integer(value) * TimeSpan.TicksPerMinute,
                "sec" or "secs" => Number(value) * TimeSpan.TicksPerSecond,
                _ => throw InvalidInterval(),
            };
            text = separator < 0 ? [] : text[(separator + 1)..];
        }
        return ago ? -ticks : ticks;
    }

    private static decimal ParseIso(ReadOnlySpan<char> text)
    {
        decimal ticks = 0;
        var order = 0;
        while (!text.IsEmpty)
        {
            if (text[0] == 'T' && order < 2)
            {
                order = 2;
                text = text[1..];
            }
            var length = 0;
            while (length < text.Length && (text[length] is >= '0' and <= '9' or '-' or '+' or '.'))
                length++;
            if (length == 0 || length == text.Length)
                throw InvalidInterval();
            var (next, scale) = text[length] switch
            {
                'D' when order == 0 => (1, TimeSpan.TicksPerDay),
                'H' when order == 2 => (3, TimeSpan.TicksPerHour),
                'M' when order is 2 or 3 => (4, TimeSpan.TicksPerMinute),
                'S' when order is >= 2 and <= 4 => (5, TimeSpan.TicksPerSecond),
                _ => throw InvalidInterval(),
            };
            ticks += (next == 5 ? Number(text[..length]) : Integer(text[..length])) * scale;
            order = next;
            text = text[(length + 1)..];
        }
        return order == 0 ? throw InvalidInterval() : ticks;
    }

    private static decimal Unsigned(ReadOnlySpan<char> text) =>
        decimal.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);

    private static decimal Integer(ReadOnlySpan<char> text) =>
        decimal.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    private static decimal Number(ReadOnlySpan<char> text) =>
        decimal.Parse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

    private static FormatException InvalidInterval() =>
        new("The PostgreSQL interval cannot be read as a fixed TimeSpan duration.");
}
