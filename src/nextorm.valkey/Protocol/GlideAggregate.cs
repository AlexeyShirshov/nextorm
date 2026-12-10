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
        return DecodePage(reply, count);
    }

    internal static IReadOnlyList<IReadOnlyDictionary<string, object?>> DecodePage(object? reply, int count)
    {
        // GLIDE removes the wire-level page count and converts each output row to a field map.
        if (reply is not object?[] entries || entries.Length > count)
            throw new InvalidDataException("Invalid FT.AGGREGATE reply: unexpected result window or row layout.");

        var rows = new IReadOnlyDictionary<string, object?>[entries.Length];
        var budget = SearchPage.MaxReplyBytes;
        for (var i = 0; i < rows.Length; i++)
        {
            if (entries[i] is not IDictionary<GlideString, object?> row)
                throw new InvalidDataException("Invalid FT.AGGREGATE reply: unexpected result window or row layout.");
            rows[i] = SearchPage.ReadFields(row, ref budget);
        }
        return rows;
    }
}
