using Microsoft.Extensions.Logging;
using System.Collections;
using System.Collections.ObjectModel;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// The engine type-selection operator carried by a <see cref="QueryCommand"/>: the
/// <c>OfType</c>/<c>Cast</c> selection applied through
/// <see cref="QueryCommand{TResult}.OfType{TSelect}"/> /
/// <see cref="QueryCommand{TResult}.Cast{TSelect}"/> (and the native LINQ operators mapped onto them).
/// </summary>
internal enum TypeSelectionKind
{
    /// <summary>No type selection; the command materializes its declared result type.</summary>
    None = 0,
    /// <summary><c>OfType</c> semantics: keep exactly the non-NULL elements assignable to the target.</summary>
    OfType = 1,
    /// <summary><c>Cast</c> semantics: every element is converted; an incompatible element fails.</summary>
    Cast = 2,
}

/// <summary>
/// A stack-only carrier for the projection-shape fields a fluent builder transfers into a new
/// <see cref="QueryCommand"/>. It exists so the builder-to-command hot path does not materialise a
/// <see cref="QueryDefinition"/> record (a heap allocation) just for the constructor to copy it out
/// again. Value type by design: it never escapes the construction call and is never boxed.
/// </summary>
internal readonly struct QueryShape
{
    /// <summary>Projection lambda of the query, or <c>null</c> when <see cref="SrcType"/> is used.</summary>
    public LambdaExpression? Exp { get; init; }
    /// <summary>Entity type of the query when there is no projection lambda.</summary>
    public Type? SrcType { get; init; }
    /// <summary>Optional predicate applied as a <c>WHERE</c> clause.</summary>
    public LambdaExpression? Condition { get; init; }
    /// <summary>The selective query-filter scope disabled for this command, or <c>null</c> for none.</summary>
    public QueryFilterScope? FilterScope { get; init; }
    /// <summary>The runtime mapping variant selected for this command.</summary>
    public MappingVariant MappingVariant { get; init; }
    /// <summary>Joins accumulated by the builder.</summary>
    public JoinExpression[]? Joins { get; init; }
    /// <summary>Paging (limit/offset) applied to the query.</summary>
    public Paging Paging { get; init; }
    /// <summary>Ordering accumulated by the builder.</summary>
    public Sorting[]? Sorting { get; init; }
    /// <summary>Optional grouping lambda.</summary>
    public LambdaExpression? Group { get; init; }
    /// <summary>Optional <c>HAVING</c> lambda.</summary>
    public LambdaExpression? Having { get; init; }
    /// <summary>Optional logger used by the command.</summary>
    public ILogger? Logger { get; init; }
    /// <summary>Whether the query was marked <c>DISTINCT</c>.</summary>
    public bool IsDistinct { get; init; }
    /// <summary>Whether the query carries the ClickHouse <c>FINAL</c> modifier.</summary>
    public bool Final { get; init; }
    /// <summary>The ClickHouse <c>SAMPLE</c> ratio, or <c>null</c> when the modifier is absent.</summary>
    public double? SampleRatio { get; init; }
    /// <summary>The ClickHouse <c>SAMPLE ... OFFSET</c> value; zero when absent.</summary>
    public double SampleOffset { get; init; }
    /// <summary>The trailing ClickHouse <c>SETTINGS</c> entries, or <c>null</c> when there are none.</summary>
    public IReadOnlyList<KeyValuePair<string, string>>? Settings { get; init; }
    /// <summary>Optional ClickHouse <c>PREWHERE</c> predicate.</summary>
    public LambdaExpression? PreWhere { get; init; }
    /// <summary>Optional ClickHouse <c>ARRAY JOIN</c> expressions, or <c>null</c> when absent.</summary>
    public IReadOnlyList<LambdaExpression>? ArrayJoins { get; init; }
    /// <summary>Named window definitions declared for the query, or <c>null</c> when there are none.</summary>
    public IReadOnlyList<WindowDefinition>? Windows { get; init; }
    /// <summary>The <c>ARRAY JOIN</c> kind (plain or <c>LEFT</c>).</summary>
    public ArrayJoinKind ArrayJoinKind { get; init; }
    /// <summary>Whether the last <c>ARRAY JOIN</c> expression is aliased as the element.</summary>
    public bool BindArrayJoinElement { get; init; }
}

public partial class QueryCommand : IQueryRegistry, ICloneable
{

    private QueryCommand? _union;
    private UnionType _unionType;
    // The key selectors of a keyed set operation (UnionBy/IntersectBy/ExceptBy, #510): the left
    // selector is written over this command's element type, the right selector over the second
    // operand's element type. For IntersectBy/ExceptBy over a key projection the right selector is
    // null because the right operand already projects the keys.
    private LambdaExpression? _setKeySelector;
    private LambdaExpression? _setRightKeySelector;
    private IReadOnlyList<CteDefinition>? _ctes;
    private IReadOnlyList<string>? _hints;
    internal List<QueryCommand>? _referencedQueries
    {
        get => Prep?.ReferencedQueries;
        set => Prepared.ReferencedQueries = value;
    }
    internal List<Expression>? _outerRefs
    {
        get => Prep?.OuterRefs;
        set => Prepared.OuterRefs = value;
    }
    // Parallel to _outerRefs (#324): one entry per outer reference, null for a legacy unbound
    // reference. It is preparation/runtime metadata and never participates in the plan-cache key.
    internal List<OuterReferenceBinding?>? _outerRefBindings
    {
        get => Prep?.OuterRefBindings;
        set => Prepared.OuterRefBindings = value;
    }
    // The APPLY left-row owners currently being prepared on this command (#324): the lambda parameter
    // and the number of addressable slots of its left prefix. Scoped, not persisted, not copied.
    internal List<(ParameterExpression Owner, int Slots)>? _applyLeftOwners
    {
        get => Prep?.ApplyLeftOwners;
        set => Prepared.ApplyLeftOwners = value;
    }
    private JoinExpression[]? _joins;
    /// <summary>The prepared projection columns after <c>PrepareCommand</c>, or <c>null</c> before preparation.</summary>
    protected SelectExpression[]? _selectList;
    private object? _customData;
    /// <summary>The prepared <c>FROM</c> source (physical table, subquery, CTE or set-operation operand), or <c>null</c> before preparation.</summary>
    protected FromExpression? _from;
    /// <summary>The context that executes the command, or <c>null</c> for an unbound cached clone.</summary>
    protected IDataContext? _dataContext;
    /// <summary>The original projection lambda, or <c>null</c> for a command without an explicit projection.</summary>
    protected LambdaExpression? _exp;
    /// <summary>The <c>WHERE</c> predicate lambda before preparation, or <c>null</c> when there is none.</summary>
    protected LambdaExpression? _condition;
    /// <summary>The <c>GROUP BY</c> key selector before preparation, or <c>null</c> when there is no grouping.</summary>
    protected LambdaExpression? _groupExp;
    /// <summary>The <c>HAVING</c> predicate before preparation, or <c>null</c> when there is none.</summary>
    protected LambdaExpression? _having;
    /// <summary>The ClickHouse <c>PREWHERE</c> predicate before preparation, or <c>null</c> when there is none.</summary>
    protected LambdaExpression? _preWhere;
    /// <summary>The ClickHouse <c>ARRAY JOIN</c> expressions before preparation, or <c>null</c> when the clause is absent.</summary>
    protected LambdaExpression[]? _arrayJoins;
    private IReadOnlyList<WindowDefinition>? _windows;
    /// <summary>
    /// The rarely used raw options, or <c>null</c> when the command carries none. Created on the first
    /// non-default write so a command that never sets these options pays only the reference (#319).
    /// </summary>
    private QueryCommandRawOptions? _rawOptions;
    /// <summary>Whether the command has been prepared and its cached plan hashes are current.</summary>
    protected bool _isPrepared;

    /// <summary>
    /// Whether this command instance has ever completed a preparation. Unlike <see cref="_isPrepared"/> it
    /// is not cleared by <see cref="ResetPreparation"/>: it distinguishes a genuinely fresh command (which
    /// may reuse a pre-preparation recipe) from one being re-prepared in place. Clones start <see langword="false"/>.
    /// </summary>
    internal bool HasEverPrepared;
    /// <summary>The entity type the command reads from, or <c>null</c> for a command without a source type.</summary>
    protected Type? _srcType;
    /// <summary>
    /// The join-projection result type a <c>JoinInto</c> pair command materializes while its
    /// <see cref="_srcType"/> stays the parent entity type, or <c>null</c> for an ordinary command.
    /// </summary>
    internal Type? ProjectionType { get; init; }
    /// <summary>
    /// True for a prepared identity (whole-projection) CTE shape: its flattened item columns are tagged
    /// with the deterministic, collision-free per-slot aliases the mutation's <c>RETURNING</c> list
    /// emits. Set before preparation so the alias is folded into the column plan hash.
    /// </summary>
    internal bool IdentitySlotAliases { get; set; }
    private bool _dontCache;
    private QueryFilterScope _filterScope = QueryFilterScope.None;
    internal MappingVariant MappingVariant { get; set; } = MappingVariant.Default;

