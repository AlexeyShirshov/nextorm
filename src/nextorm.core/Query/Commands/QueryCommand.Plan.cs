namespace NextORM.Core;

public partial class QueryCommand
{

    /// <summary>
    /// Re-evaluates the value-list shape of an already-prepared command. The implementation lives in
    /// <see cref="QueryPreparer"/>, next to the rest of the preparation pipeline.
    /// </summary>
    internal void RefreshInValuesShape() => QueryPreparer.RefreshInValuesShape(this);

    // The plan-cache key of a prepared command is structural and expensive to build (a deep walk of
    // the expression tree). A command that is executed repeatedly (Any/Count/All share one command per
    // context, and a caller can reuse a command explicitly) would otherwise rebuild the key and
    // re-compare it structurally on every execution. The key is therefore memoized here and reused
    // while the command is prepared and its re-evaluated value-list shape is unchanged; it is dropped
    // when the command is prepared/reset. Reusing the same key instance lets the plan store match it
    // by reference (see QueryPlan.Equals), so a warm repeated execution does no structural comparison.
    private QueryPlan? _planKey;
    private string? _planKeySql;
    private int _planKeyInValuesShapeHash;
    private int _planKeyPreWhereShapeHash;
    private InValuesShape? _planKeyWhereValueListShape;
    private InValuesShape? _planKeyPreWhereValueListShape;

    private PlanMappingIdentity _detachedPlanMapping;
    internal PlanMappingIdentity PlanMapping => _dataContext is not null
        ? PlanMappingIdentity.For(_dataContext)
        : _detachedPlanMapping;

    private object? _detachedPlanDialect;
    internal object? PlanDialect => _dataContext is not null
        ? PlanDialectIdentity.For(_dataContext)
        : _detachedPlanDialect;

    private object? _detachedPlanNamingIdentity;
    internal object? PlanNamingIdentity
        => _detachedPlanNamingIdentity ?? PlanObjectIdentity.ForNamingConvention(ResolvedNamingConvention);

    /// <summary>
    /// Returns this command's plan-cache key, reusing the memoized one when the command is prepared
    /// and its value-list shape has not changed since the key was built.
    /// </summary>
    /// <param name="sql">The raw-SQL override of the command, or <see langword="null"/>.</param>
    /// <param name="renderedShape">The parameter layout when <paramref name="sql"/> was rendered for lookup.</param>
    /// <param name="metrics">Observations owned by the current preparation invocation.</param>
    /// <returns>The plan key to look up or store.</returns>
    internal QueryPlan GetOrCreatePlanKey(string? sql, RenderedSqlPlanShape? renderedShape = null, PreparationMetrics? metrics = null)
        => GetOrCreatePlanKey(sql, renderedShape, metrics, out _);

    /// <summary>
    /// Returns this command's plan-cache key and reports whether the memoized key was reused. A reused
    /// key carries no probe of the current invocation, so a hit that needs invocation values has to
    /// re-probe the command before the slot binder can read its closures.
    /// </summary>
    internal QueryPlan GetOrCreatePlanKey(
        string? sql,
        RenderedSqlPlanShape? renderedShape,
        PreparationMetrics? metrics,
        out bool memoized)
    {
        var rawParameterNames = sql is not null && CustomData is RawSqlOverride raw ? raw.ParameterNames : default;
        if (_planKey is { } plan
            && _planKeySql == sql
            && plan.HasRawParameterNames(rawParameterNames)
            && plan.HasRenderedShape(renderedShape)
            && _planKeyInValuesShapeHash == InValuesShapeHash
            && _planKeyPreWhereShapeHash == PreWhereShapeHash
            && Equals(_planKeyWhereValueListShape, Prep?.WhereValueListShape)
            && Equals(_planKeyPreWhereValueListShape, Prep?.PreWhereValueListShape))
        {
            memoized = true;
            return plan;
        }

        memoized = false;
        using var activity = QueryActivities.Source.StartActivity(QueryActivities.CacheKey);
        using var stage = new PreparationMetrics.Stage(metrics, QueryPreparationEvents.CacheKey);
        var created = new QueryPlan(this, sql, rawParameterNames, renderedShape);
        CacheStoredPlanKey(created, sql);
        return created;
    }

