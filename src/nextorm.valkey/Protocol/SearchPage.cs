using System.Globalization;
using Valkey.Glide;

namespace NextORM.Valkey;

internal sealed record SearchRow(ReadOnlyMemory<byte> Key, double? Score, IReadOnlyDictionary<string, object?> Fields);

internal sealed record SearchPage(long Total, IReadOnlyList<SearchRow> Rows)
{
    internal const int MaxReplyBytes = 64 * 1024 * 1024;
    internal const int MaxFieldBytes = 1024 * 1024;
    private static readonly IReadOnlyDictionary<string, object?> EmptyFields =
        new Dictionary<string, object?>(StringComparer.Ordinal);

    internal static SearchPage DecodeArray(object?[] reply, int requested, bool scores, bool noContent)
    {
        if (reply.Length == 0 || reply[0] is not long total || total < 0 ||
            requested < 0)
            throw InvalidReply();

        if (reply is [_, Dictionary<GlideString, object?> documents])
            return DecodeDocuments(total, documents, requested, scores, noContent);

        var width = 1 + (scores ? 1 : 0) + (noContent ? 0 : 1);
        var payloadLength = reply.Length - 1;
        var count = payloadLength / width;
        if (payloadLength % width != 0 || count > requested)
            throw InvalidReply();

        var rows = new SearchRow[count];
        var offset = 1;
        var budget = MaxReplyBytes;
        for (var i = 0; i < rows.Length; i++)
        {
            if (reply[offset++] is not GlideString key)
                throw InvalidReply();
            Charge(ref budget, key);

            double? score = null;
            if (scores)
            {
                var raw = reply[offset++];
                if (raw is GlideString text)
                    Charge(ref budget, text);
                score = ReadScore(raw);
            }
            var fields = noContent ? EmptyFields : ReadFields(reply[offset++], ref budget);
            rows[i] = new SearchRow(key.GetBytes().ToArray(), score, fields);
        }

        return new SearchPage(total, rows);
    }

    // GLIDE normalizes the Valkey Search reply into an insertion-ordered document map.
    private static SearchPage DecodeDocuments(long total, Dictionary<GlideString, object?> documents,
        int requested, bool scores, bool noContent)
    {
        if (documents.Count > requested || documents.Count > total)
            throw InvalidReply();

        var rows = new SearchRow[documents.Count];
        var budget = MaxReplyBytes;
        var index = 0;
        foreach (var (key, document) in documents)
        {
            Charge(ref budget, key);
            double? score = null;
            var rawFields = document;
            if (scores)
            {
                if (document is not object?[] pair || pair is not [var rawScore, var fields])
                    throw InvalidReply();
                if (rawScore is GlideString text)
                    Charge(ref budget, text);
                score = ReadScore(rawScore);
                rawFields = fields;
            }

            if (rawFields is not Dictionary<GlideString, object?> fieldMap || (noContent && fieldMap.Count != 0))
                throw InvalidReply();
            rows[index++] = new SearchRow(key.GetBytes().ToArray(), score,
                noContent ? EmptyFields : ReadFields(fieldMap, ref budget));
        }
        return new SearchPage(total, rows);
    }

    internal static IReadOnlyDictionary<string, object?> ReadFields(object? reply, ref int budget)
    {
        if (reply is IDictionary<GlideString, object?> map)
        {
            if (map.Count > 1_024)
                throw InvalidReply();
            var mapped = new Dictionary<string, object?>(map.Count, StringComparer.Ordinal);
            foreach (var field in map)
                AddField(mapped, field.Key, field.Value, ref budget);
            return mapped;
        }
        if (reply is not object?[] entries || entries.Length > 2_048 || entries.Length % 2 != 0)
            throw InvalidReply();
        var fields = new Dictionary<string, object?>(entries.Length / 2, StringComparer.Ordinal);
        for (var i = 0; i < entries.Length; i += 2)
        {
            if (entries[i] is not GlideString field)
                throw InvalidReply();
            AddField(fields, field, entries[i + 1], ref budget);
        }

        return fields;
    }

    private static void AddField(Dictionary<string, object?> fields, GlideString field, object? value, ref int budget)
    {
        Charge(ref budget, field);
        if (value is GlideString bytes)
            Charge(ref budget, bytes);
        var payload = value switch
        {
            GlideString text => text.GetBytes().ToArray(),
            null or long or double or bool => value,
            _ => throw InvalidReply()
        };
        if (!fields.TryAdd(field.GetString(), payload))
            throw InvalidReply();
    }

    private static void Charge(ref int budget, GlideString field)
    {
        var length = field.GetBytes().Length;
        if (length > MaxFieldBytes || budget < length)
            throw new NotSupportedException("The Valkey reply exceeds the provider field or reply byte limit.");
        budget -= length;
    }

    private static double ReadScore(object? value)
    {
        var score = value switch
        {
            double number => number,
            GlideString text when double.TryParse(text.GetBytes(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => double.NaN
        };
        return double.IsFinite(score) ? score : throw InvalidReply();
    }

    private static InvalidDataException InvalidReply() =>
        new("Invalid FT.SEARCH reply: unexpected count, key, score or field layout.");
}
