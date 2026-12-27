using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// Internal observation seam for the mandatory-IR contract. It records the order of the three
/// boundaries every entry point must cross: the prepared command's IR becoming ready, the first plan
/// lookup/publication, and the start of execution. Production code only pays a null check; tests open
/// a scope and assert that no lookup or execution event can precede <see cref="Stage.IrReady"/>.
/// <para>
/// The same seam records the single preparation traversal (#535): every source expression node
/// occurrence visited by the unified preparer traversal is reported together with its clause label.
/// The listener is test-only; production pays one null check per visited node.
/// </para>
/// </summary>
internal static class QueryIrDiagnostics
{
    internal enum ExpressionVisitKind
    {
        Source,
        Derived,
    }

    internal readonly record struct ExpressionVisit(
        string Clause,
        Expression Node,
        int Sequence,
        ExpressionVisitKind Kind = ExpressionVisitKind.Source);

    internal enum Stage
    {
        IrReady,
        PlanLookup,
        PlanPublish,
        ExecutionStarted,
        DecodedSqlCallEmitted,
        DecodedSqlPredicateEmitted,
        DecodedSqlOuterMarkerEmitted,
        DecodedSqlDerivedColumnEmitted,
        InMemoryCorrelatedSortKey,
        InMemoryCorrelatedPlanLookup,
        InMemoryCorrelatedPlanPublish,
        InMemoryCorrelatedPlanBuild,
        InMemoryCorrelatedScalarUse,
        InMemoryOuterDescriptorLookup,
        InMemoryOuterDescriptorPublish,
        InMemoryOuterDescriptorBuild,
        InMemoryCorrelatedSortInnerIr,
        InMemoryIndependentSortIrKey,
    }

    internal readonly record struct Observation(
        Stage Stage,
        QueryCommand? Command,
        QueryAnalysis? Analysis,
        MutationCommand? Mutation = null,
        MutationAnalysis? MutationAnalysis = null,
        BulkInsertCommand? BulkInsert = null);

    private static readonly AsyncLocal<Action<Observation>?> Listener = new();
    private static readonly AsyncLocal<Action<ExpressionVisit>?> VisitListener = new();
    private static readonly AsyncLocal<int> DerivedVisitDepth = new();
    private static int _visitSequence;

    internal static IDisposable Observe(Action<Observation> listener)
    {
        ArgumentNullException.ThrowIfNull(listener);
        var previous = Listener.Value;
        Listener.Value = listener;
        return new Scope(previous);
    }

    internal static IDisposable ObserveExpressionVisits(Action<ExpressionVisit> listener)
    {
        ArgumentNullException.ThrowIfNull(listener);
        var previous = VisitListener.Value;
        VisitListener.Value = listener;
        Interlocked.Exchange(ref _visitSequence, 0);
        return new VisitScope(previous);
    }

    internal static bool HasExpressionVisitListener => VisitListener.Value is not null;

    /// <summary>
    /// Marks expression visits recorded inside the returned scope as derived (preparation-created or
    /// secondary emission trees, or the preparation of an applied child command) rather than authored
    /// source positions of the command whose fresh preparation is being observed. Nested scopes are
    /// supported; production with no visit listener pays one null check and no scope allocation.
    /// </summary>
    internal static IDisposable BeginDerivedVisits()
    {
        if (VisitListener.Value is null)
            return NoopScope.Instance;

        var previous = DerivedVisitDepth.Value;
        DerivedVisitDepth.Value = previous + 1;
        return new DerivedVisitScope(previous);
    }

    internal static void OnExpressionVisit(string clause, Expression node)
    {
        if (VisitListener.Value is not { } listener)
            return;

        var sequence = Interlocked.Increment(ref _visitSequence);
        var kind = DerivedVisitDepth.Value > 0 ? ExpressionVisitKind.Derived : ExpressionVisitKind.Source;
        listener(new ExpressionVisit(clause, node, sequence, kind));
    }

    internal static void OnIrReady(QueryCommand command, QueryAnalysis analysis)
        => Listener.Value?.Invoke(new(Stage.IrReady, command, analysis));

    internal static void OnDecodedSqlCallEmitted(QueryCommand command, QueryAnalysis analysis)
        => Listener.Value?.Invoke(new(Stage.DecodedSqlCallEmitted, command, analysis));

    internal static void OnDecodedSqlPredicateEmitted(QueryCommand command, QueryAnalysis analysis)
        => Listener.Value?.Invoke(new(Stage.DecodedSqlPredicateEmitted, command, analysis));

    internal static void OnDecodedSqlOuterMarkerEmitted(QueryCommand command, QueryAnalysis analysis)
        => Listener.Value?.Invoke(new(Stage.DecodedSqlOuterMarkerEmitted, command, analysis));

    internal static void OnDecodedSqlDerivedColumnEmitted(QueryCommand command, QueryAnalysis analysis)
        => Listener.Value?.Invoke(new(Stage.DecodedSqlDerivedColumnEmitted, command, analysis));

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

    internal static void OnInMemoryCorrelation(Stage stage, QueryCommand command)
        => Listener.Value?.Invoke(new(stage, command, null));

    internal static bool IsObserving => Listener.Value is not null;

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

    private sealed class VisitScope(Action<ExpressionVisit>? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            VisitListener.Value = previous;
        }
    }

    private sealed class DerivedVisitScope(int previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            DerivedVisitDepth.Value = previous;
        }
    }

    private sealed class NoopScope : IDisposable
    {
        internal static readonly NoopScope Instance = new();

        public void Dispose()
        {
        }
    }
}
