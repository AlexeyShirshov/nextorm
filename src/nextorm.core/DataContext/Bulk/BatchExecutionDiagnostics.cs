namespace NextORM.Core;

/// <summary>
/// Internal, inactive-by-default observation seam for the batch execution lifecycle.
/// When a test (via <c>InternalsVisibleTo</c>) opens a scope, the batch runner reports
/// acquisition of an executable and its completed release at the ownership boundary:
/// either returned to the executable cache (<c>Recycled</c>) or disposed after the
/// disposal actually ran. Production pays one AsyncLocal null check per batch call;
/// no public or protected API is added.
/// </summary>
internal static class BatchExecutionDiagnostics
{
    internal enum Stage
    {
        Acquired,
        Released,
    }

    /// <summary>
    /// One lifecycle observation. <paramref name="Executable"/> is the exact executable
    /// instance acquired by the call (identity is part of the contract),
    /// <paramref name="Recycled"/> distinguishes return-to-cache from disposal.
    /// </summary>
    internal readonly record struct Observation(Stage Stage, object Executable, bool Recycled);

    private static readonly AsyncLocal<Action<Observation>?> Listener = new();

    internal static IDisposable Observe(Action<Observation> listener)
    {
        ArgumentNullException.ThrowIfNull(listener);
        var previous = Listener.Value;
        Listener.Value = listener;
        return new Scope(previous);
    }

    internal static void OnAcquired(object executable)
        => Listener.Value?.Invoke(new Observation(Stage.Acquired, executable, false));

    internal static void OnReleased(object executable, bool recycled)
        => Listener.Value?.Invoke(new Observation(Stage.Released, executable, recycled));

    private sealed class Scope(Action<Observation>? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            Listener.Value = previous;
        }
    }
}
