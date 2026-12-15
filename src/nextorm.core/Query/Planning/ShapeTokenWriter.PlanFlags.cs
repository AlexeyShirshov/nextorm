using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// Fresh-analysis plan-flag observation for <see cref="ShapeTokenWriter"/>: the unkeyed tuple
/// <c>IN</c> and unkeyed SQL-shape facts are recorded while the canonical stream is emitted
/// (and while the fused preparation traversal visits nodes), instead of by a separate
/// graph scan after preparation. The raw observations are kept decomposed by predicate
/// scope so a parent command can fold a prepared child in with descendant semantics; the
/// root-command flags (<see cref="HasUnkeyedTupleInValues"/> /
/// <see cref="HasUnkeyedSqlShape"/>) are derived from them by <see cref="QueryAnalysis"/>.
/// </summary>
/// <remarks>
/// Only an analysis writer (<c>_buildingAnalysis</c>, rented by
/// <see cref="RentAnalysis"/>) records: hash/compare/raw writers never read these fields, so
/// gating on it keeps the pooled thread-static writers untouched. The predicates are
/// exactly the legacy probes' — a tuple membership is
/// <see cref="InValues.TryGetArguments"/> with a tuple-family element type, and an unkeyed
/// SQL shape is <see cref="SqlShapeDependency.IsUnkeyed"/> or such a membership with a
/// non-tuple element whose value list is not an inline <see cref="NewArrayExpression"/>.
/// No collection is ever evaluated here (both probes are metadata-only).
/// </remarks>
internal sealed partial class ShapeTokenWriter
{
    private bool _hasUnkeyedSqlDependency;
    private bool _hasScalarInValuesOutsideKeyedPredicate;
    private bool _hasScalarInValuesInKeyedPredicate;
    private bool _hasTupleInValuesOutsideKeyedPredicate;
    // Conservative unknowns for nested commands reachable only through edges the canonical
    // stream does not serialise (see PreparedShape.ObserveMissingOptions) when those
    // commands have no analysis to fold in. A false positive only forgoes caching.
    private bool _hasUnkeyedTupleUnknown;
    private bool _hasUnkeyedSqlUnknown;
    private bool _suppressTupleObservation;

    /// <summary>
    /// Whether the nodes observed next belong to this command's own WHERE/PREWHERE
    /// predicate, whose captured-collection shape is folded into the plan key
    /// (<c>InValuesShapeHash</c> / <c>PreWhereShapeHash</c>). Set by the preparer around
    /// the condition preparation + emission and by <see cref="QueryAnalysis.Rebuild"/>
    /// around its condition writes; <see langword="false"/> everywhere else.
    /// </summary>
    internal bool InKeyedPredicateScope { get; set; }

    /// <summary>
    /// Suppresses tuple observation for the next emission (the per-parent partition
    /// clause, which the legacy tuple scan never flagged but the SQL-shape scan did).
    /// </summary>
    internal bool SuppressTupleObservation
    {
        get => _suppressTupleObservation;
        set => _suppressTupleObservation = value;
    }

    /// <summary>Whether an unkeyed tuple <c>IN</c> was observed outside the keyed predicate (or is unknown).</summary>
    internal bool HasUnkeyedTupleInValues
        => _hasTupleInValuesOutsideKeyedPredicate || _hasUnkeyedTupleUnknown;

    /// <summary>Whether an unkeyed SQL shape was observed outside the keyed predicate (or is unknown).</summary>
    internal bool HasUnkeyedSqlShape
        => _hasUnkeyedSqlDependency
            || _hasScalarInValuesOutsideKeyedPredicate
            || _hasUnkeyedSqlUnknown;

    /// <summary>Whether a scalar value list was observed inside this command's keyed predicate.</summary>
    internal bool HasScalarInValuesInKeyedPredicate => _hasScalarInValuesInKeyedPredicate;

    /// <summary>Clears every plan-flag observation. Called on <see cref="RentAnalysis"/>.</summary>
    internal void ResetPlanObservation()
    {
        _hasUnkeyedSqlDependency = false;
        _hasScalarInValuesOutsideKeyedPredicate = false;
        _hasScalarInValuesInKeyedPredicate = false;
        _hasTupleInValuesOutsideKeyedPredicate = false;
        _hasUnkeyedTupleUnknown = false;
        _hasUnkeyedSqlUnknown = false;
        _suppressTupleObservation = false;
        InKeyedPredicateScope = false;
    }

