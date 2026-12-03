using Valkey.Glide;

namespace NextORM.Valkey;

internal static class GlideSearch
{
    internal static async ValueTask<SearchPage> Execute(
        GlideClient client, SearchRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var args = new List<GlideString>(Array.ConvertAll(request.ToArguments(), static arg => new GlideString(arg)));
        if (!request.Vector.IsEmpty)
        {
            args.Add("PARAMS");
            args.Add("2");
            args.Add("nextorm_vector");
            args.Add(new GlideString(request.Vector.ToArray()));
            args.Add("DIALECT");
            args.Add("2");
        }
        var reply = await GlideCommand.Send(client, args, cancellationToken).ConfigureAwait(false);
        if (reply is not object?[] entries)
            throw new InvalidDataException("Invalid FT.SEARCH reply: expected an array from the RESP2 connection.");

        var page = SearchPage.DecodeArray(entries, request.Count, request.Scores, request.NoContent);
        if (request.JsonFields.Count == 0)
            return page;
        foreach (var row in page.Rows)
            foreach (var alias in row.Fields.Keys)
                if (!request.Returns.Any(field => field.Alias == alias))
                    throw new InvalidDataException("FT.SEARCH returned an unexpected field in a JSON projection.");
        return await JsonSearchFields.Read(client, page, request.JsonFields, cancellationToken).ConfigureAwait(false);
    }
}
