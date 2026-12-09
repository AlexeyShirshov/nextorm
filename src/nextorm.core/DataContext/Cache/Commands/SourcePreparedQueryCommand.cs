using System.Runtime.CompilerServices;

namespace NextORM.Core;

internal sealed class SourcePreparedQueryCommand<T>(
    DataContext owner,
    bool streaming,
    Func<CancellationToken, IAsyncEnumerable<T>> readAsync,
    Func<CancellationToken, IEnumerable<T>>? read = null) : IPreparedQueryCommand<T>
{
    internal IEnumerable<T> Read(IDataContext context, bool hasParameters, bool stream = false, CancellationToken token = default)
    {
        Check(context, hasParameters, stream);
        return read is null ? Blocking(readAsync(token), token) : read(token);
    }

    internal IAsyncEnumerable<T> ReadAsync(IDataContext context, bool hasParameters, CancellationToken token, bool stream = false)
    {
        Check(context, hasParameters, stream);
        return readAsync(token);
    }

    private void Check(IDataContext context, bool hasParameters, bool stream)
    {
        ObjectDisposedException.ThrowIf(owner.IsDisposed, owner);
        if (!ReferenceEquals(owner, context))
            throw new ArgumentException("Use the data context that prepared this query.", nameof(context));
        if (hasParameters)
            throw new NotSupportedException("This provider does not support positional query arguments. Capture local values in the query instead.");
        if (stream && !streaming)
            throw new InvalidOperationException("Use PrepareStreaming() to stream the results.");
    }

    private static IEnumerable<T> Blocking(IAsyncEnumerable<T> rows, CancellationToken token)
    {
        var iterator = rows.GetAsyncEnumerator(token);
        try
        {
            while (iterator.MoveNextAsync().AsTask().GetAwaiter().GetResult())
                yield return iterator.Current;
        }
        finally
        {
            iterator.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    internal static async IAsyncEnumerable<T> FromSynchronous(Func<CancellationToken, IEnumerable<T>> read,
        [EnumeratorCancellation] CancellationToken token)
    {
        foreach (var row in read(token))
            yield return row;
        await Task.CompletedTask.ConfigureAwait(false);
    }

    internal async Task<List<T>> ToListAsync(IDataContext context, bool hasParameters, CancellationToken token)
    {
        var rows = new List<T>();
        await foreach (var item in ReadAsync(context, hasParameters, token).ConfigureAwait(false))
            rows.Add(item);
        return rows;
    }

    internal async Task<T?> ReadValue(IDataContext context, bool hasParameters, CancellationToken token, bool single, bool required)
    {
        await using var rows = ReadAsync(context, hasParameters, token).GetAsyncEnumerator(token);
        if (!await rows.MoveNextAsync().ConfigureAwait(false))
            return required ? throw new InvalidOperationException("Sequence contains no elements.") : default;
        var result = rows.Current;
        if (single && await rows.MoveNextAsync().ConfigureAwait(false))
            throw new InvalidOperationException("Sequence contains more than one element.");
        return result;
    }
}