    /// <summary>
    /// The entity type the command is routed by. Projected and scalar commands have no
    /// <see cref="EntityType"/>, so the builder records the entity it was built from here and the
    /// planner resolves the routing rule from it.
    /// </summary>
    internal Type? RouteEntityType { get; set; }
    internal int ColumnsPlanHash;
    internal int JoinPlanHash;
    internal int SortingPlanHash;
    internal int WherePlanHash;
    internal int GroupingPlanHash;
    internal int ResultPlanHash;
    internal int FromPlanHash;
    internal int UnionPlanHash;
    internal int ReferencedQueriesPlanHash;
    internal int CtesPlanHash;
    /// <summary>
    /// Hash of <see cref="Hints"/>. It is part of the plan key so two otherwise identical commands
    /// with different hints do not share a cached plan (and therefore the wrong SQL).
    /// </summary>
    internal int HintsPlanHash;
    /// <summary>
    /// Hash of <see cref="Windows"/>. It is part of the plan key so two otherwise identical commands
    /// with different named windows (or the same name with different keys) do not share a cached plan.
    /// </summary>
    internal int WindowsPlanHash;
    internal Type? ResultType;
    /// <summary>
    /// The engine type-selection operator applied to this command by
    /// <see cref="QueryCommand{TResult}.OfType{TSelect}"/> or
    /// <see cref="QueryCommand{TResult}.Cast{TSelect}"/>, or <see cref="TypeSelectionKind.None"/> for an
    /// ordinary command. The selection target is <see cref="ResultType"/>; the SQL shape stays the source
    /// shape (statically decidable filtering is folded into the shape at selection time), and the row
    /// materializer builds <see cref="TypeSelectionSourceType"/> rows and converts each one, so a widened
    /// row keeps its source runtime type.
    /// </summary>
    internal TypeSelectionKind TypeSelectionKind;
    /// <summary>
    /// The element type rows are materialized as before the type selection converts them, or
    /// <c>null</c> when <see cref="TypeSelectionKind"/> is <see cref="TypeSelectionKind.None"/>.
    /// </summary>
    internal Type? TypeSelectionSourceType;
    /// <summary>
    /// The cache-key discriminator for the type selection: <c>OfType|SourceFullName</c> or
    /// <c>Cast|SourceFullName</c>, or <c>null</c> for an ordinary command. Folded into the plan and
    /// row-mapper keys so a selection never reuses a plain command's cached plan or mapper.
    /// </summary>
    internal string? TypeSelectionKey => TypeSelectionKind switch
    {
        TypeSelectionKind.OfType => $"OfType|{TypeSelectionSourceType?.AssemblyQualifiedName}",
        TypeSelectionKind.Cast => $"Cast|{TypeSelectionSourceType?.AssemblyQualifiedName}",
        _ => null,
    };
    /// <summary>
    /// Returns the cast failure a non-widening
    /// <see cref="TypeSelectionKind.Cast"/> selection must surface from scalar terminals, or
    /// <c>null</c> when this command's selection converts every source element by construction
    /// (same-type or widening). Scalar terminals (count/existence) do not run the row materializer,
    /// so they surface the failure through this check instead of silently counting rows the cast
    /// would reject.
    /// </summary>
    internal Exception? IncompatibleCastFailure()
    {
        if (TypeSelectionKind != TypeSelectionKind.Cast || TypeSelectionSourceType is not { } source || ResultType is not { } target)
            return null;

        if (target.IsAssignableFrom(source))
            return null;

        // A cast that can fail on a NULL element surfaces that NULL failure (a NullReferenceException,
        // as the materializer's conversion does); a statically incompatible cast surfaces the
        // InvalidCastException instead.
        return CastCanFailOnNullElements
            ? new NullReferenceException(
                $"Cannot cast a null element of type '{source}' to the non-nullable type '{target}'.")
            : new InvalidCastException(
                $"Cannot cast elements of type '{source}' to type '{target}': the source element type is incompatible with the cast target.");
    }
    /// <summary>
    /// True when this command's <c>Cast</c> selection fails on a NULL source element: the target is a
    /// non-nullable value type and the source element type can carry NULLs. A downstream SQL predicate
    /// must let such rows reach the materializer (an <c>OR element IS NULL</c> pass-through) instead of
    /// discarding them in SQL, so the CLR cast failure surfaces exactly as it does without the predicate.
    /// </summary>
    internal bool CastCanFailOnNullElements =>
        TypeSelectionKind == TypeSelectionKind.Cast
        && TypeSelectionSourceType is { } sourceType
        && ResultType is { } targetType
        && targetType.IsValueType
        && Nullable.GetUnderlyingType(targetType) is null
        && (Nullable.GetUnderlyingType(sourceType) is not null
            || (!sourceType.IsValueType && RawMapperFactory.IsScalarType(sourceType)));
    /// <summary>
    /// The real projection type carried by a boxed wrapper command. A non-generic command is executed
    /// through a <see cref="QueryCommand{TResult}"/> wrapper closed over <see cref="object"/>; that wrapper's
    /// generic argument would otherwise hide the runtime result type the row materializer must build for.
    /// </summary>
    internal Type? BoxedResultType
    {
        get => Prep?.BoxedResultType;
        set => Prepared.BoxedResultType = value;
    }
    /// <summary>The paging state (<c>LIMIT</c>/<c>OFFSET</c>) applied to the query.</summary>
    public Paging Paging;
    /// <summary>
    /// True when this command is used as a correlated scalar with a <c>*OrDefault</c> terminal
    /// (<c>FirstOrDefault</c>/<c>SingleOrDefault</c>). A SQL NULL result then means "no row" and must
    /// materialise as <c>default</c> instead of throwing.
    /// </summary>
    internal bool DefaultOnEmpty;
    /// <summary>
    /// True when this command is used as a correlated scalar with a <c>Single</c>/<c>SingleOrDefault</c>
    /// terminal. At most one row is allowed; the renderer may reject it on dialects whose scalar
    /// subqueries do not enforce cardinality.
    /// </summary>
    internal bool SingleScalar;
    internal Expression? PreparedCondition
    {
        get => Prep?.PreparedCondition;
        set => Prepared.PreparedCondition = value;
    }
    /// <summary>
    /// The HAVING predicate after it has been run through the correlated-query visitor. Subqueries in
    /// HAVING register their outer references here, exactly like <see cref="PreparedCondition"/> does
    /// for WHERE; the renderer prefers it over the raw <see cref="Having"/> lambda.
    /// </summary>
    internal Expression? PreparedHaving
    {
        get => Prep?.PreparedHaving;
        set => Prepared.PreparedHaving = value;
    }
    /// <summary>
    /// Hash of the captured-collection shapes found in <see cref="PreparedCondition"/>: value-list
    /// (<c>in</c>/<c>Contains</c>) element counts / null-presence and lookup (<c>dict[column]</c>) entry
    /// counts. A captured collection's member access contributes nothing to the expression plan hash, so
    /// this folds its shape into the plan key. Zero when there are no such nodes.
    /// </summary>
    internal int InValuesShapeHash;
    /// <summary>
    /// The condition plan hash before the value-list shape is folded in, so an already-prepared command
    /// can refresh the shape (and therefore the key) when its captured collection changed.
    /// </summary>
    /// <summary>
    /// Whether <see cref="PreparedCondition"/> contains a top-level captured-collection node (a value
    /// list or a lookup) whose shape must be re-checked on every execution of an already-prepared command.
    /// </summary>
    internal bool HasTopLevelInValues
    {
        get => Prep?.HasTopLevelInValues ?? false;
        set => Prepared.HasTopLevelInValues = value;
    }
    /// <summary>
    /// The value lists evaluated while preparing the condition, keyed by the collection expression, so
    /// the SQL and parameter passes reuse one evaluation of a captured collection. Only populated when
    /// the command participates in the plan cache.
    /// </summary>
    internal Dictionary<Expression, InValuesPartition>? InValuesPartitions
    {
        get => Prep?.InValuesPartitions;
        set => Prepared.InValuesPartitions = value;
    }
    /// <summary>
    /// The captured-collection lookups (<c>dict[column]</c>) evaluated while preparing the condition,
    /// keyed by the index expression, so the SQL and parameter passes reuse one evaluation and a cached
    /// plan only lives while the collection shape is unchanged. Only populated when the command
    /// participates in the plan cache.
    /// </summary>
    internal Dictionary<Expression, List<LookupEntry>>? LookupPartitions
    {
        get => Prep?.LookupPartitions;
        set => Prepared.LookupPartitions = value;
    }
    /// <summary>
    /// Whether the shape of captured collections (value lists and lookups) was folded into the plan key
    /// during preparation. When it was and a lookup is not among <see cref="LookupPartitions"/>, the
    /// lookup sits in a clause whose shape is not part of the key and is refused instead of risking a
    /// stale cached plan.
    /// </summary>
    internal bool ShapeScanned
    {
        get => Prep?.ShapeScanned ?? false;
        set => Prepared.ShapeScanned = value;
    }
    /// <summary>
    /// Whether every value list and lookup collection matched by the shape scan is shape-stable
    /// (an inline array of immutable values or a value-type <c>new</c> expression). A stable shape
    /// cannot change between two executions of a cached plan, so a prepared command can skip the
    /// per-execution refresh of <see cref="InValuesShapeHash"/> and the evaluated partitions.
    /// </summary>
    internal bool ShapeValuesStable
    {
        get => Prep?.ShapeValuesStable ?? false;
        set => Prepared.ShapeValuesStable = value;
    }
    /// <summary>
    /// Whether a tuple-valued <c>IN</c>/<c>Contains</c> appears in a clause whose captured-collection
    /// shape is <b>not</b> folded into the plan key (HAVING, a JOIN condition, a SELECT column or a
    /// subquery nested in one of those). The rendered SQL of such a clause depends on the collection's
    /// current shape, so reusing a cached plan built for another shape would be wrong; the planner reads
    /// this flag and suppresses the call-local cache instead of mutating the sticky <see cref="Cache"/>
    /// flag. A false positive only forgoes caching (harmless); a false negative would be a wrong result.
    /// </summary>
    internal bool HasUnkeyedTupleInValues
    {
        get => Prep?.HasUnkeyedTupleInValues ?? false;
        set => Prepared.HasUnkeyedTupleInValues = value;
    }
    /// <summary>
    /// Whether SQL or its validation depends on an invocation value absent from the expression key.
    /// The planner renders these statements before checking the plan cache.
    /// Recomputed when <see cref="ReplaceCommand"/> swaps the shared terminal's referenced query.
    /// </summary>
    internal bool HasUnkeyedSqlShape
    {
        get => Prep?.HasUnkeyedSqlShape ?? false;
        set => Prepared.HasUnkeyedSqlShape = value;
    }
    private QueryPlanEqualityComparer? _queryPlanComparer;
    private ExpressionPlanEqualityComparer? _expressionPlanComparer;
    private SelectExpressionPlanEqualityComparer? _selectExpressionPlanComparer;
    private FromExpressionPlanEqualityComparer? _fromExpressionPlanComparer;
    private JoinExpressionPlanEqualityComparer? _joinExpressionPlanComparer;
    private SortingExpressionPlanEqualityComparer? _sortingExpressionPlanComparer;
    /// <summary>The sort columns before preparation, or <c>null</c> when the query has no <c>ORDER BY</c>.</summary>
    protected Sorting[]? _sorting;

    /// <summary>
    /// Initializes a command from a query shape, copying each collaborator and leaving the command
    /// unprepared. The shape's arrays are defensively copied: a definition can be supplied by a caller
    /// (the public <c>CreateCommand</c>) and its <see cref="QueryDefinition.Joins"/> array is
    /// caller-owned.
    /// </summary>
    /// <param name="dataProvider">The context that executes the command, or <c>null</c> for an unbound clone.</param>
    /// <param name="definition">The shape to copy from.</param>
    protected QueryCommand(IDataContext? dataProvider, QueryDefinition definition)
        : this(dataProvider, definition, ownJoins: false)
    {
    }

    /// <summary>
    /// Initializes a command from a query shape, optionally taking ownership of the shape's joins.
    /// </summary>
    /// <param name="dataProvider">The context that executes the command, or <c>null</c> for an unbound clone.</param>
    /// <param name="definition">The shape to copy from.</param>
    /// <param name="resultType">The runtime result/projection type carried by this untyped command.</param>
    internal QueryCommand(IDataContext? dataProvider, QueryDefinition definition, Type resultType)
        : this(dataProvider, definition)
    {
        ResultType = resultType;
    }

    /// <summary>
    /// Initializes a command from a query shape, optionally taking ownership of the shape's joins.
    /// </summary>
    /// <param name="dataProvider">The context that executes the command, or <c>null</c> for an unbound clone.</param>
    /// <param name="definition">The shape to copy from.</param>
    /// <param name="ownJoins">
    /// When <c>true</c>, <see cref="QueryDefinition.Joins"/> was produced by this command's own
    /// construction path (the self-clone path and the fluent builders) and is not reachable from any
    /// live command, so it is installed directly instead of being copied again. Every definition supplied
    /// from outside — in particular the public <c>CreateCommand</c> — passes <c>false</c>, keeping a
    /// caller-owned array isolated from the command.
    /// </param>
    internal QueryCommand(IDataContext? dataProvider, QueryDefinition definition, bool ownJoins)
    {
        _dataContext = dataProvider;
        _exp = definition.Exp;
        _srcType = definition.SrcType;
        ProjectionType = definition.ProjectionType;
        IdentitySlotAliases = definition.IdentitySlotAliases;
        _condition = definition.Condition;
        _filterScope = definition.FilterScope ?? (definition.IgnoreFilters ? QueryFilterScope.AllFilters : QueryFilterScope.None);
        // Own a private array: the DML/paging clones and the external definition callers hand the
        // source's _joins here, and preparation writes the prepared copy back into the array
        // (PrepareJoin). Sharing the array would let one command's preparation rewrite a source's or
        // sibling's joins while it is already prepared, so a later re-render (storeInCache:false) read
        // the sibling's injected conditions. The elements stay shared by design: they are immutable apart
        // from preparation, which replaces the element with a copy instead of mutating it. ownJoins is
        // set only where the array was just produced for this command and no other command can reach it:
        // the fluent builders (EntityBuilder._joins?.ToArray()); every definition supplied from outside
        // keeps the defensive copy.
        _joins = definition.Joins is { } joins
            ? (ownJoins ? joins : (JoinExpression[])joins.Clone())
            : null;
        Paging = definition.Paging;
        _sorting = definition.Sorting;
        _groupExp = definition.Group;
        _having = definition.Having;
        Logger = definition.Logger;
        IsDistinct = definition.IsDistinct;
        GroupByWithTotals = definition.GroupByWithTotals;
        LimitBy = definition.LimitBy;
        DistinctOn = definition.DistinctOn;
        TableSample = definition.TableSample;
        Temporal = definition.Temporal;
        RowLock = definition.RowLock;
        SourceLockClause = definition.PrimarySourceLock;
        Final = definition.Final;
        SampleRatio = definition.SampleRatio;
        SampleOffset = definition.SampleOffset;
        Settings = definition.Settings;
        NavigationPaths = definition.NavigationPaths;
        _preWhere = definition.PreWhere;
        _arrayJoins = definition.ArrayJoins?.ToArray();
        _windows = definition.Windows;
        ArrayJoinKind = definition.ArrayJoinKind;
        BindArrayJoinElement = definition.BindArrayJoinElement;
    }
    /// <summary>
    /// Initializes a command by transferring the shape of an existing command. This is the copy
    /// constructor the internal clone and derivation paths use instead of materialising an intermediate
    /// <see cref="QueryDefinition"/> record and copying it field by field: the fields are read straight
    /// from <paramref name="source"/>, so a fluent step allocates one command and no shape record.
    /// </summary>
    /// <param name="dataProvider">The context that executes the command, or <c>null</c> for an unbound clone.</param>
    /// <param name="source">The command whose shape is transferred.</param>
    /// <param name="forCache">
    /// When <c>true</c>, the clone is the plan-cache key: the raw projection, condition and grouping are
    /// cleared and the joins are deep-cloned, exactly as the removed <c>CacheCloneDefinition</c> did.
    /// When <c>false</c>, the raw shape travels and the joins get a private array.
    /// </param>
    internal QueryCommand(IDataContext? dataProvider, QueryCommand source, bool forCache)
    {
        _dataContext = dataProvider;
        _exp = forCache ? null : source._exp;
        _srcType = source._srcType;
        ProjectionType = source.ProjectionType;
        IdentitySlotAliases = source.IdentitySlotAliases;
        _condition = forCache ? null : source._condition;
        _filterScope = source._filterScope;
        MappingVariant = source.MappingVariant;
        RouteEntityType = source.RouteEntityType;
        // Own a private array, exactly like the definition constructor: preparation writes the prepared
        // copy back into the array (PrepareJoin), so sharing it would let one command's preparation
        // rewrite a source's or sibling's joins. The cache clone deep-clones instead.
        _joins = forCache ? CloneForCache(source._joins) : CloneJoinArray(source._joins);
        Paging = source.Paging;
        _sorting = forCache ? CloneJoinArray(source._sorting) : source._sorting;
        TypeSelectionKind = source.TypeSelectionKind;
        TypeSelectionSourceType = source.TypeSelectionSourceType;
        _groupExp = forCache ? null : source._groupExp;
        _having = source._having;
        Logger = forCache ? null : source.Logger;
        IsDistinct = source.IsDistinct;
        // Effective preparation state travels with both clones (it is preparation-derived identity,
        // not raw source state), so a cache clone keeps the packaged component's effective shape.
        // It lives in the prepared payload, so an unprepared source transfers nothing (issue #319).
        if (source._preparedState is { } sourcePrepared)
        {
            var clonePrepared = Prepared;
            clonePrepared.EffectiveGroupingKeys = sourcePrepared.EffectiveGroupingKeys;
            clonePrepared.EffectiveHavingMode = sourcePrepared.EffectiveHavingMode;
            clonePrepared.EffectiveHaving = sourcePrepared.EffectiveHaving;
            clonePrepared.EffectiveSourcePredicate = sourcePrepared.EffectiveSourcePredicate;
            clonePrepared.EffectiveRequireDistinct = sourcePrepared.EffectiveRequireDistinct;
        }
        GroupByWithTotals = source.GroupByWithTotals;
        LimitBy = source.LimitBy;
        DistinctOn = source.DistinctOn;
        TableSample = source.TableSample;
        Temporal = source.Temporal;
        RowLock = source.RowLock;
        SourceLockClause = source.SourceLockClause;
        Final = source.Final;
        SampleRatio = source.SampleRatio;
        SampleOffset = source.SampleOffset;
        Settings = source.Settings;
        NavigationPaths = source.NavigationPaths;
        _preWhere = source._preWhere;
        _arrayJoins = CloneJoinArray(source._arrayJoins);
        _windows = source._windows;
        ArrayJoinKind = source.ArrayJoinKind;
        BindArrayJoinElement = source.BindArrayJoinElement;
    }

