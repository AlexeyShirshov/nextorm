using System.Collections;
using System.Runtime.CompilerServices;
using NextORM.Core;

namespace NextORM.Valkey;

public sealed partial class ValkeyDataContext
{
    IAsyncEnumerator<TResult> IRowReaderFactory.CreateAsyncEnumerator<TResult>(
        IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params, CancellationToken cancellationToken)
        => ReadChecked(preparedQueryCommand, @params, cancellationToken).GetAsyncEnumerator();

    IEnumerator<TResult> IRowReaderFactory.CreateEnumerator<TResult>(
        IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params)
        => ReadChecked(preparedQueryCommand, @params).ToBlockingEnumerable().GetEnumerator();

    IAsyncEnumerable<TResult> IRowReaderFactory.GetAsyncEnumerable<TResult>(
        IPreparedQueryCommand<TResult> preparedCommand, CancellationToken cancellationToken, params object[] @params)
        => ReadChecked(preparedCommand, @params, cancellationToken);

    async Task<IEnumerator<TResult>> IRowReaderFactory.CreateEnumeratorAsync<TResult>(
        IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params, CancellationToken cancellationToken)
    {
        var rows = ReadChecked(preparedQueryCommand, @params, cancellationToken).GetAsyncEnumerator();
        try
        {
            var hasFirst = await rows.MoveNextAsync().ConfigureAwait(false);
            return new InitializedEnumerator<TResult>(rows, hasFirst);
        }
        catch
        {
            await rows.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    List<TResult> IQueryExecutor.ToList<TResult>(
        IPreparedQueryCommand<TResult> preparedQueryCommand, ReadOnlySpan<object?> @params)
        => Materialize(preparedQueryCommand, @params.ToArray(), CancellationToken.None).GetAwaiter().GetResult();

    Task<List<TResult>> IQueryExecutor.ToListAsync<TResult>(
        IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params, CancellationToken cancellationToken)
        => Materialize(preparedQueryCommand, @params, cancellationToken);

    TResult? IQueryExecutor.ExecuteScalar<TResult>(
        IPreparedQueryCommand<TResult> preparedQueryCommand, ReadOnlySpan<object?> @params, bool throwIfNull)
        where TResult : default
        => Scalar(preparedQueryCommand, @params.ToArray(), throwIfNull, CancellationToken.None).GetAwaiter().GetResult();

    Task<TResult?> IQueryExecutor.ExecuteScalar<TResult>(
        IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params, bool throwIfNull, CancellationToken cancellationToken)
        where TResult : default
        => Scalar(preparedQueryCommand, @params, throwIfNull, cancellationToken);

    TResult IQueryExecutor.First<TResult>(
        IPreparedQueryCommand<TResult> preparedQueryCommand, ReadOnlySpan<object?> @params)
        => ReadTerminal(preparedQueryCommand, @params.ToArray(), false, false, CancellationToken.None).GetAwaiter().GetResult()!;

    async Task<TResult> IQueryExecutor.FirstAsync<TResult>(
        IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params, CancellationToken cancellationToken)
        => (await ReadTerminal(preparedQueryCommand, @params, false, false, cancellationToken).ConfigureAwait(false))!;

    TResult? IQueryExecutor.FirstOrDefault<TResult>(
        IPreparedQueryCommand<TResult> preparedQueryCommand, ReadOnlySpan<object?> @params)
        where TResult : default
        => ReadTerminal(preparedQueryCommand, @params.ToArray(), true, false, CancellationToken.None).GetAwaiter().GetResult();

    Task<TResult?> IQueryExecutor.FirstOrDefaultAsync<TResult>(
        IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params, CancellationToken cancellationToken)
        where TResult : default
        => ReadTerminal(preparedQueryCommand, @params, true, false, cancellationToken);

    TResult IQueryExecutor.Single<TResult>(
        IPreparedQueryCommand<TResult> preparedQueryCommand, ReadOnlySpan<object?> @params)
        => ReadTerminal(preparedQueryCommand, @params.ToArray(), false, true, CancellationToken.None).GetAwaiter().GetResult()!;

    async Task<TResult> IQueryExecutor.SingleAsync<TResult>(
        IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params, CancellationToken cancellationToken)
        => (await ReadTerminal(preparedQueryCommand, @params, false, true, cancellationToken).ConfigureAwait(false))!;

    TResult? IQueryExecutor.SingleOrDefault<TResult>(
        IPreparedQueryCommand<TResult> preparedQueryCommand, ReadOnlySpan<object?> @params)
        where TResult : default
        => ReadTerminal(preparedQueryCommand, @params.ToArray(), true, true, CancellationToken.None).GetAwaiter().GetResult();

    Task<TResult?> IQueryExecutor.SingleOrDefaultAsync<TResult>(
        IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params, CancellationToken cancellationToken)
        where TResult : default
        => ReadTerminal(preparedQueryCommand, @params, true, true, cancellationToken);

    private async Task<List<TResult>> Materialize<TResult>(
        IPreparedQueryCommand<TResult> prepared, object?[]? args, CancellationToken cancellationToken)
    {
        var list = new List<TResult>();
        await foreach (var row in ReadChecked(prepared, args, cancellationToken).ConfigureAwait(false))
            list.Add(row);
        return list;
    }

    private async Task<TResult?> Scalar<TResult>(
        IPreparedQueryCommand<TResult> prepared, object?[]? args, bool throwIfNull, CancellationToken cancellationToken)
    {
        var result = await ReadTerminal(prepared, args, !throwIfNull, false, cancellationToken).ConfigureAwait(false);
        if (result is null && throwIfNull)
            throw new InvalidOperationException("The Valkey scalar query returned null.");
        return result;
    }

    private async Task<TResult?> ReadTerminal<TResult>(
        IPreparedQueryCommand<TResult> prepared, object?[]? args, bool allowEmpty, bool single, CancellationToken cancellationToken)
    {
        var rows = ReadChecked(prepared, args, cancellationToken).GetAsyncEnumerator();
        await using (rows.ConfigureAwait(false))
        {
            if (!await rows.MoveNextAsync().ConfigureAwait(false))
                return allowEmpty ? default : throw new InvalidOperationException("Sequence contains no elements.");

            var result = rows.Current;
            if (single && await rows.MoveNextAsync().ConfigureAwait(false))
                throw new InvalidOperationException("Sequence contains more than one element.");
            return result;
        }
    }

    private async IAsyncEnumerable<TResult> ReadChecked<TResult>(
        IPreparedQueryCommand<TResult> prepared, object?[]? args, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(prepared);
        cancellationToken.ThrowIfCancellationRequested();
        await foreach (var row in Read(prepared, args, cancellationToken).ConfigureAwait(false))
            yield return row;
    }

    private sealed class InitializedEnumerator<TResult>(IAsyncEnumerator<TResult> rows, bool hasFirst) : IEnumerator<TResult>
    {
        private bool _firstPending = hasFirst;
        private bool _finished = !hasFirst;
        private bool _disposed;

        public TResult Current => rows.Current;
        object? IEnumerator.Current => Current;

        public bool MoveNext()
        {
            if (_finished)
                return false;
            if (_firstPending)
            {
                _firstPending = false;
                return true;
            }

            var next = rows.MoveNextAsync();
            _finished = !(next.IsCompletedSuccessfully ? next.Result : next.AsTask().GetAwaiter().GetResult());
            return !_finished;
        }

        public void Reset() => throw new NotSupportedException();

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            _finished = true;
            var dispose = rows.DisposeAsync();
            if (!dispose.IsCompletedSuccessfully)
                dispose.AsTask().GetAwaiter().GetResult();
            else
                dispose.GetAwaiter().GetResult();
        }
    }
}
