namespace NextORM.Valkey;

internal static class SearchWindows
{
    internal static async ValueTask<List<SearchRow>> Read(
        SearchRequest template,
        int limit,
        int windowSize,
        int maxResultWindow,
        int? nearest,
        Func<SearchRequest, CancellationToken, ValueTask<SearchPage>> execute,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(template.Offset);
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(windowSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxResultWindow);
        cancellationToken.ThrowIfCancellationRequested();

        var offset = template.Offset;
        var remaining = limit == 0 ? int.MaxValue : limit;
        if (nearest is int top)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(top);
            remaining = Math.Min(remaining, Math.Max(0, top - offset));
        }

        var rows = new List<SearchRow>();
        long payloadBytes = 0;
        while (remaining > 0)
        {
            var safeWindow = maxResultWindow - Math.Min(maxResultWindow, offset);
            if (safeWindow == 0)
                throw new NotSupportedException("FT.SEARCH cannot complete the result inside the configured server result window.");

            var count = Math.Min(safeWindow, Math.Min(windowSize, remaining));
            var page = await execute(template with { Offset = offset, Count = count }, cancellationToken)
                .ConfigureAwait(false);
            var actual = page.Rows.Count;
            if (actual > count)
                throw new InvalidDataException("FT.SEARCH returned more rows than the requested window.");

            if (actual == 0)
            {
                if (nearest is null && page.Total > offset)
                    throw new InvalidDataException("FT.SEARCH returned an empty window before its reported total.");
                break;
            }

            foreach (var row in page.Rows)
            {
                payloadBytes += row.Key.Length;
                foreach (var field in row.Fields.Values)
                    if (field is byte[] bytes)
                        payloadBytes += bytes.Length;
                if (payloadBytes > SearchPage.MaxReplyBytes)
                    throw new NotSupportedException("FT.SEARCH cannot complete within the provider materialization byte limit.");
                rows.Add(row);
            }
            offset += actual;
            remaining -= actual;
            if (nearest is null && offset >= page.Total)
                break;
        }

        return rows;
    }
}