    /// <summary>
    /// Initializes a command from a stack-only <see cref="QueryShape"/>. The fluent builders pass their
    /// fields this way so a builder-to-command step allocates the command but no <see cref="QueryDefinition"/>
    /// record; the public <c>CreateCommand</c> definition overload keeps the caller-owned-array defence.
    /// </summary>
    /// <param name="dataProvider">The context that executes the command, or <c>null</c> for an unbound clone.</param>
    /// <param name="shape">The shape transferred from the builder.</param>
    /// <param name="ownJoins">
    /// When <c>true</c>, <see cref="QueryShape.Joins"/> is a fresh array no other command can reach
    /// (the builder's <c>_joins?.ToArray()</c>), so it is installed directly instead of being copied.
    /// </param>
    internal QueryCommand(IDataContext? dataProvider, QueryShape shape, bool ownJoins)
    {
        _dataContext = dataProvider;
        _exp = shape.Exp;
        _srcType = shape.SrcType;
        _condition = shape.Condition;
        _filterScope = shape.FilterScope ?? QueryFilterScope.None;
        MappingVariant = shape.MappingVariant;
        _joins = shape.Joins is { } joins
            ? (ownJoins ? joins : CloneJoinArray(joins)!)
            : null;
        Paging = shape.Paging;
        _sorting = shape.Sorting;
        _groupExp = shape.Group;
        _having = shape.Having;
        Logger = shape.Logger;
        IsDistinct = shape.IsDistinct;
        Final = shape.Final;
        SampleRatio = shape.SampleRatio;
        SampleOffset = shape.SampleOffset;
        Settings = shape.Settings;
        _preWhere = shape.PreWhere;
        _arrayJoins = shape.ArrayJoins?.ToArray();
        _windows = shape.Windows;
        ArrayJoinKind = shape.ArrayJoinKind;
        BindArrayJoinElement = shape.BindArrayJoinElement;
    }

    /// <summary>Shallow-clones a collaborator array with a private copy, or returns <c>null</c>.</summary>
    /// <typeparam name="T">The array element type.</typeparam>
    /// <param name="items">The array to copy, or <c>null</c>.</param>
    /// <returns>A private copy of <paramref name="items"/>, or <c>null</c>.</returns>
    private static T[]? CloneJoinArray<T>(T[]? items) => items is null ? null : (T[])items.Clone();

    /// <summary>
    /// Snapshot of this command's shape as a <see cref="QueryDefinition"/>, used by external readers and
    /// the test surface. Each read materialises a fresh record and it is deliberately not used by the
    /// internal clone paths (they transfer state directly and allocate no record).
    /// </summary>
    internal QueryDefinition Definition => BuildDefinition(_exp, _condition, _joins, _groupExp);
    /// <summary>Materialises the shape record once, substituting the four collaborator overrides.</summary>
    private QueryDefinition BuildDefinition(
        LambdaExpression? exp,
        LambdaExpression? condition,
        JoinExpression[]? joins,
        LambdaExpression? group) => new()
        {
            Exp = exp,
            SrcType = _srcType,
            ProjectionType = ProjectionType,
            IdentitySlotAliases = IdentitySlotAliases,
            Condition = condition,
            IgnoreFilters = !_filterScope.IsEmpty,
            FilterScope = _filterScope,
            Joins = joins,
            Paging = Paging,
            Sorting = _sorting,
            Group = group,
            Having = _having,
            Logger = Logger,
            IsDistinct = IsDistinct,
            GroupByWithTotals = GroupByWithTotals,
            LimitBy = LimitBy,
            DistinctOn = DistinctOn,
            TableSample = TableSample,
            Temporal = Temporal,
            RowLock = RowLock,
            PrimarySourceLock = SourceLockClause,
            Final = Final,
            SampleRatio = SampleRatio,
            SampleOffset = SampleOffset,
            Settings = Settings,
            PreWhere = _preWhere,
            ArrayJoins = _arrayJoins,
            Windows = _windows,
            ArrayJoinKind = ArrayJoinKind,
            BindArrayJoinElement = BindArrayJoinElement,
            NavigationPaths = NavigationPaths,
        };
    /// <summary>
    /// Applies the reference-navigation expansion performed at the start of preparation (#148-B D3):
    /// installs the rewritten lambdas and appends the injected navigation <c>LEFT JOIN</c>s after the
    /// command's declared joins. Preparation-local; the rewrite is idempotent so a re-preparation sees
    /// no navigation access and does not append duplicates.
    /// </summary>
    /// <summary>
    /// The joined parameters injected by a reference-navigation expansion, each mapped to its
    /// human-readable navigation path (#148-B D5). Preparation-local: set by
    /// <see cref="NavigationExpansion"/> and read by the projection-nullability check and the provider
    /// outer-join null-settings injection. Not part of the plan key.
    /// </summary>
    internal IReadOnlyDictionary<ParameterExpression, string>? NavigationPaths
    {
        get => _rawOptions?.NavigationPaths;
        set
        {
            if (value is not null)
                (_rawOptions ??= new QueryCommandRawOptions()).NavigationPaths = value;
            else if (_rawOptions is not null)
                _rawOptions.NavigationPaths = null;
        }
    }

    /// <summary>
    /// #148-B R2.1: the mapped-child-existence leg of a many-to-many collection correlation. Set only
    /// for the in-memory provider, which cannot nest a child-key subquery in a correlated
    /// subcommand's condition and so filters the junction source instead (see
    /// <see cref="InMemoryQueryBuilder"/>). Not part of the plan key; the condition already fixes the
    /// relationship shape.
    /// </summary>
    internal JunctionChildFilter? JunctionChildFilter
    {
        get => _rawOptions?.JunctionChildFilter;
        set
        {
            if (value is not null)
                (_rawOptions ??= new QueryCommandRawOptions()).JunctionChildFilter = value;
            else if (_rawOptions is not null)
                _rawOptions.JunctionChildFilter = null;
        }
    }

    /// <summary>
    /// #148-B R2.3: the in-memory descriptor of a multi-hop reference-navigation chain. When set, the
    /// in-memory correlated evaluator walks the hops directly against the registered datasets instead of
    /// building a nested correlated subquery (which the evaluator cannot bind). Set only for the
    /// in-memory provider and only on the correlated command the chain was lowered to.
    /// </summary>
    internal InMemoryNavigationChain? NavigationChain
    {
        get => _rawOptions?.NavigationChain;
        set
        {
            if (value is not null)
                (_rawOptions ??= new QueryCommandRawOptions()).NavigationChain = value;
            else if (_rawOptions is not null)
                _rawOptions.NavigationChain = null;
        }
    }

    /// <summary>
    /// #148-B r3 A3′: marks the correlated <c>count_big</c> subcommand a navigation <c>Count()</c> /
    /// property <c>Count</c> / <c>LongCount()</c> was lowered to. The SQL renderer uses it as the
    /// provenance of the outer checked <c>long-&gt;int</c> narrowing (so it suppresses the in-database
    /// <c>cast(... as int)</c> for exactly this origin, never by node shape alone); the query preparer
    /// uses it to tag the materialized Int32 column. Preparation-local; carried with clones but not
    /// part of the plan key (the command's own projection/ResultType already describes the shape).
    /// </summary>
    internal bool IsWideNavigationCount { get; set; }

    internal void ApplyNavigationExpansion(
        LambdaExpression? projection,
        LambdaExpression? condition,
        LambdaExpression? having,
        LambdaExpression? group,
        LambdaExpression? preWhere,
        Sorting[]? sorting,
        JoinExpression[] navigationJoins)
    {
        ArgumentNullException.ThrowIfNull(navigationJoins);

        if (projection is not null) _exp = projection;
        if (condition is not null) _condition = condition;
        if (having is not null) _having = having;
        if (group is not null) _groupExp = group;
        if (preWhere is not null) _preWhere = preWhere;
        if (sorting is not null) _sorting = sorting;

        _joins = _joins is { Length: > 0 } existing ? [.. existing, .. navigationJoins] : navigationJoins;
    }

    /// <summary>The logger that receives command-preparation diagnostics, or <c>null</c> when logging is disabled.</summary>
    public ILogger? Logger { get; }
    /// <summary>The prepared <c>FROM</c> source, or <c>null</c> before preparation.</summary>
    public FromExpression? From { get => _from; set => _from = value; }
    /// <summary>The prepared projection columns, or <c>null</c> before preparation.</summary>
    public SelectExpression[]? SelectList => _selectList;
    /// <summary>The prepared <c>GROUP BY</c> columns, or <c>null</c> when the query has no grouping.</summary>
    public SelectExpression[]? GroupingList => Prep?.GroupingList;

    /// <summary>
    /// Effective grouping keys derived from <see cref="IQueryPreparationDescriptor"/> contributions,
    /// separate from the raw <c>_group</c> field. <c>null</c> when no grouping contribution is present.
    /// An empty (non-null) list denotes an explicit global aggregation.
    /// </summary>
    internal IReadOnlyList<LambdaExpression>? EffectiveGroupingKeys
    {
        get => Prep?.EffectiveGroupingKeys;
        set => Prepared.EffectiveGroupingKeys = value;
    }

    /// <summary>How the effective HAVING is handled by the grouping contribution.</summary>
    internal QueryPreparationHavingMode EffectiveHavingMode
    {
        get => Prep?.EffectiveHavingMode ?? QueryPreparationHavingMode.Unchanged;
        set => Prepared.EffectiveHavingMode = value;
    }

    /// <summary>The replacement HAVING when <see cref="EffectiveHavingMode"/> is <see cref="QueryPreparationHavingMode.Replace"/>.</summary>
    internal LambdaExpression? EffectiveHaving
    {
        get => Prep?.EffectiveHaving;
        set => Prepared.EffectiveHaving = value;
    }

    /// <summary>An additive source predicate AND-ed into the effective source condition.</summary>
    internal LambdaExpression? EffectiveSourcePredicate
    {
        get => Prep?.EffectiveSourcePredicate;
        set => Prepared.EffectiveSourcePredicate = value;
    }

