using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using MongoDB.Bson;
using MongoDB.Driver;
using NextORM.Core;

namespace NextORM.MongoDB;

internal sealed partial class MongoDataContext
{
    private sealed record Prepared<T>(MongoDataContext Owner, MongoMapping Mapping, Expression? Condition,
        FindOptions<BsonDocument, BsonDocument> Options, Func<BsonDocument, T> Read) : IPreparedQueryCommand<T>;

    public FromExpression GetFrom(Type srcType, QueryCommand? queryCommand) => new(srcType);
    public void ResetPreparation(QueryCommand queryCommand) => queryCommand.ResetPreparation();

    public IPreparedQueryCommand<T> GetPreparedQueryCommand<T>(QueryCommand<T> queryCommand, bool createEnumerator, bool storeInCache, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        var mapping = MongoQuery.Validate(this, queryCommand);
        MongoPredicate.Translate(queryCommand.Condition, mapping);
        var options = MongoQuery.FindOptions(queryCommand, mapping, out Func<BsonDocument, T> read);
        return new Prepared<T>(this, mapping, queryCommand.Condition, options, read);
    }

    private Prepared<T> Check<T>(IPreparedQueryCommand<T> command, bool hasParameters)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return !hasParameters && command is Prepared<T> prepared && prepared.Owner == this ? prepared : throw MongoQuery.Unsupported();
    }

    private IAsyncCursor<BsonDocument> Open<T>(Prepared<T> prepared)
        => _database.GetCollection<BsonDocument>(prepared.Mapping.Collection)
            .FindSync(MongoPredicate.Translate(prepared.Condition, prepared.Mapping), prepared.Options);

    private Task<IAsyncCursor<BsonDocument>> Open<T>(Prepared<T> prepared, CancellationToken token)
        => _database.GetCollection<BsonDocument>(prepared.Mapping.Collection)
            .FindAsync(MongoPredicate.Translate(prepared.Condition, prepared.Mapping), prepared.Options, token);

    private IEnumerable<T> Stream<T>(Prepared<T> prepared)
    {
        using var cursor = Open(prepared);
        while (cursor.MoveNext())
            foreach (var document in cursor.Current)
                yield return prepared.Read(document);
    }

    private async IAsyncEnumerable<T> Stream<T>(Prepared<T> prepared, [EnumeratorCancellation] CancellationToken token)
    {
        using var cursor = await Open(prepared, token).ConfigureAwait(false);
        while (await cursor.MoveNextAsync(token).ConfigureAwait(false))
            foreach (var document in cursor.Current)
            {
                token.ThrowIfCancellationRequested();
                yield return prepared.Read(document);
            }
    }

    public IEnumerator<T> CreateEnumerator<T>(IPreparedQueryCommand<T> command, object[]? parameters)
        => Stream(Check(command, parameters is { Length: > 0 })).GetEnumerator();

    public IAsyncEnumerator<T> CreateAsyncEnumerator<T>(IPreparedQueryCommand<T> command, object[]? parameters, CancellationToken token)
        => Stream(Check(command, parameters is { Length: > 0 }), token).GetAsyncEnumerator();

    public async Task<IEnumerator<T>> CreateEnumeratorAsync<T>(IPreparedQueryCommand<T> command, object[]? parameters, CancellationToken token)
        => (await ToListAsync(command, parameters, token).ConfigureAwait(false)).GetEnumerator();

    public List<T> ToList<T>(IPreparedQueryCommand<T> command, ReadOnlySpan<object?> parameters)
        => Stream(Check(command, !parameters.IsEmpty)).ToList();

    public async Task<List<T>> ToListAsync<T>(IPreparedQueryCommand<T> command, object[]? parameters, CancellationToken token)
    {
        var results = new List<T>();
        await foreach (var item in Stream(Check(command, parameters is { Length: > 0 }), token).ConfigureAwait(false))
            results.Add(item);
        return results;
    }

    public T First<T>(IPreparedQueryCommand<T> command, ReadOnlySpan<object?> parameters)
        => Stream(Check(command, !parameters.IsEmpty)).First();
    public T? FirstOrDefault<T>(IPreparedQueryCommand<T> command, ReadOnlySpan<object?> parameters)
        => Stream(Check(command, !parameters.IsEmpty)).FirstOrDefault();
    public T Single<T>(IPreparedQueryCommand<T> command, ReadOnlySpan<object?> parameters)
        => Stream(Check(command, !parameters.IsEmpty)).Single();
    public T? SingleOrDefault<T>(IPreparedQueryCommand<T> command, ReadOnlySpan<object?> parameters)
        => Stream(Check(command, !parameters.IsEmpty)).SingleOrDefault();
    public T? ExecuteScalar<T>(IPreparedQueryCommand<T> command, ReadOnlySpan<object?> parameters, bool throwIfNull)
        => throwIfNull ? First(command, parameters) : FirstOrDefault(command, parameters);

    public async Task<T> FirstAsync<T>(IPreparedQueryCommand<T> command, object[]? parameters, CancellationToken token)
        => (await Cardinality(command, parameters, token, single: false, required: true).ConfigureAwait(false))!;
    public Task<T?> FirstOrDefaultAsync<T>(IPreparedQueryCommand<T> command, object[]? parameters, CancellationToken token)
        => Cardinality(command, parameters, token, single: false, required: false);
    public async Task<T> SingleAsync<T>(IPreparedQueryCommand<T> command, object[]? parameters, CancellationToken token)
        => (await Cardinality(command, parameters, token, single: true, required: true).ConfigureAwait(false))!;
    public Task<T?> SingleOrDefaultAsync<T>(IPreparedQueryCommand<T> command, object[]? parameters, CancellationToken token)
        => Cardinality(command, parameters, token, single: true, required: false);
    public Task<T?> ExecuteScalar<T>(IPreparedQueryCommand<T> command, object[]? parameters, bool throwIfNull, CancellationToken token)
        => Cardinality(command, parameters, token, single: false, required: throwIfNull);

    private async Task<T?> Cardinality<T>(IPreparedQueryCommand<T> command, object[]? parameters, CancellationToken token, bool single, bool required)
    {
        await using var rows = CreateAsyncEnumerator(command, parameters, token);
        if (!await rows.MoveNextAsync().ConfigureAwait(false))
            return required ? throw new InvalidOperationException("Sequence contains no elements.") : default;
        var result = rows.Current;
        if (single && await rows.MoveNextAsync().ConfigureAwait(false))
            throw new InvalidOperationException("Sequence contains more than one element.");
        return result;
    }
}
