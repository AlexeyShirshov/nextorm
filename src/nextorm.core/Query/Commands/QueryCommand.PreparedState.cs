using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// Preparation-only state of a <see cref="QueryCommand"/>, held behind a single reference.
/// </summary>
/// <remarks>
/// Collection stays lazy. Every newly prepared command owns its analysis, including commands
/// that reuse a compiled plan and commands executed with plan caching disabled.
/// <para>
/// Reads go through <c>Prep?</c> and never allocate: a collected command has no payload and every
/// member defaults to <c>null</c>/<c>0</c>. Writes go through <c>Prepared</c>, which creates the
/// payload on first use.
/// </para>
/// </remarks>
internal sealed class QueryCommandPreparedState
{
    internal QueryAnalysis? Analysis;
    // The self-contained preparation result (issue #542 RES), set from the analysis at
    // preparation time and carried by reference into clones (immutable carrier).
    internal PreparationResult? Result;
    /// <summary>The prepared grouping columns.</summary>
    public SelectExpression[]? GroupingList;
    /// <summary>The prepared <c>LIMIT BY</c> columns.</summary>
    public SelectExpression[]? LimitByColumns;
    /// <summary>The prepared <c>DISTINCT ON</c> columns.</summary>
    public SelectExpression[]? DistinctOnColumns;
    /// <summary>The prepared left key columns of a keyed set operation (#510).</summary>
    public SelectExpression[]? SetKeyColumns;
    /// <summary>The prepared right key columns of a keyed set operation (#510).</summary>
    public SelectExpression[]? SetRightKeyColumns;
    /// <summary>The prepared per-parent partition columns.</summary>
    public SelectExpression[]? PerParentPartitionColumns;
    /// <summary>The prepared <c>ARRAY JOIN</c> expressions.</summary>
    public Expression[]? PreparedArrayJoin;
    /// <summary>The <c>WHERE</c> predicate after the correlated-query visitor rewriter ran.</summary>
    public Expression? PreparedCondition;
    /// <summary>The <c>HAVING</c> predicate after the correlated-query visitor rewriter ran.</summary>
    public Expression? PreparedHaving;
    /// <summary>The prepared <c>PREWHERE</c> expression.</summary>
    public Expression? PreparedPreWhere;
    /// <summary>Shape hash of any captured value-list in <see cref="PreparedPreWhere"/>.</summary>
    public int PreWhereShapeHash;
    // Immutable shapes can travel to the cache key; the evaluated partitions below are for rendering.
    public InValuesShape? WhereValueListShape;
    public InValuesShape? PreWhereValueListShape;
    /// <summary>Whether <see cref="PreparedPreWhere"/> carries a top-level value list.</summary>
    public bool HasPreWhereInValues;
    /// <summary>
    /// The value-site descriptors recorded at fused lowering for <see cref="PreparedCondition"/>, in
    /// recording order, or <c>null</c> when the predicate recorded no active site. The refresh
    /// re-evaluates these instead of walking the expression tree; distinguished from "never recorded"
    /// (clones/rebuilt analyses) by <see cref="HasWhereValueSites"/>.
    /// </summary>
    public InValues.ValueSite[]? WhereValueSites;
    /// <summary>Whether fused lowering recorded the WHERE value sites (even when there were none).</summary>
    public bool HasWhereValueSites;
    /// <summary>The prepared evaluator/stability plan for <see cref="WhereValueSites"/>.</summary>
    public InValuesRefreshRuntime? WhereValueRuntime;
    /// <summary>The value-site descriptors recorded at fused lowering for <see cref="PreparedPreWhere"/>.</summary>
    public InValues.ValueSite[]? PreWhereValueSites;
    /// <summary>Whether fused lowering recorded the PREWHERE value sites (even when there were none).</summary>
    public bool HasPreWhereValueSites;
    /// <summary>The prepared evaluator/stability plan for <see cref="PreWhereValueSites"/>.</summary>
    public InValuesRefreshRuntime? PreWhereValueRuntime;
    /// <summary>The evaluated value-list partitions keyed by collection expression.</summary>
    public Dictionary<Expression, InValuesPartition>? InValuesPartitions;
    /// <summary>The evaluated lookup partitions keyed by index expression.</summary>
    public Dictionary<Expression, List<LookupEntry>>? LookupPartitions;
    /// <summary>Whether <see cref="PreparedCondition"/> carries a top-level captured-collection node.</summary>
    public bool HasTopLevelInValues;
    /// <summary>Whether the captured-collection shape was folded into the plan key.</summary>
    public bool ShapeScanned;
    /// <summary>Whether every matched collection has a shape-stable value.</summary>
    public bool ShapeValuesStable;
    /// <summary>Whether an unkeyed tuple-valued <c>IN</c> appears in the query.</summary>
    public bool HasUnkeyedTupleInValues;
    /// <summary>Whether rendering depends on an invocation value absent from the plan key.</summary>
    public bool HasUnkeyedSqlShape;
    /// <summary>The commands referenced by correlated subqueries, in registration order.</summary>
    public List<QueryCommand>? ReferencedQueries;
    /// <summary>The outer expressions captured by a correlated subquery.</summary>
    public List<Expression>? OuterRefs;
    /// <summary>The occurrence bindings paired with <see cref="OuterRefs"/>.</summary>
    public List<OuterReferenceBinding?>? OuterRefBindings;
    /// <summary>The APPLY left-row owners currently being prepared.</summary>
    public List<(ParameterExpression Owner, int Slots)>? ApplyLeftOwners;
    /// <summary>
    /// Per-clause visit counts recorded during applied children's own preparations, transferred for
    /// the duration of the parent's source emission only (#535 cycle2 n=2: segment-recorded ownership
    /// replaces the separate alignment walks). Never copied to clones.
    /// </summary>
    /// <summary>Per-clause counts of authored instances visited by applied children during their preparation.</summary>
    internal Dictionary<Expression, string>? AppliedChildSegmentRoots;
    internal Dictionary<string, Dictionary<Expression, int>>? AppliedChildSegmentCounts;
    /// <summary>Distinct recorded instances per clause, in recording order (tracked-slice lookup without walks).</summary>
    internal Dictionary<string, List<Expression>>? AppliedChildSegmentInstances;
    /// <summary>This command's own recorded per-clause visit counts (self-recording target).</summary>
    internal Dictionary<string, Dictionary<Expression, int>>? RecordedSegmentCounts;
    /// <summary>This command's own recorded distinct instances per clause (self-recording target).</summary>
    internal Dictionary<string, List<Expression>>? RecordedSegmentInstances;
    /// <summary>This command's own recorded clause roots (authored instances, transferred to the parent).</summary>
    internal Dictionary<Expression, string>? RecordedSegmentRoots;
    /// <summary>Whether this (applied-child) command's preparation records its clause visits for the parent.</summary>
    internal bool RecordAppliedChildVisits;
    /// <summary>
    /// The applied source's outer parameter for an applied child (#535 cycle2 n=3): entered as an outer
    /// parameter in the child's lowering normalizer so outer references in its clause lambdas are
    /// rewritten during the child's single lowering traversal instead of a construction walk.
    /// </summary>
    internal ParameterExpression[]? AppliedOuterParameters;
    // Transferred to the child's lowering scope at entry, never retained by the resulting plan.
    internal NavigationExpansion.Binding? OuterNavigation;
    /// <summary>
    /// Deferred collection-slot recognition for an applied child built inside <c>PrepareJoin</c>: the
    /// projection is not walked by the recognizer at construction; candidates are admitted during the
    /// child's own lowering traversal instead (#535 cycle2 n=2, fused recognizer).
    /// </summary>
    internal LambdaExpression? DeferredSlotProjection;
    /// <summary>Whether the deferred projection was composed with grouping at builder time.</summary>
    internal bool DeferredSlotGroupingComposed;
    /// <summary>The runtime result type a boxed wrapper command materializes for.</summary>
    public Type? BoxedResultType;
    /// <summary>The effective grouping keys contributed by a preparation descriptor.</summary>
    public IReadOnlyList<LambdaExpression>? EffectiveGroupingKeys;
    /// <summary>How the effective <c>HAVING</c> is handled.</summary>
    public QueryPreparationHavingMode EffectiveHavingMode;
    /// <summary>The replacement <c>HAVING</c> predicate.</summary>
    public LambdaExpression? EffectiveHaving;
    /// <summary>An additive source predicate AND-ed into the effective condition.</summary>
    public LambdaExpression? EffectiveSourcePredicate;
    /// <summary>Whether a contribution requires <c>DISTINCT</c>.</summary>
    public bool EffectiveRequireDistinct;
    /// <summary>The recursively captured JSON projection shape.</summary>
    public JsonShapeNode? JsonShape;
    /// <summary>Whether the JSON shape mode is active.</summary>
    public bool JsonShapeMode;
    /// <summary>The prepared component descriptors.</summary>
    public IReadOnlyList<IQueryComponentDescriptor>? PreparedComponents;
    /// <summary>The cached read-only view over <see cref="PreparedComponents"/>.</summary>
    public IReadOnlyList<IQueryComponentDescriptor>? PreparedComponentsView;
    /// <summary>The render-scoped component shape.</summary>
    public QueryCommand? ComponentRenderShape;
}

