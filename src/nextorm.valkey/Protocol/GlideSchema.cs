using Valkey.Glide;

namespace NextORM.Valkey;

internal static class GlideSchema
{
    internal static async ValueTask<ValkeyIndexSchema> Read(
        GlideClient client, string index, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var reply = await GlideCommand.Send(client, ["FT.INFO", index, "LOCAL"], cancellationToken)
                .ConfigureAwait(false);
            var schema = Decode(reply);
            var modules = await GlideCommand.Send(client, ["MODULE", "LIST"], cancellationToken)
                .ConfigureAwait(false);
            CheckModules(modules, schema);
            var config = await GlideCommand.Send(client, ["CONFIG", "GET", "search.max-nonvector-search-results-fetched"], cancellationToken)
                .ConfigureAwait(false);
            CheckBudget(config);
            var values = Fields(config);
            if (!uint.TryParse(Text(values, "search.max-nonvector-search-results-fetched"),
                System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var maxResults))
                throw InvalidReply();
            return schema with { SearchResultWindow = (int)Math.Min(10_000u, maxResults) };
        }
        catch (Exception ex) when (ex is InvalidDataException or global::Valkey.Glide.Errors.GlideException)
        {
            throw new InvalidOperationException(
                $"Valkey index '{index}': could not read FT.INFO. Check the index, Search version and ACL.");
        }
    }

    internal static void CheckModules(object? reply, ValkeyIndexSchema schema)
    {
        CheckBudget(reply);
        if (reply is not object?[] entries)
            throw InvalidReply();
        bool search = false, json = false;
        foreach (var raw in entries)
        {
            var module = Fields(raw);
            var name = Text(module, "name");
            if (Required(module, "ver") is not long version)
                throw InvalidReply();
            if (name.Equals("search", StringComparison.OrdinalIgnoreCase))
                search |= version >= 10300;
            if (name.Equals("ReJSON", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("json", StringComparison.OrdinalIgnoreCase))
                json |= version > 0;
        }
        if (!search || (schema.StorageKind == ValkeyStorageKind.Json && !json))
            throw new NotSupportedException(
                $"Valkey index '{schema.IndexName}' requires Search 1.3.0 or newer and the JSON module for JSON mappings.");
    }

    internal static ValkeyIndexSchema Decode(object? reply)
    {
        CheckBudget(reply);
        var info = Fields(reply);
        var definition = Fields(Required(info, "index_definition"));
        var storage = Text(definition, "key_type") switch
        {
            "HASH" => ValkeyStorageKind.Hash,
            "JSON" => ValkeyStorageKind.Json,
            _ => throw InvalidReply()
        };
        if (Required(info, "attributes") is not object?[] attributes)
            throw InvalidReply();

        var fields = new Dictionary<string, ValkeySchemaField>(attributes.Length, StringComparer.Ordinal);
        foreach (var attribute in attributes)
        {
            var row = Fields(attribute);
            var path = Text(row, "identifier");
            var kind = Text(row, "type") switch
            {
                "NUMERIC" => ValkeyFieldKind.Numeric,
                "TAG" => ValkeyFieldKind.Tag,
                "TEXT" => ValkeyFieldKind.Text,
                "VECTOR" => ValkeyFieldKind.Vector,
                _ => throw InvalidReply()
            };
            ValkeyTagOptions? tag = null;
            ValkeyVectorOptions? vector = null;
            if (kind == ValkeyFieldKind.Tag)
            {
                var separator = Text(row, "SEPARATOR");
                if (separator.Length > 1)
                    throw InvalidReply();
                tag = new(separator.Length == 0 ? null : separator[0], Text(row, "CASESENSITIVE") == "1",
                    separator.Length != 0 || (storage == ValkeyStorageKind.Json && path.Contains("[*]", StringComparison.Ordinal)));
            }
            if (kind == ValkeyFieldKind.Vector)
            {
                var vectorIndex = Fields(Required(row, "index"));
                var algorithm = Fields(Required(vectorIndex, "algorithm"));
                if (Required(vectorIndex, "dimensions") is not long dimension || dimension is < 1 or > int.MaxValue)
                    throw InvalidReply();
                vector = new((int)dimension, Text(vectorIndex, "distance_metric"), Text(algorithm, "name"),
                    Text(vectorIndex, "data_type"));
            }

            if (!fields.TryAdd(Text(row, "attribute"),
                new(path, kind, Loadable: true, Sortable: row.TryGetValue("SORTABLE", out var sortable)
                    && sortable is GlideString flag && flag.GetString() == "1", tag, vector)))
                throw InvalidReply();
        }
        return new(Text(info, "index_name"), storage, fields);
    }

    private static Dictionary<string, object?> Fields(object? value)
    {
        if (value is IDictionary<GlideString, object?> map)
        {
            var mapped = new Dictionary<string, object?>(map.Count, StringComparer.Ordinal);
            foreach (var item in map)
                if (!mapped.TryAdd(item.Key.GetString(), item.Value))
                    throw InvalidReply();
            return mapped;
        }
        if (value is not object?[] array || array.Length % 2 != 0)
            throw InvalidReply();
        var result = new Dictionary<string, object?>(array.Length / 2, StringComparer.Ordinal);
        for (var i = 0; i < array.Length; i += 2)
            if (array[i] is not GlideString key || !result.TryAdd(key.GetString(), array[i + 1]))
                throw InvalidReply();
        return result;
    }

    private static object? Required(Dictionary<string, object?> fields, string key) =>
        fields.TryGetValue(key, out var value) ? value : throw InvalidReply();

    private static string Text(Dictionary<string, object?> fields, string key) =>
        Required(fields, key) is GlideString value ? value.GetString() : throw InvalidReply();

    private static InvalidDataException InvalidReply() =>
        new("Invalid FT.INFO reply: missing or malformed index metadata.");

    // GLIDE has already received the reply. Bound provider work before allocating
    // lookup tables or transcoding any metadata field.
    private static void CheckBudget(object? reply)
    {
        var nodes = 16_384;
        var bytes = 4 * 1024 * 1024;
        Walk(reply, 0);

        void Walk(object? value, int depth)
        {
            if (depth > 16 || --nodes < 0)
                throw InvalidReply();
            switch (value)
            {
                case GlideString text:
                    var length = text.GetBytes().Length;
                    if (length > SearchPage.MaxFieldBytes || (bytes -= length) < 0)
                        throw InvalidReply();
                    break;
                case object?[] entries:
                    if (entries.Length > nodes)
                        throw InvalidReply();
                    foreach (var item in entries)
                        Walk(item, depth + 1);
                    break;
                case IDictionary<GlideString, object?> map:
                    if (map.Count > nodes / 2)
                        throw InvalidReply();
                    foreach (var (key, item) in map)
                    {
                        Walk(key, depth + 1);
                        Walk(item, depth + 1);
                    }
                    break;
                case null or long or double or bool:
                    break;
                default:
                    throw InvalidReply();
            }
        }
    }
}
