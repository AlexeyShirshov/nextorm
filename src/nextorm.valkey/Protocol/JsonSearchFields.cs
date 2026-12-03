using System.Text;
using System.Text.Json;
using Valkey.Glide;

namespace NextORM.Valkey;

internal static class JsonSearchFields
{
    internal static void Validate(IReadOnlyList<(string Path, string Alias)> fields)
    {
        if (fields.Count > 128 || fields.Any(field => field.Path.Length is < 3 or > 1024 ||
            field.Path.AsSpan().IndexOfAny("*?,:") >= 0 || field.Path.Contains("..", StringComparison.Ordinal)))
            throw new NotSupportedException("Valkey JSON projections require bounded, field-specific paths.");
    }

    internal static async ValueTask<SearchPage> Read(GlideClient client, SearchPage page,
        IReadOnlyList<(string Path, string Alias)> fields, CancellationToken cancellationToken)
    {
        var paths = fields.Select(field => field.Path).Distinct(StringComparer.Ordinal).ToArray();
        var args = new GlideString[2 + paths.Length];
        args[0] = "JSON.GET";
        for (var i = 0; i < paths.Length; i++)
            args[i + 2] = paths[i];

        var rows = new SearchRow[page.Rows.Count];
        var budget = SearchPage.MaxReplyBytes;
        for (var i = 0; i < rows.Length; i++)
        {
            var hit = page.Rows[i];
            args[1] = new GlideString(hit.Key.ToArray());
            var reply = await GlideCommand.Send(client, args, cancellationToken).ConfigureAwait(false);
            rows[i] = Decode(hit, reply, paths, fields, ref budget);
        }
        return page with { Rows = rows };
    }

    internal static SearchRow Decode(SearchRow hit, object? reply, string[] paths,
        IReadOnlyList<(string Path, string Alias)> fields, ref int budget)
    {
        if (reply is null)
            throw new IOException("A Valkey search hit disappeared before its JSON fields could be read.");
        if (reply is not GlideString json)
            throw Malformed();
        var bytes = json.GetBytes();
        if (bytes.Length > SearchPage.MaxFieldBytes || bytes.Length > budget)
            throw new NotSupportedException("Valkey JSON field hydration exceeded its byte budget.");
        budget -= bytes.Length;

        var values = new Dictionary<string, byte[]?>(paths.Length, StringComparer.Ordinal);
        try
        {
            using var doc = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 18 });
            var root = doc.RootElement;
            if (paths.Length == 1)
                values.Add(paths[0], ReadMatch(root));
            else
            {
                if (root.ValueKind != JsonValueKind.Object)
                    throw Malformed();
                foreach (var field in root.EnumerateObject())
                    if (Array.IndexOf(paths, field.Name) < 0 || !values.TryAdd(field.Name, ReadMatch(field.Value)))
                        throw Malformed();
                if (values.Count != paths.Length)
                    throw Malformed();
            }
        }
        catch (JsonException)
        {
            throw Malformed();
        }

        // A valid hit remains in its original slot. There is no snapshot: valid fields
        // reflect the read by key, and absent documents or invalid fields fail the query.
        var result = new Dictionary<string, object?>(hit.Fields, StringComparer.Ordinal);
        foreach (var (path, alias) in fields)
        {
            if (result.ContainsKey(alias))
                throw Malformed();
            if (values[path] is { } value)
                result.Add(alias, value);
        }
        return hit with { Fields = result };
    }

    private static byte[]? ReadMatch(JsonElement matches)
    {
        if (matches.ValueKind != JsonValueKind.Array)
            throw Malformed();
        return matches.GetArrayLength() switch
        {
            0 => null,
            1 => Encoding.UTF8.GetBytes(matches[0].GetRawText()),
            _ => throw new InvalidDataException("Valkey JSON projection returned multiple matches for a single field.")
        };
    }

    private static InvalidDataException Malformed() => new("Invalid Valkey JSON projection reply.");
}
