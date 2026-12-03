using System.Globalization;
using Valkey.Glide;

namespace NextORM.Valkey;

internal static class GlideAggregate
{
    internal static async ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> Execute(
        GlideClient client, string index, string query, IReadOnlyList<string> stages, int offset, int count,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        cancellationToken.ThrowIfCancellationRequested();
        var arguments = new List<GlideString>(checked(6 + stages.Count)) { "FT.AGGREGATE", index, query };
        foreach (var stage in stages)
            arguments.Add(stage);
        arguments.Add("LIMIT");
        arguments.Add(offset.ToString(CultureInfo.InvariantCulture));
        arguments.Add(count.ToString(CultureInfo.InvariantCulture));

        var reply = await GlideCommand.Send(client, arguments, cancellationToken).ConfigureAwait(false);
        if (reply is not object?[] { Length: > 0 } entries || entries[0] is not long total ||
            total < 0 || entries.Length - 1 > count)
            throw new InvalidDataException("Invalid FT.AGGREGATE reply: unexpected result window or row layout.");

        // The header is protocol metadata, not a verified count of logical group rows.
        var rows = new IReadOnlyDictionary<string, object?>[entries.Length - 1];
        var budget = SearchPage.MaxReplyBytes;
        for (var i = 0; i < rows.Length; i++)
            rows[i] = SearchPage.ReadFields(entries[i + 1], ref budget);
        return rows;
    }
}