    /// <summary>
    /// Records the plan-flag facts of one emitted/visited node. Called from
    /// <c>WriteExpression</c> for every node and from the fused preparation traversal;
    /// only method-call nodes can carry a fact, everything else is a no-op.
    /// </summary>
    internal void ObservePlanNode(Expression node)
    {
        if (!_buildingAnalysis || node is not MethodCallExpression call)
            return;

        if (SqlShapeDependency.IsUnkeyed(call))
            _hasUnkeyedSqlDependency = true;

        if (InValues.TryGetArguments(call, out _, out var valuesExp, out var elementType, out _))
        {
            if (TypeFacts.IsTupleFamily(elementType))
            {
                // A tuple list in the keyed predicate is shape-hashed there; anywhere else
                // (including a descendant's non-predicate clauses, folded via AddChild) it
                // is unkeyed. A descendant's own predicate tuple stays excluded upstream
                // because the child analysis never reports it (see ObserveChildAnalysis).
                if (!InKeyedPredicateScope && !_suppressTupleObservation)
                    _hasTupleInValuesOutsideKeyedPredicate = true;
            }
            else if (valuesExp is not NewArrayExpression)
            {
                if (InKeyedPredicateScope)
                    _hasScalarInValuesInKeyedPredicate = true;
                else
                    _hasScalarInValuesOutsideKeyedPredicate = true;
            }
        }
    }

    /// <summary>
    /// Folds a prepared child's analysis into this writer with descendant semantics: the
    /// child's outside-predicate facts count directly, and a scalar value list in the
    /// child's own keyed predicate — excluded from the child's root SQL-shape flag —
    /// counts here, because this command's key does not fold the child's shape. A tuple
    /// list in the child's predicate does not count (its shape is folded into the child's
    /// own key, which this command's key includes).
    /// </summary>
    internal void ObserveChildAnalysis(QueryAnalysis analysis)
    {
        if (!_buildingAnalysis)
            return;

        if (analysis.HasUnkeyedTupleInValues && !_suppressTupleObservation)
            _hasTupleInValuesOutsideKeyedPredicate = true;

        if (analysis.HasDescendantUnkeyedSqlShape)
            _hasScalarInValuesOutsideKeyedPredicate = true;
    }

    /// <summary>
    /// Folds a nested command that the canonical stream does not serialise into this
    /// writer through its analysis. An unprepared nested command has no analysis to fold,
    /// so both facts are marked unknown (conservative) instead of walking its graph.
    /// </summary>
    internal void ObservePlanChild(QueryCommand? child)
    {
        if (!_buildingAnalysis || child is null)
            return;

        if (!child.IsPrepared)
        {
            _hasUnkeyedTupleUnknown = true;
            _hasUnkeyedSqlUnknown = true;
            return;
        }

        ObserveChildAnalysis(child.EnsureAnalysis());
    }

    /// <summary>
    /// Observes every method-call node of one expression tree that the canonical stream
    /// does not emit (component HAVING/grouping contributions, a prepared HAVING form, a
    /// table-function call or selector lambdas of a non-emitted source). Targeted at those
    /// missing clauses only; <paramref name="sqlOnly"/> suppresses the tuple fact for
    /// clauses the legacy tuple scan never inspected.
    /// </summary>
    internal void ObservePlanTree(Expression? node, bool sqlOnly = false)
    {
        if (!_buildingAnalysis || node is null)
            return;

        var previous = _suppressTupleObservation;
        if (sqlOnly)
            _suppressTupleObservation = true;
        try
        {
            new PlanNodeObserver(this).Visit(node);
        }
        finally
        {
            _suppressTupleObservation = previous;
        }
    }

    private sealed class PlanNodeObserver(ShapeTokenWriter writer) : ExpressionVisitor
    {
        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            writer.ObservePlanNode(node);
            return base.VisitMethodCall(node);
        }
    }
}