    /// <summary>Whether DISTINCT is required (monotonic OR) by any contribution.</summary>
    internal bool EffectiveRequireDistinct
    {
        get => Prep?.EffectiveRequireDistinct ?? false;
        set => Prepared.EffectiveRequireDistinct = value;
    }
    /// <summary>The entity type the command reads from, or <c>null</c> for a command without a source type.</summary>
    public Type? EntityType => _srcType;
    /// <summary>Whether the command has been prepared and its cached plan hashes are current.</summary>
    public bool IsPrepared
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _isPrepared;
    }
    /// <summary>The <c>WHERE</c> predicate lambda, or <c>null</c> when there is none.</summary>
    public Expression? Condition => _condition;
    /// <summary>
    /// The original projection lambda. Exposed internally so the in-memory grouped path can rewrite
    /// aggregate calls in the projection body; SQL providers use <see cref="SelectList"/> instead.
    /// </summary>
    internal LambdaExpression? ProjectionExpression => _exp;
    /// <summary>The join clauses declared for the query, or <c>null</c> when there are none.</summary>
    public JoinExpression[]? Joins => _joins;
    /// <summary>Whether the prepared plan may be stored in and reused from the plan cache; set to <c>false</c> for commands that must not be cached.</summary>
    public bool Cache
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => !_dontCache;
        set => _dontCache = !value;
    }
    /// <summary>
    /// Whether the command disables any global query filter declared for its entity type: <see langword="true"/>
    /// both when every filter is disabled (the all-or-nothing form) and when a selective scope disables
    /// only some filters. Setting it is all-or-nothing — <see langword="true"/> disables every filter and
    /// <see langword="false"/> clears the scope — because a <see langword="bool"/> cannot express a
    /// selective disable; use the builder's selective <c>IgnoreFilters</c> overloads for that. The
    /// authoritative state is <see cref="FilterScope"/>. Assigning a different value discards the current
    /// preparation, because the injected filters and the prepared condition change.
    /// </summary>
    public bool IgnoreFilters
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => !_filterScope.IsEmpty;
        set => SetFilterScope(value ? QueryFilterScope.AllFilters : QueryFilterScope.None);
    }
    /// <summary>
    /// The selective query-filter scope disabled for this command. Part of the command's state (not of
    /// the plan key: the injected condition already captures the effective filter set), so equal scopes
    /// share a cached plan and different scopes do not. Assigning a different scope invalidates the
    /// current preparation, because the injected filters — and therefore the prepared condition and its
    /// plan hashes — change.
    /// </summary>
    internal QueryFilterScope FilterScope
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _filterScope;
        set => SetFilterScope(value);
    }
    /// <summary>
    /// Installs a selective filter scope, discarding the current preparation when it actually changes.
    /// Without the discard an already-prepared command would keep the condition built for the previous
    /// scope (and its memoized plan key), silently reusing the wrong filtered plan.
    /// </summary>
    private void SetFilterScope(QueryFilterScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (ReferenceEquals(_filterScope, scope) || _filterScope.Equals(scope))
            return;

        _filterScope = scope;

        if (_isPrepared)
            ResetPreparation();
    }
    internal QueryCommand? FromQuery => From?.SubQuery;
    internal bool OneColumn { get; set; }
    /// <summary>
    /// When <c>true</c>, the JSON preparation path captures a recursive JSON shape description (including
    /// nested constructions and expanded entity items) and lowers its scalar descendants into the prepared
    /// select list, instead of collapsing a nested construction into one opaque column. Set only on the
    /// JSON stream clone; ordinary query preparation never sets it.
    /// </summary>
    internal bool JsonShapeMode
    {
        get => Prep?.JsonShapeMode ?? false;
        set => Prepared.JsonShapeMode = value;
    }
    /// <summary>
    /// The recursively captured JSON projection shape stored by the JSON-only preparer when
    /// <see cref="JsonShapeMode"/> is set; <see langword="null"/> for an ordinary (non-JSON) preparation or a
    /// shape the JSON preparer did not need to take over.
    /// </summary>
    internal JsonShapeNode? JsonShape
    {
        get => Prep?.JsonShape;
        set => Prepared.JsonShape = value;
    }
    /// <summary>
    /// When <c>true</c>, the planner compiles no row mapper: the command is read as a single scalar
    /// value. Set by the <c>ForJson</c>/<c>ForXml</c> terminals, whose whole result set collapses into
    /// one document column.
    /// </summary>
    internal bool DocumentMode { get; set; }
    /// <summary>Whether the command uses a single-row terminal shape.</summary>
    public bool SingleRow { get; set; }

    // Assigned only when core constructs the per-context AnyCommand. Still require the
    // owning context and the exact exists projection before lowering an Any terminal.
    internal bool IsAnyTerminalArtifact { get; set; }
    /// <summary>
    /// Whether the query returns distinct rows.
    /// </summary>
    public bool IsDistinct { get; internal set; }
    /// <summary>
    /// Whether the projection was declared through <c>SelectGroup</c>: the grouping keys are inferred
    /// from the projection's scalar outputs instead of a <see cref="GroupBy"/> lambda. Part of the plan
    /// key, so a <c>SelectGroup</c> plan never shares an entry with an equivalent explicit form.
    /// </summary>
    /// <summary>
    /// Whether the grouping carries the <c>WITH TOTALS</c> modifier (ClickHouse). Only meaningful when
    /// the command has a grouping list; a dialect that does not support it rejects the command when its
    /// SQL is built.
    /// </summary>
    public bool GroupByWithTotals { get; internal set; }
    /// <summary>
    /// The <c>LIMIT n BY expr</c> clause (ClickHouse), or <c>null</c> when the query has none. A dialect
    /// that does not support it rejects the command when its SQL is built.
    /// </summary>
    internal LimitByClause? LimitBy
    {
        get => _rawOptions?.LimitBy;
        set
        {
            if (value is not null)
                (_rawOptions ??= new QueryCommandRawOptions()).LimitBy = value;
            else if (_rawOptions is not null)
                _rawOptions.LimitBy = null;
        }
    }
    /// <summary>The prepared key columns of <see cref="LimitBy"/>, or <c>null</c> when there is none.</summary>
    internal SelectExpression[]? LimitByColumns => Prep?.LimitByColumns;
    /// <summary>
    /// The <c>DISTINCT ON (expr, ...)</c> clause (PostgreSQL), or <c>null</c> when the query has none. A
    /// dialect that does not support it rejects the command when its SQL is built.
    /// </summary>
    internal DistinctOnClause? DistinctOn
    {
        get => _rawOptions?.DistinctOn;
        set
        {
            if (value is not null)
                (_rawOptions ??= new QueryCommandRawOptions()).DistinctOn = value;
            else if (_rawOptions is not null)
                _rawOptions.DistinctOn = null;
        }
    }
    /// <summary>The prepared key columns of <see cref="DistinctOn"/>, or <c>null</c> when there is none.</summary>
    internal SelectExpression[]? DistinctOnColumns => Prep?.DistinctOnColumns;
    /// <summary>The prepared left key columns of a keyed set operation, or <c>null</c> when there is none.</summary>
    internal SelectExpression[]? SetKeyColumns => Prep?.SetKeyColumns;
    /// <summary>The prepared right key columns of a keyed set operation, or <c>null</c> when there is none.</summary>
    internal SelectExpression[]? SetRightKeyColumns => Prep?.SetRightKeyColumns;

    internal (string Name, Expression Expression)? DerivedOutputColumn
    {
        get => _rawOptions?.DerivedOutputColumn;
        set
        {
            if (value is not null)
                (_rawOptions ??= new QueryCommandRawOptions()).DerivedOutputColumn = value;
            else if (_rawOptions is not null)
                _rawOptions.DerivedOutputColumn = null;
        }
    }

    /// <summary>Sets the prepared projection columns. Engine-owned structural primitive for query components.</summary>
    public void SetComponentSelectList(SelectExpression[]? value) => _selectList = value;

    /// <summary>Sets the prepared WHERE predicate. Engine-owned structural primitive for query components.</summary>
    public void SetComponentPreparedCondition(Expression? value) => PreparedCondition = value;

    /// <summary>Gets the prepared WHERE predicate. Engine-owned structural primitive for query components.</summary>
    public Expression? GetComponentPreparedCondition() => PreparedCondition;

    /// <summary>Sets the ORDER BY columns. Engine-owned structural primitive for query components.</summary>
    public void SetComponentSorting(Sorting[]? value) => _sorting = value;

    // #368: component state is stored flat — no per-command holder allocation and no one-element array.
    // `_components` is polymorphic: none, a single `IQueryComponent`, or an `IReadOnlyList<IQueryComponent>`.
    // The read-only view is cached on the first read of the public property; the render shape is
    // render-scoped and never shared by Clone.
    private ComponentSet _components;
    private IReadOnlyList<IQueryComponent>? _componentsView;
    internal IReadOnlyList<IQueryComponentDescriptor>? _preparedComponents
    {
        get => Prep?.PreparedComponents;
        set => Prepared.PreparedComponents = value;
    }
    internal IReadOnlyList<IQueryComponentDescriptor>? _preparedComponentsView
    {
        get => Prep?.PreparedComponentsView;
        set => Prepared.PreparedComponentsView = value;
    }
    internal QueryCommand? _componentRenderShape
    {
        get => Prep?.ComponentRenderShape;
        set => Prepared.ComponentRenderShape = value;
    }

    /// <summary>
    /// The query components attached to this command, or <c>null</c> when there are none. Assigning a
    /// different list is an identity change: the memoized plan key is dropped together with the prepared
    /// descriptors computed under it, so a caller can never leave a stale prepared identity attached.
    /// The returned list is a read-only view over the shared backing list, so a downcast cannot mutate
    /// the list every clone sees; a single component is exposed through a one-item view object, never a
    /// one-element array.
    /// </summary>
    public IReadOnlyList<IQueryComponent>? Components
    {
        get
        {
            if (_components.IsEmpty) return null;
            if (_componentsView is not null) return _componentsView;
            return _componentsView = _components.State is IReadOnlyList<IQueryComponent> list
                ? AsReadOnly(list)
                : new SingleComponentList(_components[0]);
        }
        set
        {
            if (ReferenceEquals(_components.State, value)) return;
            _components = new ComponentSet(value);
            _componentsView = null;
            InvalidatePlanKey();
        }
    }

    /// <summary>
    /// Allocation-free access to the same state for the capture, comparison and fingerprint paths:
    /// no one-element array and no view object is materialised on the way in.
    /// </summary>
    internal ComponentSet ComponentsState => _components;

    /// <summary>
    /// Stores the component state without allocating a one-element array or a holder. Accepts a single
    /// <see cref="IQueryComponent"/>, an <see cref="IReadOnlyList{T}"/> of components, or <c>null</c>.
    /// </summary>
    internal void SetComponents(object? state)
    {
        if (ReferenceEquals(_components.State, state)) return;
        _components = new ComponentSet(state);
        _componentsView = null;
        InvalidatePlanKey();
    }

    /// <summary>
    /// Allocation-free component state: none, a single component, or an immutable component list. The
    /// struct lives inside the command, so a one-component command pays neither a holder object nor a
    /// one-element array.
    /// </summary>
    internal readonly struct ComponentSet
    {
        private readonly object? _state;

        internal ComponentSet(object? state) => _state = state;

        internal object? State => _state;

        internal int Count => _state switch
        {
            null => 0,
            IReadOnlyList<IQueryComponent> list => list.Count,
            _ => 1,
        };

        internal bool IsEmpty => _state is null || _state is IReadOnlyList<IQueryComponent> { Count: 0 };

        internal IQueryComponent this[int index] => _state is IReadOnlyList<IQueryComponent> list
            ? list[index]
            : (IQueryComponent)_state!;
    }

    /// <summary>One-item read-only view, so a single component needs no one-element array.</summary>
    private sealed class SingleComponentList : IReadOnlyList<IQueryComponent>
    {
        private readonly IQueryComponent _component;

        internal SingleComponentList(IQueryComponent component) => _component = component;

        public int Count => 1;

        public IQueryComponent this[int index] => index == 0
            ? _component
            : throw new ArgumentOutOfRangeException(nameof(index));

        public IEnumerator<IQueryComponent> GetEnumerator() => Enumerate();

        private IEnumerator<IQueryComponent> Enumerate()
        {
            yield return _component;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>
    /// The prepared query-component descriptors, or <c>null</c> when there are none. The engine owns the
    /// list; assigning it re-keys the command because the descriptors are part of the plan identity. The
    /// returned list is a read-only view over the shared backing list.
    /// </summary>
    public IReadOnlyList<IQueryComponentDescriptor>? PreparedComponents
    {
        get
        {
            if (_preparedComponents is null) return null;
            return _preparedComponentsView ??= AsReadOnly(_preparedComponents);
        }
        set
        {
            _preparedComponents = value;
            _preparedComponentsView = null;

            // Descriptors are part of the plan identity: a memoized key built under the previous list
            // must not survive the assignment. Cleared unconditionally, exactly as before the
            // component state moved into its holder.
            _planKey = null;
            _planKeySql = null;
        }
    }

    private static IReadOnlyList<T>? AsReadOnly<T>(IReadOnlyList<T>? source)
        => source switch
        {
            null => null,
            ReadOnlyCollection<T> view => view,
            IList<T> list => new ReadOnlyCollection<T>(list),
            _ => new ReadOnlyCollection<T>(new List<T>(source)),
        };

    /// <summary>
    /// The command shape the attached components produced on the cache-miss render, reused by the
    /// parameter-refresh pass instead of re-running <see cref="IQueryComponent.BuildQuery"/>. Render-scoped
    /// engine state: dropped with the plan key and on reset, never part of the plan identity.
    /// </summary>
    internal QueryCommand? ComponentRenderShape
    {
        get => _componentRenderShape;
        set => _componentRenderShape = value;
    }

    /// <summary>
    /// Whether this command is the child query of an eager load that carries a per-parent
    /// <c>Limit</c>/<c>Offset</c>/<c>Page</c>. When set, the builder lowers the command to a
    /// <c>row_number() over (partition by &lt;child key&gt; ...)</c> derived table and applies the page
    /// bounds to each partition, so the paging is per parent instead of global. It is an internal
    /// execution detail of the eager loader; a command with no eager load never sets it.
    /// </summary>
    internal bool PerParentPaging { get; set; }
    /// <summary>
    /// The child-side partition selector used by <see cref="PerParentPaging"/> (the load's child key
    /// selector, whose parameter is the child entity type). Prepared into
    /// <see cref="PerParentPartitionColumns"/> during preparation.
    /// </summary>
    internal LambdaExpression? PerParentPartition { get; set; }
    /// <summary>The prepared partition columns of <see cref="PerParentPaging"/>, or <c>null</c> when absent.</summary>
    internal SelectExpression[]? PerParentPartitionColumns => Prep?.PerParentPartitionColumns;
    /// <summary>
    /// Whether a <see cref="PerParentPaging"/> command is rendered as a nested derived source (the
    /// single-query eager join) rather than as a top-level statement (the split child loader). A nested
    /// derived table must not carry the child's output <c>ORDER BY</c> - it is meaningless inside the
    /// join and is rejected by SQL Server - while the split statement keeps it so the loaded children
    /// preserve the child query's order. Set before preparation; a rendering detail, not query state.
    /// </summary>
    internal bool PerParentPagingEmbedded { get; set; }
    /// <summary>
    /// The <c>TABLESAMPLE</c> table modifier, or <c>null</c> when the query has none. A dialect that does
    /// not support it rejects the command when its SQL is built.
    /// </summary>
    internal TableSampleClause? TableSample
    {
        get => _rawOptions?.TableSample;
        set
        {
            if (value is not null)
                (_rawOptions ??= new QueryCommandRawOptions()).TableSample = value;
            else if (_rawOptions is not null)
                _rawOptions.TableSample = null;
        }
    }
    /// <summary>
    /// The <c>FOR SYSTEM_TIME</c> temporal-table clause, or <c>null</c> when the query has none. A
    /// dialect that does not support it rejects the command when its SQL is built.
    /// </summary>
    internal TemporalClause? Temporal
    {
        get => _rawOptions?.Temporal;
        set
        {
            if (value is not null)
                (_rawOptions ??= new QueryCommandRawOptions()).Temporal = value;
            else if (_rawOptions is not null)
                _rawOptions.Temporal = null;
        }
    }
    /// <summary>
    /// The trailing <c>FOR UPDATE</c>/<c>FOR SHARE</c> row-locking clause, or <c>null</c> when the query
    /// has none. A dialect that does not support it rejects the command when its SQL is built.
    /// </summary>
    internal LockClause? RowLock
    {
        get => _rawOptions?.RowLock;
        set
        {
            if (value is not null)
                (_rawOptions ??= new QueryCommandRawOptions()).RowLock = value;
            else if (_rawOptions is not null)
                _rawOptions.RowLock = null;
        }
    }
    /// <summary>
    /// The source-level row lock requested for the primary physical source, or <c>null</c> when none was
    /// requested. During preparation it is transferred to the resolved <c>FromExpression.SourceLock</c>
    /// (and validated); a whole-query <see cref="RowLock"/> cannot be combined with it.
    /// </summary>
    internal LockClause? SourceLockClause
    {
        get => _rawOptions?.SourceLockClause;
        set
        {
            if (value is not null)
                (_rawOptions ??= new QueryCommandRawOptions()).SourceLockClause = value;
            else if (_rawOptions is not null)
                _rawOptions.SourceLockClause = null;
        }
    }
    /// <summary>Whether the query carries the ClickHouse <c>FINAL</c> modifier.</summary>
    public bool Final { get; internal set; }
    /// <summary>The ClickHouse <c>SAMPLE</c> ratio (a value in <c>[0, 1]</c>), or <c>null</c> when absent.</summary>
    public double? SampleRatio { get; internal set; }
    /// <summary>The ClickHouse <c>SAMPLE ... OFFSET</c> value; zero when absent.</summary>
    public double SampleOffset { get; internal set; }
    /// <summary>The trailing ClickHouse <c>SETTINGS</c> entries, or <c>null</c> when there are none.</summary>
    public IReadOnlyList<KeyValuePair<string, string>>? Settings
    {
        get => _rawOptions?.Settings;
        internal set
        {
            if (value is not null)
                (_rawOptions ??= new QueryCommandRawOptions()).Settings = value;
            else if (_rawOptions is not null)
                _rawOptions.Settings = null;
        }
    }
    /// <summary>The ClickHouse <c>PREWHERE</c> predicate, or <c>null</c> when there is none.</summary>
    public LambdaExpression? PreWhere => _preWhere;
    /// <summary>
    /// The raw <c>ARRAY JOIN</c> declarations carried by this command, or <c>null</c> when the clause is
    /// absent. The native raw-plan route reads it as one of the clauses that makes a command ineligible.
    /// </summary>
    internal LambdaExpression[]? ArrayJoins => _arrayJoins;
    /// <summary>
    /// The named window definitions declared for this query (<c>WINDOW w AS (...)</c>), or <c>null</c>
    /// when the query declares none. A dialect that does not support the clause rejects a command that
    /// carries them when its SQL is built.
    /// </summary>
    public IReadOnlyList<WindowDefinition>? Windows => _windows;
    /// <summary>
    /// The prepared ClickHouse <c>ARRAY JOIN</c> expressions, or <c>null</c> when the clause is absent.
    /// A dialect that does not support it rejects the command when its SQL is built. Internal so the
    /// mutable prepared array cannot be reached from outside and used to corrupt the plan-cache key.
    /// </summary>
    internal IReadOnlyList<Expression>? ArrayJoinExpressions => Prep?.PreparedArrayJoin;
    /// <summary>The <c>ARRAY JOIN</c> kind (plain or <c>LEFT</c>) shared by <see cref="ArrayJoinExpressions"/>.</summary>
    public ArrayJoinKind ArrayJoinKind { get; internal set; }
    /// <summary>
    /// Whether the last <c>ARRAY JOIN</c> expression is aliased as the element referenced by
    /// <see cref="ArrayJoinProjection{TEntity, TElement}.Element"/>.
    /// </summary>
    internal bool BindArrayJoinElement { get; set; }
    /// <summary>The prepared <see cref="PreWhere"/> expression, or <c>null</c> when there is none.</summary>
    internal Expression? PreparedPreWhere
    {
        get => Prep?.PreparedPreWhere;
        set => Prepared.PreparedPreWhere = value;
    }
    /// <summary>Shape hash of any captured value-list in <see cref="PreparedPreWhere"/>; zero when none.</summary>
    internal int PreWhereShapeHash
    {
        get => Prep?.PreWhereShapeHash ?? 0;
        set => Prepared.PreWhereShapeHash = value;
    }
    /// <summary>Whether <see cref="PreparedPreWhere"/> contains a top-level value-list whose shape is refreshed per run.</summary>
    internal bool HasPreWhereInValues
    {
        get => Prep?.HasPreWhereInValues ?? false;
        set => Prepared.HasPreWhereInValues = value;
    }
    internal bool IgnoreColumns { get; set; }
    /// <summary>The commands referenced by correlated subqueries in this command's expressions, in registration order; empty until preparation registers one.</summary>
    public IReadOnlyList<QueryCommand> ReferencedQueries => _referencedQueries!;
    /// <summary>The sort columns declared for the query, or <c>null</c> when the query has no <c>ORDER BY</c>.</summary>
    public Sorting[]? Sorting => _sorting;
    /// <summary>An extension slot for provider- or consumer-specific data; the core engine never reads or writes it.</summary>
    public object? CustomData { get => _customData; set => _customData = value; }
    /// <summary>The context that executes the command, or <c>null</c> for an unbound cached clone.</summary>
    public IDataContext? DataContext { get => _dataContext; set => _dataContext = value; }
    /// <summary>
    /// Common table expressions declared for this command, in declaration order, or <c>null</c> when
    /// the command has none. The list renders as a <c>with</c> clause ahead of the outer select and
    /// participates in the plan cache key.
    /// </summary>
    public IReadOnlyList<CteDefinition>? Ctes { get => _ctes; internal set => _ctes = value; }

    /// <summary>
    /// The typed recursive self-reference for which this command is the anchor, or <c>null</c> when the
    /// command is not the anchor of a typed recursive CTE. A member read over this command must resolve
    /// to the anchor projection's declared output aliases (the recursive CTE's column names) instead of
    /// re-rendering the anchor body: a constant or other non-column anchor projection would otherwise
    /// inline a literal and emit an unaddressable column such as <c>t1.1</c>.
    /// </summary>
    internal CteReference? TypedRecursiveAnchor { get; set; }

    /// <summary>
    /// True when any common table expression carried by this command, at any declaration depth, has a
    /// data-modifying body (<c>INSERT</c>/<c>UPDATE</c>/<c>DELETE ... RETURNING</c>). Such a statement is
    /// side-effecting and its plan must not be shared; the planner reads this to bypass the plan cache
    /// call-locally instead of clearing the sticky <see cref="Cache"/> flag.
    /// </summary>
    /// <remarks>
    /// The getter first scans the command's own flat declaration list for a data-modifying body. When a
    /// declaration carries further nested <c>Ctes</c>, a prepared command returns immediately: preparation
    /// has already hoisted the transitive declaration tree into that flat list, so the mutation-first scan
    /// is complete and no recursive visited set is needed on the warm path. Only an unprepared
    /// (not-yet-hoisted) command recurses over the declaration tree, with a reference-identity
    /// <see cref="HashSet{T}"/> so a cyclic declaration graph still terminates.
    /// <para>
    /// That recursion follows exactly the tree <see cref="CteHoister.Hoist"/> flattens (a CTE body's own
    /// <c>Ctes</c>), because that is the only tree the renderer can lift into the statement's top-level
    /// <c>WITH</c>. A declaration reachable only through a derived table, join, set-operation branch or
    /// correlated reference is not hoisted and is rejected by
    /// <see cref="CteHoister.EnsureNoUnhoistedCtes"/> during preparation, before the cache lookup/store
    /// gates, so it cannot be cached either.
    /// </para>
    /// </remarks>
    internal bool HasDataModifyingCte
    {
        get
        {
            // Fast path for a prepared/hoisted command: CteHoister flattens the declaration tree into
            // one list, so a data-modifying body is found by scanning that list directly. No visited
            // set and no recursion — the per-lookup walk on the warm read path stays allocation-free.
            if (_ctes is not { Count: > 0 } ctes)
                return false;

            for (var i = 0; i < ctes.Count; i++)
            {
                if (ctes[i].Mutation is not null)
                    return true;
            }

            // No declaration body carries its own CTEs, so there is no deeper body to search: an
            // all-read flat list must not allocate a traversal set.
            var nested = false;
            for (var i = 0; i < ctes.Count; i++)
            {
                if (ctes[i].Query._ctes is { Count: > 0 })
                {
                    nested = true;
                    break;
                }
            }

            if (!nested)
                return false;

            // A prepared command's flat list is already the complete hoisted declaration tree
            // (PrepareCommand -> PrepareCtes), so every reachable mutation is in `ctes` and the flat
            // scan above is conclusive: a nested body's own declarations are present at top level. The
            // recursive probe would find nothing and only allocate its visited set on every warm lookup.
            if (IsPrepared)
                return false;

            // A CTE body declares its own CTEs on an unprepared (not-yet-hoisted) graph: recurse with a
            // reference-identity visited set so a mutation nested deeper is still found and a cyclic
            // declaration graph terminates. The set is allocated only on this cold path.
            var visited = new HashSet<QueryCommand>(ReferenceEqualityComparer.Instance) { this };
            for (var i = 0; i < ctes.Count; i++)
            {
                if (HasDataModifyingCteIn(ctes[i].Query, visited))
                    return true;
            }

            return false;
        }
    }

    /// <summary>
    /// True when any common table expression in this command's graph carries a deferred bulk-insert
    /// body whose application source has not been materialized yet. Such a command must be authorized
    /// before preparation renders the body, and its statement is never cached (it is data-modifying).
    /// </summary>
    internal bool HasDeferredBulkCte
    {
        get
        {
            if (_ctes is not { Count: > 0 } ctes)
                return false;

            var visited = new HashSet<QueryCommand>(ReferenceEqualityComparer.Instance) { this };
            for (var i = 0; i < ctes.Count; i++)
            {
                var cte = ctes[i];
                if (cte.Mutation is { } mutation)
                {
                    if (mutation.IsDeferred)
                        return true;
                    if (mutation.Source is { } source && HasDeferredBulkCteIn(source, visited))
                        return true;
                }

                if (HasDeferredBulkCteIn(cte.Query, visited))
                    return true;
            }

            return false;
        }
    }

    private static bool HasDeferredBulkCteIn(QueryCommand command, HashSet<QueryCommand> visited)
    {
        if (!visited.Add(command))
            return false;
        if (command._ctes is not { Count: > 0 } ctes)
            return false;

        for (var i = 0; i < ctes.Count; i++)
        {
            var cte = ctes[i];
            if (cte.Mutation is { } mutation)
            {
                if (mutation.IsDeferred)
                    return true;
                if (mutation.Source is { } source && HasDeferredBulkCteIn(source, visited))
                    return true;
            }

            if (HasDeferredBulkCteIn(cte.Query, visited))
                return true;
        }

        return false;
    }

    internal IReadOnlyDictionary<CteMutation, object>? CaptureDeferredBulkCteSnapshots()
    {
        if (_ctes is not { Count: > 0 })
            return null;

        Dictionary<CteMutation, object>? snapshots = null;
        var visited = new HashSet<QueryCommand>(ReferenceEqualityComparer.Instance);
        CollectDeferredBulkCteSnapshots(this, visited, ref snapshots);
        return snapshots;
    }

    private static void CollectDeferredBulkCteSnapshots(
        QueryCommand command,
        HashSet<QueryCommand> visited,
        ref Dictionary<CteMutation, object>? snapshots)
    {
        if (!visited.Add(command) || command._ctes is not { Count: > 0 } ctes)
            return;

        for (var i = 0; i < ctes.Count; i++)
        {
            var cte = ctes[i];
            if (cte.Mutation is { } mutation)
            {
                if (mutation.IsDeferred)
                {
                    snapshots ??= new Dictionary<CteMutation, object>(ReferenceEqualityComparer.Instance);
                    if (!snapshots.ContainsKey(mutation))
                        snapshots.Add(mutation, mutation.CaptureSnapshot());
                }

                if (mutation.Source is { } source)
                    CollectDeferredBulkCteSnapshots(source, visited, ref snapshots);
            }

            CollectDeferredBulkCteSnapshots(cte.Query, visited, ref snapshots);
        }
    }

    /// <summary>
    /// Whether this command should emit the <c>JoinInto.MultipleCollections</c> diagnostic on its next
    /// plan preparation — i.e. on the plan-cache miss — because the pair command is built from two or more
    /// collection navigations and no join suppressed it. The diagnostic is best-effort: a plan served from
    /// cache does not re-emit it. Diagnostic-only state: it is deliberately <b>not</b> part of the plan key
    /// and is cleared once the warning has been emitted, so a command warns at most once per preparation,
    /// with suppression applying to the first plan-cache population.
    /// </summary>
    internal bool PendingJoinIntoCartesianWarning { get; set; }

    /// <summary>
    /// Whether this denormalized pair command (<c>JoinInto</c> or a single-query <c>LoadWith</c>) joins at
    /// least one side with an outer join, so a provider whose outer join fills the unmatched side with
    /// defaults (ClickHouse) must inject its query-local null-producing setting
    /// (<see cref="ISqlDialect.OuterJoinNullSettings"/>). Set by <c>EntityBuilder.CreatePairCommand</c> on
    /// the SQL path only; the provider-neutral injection lives in
    /// <c>NavigationExpansion.ApplyProviderOuterJoinNullSettings</c>, which also honors it for a command
    /// whose joins come from a navigation expansion.
    /// </summary>
    internal bool NeedsOuterJoinNullSettings { get; set; }

    /// <summary>
    /// The raw-source global-filter skips collected during the current preparation, or <see langword="null"/>
    /// when no bound filter was skipped. Emitted by the planner on the next plan-cache miss (and cleared
    /// there) so a skipped filter warns once per completed preparation and never on a cache hit. Not part
    /// of the plan key: it carries only diagnostic data (entity name, filter key, reason, missing column
    /// names), never SQL text, table names, parameters or captured values.
    /// </summary>
    internal List<RawSourceFilterSkip>? PendingRawSourceFilterSkips { get; set; }

    /// <summary>
    /// The bound raw/named join filters collected during the current preparation whose join has no
    /// <c>ON</c> clause (CROSS/APPLY). They are deferred until the main-source filter pass so they can be
    /// re-rooted onto the projection's join alias and placed in <c>WHERE</c>; a CROSS/APPLY join must never
    /// fabricate an <c>ON</c> clause. Preparation-local scratch: reset at the start of every preparation
    /// and never part of the plan key.
    /// </summary>
    internal List<PendingCrossJoinFilter>? PendingCrossJoinFilters { get; set; }

    /// <summary>
    /// One bound join filter deferred to the main-source filter pass because its CROSS/APPLY join has no
    /// <c>ON</c> clause. Carries the resolved predicate so a builder-function filter is invoked exactly
    /// once, plus the join's source ordinal for alias re-rooting.
    /// </summary>
    /// <param name="Binding">The binding declared on the joined source.</param>
    /// <param name="SourceOrdinal">The join's source ordinal (zero-based join index plus one).</param>
    /// <param name="Filter">The resolved filter metadata.</param>
    /// <param name="Lambda">The filter predicate, resolved once.</param>
    internal readonly record struct PendingCrossJoinFilter(FromExpression.EntityBinding Binding, int SourceOrdinal, IQueryFilterMetadata Filter, LambdaExpression Lambda);

    /// <summary>
    /// One skipped global query filter on an explicitly bound raw/named source. Carries diagnostic data
    /// only; <see cref="MissingColumns"/> is a comma-joined list of declared column names or <c>null</c>
    /// for the undetermined case.
    /// </summary>
    /// <param name="EntityType">The bound entity type name (no namespace).</param>
    /// <param name="SourceOrdinal">The source ordinal within the command (0 for the main source).</param>
    /// <param name="FilterKey">The filter key, or <c>""</c> for an anonymous filter.</param>
    /// <param name="Reason"><c>MissingColumns</c> or <c>UndeterminedColumns</c>.</param>
    /// <param name="MissingColumns">The required column names absent from the declared shape, if any.</param>
    internal readonly record struct RawSourceFilterSkip(string EntityType, int SourceOrdinal, string FilterKey, string Reason, string? MissingColumns);

    private static bool HasDataModifyingCteIn(QueryCommand command, HashSet<QueryCommand> visited)
    {
        if (command._ctes is not { Count: > 0 } ctes)
            return false;

        if (!visited.Add(command))
            return false;

        for (var i = 0; i < ctes.Count; i++)
        {
            var cte = ctes[i];
            if (cte.Mutation is not null)
                return true;

            if (HasDataModifyingCteIn(cte.Query, visited))
                return true;
        }

        return false;
    }

    internal bool ContainsRawSql(bool includeUnmappedSqlSources = false)
    {
        if (CustomData is RawSqlOverride ||
            (Ctes is not { Count: > 0 } && IsDirectRawSource(From, null, includeUnmappedSqlSources)))
            return true;
        if (From is not ({ SubQuery: not null } or { TemporarySource: not null } or { Pivot: not null }) &&
            Joins is not { Length: > 0 } && UnionQuery is null &&
            Ctes is not { Count: > 0 } && ReferencedQueries is not { Count: > 0 })
            return false;
        return ContainsRawSql(this, new HashSet<QueryCommand>(ReferenceEqualityComparer.Instance), null, includeUnmappedSqlSources);
    }

    private static bool IsDirectRawSource(FromExpression? source, RawSqlCteScope? scope, bool includeUnmappedSqlSources) =>
        source is { RawSqlSource: not null } or { TableExpressionOverride: not null } ||
        (includeUnmappedSqlSources &&
         (QueryPreparer.IsUnmappedSqlSource(source) || IsUnmappedNamedSource(source, scope))) ||
        (source is { IsExplicitTableSource: true, SourceBinding: null } &&
         (source.HasQualificationOverride ||
           !(scope?.Contains(source.Table) ?? false)));

    private static bool IsUnmappedNamedSource(FromExpression? source, RawSqlCteScope? scope) =>
        source is
        {
            Table.Length: > 0, HasMappedTableProvenance: false, SourceBinding: null,
            HasColumnShape: false, TemporarySource: null, IsTableVariableSource: false, BatchTableVariableOwner: null
        } && (source.HasQualificationOverride || !(scope?.Contains(source.Table) ?? false));

    private sealed record RawSqlCteScope(string Name, RawSqlCteScope? Parent)
    {
        internal bool Contains(string? name)
        {
            for (RawSqlCteScope? scope = this; scope is not null; scope = scope.Parent)
                if (string.Equals(scope.Name, name, StringComparison.Ordinal))
                    return true;
            return false;
        }
    }

    private static bool ContainsRawSql(QueryCommand command, HashSet<QueryCommand> active, RawSqlCteScope? scope, bool includeUnmappedSqlSources)
    {
        if (!active.Add(command))
            return false;
        try
        {
            if (command.CustomData is RawSqlOverride)
                return true;
            if (command.Ctes is { } ctes)
            {
                foreach (var cte in ctes)
                {
                    if (ContainsRawSql(cte.Mutation?.Source ?? cte.Query, active, scope, includeUnmappedSqlSources))
                        return true;
                    scope = new RawSqlCteScope(cte.Name, scope);
                }
            }
            if (IsRawSource(command.From))
                return true;
            if (command.Joins is { } joins)
                foreach (var join in joins)
                    if (IsRawSource(join.From))
                        return true;
            if (command.UnionQuery is { } union && ContainsRawSql(union, active, scope, includeUnmappedSqlSources))
                return true;
            if (command.ReferencedQueries is { } references)
                foreach (var reference in references)
                    if (ContainsRawSql(reference, active, scope, includeUnmappedSqlSources))
                        return true;
            return false;
        }
        finally
        {
            // A shared node may be reached from another scope; only break cycles on this path.
            active.Remove(command);
        }

        bool IsRawSource(FromExpression? source) =>
            IsDirectRawSource(source, scope, includeUnmappedSqlSources) ||
            (source?.SubQuery is { } subquery && ContainsRawSql(subquery, active, scope, includeUnmappedSqlSources)) ||
            (source?.TemporarySource is { } temporary && ContainsRawSql(temporary.Source, active, null, includeUnmappedSqlSources)) ||
            (source?.Pivot is { } pivot && IsRawSource(pivot.Inner));
    }
    /// <summary>
    /// Statement-level query hints attached to this command (for example SQL Server <c>RECOMPILE</c>),
    /// or <c>null</c> when the command has none. How they are rendered is provider specific; a dialect
    /// that does not implement query hints rejects a command that carries them.
    /// </summary>
    public IReadOnlyList<string>? Hints { get => _hints; internal set => _hints = value; }
    /// <summary>Appends <paramref name="hints"/> to the command's hint list, ignoring null/blank entries.</summary>
    internal void AddHints(string[]? hints)
    {
        if (hints is null || hints.Length == 0) return;

        var list = _hints is null ? new List<string>(hints.Length) : new List<string>(_hints);

        for (var i = 0; i < hints.Length; i++)
        {
            var hint = hints[i];
            if (!string.IsNullOrWhiteSpace(hint))
                list.Add(hint);
        }

        if (list.Count > 0)
            _hints = list;
    }
    /// <summary>
    /// An optional query tag rendered as a block comment (<c>/* tag */</c>) immediately after the
    /// <c>SELECT</c> keyword, so the statement can be identified in logs, profilers and server-side
    /// query stores. Set through <c>WithTag</c>. When <c>null</c> no comment is emitted and the plan
    /// key is unchanged. The tag is part of the plan key, so two commands that differ only in their
    /// tag never share a cached plan.
    /// </summary>
    public string? Tag { get; internal set; }
    /// <summary>
    /// Table-level hints attached to the command's physical <c>FROM</c> table (for example SQL Server
    /// <c>nolock</c>), or <c>null</c> when there are none. How they are rendered is provider specific;
    /// a dialect that does not implement table hints rejects a command that carries them.
    /// </summary>
    public IReadOnlyList<string>? TableHints
    {
        get => _rawOptions?.TableHints;
        internal set
        {
            if (value is not null)
                (_rawOptions ??= new QueryCommandRawOptions()).TableHints = value;
            else if (_rawOptions is not null)
                _rawOptions.TableHints = null;
        }
    }
    /// <summary>
    /// Index hints attached to the command's physical <c>FROM</c> table (MySQL/MariaDB
    /// <c>USE|FORCE|IGNORE INDEX</c>, SQLite <c>INDEXED BY</c>/<c>NOT INDEXED</c>, SQL Server
    /// <c>WITH (INDEX(...))</c>), or <c>null</c> when there are none. A dialect without a native form
    /// (see <see cref="ISqlDialect.IndexHints"/>) rejects a command that carries them.
    /// </summary>
    public IReadOnlyList<string>? IndexHints
    {
        get => _rawOptions?.IndexHints;
        internal set
        {
            if (value is not null)
                (_rawOptions ??= new QueryCommandRawOptions()).IndexHints = value;
            else if (_rawOptions is not null)
                _rawOptions.IndexHints = null;
        }
    }
    /// <summary>The intent of <see cref="IndexHints"/> (<c>USE</c>, <c>FORCE</c> or <c>IGNORE</c>).</summary>
    public IndexHintKind IndexHintKind { get; internal set; }
    /// <summary>
    /// Hints applied to every physical table in this command's scope (for example SQL Server
    /// <c>WITH (...)</c> on the primary and joined tables, or a <c>pg_hint_plan</c>/MySQL optimizer
    /// comment listing the participating aliases), or <c>null</c> when there are none. Set through the
    /// fluent <c>WithTablesInScopeHint</c> modifier. A dialect that supports neither form rejects the
    /// command when its SQL is built.
    /// </summary>
    public IReadOnlyList<string>? TablesInScopeHints
    {
        get => _rawOptions?.TablesInScopeHints;
        internal set
        {
            if (value is not null)
                (_rawOptions ??= new QueryCommandRawOptions()).TablesInScopeHints = value;
            else if (_rawOptions is not null)
                _rawOptions.TablesInScopeHints = null;
        }
    }
    /// <summary>
    /// Per-command override of identifier quoting: <c>true</c> quotes physical table/column names with
    /// the provider's delimiter, <c>false</c> emits them verbatim, and <c>null</c> inherits the
    /// context default (<c>DataContextBuilder.UseQuotedIdentifiers</c>). Set through
    /// <c>WithQuotedIdentifiers</c>.
    /// </summary>
    public bool? QuoteIdentifiers { get; internal set; }
    /// <summary>
    /// The identifier-quoting flag resolved for this command during preparation: the command override
    /// when present, otherwise the context default. It is part of the plan key (the inherited value
    /// must not let two contexts with different defaults share a cached plan).
    /// </summary>
    internal bool ResolvedQuoteIdentifiers;
    /// <summary>
    /// Per-command override of the naming convention applied to auto-derived table/column names:
    /// <see langword="null"/> inherits the context default
    /// (<c>DataContextBuilder.UseNamingConvention</c>). Set through <c>WithNamingConvention</c>.
    /// </summary>
    public INamingConvention? NamingConvention { get; internal set; }
    /// <summary>
    /// The naming convention resolved for this command during preparation: the command override when
    /// present, otherwise the context default. It is part of the plan key (the inherited value must
    /// not let two contexts with different defaults share a cached plan).
    /// </summary>
    internal INamingConvention? ResolvedNamingConvention;
    /// <summary>
    /// Per-command override of the letter case in which SQL keywords are emitted: <see langword="null"/>
    /// inherits the context default (<c>DataContextBuilder.UseKeywordCase</c>). Set through
    /// <c>WithKeywordCase</c>.
    /// </summary>
    public KeywordCase? KeywordCase { get; internal set; }
    /// <summary>
    /// The keyword case resolved for this command during preparation: the command override when present,
    /// otherwise the context default. It is part of the plan key (the inherited value must not let two
    /// contexts with different defaults share a cached plan).
    /// </summary>
    internal KeywordCase ResolvedKeywordCase;
    /// <summary>
    /// Per-query override of the command timeout in seconds: <see langword="null"/> inherits the
    /// context default (<c>DataContextBuilder.UseCommandTimeout</c>), and a value of zero or less means
    /// the provider default. Set through <c>WithCommandTimeout</c>.
    /// </summary>
    public int? CommandTimeout { get; internal set; }
    /// <summary>
    /// The command timeout resolved for this command during preparation: the command override when
    /// present, otherwise the context default; <see langword="null"/> when neither is set and the
    /// provider default applies. It is part of the plan key (the inherited value must not let two
    /// contexts with different defaults share a cached command).
    /// </summary>
    internal int? ResolvedCommandTimeout;
    /// <summary>
    /// The trailing <c>FOR JSON</c> clause (SQL Server), or <c>null</c> when the result set is returned
    /// as rows. A dialect that does not implement it rejects a command that carries it.
    /// </summary>
    public ForJsonClause? ForJsonClause
    {
        get => _rawOptions?.ForJsonClause;
        internal set
        {
            if (value is not null)
                (_rawOptions ??= new QueryCommandRawOptions()).ForJsonClause = value;
            else if (_rawOptions is not null)
                _rawOptions.ForJsonClause = null;
        }
    }
    /// <summary>
    /// The trailing <c>FOR XML</c> clause (SQL Server), or <c>null</c> when the result set is returned
    /// as rows. Mutually exclusive with <see cref="ForJsonClause"/>.
    /// </summary>
    public ForXmlClause? ForXmlClause
    {
        get => _rawOptions?.ForXmlClause;
        internal set
        {
            if (value is not null)
                (_rawOptions ??= new QueryCommandRawOptions()).ForXmlClause = value;
            else if (_rawOptions is not null)
                _rawOptions.ForXmlClause = null;
        }
    }
    /// <summary>The <c>GROUP BY</c> key selector, or <c>null</c> when the query has no grouping.</summary>
    public LambdaExpression? GroupBy { get => _groupExp; }
    /// <summary>
    /// The super-aggregate modifier applied to the grouping list (<c>ROLLUP</c>/<c>CUBE</c>), or
    /// <see cref="GroupingType.None"/> for a plain <c>GROUP BY</c>. Only meaningful when a grouping
    /// list is present.
    /// </summary>
    public GroupingType GroupingType { get; internal set; }
    /// <summary>
    /// The explicit grouping sets (0-based indices into the grouping list) used when
    /// <see cref="GroupingType"/> is <see cref="NextORM.Core.GroupingType.GroupingSets"/>, or
    /// <c>null</c> otherwise. An empty set yields the grand total.
    /// </summary>
    public IReadOnlyList<int[]>? GroupingSets { get; internal set; }
    /// <summary>The <c>HAVING</c> predicate lambda, or <c>null</c> when there is none.</summary>
    public LambdaExpression? Having { get => _having; }
    /// <summary>The second operand of the command's set operation, or <c>null</c> when the command carries none.</summary>
    public QueryCommand? UnionQuery { get => _union; }
    /// <summary>The set operation (<c>UNION</c>/<c>INTERSECT</c>/<c>EXCEPT</c> and their <c>ALL</c> variants) applied to the query.</summary>
    public UnionType UnionType { get => _unionType; }
    /// <summary>The left key selector of a keyed set operation (<c>UnionBy</c>/<c>IntersectBy</c>/<c>ExceptBy</c>), or <c>null</c> for a whole-element operation.</summary>
    internal LambdaExpression? SetKeySelector => _setKeySelector;
    /// <summary>The right key selector of a keyed set operation, or <c>null</c> when the right operand already projects the keys (keyed intersect/except over a key projection).</summary>
    internal LambdaExpression? SetRightKeySelector => _setRightKeySelector;
    /// <summary>The expressions registered as correlated outer references during preparation, or <c>null</c> when there are none.</summary>
    public IReadOnlyList<Expression>? OuterReferences => _outerRefs;

    /// <summary>
    /// The registry that owns the <see cref="ReferencedQueries"/> and <see cref="OuterReferences"/>
    /// this command's expressions resolve against when it was built as a correlated subquery. Nested
    /// commands share the root command's registry, so the renderer - which always resolves references
    /// against the root - can resolve markers registered one or more correlation levels up.
    /// </summary>
    internal IQueryRegistry? OuterRegistry
    {
        get => _rawOptions?.OuterRegistry;
        set
        {
            if (value is not null)
                (_rawOptions ??= new QueryCommandRawOptions()).OuterRegistry = value;
            else if (_rawOptions is not null)
                _rawOptions.OuterRegistry = null;
        }
    }

    /// <summary>
    /// True for the projection types a scalar <c>Single</c>/<c>SingleOrDefault</c> subquery can guard
    /// itself against a second row on a dialect that does not enforce cardinality: the guard raises a
    /// database error through a numeric overflow, so only numeric (and nullable numeric) projections
    /// are supported.
    /// </summary>
    internal static bool IsCardinalityGuardable(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        return underlying == typeof(int) || underlying == typeof(long) || underlying == typeof(short)
            || underlying == typeof(byte) || underlying == typeof(double) || underlying == typeof(float)
            || underlying == typeof(decimal);
    }

    /// <summary>
    /// The outermost registry in the <see cref="OuterRegistry"/> chain (this command when it has no
    /// outer registry).
    /// </summary>
    internal IQueryRegistry RootRegistry
    {
        get
        {
            IQueryRegistry registry = this;
            while (registry is QueryCommand { OuterRegistry: { } owner })
                registry = owner;
            return registry;
        }
    }

    /// <summary>
    /// Sets the prepared projection columns. Used only by internal lowering paths that build detached
    /// command variants; never mutates the original command.
    /// </summary>
    internal void SetSelectList(SelectExpression[]? value) => _selectList = value;

    /// <summary>
    /// Sets the prepared grouping columns. Used only by internal lowering paths that build detached
    /// command variants; never mutates the original command.
    /// </summary>
    internal void SetGroupingList(SelectExpression[]? value) => Prepared.GroupingList = value;

    /// <summary>
    /// Sets the prepared join list. Used only by internal lowering paths that build detached command
    /// variants; never mutates the original command.
    /// </summary>
    internal void SetJoins(JoinExpression[]? value) => _joins = value;

    /// <summary>
    /// Sets the prepared sorting. Used only by internal lowering paths that build detached command
    /// variants; never mutates the original command.
    /// </summary>
    internal void SetSorting(Sorting[]? value) => _sorting = value;

    /// <summary>
    /// Discards every prepared piece (from, columns, grouping, conditions, array joins and hashes) so the
    /// command is prepared again on its next execution. Called after a clone is mutated.
    /// </summary>
    public virtual void ResetPreparation()
    {
        _isPrepared = false;
        // Clear the prepared payload in place, never allocate it for a derived clone (issue #319).
        if (_preparedState is { } preparedState)
        {
            preparedState.GroupingList = null;
            preparedState.LimitByColumns = null;
            preparedState.DistinctOnColumns = null;
            preparedState.SetKeyColumns = null;
            preparedState.SetRightKeyColumns = null;
            preparedState.PerParentPartitionColumns = null;
            preparedState.PreparedArrayJoin = null;
            preparedState.WhereBasePlanHash = 0;
            preparedState.PreparedCondition = null;
            preparedState.PreparedHaving = null;
            preparedState.PreparedPreWhere = null;
            preparedState.PreWhereShapeHash = 0;
            preparedState.WhereValueListShape = null;
            preparedState.PreWhereValueListShape = null;
            preparedState.HasPreWhereInValues = false;
            preparedState.InValuesPartitions = null;
            preparedState.HasTopLevelInValues = false;
            preparedState.LookupPartitions = null;
            preparedState.ShapeScanned = false;
            preparedState.ShapeValuesStable = false;
            preparedState.HasUnkeyedTupleInValues = false;
            preparedState.HasUnkeyedSqlShape = false;
            preparedState.ReferencedQueries = null;
            preparedState.OuterRefs = null;
            preparedState.OuterRefBindings = null;
            preparedState.ApplyLeftOwners = null;
            preparedState.EffectiveGroupingKeys = null;
            preparedState.EffectiveHavingMode = QueryPreparationHavingMode.Unchanged;
            preparedState.EffectiveHaving = null;
            preparedState.EffectiveSourcePredicate = null;
            preparedState.EffectiveRequireDistinct = false;
            preparedState.PreparedComponents = null;
            preparedState.PreparedComponentsView = null;
            preparedState.ComponentRenderShape = null;
            preparedState.JsonShapeMode = false;
            preparedState.JsonShape = null;
        }
        _selectList = null;
        _from = null;
        InValuesShapeHash = 0;
        // Correlated subqueries and outer references are registered while preparing (#148-B: the
        // navigation collection terminals add one referenced command per terminal). A re-preparation
        // rebuilds them from scratch; keeping the previous lists would append duplicates on every
        // reset/prepare cycle, changing the plan key and growing the registry without bound.
        // The per-preparation occurrence bindings (#324) are rebuilt from the JOIN structure on the
        // next preparation, exactly like the outer references they are paired with.
        ReferencedQueriesPlanHash = 0;
        // The JSON-only preparation state is per-preparation: a re-prepared or derived command must not
        // retain a stale captured descriptor (or remain in JSON shape mode) from a previous JSON stream.
        InvalidatePlanKey();

        _dataContext?.ResetPreparation(this);
    }

    internal void ReplaceCommand(QueryCommand cmd, int idx)
    {
#if DEBUG
        if (_dataContext != cmd._dataContext)
            throw new InvalidOperationException("Different data context");
#endif

        if (_referencedQueries is null) throw new InvalidOperationException("Referenced queries must be initialized");

        _referencedQueries[idx] = cmd;

        // #501: the renderer resolves every outer-reference marker against this (root) command's
        // lists, so they must describe the replacement, not the subquery this shared command was
        // created with. A replacement prepared standalone registered its references (and its
        // #324 occurrence bindings) on itself; adopt that exact state — by reference, so a cached
        // clone of the previous replacement keeps its own lists — and re-root the replacement
        // under this registry, exactly as the factory path does when the wrapper first prepares
        // its subquery. Without this a repeat Any re-rendered the previous subquery's bindings
        // (slot/owner mismatch) or, after a plain first query, dereferenced a null list.
        var registryOwner = cmd.RootRegistry as QueryCommand;
        _outerRefs = registryOwner is not null ? registryOwner._outerRefs : cmd._outerRefs;
        _outerRefBindings = registryOwner is not null ? registryOwner._outerRefBindings : cmd._outerRefBindings;
        cmd.OuterRegistry = this;

        // The replacement can change which invocation values affect rendering.
        // Recompute cache eligibility for the current referenced graph.
        HasUnkeyedSqlShape = QueryPreparer.ScanUnkeyedSqlShape(this);
        // The shared Any/Count command swaps its referenced subquery in place between executions
        // without resetting: the plan key it was prepared under no longer describes the query.
        InvalidatePlanKey();
    }
    int IQueryRegistry.AddCommand(QueryCommand cmd)
    {
        // A nested command shares the root registry so the renderer (which resolves
        // ReferencedQueries against the root command) sees the same list the visitor appended to.
        if (OuterRegistry is { } owner) return owner.AddCommand(cmd);

#if DEBUG
        if (_isPrepared) throw new InvalidOperationException("QueryCommand prepared");

        if (!cmd.IsPrepared) throw new InvalidOperationException("QueryCommand must be prepared");
#endif

        _referencedQueries ??= [];
        var idx = _referencedQueries.Count;
        _referencedQueries.Add(cmd);
        return idx;
    }

    /// <summary>Attaches a set operation to this command, chaining it onto an existing operation when one is present.</summary>
    /// <param name="queryCommand">The second operand of the set operation.</param>
    /// <param name="unionType">The kind of set operation to apply.</param>
    protected void SetOperation(QueryCommand queryCommand, UnionType unionType)
        => SetOperation(queryCommand, unionType, null, null);

    /// <summary>
    /// Attaches a keyed set operation to this command, chaining it onto an existing operation when
    /// one is present. The key selectors belong to the node that receives the operation: when the
    /// call chains onto a tail, they are stored on that tail node, exactly like <paramref name="unionType"/>.
    /// </summary>
    /// <param name="queryCommand">The second operand of the set operation.</param>
    /// <param name="unionType">The kind of set operation to apply.</param>
    /// <param name="keySelector">The key selector over this command's element type, or <c>null</c> for a whole-element operation.</param>
    /// <param name="rightKeySelector">The key selector over the second operand's element type, or <c>null</c> when the second operand already projects the keys.</param>
    protected void SetOperation(QueryCommand queryCommand, UnionType unionType, LambdaExpression? keySelector, LambdaExpression? rightKeySelector)
    {
        if (_union is null)
        {
            _union = queryCommand;
            _unionType = unionType;
            _setKeySelector = keySelector;
            _setRightKeySelector = rightKeySelector;
        }
        else
        {
            // The tail is shared: a.Union(b) stores the caller's operand b by reference, and
            // CopyTo(copyAll:true) hands the same tail to the next clone. Appending in place would
            // therefore rewrite a live command — the caller's operand b, or the command this clone was
            // derived from — so chaining (a.Union(b).Except(c)) would silently give b an EXCEPT.
            // Own a private copy of the tail before appending; ownership recursion keeps every level
            // private, and the rendered SQL is unchanged.
            var tail = _union;
            _union = tail.Clone();
            // Clone drops the execution-only IgnoreColumns flag; preserve the tail operand's
            // wildcard shape across the chaining clone (#494).
            _union.IgnoreColumns = tail.IgnoreColumns;
            _union.SetOperation(queryCommand, unionType, keySelector, rightKeySelector);
        }
    }

    /// <summary>Drops the set operation so the first operand can be executed on its own.</summary>
    internal void ClearUnion()
    {
        _union = null;
        _unionType = UnionType.None;
        _setKeySelector = null;
        _setRightKeySelector = null;
    }

    /// <summary>Registers an expression as a correlated outer reference and returns its index.</summary>
    /// <param name="node">The expression that references an outer query.</param>
    /// <returns>The zero-based index of the reference in the command's outer-reference list.</returns>
    public int AddOuterReference(Expression node)
    {
        // See IQueryRegistry.AddCommand: outer references live on the root registry so a marker
        // registered while preparing a nested command is resolvable when the root is rendered.
        if (OuterRegistry is { } owner) return owner.AddOuterReference(node);

        var outerRefs = _outerRefs ??= [];

        var idx = outerRefs.Count;

        outerRefs.Add(node);
        // Keep the binding table index-aligned with the reference list once it exists.
        _outerRefBindings?.Add(null);

        return idx;
    }

    /// <summary>
    /// Registers a correlated APPLY outer reference together with its immutable occurrence binding
    /// (#324) and returns its index. The index pairing with <see cref="OuterReferences"/> is identical
    /// to <see cref="AddOuterReference"/>; the binding only records an owner parameter instance and a
    /// one-based left-row slot, never an alias or render index.
    /// </summary>
    /// <param name="node">The expression that references the APPLY's left row.</param>
    /// <param name="owner">The APPLY lambda parameter instance that owns the referenced left row.</param>
    /// <param name="slot">The one-based slot among the owner's FROM plus preceding ordered joins.</param>
    /// <returns>The zero-based index of the reference in the command's outer-reference list.</returns>
    internal int AddBoundOuterReference(Expression node, ParameterExpression owner, int slot)
    {
        if (OuterRegistry is QueryCommand root) return root.AddBoundOuterReference(node, owner, slot);
        if (OuterRegistry is not null)
            throw new InvalidOperationException(
                "A correlated APPLY occurrence binding can only be registered on a QueryCommand outer registry.");

        var outerRefs = _outerRefs ??= [];
        var idx = outerRefs.Count;
        outerRefs.Add(node);

        var bindings = _outerRefBindings;
        if (bindings is null)
        {
            // The table starts at the first bound reference; earlier legacy references stay unbound.
            bindings = new List<OuterReferenceBinding?>(idx + 1);
            for (var i = 0; i < idx; i++)
                bindings.Add(null);
            _outerRefBindings = bindings;
        }

        bindings.Add(new OuterReferenceBinding(owner, slot));
        return idx;
    }

    /// <summary>
    /// Returns the occurrence binding of the outer reference registered at <paramref name="index"/>, or
    /// <see langword="null"/> for a legacy unbound reference (scalar subquery or single-entity APPLY).
    /// </summary>
    /// <param name="index">The zero-based index into <see cref="OuterReferences"/>.</param>
    internal OuterReferenceBinding? GetOuterReferenceBinding(int index)
    {
        if (OuterRegistry is QueryCommand root) return root.GetOuterReferenceBinding(index);
        return _outerRefBindings is { } bindings && (uint)index < (uint)bindings.Count ? bindings[index] : null;
    }

    /// <summary>
    /// Records that <paramref name="owner"/> is the left row of a correlated APPLY whose addressable
    /// prefix has <paramref name="slots"/> sources (FROM plus the joins that precede it). The scope is
    /// disposed after the applied query has been built; it is preparation-transient state and is never
    /// copied or cached.
    /// </summary>
    /// <param name="owner">The APPLY lambda parameter.</param>
    /// <param name="slots">The number of addressable left-prefix slots.</param>
    /// <returns>A scope that removes the registration when disposed.</returns>
    internal ApplyLeftOwnerScope PushApplyLeftOwner(ParameterExpression owner, int slots)
    {
        (_applyLeftOwners ??= []).Add((owner, slots));
        return new ApplyLeftOwnerScope(this, owner, slots);
    }

    /// <summary>
    /// Returns the number of left-prefix slots of <paramref name="owner"/> when this command is
    /// currently building that APPLY's applied query, or <see langword="false"/> for any other
    /// parameter (a legacy single-entity APPLY, a scalar-subquery parameter, or a truly outer one).
    /// </summary>
    /// <param name="owner">The parameter a member access is rooted at.</param>
    /// <param name="slots">The number of addressable left-prefix slots.</param>
    internal bool TryGetApplyLeftSlotCount(ParameterExpression owner, out int slots)
    {
        if (_applyLeftOwners is { Count: > 0 } owners)
        {
            for (var i = owners.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(owners[i].Owner, owner))
                {
                    slots = owners[i].Slots;
                    return true;
                }
            }
        }

        slots = 0;
        return false;
    }

    /// <summary>Scoped registration of one APPLY left-row owner (see <see cref="PushApplyLeftOwner"/>).</summary>
    internal readonly struct ApplyLeftOwnerScope : IDisposable
    {
        private readonly QueryCommand _command;
        private readonly ParameterExpression _owner;
        private readonly int _slots;

        internal ApplyLeftOwnerScope(QueryCommand command, ParameterExpression owner, int slots)
        {
            _command = command;
            _owner = owner;
            _slots = slots;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (_command._applyLeftOwners is not { Count: > 0 } owners)
                return;

            for (var i = owners.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(owners[i].Owner, _owner) && owners[i].Slots == _slots)
                {
                    owners.RemoveAt(i);
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Executes the command and returns its rows boxed, so a runtime-built projection command can be
    /// stitched by <c>JoinInto</c> without a compile-time result type. A typed command overrides this
    /// with its own materializer; the base implementation is the <see cref="ResultType"/>-driven boxed
    /// path used by a non-generic command.
    /// </summary>
    /// <param name="params">Positional parameter values.</param>
    /// <returns>The materialized rows, boxed.</returns>
    internal virtual List<object?> ToObjectList(ReadOnlySpan<object?> @params)
    {
        if (ResultType is null)
            throw new NotSupportedException("Only a query command with a result type can be executed for JoinInto stitching.");

        if (_dataContext is InMemoryDataContext inMemoryContext)
            return inMemoryContext.ToObjectList(this, @params);

        if (_dataContext is DataContext dataContext)
            return dataContext.ToObjectList(this, @params);

        throw new NotSupportedException("The untyped (boxed) execution path requires a database context.");
    }

    /// <summary>Asynchronous counterpart of <see cref="ToObjectList"/>.</summary>
    /// <param name="params">Positional parameter values.</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <returns>A task producing the materialized rows, boxed.</returns>
    internal virtual async Task<List<object?>> ToObjectListAsync(object[] @params, CancellationToken cancellationToken)
    {
        if (ResultType is null)
            throw new NotSupportedException("Only a query command with a result type can be executed for JoinInto stitching.");

        if (_dataContext is InMemoryDataContext inMemoryContext)
            return await inMemoryContext.ToObjectListAsync(this, @params, cancellationToken).ConfigureAwait(false);

        if (_dataContext is DataContext dataContext)
            return await dataContext.ToObjectListAsync(this, @params, cancellationToken).ConfigureAwait(false);

        throw new NotSupportedException("The untyped (boxed) execution path requires a database context.");
    }

}


/// <summary>
/// Immutable per-preparation binding of one correlated outer reference to a slot of its APPLY's left
/// row (#324). <see cref="Owner"/> is the APPLY lambda parameter instance (occurrence identity, never
/// the parameter name or CLR type) and <see cref="Slot"/> is the one-based position of the referenced
/// source among the owner's FROM plus preceding ordered joins. No alias or render index is stored, so
/// this value never becomes a plan-cache key input; it is rebuilt on every preparation.
/// </summary>
/// <param name="Owner">The APPLY lambda parameter instance that owns the referenced left row.</param>
/// <param name="Slot">The one-based left-row slot (FROM is 1, the first preceding join is 2, ...).</param>
internal readonly record struct OuterReferenceBinding(ParameterExpression Owner, int Slot);
