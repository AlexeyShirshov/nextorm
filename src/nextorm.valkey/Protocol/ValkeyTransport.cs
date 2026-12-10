using Valkey.Glide;

namespace NextORM.Valkey;

internal interface IValkeyTransport
{
    ValueTask<ValkeyIndexSchema> Schema(string index, CancellationToken cancellationToken);
    ValueTask<SearchPage> Search(SearchRequest request, CancellationToken cancellationToken);
    ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> Aggregate(
        string index, string query, IReadOnlyList<string> stages, int offset, int count, CancellationToken cancellationToken);
}

internal sealed class GlideTransport(GlideClient client) : IValkeyTransport
{
    public ValueTask<ValkeyIndexSchema> Schema(string index, CancellationToken cancellationToken) =>
        GlideSchema.Read(client, index, cancellationToken);

    public async ValueTask<SearchPage> Search(SearchRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await GlideSearch.Execute(client, request, cancellationToken).ConfigureAwait(false);
        }
        catch (global::Valkey.Glide.Errors.GlideException)
        {
            throw new IOException($"FT.SEARCH failed on Valkey index '{request.Index}'. Check server availability, permissions and Search capabilities.");
        }
    }

    public async ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> Aggregate(
        string index, string query, IReadOnlyList<string> stages, int offset, int count, CancellationToken cancellationToken)
    {
        try
        {
            return await GlideAggregate.Execute(client, index, query, stages, offset, count, cancellationToken).ConfigureAwait(false);
        }
        catch (global::Valkey.Glide.Errors.GlideException)
        {
            throw new IOException($"FT.AGGREGATE failed on Valkey index '{index}'. Check server availability, permissions and Search capabilities.");
        }
    }
}
