using System.Collections;

namespace NextORM.Core;

internal static class InMemoryPaging
{
    internal static IAsyncEnumerator<T> Apply<T>(IAsyncEnumerator<T> source, Paging paging)
    {
        if (paging.IsEmpty)
            return source;

        return source is IEnumerator<T> sync
            ? new SyncPage<T>(source, sync, paging)
            : new AsyncPage<T>(source, paging);
    }

    private class AsyncPage<T>(IAsyncEnumerator<T> source, Paging paging) : IAsyncEnumerator<T>
    {
        protected int Offset = paging.Offset;
        protected int Remaining = paging.Limit > 0 ? paging.Limit : -1;

        public T Current => source.Current;
        public ValueTask DisposeAsync() => source.DisposeAsync();

        public async ValueTask<bool> MoveNextAsync()
        {
            if (Remaining == 0)
                return false;

            while (Offset > 0)
            {
                if (!await source.MoveNextAsync().ConfigureAwait(false))
                    return false;
                Offset--;
            }

            if (!await source.MoveNextAsync().ConfigureAwait(false))
                return false;

            if (Remaining > 0)
                Remaining--;
            return true;
        }
    }

    private sealed class SyncPage<T>(IAsyncEnumerator<T> source, IEnumerator<T> sync, Paging paging)
        : AsyncPage<T>(source, paging), IEnumerator<T>
    {
        object? IEnumerator.Current => Current;

        public bool MoveNext()
        {
            if (Remaining == 0)
                return false;

            while (Offset > 0)
            {
                if (!sync.MoveNext())
                    return false;
                Offset--;
            }

            if (!sync.MoveNext())
                return false;

            if (Remaining > 0)
                Remaining--;
            return true;
        }

        public void Reset() => throw new NotSupportedException();
        public void Dispose() => sync.Dispose();
    }
}
