namespace NextORM.Core;

/// <summary>
/// Internal observation seam for the mandatory-IR contract. It records the order of the three
/// boundaries every entry point must cross: the prepared command's IR becoming ready, the first plan
/// lookup/publication, and the start of execution. Production code only pays a null check; tests open
/// a scope and assert that no lookup or execution event can precede <see cref="Stage.IrReady"/>.
/// </summary>
internal static class QueryIrDiagnostics
{
    internal enum Stage
    {
        IrReady,
        PlanLookup,
        PlanPublish,
        ExecutionStarted,
    }

    internal readonly record struct Observation(
        Stage Stage,
        QueryCommand? Command,
        QueryAnalysis? Analysis,
        MutationCommand? Mutation = null,
        MutationAnalysis? MutationAnalysis = null,
        BulkInsertCommand? BulkInsert = null);

    private static readonly AsyncLocal<Action<Observation>?> Listener = new();

    internal static IDisposable Observe(Action<Observation> listener)
    {
        ArgumentNullException.ThrowIfNull(listener);
        var previous = Listener.Value;
        Listener.Value = listener;
        return new Scope(previous);
    }

    internal static void OnIrReady(QueryCommand command, QueryAnalysis analysis)
        => Listener.Value?.Invoke(new(Stage.IrReady, command, analysis));

    internal static void OnIrReady(MutationCommand command, MutationAnalysis analysis)
        => Listener.Value?.Invoke(new(Stage.IrReady, null, null, command, analysis));

    internal static void OnIrReady(BulkInsertCommand command, MutationAnalysis analysis)
        => Listener.Value?.Invoke(new(Stage.IrReady, null, null, null, analysis, command));

    internal static void OnPlanLookup(QueryCommand command, QueryAnalysis analysis)
        => Listener.Value?.Invoke(new(Stage.PlanLookup, command, analysis));

    internal static void OnPlanPublish(QueryCommand command)
        => Listener.Value?.Invoke(new(Stage.PlanPublish, command, null));

    internal static void OnExecutionStarted()
        => Listener.Value?.Invoke(new(Stage.ExecutionStarted, null, null));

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