public partial class QueryCommand
{
    private QueryCommandPreparedState? _preparedState;

    /// <summary>The prepared payload, created on first write.</summary>
    internal QueryCommandPreparedState Prepared => _preparedState ??= new QueryCommandPreparedState();

    /// <summary>The prepared payload without creating it; reads use this and stay allocation-free.</summary>
    internal QueryCommandPreparedState? Prep => _preparedState;

    /// <summary>
    /// Returns the data context an execution terminal must run against, or refuses a detached
    /// plan-cache clone (CloneForCache): such a clone is a cache carrier detached
    /// from any data context (its <c>_exp</c> is released), so executing it directly fails cleanly
    /// here instead of dereferencing the missing context deeper in the planner.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_dataContext))]
    internal IDataContext RequireExecutionContext()
        => _dataContext ?? throw new InvalidOperationException(
            "This command is a detached plan-cache clone (CloneForCache) and cannot be executed directly; execute the originating command instead.");

    // Prepared clones, and the shared terminal whose subquery was replaced, can already have
    // normalised fields but no valid analysis. Never borrow the published plan's receivers.
    internal QueryAnalysis EnsureAnalysis()
    {
        var state = Prepared;
        if (state.Analysis is { } existing && existing.IsCurrent(this))
            return existing;

        // IR is mandatory: asking for the analysis of a not-yet-prepared command must route through
        // the ordinary preparation pass instead of synthesising an empty analysis from unset roots.
        // Detached commands stay on the rebuild path; they are not executable entry points.
        if (!_isPrepared && _dataContext is not null)
            PrepareCommand(false, CancellationToken.None);

        if (state.Analysis is { } prepared && prepared.IsCurrent(this))
            return prepared;

        _planKey = null;
        return state.Analysis = QueryAnalysis.Rebuild(this);
    }
}