    /// <summary>
    /// Memoizes the plan key instance that is actually stored in the plan cache (returned by a cache
    /// hit), so the next lookup of this command matches it by reference instead of structurally.
    /// </summary>
    /// <param name="plan">The stored plan key.</param>
    /// <param name="sql">The raw-SQL override the key was looked up with, or <see langword="null"/>.</param>
    internal void CacheStoredPlanKey(QueryPlan plan, string? sql)
    {
        _planKey = plan;
        _planKeySql = sql;
        _planKeyInValuesShapeHash = InValuesShapeHash;
        _planKeyPreWhereShapeHash = PreWhereShapeHash;
        _planKeyWhereValueListShape = Prep?.WhereValueListShape;
        _planKeyPreWhereValueListShape = Prep?.PreWhereValueListShape;
    }

    /// <summary>
    /// Drops the memoized plan-cache key. Called when the command is prepared again or reset, so a
    /// key built for the previous query shape can never be reused.
    /// </summary>
    internal void InvalidatePlanKey()
    {
        _planKey = null;
        _planKeySql = null;
        _planKeyWhereValueListShape = null;
        _planKeyPreWhereValueListShape = null;
        // #362: a prepared component descriptor belongs to the key it was computed under, so it is
        // dropped with that key. The component list itself stays attached; the next preparation
        // rebuilds the descriptors, and until then the plan key falls back to the raw component list.
        // The setters would allocate prepared state just to clear it on a fresh clone.
        if (Prep is not null)
        {
            PreparedComponents = null;
            ComponentRenderShape = null;
        }
    }

    /// <summary>Returns the comparer used to key whole query plans by the prepared IR.</summary>
    /// <returns>The prepared-plan comparer.</returns>
    public PreparedPlanComparer GetPreparedPlanComparer() => PreparedPlanComparer.Instance;
    /// <summary>Returns the comparer used to compare expression plans, creating it on first use.</summary>
    /// <returns>The expression-plan comparer.</returns>
    public ExpressionPlanEqualityComparer GetExpressionPlanEqualityComparer() => _expressionPlanComparer ??= new ExpressionPlanEqualityComparer(this);
    /// <summary>Returns the comparer used to compare select-list plans, creating it on first use.</summary>
    /// <returns>The select-list comparer.</returns>
    public SelectExpressionPlanEqualityComparer GetSelectExpressionPlanEqualityComparer() => _selectExpressionPlanComparer ??= new SelectExpressionPlanEqualityComparer(this);
    /// <summary>Returns the comparer used to compare FROM-source plans, creating it on first use.</summary>
    /// <returns>The FROM-source comparer.</returns>
    public FromExpressionPlanEqualityComparer GetFromExpressionPlanEqualityComparer() => _fromExpressionPlanComparer ??= new FromExpressionPlanEqualityComparer(this);
    /// <summary>Returns the comparer used to compare join-expression plans, creating it on first use.</summary>
    /// <returns>The join-expression comparer.</returns>
    public JoinExpressionPlanEqualityComparer GetJoinExpressionPlanEqualityComparer() => _joinExpressionPlanComparer ??= new JoinExpressionPlanEqualityComparer(this);
    /// <summary>Returns the comparer used to compare sorting-expression plans, creating it on first use.</summary>
    /// <returns>The sorting-expression comparer.</returns>
    public SortingExpressionPlanEqualityComparer GetSortingExpressionPlanEqualityComparer() => _sortingExpressionPlanComparer ??= new SortingExpressionPlanEqualityComparer(this);

}
