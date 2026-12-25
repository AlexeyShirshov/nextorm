using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NextORM.Core;
// public class BaseEntity
// {
//     protected BaseEntity()
//     {
//     }
//     protected static readonly IDictionary<IDataContext, Lazy<QueryCommand<bool>>> _anyCommandCache = new ConcurrentDictionary<IDataContext, Lazy<QueryCommand<bool>>>();
// }
/// <summary>
/// Fluent, immutable query builder over a mapped entity type; created by
/// <c>IDataContext.From&lt;TEntity&gt;()</c>.
/// </summary>
/// <typeparam name="TEntity">The mapped entity type the query projects.</typeparam>
public partial class EntityBuilder<TEntity> : ICloneable, IEagerLoadNodeSource, IQueryCommandSource, IAggregateProjectionHost //IAsyncEnumerable<TEntity>
{
    // private const string AnyCommandProperty = "NextORM.Core.AnyCommand";
    #region Fields
    /// <summary>
    /// The data context this builder creates commands from and resolves sources against, or <c>null</c>
    /// when the builder composes an unbound, context-independent source (a runtime TVF descriptor).
    /// Context-dependent operations must go through <see cref="RequireContext"/>, never this field.
    /// </summary>
    protected readonly IDataContext? _dataProvider;
    private EntityBuilderExtras<TEntity>? _extras;
    // Shared by clones; null means defaults.
    private EntityBuilderHintsAndOverrides? _hintsAndOverrides;
    private QueryCommand? _query;
    private Expression<Func<TEntity, bool>>? _condition;
    private QueryFilterScope _filterScope = QueryFilterScope.None;
    private MappingVariant _mappingVariant = MappingVariant.Default;
    private bool _hasExplicitLimit;
    private LambdaExpression? _group;
    private LimitByClause? _limitBy
    {
        get => _extras?.LimitBy;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.LimitBy = null;
                return;
            }

            (_extras ??= new()).LimitBy = value;
        }
    }
    private DistinctOnClause? _distinctOn
    {
        get => _extras?.DistinctOn;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.DistinctOn = null;
                return;
            }

            (_extras ??= new()).DistinctOn = value;
        }
    }
    // #362 AC7: the attached components live in one reference field, never two: null means none, a
    // single `IQueryComponent` means exactly one (the common case, no list), and a
    // `List<IQueryComponent>` means two or more. Keeping the no-component builder at one added
    // reference instead of two is what keeps the untouched construction path as close to the
    // pre-cycle allocation as the class layout allows.
    private object? _componentState
    {
        get => _extras?.ComponentState;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.ComponentState = null;
                return;
            }

            (_extras ??= new()).ComponentState = value;
        }
    }
    private TableSampleClause? _tablesample
    {
        get => _extras?.Tablesample;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.Tablesample = null;
                return;
            }

            (_extras ??= new()).Tablesample = value;
        }
    }
    private TemporalClause? _temporal
    {
        get => _extras?.Temporal;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.Temporal = null;
                return;
            }

            (_extras ??= new()).Temporal = value;
        }
    }
    private LockClause? _rowLock
    {
        get => _extras?.RowLock;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.RowLock = null;
                return;
            }

            (_extras ??= new()).RowLock = value;
        }
    }
    private LockClause? _sourceLock
    {
        get => _extras?.SourceLock;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.SourceLock = null;
                return;
            }

            (_extras ??= new()).SourceLock = value;
        }
    }
    private LambdaExpression? _preWhere
    {
        get => _extras?.PreWhere;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.PreWhere = null;
                return;
            }

            (_extras ??= new()).PreWhere = value;
        }
    }
    private List<LambdaExpression>? _arrayJoins
    {
        get => _extras?.ArrayJoins;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.ArrayJoins = null;
                return;
            }

            (_extras ??= new()).ArrayJoins = value;
        }
    }
    private ArrayJoinKind _arrayJoinKind
    {
        get => _extras?.ArrayJoinKind ?? default;
        set
        {
            if (value == default)
            {
                if (_extras is not null) _extras.ArrayJoinKind = value;
                return;
            }

            (_extras ??= new()).ArrayJoinKind = value;
        }
    }
    private List<WindowDefinition>? _windows
    {
        get => _extras?.Windows;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.Windows = null;
                return;
            }

            (_extras ??= new()).Windows = value;
        }
    }
    private Type? _sourceEntityType;
    private bool _bindArrayJoinElement;
    private List<KeyValuePair<string, string>>? _settings
    {
        get => _extras?.Settings;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.Settings = null;
                return;
            }

            (_extras ??= new()).Settings = value;
        }
    }
    private Expression<Func<TEntity, bool>>? _having;
    private List<Sorting>? _sorting;
    private List<IEagerLoadSpec<TEntity>>? _loadSpecs
    {
        get => _extras?.LoadSpecs;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.LoadSpecs = null;
                return;
            }

            (_extras ??= new()).LoadSpecs = value;
        }
    }
    private List<IJoinIntoSpec<TEntity>>? _joinIntos
    {
        get => _extras?.JoinIntos;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.JoinIntos = null;
                return;
            }

            (_extras ??= new()).JoinIntos = value;
        }
    }
    private EagerLoadMode _eagerLoadMode;
    private CollectionSlotShape _collectionSlotShape;
    /// <summary>The join clauses collected so far, or <c>null</c> when the query has no joins.</summary>
    protected List<JoinExpression>? _joins;
    private string? _table;
    private FromExpression? _from;
    private string? _subQueryHint
    {
        get => _extras?.SubQueryHint;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.SubQueryHint = null;
                return;
            }

            (_extras ??= new()).SubQueryHint = value;
        }
    }
    private string? _tableNameOverride
    {
        get => _extras?.TableNameOverride;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.TableNameOverride = null;
                return;
            }

            (_extras ??= new()).TableNameOverride = value;
        }
    }
    private string? _schemaOverride
    {
        get => _extras?.SchemaOverride;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.SchemaOverride = null;
                return;
            }

            (_extras ??= new()).SchemaOverride = value;
        }
    }
    private string? _databaseOverride
    {
        get => _extras?.DatabaseOverride;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.DatabaseOverride = null;
                return;
            }

            (_extras ??= new()).DatabaseOverride = value;
        }
    }
    private string? _serverOverride
    {
        get => _extras?.ServerOverride;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.ServerOverride = null;
                return;
            }

            (_extras ??= new()).ServerOverride = value;
        }
    }
    private string? _tableExpression
    {
        get => _extras?.TableExpression;
        set
        {
            if (value is null)
            {
                if (_extras is not null) _extras.TableExpression = null;
                return;
            }

            (_extras ??= new()).TableExpression = value;
        }
    }
    #endregion
    /// <summary>
    /// Initializes a builder over the mapped entity type; the source is resolved from entity metadata.
    /// </summary>
    /// <param name="dataProvider">The data context that creates the query command.</param>
    public EntityBuilder(IDataContext dataProvider)
    {
        _dataProvider = dataProvider;
    }
    /// <summary>Initializes a builder whose source is the derived <paramref name="query"/>.</summary>
    /// <param name="dataProvider">The data context that creates the query command.</param>
    /// <param name="query">The derived query to select from.</param>
    public EntityBuilder(IDataContext dataProvider, QueryCommand<TEntity> query)
    {
        _dataProvider = dataProvider;
        _query = query;
    }
    /// <summary>Initializes a builder over the raw table named <paramref name="table"/>.</summary>
    /// <param name="dataProvider">The data context that creates the query command.</param>
    /// <param name="table">The physical table name to select from.</param>
    /// <exception cref="ArgumentNullException"><paramref name="table"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="table"/> is empty or consists only of white-space characters.</exception>
    public EntityBuilder(IDataContext dataProvider, string table)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(table);
        _dataProvider = dataProvider;
        _table = table;
    }
    /// <summary>
    /// Initializes an <b>unbound</b> builder: a context-independent composition of a runtime source
    /// descriptor. The chain carries no data context on purpose — no placeholder context is ever
    /// constructed — so every context-dependent operation fails explicitly through
    /// <see cref="RequireContext"/> until the source is consumed by
    /// <c>IDataContext.From(Expression&lt;Func&lt;EntityBuilder&lt;T&gt;&gt;&gt;)</c>.
    /// </summary>
    protected EntityBuilder()
    {
    }
    /// <summary>
    /// The data context this builder is bound to. On an unbound source chain the operation is rejected
    /// with <see cref="InvalidOperationException"/> instead of executing against entity metadata or
    /// dereferencing a missing context.
    /// </summary>
    /// <exception cref="InvalidOperationException">The builder composes an unbound source.</exception>
    protected IDataContext RequireContext => _dataProvider
        ?? throw new InvalidOperationException(
            "The builder composes an unbound table-valued-function source and carries no data context; consume it with ctx.From(...) before any context-dependent operation.");
    #region Properties
    internal ILogger? Logger { get; set; }
    internal QueryCommand? Query { get => _query; set => _query = value; }
    /// <summary>
    /// Provider-specific hint attached to a derived-table primary source, or <c>null</c> when there is
    /// none. Set by the <c>From(...)</c> overloads that copy <see cref="FromOptions.SubQueryHint"/>.
    /// </summary>
    internal string? SubQueryHint { get => _subQueryHint; set => _subQueryHint = value; }
    internal IDataContext DataProvider => RequireContext;
    /// <summary>
    /// The eager-load specifications applied by <see cref="LoadWith{TChild,TKey}"/>, or <c>null</c> when
    /// the builder carries none. Only the list terminals consult them; <see cref="ToCommand"/> ignores
    /// them so building the command cannot recurse into the loader.
    /// </summary>
    internal IReadOnlyList<IEagerLoadSpec<TEntity>>? LoadSpecs => _loadSpecs;
    /// <inheritdoc/>
    IReadOnlyList<IEagerLoadNodeSpec>? IEagerLoadNodeSource.EagerLoadNodeSpecs => _loadSpecs;
    /// <summary>
    /// The <c>JoinInto</c> declarations applied to this builder, or <c>null</c> when the builder carries
    /// none. The list terminals execute one denormalized command and stitch the children onto the
    /// deduplicated parents; the non-list terminals exclude the joins and see the parent only.
    /// </summary>
    internal IReadOnlyList<IJoinIntoSpec<TEntity>>? JoinIntos => _joinIntos;
    /// <summary>
    /// The eager-load mode chosen on this builder. <see cref="EagerLoadMode.Default"/> means no explicit
    /// choice was made, so the collections load through the split path; an explicit mode applies to every
    /// collection declared on the builder, including ones declared earlier.
    /// </summary>
    internal EagerLoadMode Mode => _eagerLoadMode;
    /// <summary>
    /// The structural identity of the collection-valued projection slot graph this builder materializes for a
    /// carrier (#249 / T353), or the empty shape when it carries none. The carrier sets it on the entity query
    /// builder; every command the builder creates carries it into the plan key, so two projection variants that
    /// share one SQL shape still own distinct plan entries.
    /// </summary>
    internal CollectionSlotShape CollectionSlotShape { get => _collectionSlotShape; set => _collectionSlotShape = value; }
    /// <summary>
    /// The executable eager-load strategy for this builder: the explicit <c>LoadWith</c> choice when one
    /// was made, otherwise the context default (with <see cref="EagerLoadMode.Auto"/> conservatively
    /// dispatched to <see cref="EagerLoadMode.SplitQuery"/>). A builder that declares no eager loads
    /// resolves to <see cref="EagerLoadMode.Default"/> (no strategy). The <c>JoinInto</c> operation is always
    /// the fixed Single path and is independent of the context default. Throws
    /// <see cref="NotSupportedException"/> when the resolved strategy is <see cref="EagerLoadMode.Correlated"/>
    /// so an unsupported request fails before any command is built.
    /// </summary>
    internal EagerLoadMode ResolvedEagerLoadMode
    {
        get
        {
            if (_joinIntos is { Count: > 0 })
                return EagerLoadMode.SingleQuery;

            if (_loadSpecs is { Count: > 0 } || _eagerLoadMode != EagerLoadMode.Default)
            {
                EagerLoadMode? requested = _eagerLoadMode != EagerLoadMode.Default ? _eagerLoadMode : null;
                return EagerLoadResolver.Resolve(requested, RequireContext.EagerLoadMode);
            }

            return EagerLoadMode.Default;
        }
    }
    /// <summary>
    /// Whether the list terminals must run the declared <see cref="LoadWith{TChild, TKey}"/> collections
    /// through the merged single-query path (one denormalized command) instead of the split child queries.
    /// A query's own explicit choice is authoritative: <see cref="EagerLoadMode.SingleQuery"/> selects the
    /// merged path and every other explicit choice stays on its own path (Split/Auto run the split child
    /// loads, Correlated fails during preparation). With no explicit choice, a <c>JoinInto</c> declaration
    /// keeps its fixed baseline path — the pair command built by <see cref="CreateJoinIntoPairCommand"/> plus
    /// the split child loads — so the context default only selects the merged path for a plain
    /// <c>LoadWith</c> set whose context default resolves to <see cref="EagerLoadMode.SingleQuery"/>.
    /// </summary>
    internal bool SingleQuery
    {
        get
        {
            if (_eagerLoadMode != EagerLoadMode.Default)
                return _eagerLoadMode == EagerLoadMode.SingleQuery;

            if (_joinIntos is { Count: > 0 } || _loadSpecs is not { Count: > 0 })
                return false;

            return ResolvedEagerLoadMode == EagerLoadMode.SingleQuery;
        }
    }
    /// <summary>
    /// Whether <see cref="IgnoreFilters()"/> (the all-or-nothing form) was applied to this builder. Used
    /// by single-query eager loading to decide the child side's global filters independently of the
    /// parent's.
    /// </summary>
    internal bool IgnoresFilters => _filterScope.All;
    /// <summary>
    /// The selective global-query-filter scope disabled on this builder. Carried onto every command the
    /// builder creates so the preparer skips exactly the filters the scope names. Settable internally so
    /// the join chain can hand the pre-join builder's scope to its joined projection builder.
    /// </summary>
    internal QueryFilterScope FilterScope { get => _filterScope; set => _filterScope = value; }
    internal EntityBuilder<TEntity> CopyWithMappingVariant(MappingVariant variant)
    {
        if (_mappingVariant == variant)
            return this;

        var copy = Clone();
        copy._mappingVariant = variant;
        return copy;
    }
    /// <summary>
    /// Returns a builder routed to the shard selected by the supplied shard-key values.
    /// </summary>
    /// <param name="shardKeyValues">The shard-key values in the order the entity declares them.</param>
    /// <returns>A builder that carries the resolved shard scope into its query command.</returns>
    /// <exception cref="InvalidOperationException">
    /// The context has no shard router or the entity type is not sharded.
    /// </exception>
    public EntityBuilder<TEntity> WithShardKey(params object?[] shardKeyValues)
    {
        if (_dataProvider is not DataContext dataContext || dataContext.EntityVariantResolver is not IShardRouter router)
            throw new InvalidOperationException("WithShardKey requires a context configured with a shard router.");

        if (!router.IsSharded(typeof(TEntity)))
            throw new InvalidOperationException($"Entity '{typeof(TEntity)}' does not declare a shard key.");

        return CopyWithMappingVariant(router.ResolveShard(typeof(TEntity), shardKeyValues));
    }
    /// <summary>
    /// Starts a client-side fan-out that runs this query once per bucket and returns one result vector
    /// per bucket.
    /// </summary>
    /// <param name="parallelism">
    /// The maximum number of shards queried at once; <see langword="null"/> uses the number of shards.
    /// Buckets that share a shard always run sequentially on that shard's connection.
    /// </param>
    /// <returns>A fan-out query returning one vector (or scalar) per bucket.</returns>
    /// <exception cref="InvalidOperationException">The context has no shard router or no shard is configured.</exception>
    public ShardQuery<TEntity> AcrossBuckets(int? parallelism = null)
    {
        var router = RequireShardRouter();
        if (router.ShardIds.Count == 0)
            throw new InvalidOperationException("The shard topology has no configured shards.");

        var buckets = new List<int>(router.BucketCount);
        var owners = new Dictionary<int, string>(router.BucketCount);
        for (var bucket = 0; bucket < router.BucketCount; bucket++)
        {
            buckets.Add(bucket);
            owners.Add(bucket, router.GetShard(bucket));
        }

        return new ShardQuery<TEntity>(this, buckets, owners, parallelism);
    }

    internal ShardQuery<TEntity> AcrossSelectedBuckets(IReadOnlyList<int> buckets, int? parallelism)
    {
        ArgumentNullException.ThrowIfNull(buckets);
        var router = RequireShardRouter();
        if (router.ShardIds.Count == 0)
            throw new InvalidOperationException("The shard topology has no configured shards.");
        if (buckets.Count == 0)
            throw new ArgumentException("Select at least one bucket.", nameof(buckets));

        var selected = new int[buckets.Count];
        var owners = new Dictionary<int, string>(buckets.Count);
        for (var i = 0; i < selected.Length; i++)
        {
            var bucket = buckets[i];
            if ((uint)bucket >= (uint)router.BucketCount || owners.ContainsKey(bucket))
                throw new ArgumentException("Select distinct buckets within the configured topology.", nameof(buckets));
            selected[i] = bucket;
            owners.Add(bucket, router.GetShard(bucket));
        }
        return new ShardQuery<TEntity>(this, selected, owners, parallelism);
    }

    /// <summary>
    /// Returns the configured shard router or throws when the context is not sharding-enabled.
    /// </summary>
    private IShardRouter RequireShardRouter()
        => _dataProvider is DataContext dataContext && dataContext.EntityVariantResolver is IShardRouter router
            ? router
            : throw new InvalidOperationException("AcrossBuckets requires a context configured with a shard router.");

    /// <summary>
    /// Returns a builder whose selective filter scope is the union of this builder's scope and
    /// <paramref name="scope"/>, without mutating this builder. Used by the DML builders to fold their
    /// own <c>IgnoreFilters</c> state into a retained source builder: mutating that builder in place
    /// would make repeated terminal builds accumulate a stale scope.
    /// </summary>
    /// <param name="scope">The additional scope to disable.</param>
    /// <returns>This builder when <paramref name="scope"/> is empty, otherwise a scoped copy.</returns>
    internal EntityBuilder<TEntity> WithFilterScope(QueryFilterScope scope)
    {
        if (scope.IsEmpty)
            return this;

        var copy = Clone();
        copy._filterScope = copy._filterScope.Union(scope);
        return copy;
    }
    internal Expression<Func<TEntity, bool>>? Condition { get => _condition; set => _condition = value; }
    /// <summary>The mapping variant carried by this builder, set by the source factory.</summary>
    internal MappingVariant MappingVariant { get => _mappingVariant; set => _mappingVariant = value; }
    /// <summary>
    /// Whether this builder is bound to a non-default mapping variant (one shard bucket). A scoped builder
    /// renders different table/schema names and runs on a different connection per value, so it must never
    /// share a context-wide singleton command or a scope-less scalar artifact with another scope.
    /// </summary>
    internal bool IsShardScoped => _mappingVariant != MappingVariant.Default;
    /// <summary>
    /// The <c>HAVING</c> predicate applied by <see cref="Having"/>, or <c>null</c> when there is none.
    /// Read-only neutral seam used by provider extensions that must inspect the composed state (for
    /// example the SQL Server <c>PIVOT</c>/<c>UNPIVOT</c> source resolution) without mutating it.
    /// </summary>
    internal Expression<Func<TEntity, bool>>? HavingCondition => _having;
    /// <summary>
    /// The raw grouping expression applied by the <c>GroupBy</c> family, or <c>null</c> when the query
    /// is not grouped. Read-only neutral seam for provider extensions that must inspect the composed
    /// state; the projection-typed grouping is otherwise internal state.
    /// </summary>
    internal LambdaExpression? GroupByExpression => _group;
    /// <summary>
    /// The ordering keys applied by <c>OrderBy</c>/<c>OrderByDescending</c>, or <c>null</c> when the
    /// query is unordered.
    /// </summary>
    public List<Sorting>? Sorting { get => _sorting; set => _sorting = value; }
    /// <summary>The join clauses applied to the query, or <c>null</c> when there are none.</summary>
    public List<JoinExpression>? Joins { get => _joins; set => _joins = value; }
    /// <summary>The limit/offset paging state set by <c>Limit</c>, <c>Offset</c> and <c>Page</c>.</summary>
    public Paging Paging;
    internal bool IsDistinct { get; set; }
    /// <summary>Super-aggregate modifier applied to the grouping list (<c>ROLLUP</c>/<c>CUBE</c>).</summary>
    internal GroupingType GroupingType { get; set; }
    /// <summary>Explicit grouping-set indices used when <see cref="GroupingType"/> is <c>GroupingSets</c>.</summary>
    internal IReadOnlyList<int[]>? GroupingSets { get; set; }
    /// <summary>Whether the grouping carries the <c>WITH TOTALS</c> modifier (ClickHouse).</summary>
    internal bool GroupByWithTotals { get; set; }
    /// <summary>The <c>LIMIT n BY expr</c> clause (ClickHouse), or <c>null</c> when there is none.</summary>
    internal LimitByClause? LimitByClause { get => _limitBy; set => _limitBy = value; }
    /// <summary>The <c>DISTINCT ON (expr, ...)</c> clause (PostgreSQL), or <c>null</c> when there is none.</summary>
    internal DistinctOnClause? DistinctOnClause { get => _distinctOn; set => _distinctOn = value; }
    /// <summary>The <c>TABLESAMPLE</c> table modifier, or <c>null</c> when there is none.</summary>
    internal TableSampleClause? TableSampleClause { get => _tablesample; set => _tablesample = value; }
    /// <summary>The <c>FOR SYSTEM_TIME</c> temporal-table clause, or <c>null</c> when there is none.</summary>
    internal TemporalClause? TemporalClause { get => _temporal; set => _temporal = value; }
    /// <summary>The trailing <c>FOR UPDATE</c>/<c>FOR SHARE</c> row-locking clause, or <c>null</c> when there is none.</summary>
    internal LockClause? RowLockClause { get => _rowLock; set => _rowLock = value; }
    /// <summary>
    /// The source-level row lock requested for the primary physical source through
    /// <see cref="FromOptions.ForUpdate()"/>/<see cref="FromOptions.ForShare()"/>, or <c>null</c> when
    /// there is none. Transferred to the command at build time and attached to the resolved source during
    /// preparation.
    /// </summary>
    internal LockClause? SourceLockClause { get => _sourceLock; set => _sourceLock = value; }
    /// <summary>Whether the query carries the ClickHouse <c>FINAL</c> modifier.</summary>
    internal bool IsFinal { get; set; }
    /// <summary>The ClickHouse <c>SAMPLE</c> ratio, or <c>null</c> when the modifier is absent.</summary>
    internal double? SampleRatio { get; set; }
    /// <summary>The ClickHouse <c>SAMPLE ... OFFSET</c> value; zero when absent.</summary>
    internal double SampleOffset { get; set; }
    /// <summary>The trailing ClickHouse <c>SETTINGS</c> entries, or <c>null</c> when there are none.</summary>
    internal IReadOnlyList<KeyValuePair<string, string>>? SettingsList { get => _settings; set => _settings = value is null ? null : [.. value]; }
    /// <summary>
    /// Mutable backing list of <see cref="SettingsList"/>, without the defensive copy the property setter
    /// performs. After a <c>Clone</c>/join the copy paths hand the builder its own list, so a provider
    /// extension may append in place (restoring the pre-relocation allocation pattern). The caller must
    /// own the list it assigns; do not alias it to another builder.
    /// </summary>
    internal List<KeyValuePair<string, string>>? SettingsListBacking { get => _settings; set => _settings = value; }
    /// <summary>The <c>PREWHERE</c> predicate (ClickHouse), or <c>null</c> when there is none.</summary>
    internal LambdaExpression? PreWhereCondition { get => _preWhere; set => _preWhere = value; }
    /// <summary>The <c>ARRAY JOIN</c> expressions (ClickHouse), or <c>null</c> when there are none.</summary>
    internal IReadOnlyList<LambdaExpression>? ArrayJoins { get => _arrayJoins; set => _arrayJoins = value is null ? null : [.. value]; }
    /// <summary>
    /// Mutable backing list of <see cref="ArrayJoins"/>, without the defensive copy. See
    /// <see cref="SettingsListBacking"/>.
    /// </summary>
    internal List<LambdaExpression>? ArrayJoinsBacking { get => _arrayJoins; set => _arrayJoins = value; }
    /// <summary>The named window definitions declared for this query, or <c>null</c> when there are none.</summary>
    internal IReadOnlyList<WindowDefinition>? Windows { get => _windows; set => _windows = value is null ? null : [.. value]; }
    /// <summary>The <c>ARRAY JOIN</c> kind (plain or <c>LEFT</c>) shared by <see cref="ArrayJoins"/>.</summary>
    internal ArrayJoinKind ArrayJoinKind { get => _arrayJoinKind; set => _arrayJoinKind = value; }
    /// <summary>Table-level hints applied to the primary physical table (for example SQL Server <c>nolock</c>).</summary>
    internal IReadOnlyList<string>? TableHints
    {
        get => _hintsAndOverrides?.TableHints;
        set
        {
            if (!ReferenceEquals(_hintsAndOverrides?.TableHints, value))
                _hintsAndOverrides = (_hintsAndOverrides ?? EntityBuilderHintsAndOverrides.Empty) with { TableHints = value };
        }
    }
    /// <summary>Index-hint index names applied to the primary physical table, or <c>null</c> when there are none.</summary>
    internal IReadOnlyList<string>? IndexHints
    {
        get => _hintsAndOverrides?.IndexHints;
        set
        {
            if (!ReferenceEquals(_hintsAndOverrides?.IndexHints, value))
                _hintsAndOverrides = (_hintsAndOverrides ?? EntityBuilderHintsAndOverrides.Empty) with { IndexHints = value };
        }
    }
    /// <summary>The intent of <see cref="IndexHints"/> (<c>USE</c>, <c>FORCE</c> or <c>IGNORE</c>).</summary>
    internal IndexHintKind IndexHintKind
    {
        get => _hintsAndOverrides?.IndexHintKind ?? default;
        set
        {
            if ((_hintsAndOverrides?.IndexHintKind ?? default) != value)
                _hintsAndOverrides = (_hintsAndOverrides ?? EntityBuilderHintsAndOverrides.Empty) with { IndexHintKind = value };
        }
    }
    /// <summary>Hints applied to every physical table in the command's scope, or <c>null</c> when there are none.</summary>
    internal IReadOnlyList<string>? TablesInScopeHints
    {
        get => _hintsAndOverrides?.TablesInScopeHints;
        set
        {
            if (!ReferenceEquals(_hintsAndOverrides?.TablesInScopeHints, value))
                _hintsAndOverrides = (_hintsAndOverrides ?? EntityBuilderHintsAndOverrides.Empty) with { TablesInScopeHints = value };
        }
    }
    /// <summary>
    /// Per-query override of identifier quoting (<c>null</c> inherits the context default). Set through
    /// <see cref="WithQuotedIdentifiers"/>.
    /// </summary>
    internal bool? QuoteIdentifiers
    {
        get => _hintsAndOverrides?.QuoteIdentifiers;
        set
        {
            if (_hintsAndOverrides?.QuoteIdentifiers != value)
                _hintsAndOverrides = (_hintsAndOverrides ?? EntityBuilderHintsAndOverrides.Empty) with { QuoteIdentifiers = value };
        }
    }
    /// <summary>
    /// Per-query override of the naming convention for auto-derived table/column names (<c>null</c>
    /// inherits the context default). Set through <see cref="WithNamingConvention"/>.
    /// </summary>
    internal INamingConvention? NamingConvention
    {
        get => _hintsAndOverrides?.NamingConvention;
        set
        {
            if (!ReferenceEquals(_hintsAndOverrides?.NamingConvention, value))
                _hintsAndOverrides = (_hintsAndOverrides ?? EntityBuilderHintsAndOverrides.Empty) with { NamingConvention = value };
        }
    }
    /// <summary>
    /// Per-query override of the SQL keyword case (<c>null</c> inherits the context default). Set
    /// through <see cref="WithKeywordCase"/>.
    /// </summary>
    internal KeywordCase? KeywordCase
    {
        get => _hintsAndOverrides?.KeywordCase;
        set
        {
            if (_hintsAndOverrides?.KeywordCase != value)
                _hintsAndOverrides = (_hintsAndOverrides ?? EntityBuilderHintsAndOverrides.Empty) with { KeywordCase = value };
        }
    }
    /// <summary>
    /// Query tag rendered as a block comment (<c>/* tag */</c>) right after <c>SELECT</c>. Set through
    /// <see cref="WithTag"/>; <c>null</c> means no tag.
    /// </summary>
    internal string? Tag
    {
        get => _hintsAndOverrides?.Tag;
        set
        {
            if (!ReferenceEquals(_hintsAndOverrides?.Tag, value))
                _hintsAndOverrides = (_hintsAndOverrides ?? EntityBuilderHintsAndOverrides.Empty) with { Tag = value };
        }
    }
    /// <summary>
    /// Per-query override of the command timeout in seconds (<c>null</c> inherits the context
    /// default). A value of zero or less means the provider default. Set through
    /// <see cref="WithCommandTimeout"/>.
    /// </summary>
    internal int? CommandTimeout
    {
        get => _hintsAndOverrides?.CommandTimeout;
        set
        {
            if (_hintsAndOverrides?.CommandTimeout != value)
                _hintsAndOverrides = (_hintsAndOverrides ?? EntityBuilderHintsAndOverrides.Empty) with { CommandTimeout = value };
        }
    }
    internal string? Table { get => _table; set => _table = value; }
    /// <summary>
    /// Explicit FROM source, used for table-valued functions (and any other source that is neither a
    /// raw table name nor a derived <see cref="QueryCommand"/>). Propagated through the join builders
    /// so a TVF can be used as the base of a joined query.
    /// </summary>
    internal FromExpression? SourceFrom { get => _from; set => _from = value; }
    /// <summary>
    /// Overrides the command's entity type when the projection lambda parameter differs from the
    /// physical source (only <c>ArrayJoinElement</c>/<c>LeftArrayJoinElement</c> do this: the lambda
    /// parameter is an <see cref="ArrayJoinProjection{TEntity, TElement}"/> while the source stays the
    /// original entity). <c>null</c> means the source is the lambda parameter's type.
    /// </summary>
    internal Type? SourceEntityType { get => _sourceEntityType; set => _sourceEntityType = value; }
    /// <summary>Whether the last <c>ARRAY JOIN</c> expression is bound to an element alias.</summary>
    internal bool BindArrayJoinElement { get => _bindArrayJoinElement; set => _bindArrayJoinElement = value; }
    /// <summary>CTE declarations that must be attached to commands this builder creates.</summary>
    internal IReadOnlyList<CteDefinition>? Ctes { get; set; }
    //public delegate void CommandCreatedHandler<T>(EntityBuilder<T> sender, QueryCommand queryCommand);
    //public event CommandCreatedHandler<TEntity>? CommandCreatedEvent;
    #endregion

    /// <summary>
    /// Projects each row with <paramref name="exp"/> and creates the SELECT command for the query,
    /// carrying every modifier set on this builder.
    /// </summary>
    /// <typeparam name="TResult">The projection type produced by <paramref name="exp"/>.</typeparam>
    /// <param name="exp">The projection expression.</param>
    /// <returns>The command that produces <typeparamref name="TResult"/> rows.</returns>
    public QueryCommand<TResult> Select<TResult>(Expression<Func<TEntity, TResult>> exp)
    {
        EnsureNoJoinIntos(nameof(Select));
        EnsureNoEagerLoadState(nameof(Select));

        return SelectCore(exp);
    }
    /// <summary>
    /// Builds the command for this builder and applies the engine <c>OfType</c> type selection:
    /// exactly the non-NULL elements assignable to <typeparamref name="TSelect"/> are kept. See
    /// <see cref="QueryCommand{TResult}.OfType{TSelect}"/> for the expressible shapes and the typed
    /// refusal a narrowing derived target receives.
    /// </summary>
    /// <typeparam name="TSelect">The type an element must be assignable to in order to be kept.</typeparam>
    /// <returns>The command producing <typeparamref name="TSelect"/> rows.</returns>
    public QueryCommand<TSelect> OfType<TSelect>()
    {
        EnsureNoJoinIntos(nameof(OfType));
        EnsureNoEagerLoadState(nameof(OfType));

        return ToCommand().OfType<TSelect>();
    }
    /// <summary>
    /// Builds the command for this builder and applies the engine <c>Cast</c> type selection: every
    /// element is converted to <typeparamref name="TSelect"/>, and an incompatible element (or a NULL
    /// the target cannot represent) fails the enumeration. See
    /// <see cref="QueryCommand{TResult}.Cast{TSelect}"/> for the expressible shapes and the typed
    /// refusal a narrowing derived target receives.
    /// </summary>
    /// <typeparam name="TSelect">The type every element is converted to.</typeparam>
    /// <returns>The command producing <typeparamref name="TSelect"/> rows.</returns>
    public QueryCommand<TSelect> Cast<TSelect>()
    {
        EnsureNoJoinIntos(nameof(Cast));
        EnsureNoEagerLoadState(nameof(Cast));

        return ToCommand().Cast<TSelect>();
    }
    /// <summary>
    /// Builds the projection command without the public composition guards.
    /// </summary>
    /// <typeparam name="TResult">The projection type.</typeparam>
    /// <param name="exp">The projection expression.</param>
    /// <returns>The command that produces projected rows.</returns>
    private QueryCommand<TResult> SelectCore<TResult>(Expression<Func<TEntity, TResult>> exp)
    {
        // Stack-only transfer record: the fluent hot path must not materialise a QueryDefinition just for
        // the constructor to copy its fields out again (#319).
        var cmd = RequireContext.CreateCommand<TResult>(new QueryShape
        {
            Exp = exp,
            SrcType = _sourceEntityType,
            Condition = _condition,
            FilterScope = _filterScope,
            MappingVariant = _mappingVariant,
            Joins = _joins?.ToArray(),
            Paging = Paging,
            Sorting = _sorting?.ToArray(),
            Group = _group,
            Having = _having,
            Logger = Logger,
            IsDistinct = IsDistinct,
            Final = IsFinal,
            SampleRatio = SampleRatio,
            SampleOffset = SampleOffset,
            Settings = _settings,
            PreWhere = _preWhere,
            ArrayJoins = _arrayJoins,
            Windows = _windows,
            ArrayJoinKind = _arrayJoinKind,
            BindArrayJoinElement = _bindArrayJoinElement,
        }, ownJoins: true);

        cmd.From = ResolveSource();

        if (Ctes is not null)
            cmd.Ctes = Ctes;

        ApplyCommandOptions(cmd);

        // #249 / T353: a projection may carry collection-valued slots (a direct navigation member or an adapter
        // chain terminated by ToList()/ToArray()). They are recognized and validated here — before preparation can
        // reach the ordinary navigation-projection refusal — and bound to an entity carrier that keeps the public
        // projected type while executing the entity graph.
        if (CollectionSlotBinder.DeferForAppliedChild.Value)
        {
            // #535 cycle2 n=2: applied child built inside PrepareJoin — defer slot recognition into
            // the child's lowering traversal (fused recognizer) instead of walking the projection here.
            var deferredState = cmd.Prepared;
            deferredState.DeferredSlotProjection = exp;
            deferredState.DeferredSlotGroupingComposed =
                _group is not null || GroupingType != NextORM.Core.GroupingType.None || GroupingSets is { Count: > 0 } || GroupByWithTotals;
        }
        else
        {
            CollectionSlotBinder.TryBind(
                this,
                exp,
                cmd,
                _group is not null || GroupingType != NextORM.Core.GroupingType.None || GroupingSets is { Count: > 0 } || GroupByWithTotals);
        }

        return cmd;
    }
    /// <summary>
    /// Copies the builder's provider-independent modifiers onto an already-created command. Shared by
    /// <see cref="Select{TResult}"/>, <see cref="ToCommand"/> and the <c>JoinInto</c> pair command.
    /// </summary>
    /// <summary>
    /// Resolves the mapping variant the command runs under: an explicit scope always wins, otherwise a
    /// sharded entity is routed by the shard-key equality found in the predicate, and an unroutable
    /// sharded query fails before any SQL is rendered.
    /// </summary>
    private MappingVariant ResolveCommandScope()
    {
        if (_mappingVariant != MappingVariant.Default)
            return _mappingVariant;

        if (_dataProvider is not DataContext dataContext || dataContext.EntityVariantResolver is not IShardRouter router)
            return MappingVariant.Default;

        var entityType = _sourceEntityType ?? typeof(TEntity);
        if (!router.IsSharded(entityType))
            return MappingVariant.Default;

        if (entityType == typeof(TEntity) && _condition is not null &&
            ShardKeyPredicateExtractor.TryGetValues(_condition, router.GetShardKey(entityType), out var values))
            return router.ResolveShard(entityType, values);

        throw new InvalidOperationException(
            $"Entity '{entityType}' is sharded. Add an equality on the shard key to the predicate or call WithShardKey(...) before building the query.");
    }
    private void ApplyCommandOptions(QueryCommand cmd)
    {
        cmd.GroupingType = GroupingType;
        cmd.TableHints = TableHints;
        cmd.IndexHints = IndexHints;
        cmd.IndexHintKind = IndexHintKind;
        cmd.TablesInScopeHints = TablesInScopeHints;
        cmd.QuoteIdentifiers = QuoteIdentifiers;
        cmd.NamingConvention = NamingConvention;
        cmd.KeywordCase = KeywordCase;
        cmd.Tag = Tag;
        cmd.CommandTimeout = CommandTimeout;
        cmd.GroupingSets = GroupingSets;
        cmd.GroupByWithTotals = GroupByWithTotals;
        cmd.LimitBy = LimitByClause;
        cmd.DistinctOn = _distinctOn;
        // #368: forward the component state without allocating a one-element array or a holder.
        // A single component is stored as-is; lists are shared (never mutated in place).
        cmd.SetComponents(_componentState switch
        {
            null => null,
            IReadOnlyList<IQueryComponent> list => list,
            IQueryComponent single => single,
            _ => null,
        });
        cmd.TableSample = _tablesample;
        cmd.Temporal = _temporal;
        cmd.RowLock = _rowLock;
        cmd.SourceLockClause = _sourceLock;

        // Structural identity of the collection-valued projection slot graph this entity query materializes
        // (#249 / T353). Empty for every ordinary command, so unrelated plan keys are untouched.
        cmd.CollectionSlotShape = _collectionSlotShape;
        cmd.MappingVariant = ResolveCommandScope();
        cmd.RouteEntityType = _sourceEntityType ?? typeof(TEntity);
        if (SourceQueryOptions is not null)
            cmd.CustomData = SourceQueryOptions;

        // Eager-load strategy and graph identity: only commands that actually carry eager loads record
        // them, so a command with no eager loads is never touched. The requested override (or null to
        // inherit the context default) is resolved centrally during preparation; the shape keys the plan
        // so a different eager graph cannot reuse an incompatible parent plan.
        if (_loadSpecs is { Count: > 0 } || _eagerLoadMode != EagerLoadMode.Default)
        {
            // Capability gate at construction: the additive metadata-driven form resolves a declared
            // relationship into a SQL navigation, and a provider without a SQL pipeline (in-memory) has no
            // implementation for it. Rejecting here is before any command exists, any SQL is built and any
            // plan is inserted, and it never touches the sticky QueryCommand.Cache flag.
            EntityBuilderEagerLoading.EnsureMetadataEagerLoadSupported(RequireContext, _loadSpecs);

            cmd.EagerLoadMode = _eagerLoadMode != EagerLoadMode.Default ? _eagerLoadMode : null;
            cmd.EagerLoadShape = BuildEagerLoadShape();
        }
    }

    /// <summary>
    /// Builds the ordered structural shape of this builder's eager-load specifications, or the empty shape
    /// when there are none. Used to key the plan cache by the eager graph. Each segment is the declaration's
    /// <see cref="IEagerLoadNodeSpec.PlanShapeKey"/>: the legacy explicit-key fingerprint, or the canonical
    /// metadata relationship identity when the explicit keys select a declared relationship — so the two
    /// frontends of one 1:N declaration cannot split otherwise-equivalent plan entries.
    /// </summary>
    private EagerLoadShape BuildEagerLoadShape()
    {
        if (_loadSpecs is not { Count: > 0 })
            return EagerLoadShape.Empty;

        var parts = new string[_loadSpecs.Count];
        for (var i = 0; i < _loadSpecs.Count; i++)
            parts[i] = _loadSpecs[i].PlanShapeKey;

        return new EagerLoadShape(parts);
    }
    /// <summary>
    /// Projects each row with <paramref name="selector"/> and exposes the result as a derived table,
    /// returning a builder that can be joined, filtered and projected further. This names an
    /// intermediate join projection (typically <c>p =&gt; new { p.Item1.X, p.Item2.Y }</c>) and starts a
    /// new join from it, so the fixed <c>Projection&lt;T1..T8&gt;</c> arity cap no longer terminates the
    /// chain: <c>...Join(...).As(p =&gt; new { ... }).Join(...)</c> works on every arity.
    /// </summary>
    /// <remarks>
    /// Implemented as <c>DataProvider.From(Select(selector))</c>: only the projected members stay
    /// visible to later joins, and the projection becomes a materialization boundary, so outer-join
    /// semantics across the boundary follow derived-table rules. A subsequent <c>Join</c> on the
    /// in-memory provider throws <see cref="NotSupportedException"/> (derived sources cannot be joined
    /// in memory).
    /// </remarks>
    /// <typeparam name="TResult">The named projection type produced by <paramref name="selector"/>.</typeparam>
    /// <param name="selector">The projection expression, for example <c>p =&gt; new { p.Item1.Id, p.Item2.Name }</c>.</param>
    /// <returns>A builder over the derived table that can be composed further.</returns>
    /// <exception cref="NotSupportedException">A following <c>Join</c>/<c>Apply</c> on the derived source is rejected by the in-memory provider.</exception>
    public EntityBuilder<TResult> As<TResult>(Expression<Func<TEntity, TResult>> selector)
    {
        EnsureNoJoinIntos(nameof(As));
        EnsureNoEagerLoadState(nameof(As));

        return RequireContext.From(Select(selector));
    }
    /// <summary>
    /// Creates a SELECT command over the entity type without a custom projection, carrying every
    /// modifier set on this builder.
    /// </summary>
    /// <returns>The command that produces <typeparamref name="TEntity"/> rows.</returns>
    public QueryCommand<TEntity> ToCommand()
    {
        var cmd = RequireContext.CreateCommand<TEntity>(new QueryShape
        {
            SrcType = _sourceEntityType ?? typeof(TEntity),
            Condition = _condition,
            FilterScope = _filterScope,
            MappingVariant = _mappingVariant,
            Joins = _joins?.ToArray(),
            Paging = Paging,
            Sorting = _sorting?.ToArray(),
            Group = _group,
            Having = _having,
            Logger = Logger,
            IsDistinct = IsDistinct,
            Final = IsFinal,
            SampleRatio = SampleRatio,
            SampleOffset = SampleOffset,
            Settings = _settings,
            PreWhere = _preWhere,
            ArrayJoins = _arrayJoins,
            Windows = _windows,
            ArrayJoinKind = _arrayJoinKind,
            BindArrayJoinElement = _bindArrayJoinElement,
        }, ownJoins: true);

        cmd.From = ResolveSource();

        // Composing over a derived source that carries a type selection keeps that selection: the
        // produced command materializes the selection's source rows and converts them, so a Where (or
        // other builder composition) over Cast<int>() still fails exactly where the plain cast does.
        if (_query is { TypeSelectionKind: not TypeSelectionKind.None } selection
            && selection.ResultType == typeof(TEntity))
        {
            cmd.TypeSelectionKind = selection.TypeSelectionKind;
            cmd.TypeSelectionSourceType = selection.TypeSelectionSourceType;
        }

        if (Ctes is not null)
            cmd.Ctes = Ctes;

        ApplyCommandOptions(cmd);

        // OnCommandCreated(cmd);
        //RaiseCommandCreated(cmd);

        return cmd;
    }

    // protected virtual void OnCommandCreated<TResult>(QueryCommand<TResult> cmd)
    // {

    // }

    private static Expression<Func<TEntity, bool>> WithCastNullPassThrough(Expression<Func<TEntity, bool>> condition)
    {
        var parameter = condition.Parameters[0];
        Expression nullTest;
        if (typeof(TEntity).IsValueType)
        {
            if (Nullable.GetUnderlyingType(typeof(TEntity)) is not null)
                return condition;

            var nullableType = typeof(Nullable<>).MakeGenericType(typeof(TEntity));
            nullTest = Expression.Equal(
                Expression.Convert(parameter, nullableType),
                Expression.Constant(null, nullableType));
        }
        else
        {
            nullTest = Expression.Equal(parameter, Expression.Constant(null, typeof(TEntity)));
        }

        return Expression.Lambda<Func<TEntity, bool>>(Expression.OrElse(condition.Body, nullTest), parameter);
    }

    /// <summary>
    /// Adds <paramref name="condition"/> to the WHERE clause. A repeated call combines the predicates
    /// with <c>and</c>. Returns a new builder; the current one is unchanged.
    /// </summary>
    /// <param name="condition">The predicate each row must satisfy.</param>
    /// <returns>A builder with the added predicate.</returns>
    public EntityBuilder<TEntity> Where(Expression<Func<TEntity, bool>> condition)
    {
        var b = Clone();
        // A predicate over a Cast selection that fails on NULL elements must not discard those rows in
        // SQL: the row passes through (predicate OR element IS NULL) so the cast failure still surfaces
        // from the materializer, exactly as it does without the predicate.
        if (_query is { } derived && derived.CastCanFailOnNullElements && condition is not null)
            condition = WithCastNullPassThrough(condition);

        if (_condition is not null && condition is not null)
        {
            var replVisitor = new ReplaceParameterExpressionVisitor(_condition.Parameters[0]);
            var newBody = Expression.AndAlso(_condition.Body, replVisitor.Visit(condition.Body));
            b._condition = Expression.Lambda<Func<TEntity, bool>>(newBody, _condition.Parameters[0]);
        }
        else
            b._condition = condition;

        return b;
    }
    /// <summary>
    /// Disables <b>all</b> global query filters declared for the query's entity type (and for every
    /// entity joined by it), so the query reads the unfiltered rows. The current builder is unchanged;
    /// the returned builder is a copy with the all-or-nothing scope set. To disable only some filters,
    /// use one of the selective overloads.
    /// </summary>
    /// <returns>A builder that ignores every global query filter.</returns>
    public EntityBuilder<TEntity> IgnoreFilters()
    {
        var b = Clone();
        b._filterScope = b._filterScope.Union(QueryFilterScope.AllFilters);
        return b;
    }
    /// <summary>
    /// Disables every global query filter declared for the given entity types, leaving the filters of
    /// other entity types in the query active. A subsequent call accumulates: the returned builder
    /// carries the union of both scopes. An empty or <see langword="null"/>
    /// <paramref name="entityTypes"/> disables nothing. The current builder is unchanged.
    /// </summary>
    /// <param name="entityTypes">The entity types whose filters are disabled.</param>
    /// <returns>A builder that ignores the filters of the given entity types.</returns>
    public EntityBuilder<TEntity> IgnoreFilters(params Type[] entityTypes)
    {
        var scope = QueryFilterScope.FromTypes(entityTypes);
        if (scope.IsEmpty)
            return this;

        var b = Clone();
        b._filterScope = b._filterScope.Union(scope);
        return b;
    }
    /// <summary>
    /// Disables the named global query filters identified by <paramref name="filterKeys"/> on every
    /// entity type in the query. A subsequent call accumulates: the returned builder carries the union
    /// of both scopes. An empty or <see langword="null"/> <paramref name="filterKeys"/> disables
    /// nothing (mirroring EF Core). The current builder is unchanged.
    /// </summary>
    /// <param name="filterKeys">The filter keys to disable.</param>
    /// <returns>A builder that ignores the named filters.</returns>
    public EntityBuilder<TEntity> IgnoreFilters(IEnumerable<string> filterKeys)
    {
        var scope = QueryFilterScope.FromKeys(filterKeys);
        if (scope.IsEmpty)
            return this;

        var b = Clone();
        b._filterScope = b._filterScope.Union(scope);
        return b;
    }
    /// <summary>
    /// Disables the named global query filters identified by <paramref name="filterKeys"/> only on the
    /// given <paramref name="entityTypes"/> (the intersection of keys and types); an empty
    /// <paramref name="entityTypes"/> means any entity type. A subsequent call accumulates with the
    /// union. The key list is the gate: an empty or <see langword="null"/>
    /// <paramref name="filterKeys"/> disables nothing even when entity types are supplied. The current
    /// builder is unchanged.
    /// </summary>
    /// <param name="filterKeys">The filter keys to disable.</param>
    /// <param name="entityTypes">The entity types the disable is scoped to; empty means any entity type.</param>
    /// <returns>A builder that ignores the given named filters on the given entity types.</returns>
    public EntityBuilder<TEntity> IgnoreFilters(IEnumerable<string> filterKeys, params Type[] entityTypes)
    {
        var scope = QueryFilterScope.FromKeysAndTypes(filterKeys, entityTypes);
        if (scope.IsEmpty)
            return this;

        var b = Clone();
        b._filterScope = b._filterScope.Union(scope);
        return b;
    }
    /// <summary>
    /// Declares a split-query eager load for <paramref name="collection"/>: after the parent query is
    /// materialized, the loader fetches children with one query per key chunk and stitches them onto the
    /// parents in memory, rather than running one child query per parent.
    /// Only the stitching terminals
    /// (<c>ToList</c>/<c>ToListAsync</c> and <c>ToArray</c>/<c>ToArrayAsync</c>) honor the declaration;
    /// <c>ToHashSet</c>, <c>ToDictionary</c>, <c>First</c>, <c>FirstOrDefault</c>, <c>Single*</c>,
    /// <c>ToEnumerable</c>, <c>ToAsyncEnumerable</c> and <see cref="ToCommand"/> run the parent only and
    /// do not load the collection, and <c>Count</c>/<c>Any</c> stay scalar without extra load queries.
    /// <para>
    /// The parent's current collection value is cleared and refilled when it is non-null; a null value is
    /// assigned a fresh list when the member is settable. A read-only member whose value is null is
    /// rejected with <see cref="NotSupportedException"/>. Every target is validated before the parents are
    /// mutated, so the rejection leaves no parent partially populated. The child order follows the child
    /// query's order.
    /// </para>
    /// <para>
    /// A collection member may be declared only once: calling <c>LoadWith</c> twice for the same member
    /// throws <see cref="InvalidOperationException"/>. Declare distinct members on the same builder to
    /// load several collections.
    /// </para>
    /// <para>
    /// <paramref name="mode"/> selects the whole builder's loading strategy. <see cref="EagerLoadMode.Default"/>
    /// inherits the mode already chosen by an earlier <c>LoadWith</c> (split when none was); an explicit
    /// <see cref="EagerLoadMode.SplitQuery"/> or <see cref="EagerLoadMode.SingleQuery"/> applies to every
    /// declared collection, including one declared earlier. Repeating the same explicit mode is allowed,
    /// but choosing a different explicit mode is rejected with <see cref="NotSupportedException"/>.
    /// </para>
    /// </summary>
    /// <typeparam name="TChild">The child entity type.</typeparam>
    /// <typeparam name="TKey">
    /// The non-nullable key type shared by the parent and child selectors. A null key value observed at
    /// runtime is skipped and never matches.
    /// </typeparam>
    /// <param name="collection">The parent-side collection member to fill.</param>
    /// <param name="childQuery">Builds the child query from the data context that owns the parent query.</param>
    /// <param name="parentKey">Selects the parent key used to match children.</param>
    /// <param name="childKey">Selects the child key used to match parents.</param>
    /// <param name="mode">
    /// The whole-builder eager-load mode; <see cref="EagerLoadMode.Default"/> inherits the current choice
    /// (split when none was made).
    /// </param>
    /// <returns>A copy of this builder carrying the eager-load declaration and the resolved mode.</returns>
    /// <exception cref="InvalidOperationException">
    /// The collection member already carries an eager-load declaration on this builder.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined value.</exception>
    /// <exception cref="NotSupportedException">
    /// A different explicit mode is already active on this builder.
    /// </exception>
    public EntityBuilder<TEntity> LoadWith<TChild, TKey>(
        Expression<Func<TEntity, ICollection<TChild>>> collection,
        Func<IDataContext, EntityBuilder<TChild>> childQuery,
        Expression<Func<TEntity, TKey>> parentKey,
        Expression<Func<TChild, TKey>> childKey,
        EagerLoadMode mode = EagerLoadMode.Default)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(childQuery);
        ArgumentNullException.ThrowIfNull(parentKey);
        ArgumentNullException.ThrowIfNull(childKey);

        EnsureValidEagerLoadMode(mode);
        EnsureSupportsEagerLoading();
        var resolvedMode = ResolveEagerLoadMode(mode);

        // Plan-identity normalization: when these explicit keys select exactly a declared 1:N
        // relationship of the same navigation, the declaration is semantically the inferred-metadata
        // declaration and must key the same plan entry. ShapeKey (the graph identity) is untouched and
        // the legacy SQL/execution path is unchanged; only the plan identity is canonicalized. A
        // missing, ambiguous or malformed declaration returns null and keeps the legacy identity, so the
        // legacy overload never gains a metadata failure mode or a behavioural change.
        var planShapeKey = MetadataEagerLoadResolver.TryResolveEquivalentPlanShape(
            RequireContext, collection, parentKey, childKey);

        var spec = new EagerLoadSpec<TEntity, TChild, TKey>(
            collection, childQuery, parentKey, childKey, mode, planShapeKey: planShapeKey);

        if (spec.CollectionMember is { } member && _loadSpecs is not null)
        {
            foreach (var registered in _loadSpecs)
            {
                if (registered.CollectionMember is { } existing && existing.Equals(member))
                    throw new InvalidOperationException(
                        $"The collection member '{member.Name}' on '{typeof(TEntity).Name}' already has an " +
                        "eager-load declaration; remove the earlier LoadWith call or load a different collection.");
            }
        }

        var b = Clone();
        b._eagerLoadMode = resolvedMode;
        b._loadSpecs = _loadSpecs is null ? [spec] : [.. _loadSpecs, spec];

        return b;
    }
    /// <summary>
    /// Declares the eager loading of a <em>declared</em> collection navigation without explicit key
    /// selectors: the relationship is read from the mapping metadata — <c>HasMany</c> or
    /// <c>HasManyThrough</c> (fluent) or <c>[Relationship]</c> — and its ordered key components are
    /// paired positionally, parent component at position <c>i</c> with child component at position
    /// <c>i</c>.
    /// <para>
    /// The relationship is resolved and structurally validated when this method is called, so an
    /// undeclared navigation, a reference cardinality and malformed metadata are rejected before any SQL
    /// is generated and before any plan-cache entry exists. nextorm never infers a relationship from a
    /// naming convention, never matches key columns by name and never falls back to the first component
    /// of a composite key. A collection navigation can only be loaded through this collection route; the
    /// reference route rejects a collection relationship.
    /// </para>
    /// <para>
    /// The child query is the context's ordinary <c>From&lt;TChild&gt;()</c> source, so the related
    /// type's mapping and global filters apply; use the <c>childQuery</c> overload to add the child's own
    /// filters, ordering or per-parent paging. Modes, chunking, the assignment rule, ordering and the
    /// stitching terminals are the same as for the explicit-key overload. The declared-metadata form is
    /// SQL-only: the in-memory provider rejects it while the parent command is constructed, before any SQL
    /// and before any plan-cache entry.
    /// </para>
    /// </summary>
    /// <typeparam name="TChild">The related entity type.</typeparam>
    /// <param name="collection">The parent-side collection navigation to fill.</param>
    /// <param name="mode">
    /// The whole-builder eager-load mode; <see cref="EagerLoadMode.Default"/> inherits the current choice.
    /// </param>
    /// <returns>A copy of this builder carrying the eager-load declaration.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined value.</exception>
    /// <exception cref="InvalidOperationException">
    /// The navigation already carries an eager-load declaration on this builder.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The selector is not a collection navigation, no relationship is declared for it, the declared
    /// relationship is not a collection relationship of <typeparamref name="TChild"/>, its key lists are
    /// structurally invalid, a different explicit mode is already active, or the context is the in-memory
    /// provider.
    /// </exception>
    public EntityBuilder<TEntity> LoadWith<TChild>(
        Expression<Func<TEntity, ICollection<TChild>>> collection,
        EagerLoadMode mode = EagerLoadMode.Default)
    {
        ArgumentNullException.ThrowIfNull(collection);
        EnsureValidEagerLoadMode(mode);
        EnsureSupportsEagerLoading();

        if (RequireContext is SourceDataContext source)
            return AddSourceExpansion<TChild>(source, collection, collection: true, mode, null);

        const string form = "LoadWith(collection)";
        var binding = MetadataEagerLoadResolver.Resolve<TEntity, TChild>(
            RequireContext, collection, MetadataEagerLoadRoute.Collection, mode, form);
        var spec = new MetadataEagerLoadSpec<TEntity, TChild>(binding, collection, static ctx => ctx.From<TChild>());

        return AddMetadataLoadSpec(spec, binding.Navigation, ResolveEagerLoadMode(mode));
    }
    /// <summary>
    /// Declares the eager loading of a <em>declared</em> collection navigation through a child query,
    /// without explicit key selectors: the relationship is read from the mapping metadata — <c>HasMany</c>
    /// or <c>HasManyThrough</c> (fluent) or <c>[Relationship]</c> — and its ordered key components are
    /// paired positionally.
    /// <para>
    /// The relationship is resolved and structurally validated when this method is called, so an
    /// undeclared navigation, a reference cardinality and malformed metadata are rejected before any SQL
    /// is generated and before any plan-cache entry exists. nextorm never infers a relationship from a
    /// naming convention, never matches key columns by name and never falls back to the first component
    /// of a composite key. A collection navigation can only be loaded through this collection route; the
    /// reference route rejects a collection relationship.
    /// </para>
    /// <para>
    /// <paramref name="childQuery"/> supplies the child source, so it can add the child's own filters,
    /// ordering or per-parent paging; split loading honors every child-query shape. Modes, chunking, the
    /// assignment rule, ordering and the stitching terminals are the same as for the explicit-key
    /// overload. The declared-metadata form is SQL-only: the in-memory provider rejects it while the
    /// parent command is constructed, before any SQL and before any plan-cache entry.
    /// </para>
    /// </summary>
    /// <typeparam name="TChild">The related entity type.</typeparam>
    /// <param name="collection">The parent-side collection navigation to fill.</param>
    /// <param name="childQuery">Builds the child query from the data context that owns the parent query.</param>
    /// <param name="mode">
    /// The whole-builder eager-load mode; <see cref="EagerLoadMode.Default"/> inherits the current choice.
    /// </param>
    /// <returns>A copy of this builder carrying the eager-load declaration.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined value.</exception>
    /// <exception cref="InvalidOperationException">
    /// The navigation already carries an eager-load declaration on this builder.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The selector is not a collection navigation, no relationship is declared for it, the declared
    /// relationship is not a collection relationship of <typeparamref name="TChild"/>, its key lists are
    /// structurally invalid, a different explicit mode is already active, or the context is the in-memory
    /// provider.
    /// </exception>
    public EntityBuilder<TEntity> LoadWith<TChild>(
        Expression<Func<TEntity, ICollection<TChild>>> collection,
        Func<IDataContext, EntityBuilder<TChild>> childQuery,
        EagerLoadMode mode = EagerLoadMode.Default)
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(childQuery);
        EnsureValidEagerLoadMode(mode);
        EnsureSupportsEagerLoading();

        if (RequireContext is SourceDataContext source)
            return AddSourceExpansion(source, collection, collection: true, mode, childQuery);

        const string form = "LoadWith(collection, childQuery)";
        var binding = MetadataEagerLoadResolver.Resolve<TEntity, TChild>(
            RequireContext, collection, MetadataEagerLoadRoute.Collection, mode, form);
        var spec = new MetadataEagerLoadSpec<TEntity, TChild>(binding, collection, childQuery);

        return AddMetadataLoadSpec(spec, binding.Navigation, ResolveEagerLoadMode(mode));
    }
    /// <summary>
    /// Declares the eager loading of a <em>declared</em> reference navigation without explicit key
    /// selectors: the relationship is read from the mapping metadata — <c>HasOne</c>/<c>HasOneToOne</c>
    /// (fluent) or <c>[Relationship]</c> — and its ordered key components are paired positionally, parent
    /// component at position <c>i</c> with child component at position <c>i</c>.
    /// <para>
    /// The relationship is resolved and structurally validated when this method is called, so an
    /// undeclared navigation, a collection cardinality and malformed metadata are rejected before any SQL
    /// is generated and before any plan-cache entry exists. nextorm never infers a relationship from a
    /// naming convention, never matches key columns by name and never falls back to the first component
    /// of a composite key. A collection navigation can only be loaded through the collection route; this
    /// reference route rejects a collection relationship, including a many-to-many one.
    /// </para>
    /// <para>
    /// One related row is assigned per parent: no matching row assigns <see langword="null"/>, and more
    /// than one distinct full identity for the same parent throws
    /// <see cref="InvalidOperationException"/> before any parent is mutated. A read-only navigation can
    /// only be loaded when its current value already is the resolved row; otherwise it fails closed with
    /// <see cref="NotSupportedException"/>. The child query is the context's ordinary
    /// <c>From&lt;TChild&gt;()</c> source, so the related type's mapping and global filters apply; use the
    /// <c>childQuery</c> overload to add the child's own filters or ordering. Modes, chunking, ordering and
    /// the stitching terminals are the same as for the explicit-key overload, and a child page is rejected
    /// because a per-parent top-N applies to a collection. The declared-metadata form is SQL-only: the
    /// in-memory provider rejects it while the parent command is constructed, before any SQL and before
    /// any plan-cache entry.
    /// </para>
    /// </summary>
    /// <typeparam name="TChild">The related entity type.</typeparam>
    /// <param name="reference">The parent-side reference navigation to fill.</param>
    /// <param name="mode">
    /// The whole-builder eager-load mode; <see cref="EagerLoadMode.Default"/> inherits the current choice.
    /// </param>
    /// <returns>A copy of this builder carrying the eager-load declaration.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined value.</exception>
    /// <exception cref="InvalidOperationException">
    /// The navigation already carries an eager-load declaration on this builder, or more than one distinct
    /// related row matches a single parent.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The selector is not a reference navigation, no relationship is declared for it, the declared
    /// relationship is not a reference relationship of <typeparamref name="TChild"/>, its key lists are
    /// structurally invalid, a different explicit mode is already active, the child query pages per
    /// parent, the navigation is read-only and would have to be written, or the context is the in-memory
    /// provider.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public EntityBuilder<TEntity> LoadWith<TChild>(
        Expression<Func<TEntity, TChild?>> reference,
        EagerLoadMode mode = EagerLoadMode.Default)
        where TChild : class
    {
        ArgumentNullException.ThrowIfNull(reference);
        EnsureValidEagerLoadMode(mode);
        EnsureSupportsEagerLoading();

        if (RequireContext is SourceDataContext source)
            return AddSourceExpansion<TChild>(source, reference, collection: false, mode, null);

        const string form = "LoadWith(reference)";
        var binding = MetadataEagerLoadResolver.Resolve<TEntity, TChild>(
            RequireContext, reference, MetadataEagerLoadRoute.Reference, mode, form);
        var spec = new MetadataEagerLoadSpec<TEntity, TChild>(binding, collection: null, static ctx => ctx.From<TChild>());

        return AddMetadataLoadSpec(spec, binding.Navigation, ResolveEagerLoadMode(mode));
    }
    /// <summary>
    /// Declares the eager loading of a <em>declared</em> reference navigation through a child query,
    /// without explicit key selectors: the relationship is read from the mapping metadata —
    /// <c>HasOne</c>/<c>HasOneToOne</c> (fluent) or <c>[Relationship]</c> — and its ordered key components
    /// are paired positionally.
    /// <para>
    /// The relationship is resolved and structurally validated when this method is called, so an
    /// undeclared navigation, a collection cardinality and malformed metadata are rejected before any SQL
    /// is generated and before any plan-cache entry exists. nextorm never infers a relationship from a
    /// naming convention, never matches key columns by name and never falls back to the first component
    /// of a composite key. A collection navigation can only be loaded through the collection route; this
    /// reference route rejects a collection relationship, including a many-to-many one.
    /// </para>
    /// <para>
    /// One related row is assigned per parent: no matching row assigns <see langword="null"/>, and more
    /// than one distinct full identity for the same parent throws
    /// <see cref="InvalidOperationException"/> before any parent is mutated. A read-only navigation can
    /// only be loaded when its current value already is the resolved row; otherwise it fails closed with
    /// <see cref="NotSupportedException"/>. <paramref name="childQuery"/> can add the child's own filters
    /// or ordering; a child page is rejected because a per-parent top-N applies to a collection. Modes,
    /// chunking, ordering and the stitching terminals are the same as for the explicit-key overload. The
    /// declared-metadata form is SQL-only: the in-memory provider rejects it while the parent command is
    /// constructed, before any SQL and before any plan-cache entry.
    /// </para>
    /// </summary>
    /// <typeparam name="TChild">The related entity type.</typeparam>
    /// <param name="reference">The parent-side reference navigation to fill.</param>
    /// <param name="childQuery">Builds the child query from the data context that owns the parent query.</param>
    /// <param name="mode">
    /// The whole-builder eager-load mode; <see cref="EagerLoadMode.Default"/> inherits the current choice.
    /// </param>
    /// <returns>A copy of this builder carrying the eager-load declaration.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined value.</exception>
    /// <exception cref="InvalidOperationException">
    /// The navigation already carries an eager-load declaration on this builder, or more than one distinct
    /// related row matches a single parent.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The selector is not a reference navigation, no relationship is declared for it, the declared
    /// relationship is not a reference relationship of <typeparamref name="TChild"/>, its key lists are
    /// structurally invalid, a different explicit mode is already active, the child query pages per
    /// parent, the navigation is read-only and would have to be written, or the context is the in-memory
    /// provider.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public EntityBuilder<TEntity> LoadWith<TChild>(
        Expression<Func<TEntity, TChild?>> reference,
        Func<IDataContext, EntityBuilder<TChild>> childQuery,
        EagerLoadMode mode = EagerLoadMode.Default)
        where TChild : class
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(childQuery);
        EnsureValidEagerLoadMode(mode);
        EnsureSupportsEagerLoading();

        if (RequireContext is SourceDataContext source)
            return AddSourceExpansion(source, reference, collection: false, mode, childQuery);

        const string form = "LoadWith(reference, childQuery)";
        var binding = MetadataEagerLoadResolver.Resolve<TEntity, TChild>(
            RequireContext, reference, MetadataEagerLoadRoute.Reference, mode, form);
        var spec = new MetadataEagerLoadSpec<TEntity, TChild>(binding, collection: null, childQuery);

        return AddMetadataLoadSpec(spec, binding.Navigation, ResolveEagerLoadMode(mode));
    }
    /// <summary>
    /// Registers one additive metadata-driven eager-load declaration on a copy of this builder, applying
    /// the same duplicate-member rule as the explicit-key overload: a member that already carries a
    /// declaration on this builder is rejected instead of silently loading twice.
    /// </summary>
    /// <param name="spec">The metadata-driven specification to register.</param>
    /// <param name="member">The navigation member the declaration targets.</param>
    /// <param name="resolvedMode">The already resolved whole-builder eager-load mode.</param>
    /// <returns>A copy of this builder carrying the declaration.</returns>
    /// <exception cref="InvalidOperationException">The member already carries an eager-load declaration.</exception>
    private EntityBuilder<TEntity> AddMetadataLoadSpec(IEagerLoadSpec<TEntity> spec, MemberInfo member, EagerLoadMode resolvedMode)
    {
        if (_loadSpecs is not null)
        {
            foreach (var registered in _loadSpecs)
            {
                if (registered.CollectionMember is { } existing && existing.Equals(member))
                    throw new InvalidOperationException(
                        $"The navigation member '{member.Name}' on '{typeof(TEntity).Name}' already has an " +
                        "eager-load declaration; remove the earlier LoadWith call or load a different navigation.");
            }
        }

        var b = Clone();
        b._eagerLoadMode = resolvedMode;
        b._loadSpecs = _loadSpecs is null ? [spec] : [.. _loadSpecs, spec];

        return b;
    }
    private void EnsureSupportsEagerLoading()
    {
        if (_dataProvider is IEagerLoadingCapability { SupportsEagerLoading: false })
        {
            throw new NotSupportedException(
                "This provider does not support LoadWith eager loading (split-query, single-query or correlated).");
        }
    }
    /// <summary>
    /// Validates that <paramref name="mode"/> is a defined <see cref="EagerLoadMode"/> value.
    /// </summary>
    /// <param name="mode">The requested eager-load mode.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined value.</exception>
    private static void EnsureValidEagerLoadMode(EagerLoadMode mode)
    {
        switch (mode)
        {
            case EagerLoadMode.Default:
            case EagerLoadMode.SplitQuery:
            case EagerLoadMode.SingleQuery:
            case EagerLoadMode.Correlated:
            case EagerLoadMode.Auto:
                return;
            default:
                throw new ArgumentOutOfRangeException(
                    nameof(mode), mode,
                    $"'{mode}' is not a defined EagerLoadMode value; use Default, SplitQuery, SingleQuery, Correlated or Auto.");
        }
    }
    /// <summary>
    /// Resolves the requested mode against the mode already active on this builder. <see cref="EagerLoadMode.Default"/>
    /// inherits the active mode, an explicit mode may be repeated, and two different explicit modes are
    /// rejected because the mode belongs to the whole builder.
    /// </summary>
    /// <param name="mode">The requested mode, already validated.</param>
    /// <returns>The mode the returned builder carries.</returns>
    /// <exception cref="NotSupportedException">A different explicit mode is already active on this builder.</exception>
    private EagerLoadMode ResolveEagerLoadMode(EagerLoadMode mode)
    {
        if (mode == EagerLoadMode.Default)
            return _eagerLoadMode;

        if (_eagerLoadMode == EagerLoadMode.Default || _eagerLoadMode == mode)
            return mode;

        throw new NotSupportedException(
            $"EagerLoadMode.{_eagerLoadMode} is already active on this builder and EagerLoadMode.{mode} " +
            "conflicts with it: the eager-load mode applies to the whole builder, so all LoadWith calls " +
            "must use the same explicit mode.");
    }
    /// <summary>
    /// Declares a <c>LEFT JOIN</c> to <paramref name="child"/> that fills the <paramref name="collection"/>
    /// member of every parent when the query is enumerated by a list terminal. The returned builder is a
    /// copy; the current builder is unchanged.
    /// <para>
    /// The join is part of the query: <see cref="ToCommand"/> emits
    /// <c>... from Parent as t1 left join Child as t2 on &lt;predicate&gt;</c> while still materializing
    /// <typeparamref name="TEntity"/> rows, so a bare <see cref="ToCommand"/> may repeat a parent once
    /// per matching child. The parent/child keys are resolved from the declared relationship metadata (or
    /// from a local <see cref="JoinOptions"/> configuration, which fully replaces the metadata for this
    /// call); a composite principal/foreign key is supported componentwise. A relationship that is not
    /// declared, a many-to-many without a junction, or a composite-junction many-to-many is rejected with <see cref="NotSupportedException"/> — use the explicit-key overload
    /// instead.
    /// The list terminals
    /// execute one denormalized command and stitch the children onto the deduplicated parents; the
    /// non-list terminals exclude this join and evaluate the parent only.
    /// </para>
    /// </summary>
    /// <typeparam name="TChild">The child entity type.</typeparam>
    /// <param name="child">The child source.</param>
    /// <param name="predicate">The join predicate over the parent and child.</param>
    /// <param name="collection">The parent-side collection member the joined children fill.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A copy of this builder carrying the join declaration.</returns>
    /// <exception cref="NotSupportedException">The join kind or relationship is not supported.</exception>
    public EntityBuilder<TEntity> JoinInto<TChild>(
        EntityBuilder<TChild> child,
        Expression<Func<TEntity, TChild, bool>> predicate,
        Expression<Func<TEntity, ICollection<TChild>>> collection,
        Action<JoinOptions>? options = null)
        => JoinInto(child, predicate, collection, JoinType.Left, options);
    /// <summary>
    /// Declares a <c>LEFT JOIN</c> to the mapping of <typeparamref name="TChild"/> that fills the
    /// <paramref name="collection"/> member of every parent when the query is enumerated by a list
    /// terminal. The child source is the mapping of <typeparamref name="TChild"/>, so no child builder is
    /// supplied. The returned builder is a copy; the current builder is unchanged.
    /// <para>
    /// Equivalent to
    /// <see cref="JoinInto{TChild}(EntityBuilder{TChild}, Expression{Func{TEntity, TChild, bool}}, Expression{Func{TEntity, ICollection{TChild}}}, Action{JoinOptions}?)"/>
    /// with the child source resolved from the data context; the parent/child keys are resolved from the
    /// declared relationship metadata (or from a local <see cref="JoinOptions"/> configuration) and a
    /// relationship that cannot be resolved is rejected with <see cref="NotSupportedException"/>.
    /// </para>
    /// </summary>
    /// <typeparam name="TChild">The child entity type.</typeparam>
    /// <param name="predicate">The join predicate over the parent and child.</param>
    /// <param name="collection">The parent-side collection member the joined children fill.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A copy of this builder carrying the join declaration.</returns>
    /// <exception cref="NotSupportedException">The join kind or relationship is not supported.</exception>
    public EntityBuilder<TEntity> JoinInto<TChild>(
        Expression<Func<TEntity, TChild, bool>> predicate,
        Expression<Func<TEntity, ICollection<TChild>>> collection,
        Action<JoinOptions>? options = null)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return JoinInto(RequireContext.From<TChild>(), predicate, collection, options);
    }
    /// <summary>
    /// Declares a typed join to <paramref name="child"/> (see
    /// <see cref="JoinInto{TChild}(EntityBuilder{TChild}, Expression{Func{TEntity, TChild, bool}}, Expression{Func{TEntity, ICollection{TChild}}}, Action{JoinOptions}?)"/>)
    /// that fills the <paramref name="collection"/> member. Only <see cref="JoinType.Inner"/> and
    /// <see cref="JoinType.Left"/> are accepted; any other kind throws <see cref="NotSupportedException"/>.
    /// The returned builder is a copy; the current builder is unchanged.
    /// </summary>
    /// <typeparam name="TChild">The child entity type.</typeparam>
    /// <param name="child">The child source.</param>
    /// <param name="predicate">The join predicate over the parent and child.</param>
    /// <param name="collection">The parent-side collection member the joined children fill.</param>
    /// <param name="joinType">The join kind; <see cref="JoinType.Inner"/> or <see cref="JoinType.Left"/>.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A copy of this builder carrying the join declaration.</returns>
    /// <exception cref="NotSupportedException">The join kind or relationship is not supported.</exception>
    /// <remarks>
    /// A <c>Where</c> declared on the child source is folded into the join's <c>ON</c> condition together
    /// with <paramref name="predicate"/>, so a matched parent keeps only the filtered children while a
    /// <c>LEFT</c> join still keeps a parent whose children are all filtered out. Only the child's own
    /// <c>Where</c> is supported: any other child-query modifier (ordering, paging, <c>Distinct</c>,
    /// grouping, joins, a table modifier or a nested eager load) throws
    /// <see cref="NotSupportedException"/> at the declaration, before the query is prepared or executed. A
    /// derived (<c>As</c>) child source is supported when its only modifier is its own
    /// <c>Where</c>; any other modifier on or inside it is rejected the same way.
    /// </remarks>
    public EntityBuilder<TEntity> JoinInto<TChild>(
        EntityBuilder<TChild> child,
        Expression<Func<TEntity, TChild, bool>> predicate,
        Expression<Func<TEntity, ICollection<TChild>>> collection,
        JoinType joinType,
        Action<JoinOptions>? options = null)
    {
        ArgumentNullException.ThrowIfNull(child);
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(collection);
        EnsureJoinIntoSupported(joinType);
        EnsureJoinIntoSource(nameof(JoinInto));

        var opts = new JoinOptions();
        options?.Invoke(opts);

        var relationship = ResolveJoinIntoRelationship(collection, opts);
        if (relationship.Kind is RelationshipKind.ManyToMany)
        {
            var (manyToMany, linkJoin, childJoin) = JoinIntoManyToManySpec<TEntity, TChild>.Create(
                child, predicate, collection, relationship, joinType, opts, RequireContext);
            return AddJoinInto(manyToMany, linkJoin, childJoin);
        }

        var joinPredicate = FoldJoinIntoChildPredicate(child, predicate);
        var spec = new JoinIntoSpec<TEntity, TChild>(child, joinPredicate, collection, relationship, joinType);
        return AddJoinInto(spec, new JoinExpression(joinPredicate, joinType)
        {
            From = JoinSourceLock.Apply(GetJoinSource(child), opts),
            Strictness = opts.Strictness ?? JoinStrictness.Default,
            IsGlobal = opts.IsGlobal,
            JoinHint = opts.JoinHint,
            TableHints = opts.TableHints,
            SuppressCartesianWarning = opts.CartesianWarningSuppressed
        });
    }
    /// <summary>
    /// Declares a typed join to the mapping of <typeparamref name="TChild"/> (see
    /// <see cref="JoinInto{TChild}(Expression{Func{TEntity, TChild, bool}}, Expression{Func{TEntity, ICollection{TChild}}}, Action{JoinOptions}?)"/>)
    /// that fills the <paramref name="collection"/> member and uses the given <paramref name="joinType"/>.
    /// Only <see cref="JoinType.Inner"/> and <see cref="JoinType.Left"/> are accepted; any other kind throws
    /// <see cref="NotSupportedException"/>. The returned builder is a copy; the current builder is unchanged.
    /// </summary>
    /// <typeparam name="TChild">The child entity type.</typeparam>
    /// <param name="predicate">The join predicate over the parent and child.</param>
    /// <param name="collection">The parent-side collection member the joined children fill.</param>
    /// <param name="joinType">The join kind; <see cref="JoinType.Inner"/> or <see cref="JoinType.Left"/>.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A copy of this builder carrying the join declaration.</returns>
    /// <exception cref="NotSupportedException">The join kind or relationship is not supported.</exception>
    public EntityBuilder<TEntity> JoinInto<TChild>(
        Expression<Func<TEntity, TChild, bool>> predicate,
        Expression<Func<TEntity, ICollection<TChild>>> collection,
        JoinType joinType,
        Action<JoinOptions>? options = null)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return JoinInto(RequireContext.From<TChild>(), predicate, collection, joinType, options);
    }
    /// <summary>
    /// Declares a <c>LEFT JOIN</c> to <paramref name="child"/> that assigns the single joined child to the
    /// one-to-one <paramref name="navigation"/> reference of every parent when the query is enumerated by a
    /// list terminal. The returned builder is a copy; the current builder is unchanged.
    /// <para>
    /// The relationship must be declared as one-to-one (<c>HasOneToOne</c>) so the principal/foreign keys
    /// are known. The foreign-key uniqueness is a declaration-time trust: the core neither inspects the
    /// schema or the data nor imposes a uniqueness constraint. At most one child is assigned per parent; a
    /// <c>LEFT</c> join leaves the reference <see langword="null"/> when no child matches, while an
    /// <c>INNER</c> join excludes the parent. A parent that matches more than one distinct non-null child
    /// identity throws <see cref="InvalidOperationException"/> at materialization. Repeated rows of the
    /// same child identity are tolerated (the first child wins), including cartesian repeats caused by a
    /// neighbouring join and keyless/null-identity children, for which the core cannot distinguish a
    /// repeat from a genuinely different child.
    /// </para>
    /// </summary>
    /// <typeparam name="TChild">The child entity type.</typeparam>
    /// <param name="child">The child source.</param>
    /// <param name="predicate">The join predicate over the parent and child.</param>
    /// <param name="navigation">The parent-side reference navigation the joined child fills.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A copy of this builder carrying the join declaration.</returns>
    /// <exception cref="NotSupportedException">The join kind, relationship kind or keys are not supported.</exception>
    public EntityBuilder<TEntity> JoinInto<TChild>(
        EntityBuilder<TChild> child,
        Expression<Func<TEntity, TChild, bool>> predicate,
        Expression<Func<TEntity, TChild?>> navigation,
        Action<JoinOptions>? options = null)
        where TChild : class
        => JoinInto(child, predicate, navigation, JoinType.Left, options);
    /// <summary>
    /// Declares a <c>LEFT JOIN</c> to the mapping of <typeparamref name="TChild"/> that assigns the single
    /// joined child to the one-to-one <paramref name="navigation"/> reference of every parent when the query
    /// is enumerated by a list terminal. The child source is the mapping of <typeparamref name="TChild"/>, so
    /// no child builder is supplied. The returned builder is a copy; the current builder is unchanged.
    /// <para>
    /// Equivalent to
    /// <see cref="JoinInto{TChild}(EntityBuilder{TChild}, Expression{Func{TEntity, TChild, bool}}, Expression{Func{TEntity, TChild}}, Action{JoinOptions}?)"/>
    /// with the child source resolved from the data context. The relationship must be declared as
    /// one-to-one so the principal/foreign keys are known; an unresolvable relationship is rejected with
    /// <see cref="NotSupportedException"/>.
    /// </para>
    /// </summary>
    /// <typeparam name="TChild">The child entity type.</typeparam>
    /// <param name="predicate">The join predicate over the parent and child.</param>
    /// <param name="navigation">The parent-side reference navigation the joined child fills.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A copy of this builder carrying the join declaration.</returns>
    /// <exception cref="NotSupportedException">The join kind, relationship kind or keys are not supported.</exception>
    public EntityBuilder<TEntity> JoinInto<TChild>(
        Expression<Func<TEntity, TChild, bool>> predicate,
        Expression<Func<TEntity, TChild?>> navigation,
        Action<JoinOptions>? options = null)
        where TChild : class
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return JoinInto(RequireContext.From<TChild>(), predicate, navigation, options);
    }
    /// <summary>
    /// Declares a typed join to <paramref name="child"/> (see
    /// <see cref="JoinInto{TChild}(EntityBuilder{TChild}, Expression{Func{TEntity, TChild, bool}}, Expression{Func{TEntity, TChild}}, Action{JoinOptions}?)"/>)
    /// that assigns the single joined child to the one-to-one <paramref name="navigation"/> reference.
    /// Only <see cref="JoinType.Inner"/> and <see cref="JoinType.Left"/> are accepted; any other kind
    /// throws <see cref="NotSupportedException"/>. The returned builder is a copy; the current builder is
    /// unchanged.
    /// </summary>
    /// <typeparam name="TChild">The child entity type.</typeparam>
    /// <param name="child">The child source.</param>
    /// <param name="predicate">The join predicate over the parent and child.</param>
    /// <param name="navigation">The parent-side reference navigation the joined child fills.</param>
    /// <param name="joinType">The join kind; <see cref="JoinType.Inner"/> or <see cref="JoinType.Left"/>.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A copy of this builder carrying the join declaration.</returns>
    /// <exception cref="NotSupportedException">The join kind, relationship kind or keys are not supported.</exception>
    /// <remarks>
    /// A <c>Where</c> declared on the child source is folded into the join's <c>ON</c> condition together
    /// with <paramref name="predicate"/>, so a matched parent keeps only the filtered child while a
    /// <c>LEFT</c> join still keeps a parent whose child is filtered out (the reference stays
    /// <see langword="null"/>). Only the child's own <c>Where</c> is supported: any other child-query
    /// modifier throws <see cref="NotSupportedException"/> at the declaration, before the query is
    /// prepared or executed. A derived (<c>As</c>) child source is supported when its only modifier is
    /// its own <c>Where</c>; any other modifier on or inside it is rejected the same way.
    /// </remarks>
    public EntityBuilder<TEntity> JoinInto<TChild>(
        EntityBuilder<TChild> child,
        Expression<Func<TEntity, TChild, bool>> predicate,
        Expression<Func<TEntity, TChild?>> navigation,
        JoinType joinType,
        Action<JoinOptions>? options = null)
        where TChild : class
    {
        ArgumentNullException.ThrowIfNull(child);
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(navigation);
        EnsureJoinIntoSupported(joinType);
        EnsureJoinIntoSource(nameof(JoinInto));

        var opts = new JoinOptions();
        options?.Invoke(opts);

        var relationship = ResolveJoinIntoReferenceRelationship(navigation, opts);
        var joinPredicate = FoldJoinIntoChildPredicate(child, predicate);
        var spec = new JoinIntoReferenceSpec<TEntity, TChild>(child, joinPredicate, navigation, relationship, joinType);
        return AddJoinInto(spec, new JoinExpression(joinPredicate, joinType)
        {
            From = JoinSourceLock.Apply(GetJoinSource(child), opts),
            Strictness = opts.Strictness ?? JoinStrictness.Default,
            IsGlobal = opts.IsGlobal,
            JoinHint = opts.JoinHint,
            TableHints = opts.TableHints,
            SuppressCartesianWarning = opts.CartesianWarningSuppressed
        });
    }
    /// <summary>
    /// Declares a typed join to the mapping of <typeparamref name="TChild"/> (see
    /// <see cref="JoinInto{TChild}(Expression{Func{TEntity, TChild, bool}}, Expression{Func{TEntity, TChild}}, Action{JoinOptions}?)"/>)
    /// that assigns the single joined child to the one-to-one <paramref name="navigation"/> reference and
    /// uses the given <paramref name="joinType"/>. Only <see cref="JoinType.Inner"/> and
    /// <see cref="JoinType.Left"/> are accepted; any other kind throws <see cref="NotSupportedException"/>.
    /// The returned builder is a copy; the current builder is unchanged.
    /// </summary>
    /// <typeparam name="TChild">The child entity type.</typeparam>
    /// <param name="predicate">The join predicate over the parent and child.</param>
    /// <param name="navigation">The parent-side reference navigation the joined child fills.</param>
    /// <param name="joinType">The join kind; <see cref="JoinType.Inner"/> or <see cref="JoinType.Left"/>.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A copy of this builder carrying the join declaration.</returns>
    /// <exception cref="NotSupportedException">The join kind, relationship kind or keys are not supported.</exception>
    public EntityBuilder<TEntity> JoinInto<TChild>(
        Expression<Func<TEntity, TChild, bool>> predicate,
        Expression<Func<TEntity, TChild?>> navigation,
        JoinType joinType,
        Action<JoinOptions>? options = null)
        where TChild : class
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return JoinInto(RequireContext.From<TChild>(), predicate, navigation, joinType, options);
    }
    /// <summary>
    /// Declares a <c>LEFT JOIN</c> to <paramref name="child"/> that fills the <paramref name="collection"/>
    /// member, using the explicit <paramref name="parentKey"/>/<paramref name="childKey"/> selectors
    /// instead of declared relationship metadata (symmetrical to the <c>LoadWith</c> fallback). The
    /// returned builder is a copy; the current builder is unchanged.
    /// </summary>
    /// <typeparam name="TChild">The child entity type.</typeparam>
    /// <typeparam name="TKey">The non-nullable key type shared by the two selectors.</typeparam>
    /// <param name="child">The child source.</param>
    /// <param name="predicate">The join predicate over the parent and child.</param>
    /// <param name="collection">The parent-side collection member the joined children fill.</param>
    /// <param name="parentKey">Selects the parent key used to group the rows.</param>
    /// <param name="childKey">Selects the child key used to group the rows.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A copy of this builder carrying the join declaration.</returns>
    /// <exception cref="NotSupportedException">The key selectors select different types.</exception>
    /// <remarks>
    /// A <c>Where</c> declared on the child source is folded into the join's <c>ON</c> condition together
    /// with <paramref name="predicate"/>, so a matched parent keeps only the filtered children while the
    /// <c>LEFT</c> join still keeps a parent whose children are all filtered out. Only the child's own
    /// <c>Where</c> is supported: any other child-query modifier throws
    /// <see cref="NotSupportedException"/> at the declaration, before the query is prepared or executed. A
    /// derived (<c>As</c>) child source is supported when its only modifier is its own
    /// <c>Where</c>; any other modifier on or inside it is rejected the same way.
    /// </remarks>
    public EntityBuilder<TEntity> JoinInto<TChild, TKey>(
        EntityBuilder<TChild> child,
        Expression<Func<TEntity, TChild, bool>> predicate,
        Expression<Func<TEntity, ICollection<TChild>>> collection,
        Expression<Func<TEntity, TKey>> parentKey,
        Expression<Func<TChild, TKey>> childKey,
        Action<JoinOptions>? options = null)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(child);
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(parentKey);
        ArgumentNullException.ThrowIfNull(childKey);
        EnsureJoinIntoSource(nameof(JoinInto));
        ValidateJoinIntoKeys(parentKey, childKey);

        var opts = new JoinOptions();
        options?.Invoke(opts);

        var joinPredicate = FoldJoinIntoChildPredicate(child, predicate);
        var spec = new JoinIntoSpec<TEntity, TChild, TKey>(child, joinPredicate, collection, parentKey, childKey, JoinType.Left);
        return AddJoinInto(spec, new JoinExpression(joinPredicate, JoinType.Left)
        {
            From = JoinSourceLock.Apply(GetJoinSource(child), opts),
            Strictness = opts.Strictness ?? JoinStrictness.Default,
            IsGlobal = opts.IsGlobal,
            JoinHint = opts.JoinHint,
            TableHints = opts.TableHints,
            SuppressCartesianWarning = opts.CartesianWarningSuppressed
        });
    }
    /// <summary>
    /// Declares a <c>LEFT JOIN</c> to the mapping of <typeparamref name="TChild"/> that fills the
    /// <paramref name="collection"/> member, using the explicit
    /// <paramref name="parentKey"/>/<paramref name="childKey"/> selectors instead of declared relationship
    /// metadata. The child source is the mapping of <typeparamref name="TChild"/>, so no child builder is
    /// supplied; the call is equivalent to
    /// <see cref="JoinInto{TChild, TKey}(EntityBuilder{TChild}, Expression{Func{TEntity, TChild, bool}}, Expression{Func{TEntity, ICollection{TChild}}}, Expression{Func{TEntity, TKey}}, Expression{Func{TChild, TKey}}, Action{JoinOptions}?)"/>
    /// with the child source resolved from the data context. The returned builder is a copy; the current
    /// builder is unchanged.
    /// </summary>
    /// <typeparam name="TChild">The child entity type.</typeparam>
    /// <typeparam name="TKey">The non-nullable key type shared by the two selectors.</typeparam>
    /// <param name="predicate">The join predicate over the parent and child.</param>
    /// <param name="collection">The parent-side collection member the joined children fill.</param>
    /// <param name="parentKey">Selects the parent key used to group the rows.</param>
    /// <param name="childKey">Selects the child key used to group the rows.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A copy of this builder carrying the join declaration.</returns>
    /// <exception cref="NotSupportedException">The key selectors select different types.</exception>
    public EntityBuilder<TEntity> JoinInto<TChild, TKey>(
        Expression<Func<TEntity, TChild, bool>> predicate,
        Expression<Func<TEntity, ICollection<TChild>>> collection,
        Expression<Func<TEntity, TKey>> parentKey,
        Expression<Func<TChild, TKey>> childKey,
        Action<JoinOptions>? options = null)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return JoinInto(RequireContext.From<TChild>(), predicate, collection, parentKey, childKey, options);
    }
    /// <summary>
    /// Declares a <c>LEFT JOIN</c> to the mapping of <typeparamref name="TChild"/> that fills the
    /// <paramref name="collection"/> member of every parent, taking both join keys from the relationship
    /// the navigation declares. The navigation selects the relationship, so the caller does not restate
    /// its keys: the <c>ON</c> condition is the ordered principal/foreign component equality of the
    /// declared relationship, conjoined componentwise (a composite key contributes one equality per
    /// component, in declaration order).
    /// <para>
    /// <paramref name="filter"/> is an <b>additional</b> restriction appended to that <c>ON</c> condition
    /// as one more conjunct; it never replaces the declared-key equality and is never moved into a
    /// parent-filtering <c>WHERE</c>, so a parent whose children are all filtered out is still returned
    /// with an empty collection. <see langword="null"/> means no additional restriction. For a many-to-many
    /// navigation the existing junction synthesis supplies both key edges, and the filter is appended to
    /// the link-to-child edge exactly where the explicit forms append their predicate.
    /// </para>
    /// <para>
    /// The child source is the mapping of <typeparamref name="TChild"/> resolved from the data context -
    /// the same resolution the source-less overloads use, so a configured mapping keeps precedence. The
    /// returned builder is a copy; the current builder is unchanged.
    /// </para>
    /// </summary>
    /// <typeparam name="TChild">The child entity type, inferred from the collection navigation.</typeparam>
    /// <param name="collection">The parent-side collection navigation the joined children fill.</param>
    /// <param name="filter">An additional predicate over the parent and child, conjoined into the join's <c>ON</c>; <see langword="null"/> for no additional restriction.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A copy of this builder carrying the join declaration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="collection"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The navigation does not resolve to a declared relationship, the cardinality or the keys are unsupported, or the key type has no value equality.</exception>
    // Outranks the reference form for a collection-typed navigation: both overloads are applicable to
    // `p => p.Children` (a concrete List<Children> also converts to `TChild` itself), and the reference
    // form is ordinarily the "more specific" candidate, which would bind the collection to a one-to-one
    // join. The priority makes the collection form the winner for exactly the navigations it supports.
    [OverloadResolutionPriority(1)]
    public EntityBuilder<TEntity> JoinInto<TChild>(
        Expression<Func<TEntity, ICollection<TChild>>> collection,
        Expression<Func<TEntity, TChild, bool>>? filter = null,
        Action<JoinOptions>? options = null)
    {
        ArgumentNullException.ThrowIfNull(collection);
        EnsureJoinIntoSource(nameof(JoinInto));

        var opts = new JoinOptions();
        options?.Invoke(opts);

        var relationship = ResolveJoinIntoRelationship(collection, opts);
        var condition = BuildNavigationJoinCondition(relationship, filter);
        var child = RequireContext.From<TChild>();

        if (relationship.Kind is RelationshipKind.ManyToMany)
        {
            var (manyToMany, linkJoin, childJoin) = JoinIntoManyToManySpec<TEntity, TChild>.Create(
                child, condition, collection, relationship, JoinType.Left, opts, RequireContext);
            return AddJoinInto(manyToMany, linkJoin, childJoin);
        }

        var spec = new JoinIntoSpec<TEntity, TChild>(child, condition, collection, relationship, JoinType.Left);
        return AddJoinInto(spec, CreateJoinIntoEdge(child, condition, opts));
    }
    /// <summary>
    /// Declares a <c>LEFT JOIN</c> to the mapping of <typeparamref name="TChild"/> that assigns the single
    /// joined child to the one-to-one <paramref name="navigation"/> reference of every parent, taking both
    /// join keys from the relationship the navigation declares. The navigation selects the relationship,
    /// so the caller does not restate its keys: the <c>ON</c> condition is the ordered principal/foreign
    /// component equality of the declared relationship, conjoined componentwise.
    /// <para>
    /// <paramref name="filter"/> is an <b>additional</b> restriction appended to that <c>ON</c> condition
    /// as one more conjunct; it never replaces the declared-key equality and is never moved into a
    /// parent-filtering <c>WHERE</c>, so a parent whose only candidate child is filtered out keeps a
    /// <see langword="null"/> reference instead of disappearing. <see langword="null"/> means no
    /// additional restriction. At most one child is assigned per parent, as for the explicit forms.
    /// </para>
    /// <para>
    /// The child source is the mapping of <typeparamref name="TChild"/> resolved from the data context -
    /// the same resolution the source-less overloads use, so a configured mapping keeps precedence. The
    /// returned builder is a copy; the current builder is unchanged.
    /// </para>
    /// </summary>
    /// <typeparam name="TChild">The child entity type, inferred from the reference navigation.</typeparam>
    /// <param name="navigation">The parent-side reference navigation the joined child fills.</param>
    /// <param name="filter">An additional predicate over the parent and child, conjoined into the join's <c>ON</c>; <see langword="null"/> for no additional restriction.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A copy of this builder carrying the join declaration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="navigation"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The navigation does not resolve to a declared one-to-one relationship, the navigation has no setter, or the key type has no value equality.</exception>
    public EntityBuilder<TEntity> JoinInto<TChild>(
        Expression<Func<TEntity, TChild?>> navigation,
        Expression<Func<TEntity, TChild, bool>>? filter = null,
        Action<JoinOptions>? options = null)
        where TChild : class
    {
        ArgumentNullException.ThrowIfNull(navigation);
        EnsureJoinIntoSource(nameof(JoinInto));

        var opts = new JoinOptions();
        options?.Invoke(opts);

        var relationship = ResolveJoinIntoReferenceRelationship(navigation, opts);
        var condition = BuildNavigationJoinCondition(relationship, filter);
        var child = RequireContext.From<TChild>();

        var spec = new JoinIntoReferenceSpec<TEntity, TChild>(child, condition, navigation, relationship, JoinType.Left);
        return AddJoinInto(spec, CreateJoinIntoEdge(child, condition, opts));
    }
    /// <summary>
    /// Builds the <c>ON</c> condition of a navigation-first <c>JoinInto</c> from the declared relationship:
    /// one equality per ordered principal/foreign component, conjoined in declaration order, with
    /// <paramref name="filter"/> appended as an additional conjunct. A junction relationship contributes no
    /// direct key equality - the junction synthesis supplies both edges - so only the filter (or an
    /// always-true predicate when it is absent) is returned.
    /// </summary>
    /// <typeparam name="TChild">The child entity type.</typeparam>
    /// <param name="relationship">The declared relationship the navigation resolved to.</param>
    /// <param name="filter">The additional restriction, or <see langword="null"/> for none.</param>
    /// <returns>The join condition.</returns>
    private static Expression<Func<TEntity, TChild, bool>> BuildNavigationJoinCondition<TChild>(
        IRelationshipMetadata relationship,
        Expression<Func<TEntity, TChild, bool>>? filter)
    {
        if (relationship.Kind is RelationshipKind.ManyToMany)
        {
            if (filter is not null)
                return filter;

            return static (_, _) => true;
        }

        // A hand-written IRelationshipMetadata validates its keys lazily (or not at all); validate here so
        // a malformed declaration is rejected before an index past the shorter key list can be read, and
        // never degrades into a partially-keyed join.
        RelationshipResolver.ValidateRelationship(relationship);

        var principalKey = relationship.PrincipalKey;
        var foreignKey = relationship.ForeignKey;

        // The filter's own parameters are reused as the join parameters, so the appended filter needs no
        // re-binding and both entities are bound exactly once in the emitted SQL.
        var parentParameter = filter?.Parameters[0] ?? Expression.Parameter(typeof(TEntity), "p");
        var childParameter = filter?.Parameters[1] ?? Expression.Parameter(typeof(TChild), "c");

        Expression? condition = null;
        for (var i = 0; i < principalKey.Count; i++)
        {
            var equality = JoinIntoSpecHelpers.BuildKeyEquality(
                Expression.Property(parentParameter, principalKey[i].PropertyInfo),
                Expression.Property(childParameter, foreignKey[i].PropertyInfo),
                principalKey[i].PropertyInfo.PropertyType,
                "JoinInto");
            condition = condition is null ? equality : Expression.AndAlso(condition, equality);
        }

        var body = filter is null ? condition! : Expression.AndAlso(condition!, filter.Body);
        return Expression.Lambda<Func<TEntity, TChild, bool>>(body, parentParameter, childParameter);
    }
    /// <summary>
    /// Builds the child join edge of a navigation-first <c>JoinInto</c>: the metadata-derived condition as
    /// the <c>ON</c> of a left join, with the per-join options copied onto the edge. This mirrors the edge
    /// construction inside the legacy overloads, whose bodies stay frozen by the compatibility contract.
    /// </summary>
    /// <typeparam name="TChild">The child entity type.</typeparam>
    /// <param name="child">The child source.</param>
    /// <param name="condition">The join condition.</param>
    /// <param name="options">The already-applied per-join options.</param>
    /// <returns>The child join edge.</returns>
    private JoinExpression CreateJoinIntoEdge<TChild>(
        EntityBuilder<TChild> child,
        Expression<Func<TEntity, TChild, bool>> condition,
        JoinOptions options)
        => new(condition, JoinType.Left)
        {
            From = JoinSourceLock.Apply(GetJoinSource(child), options),
            Strictness = options.Strictness ?? JoinStrictness.Default,
            IsGlobal = options.IsGlobal,
            JoinHint = options.JoinHint,
            TableHints = options.TableHints,
            SuppressCartesianWarning = options.CartesianWarningSuppressed
        };
    /// <summary>Validates the <c>JoinInto</c> join kind: only inner and left edges are supported.</summary>
    private static void EnsureJoinIntoSupported(JoinType joinType)
    {
        if (joinType is not (JoinType.Inner or JoinType.Left))
            throw new NotSupportedException(
                $"JoinInto supports only {nameof(JoinType.Inner)} and {nameof(JoinType.Left)} joins, not {joinType}.");
    }
    /// <summary>Rejects <c>JoinInto</c> over a derived (<c>As</c>) or joined projection source.</summary>
    private void EnsureJoinIntoSource(string method)
    {
        if (_query is not null || typeof(TEntity).TryGetProjectionDimension(out _))
            throw new NotSupportedException(
                $"{method} cannot be applied to a derived (As) or joined projection source.");
    }
    /// <summary>
    /// Rejects every child-query shape a <c>JoinInto</c> cannot represent in the join's <c>ON</c>
    /// condition, then folds the child's own <c>Where</c> into <paramref name="predicate"/> exactly once.
    /// The join selects the child source itself, so only the child's own <c>Where</c> has a place in the
    /// predicate; ordering, paging, grouping, joins, table modifiers and a nested eager-load graph are
    /// reported instead of being silently dropped. Composing here — at the terminal overload, never in a
    /// forwarding one — keeps the declaration's spec, <see cref="JoinExpression.JoinCondition"/> and
    /// <see cref="JoinExpression.OriginalJoinCondition"/> on one and the same composed predicate.
    /// </summary>
    /// <typeparam name="TChild">The child entity type.</typeparam>
    /// <param name="child">The child source declared on the join.</param>
    /// <param name="predicate">The caller predicate over the parent and child.</param>
    /// <param name="allowOrderingAndPaging">
    /// When <see langword="true"/>, the child's own ordering and <c>Limit</c>/<c>Offset</c>/<c>Page</c> are
    /// accepted because the caller consumes them instead of folding them: the metadata single-query
    /// many-to-many route renders the ordering as its eager ordering metadata and applies the page to the
    /// stitched surviving occurrences. Every other unsupported shape is still reported. The public
    /// <c>JoinInto</c> route keeps the default and rejects them.
    /// </param>
    /// <returns>The caller predicate, AND-composed with the child's own <c>Where</c> when it has one.</returns>
    /// <exception cref="NotSupportedException">The child query carries an unsupported shape.</exception>
    internal static Expression<Func<TEntity, TChild, bool>> FoldJoinIntoChildPredicate<TChild>(
        EntityBuilder<TChild> child,
        Expression<Func<TEntity, TChild, bool>> predicate,
        bool allowOrderingAndPaging = false)
    {
        var unsupported = allowOrderingAndPaging
            ? child.UnsupportedPerParentPagingChildShapes()
            : child.UnsupportedJoinIntoChildShapes();
        if (unsupported.Count > 0)
            throw new NotSupportedException(
                $"JoinInto cannot fold the child query's {string.Join(", ", unsupported)} into the join predicate: " +
                "only the child's own Where is supported. Remove the unsupported modifier before calling JoinInto.");

        if (child.Condition is not { } condition)
            return predicate;

        var body = Expression.AndAlso(
            predicate.Body,
            JoinIntoSpecHelpers.ReplaceParameter(condition.Body, condition.Parameters[0], predicate.Parameters[1]));

        return Expression.Lambda<Func<TEntity, TChild, bool>>(body, predicate.Parameters);
    }
    /// <summary>
    /// Finds the declared relationship whose navigation is <paramref name="collection"/> on the parent,
    /// rejecting the unsupported cardinalities/keys and an undeclared relationship. A relationship
    /// configured locally through <paramref name="options"/> fully replaces the metadata lookup.
    /// </summary>
    private IRelationshipMetadata ResolveJoinIntoRelationship<TChild>(
        Expression<Func<TEntity, ICollection<TChild>>> collection,
        JoinOptions options)
    {
        var property = JoinIntoSpecHelpers.TryResolveCollectionProperty(collection)
            ?? throw new NotSupportedException(
                "JoinInto requires the collection selector to be a property access so the declared relationship can be resolved.");

        if (options.Relationship is { } local)
            return ValidateLocalCollectionRelationship<TChild>(local, property);

        var metadata = DataContextExtensions.ResolveMetadata<TEntity>(RequireContext, null);
        foreach (var relationship in metadata.Relationships)
        {
            if (relationship.Navigation is null || !relationship.Navigation.Equals(property))
                continue;

            // Many-to-many needs a junction descriptor; a model-only declaration without one (or a
            // locally configured relationship without a junction) is reported instead of silently
            // producing a direct join between the two principal sides.
            if (relationship.Kind is RelationshipKind.ManyToMany)
            {
                if (relationship.Junction is null)
                    throw new NotSupportedException(
                        $"The many-to-many relationship declared on '{typeof(TEntity).Name}.{property.Name}' has no junction metadata; " +
                        "declare it with HasManyThrough, or pass a local ManyToMany configuration through the JoinInto options.");

                if (relationship.RelatedType != typeof(TChild))
                    throw new NotSupportedException(
                        $"The relationship declared on '{typeof(TEntity).Name}.{property.Name}' points to '{relationship.RelatedType.Name}', not '{typeof(TChild).Name}'.");

                // A junction may carry more foreign-key columns than the relationship key references
                // (extra columns are not part of the join), but it must cover every key component or the
                // composite join cannot be built.
                if (relationship.Junction is { } junction &&
                    (junction.JunctionParentForeignKey.Count < relationship.PrincipalKey.Count ||
                     junction.JunctionChildForeignKey.Count < relationship.ForeignKey.Count))
                    throw new NotSupportedException(
                        $"The many-to-many relationship declared on '{typeof(TEntity).Name}.{property.Name}' has a junction whose foreign keys do not cover every composite key component.");

                return relationship;
            }

            // OneToOne is lowered by the reference-navigation overload; the collection overload only
            // accepts a collection navigation (OneToMany).
            if (relationship.Kind is not RelationshipKind.OneToMany)
                throw new NotSupportedException(
                    $"JoinInto on the collection '{typeof(TEntity).Name}.{property.Name}' expects a OneToMany relationship, " +
                    $"but the declared kind is {relationship.Kind}; use the reference-navigation JoinInto overload for a one-to-one navigation.");

            if (relationship.RelatedType != typeof(TChild))
                throw new NotSupportedException(
                    $"The relationship declared on '{typeof(TEntity).Name}.{property.Name}' points to '{relationship.RelatedType.Name}', not '{typeof(TChild).Name}'.");

            return relationship;
        }

        throw new NotSupportedException(
            $"JoinInto on '{typeof(TEntity).Name}.{property.Name}' requires an explicitly declared relationship; " +
            "declare it with HasMany/HasOne/HasManyThrough (or [Relationship]) or use the explicit-key JoinInto overload.");
    }

    /// <summary>Validates a locally configured relationship used by a collection <c>JoinInto</c>.</summary>
    private static IRelationshipMetadata ValidateLocalCollectionRelationship<TChild>(IRelationshipMetadata relationship, PropertyInfo property)
    {
        if (relationship.DeclaringType != typeof(TEntity))
            throw new NotSupportedException(
                $"The local relationship configured for '{typeof(TEntity).Name}.{property.Name}' declares '{relationship.DeclaringType.Name}' as the parent, not '{typeof(TEntity).Name}'.");

        if (relationship.Kind is not (RelationshipKind.OneToMany or RelationshipKind.ManyToMany))
            throw new NotSupportedException(
                $"The local relationship configured for the collection '{typeof(TEntity).Name}.{property.Name}' must be OneToMany or ManyToMany, " +
                $"but its kind is {relationship.Kind}; use the reference-navigation JoinInto overload for a one-to-one navigation.");

        if (relationship.Kind is RelationshipKind.ManyToMany && relationship.Junction is null)
            throw new NotSupportedException(
                $"The local many-to-many relationship configured for '{typeof(TEntity).Name}.{property.Name}' has no junction metadata.");

        if (relationship.RelatedType != typeof(TChild))
            throw new NotSupportedException(
                $"The local relationship configured for '{typeof(TEntity).Name}.{property.Name}' points to '{relationship.RelatedType.Name}', not '{typeof(TChild).Name}'.");

        // As in the declared-metadata path, a junction may carry extra foreign-key columns but must cover
        // every composite key component.
        if (relationship.Junction is { } junction &&
            (junction.JunctionParentForeignKey.Count < relationship.PrincipalKey.Count ||
             junction.JunctionChildForeignKey.Count < relationship.ForeignKey.Count))
            throw new NotSupportedException(
                $"The local many-to-many relationship configured for '{typeof(TEntity).Name}.{property.Name}' has a junction whose foreign keys do not cover every composite key component.");

        return relationship;
    }

    /// <summary>
    /// Finds the declared one-to-one relationship whose reference navigation is <paramref name="navigation"/>,
    /// rejecting another relationship kind, an undeclared relationship, a mismatched child type, a
    /// composite key and a read-only navigation. A relationship configured locally through
    /// <paramref name="options"/> fully replaces the metadata lookup.
    /// </summary>
    private IRelationshipMetadata ResolveJoinIntoReferenceRelationship<TChild>(Expression<Func<TEntity, TChild?>> navigation, JoinOptions options)
        where TChild : class
    {
        var property = JoinIntoSpecHelpers.TryResolveNavigationProperty(navigation)
            ?? throw new NotSupportedException(
                "JoinInto requires the navigation selector to be a property access so the declared relationship can be resolved.");

        if (options.Relationship is { } local)
        {
            if (local.DeclaringType != typeof(TEntity) || local.RelatedType != typeof(TChild))
                throw new NotSupportedException(
                    $"The local relationship configured for '{typeof(TEntity).Name}.{property.Name}' must relate '{typeof(TEntity).Name}' to '{typeof(TChild).Name}'.");

            if (local.Kind is not RelationshipKind.OneToOne)
                throw new NotSupportedException(
                    $"The local relationship configured for the reference navigation '{typeof(TEntity).Name}.{property.Name}' must be OneToOne, " +
                    $"but its kind is {local.Kind}; use the collection JoinInto overload for a collection navigation.");

            if (property.SetMethod is null)
                throw new NotSupportedException(
                    $"JoinInto cannot assign the one-to-one navigation '{typeof(TEntity).Name}.{property.Name}' because it has no setter.");

            return local;
        }

        var metadata = DataContextExtensions.ResolveMetadata<TEntity>(RequireContext, null);
        foreach (var relationship in metadata.Relationships)
        {
            if (relationship.Navigation is null || !relationship.Navigation.Equals(property))
                continue;

            if (relationship.Kind is not RelationshipKind.OneToOne)
                throw new NotSupportedException(
                    $"JoinInto with a reference navigation supports only a OneToOne relationship, but " +
                    $"'{typeof(TEntity).Name}.{property.Name}' declares {relationship.Kind}; use the collection JoinInto overload.");

            if (relationship.RelatedType != typeof(TChild))
                throw new NotSupportedException(
                    $"The relationship declared on '{typeof(TEntity).Name}.{property.Name}' points to '{relationship.RelatedType.Name}', not '{typeof(TChild).Name}'.");

            if (property.SetMethod is null)
                throw new NotSupportedException(
                    $"JoinInto cannot assign the one-to-one navigation '{typeof(TEntity).Name}.{property.Name}' because it has no setter.");

            return relationship;
        }

        throw new NotSupportedException(
            $"JoinInto on '{typeof(TEntity).Name}.{property.Name}' requires an explicitly declared one-to-one relationship; " +
            "declare it with HasOneToOne (or [Relationship]) or use the collection JoinInto overload.");
    }
    /// <summary>Rejects explicit key selectors whose selected property types do not agree, or that are not member accesses.</summary>
    private static void ValidateJoinIntoKeys<TChild, TKey>(
        Expression<Func<TEntity, TKey>> parentKey,
        Expression<Func<TChild, TKey>> childKey)
        where TKey : notnull
    {
        // A computed key has no stable plan identity, so two distinct selectors would share a cached
        // plan; reject it rather than fold both into the same key.
        JoinIntoSpecHelpers.RequireMemberName(parentKey);
        JoinIntoSpecHelpers.RequireMemberName(childKey);

        var parentType = JoinIntoSpecHelpers.TryResolveKeyType(parentKey);
        var childType = JoinIntoSpecHelpers.TryResolveKeyType(childKey);
        if (parentType is null || childType is null)
            return;

        var keyType = JoinIntoSpecHelpers.Unwrap(typeof(TKey));
        if (parentType != childType || parentType != keyType)
            throw new NotSupportedException(
                $"The JoinInto key selectors must select the same property type ({nameof(TKey)}): " +
                $"the parent key selects '{parentType.Name}' and the child key selects '{childType.Name}'.");
    }
    /// <summary>
    /// Returns a copy of this builder carrying the join declaration: the join is appended to the rendered
    /// join list and the spec is appended to the stitching metadata list. Copying keeps the source
    /// builder unchanged and lets a following <c>Where</c> keep the join.
    /// </summary>
    private EntityBuilder<TEntity> AddJoinInto(IJoinIntoSpec<TEntity> spec, params JoinExpression[] joins)
    {
        if (_joins is { } existing && existing.Exists(j => !j.IsJoinInto))
            throw new NotSupportedException(
                "JoinInto cannot be combined with other joins on the same builder; declare JoinInto on a plain entity source only.");

        if (joins.Length == 0)
            throw new ArgumentException("A JoinInto declaration must contribute at least one join.", nameof(joins));

        foreach (var join in joins)
        {
            join.IsJoinInto = true;
            join.JoinIntoIdentity = spec.Identity;
        }

        // A plain JoinInto child that made no selective filter decision leaves the scope null so it keeps
        // inheriting the parent's whole scope (including a parent IgnoreFilters()); one that disabled
        // specific filters carries its own scope so the selective disable reaches the child join. Only the
        // child edge takes the scope: the many-to-many link edge is a derived junction source with no
        // child filters of its own.
        var childJoin = joins[^1];
        childJoin.FilterScope = spec.ChildFilterScope.IsEmpty ? null : spec.ChildFilterScope;

        var b = Clone();
        b._joinIntos = _joinIntos is null ? [spec] : [.. _joinIntos, spec];
        b._joins = _joins is null ? [.. joins] : [.. _joins, .. joins];
        return b;
    }
    /// <summary>
    /// Rejects projecting a builder that carries a <c>JoinInto</c>. <c>Select</c> keeps the denormalized
    /// joins without stitching (repeating parents, never grouping children), and <c>As</c> would drop the
    /// stitching metadata altogether, so both silently produce the wrong shape; only the list terminals
    /// stitch and they are the supported way to materialize <c>JoinInto</c> collections.
    /// </summary>
    private void EnsureNoJoinIntos(string method)
    {
        if (_joinIntos is { Count: > 0 })
            throw new NotSupportedException(
                $"JoinInto cannot be combined with {method}; declare JoinInto on a plain entity source and materialize with ToList/ToListAsync.");
    }
    /// <summary>
    /// Rejects a projection or join over a builder that carries eager-load state, because that state
    /// cannot survive the composition: a <c>Select</c>/<c>As</c> command has no loader, and a
    /// <c>Join</c>/<c>Apply</c> produces a <c>JoinedEntityBuilder</c> that carries neither the load
    /// specifications nor the single-query mode, so the collections would silently stay empty.
    /// </summary>
    /// <param name="method">The composition method being rejected.</param>
    internal void EnsureNoEagerLoadState(string method)
    {
        if (_loadSpecs is { Count: > 0 })
            throw new NotSupportedException(
                $"LoadWith cannot be combined with {method}; materialize the eager-loaded query with " +
                "ToList/ToListAsync (or ToArray/ToArrayAsync) before applying the modifier.");

        if (_eagerLoadMode != EagerLoadMode.Default)
            throw new NotSupportedException(
                $"Single-query eager loading cannot be combined with {method}; choose " +
                "EagerLoadMode.SingleQuery only on the final eager-loaded query materialized with " +
                "ToList/ToListAsync.");
    }
    /// <summary>
    /// Names the child-query shapes that single-query eager loading cannot fold into the join predicate.
    /// Only the child's own <c>Where</c> is supported; every other shape (ordering, paging, distinct,
    /// grouping, joins, table modifiers, ...) is reported so the single-query path can reject it instead
    /// of silently dropping it. A derived (<c>As</c>) child source is reported too: its condition/filters
    /// live inside the subquery, so the join cannot fold them in.
    /// </summary>
    /// <returns>The unsupported shape names; empty when the child query carries only a <c>Where</c>.</returns>
    internal IReadOnlyList<string> UnsupportedSingleQueryChildShapes()
        => UnsupportedChildShapes(allowOrderingAndPaging: false);

    /// <summary>
    /// Names the child-query shapes a <c>JoinInto</c> declaration cannot fold into its join predicate.
    /// Reuses the single-query inventory and adds the shapes that inventory does not report but the join
    /// cannot carry either: a nested eager-load graph on the child (<c>LoadWith</c>) needs a projection
    /// the declaration does not build, and non-default array-element binding belongs to the ClickHouse
    /// array-join projection rather than to an <c>ON</c> predicate.
    /// <para>
    /// A derived (<c>As</c>) child source is supported when it carries nothing but its own <c>Where</c>:
    /// the subquery applies its own predicate itself and the declaration folds the derived builder's own
    /// <c>Where</c> exactly once, so no predicate is dropped. Every other modifier stays rejected, whether
    /// it is attached to the derived builder or carried inside the derived subquery.
    /// </para>
    /// </summary>
    /// <returns>The unsupported shape names; empty when the child query carries only a <c>Where</c>.</returns>
    internal IReadOnlyList<string> UnsupportedJoinIntoChildShapes()
    {
        var shapes = UnsupportedChildShapes(allowOrderingAndPaging: false, allowDerivedSource: true).ToList();
        if (_loadSpecs is { Count: > 0 })
            shapes.Add("LoadWith");
        if (_bindArrayJoinElement)
            shapes.Add("ArrayJoin element binding");

        // A derived source applies its own modifiers inside the subquery, so nothing there is folded
        // into the ON condition; such a modifier is still reported instead of being silently accepted.
        if (_query is { } derived)
            AddUnsupportedDerivedChildShapes(derived, shapes);
        else if (_from?.SubQuery is { } subQuery)
            AddUnsupportedDerivedChildShapes(subQuery, shapes);

        return shapes.Distinct().ToArray();
    }
    /// <summary>
    /// Collects the modifiers a derived (<c>As</c>) child subquery carries beyond its own <c>Where</c>.
    /// The subquery is the join source, so its modifiers are rendered inside the derived table rather than
    /// folded into the join predicate; the <c>JoinInto</c> contract accepts only the child's own
    /// <c>Where</c>, therefore anything else is reported with the same shape names as
    /// <see cref="UnsupportedChildShapes"/> and rejected. A nested derived source is walked recursively.
    /// </summary>
    /// <param name="source">The derived child subquery to inspect.</param>
    /// <param name="shapes">The shape list to append to.</param>
    private static void AddUnsupportedDerivedChildShapes(QueryCommand source, List<string> shapes)
    {
        if (source.Sorting is { Length: > 0 })
            shapes.Add("OrderBy");

        if (!source.Paging.IsEmpty)
            shapes.Add("Limit/Offset/Page");

        if (source.IsDistinct)
            shapes.Add("Distinct");

        if (source.GroupBy is not null)
            shapes.Add("GroupBy");

        if (source.Having is not null)
            shapes.Add("Having");

        if (source.DistinctOn is not null)
            shapes.Add("DistinctOn");

        if (source.LimitBy is not null)
            shapes.Add("LimitBy");

        if (source.Joins is { Length: > 0 })
            shapes.Add("Join");

        if (source.Final)
            shapes.Add("Final");

        if (source.PreWhere is not null)
            shapes.Add("PreWhere");

        if (source.ArrayJoinExpressions is { Count: > 0 })
            shapes.Add("ArrayJoin");

        if (source.TableSample is not null)
            shapes.Add("TableSample");

        if (source.SampleRatio is not null || source.SampleOffset != 0)
            shapes.Add("Sample");

        if (source.Temporal is not null)
            shapes.Add("ForSystemTime");

        if (source.RowLock is not null)
            shapes.Add("ForUpdate/ForShare");

        if (source.SourceLockClause is not null)
            shapes.Add("ForUpdate/ForShare OF");

        if (source.Windows is { Count: > 0 })
            shapes.Add("Window");

        if (source.Settings is { Count: > 0 })
            shapes.Add("Settings");

        if (source.Ctes is { Count: > 0 })
            shapes.Add("Cte");

        if (source.TableHints is { Count: > 0 })
            shapes.Add("TableHint");

        if (source.IndexHints is { Count: > 0 })
            shapes.Add("IndexHint");

        if (source.TablesInScopeHints is { Count: > 0 })
            shapes.Add("TablesInScopeHint");

        if (source.From?.SourceLock is not null)
            shapes.Add("ForUpdate/ForShare OF");

        if (source.From?.SubQuery is { } nested)
            AddUnsupportedDerivedChildShapes(nested, shapes);
    }

    /// <summary>
    /// Names the child-query shapes the single-query per-parent paging source cannot fold into its ranked
    /// derived table. Unlike <see cref="UnsupportedSingleQueryChildShapes"/>, the child's own ordering and
    /// paging are consumed by the <c>row_number()</c> window and its page bounds, so they are supported;
    /// every other unsupported shape is reported and rejected before SQL execution.
    /// </summary>
    /// <returns>The unsupported shape names; empty when only the child's own <c>Where</c>/<c>OrderBy</c>/paging are present.</returns>
    internal IReadOnlyList<string> UnsupportedPerParentPagingChildShapes()
        => UnsupportedChildShapes(allowOrderingAndPaging: true);

    /// <summary>
    /// Collects the child-query shape names the single-query fold cannot carry. Ordering and paging are
    /// reported only when <paramref name="allowOrderingAndPaging"/> is <see langword="false"/>; the
    /// per-parent paging source consumes them, so it allows them. A derived (<c>As</c>) source is reported
    /// unless <paramref name="allowDerivedSource"/> is set, because the single-query fold cannot read a
    /// subquery's condition — <c>JoinInto</c> opts in and inspects the subquery itself instead.
    /// </summary>
    /// <param name="allowOrderingAndPaging">Whether <c>OrderBy</c> and <c>Limit</c>/<c>Offset</c>/<c>Page</c> are supported.</param>
    /// <param name="allowDerivedSource">Whether a derived (<c>As</c>) child source is accepted by the caller.</param>
    /// <returns>The unsupported shape names.</returns>
    private IReadOnlyList<string> UnsupportedChildShapes(bool allowOrderingAndPaging, bool allowDerivedSource = false)
    {
        var shapes = new List<string>();
        if (!allowOrderingAndPaging && _sorting is { Count: > 0 })
            shapes.Add("OrderBy");

        if (!allowOrderingAndPaging && !Paging.IsEmpty)
            shapes.Add("Limit/Offset/Page");

        if (IsDistinct)
            shapes.Add("Distinct");

        if (_group is not null)
            shapes.Add("GroupBy");

        if (_having is not null)
            shapes.Add("Having");

        if (_distinctOn is not null)
            shapes.Add("DistinctOn");

        if (_limitBy is not null)
            shapes.Add("LimitBy");

        if (_joins is { Count: > 0 })
            shapes.Add("Join");

        if (IsFinal)
            shapes.Add("Final");

        if (_preWhere is not null)
            shapes.Add("PreWhere");

        if (_arrayJoins is { Count: > 0 })
            shapes.Add("ArrayJoin");

        if (_tablesample is not null)
            shapes.Add("TableSample");

        if (SampleRatio is not null || SampleOffset != 0)
            shapes.Add("Sample");

        if (_temporal is not null)
            shapes.Add("ForSystemTime");

        if (_rowLock is not null)
            shapes.Add("ForUpdate/ForShare");

        if (_sourceLock is not null
            || (_joins is { Count: > 0 } shapeJoins && shapeJoins.Exists(static j => j.From.SourceLock is not null)))
            shapes.Add("ForUpdate/ForShare OF");

        if (_windows is { Count: > 0 })
            shapes.Add("Window");

        if (_settings is { Count: > 0 })
            shapes.Add("Settings");

        if (Ctes is { Count: > 0 })
            shapes.Add("Cte");

        if (TableHints is { Count: > 0 })
            shapes.Add("TableHint");

        if (IndexHints is not null)
            shapes.Add("IndexHint");

        if (TablesInScopeHints is { Count: > 0 })
            shapes.Add("TablesInScopeHint");

        if (!allowDerivedSource && (_query is not null || _from?.SubQuery is not null))
            shapes.Add("derived (As) source");

        return shapes;
    }
    /// <summary>
    /// Whether this builder carries no SQL-affecting modifier at all, i.e. it is a plain entity source
    /// with no predicate, filter scope, join (including <c>JoinInto</c>) or eager-load state, grouping,
    /// ordering, paging, distinct/final/sample, provider clause (settings, prewhere, array join, window,
    /// limit-by, distinct-on, table sample, temporal, row/source lock), derived or overridden
    /// source, CTE, table/index/in-scope hint or identifier/keyword/tag/timeout override.
    /// <para>
    /// The context-owned immutable scalar fast path executes a warm plan directly from the invocation's
    /// terminal identity, so it must prove that nothing else can change the statement. This predicate is
    /// that proof: it mirrors <c>CopyTo</c>/<c>SelectCore</c>/<c>ApplyCommandOptions</c> field by field and
    /// is deliberately exact (a modifier that only normalizes to the same SQL still falls back). Any new
    /// SQL-affecting builder state must be added here; an unproved state means the ordinary path.
    /// </para>
    /// </summary>
    internal bool IsPlainScalarScope
        => _query is null
            && _condition is null
            && !HasComponents
            && _filterScope.IsEmpty
            && _group is null
            && _limitBy is null
            && _distinctOn is null
            && _tablesample is null
            && _temporal is null
            && _rowLock is null
            && _sourceLock is null
            && _preWhere is null
            && _arrayJoins is not { Count: > 0 }
            && ArrayJoinKind == NextORM.Core.ArrayJoinKind.Inner
            && _windows is not { Count: > 0 }
            && _sourceEntityType is null
            && !_bindArrayJoinElement
            && _settings is not { Count: > 0 }
            && _having is null
            && _sorting is not { Count: > 0 }
            && _loadSpecs is not { Count: > 0 }
            && _joinIntos is not { Count: > 0 }
            && _eagerLoadMode == NextORM.Core.EagerLoadMode.Default
            && _joins is not { Count: > 0 }
            && _table is null
            && _from is null
            && _subQueryHint is null
            && !HasSourceOverride
            && Paging.IsEmpty
            && !Paging.HasWithTies
            && !IsDistinct
            && GroupingType == NextORM.Core.GroupingType.None
            && GroupingSets is null
            && !GroupByWithTotals
            && !IsFinal
            && SampleRatio is null
            && SampleOffset == 0
            && TableHints is null
            && IndexHints is null
            && IndexHintKind == NextORM.Core.IndexHintKind.Use
            && TablesInScopeHints is null
            && QuoteIdentifiers is null
            && NamingConvention is null
            && KeywordCase is null
            && Tag is null
            && CommandTimeout is null
            && Ctes is null;

    internal bool HasComponents => _componentState is not null;

    /// <summary>
    /// Returns a copy of this builder without the <c>JoinInto</c> joins (and their stitching metadata),
    /// so the non-list terminals evaluate the parent only. The source builder is unchanged.
    /// </summary>
    internal EntityBuilder<TEntity> WithoutJoinIntos()
    {
        if (_joinIntos is not { Count: > 0 } || _joins is null)
            return this;

        var b = Clone();
        var kept = new List<JoinExpression>(_joins.Count);
        foreach (var join in _joins)
        {
            if (!join.IsJoinInto)
                kept.Add(join);
        }

        b._joins = kept.Count == 0 ? null : kept;
        b._joinIntos = null;
        return b;
    }
    /// <summary>
    /// Builds the parent-only command for the non-list terminals (excludes the <c>JoinInto</c> joins).
    /// Rejects an unsupported eager-load request (an explicit <see cref="EagerLoadMode.Correlated"/> or a
    /// per-parent top-N child) before any command is built, so the non-list terminals cannot silently drop
    /// it.
    /// </summary>
    internal QueryCommand<TEntity> ToParentCommand()
    {
        EntityBuilderEagerLoading.ValidateLoadWithForJoinInto(this);
        return WithoutJoinIntos().ToCommand();
    }
    /// <summary>
    /// Builds the parent-only command for the split list terminal. A per-parent top-N child is accepted
    /// (<paramref name="allowPerParentTopN"/>), because the split list loader applies it through the
    /// ranked child source; every other unsupported shape (an explicit <see cref="EagerLoadMode.Correlated"/>)
    /// is still rejected before any command is built.
    /// </summary>
    /// <param name="allowPerParentTopN">Whether a child <c>Limit</c>/<c>Offset</c>/<c>Page</c> is accepted.</param>
    /// <returns>The parent command.</returns>
    internal QueryCommand<TEntity> ToParentCommand(bool allowPerParentTopN)
    {
        EntityBuilderEagerLoading.ValidateLoadWithForJoinInto(this, allowPerParentTopN);
        return WithoutJoinIntos().ToCommand();
    }
    /// <summary>
    /// Builds a parent-only projection command for the aggregate terminals (excludes the <c>JoinInto</c>
    /// joins). Rejects an unsupported eager-load request before any command is built, mirroring
    /// <see cref="ToParentCommand()"/>.
    /// </summary>
    internal QueryCommand<TResult> SelectParent<TResult>(Expression<Func<TEntity, TResult>> exp)
    {
        EntityBuilderEagerLoading.ValidateLoadWithForJoinInto(this);
        return WithoutJoinIntos().SelectCore(exp);
    }
    /// <summary>
    /// Materializes the single-query stitching metadata for <see cref="EagerLoadMode.SingleQuery"/>: the existing
    /// <c>JoinInto</c> declarations (if any) followed by one explicit-key join per
    /// <see cref="LoadWith{TChild, TKey}"/> specification, together with the join clauses that render
    /// them. The child query's own <c>Where</c> condition is folded into each synthesized <c>ON</c>
    /// predicate by the eager-load specification, so it filters the children without dropping childless
    /// parents.
    /// </summary>
    /// <returns>The specs and joins in declaration order.</returns>
    internal (List<IJoinIntoSpec<TEntity>> Specs, List<JoinExpression> Joins) BuildSingleQueryJoins()
    {
        if (_joinIntos is not { Count: > 0 } && _joins is { } regular && regular.Exists(j => !j.IsJoinInto))
            throw new NotSupportedException(
                "SingleQuery eager loading cannot be combined with other joins on the same builder; declare LoadWith on a plain entity source only.");

        var specs = new List<IJoinIntoSpec<TEntity>>();
        var joins = new List<JoinExpression>();

        if (_joinIntos is { Count: > 0 })
        {
            specs.AddRange(_joinIntos);
            if (_joins is { } existingJoins)
            {
                // Pair each declaration with its own joins: a many-to-many declaration contributes a link
                // edge followed by a child edge, and only the child edge carries the child's selective
                // filter scope. Indexing by join position would hand a link edge the child scope and shift
                // every later declaration.
                var joinCursor = 0;
                for (var i = 0; i < _joinIntos.Count; i++)
                {
                    var spec = _joinIntos[i];
                    var linkEdges = spec.ItemTypes.Count - 1;

                    for (var j = 0; j < linkEdges && joinCursor < existingJoins.Count; j++)
                        joins.Add(existingJoins[joinCursor++]);

                    if (joinCursor < existingJoins.Count)
                    {
                        // The child's own selective filter scope, independent of the parent's scope. An
                        // empty child scope is normalized to null: null and empty both mean "inherit", so
                        // the join then carries the command's whole scope (including a parent
                        // IgnoreFilters()) instead of an explicit empty scope that would read as a
                        // selective decision.
                        var childScope = spec.ChildFilterScope;
                        joins.Add(WithChildFilterScope(existingJoins[joinCursor++], childScope.IsEmpty ? null : childScope));
                    }
                }

                for (; joinCursor < existingJoins.Count; joinCursor++)
                    joins.Add(existingJoins[joinCursor]);
            }
        }

        if (_loadSpecs is { Count: > 0 })
        {
            foreach (var load in _loadSpecs)
            {
                // A declaration whose child carries its own LoadWith graph is planned as a nested graph:
                // its plan contributes the declaration's join followed, recursively, by one join per
                // descendant, and a specification that exposes the flattened projection items so the
                // stitcher can assemble every level from the one result set. An unexpressible child shape
                // (or a nested per-parent page) fails closed here, before any SQL is built or executed.
                // The subtree's first join lands right after the items already laid out (Item1 is the
                // root entity); its direct parent is the root, so a repeated CLR type at depth resolves
                // to the correct projection slot.
                var plan = load.PlanSingleQuery(RequireContext, _filterScope, baseItemNumber: joins.Count + 2, parentItemNumber: 1);
                specs.Add(plan.Spec);
                joins.AddRange(plan.Joins);
            }
        }

        return (specs, joins);
    }

    /// <summary>
    /// Returns a copy of <paramref name="source"/> carrying the child side's own selective filter scope,
    /// leaving the stored join (used by the plain <c>JoinInto</c> path, which inherits the parent's scope)
    /// untouched.
    /// </summary>
    /// <param name="source">The stored join to copy.</param>
    /// <param name="childFilterScope">The child side's selective global-query-filter scope, or <see langword="null"/> to inherit.</param>
    /// <returns>A copy of the join with an explicit child filter scope.</returns>
    private static JoinExpression WithChildFilterScope(JoinExpression source, QueryFilterScope? childFilterScope)
        => new(source.JoinCondition, source.JoinType)
        {
            From = source.From,
            EntityType = source.EntityType,
            Strictness = source.Strictness,
            IsGlobal = source.IsGlobal,
            JoinHint = source.JoinHint,
            TableHints = source.TableHints,
            ApplySource = source.ApplySource,
            OriginalJoinCondition = source.OriginalJoinCondition,
            IsJoinInto = source.IsJoinInto,
            JoinIntoIdentity = source.JoinIntoIdentity,
            JoinIntoLinkKeyColumns = source.JoinIntoLinkKeyColumns,
            SuppressCartesianWarning = source.SuppressCartesianWarning,
            FilterScope = childFilterScope,
        };

    /// <summary>
    /// Builds the single denormalized command the list terminals execute: one row per
    /// <c>(parent, child…)</c> pair, materialized through the entity-projection capability. When the
    /// builder pages parents on a SQL provider the parent subquery carries the limit/offset so the join
    /// wraps around it; the in-memory provider pages the deduplicated parents instead.
    /// </summary>
    internal QueryCommand CreateJoinIntoPairCommand()
    {
        var cmd = CreatePairCommand(_joinIntos!, _joins);
        // JoinInto is the fixed Single operation: it never inherits the context default, so a Correlated
        // or Auto context default cannot convert it into another execution model. The join identity is
        // already part of the join plan key, so no separate eager shape is needed here.
        cmd.EagerLoadMode = EagerLoadMode.SingleQuery;
        cmd.EagerLoadShape = BuildEagerLoadShape();
        return cmd;
    }

    /// <summary>
    /// Builds the single denormalized command for the given stitching specifications and joins. Shared by
    /// the <c>JoinInto</c> terminals (which pass the builder's stored declarations) and the single-query
    /// <c>LoadWith</c> terminals (which synthesize an explicit-key join per load specification).
    /// </summary>
    /// <param name="specs">The stitching specifications, in declaration order.</param>
    /// <param name="joins">The join clauses that render the specifications, or <c>null</c> when there are none.</param>
    /// <returns>The command producing one row per <c>(parent, child…)</c> pair.</returns>
    internal QueryCommand CreatePairCommand(IReadOnlyList<IJoinIntoSpec<TEntity>> specs, List<JoinExpression>? joins)
    {
        var isSql = RequireContext.NeedMapping;

        var itemTypesByDeclaration = new IReadOnlyList<Type>[specs.Count];
        for (var i = 0; i < specs.Count; i++)
        {
            // A many-to-many declaration projects a different link item per path: the synthetic link the
            // derived row_number() source produces on SQL, or the junction entity the in-memory engine
            // joins directly.
            itemTypesByDeclaration[i] = specs[i] is IJoinIntoManyToManySpec manyToMany
                ? manyToMany.GetItemTypes(isSql)
                : specs[i].ItemTypes;

            // Re-publish the synthetic link mapping (and the junction it is derived from) before
            // preparation so a DataContextCache.Clear() between declaration and execution cannot leave
            // the derived junction link unregistered. SQL-only: the in-memory path reads the junction
            // entity and never touches the link type.
            if (isSql && specs[i] is IJoinIntoManyToManySpec manyToManySpec)
            {
                JunctionLinkSourceFactory.EnsureRegistered(specs[i].ItemTypes[0]);
                JunctionLinkSourceFactory.EnsureJunctionRegistered(manyToManySpec.JunctionEntityType);
            }
        }

        var projectionType = JoinIntoProjectionFactory.Create(typeof(TEntity), itemTypesByDeclaration);

        var sourceType = isSql ? _sourceEntityType ?? typeof(TEntity) : projectionType;
        LambdaExpression? condition = _condition;
        var sorting = AppendEmbeddedChildOrdering(_sorting?.ToArray(), isSql ? joins : null);
        LambdaExpression? group = _group;
        LambdaExpression? having = _having;
        FromExpression? from = null;

        // The in-memory provider executes joins through its projection engine, so its command source
        // type is the projection; a parent-typed WHERE/ORDER BY/GROUP BY/HAVING must be re-rooted onto
        // the parent item. The SQL provider keeps the parent source type and expands the projection
        // from metadata instead.
        if (!isSql)
        {
            var projectionParameter = Expression.Parameter(projectionType, "p");
            var parentItem = Expression.Property(
                projectionParameter,
                JoinIntoStitcher.ResolveItemPropertyNumber(projectionType, 1)
                    ?? throw new InvalidOperationException("The denormalized projection type has no 'Item1' property."));

            if (condition is not null)
            {
                var body = new ReplaceTargetParameterVisitor(condition.Parameters[0], parentItem).Visit(condition.Body);
                condition = CreateProjectionLambda(body, projectionParameter);
            }

            if (sorting is not null)
            {
                for (var i = 0; i < sorting.Length; i++)
                {
                    if (sorting[i].SortExpression is not LambdaExpression { Parameters.Count: 1 } sort)
                        continue;

                    var body = new ReplaceTargetParameterVisitor(sort.Parameters[0], parentItem).Visit(sort.Body);
                    sorting[i] = new Sorting(in sorting[i], CreateProjectionLambda(body, projectionParameter), null);
                }
            }

            if (group is not null)
            {
                var body = new ReplaceTargetParameterVisitor(group.Parameters[0], parentItem).Visit(group.Body);
                group = CreateProjectionLambda(body, projectionParameter);
            }

            if (having is not null)
            {
                var body = new ReplaceTargetParameterVisitor(having.Parameters[0], parentItem).Visit(having.Body);
                having = CreateProjectionLambda(body, projectionParameter);
            }
        }

        // Parent paging applies exactly once. On a SQL provider the join wraps around a paged parent
        // subquery; the in-memory provider pages the deduplicated parents in the stitcher. The pair
        // command itself must not carry the limit/offset, or the denormalized rows (not parents) page.
        if (isSql && !Paging.IsEmpty)
        {
            // Root paging wraps the parent in its own subquery; a paged eager child is handled by the
            // join (split loader or ranked single-query source), so it must not reject here.
            from = new FromExpression(ToParentCommand(allowPerParentTopN: true));
            condition = null;
        }

        var cmd = RequireContext.CreateCommand(projectionType, new QueryDefinition
        {
            SrcType = sourceType,
            // Set on both providers: the SQL path uses it to expand the projection's entity items, the
            // in-memory path uses it to resolve the parent entity behind the Projection<…> source so the
            // parent's global query filters still apply (QueryPreparer.InjectMainSourceFilters).
            ProjectionType = projectionType,
            Condition = condition,
            FilterScope = _filterScope,
            Joins = isSql ? joins?.ToArray() : BuildInMemoryJoinIntos(specs, joins),
            Paging = default,
            Sorting = sorting,
            Group = group,
            Having = having,
            Logger = Logger,
            IsDistinct = IsDistinct,
            Final = IsFinal,
            SampleRatio = SampleRatio,
            SampleOffset = SampleOffset,
            Settings = _settings,
            PreWhere = _preWhere,
            ArrayJoins = _arrayJoins,
            Windows = _windows,
            ArrayJoinKind = _arrayJoinKind,
            BindArrayJoinElement = _bindArrayJoinElement,
        });

        cmd.MappingVariant = _mappingVariant;
        cmd.From = from ?? ResolveSource();

        if (Ctes is not null)
            cmd.Ctes = Ctes;

        ApplyCommandOptions(cmd);

        // A query with two or more collection navigations renders the cartesian product of the parent
        // rows; warn once per preparation unless a declaration suppressed it. The count excludes
        // one-to-one references (IsCollection false), and this flag is command state, not plan-key state.
        var collectionCount = 0;
        for (var i = 0; i < specs.Count; i++)
        {
            if (specs[i].IsCollection)
                collectionCount++;
        }

        var suppressed = false;
        if (joins is not null)
        {
            for (var i = 0; i < joins.Count; i++)
            {
                if (joins[i].SuppressCartesianWarning)
                {
                    suppressed = true;
                    break;
                }
            }
        }

        cmd.PendingJoinIntoCartesianWarning = collectionCount >= 2 && !suppressed;

        // An outer JoinInto/LoadWith pair needs real SQL nulls on the unmatched side so the stitcher can
        // see an absent link/child; a provider whose outer join fills defaults (ClickHouse) injects its
        // query-local null-producing setting during preparation. Inner-only pairs are unaffected.
        if (isSql && joins is not null)
        {
            for (var i = 0; i < joins.Count; i++)
            {
                if (joins[i].JoinType is JoinType.Left or JoinType.Right or JoinType.Full)
                {
                    cmd.NeedsOuterJoinNullSettings = true;
                    break;
                }
            }
        }

        return cmd;
    }

    /// <summary>
    /// Creates the in-memory pair-command lambda over the projection parameter with the given
    /// <paramref name="body"/>. The inferring <c>Expression.Lambda(body, parameters)</c> overload is
    /// marked <c>RequiresDynamicCode</c>; the explicit-delegate-type overload is not, so the delegate
    /// type <c>Func&lt;projection, body&gt;</c> is closed here instead. Closing <c>Func&lt;,&gt;</c> stays a
    /// single runtime <c>MakeGenericType</c> because the projection type is constructed at runtime by
    /// <see cref="JoinIntoProjectionFactory.Create"/> and cannot be named statically.
    /// </summary>
    /// <param name="body">The re-rooted lambda body; its type is the delegate return type.</param>
    /// <param name="projectionParameter">The single projection parameter the lambda binds.</param>
    /// <returns>The lambda binding <paramref name="projectionParameter"/> to <paramref name="body"/>.</returns>
    private static LambdaExpression CreateProjectionLambda(Expression body, ParameterExpression projectionParameter)
    {
        var delegateType = typeof(Func<,>).MakeGenericType(projectionParameter.Type, body.Type);
        return Expression.Lambda(delegateType, body, projectionParameter);
    }

    /// <summary>
    /// Creates a two-parameter in-memory join-condition lambda over <paramref name="left"/> and
    /// <paramref name="right"/> with the given <paramref name="body"/>. The inferring
    /// <c>Expression.Lambda(body, parameters)</c> overload is marked <c>RequiresDynamicCode</c>; the
    /// explicit-delegate-type overload is not, so the delegate type <c>Func&lt;left, right, body&gt;</c> is
    /// closed here instead. The in-memory join engine casts the condition to
    /// <c>Expression&lt;Func&lt;TLeft, TRight, bool&gt;&gt;</c> before compiling it, so the closed delegate
    /// type must be exactly that <c>Func</c> over the condition's two parameter types.
    /// </summary>
    /// <param name="body">The join-condition body; its type is the delegate return type.</param>
    /// <param name="left">The left (accumulated projection) parameter the lambda binds.</param>
    /// <param name="right">The right (joined entity) parameter the lambda binds.</param>
    /// <returns>The lambda binding <paramref name="left"/> and <paramref name="right"/> to <paramref name="body"/>.</returns>
    internal static LambdaExpression CreateJoinConditionLambda(
        Expression body, ParameterExpression left, ParameterExpression right)
    {
        var delegateType = typeof(Func<,,>).MakeGenericType(left.Type, right.Type, body.Type);
        return Expression.Lambda(delegateType, body, left, right);
    }

    /// <summary>
    /// Appends each embedded per-parent paging child join's own ordered keys to the pair command's
    /// parent ordering, so the stitched children of every parent keep the child query's <c>ORDER BY</c>.
    /// The embedded ranked derived source cannot carry a statement-level <c>ORDER BY</c> (a nested
    /// derived table rejects it on SQL Server), so the order moves to the denormalized pair statement
    /// where each key is resolved against that join's own outer alias. Existing parent keys keep their
    /// precedence; each paged navigation contributes its own keys, so multiple navigations are
    /// independent. Returns the parent ordering unchanged when the command has no embedded paging child.
    /// </summary>
    /// <param name="parentSorting">The parent builder's own ordering, or <c>null</c>.</param>
    /// <param name="joins">The pair command's joins, or <c>null</c> when it has none.</param>
    /// <returns>The combined ordering, or <paramref name="parentSorting"/> when no child contributes.</returns>
    private static Sorting[]? AppendEmbeddedChildOrdering(Sorting[]? parentSorting, List<JoinExpression>? joins)
    {
        if (joins is not { Count: > 0 })
            return parentSorting;

        List<Sorting>? combined = null;
        for (var i = 0; i < joins.Count; i++)
        {
            if (joins[i].EagerPerParentOrdering is not { Length: > 0 } childOrdering)
                continue;

            combined ??= parentSorting is null ? [] : [.. parentSorting];
            for (var s = 0; s < childOrdering.Length; s++)
            {
                if (childOrdering[s].SortExpression is { } key)
                    combined.Add(new Sorting(in childOrdering[s], key, null));
            }
        }

        return combined?.ToArray() ?? parentSorting;
    }

    /// <summary>
    /// Rewrites the <c>JoinInto</c> join conditions for the in-memory provider. Its join engine threads
    /// an accumulated projection through the joins, so the second and later conditions must read the
    /// parent through <c>Item1</c> of that projection rather than through the bare parent parameter. A
    /// many-to-many declaration is rebuilt entirely: its stored link edge joins the derived
    /// <c>row_number()</c> source (SQL-only), so in memory the junction entity is joined directly and the
    /// junction instance is the link item, whose projection slot the child edge reads.
    /// </summary>
    /// <param name="specs">The stitching specifications, in declaration order.</param>
    /// <param name="source">The stored SQL joins, in declaration order, or <c>null</c> when there are none.</param>
    /// <returns>The joins the in-memory engine executes, or <c>null</c> when there are none.</returns>
    // In-memory-only join-into builder: relational providers always take the SQL path, and the
    // integration suite may not construct an InMemoryDataContext (unit-only by policy).
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    private JoinExpression[]? BuildInMemoryJoinIntos(IReadOnlyList<IJoinIntoSpec<TEntity>> specs, List<JoinExpression>? source)
    {
        if (source is null)
            return null;

        // By contract every preceding join is a JoinInto: mixing regular joins with JoinIntos is
        // rejected at declaration time (see AddJoinInto/AddSemiAntiJoin/CreateJoined). The in-memory
        // join engine threads an accumulated Projection<TEntity, …> through every join, and each
        // declaration's joins append their items in turn.
        var joins = new List<JoinExpression>(source.Count);
        var precedingTypes = new List<Type>(source.Count);
        var cursor = 0;

        for (var i = 0; i < specs.Count && cursor < source.Count; i++)
        {
            var spec = specs[i];

            if (spec is IJoinIntoManyToManySpec manyToMany)
            {
                if (cursor + 1 >= source.Count)
                    throw new InvalidOperationException(
                        "A many-to-many JoinInto declaration requires a link join followed by a child join.");

                joins.Add(BuildInMemoryManyToManyLinkJoin(manyToMany, source[cursor++], precedingTypes));
                precedingTypes.Add(manyToMany.JunctionEntityType);

                joins.Add(BuildInMemoryManyToManyChildJoin(spec, manyToMany, source[cursor++], precedingTypes));
                precedingTypes.Add(spec.ChildEntityType);
                continue;
            }

            // A nested single-query declaration contributes one join per node of its subtree (pre-order);
            // a flat declaration contributes exactly one. Each join after the first re-roots its parent
            // parameter onto the accumulated projection item that holds that parent type, so a level-2+
            // join reads its own parent (for example the already joined child) instead of always Item1.
            var joinCount = spec is IEagerSingleQueryStitch<TEntity> ? spec.ItemTypes.Count : 1;
            for (var j = 0; j < joinCount && cursor < source.Count; j++)
            {
                var join = source[cursor++];
                joins.Add(RewriteInMemoryJoinIntoJoin(join, precedingTypes, hasPreceding: joins.Count > 0));
                precedingTypes.Add(JoinSecondType(join));
            }
        }

        // Defensive: the declaration and join lists are paired by construction, but any unpaired trailing
        // join is kept rather than silently dropped.
        while (cursor < source.Count)
            joins.Add(source[cursor++]);

        return joins.ToArray();
    }

    /// <summary>
    /// Builds the in-memory parent-to-junction edge of a many-to-many declaration: the junction entity is
    /// joined directly (there is no derived <c>row_number()</c> source in memory), so the link item is
    /// the junction instance. The condition is <c>(p, j) =&gt; p.principalKey == j.parentForeignKey</c> and
    /// is re-rooted onto the accumulated projection for any declaration after the first.
    /// </summary>
    // In-memory-only many-to-many link join (see BuildInMemoryJoinIntos).
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    private JoinExpression BuildInMemoryManyToManyLinkJoin(
        IJoinIntoManyToManySpec spec, JoinExpression stored, List<Type> precedingTypes)
    {
        var parentParameter = Expression.Parameter(typeof(TEntity), "p");
        var junctionParameter = Expression.Parameter(spec.JunctionEntityType, "j");
        var equality = BuildPairedKeyEquality(
            parentParameter,
            spec.ParentPrincipalKeys,
            junctionParameter,
            spec.JunctionParentForeignKeys);
        LambdaExpression condition = CreateJoinConditionLambda(equality, parentParameter, junctionParameter);

        if (precedingTypes.Count > 0)
        {
            var leftType = JoinIntoProjectionFactory.Create(
                typeof(TEntity),
                precedingTypes.Select(static type => (IReadOnlyList<Type>)new[] { type }).ToArray());
            condition = ReRootJoinConditionAt(condition, Expression.Parameter(leftType, "l"), 1);
        }

        return new JoinExpression(condition, stored.JoinType)
        {
            From = new FromExpression(spec.JunctionEntityType),
            EntityType = spec.JunctionEntityType,
            Strictness = stored.Strictness,
            IsGlobal = stored.IsGlobal,
            JoinHint = stored.JoinHint,
            TableHints = stored.TableHints,
            OriginalJoinCondition = condition,
            IsJoinInto = true,
            JoinIntoIdentity = stored.JoinIntoIdentity,
            SuppressCartesianWarning = stored.SuppressCartesianWarning,
        };
    }

    /// <summary>
    /// Builds the in-memory junction-to-child edge of a many-to-many declaration: the condition is
    /// <c>(l, c) =&gt; c.childKey == l.ItemN.childForeignKey &amp;&amp; &lt;user predicate over Item1 and c&gt;</c>,
    /// where <c>ItemN</c> is the junction slot the link edge just appended. Unlike a direct declaration
    /// the left parameter is the accumulated projection, so the condition is <b>not</b> re-rooted again.
    /// </summary>
    // In-memory-only many-to-many child join (see BuildInMemoryJoinIntos).
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    private JoinExpression BuildInMemoryManyToManyChildJoin(
        IJoinIntoSpec<TEntity> spec, IJoinIntoManyToManySpec manyToMany, JoinExpression stored, List<Type> precedingTypes)
    {
        // The link edge appended the junction as the last item; its 1-based Item slot is parent + the
        // accumulated items, the junction being the last of them.
        var leftType = JoinIntoProjectionFactory.Create(
            typeof(TEntity),
            precedingTypes.Select(static type => (IReadOnlyList<Type>)new[] { type }).ToArray());

        var predicate = spec.Predicate;
        var leftParameter = Expression.Parameter(leftType, "l");
        var childParameter = predicate.Parameters[1];
        // The link edge is an outer join, so a parent without a junction row reaches this edge as a
        // projection whose junction item is null. The junction accessor must be guarded before it is
        // dereferenced, exactly as SQL's NULL-propagating ON predicate would be (a null junction matches
        // no child, it does not throw).
        var junctionItem = Expression.Property(
            leftParameter,
            JoinIntoStitcher.ResolveItemPropertyNumber(leftType, precedingTypes.Count + 1)
                ?? throw new InvalidOperationException(
                    $"The denormalized projection type has no 'Item{precedingTypes.Count + 1}' property."));
        var equality = BuildPairedKeyEquality(
            childParameter,
            manyToMany.ChildKeys,
            junctionItem,
            manyToMany.JunctionChildForeignKeys);
        var predicateBody = JoinIntoSpecHelpers.ReplaceParameter(
            predicate.Body,
            predicate.Parameters[0],
            Expression.Property(
                leftParameter,
                JoinIntoStitcher.ResolveItemPropertyNumber(leftType, 1)
                    ?? throw new InvalidOperationException("The denormalized projection type has no 'Item1' property.")));
        var body = Expression.AndAlso(equality, predicateBody);
        if (!manyToMany.JunctionEntityType.IsValueType)
        {
            var junctionGuard = Expression.NotEqual(
                junctionItem, Expression.Constant(null, manyToMany.JunctionEntityType));
            body = Expression.AndAlso(junctionGuard, body);
        }

        var condition = CreateJoinConditionLambda(body, leftParameter, childParameter);

        return new JoinExpression(condition, stored.JoinType)
        {
            From = stored.From,
            EntityType = stored.EntityType,
            Strictness = stored.Strictness,
            IsGlobal = stored.IsGlobal,
            JoinHint = stored.JoinHint,
            TableHints = stored.TableHints,
            OriginalJoinCondition = condition,
            IsJoinInto = true,
            JoinIntoIdentity = stored.JoinIntoIdentity,
            SuppressCartesianWarning = stored.SuppressCartesianWarning,
            FilterScope = stored.FilterScope,
        };
    }

    /// <summary>
    /// Rewrites one stored <c>JoinInto</c> join for the in-memory provider. The first join of the
    /// accumulated chain already starts from the bare parent (arity 1); every later join's parent
    /// parameter must read through the projection item that holds that parent type. A nested single-query
    /// graph makes the parent a previously joined child (not just the root), so the item is resolved by
    /// the condition's left-parameter type rather than hard-coded to <c>Item1</c>.
    /// </summary>
    /// <param name="join">The stored join.</param>
    /// <param name="precedingTypes">The entity types already appended to the accumulated projection.</param>
    /// <param name="hasPreceding">Whether the accumulated projection already carries at least one item.</param>
    /// <returns>The join the in-memory engine executes.</returns>
    // In-memory-only join-into rewrite (see BuildInMemoryJoinIntos).
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    private JoinExpression RewriteInMemoryJoinIntoJoin(JoinExpression join, List<Type> precedingTypes, bool hasPreceding)
    {
        if (!hasPreceding || !join.IsJoinInto || join.JoinCondition is not { Parameters.Count: 2 } condition)
            return join;

        var leftType = JoinIntoProjectionFactory.Create(
            typeof(TEntity),
            precedingTypes.Select(static type => (IReadOnlyList<Type>)new[] { type }).ToArray());
        var leftParameter = Expression.Parameter(leftType, "l");
        // A nested single-query join carries the absolute projection item of its direct parent, set where
        // the declaration tree was known: a repeated CLR type at several depths must not resolve to the
        // most recent same-typed sibling (which can be a deeper node, or absent). A plain JoinInto leaves
        // the sentinel 0 and keeps the structural type resolution.
        var itemNumber = join.EagerParentItemNumber > 0
            ? join.EagerParentItemNumber
            : ResolveJoinLeftItemNumber(condition.Parameters[0].Type, precedingTypes);

        var rewritten = ReRootJoinConditionAt(condition, leftParameter, itemNumber);
        // Re-root the original condition too: the preparer injects the joined entity's global filters from
        // this field and installs the result as the join condition, so a bare-parent original would
        // overwrite the re-rooted condition below with the wrong parameter.
        var original = join.OriginalJoinCondition is { Parameters.Count: 2 } originalCondition
            ? ReRootJoinConditionAt(originalCondition, leftParameter, itemNumber)
            : join.OriginalJoinCondition;

        return new JoinExpression(rewritten, join.JoinType)
        {
            From = join.From,
            EntityType = join.EntityType,
            Strictness = join.Strictness,
            IsGlobal = join.IsGlobal,
            JoinHint = join.JoinHint,
            TableHints = join.TableHints,
            OriginalJoinCondition = original,
            IsJoinInto = true,
            JoinIntoIdentity = join.JoinIntoIdentity,
            SuppressCartesianWarning = join.SuppressCartesianWarning,
            // Preserve the child's own filter scope; dropping it would make the 2nd+ spec inherit the
            // parent's IgnoreFilters() and silently apply the wrong child filters.
            FilterScope = join.FilterScope,
        };
    }

    /// <summary>
    /// Resolves the 1-based accumulated-projection item that holds <paramref name="leftParamType"/>:
    /// <c>Item1</c> is the root entity type and <c>precedingTypes[k]</c> is <c>Item(k+2)</c>. The most
    /// recent match wins, so a repeated child type resolves to the just-joined occurrence rather than an
    /// earlier sibling. Falls back to <c>Item1</c> when the line is not on the projection (a flat
    /// declaration's root parent, which is always <c>Item1</c>).
    /// </summary>
    private static int ResolveJoinLeftItemNumber(Type leftParamType, List<Type> precedingTypes)
    {
        for (var i = precedingTypes.Count - 1; i >= 0; i--)
        {
            if (precedingTypes[i] == leftParamType)
                return i + 2;
        }

        return 1;
    }

    /// <summary>
    /// Builds the conjunction that equates a left-side key's components with a right-side key's
    /// components, so a composite junction key joins on <b>every</b> component instead of only the first.
    /// The left (parent/child) key list drives the arity: a junction may carry additional foreign-key
    /// columns the relationship key does not reference, and those are not part of the join. Each pair is
    /// built with the provider-aware equality so an unsupported key type still fails closed.
    /// </summary>
    /// <param name="left">The left entity or projection-item expression.</param>
    /// <param name="leftProperties">The left key members, in component order.</param>
    /// <param name="right">The right (junction) expression.</param>
    /// <param name="rightProperties">The right key members, in component order.</param>
    /// <returns>The combined equality predicate.</returns>
    private static Expression BuildPairedKeyEquality(
        Expression left,
        IReadOnlyList<PropertyInfo> leftProperties,
        Expression right,
        IReadOnlyList<PropertyInfo> rightProperties)
    {
        Expression? result = null;
        for (var i = 0; i < leftProperties.Count; i++)
        {
            var equality = JoinIntoSpecHelpers.BuildKeyEquality(
                Expression.Property(left, leftProperties[i]),
                Expression.Property(right, rightProperties[i]),
                leftProperties[i].PropertyType,
                "JoinInto");
            result = result is null ? equality : Expression.AndAlso(result, equality);
        }

        return result ?? throw new InvalidOperationException("A junction relationship key must have at least one component.");
    }

    /// <summary>
    /// Re-roots a two-parameter join condition onto the projection the in-memory join engine has
    /// accumulated so far: the left-hand (parent) parameter reads through <c>Item{itemNumber}</c>, exactly
    /// like the rewritten <see cref="JoinExpression.JoinCondition"/>. Applied to the original condition as
    /// well, because the preparer injects the joined entity's global filters from that field and installs
    /// the result as the condition — a bare-parent original would silently overwrite the re-rooted one.
    /// </summary>
    private static LambdaExpression ReRootJoinConditionAt(LambdaExpression condition, ParameterExpression leftParameter, int itemNumber)
    {
        var itemProperty = JoinIntoStitcher.ResolveItemPropertyNumber(leftParameter.Type, itemNumber)
            ?? throw new InvalidOperationException($"The join's left projection has no 'Item{itemNumber}' property.");
        var itemExpression = Expression.Property(leftParameter, itemProperty);
        var body = new ReplaceTargetParameterVisitor(condition.Parameters[0], itemExpression).Visit(condition.Body);

        // A level-2+ nested join reads its parent from an earlier LEFT JOIN item, which is null when that
        // outer join matched no row. SQL's null-propagating ON yields "no match"; in memory the parent
        // accessor must be guarded so a childless intermediate does not dereference null (a null parent
        // matches no child, it does not throw).
        if (itemNumber > 1 && !itemExpression.Type.IsValueType)
        {
            var guard = Expression.NotEqual(itemExpression, Expression.Constant(null, itemExpression.Type));
            body = Expression.AndAlso(guard, body);
        }

        return CreateJoinConditionLambda(body, leftParameter, condition.Parameters[1]);
    }

    /// <summary>
    /// The type the in-memory engine appends to the accumulated projection for <paramref name="join"/>:
    /// the joined entity from the condition's second parameter, or <see cref="JoinExpression.EntityType"/>
    /// for a conditionless join.
    /// </summary>
    private static Type JoinSecondType(JoinExpression join)
        => join.JoinCondition is { Parameters.Count: 2 } condition
            ? condition.Parameters[1].Type
            : join.EntityType ?? typeof(object);
    /// <summary>
    /// Adds <c>SELECT DISTINCT</c>, removing duplicate result rows. Cannot be combined with
    /// <c>DistinctOn</c>.
    /// </summary>
    /// <returns>A builder with the DISTINCT modifier.</returns>
    public EntityBuilder<TEntity> Distinct()
    {
        if (_distinctOn is not null)
            throw new InvalidOperationException("DISTINCT cannot be combined with DISTINCT ON.");

        var b = Clone();
        b.IsDistinct = true;
        return b;
    }
    /// <summary>
    /// Declares a named window <c>w AS (PARTITION BY ... ORDER BY ... frame)</c> on this query. Window
    /// functions reference it with <c>Over("w")</c>; every declared window renders in a single
    /// <c>WINDOW</c> clause after <c>GROUP BY</c>/<c>HAVING</c>. Requires a dialect that supports named
    /// windows (see <see cref="ISqlDialect.SupportsNamedWindows"/>). Declare windows after any join, on
    /// the final builder.
    /// </summary>
    /// <param name="name">The window name (a simple SQL identifier).</param>
    /// <param name="partitionBy">Optional <c>PARTITION BY</c> key expressions.</param>
    /// <param name="orderBy">Optional <c>ORDER BY</c> keys, built with <c>Asc(...)</c> or <c>Desc(...)</c> (each also has a <see cref="SortComparison"/> overload).</param>
    /// <param name="frame">Optional frame.</param>
    public EntityBuilder<TEntity> Window(
        string name,
        Expression<Func<TEntity, object?>>[]? partitionBy = null,
        NamedWindowOrderKey[]? orderBy = null,
        WindowFrame? frame = null)
    {
        if (!WindowSql.IsValidWindowName(name))
            throw new ArgumentException("A window name must be a non-empty SQL identifier.", nameof(name));

        if (_windows is not null)
        {
            for (var i = 0; i < _windows.Count; i++)
            {
                if (string.Equals(_windows[i].Name, name, StringComparison.Ordinal))
                    throw new InvalidOperationException($"A window named '{name}' is already declared on this query.");
            }
        }

        IReadOnlyList<LambdaExpression> partitions = partitionBy ?? [];
        IReadOnlyList<NamedWindowOrderKey> keys = orderBy ?? [];

        var b = Clone();
        var window = new WindowDefinition(name, partitions, keys, frame);
        // _windows is shared with the parent/siblings after a clone; detach before the first append so the
        // new window lands on this builder only.
        if (b._windows is null)
            b._windows = [window];
        else
            b._windows = [.. b._windows, window];

        return b;
    }

    /// <summary>Ascending <c>ORDER BY</c> key of a named window declared with <see cref="Window"/>.</summary>
    public NamedWindowOrderKey Asc(Expression<Func<TEntity, object?>> expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return new NamedWindowOrderKey(expression, OrderDirection.Asc);
    }

    /// <summary>Ascending <c>ORDER BY</c> key of a named window declared with <see cref="Window"/>, with an explicit string comparison.</summary>
    /// <param name="expression">The key expression.</param>
    /// <param name="comparison">The string comparison this key sorts by.</param>
    /// <returns>The window ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public NamedWindowOrderKey Asc(Expression<Func<TEntity, object?>> expression, SortComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return new NamedWindowOrderKey(expression, OrderDirection.Asc, comparison);
    }

    /// <summary>Descending <c>ORDER BY</c> key of a named window declared with <see cref="Window"/>.</summary>
    public NamedWindowOrderKey Desc(Expression<Func<TEntity, object?>> expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return new NamedWindowOrderKey(expression, OrderDirection.Desc);
    }

    /// <summary>Descending <c>ORDER BY</c> key of a named window declared with <see cref="Window"/>, with an explicit string comparison.</summary>
    /// <param name="expression">The key expression.</param>
    /// <param name="comparison">The string comparison this key sorts by.</param>
    /// <returns>The window ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public NamedWindowOrderKey Desc(Expression<Func<TEntity, object?>> expression, SortComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return new NamedWindowOrderKey(expression, OrderDirection.Desc, comparison);
    }
    /// <summary>
    /// Adds a <c>FOR SYSTEM_TIME</c> clause to the primary table, querying a system-versioned (temporal)
    /// table as of a point in time or over a range. Requires a dialect that supports it (see
    /// <see cref="ISqlDialect.SupportsTemporalTable"/>).
    /// </summary>
    /// <param name="clause">The temporal clause, built with the <see cref="TemporalClause"/> factory methods.</param>
    public EntityBuilder<TEntity> ForSystemTime(TemporalClause clause)
    {
        ArgumentNullException.ThrowIfNull(clause);

        var b = Clone();
        b._temporal = clause;

        return b;
    }

    /// <summary>
    /// Locks the selected rows exclusively until the transaction ends, blocking while a locked row is held
    /// by another transaction. Renders a trailing <c>FOR UPDATE</c> clause on dialects that support it, or a
    /// table hint on the primary source (<c>with (updlock)</c> on SQL Server). Requires a dialect that
    /// supports row locking (see <see cref="ISqlDialect.Lock"/>).
    /// </summary>
    public EntityBuilder<TEntity> ForUpdate() => WithRowLock(LockMode.Update, LockWaitMode.Wait);

    /// <summary>
    /// Locks the selected rows exclusively until the transaction ends, with the requested wait behaviour for
    /// rows already locked by another transaction. Renders a trailing <c>FOR UPDATE [NOWAIT | SKIP LOCKED]</c>
    /// clause on dialects that support it, or the matching table hint on the primary source
    /// (<c>with (updlock, nowait)</c>/<c>with (updlock, readpast)</c> on SQL Server). Requires a dialect that
    /// supports row locking (see <see cref="ISqlDialect.Lock"/>).
    /// </summary>
    /// <param name="wait">How to react to a row already locked by another transaction.</param>
    public EntityBuilder<TEntity> ForUpdate(LockWaitMode wait) => WithRowLock(LockMode.Update, wait);

    /// <summary>
    /// Locks the selected rows in shared mode until the transaction ends, blocking while a locked row is held
    /// by another transaction. Renders a trailing <c>FOR SHARE</c> clause on dialects that support it, or a
    /// table hint on the primary source (<c>with (holdlock)</c> on SQL Server). Requires a dialect that
    /// supports row locking (see <see cref="ISqlDialect.Lock"/>).
    /// </summary>
    public EntityBuilder<TEntity> ForShare() => WithRowLock(LockMode.Share, LockWaitMode.Wait);

    /// <summary>
    /// Locks the selected rows in shared mode until the transaction ends, with the requested wait behaviour
    /// for rows already locked by another transaction. Renders a trailing <c>FOR SHARE [NOWAIT | SKIP LOCKED]</c>
    /// clause on dialects that support it, or the matching table hint on the primary source
    /// (<c>with (holdlock, nowait)</c>/<c>with (holdlock, readpast)</c> on SQL Server). Requires a dialect that
    /// supports row locking (see <see cref="ISqlDialect.Lock"/>).
    /// </summary>
    /// <param name="wait">How to react to a row already locked by another transaction.</param>
    public EntityBuilder<TEntity> ForShare(LockWaitMode wait) => WithRowLock(LockMode.Share, wait);

    private EntityBuilder<TEntity> WithRowLock(LockMode mode, LockWaitMode wait)
    {
        var b = Clone();
        b._rowLock = new LockClause(mode, wait);
        return b;
    }
    /// <summary>Sets the maximum number of rows to return; zero means no limit.</summary>
    /// <param name="limit">The page size; must be non-negative.</param>
    /// <returns>A builder with the new limit.</returns>
    public EntityBuilder<TEntity> Limit(int limit)
    {
        var b = Clone();

        b.Paging.Limit = limit;
        b._hasExplicitLimit = true;

        return b;
    }
    /// <summary>Sets the number of leading rows to skip; zero starts from the first row.</summary>
    /// <param name="offset">The number of rows to skip; must be non-negative.</param>
    /// <returns>A builder with the new offset.</returns>
    public EntityBuilder<TEntity> Offset(int offset)
    {
        var b = Clone();

        b.Paging.Offset = offset;

        return b;
    }
    /// <summary>Sets both the page size and the start position in a single call.</summary>
    /// <param name="limit">The page size; must be non-negative.</param>
    /// <param name="offset">The number of leading rows to skip; must be non-negative.</param>
    /// <returns>A builder with the new limit and offset.</returns>
    public EntityBuilder<TEntity> Page(int limit, int offset)
    {
        var b = Clone();

        b.Paging.Limit = limit;
        b.Paging.Offset = offset;
        b._hasExplicitLimit = true;

        return b;
    }
    /// <summary>
    /// Marks the page request as <c>WITH TIES</c>: the result keeps every row tied with the last row of
    /// the page by the <c>ORDER BY</c>. Requires a positive page limit and a dialect that supports it
    /// (see <see cref="ISqlDialect.SupportsWithTies"/>). Cannot be combined with <see cref="Distinct"/>
    /// or <c>DistinctOn</c>: this combination is rejected during SQL generation with
    /// <see cref="BuildSqlCommandException"/>; validation is not performed by the <c>WithTies</c>
    /// fluent call itself.
    /// </summary>
    public EntityBuilder<TEntity> WithTies()
    {
        var b = Clone();
        b.Paging.HasWithTies = true;

        return b;
    }
    /// <summary>
    /// Attaches a query component to this builder. Components with the same slot replace the previous
    /// value in place; the builder is not mutated.
    /// </summary>
    /// <param name="component">The component to attach.</param>
    /// <returns>A new builder with the component attached.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="component"/> is <see langword="null"/>.</exception>
    public EntityBuilder<TEntity> WithComponent(IQueryComponent component)
    {
        ArgumentNullException.ThrowIfNull(component);

        var b = Clone();

        switch (_componentState)
        {
            case null:
                // 0 -> 1 stays allocation-free beyond the component itself.
                b._componentState = component;
                return b;

            case IQueryComponent single:
                // 1 -> 1 same-slot replacement and 1 -> 2 are both allocation-light: only the
                // two-element list allocates, and only when a second independent slot appears.
                b._componentState = single.Slot == component.Slot
                    ? component
                    : new List<IQueryComponent>(2) { single, component };
                return b;

            case List<IQueryComponent> list:
                // Clone shares the list instance, so the replacement/addition is written to a copy.
                var copy = new List<IQueryComponent>(list.Count + 1);
                var replaced = false;
                foreach (var existing in list)
                {
                    if (!replaced && existing.Slot == component.Slot)
                    {
                        copy.Add(component);
                        replaced = true;
                    }
                    else
                    {
                        copy.Add(existing);
                    }
                }

                if (!replaced)
                    copy.Add(component);

                b._componentState = copy;
                return b;

            default:
                b._componentState = component;
                return b;
        }
    }

    object ICloneable.Clone()
    {
        return CloneImp();
    }
    /// <summary>
    /// Returns a copy of this builder. Because the modifier methods already return copies, this is
    /// useful to fork a query without applying a modifier.
    /// </summary>
    /// <returns>A new builder with the same state.</returns>
    public EntityBuilder<TEntity> Clone()
    {
        return (EntityBuilder<TEntity>)CloneImp();
    }
    /// <summary>
    /// Copies this builder's state onto <paramref name="dst"/>; called by <see cref="CloneImp"/>.
    /// Protected so derived builders can extend the copy with their own state.
    /// </summary>
    /// <remarks>
    /// Collections that no writer ever mutates in place are shared with the copy rather than duplicated:
    /// <c>_loadSpecs</c> and <c>_joinIntos</c> are always replaced wholesale by <c>LoadWith</c>/<c>JoinInto</c>,
    /// and <c>_windows</c> is appended to only through <c>Window</c>, which detaches the shared list
    /// before its first write. <c>_arrayJoins</c> and <c>_joins</c> stay
    /// copied because provider extensions (ClickHouse <c>ArrayJoin</c>/semi-anti join) append to them in
    /// place after a clone; the copy keeps those writes off the parent and its sibling branches.
    /// </remarks>
    /// <param name="dst">The builder that receives the state.</param>
    protected virtual void CopyTo(EntityBuilder<TEntity> dst)
    {
        CopyProjectionIndependentStateTo(dst);
        dst._condition = _condition;
        dst._filterScope = _filterScope;
        dst._mappingVariant = _mappingVariant;
        dst._having = _having;
        dst._sourceEntityType = _sourceEntityType;
        dst._bindArrayJoinElement = _bindArrayJoinElement;
        dst._joins = _joins is null ? null : [.. _joins];
        dst._eagerLoadMode = _eagerLoadMode;
        dst.SourceQueryOptions = SourceQueryOptions;

        // Skip extras-only state when neither side has extras.
        if (_extras is not null || dst._extras is not null)
        {
            dst._arrayJoins = _arrayJoins is null ? null : [.. _arrayJoins];
            dst._windows = _windows;
            dst._arrayJoinKind = _arrayJoinKind;
            dst._loadSpecs = _loadSpecs;
            dst._joinIntos = _joinIntos;
        }
    }
    /// <summary>
    /// Copies every piece of query state whose type does not depend on the projection parameter, so it
    /// can be carried onto a builder with a different <typeparamref name="TOther"/> (used by
    /// <c>ArrayJoinElement</c>). The projection-typed state (<c>_condition</c>,
    /// <c>_having</c>) is intentionally excluded.
    /// </summary>
    internal void CopyProjectionIndependentStateTo<TOther>(EntityBuilder<TOther> dst)
    {
        dst._query = _query;
        dst.Paging = Paging;
        dst._hasExplicitLimit = _hasExplicitLimit;
        // The ordering list is shared with the copy; the only in-place writer (OrderBy) detaches it before
        // appending, so a fork never gains the parent's later ordering keys.
        dst._sorting = _sorting;
        dst._group = _group;
        dst._table = _table;
        dst._from = _from;
        dst.IsDistinct = IsDistinct;
        dst.GroupingType = GroupingType;
        dst.GroupingSets = GroupingSets;
        dst.GroupByWithTotals = GroupByWithTotals;
        dst.IsFinal = IsFinal;
        dst.SampleRatio = SampleRatio;
        dst.SampleOffset = SampleOffset;
        dst.Ctes = Ctes;
        dst._collectionSlotShape = _collectionSlotShape;
        dst._mappingVariant = _mappingVariant;
        dst._hintsAndOverrides = _hintsAndOverrides;

        // Skip extras-only state when neither side has extras.
        if (_extras is null && dst._extras is null)
            return;

        dst._tableNameOverride = _tableNameOverride;
        dst._schemaOverride = _schemaOverride;
        dst._databaseOverride = _databaseOverride;
        dst._serverOverride = _serverOverride;
        dst._tableExpression = _tableExpression;
        dst.LimitByClause = LimitByClause;
        dst.DistinctOnClause = DistinctOnClause;
        // The component state is immutable by convention: WithComponent copies before it writes, so a
        // fork may share the reference and a later attach never reaches the parent's state.
        dst._componentState = _componentState;
        dst.TableSampleClause = TableSampleClause;
        dst.TemporalClause = TemporalClause;
        dst.RowLockClause = RowLockClause;
        dst.SourceLockClause = SourceLockClause;
        // The SettingsList setter already defensive-copies (and maps null to null); passing the list
        // straight in replaces the previous [.. _settings] + setter copy with a single copy.
        dst.SettingsList = _settings;
        dst.PreWhereCondition = _preWhere;
        dst._subQueryHint = _subQueryHint;
    }
    /// <summary>
    /// Creates a typed copy of this raw-source builder with <paramref name="binding"/> attached to the
    /// source, enforcing the <c>BindEntity</c> guards. Used by
    /// <see cref="EntityBuilderExtensions.BindEntity{TEntity}(EntityBuilder{TableAlias}, IReadOnlyCollection{string})"/>.
    /// </summary>
    /// <typeparam name="TResult">The bound entity type.</typeparam>
    /// <param name="binding">The binding to attach.</param>
    /// <returns>A new typed builder; the original is not mutated.</returns>
    /// <exception cref="NotSupportedException">The receiver is not a direct <c>FromSql</c>/<c>From(string)</c> source, or <typeparamref name="TResult"/> is exactly <see cref="TableAlias"/> (a mapped subclass is accepted).</exception>
    /// <exception cref="InvalidOperationException">The source has been composed with a source-changing operator (join, projection, eager load or query component) that cannot be carried onto the bound builder; predicates, sorting, grouping and source modifiers may precede the call and are carried over.</exception>
    internal EntityBuilder<TResult> BindEntitySource<TResult>(FromExpression.EntityBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);

        if (typeof(TResult) == typeof(TableAlias))
            throw new NotSupportedException("An entity binding cannot target TableAlias; bind a mapped entity type instead.");

        var raw = _from;
        var isRawSql = raw?.RawSqlSource is not null;
        var isNamedTable = raw is null && !string.IsNullOrEmpty(_table);
        if (!isRawSql && !isNamedTable)
            throw new NotSupportedException("BindEntity can only be applied to a direct FromSql or From(string) source.");

        if (HasUnbindableCompositionState)
            throw new InvalidOperationException("BindEntity must be called immediately after FromSql/From(string), before joins, projections or other source-changing operators; Where, OrderBy, GroupBy, Having, paging and source modifiers may precede it and are carried onto the bound builder.");

        var bound = isRawSql
            ? raw!.WithEntityBinding(binding)
            : new FromExpression(_table!).WithEntityBinding(binding);

        var dst = new EntityBuilder<TResult>(RequireContext) { Logger = Logger };
        CopyProjectionIndependentStateTo(dst);
        dst._from = bound;
        dst._table = null;

        // #492: state written over the untyped source before binding is carried onto the typed
        // builder. Projection-independent state rides CopyProjectionIndependentStateTo above; the
        // entity-typed lambdas (Where/PreWhere/Having/GroupBy/OrderBy/LimitBy/DistinctOn) are
        // re-rooted onto the bound type by replacing their TableAlias parameter with a TResult
        // parameter of the same name. The body nodes (TableAlias accessors, SqlFunctions.Column)
        // are type-agnostic markers the translators recognise by shape, so they translate unchanged.
        dst._filterScope = _filterScope;

        Expression RebindBody(LambdaExpression source, out ParameterExpression param)
        {
            param = Expression.Parameter(typeof(TResult), source.Parameters[0].Name);
            // The body was written over TEntity (TableAlias accessors such as the indexer): routing
            // the rebound parameter back through object keeps every rebuilt call/member node valid
            // (its receiver type stays the source type, which the visitor's Expression.Call
            // validation requires), while the translators unwrap the conversions when they resolve
            // the source parameter for aliasing.
            var replacement = Expression.Convert(
                Expression.Convert(param, typeof(object)), source.Parameters[0].Type);
            return new ReplaceTargetParameterVisitor(source.Parameters[0], replacement).Visit(source.Body);
        }

        LambdaExpression Rebind(LambdaExpression source)
            => Expression.Lambda(RebindBody(source, out var param), param);

        Expression<Func<TResult, bool>> RebindPredicate(Expression<Func<TEntity, bool>> source)
            => Expression.Lambda<Func<TResult, bool>>(RebindBody(source, out var param), param);

        if (_condition is not null)
            dst._condition = RebindPredicate(_condition);

        if (_having is not null)
            dst._having = RebindPredicate(_having);

        if (_preWhere is not null)
            dst._preWhere = Rebind(_preWhere);

        if (_group is not null)
            dst._group = Rebind(_group);

        if (_sorting is { Count: > 0 })
        {
            var sorting = new List<Sorting>(_sorting.Count);
            foreach (var key in _sorting)
            {
                sorting.Add(key.SortExpression is LambdaExpression sort
                    ? new Sorting(key, Rebind(sort), null)
                    : key);
            }

            dst._sorting = sorting;
        }

        if (LimitByClause is not null)
            dst.LimitByClause = LimitByClause with { Expression = Rebind(LimitByClause.Expression) };

        if (DistinctOnClause is not null)
            dst.DistinctOnClause = DistinctOnClause with { Expression = Rebind(DistinctOnClause.Expression) };

        return dst;
    }
    /// <summary>
    /// Whether the builder carries state a later <c>BindEntity</c> cannot carry onto the typed
    /// builder (#492): a join/projection-shaped source, eager-load or component state, array joins,
    /// named windows, a table-expression override or an array element binding. Everything else —
    /// predicates, sorting, grouping, paging, filter scope and source modifiers — is carried over
    /// by <see cref="BindEntitySource{TResult}"/>.
    /// </summary>
    private bool HasUnbindableCompositionState =>
        _query is not null
        || _joins is { Count: > 0 }
        || _joinIntos is { Count: > 0 }
        || _loadSpecs is { Count: > 0 }
        || _componentState is not null
        || _arrayJoins is { Count: > 0 }
        || _windows is { Count: > 0 }
        || _tableExpression is not null
        || _eagerLoadMode != EagerLoadMode.Default
        || !_collectionSlotShape.IsEmpty
        || _sourceEntityType is not null
        || _bindArrayJoinElement;
    /// <summary>
    /// Creates the copy returned by <see cref="Clone"/> and the explicit <c>ICloneable.Clone</c> call.
    /// Overridden by derived builders to clone their extra state.
    /// </summary>
    /// <returns>A new builder with the same state.</returns>
    protected virtual object CloneImp()
    {
        var r = new EntityBuilder<TEntity>(RequireContext) { Logger = Logger };

        CopyTo(r);

        return r;
    }
    /// <summary>
    /// Implicitly converts the builder to its command, so a builder can be passed where a
    /// <see cref="QueryCommand{TEntity}"/> is expected.
    /// </summary>
    /// <param name="builder">The builder to convert.</param>
    /// <returns>The command built by <see cref="ToCommand"/>.</returns>
    public static implicit operator QueryCommand<TEntity>(EntityBuilder<TEntity> builder) => builder.ToCommand();
    /// <summary>
    /// Implicitly converts the builder to its untyped command, so a builder can be passed where a
    /// <see cref="QueryCommand"/> is expected.
    /// </summary>
    /// <param name="builder">The builder to convert.</param>
    /// <returns>The command built by <see cref="ToCommand"/>.</returns>
    public static implicit operator QueryCommand(EntityBuilder<TEntity> builder) => builder.ToCommand();
    /// <summary>
    /// Exposes the builder's command through <see cref="IQueryCommandSource"/>, so the correlated
    /// visitor can obtain it with a statically known property getter instead of resolving the implicit
    /// conversion operator through reflection (which trimming removes).
    /// </summary>
    QueryCommand IQueryCommandSource.Command => ToCommand();
    /// <summary>
    /// Builds the projection command for an aggregate terminal whose result type is only known at run
    /// time; see <see cref="IAggregateProjectionHost"/>. Mirrors the projection part of
    /// <see cref="Select{TResult}"/> without closing a generic method at run time.
    /// </summary>
    /// <param name="projection">The aggregate projection lambda over the entity parameter.</param>
    /// <param name="resultType">The aggregate's result type.</param>
    /// <returns>The projection command, carrying <paramref name="resultType"/> as its result type.</returns>
    QueryCommand IAggregateProjectionHost.SelectAggregateProjection(LambdaExpression projection, Type resultType)
    {
        EnsureNoJoinIntos(nameof(Select));
        EnsureNoEagerLoadState(nameof(Select));

        // A definition (not the stack-only QueryShape) because the untyped factory takes one; this is the
        // cold correlated-subquery path, never the fluent hot path.
        var cmd = RequireContext.CreateCommand(resultType, new QueryDefinition
        {
            Exp = projection,
            SrcType = _sourceEntityType,
            Condition = _condition,
            FilterScope = _filterScope,
            Joins = _joins?.ToArray(),
            Paging = Paging,
            Sorting = _sorting?.ToArray(),
            Group = _group,
            Having = _having,
            Logger = Logger,
            IsDistinct = IsDistinct,
            Final = IsFinal,
            SampleRatio = SampleRatio,
            SampleOffset = SampleOffset,
            Settings = _settings,
            PreWhere = _preWhere,
            ArrayJoins = _arrayJoins,
            Windows = _windows,
            ArrayJoinKind = _arrayJoinKind,
            BindArrayJoinElement = _bindArrayJoinElement,
        });

        cmd.From = ResolveSource();

        if (Ctes is not null)
            cmd.Ctes = Ctes;

        ApplyCommandOptions(cmd);
        return cmd;
    }
    // public QueryCommand<TEntity> ToCommand() => Select<TEntity>(typeof(TEntity));
    // public IAsyncEnumerator<TEntity> GetAsyncEnumerator(CancellationToken cancellationToken = default) => ToCommand().GetAsyncEnumerator(cancellationToken);

    /// <summary>
    /// Flattens the sequence produced by <paramref name="collectionSelector"/> for every row of this
    /// query (<c>source.SelectMany(...)</c>), yielding the selected elements.
    /// <para>
    /// Supported by the <c>InMemoryDataContext</c> only; SQL providers throw <see cref="NotSupportedException"/>.
    /// </para>
    /// </summary>
    public EntityBuilder<TCollection> SelectMany<TCollection>(Expression<Func<TEntity, IEnumerable<TCollection>>> collectionSelector)
    {
        ArgumentNullException.ThrowIfNull(collectionSelector);
        EnsureInMemory(nameof(SelectMany));
        EnsureNoEagerLoadState(nameof(SelectMany));

        return CreateLinqSourceBuilder<TCollection>(new LinqSourceExpression
        {
            OuterCommand = ToCommand(),
            OuterType = typeof(TEntity),
            ResultType = typeof(TCollection),
            CollectionType = typeof(TCollection),
            CollectionSelector = collectionSelector
        });
    }

    /// <summary>
    /// Flattens the sequence produced by <paramref name="collectionSelector"/> for every row of this
    /// query and projects each pair with <paramref name="resultSelector"/>.
    /// <para>
    /// Supported by the <c>InMemoryDataContext</c> only; SQL providers throw <see cref="NotSupportedException"/>.
    /// </para>
    /// </summary>
    public EntityBuilder<TResult> SelectMany<TCollection, TResult>(
        Expression<Func<TEntity, IEnumerable<TCollection>>> collectionSelector,
        Expression<Func<TEntity, TCollection, TResult>> resultSelector)
    {
        ArgumentNullException.ThrowIfNull(collectionSelector);
        ArgumentNullException.ThrowIfNull(resultSelector);
        EnsureInMemory(nameof(SelectMany));
        EnsureNoEagerLoadState(nameof(SelectMany));

        return CreateLinqSourceBuilder<TResult>(new LinqSourceExpression
        {
            OuterCommand = ToCommand(),
            OuterType = typeof(TEntity),
            ResultType = typeof(TResult),
            CollectionType = typeof(TCollection),
            CollectionSelector = collectionSelector,
            ResultSelector = resultSelector
        });
    }

    /// <summary>
    /// Correlates the rows of this query with <paramref name="inner"/> by key and projects each pair
    /// with the grouped inner rows (<c>source.GroupJoin(...)</c>). Rows without a match receive an
    /// empty group.
    /// <para>
    /// Supported by the <c>InMemoryDataContext</c> only; SQL providers throw <see cref="NotSupportedException"/>.
    /// </para>
    /// </summary>
    public EntityBuilder<TResult> GroupJoin<TInner, TKey, TResult>(
        EntityBuilder<TInner> inner,
        Expression<Func<TEntity, TKey>> outerKeySelector,
        Expression<Func<TInner, TKey>> innerKeySelector,
        Expression<Func<TEntity, IEnumerable<TInner>, TResult>> resultSelector)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(outerKeySelector);
        ArgumentNullException.ThrowIfNull(innerKeySelector);
        ArgumentNullException.ThrowIfNull(resultSelector);
        EnsureInMemory(nameof(GroupJoin));
        EnsureNoEagerLoadState(nameof(GroupJoin));

        return CreateLinqSourceBuilder<TResult>(new LinqSourceExpression
        {
            OuterCommand = ToCommand(),
            InnerCommand = inner.ToCommand(),
            OuterType = typeof(TEntity),
            InnerType = typeof(TInner),
            KeyType = typeof(TKey),
            ResultType = typeof(TResult),
            OuterKeySelector = outerKeySelector,
            InnerKeySelector = innerKeySelector,
            ResultSelector = resultSelector,
            IsGroupJoin = true
        });
    }

    private void EnsureInMemory(string method)
    {
        if (RequireContext is not InMemoryDataContext)
            throw new NotSupportedException(
                $"{method} is not supported by this provider; it is only available on the in-memory provider. " +
                "SQL providers do not translate SelectMany/GroupJoin yet.");
    }

    private EntityBuilder<TResult> CreateLinqSourceBuilder<TResult>(LinqSourceExpression source)
    {
        var builder = new EntityBuilder<TResult>(RequireContext) { Logger = Logger };
        builder._from = new FromExpression(source);
        return builder;
    }

    /// <summary>
    /// Adds an inner join to <paramref name="_"/>, using <paramref name="joinCondition"/> as the
    /// <c>ON</c> predicate; only matching pairs survive.
    /// </summary>
    /// <param name="_">The builder for the joined entity; only its source is used.</param>
    /// <param name="joinCondition">The join predicate over the two entities.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TEntity, TJoinEntity> Join<TJoinEntity>(EntityBuilder<TJoinEntity> _, Expression<Func<TEntity, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options = null)
        => JoinCore(_, JoinType.Inner, joinCondition, options);
    /// <summary>
    /// Adds a left outer join: every left-hand row is kept, and right-hand columns are <c>NULL</c>
    /// when there is no match.
    /// </summary>
    /// <param name="_">The builder for the joined entity; only its source is used.</param>
    /// <param name="joinCondition">The join predicate over the two entities.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TEntity, TJoinEntity> LeftJoin<TJoinEntity>(EntityBuilder<TJoinEntity> _, Expression<Func<TEntity, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options = null)
        => JoinCore(_, JoinType.Left, joinCondition, options);
    /// <summary>
    /// Adds a right outer join: every right-hand row is kept, and left-hand columns are <c>NULL</c>
    /// when there is no match.
    /// </summary>
    /// <param name="_">The builder for the joined entity; only its source is used.</param>
    /// <param name="joinCondition">The join predicate over the two entities.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TEntity, TJoinEntity> RightJoin<TJoinEntity>(EntityBuilder<TJoinEntity> _, Expression<Func<TEntity, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options = null)
        => JoinCore(_, JoinType.Right, joinCondition, options);
    /// <summary>
    /// Adds a full outer join: unmatched rows from both sides are kept, with the other side's columns
    /// set to <c>NULL</c>.
    /// </summary>
    /// <param name="_">The builder for the joined entity; only its source is used.</param>
    /// <param name="joinCondition">The join predicate over the two entities.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TEntity, TJoinEntity> FullJoin<TJoinEntity>(EntityBuilder<TJoinEntity> _, Expression<Func<TEntity, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options = null)
        => JoinCore(_, JoinType.Full, joinCondition, options);
    /// <summary>Adds an <c>INNER JOIN</c> over <typeparamref name="TJoinEntity"/> without an explicit source; <typeparamref name="TJoinEntity"/> is resolved through this builder's context (<c>From&lt;TJoinEntity&gt;()</c>) and forwarded to the source-explicit overload.</summary>
    /// <typeparam name="TJoinEntity">The entity type of the joined table.</typeparam>
    /// <param name="joinCondition">A predicate relating the current projection to the joined entity.</param>
    /// <param name="options">Optional per-join configuration; forwarded unchanged to the source-explicit overload.</param>
    /// <returns>A builder over the projection extended with <typeparamref name="TJoinEntity"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> Join<TJoinEntity>(Expression<Func<TEntity, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options = null)
    {
        ArgumentNullException.ThrowIfNull(joinCondition);
        return Join(RequireContext.From<TJoinEntity>(), joinCondition, options);
    }
    /// <summary>Adds a <c>LEFT JOIN</c> over <typeparamref name="TJoinEntity"/> without an explicit source; <typeparamref name="TJoinEntity"/> is resolved through this builder's context (<c>From&lt;TJoinEntity&gt;()</c>) and forwarded to the source-explicit overload.</summary>
    /// <typeparam name="TJoinEntity">The entity type of the joined table.</typeparam>
    /// <param name="joinCondition">A predicate relating the current projection to the joined entity.</param>
    /// <param name="options">Optional per-join configuration; forwarded unchanged to the source-explicit overload.</param>
    /// <returns>A builder over the projection extended with <typeparamref name="TJoinEntity"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> LeftJoin<TJoinEntity>(Expression<Func<TEntity, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options = null)
    {
        ArgumentNullException.ThrowIfNull(joinCondition);
        return LeftJoin(RequireContext.From<TJoinEntity>(), joinCondition, options);
    }
    /// <summary>Adds a <c>RIGHT JOIN</c> over <typeparamref name="TJoinEntity"/> without an explicit source; <typeparamref name="TJoinEntity"/> is resolved through this builder's context (<c>From&lt;TJoinEntity&gt;()</c>) and forwarded to the source-explicit overload.</summary>
    /// <typeparam name="TJoinEntity">The entity type of the joined table.</typeparam>
    /// <param name="joinCondition">A predicate relating the current projection to the joined entity.</param>
    /// <param name="options">Optional per-join configuration; forwarded unchanged to the source-explicit overload.</param>
    /// <returns>A builder over the projection extended with <typeparamref name="TJoinEntity"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> RightJoin<TJoinEntity>(Expression<Func<TEntity, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options = null)
    {
        ArgumentNullException.ThrowIfNull(joinCondition);
        return RightJoin(RequireContext.From<TJoinEntity>(), joinCondition, options);
    }
    /// <summary>Adds a <c>FULL JOIN</c> over <typeparamref name="TJoinEntity"/> without an explicit source; <typeparamref name="TJoinEntity"/> is resolved through this builder's context (<c>From&lt;TJoinEntity&gt;()</c>) and forwarded to the source-explicit overload.</summary>
    /// <typeparam name="TJoinEntity">The entity type of the joined table.</typeparam>
    /// <param name="joinCondition">A predicate relating the current projection to the joined entity.</param>
    /// <param name="options">Optional per-join configuration; forwarded unchanged to the source-explicit overload.</param>
    /// <returns>A builder over the projection extended with <typeparamref name="TJoinEntity"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> FullJoin<TJoinEntity>(Expression<Func<TEntity, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options = null)
    {
        ArgumentNullException.ThrowIfNull(joinCondition);
        return FullJoin(RequireContext.From<TJoinEntity>(), joinCondition, options);
    }
    /// <summary>Adds an <c>INNER JOIN</c> over the table named <paramref name="table"/> without an explicit source; the right-hand source resolves to <paramref name="table"/> and is read through <see cref="TableAlias"/>.</summary>
    /// <param name="table">The physical table name of the joined source.</param>
    /// <param name="joinCondition">A predicate relating the current entity to the joined <see cref="TableAlias"/> row.</param>
    /// <param name="options">Optional per-join configuration; forwarded unchanged.</param>
    /// <returns>A builder over the projection extended with <see cref="TableAlias"/>.</returns>
    /// <remarks>A <see langword="null"/> <paramref name="joinCondition"/> is accepted and renders no <c>ON</c> clause, matching the explicit form over <c>ctx.From(table)</c>.</remarks>
    /// <remarks>A <see langword="null"/>, empty, or whitespace-only <paramref name="table"/> is rejected at the call site with <see cref="ArgumentNullException"/> / <see cref="ArgumentException"/> (<c>ParamName == "table"</c>), matching the explicit <c>ctx.From(table)</c> form.</remarks>
    public JoinedEntityBuilder<TEntity, TableAlias> Join(string table, Expression<Func<TEntity, TableAlias, bool>> joinCondition, Action<JoinOptions>? options = null)
    {
        return JoinCore<TableAlias>(new EntityBuilder<TableAlias>(RequireContext, table), JoinType.Inner, joinCondition, options);
    }
    /// <summary>Adds a <c>LEFT JOIN</c> over the table named <paramref name="table"/> without an explicit source.</summary>
    /// <param name="table">The physical table name of the joined source.</param>
    /// <param name="joinCondition">A predicate relating the current entity to the joined <see cref="TableAlias"/> row.</param>
    /// <param name="options">Optional per-join configuration; forwarded unchanged.</param>
    /// <returns>A builder over the projection extended with <see cref="TableAlias"/>.</returns>
    /// <remarks>A <see langword="null"/> <paramref name="joinCondition"/> is accepted and renders no <c>ON</c> clause, matching the explicit form over <c>ctx.From(table)</c>.</remarks>
    /// <remarks>A <see langword="null"/>, empty, or whitespace-only <paramref name="table"/> is rejected at the call site with <see cref="ArgumentNullException"/> / <see cref="ArgumentException"/> (<c>ParamName == "table"</c>), matching the explicit <c>ctx.From(table)</c> form.</remarks>
    public JoinedEntityBuilder<TEntity, TableAlias> LeftJoin(string table, Expression<Func<TEntity, TableAlias, bool>> joinCondition, Action<JoinOptions>? options = null)
    {
        return JoinCore<TableAlias>(new EntityBuilder<TableAlias>(RequireContext, table), JoinType.Left, joinCondition, options);
    }
    /// <summary>Adds a <c>RIGHT JOIN</c> over the table named <paramref name="table"/> without an explicit source.</summary>
    /// <param name="table">The physical table name of the joined source.</param>
    /// <param name="joinCondition">A predicate relating the current entity to the joined <see cref="TableAlias"/> row.</param>
    /// <param name="options">Optional per-join configuration; forwarded unchanged.</param>
    /// <returns>A builder over the projection extended with <see cref="TableAlias"/>.</returns>
    /// <remarks>A <see langword="null"/> <paramref name="joinCondition"/> is accepted and renders no <c>ON</c> clause, matching the explicit form over <c>ctx.From(table)</c>.</remarks>
    /// <remarks>A <see langword="null"/>, empty, or whitespace-only <paramref name="table"/> is rejected at the call site with <see cref="ArgumentNullException"/> / <see cref="ArgumentException"/> (<c>ParamName == "table"</c>), matching the explicit <c>ctx.From(table)</c> form.</remarks>
    public JoinedEntityBuilder<TEntity, TableAlias> RightJoin(string table, Expression<Func<TEntity, TableAlias, bool>> joinCondition, Action<JoinOptions>? options = null)
    {
        return JoinCore<TableAlias>(new EntityBuilder<TableAlias>(RequireContext, table), JoinType.Right, joinCondition, options);
    }
    /// <summary>Adds a <c>FULL JOIN</c> over the table named <paramref name="table"/> without an explicit source.</summary>
    /// <param name="table">The physical table name of the joined source.</param>
    /// <param name="joinCondition">A predicate relating the current entity to the joined <see cref="TableAlias"/> row.</param>
    /// <param name="options">Optional per-join configuration; forwarded unchanged.</param>
    /// <returns>A builder over the projection extended with <see cref="TableAlias"/>.</returns>
    /// <remarks>A <see langword="null"/> <paramref name="joinCondition"/> is accepted and renders no <c>ON</c> clause, matching the explicit form over <c>ctx.From(table)</c>.</remarks>
    /// <remarks>A <see langword="null"/>, empty, or whitespace-only <paramref name="table"/> is rejected at the call site with <see cref="ArgumentNullException"/> / <see cref="ArgumentException"/> (<c>ParamName == "table"</c>), matching the explicit <c>ctx.From(table)</c> form.</remarks>
    public JoinedEntityBuilder<TEntity, TableAlias> FullJoin(string table, Expression<Func<TEntity, TableAlias, bool>> joinCondition, Action<JoinOptions>? options = null)
    {
        return JoinCore<TableAlias>(new EntityBuilder<TableAlias>(RequireContext, table), JoinType.Full, joinCondition, options);
    }
    /// <summary>Adds a <c>CROSS JOIN</c> over the table named <paramref name="table"/> without an explicit source.</summary>
    /// <param name="table">The physical table name of the joined source.</param>
    /// <param name="options">Optional per-join configuration; forwarded unchanged.</param>
    /// <returns>A builder over the projection extended with <see cref="TableAlias"/>.</returns>
    /// <remarks>A <see langword="null"/>, empty, or whitespace-only <paramref name="table"/> is rejected at the call site with <see cref="ArgumentNullException"/> / <see cref="ArgumentException"/> (<c>ParamName == "table"</c>), matching the explicit <c>ctx.From(table)</c> form.</remarks>
    public JoinedEntityBuilder<TEntity, TableAlias> CrossJoin(string table, Action<JoinOptions>? options = null)
        => JoinCore<TableAlias>(new EntityBuilder<TableAlias>(RequireContext, table), JoinType.Cross, null, options);
    /// <summary>Adds a <c>CROSS APPLY</c> over the table named <paramref name="table"/> without an explicit source.</summary>
    /// <param name="table">The physical table name of the joined source.</param>
    /// <param name="options">Optional per-join configuration; forwarded unchanged.</param>
    /// <returns>A builder over the projection extended with <see cref="TableAlias"/>.</returns>
    /// <remarks>A <see langword="null"/>, empty, or whitespace-only <paramref name="table"/> is rejected at the call site with <see cref="ArgumentNullException"/> / <see cref="ArgumentException"/> (<c>ParamName == "table"</c>), matching the explicit <c>ctx.From(table)</c> form.</remarks>
    public JoinedEntityBuilder<TEntity, TableAlias> CrossApply(string table, Action<JoinOptions>? options = null)
        => JoinCore<TableAlias>(new EntityBuilder<TableAlias>(RequireContext, table), JoinType.CrossApply, null, options);
    /// <summary>Adds an <c>OUTER APPLY</c> over the table named <paramref name="table"/> without an explicit source.</summary>
    /// <param name="table">The physical table name of the joined source.</param>
    /// <param name="options">Optional per-join configuration; forwarded unchanged.</param>
    /// <returns>A builder over the projection extended with <see cref="TableAlias"/>.</returns>
    /// <remarks>A <see langword="null"/>, empty, or whitespace-only <paramref name="table"/> is rejected at the call site with <see cref="ArgumentNullException"/> / <see cref="ArgumentException"/> (<c>ParamName == "table"</c>), matching the explicit <c>ctx.From(table)</c> form.</remarks>
    public JoinedEntityBuilder<TEntity, TableAlias> OuterApply(string table, Action<JoinOptions>? options = null)
        => JoinCore<TableAlias>(new EntityBuilder<TableAlias>(RequireContext, table), JoinType.OuterApply, null, options);
    /// <summary>
    /// Adds a cross join producing the Cartesian product of the two sources; there is no <c>ON</c>
    /// condition.
    /// </summary>
    /// <param name="_">The builder for the joined entity; only its source is used.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.WithJoinHint("loop")</c>. A cross join rejects every modifier at render time.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TEntity, TJoinEntity> CrossJoin<TJoinEntity>(EntityBuilder<TJoinEntity> _, Action<JoinOptions>? options = null)
        => JoinCore(_, JoinType.Cross, null, options);
    /// <summary>
    /// Applies <paramref name="_"/> to every left-hand row (<c>CROSS APPLY</c> / <c>CROSS JOIN LATERAL</c>).
    /// There is no <c>ON</c> condition.
    /// </summary>
    /// <param name="_">The builder for the applied entity; only its source is used.</param>
    /// <param name="options">Optional per-join configuration; an APPLY rejects strictness/GLOBAL/table hints at render time but folds a join hint into the statement-level hint comment on inline-hint dialects.</param>
    /// <returns>A builder over the applied projection.</returns>
    public JoinedEntityBuilder<TEntity, TJoinEntity> CrossApply<TJoinEntity>(EntityBuilder<TJoinEntity> _, Action<JoinOptions>? options = null)
        => JoinCore(_, JoinType.CrossApply, null, options);
    /// <summary>
    /// Applies <paramref name="_"/> to every left-hand row, preserving left-hand rows with an empty
    /// result (<c>OUTER APPLY</c> / <c>LEFT JOIN LATERAL ... ON true</c>). There is no <c>ON</c> condition.
    /// </summary>
    /// <param name="_">The builder for the applied entity; only its source is used.</param>
    /// <param name="options">Optional per-join configuration; see <see cref="CrossApply{TJoinEntity}(EntityBuilder{TJoinEntity}, Action{JoinOptions}?)"/>.</param>
    /// <returns>A builder over the applied projection.</returns>
    public JoinedEntityBuilder<TEntity, TJoinEntity> OuterApply<TJoinEntity>(EntityBuilder<TJoinEntity> _, Action<JoinOptions>? options = null)
        => JoinCore(_, JoinType.OuterApply, null, options);
    /// <summary>Adds a <c>CROSS JOIN</c> over <typeparamref name="TJoinEntity"/> without an explicit source; <typeparamref name="TJoinEntity"/> is resolved through this builder's context (<c>From&lt;TJoinEntity&gt;()</c>) and forwarded to the source-explicit overload.</summary>
    /// <typeparam name="TJoinEntity">The entity type of the joined table.</typeparam>
    /// <param name="options">Optional per-join configuration; forwarded unchanged to the source-explicit overload.</param>
    /// <returns>A builder over the projection extended with <typeparamref name="TJoinEntity"/>.</returns>
    public JoinedEntityBuilder<TEntity, TJoinEntity> CrossJoin<TJoinEntity>(Action<JoinOptions>? options = null)
        => CrossJoin(RequireContext.From<TJoinEntity>(), options);
    /// <summary>Adds a <c>CROSS APPLY</c> over <typeparamref name="TJoinEntity"/> without an explicit source; <typeparamref name="TJoinEntity"/> is resolved through this builder's context (<c>From&lt;TJoinEntity&gt;()</c>) and forwarded to the source-explicit overload.</summary>
    /// <typeparam name="TJoinEntity">The entity type of the joined table.</typeparam>
    /// <param name="options">Optional per-join configuration; forwarded unchanged to the source-explicit overload.</param>
    /// <returns>A builder over the projection extended with <typeparamref name="TJoinEntity"/>.</returns>
    public JoinedEntityBuilder<TEntity, TJoinEntity> CrossApply<TJoinEntity>(Action<JoinOptions>? options = null)
        => CrossApply(RequireContext.From<TJoinEntity>(), options);
    /// <summary>Adds an <c>OUTER APPLY</c> over <typeparamref name="TJoinEntity"/> without an explicit source; <typeparamref name="TJoinEntity"/> is resolved through this builder's context (<c>From&lt;TJoinEntity&gt;()</c>) and forwarded to the source-explicit overload.</summary>
    /// <typeparam name="TJoinEntity">The entity type of the joined table.</typeparam>
    /// <param name="options">Optional per-join configuration; forwarded unchanged to the source-explicit overload.</param>
    /// <returns>A builder over the projection extended with <typeparamref name="TJoinEntity"/>.</returns>
    public JoinedEntityBuilder<TEntity, TJoinEntity> OuterApply<TJoinEntity>(Action<JoinOptions>? options = null)
        => OuterApply(RequireContext.From<TJoinEntity>(), options);
    // -----------------------------------------------------------------------------------------------
    // #159 direct Cte<T> overloads. The descriptor is converted with THIS builder's context
    // (DataProvider.From(cte)) and routed through the existing EntityBuilder-source overload, so CTE
    // declaration propagation, source resolution, filters, state and caching match ctx.From(cte).
    // -----------------------------------------------------------------------------------------------

    /// <summary>Adds an inner join over the typed CTE <paramref name="cte"/>; identical to <see cref="Join{TJoinEntity}(EntityBuilder{TJoinEntity}, Expression{Func{TEntity, TJoinEntity, bool}}, Action{JoinOptions}?)"/> with this builder's context.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinCondition">The join predicate over the two entities.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> Join<TJoinEntity>(Cte<TJoinEntity> cte, Expression<Func<TEntity, TJoinEntity, bool>> joinCondition)
        => Join(cte, joinCondition, null);
    /// <summary>Adds an inner join over the typed CTE <paramref name="cte"/> with per-join <paramref name="options"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinCondition">The join predicate over the two entities.</param>
    /// <param name="options">Per-join configuration.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> Join<TJoinEntity>(Cte<TJoinEntity> cte, Expression<Func<TEntity, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options)
    {
        ArgumentNullException.ThrowIfNull(cte);
        ArgumentNullException.ThrowIfNull(joinCondition);
        return Join(RequireContext.From(cte), joinCondition, options);
    }

    /// <summary>Adds a left outer join over the typed CTE <paramref name="cte"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinCondition">The join predicate over the two entities.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> LeftJoin<TJoinEntity>(Cte<TJoinEntity> cte, Expression<Func<TEntity, TJoinEntity, bool>> joinCondition)
        => LeftJoin(cte, joinCondition, null);
    /// <summary>Adds a left outer join over the typed CTE <paramref name="cte"/> with per-join <paramref name="options"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinCondition">The join predicate over the two entities.</param>
    /// <param name="options">Per-join configuration.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> LeftJoin<TJoinEntity>(Cte<TJoinEntity> cte, Expression<Func<TEntity, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options)
    {
        ArgumentNullException.ThrowIfNull(cte);
        ArgumentNullException.ThrowIfNull(joinCondition);
        return LeftJoin(RequireContext.From(cte), joinCondition, options);
    }

    /// <summary>Adds a right outer join over the typed CTE <paramref name="cte"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinCondition">The join predicate over the two entities.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> RightJoin<TJoinEntity>(Cte<TJoinEntity> cte, Expression<Func<TEntity, TJoinEntity, bool>> joinCondition)
        => RightJoin(cte, joinCondition, null);
    /// <summary>Adds a right outer join over the typed CTE <paramref name="cte"/> with per-join <paramref name="options"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinCondition">The join predicate over the two entities.</param>
    /// <param name="options">Per-join configuration.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> RightJoin<TJoinEntity>(Cte<TJoinEntity> cte, Expression<Func<TEntity, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options)
    {
        ArgumentNullException.ThrowIfNull(cte);
        ArgumentNullException.ThrowIfNull(joinCondition);
        return RightJoin(RequireContext.From(cte), joinCondition, options);
    }

    /// <summary>Adds a full outer join over the typed CTE <paramref name="cte"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinCondition">The join predicate over the two entities.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> FullJoin<TJoinEntity>(Cte<TJoinEntity> cte, Expression<Func<TEntity, TJoinEntity, bool>> joinCondition)
        => FullJoin(cte, joinCondition, null);
    /// <summary>Adds a full outer join over the typed CTE <paramref name="cte"/> with per-join <paramref name="options"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinCondition">The join predicate over the two entities.</param>
    /// <param name="options">Per-join configuration.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> FullJoin<TJoinEntity>(Cte<TJoinEntity> cte, Expression<Func<TEntity, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options)
    {
        ArgumentNullException.ThrowIfNull(cte);
        ArgumentNullException.ThrowIfNull(joinCondition);
        return FullJoin(RequireContext.From(cte), joinCondition, options);
    }

    /// <summary>Adds a cross join over the typed CTE <paramref name="cte"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> CrossJoin<TJoinEntity>(Cte<TJoinEntity> cte)
        => CrossJoin(cte, null);
    /// <summary>Adds a cross join over the typed CTE <paramref name="cte"/> with per-join <paramref name="options"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="options">Per-join configuration.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> CrossJoin<TJoinEntity>(Cte<TJoinEntity> cte, Action<JoinOptions>? options)
    {
        ArgumentNullException.ThrowIfNull(cte);
        return CrossJoin(RequireContext.From(cte), options);
    }

    /// <summary>Applies the typed CTE <paramref name="cte"/> with <c>CROSS APPLY</c>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <returns>A builder over the applied projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> CrossApply<TJoinEntity>(Cte<TJoinEntity> cte)
        => CrossApply(cte, null);
    /// <summary>Applies the typed CTE <paramref name="cte"/> with <c>CROSS APPLY</c> and per-join <paramref name="options"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="options">Per-join configuration.</param>
    /// <returns>A builder over the applied projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> CrossApply<TJoinEntity>(Cte<TJoinEntity> cte, Action<JoinOptions>? options)
    {
        ArgumentNullException.ThrowIfNull(cte);
        return CrossApply(RequireContext.From(cte), options);
    }

    /// <summary>Applies the typed CTE <paramref name="cte"/> with <c>OUTER APPLY</c>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <returns>A builder over the applied projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> OuterApply<TJoinEntity>(Cte<TJoinEntity> cte)
        => OuterApply(cte, null);
    /// <summary>Applies the typed CTE <paramref name="cte"/> with <c>OUTER APPLY</c> and per-join <paramref name="options"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="options">Per-join configuration.</param>
    /// <returns>A builder over the applied projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TEntity, TJoinEntity> OuterApply<TJoinEntity>(Cte<TJoinEntity> cte, Action<JoinOptions>? options)
    {
        ArgumentNullException.ThrowIfNull(cte);
        return OuterApply(RequireContext.From(cte), options);
    }

    internal JoinedEntityBuilder<TEntity, TJoinEntity> JoinCore<TJoinEntity>(EntityBuilder<TJoinEntity> _, JoinType joinType, LambdaExpression? joinCondition, Action<JoinOptions>? options = null)
    {
        if (_windows is not null)
            throw new InvalidOperationException("Named windows must be declared after joins; Window cannot be combined with a later Join.");

        var opts = new JoinOptions();
        options?.Invoke(opts);

        // A TVF (or other explicit source) on either side is carried as a FromExpression: the right
        // side keeps the joined entity's own source, the left side keeps the one propagated below.
        var join = new JoinExpression(joinCondition, joinType)
        {
            From = GetJoinSource(_),
            EntityType = joinCondition is null ? typeof(TJoinEntity) : null,
            Strictness = opts.Strictness ?? JoinStrictness.Default,
            IsGlobal = opts.IsGlobal,
            JoinHint = opts.JoinHint,
            TableHints = opts.TableHints
        };

        // The source-level lock travels on the joined source itself (JoinExpression has no second lock
        // storage), so it is part of the source's plan identity.
        if (opts.SourceLock is not null)
            join.SetFrom(join.From.WithSourceLock(opts.SourceLock));

        var joined = CreateJoined<TJoinEntity>(join, ResolveJoinBase());
        joined.Ctes = CteMerge.Merge(Ctes, _.Ctes);
        ApplyWhereToJoined(joined);
        return joined;
    }

    /// <summary>
    /// Seam for generated alias-join builders: adds <paramref name="_"/> as a join and
    /// returns the caller-created builder of a different projection shape, carrying this builder's join
    /// chain. The generated extension method supplies the target type through <paramref name="create"/>
    /// so the projection can expose lexical alias properties (for example <c>p.Buyer</c>) whose
    /// <see cref="JoinSlotAttribute"/> maps them to the right joined table. This overload serves the
    /// conditional operators (<c>Join</c>/<c>LeftJoin</c>/<c>RightJoin</c>/<c>FullJoin</c>) and delegates
    /// to the same construction path as their positional counterparts, parameterized by
    /// <paramref name="joinType"/>; the in-memory provider refuses it explicitly at construction.
    /// </summary>
    /// <typeparam name="TNext">The generated builder type that receives the join chain.</typeparam>
    /// <typeparam name="TNextEntity">The projection type <typeparamref name="TNext"/> is built over.</typeparam>
    /// <typeparam name="TJoinEntity">The entity type being joined.</typeparam>
    /// <param name="create">Creates an empty <typeparamref name="TNext"/> bound to this builder's data context.</param>
    /// <param name="_">The builder identifying the table to join; only its table metadata is used.</param>
    /// <param name="joinCondition">A predicate relating the current projection to the joined entity.</param>
    /// <param name="joinType">The kind of join to add.</param>
    /// <param name="options">Optional per-join configuration.</param>
    /// <returns>A new <typeparamref name="TNext"/> carrying this builder's joins plus the new one.</returns>
    /// <exception cref="NotSupportedException">The in-memory provider cannot project named aliases.</exception>
    public TNext JoinAlias<TNext, TNextEntity, TJoinEntity>(
        Func<IDataContext, TNext> create,
        EntityBuilder<TJoinEntity> _,
        Expression<Func<TEntity, TJoinEntity, bool>> joinCondition,
        JoinType joinType = JoinType.Inner,
        Action<JoinOptions>? options = null)
        where TNext : EntityBuilder<TNextEntity>
    {
        ArgumentNullException.ThrowIfNull(create);
        ArgumentNullException.ThrowIfNull(_);
        ArgumentNullException.ThrowIfNull(joinCondition);

        return JoinAliasEntity<TNext, TNextEntity, TJoinEntity>(create, _, joinCondition, joinType, options);
    }

    /// <summary>
    /// Source-less alias-join seam for generated alias-join builders: the implicit
    /// <c>FROM</c> source for <typeparamref name="TJoinEntity"/> is created from this builder's data
    /// context (<c>From&lt;TJoinEntity&gt;()</c>) and forwarded to the same assembly path as the
    /// source-explicit conditional overload, so a generated extension method can expose the
    /// <c>Alias.X</c> marker without also handing the caller an <c>EntityBuilder&lt;TJoinEntity&gt;</c>.
    /// </summary>
    /// <typeparam name="TNext">The generated builder type that receives the join chain.</typeparam>
    /// <typeparam name="TNextEntity">The projection type <typeparamref name="TNext"/> is built over.</typeparam>
    /// <typeparam name="TJoinEntity">The entity type being joined.</typeparam>
    /// <param name="create">Creates an empty <typeparamref name="TNext"/> bound to this builder's data context.</param>
    /// <param name="joinCondition">A predicate relating the current projection to the joined entity.</param>
    /// <param name="joinType">The kind of join to add.</param>
    /// <param name="options">Optional per-join configuration; applied exactly once by the shared assembly path.</param>
    /// <returns>A new <typeparamref name="TNext"/> carrying this builder's joins plus the new one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="create"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The in-memory provider cannot project named aliases.</exception>
    public TNext JoinAlias<TNext, TNextEntity, TJoinEntity>(
        Func<IDataContext, TNext> create,
        Expression<Func<TEntity, TJoinEntity, bool>> joinCondition,
        JoinType joinType = JoinType.Inner,
        Action<JoinOptions>? options = null)
        where TNext : EntityBuilder<TNextEntity>
    {
        ArgumentNullException.ThrowIfNull(create);
        ArgumentNullException.ThrowIfNull(joinCondition);

        return JoinAliasEntity<TNext, TNextEntity, TJoinEntity>(create, RequireContext.From<TJoinEntity>(), joinCondition, joinType, options);
    }

    /// <summary>
    /// Alias-join seam for the conditionless operators (<c>CrossJoin</c>/<c>CrossApply</c>/
    /// <c>OuterApply</c>): mirrors the positional conditionless overloads, so the resulting
    /// <see cref="JoinExpression"/> carries no <c>ON</c> predicate and an explicit
    /// <see cref="JoinExpression.EntityType"/>.
    /// </summary>
    /// <typeparam name="TNext">The generated builder type that receives the join chain.</typeparam>
    /// <typeparam name="TNextEntity">The projection type <typeparamref name="TNext"/> is built over.</typeparam>
    /// <typeparam name="TJoinEntity">The entity type being joined.</typeparam>
    /// <param name="create">Creates an empty <typeparamref name="TNext"/> bound to this builder's data context.</param>
    /// <param name="_">The builder identifying the table to join; only its table metadata is used.</param>
    /// <param name="joinType">The conditionless join kind to add.</param>
    /// <param name="options">Optional per-join configuration.</param>
    /// <returns>A new <typeparamref name="TNext"/> carrying this builder's joins plus the new one.</returns>
    /// <exception cref="NotSupportedException">The in-memory provider cannot project named aliases.</exception>
    public TNext JoinAlias<TNext, TNextEntity, TJoinEntity>(
        Func<IDataContext, TNext> create,
        EntityBuilder<TJoinEntity> _,
        JoinType joinType,
        Action<JoinOptions>? options = null)
        where TNext : EntityBuilder<TNextEntity>
    {
        ArgumentNullException.ThrowIfNull(create);
        ArgumentNullException.ThrowIfNull(_);

        return JoinAliasEntity<TNext, TNextEntity, TJoinEntity>(create, _, null, joinType, options);
    }

    /// <summary>
    /// Alias-join seam over a typed CTE for the conditional operators. The descriptor is converted with
    /// this builder's context and forwarded to
    /// <see cref="JoinAlias{TNext, TNextEntity, TJoinEntity}(Func{IDataContext, TNext}, EntityBuilder{TJoinEntity}, Expression{Func{TEntity, TJoinEntity, bool}}, JoinType, Action{JoinOptions}?)"/>,
    /// so the CTE declaration set and the join source match the converted form.
    /// </summary>
    /// <typeparam name="TNext">The generated builder type that receives the join chain.</typeparam>
    /// <typeparam name="TNextEntity">The projection type <typeparamref name="TNext"/> is built over.</typeparam>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="create">Creates an empty <typeparamref name="TNext"/> bound to this builder's data context.</param>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinCondition">A predicate relating the current projection to the joined entity.</param>
    /// <param name="joinType">The kind of join to add.</param>
    /// <param name="options">Optional per-join configuration.</param>
    /// <returns>A new <typeparamref name="TNext"/> carrying this builder's joins plus the new one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="create"/>, <paramref name="cte"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The in-memory provider cannot project named aliases.</exception>
    public TNext JoinAlias<TNext, TNextEntity, TJoinEntity>(
        Func<IDataContext, TNext> create,
        Cte<TJoinEntity> cte,
        Expression<Func<TEntity, TJoinEntity, bool>> joinCondition,
        JoinType joinType = JoinType.Inner,
        Action<JoinOptions>? options = null)
        where TNext : EntityBuilder<TNextEntity>
    {
        ArgumentNullException.ThrowIfNull(create);
        ArgumentNullException.ThrowIfNull(cte);
        ArgumentNullException.ThrowIfNull(joinCondition);

        return JoinAliasEntity<TNext, TNextEntity, TJoinEntity>(create, RequireContext.From(cte), joinCondition, joinType, options);
    }

    /// <summary>Alias-join seam over a typed CTE for the conditionless operators; see the conditional counterpart.</summary>
    /// <typeparam name="TNext">The generated builder type that receives the join chain.</typeparam>
    /// <typeparam name="TNextEntity">The projection type <typeparamref name="TNext"/> is built over.</typeparam>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="create">Creates an empty <typeparamref name="TNext"/> bound to this builder's data context.</param>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinType">The conditionless join kind to add.</param>
    /// <param name="options">Optional per-join configuration.</param>
    /// <returns>A new <typeparamref name="TNext"/> carrying this builder's joins plus the new one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="create"/> or <paramref name="cte"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The in-memory provider cannot project named aliases.</exception>
    public TNext JoinAlias<TNext, TNextEntity, TJoinEntity>(
        Func<IDataContext, TNext> create,
        Cte<TJoinEntity> cte,
        JoinType joinType,
        Action<JoinOptions>? options = null)
        where TNext : EntityBuilder<TNextEntity>
    {
        ArgumentNullException.ThrowIfNull(create);
        ArgumentNullException.ThrowIfNull(cte);

        return JoinAliasEntity<TNext, TNextEntity, TJoinEntity>(create, RequireContext.From(cte), null, joinType, options);
    }

    /// <summary>
    /// Correlated alias <c>CROSS APPLY</c>/<c>OUTER APPLY</c> or SQLite <c>CROSS JOIN</c>: mirrors the positional
    /// <see cref="CrossApply{TJoinEntity}(Expression{Func{TEntity, EntityBuilder{TJoinEntity}}}, Action{JoinOptions})"/>
    /// overload and carries the source through
    /// <see cref="JoinExpression.ApplySource"/> instead of a plain <c>ON</c> condition.
    /// </summary>
    /// <typeparam name="TNext">The generated builder type that receives the join chain.</typeparam>
    /// <typeparam name="TNextEntity">The projection type <typeparamref name="TNext"/> is built over.</typeparam>
    /// <typeparam name="TJoinEntity">The entity type yielded by the applied source.</typeparam>
    /// <param name="create">Creates an empty <typeparamref name="TNext"/> bound to this builder's data context.</param>
    /// <param name="source">A lambda receiving the left-hand row. For <c>CROSS JOIN</c>, call a table-valued-function factory directly.</param>
    /// <param name="joinType">The kind of join to add.</param>
    /// <param name="options">Optional per-join configuration.</param>
    /// <returns>A new <typeparamref name="TNext"/> carrying this builder's joins plus the applied source.</returns>
    public TNext JoinAlias<TNext, TNextEntity, TJoinEntity>(
        Func<IDataContext, TNext> create,
        Expression<Func<TEntity, EntityBuilder<TJoinEntity>>> source,
        JoinType joinType,
        Action<JoinOptions>? options = null)
        where TNext : EntityBuilder<TNextEntity>
        => JoinAliasApply<TNext, TNextEntity, TJoinEntity>(create, source, joinType, options);

    /// <summary>
    /// Correlated alias <c>CROSS APPLY</c>/<c>OUTER APPLY</c> over a derived query; mirrors the
    /// positional <see cref="CrossApply{TJoinEntity}(Expression{Func{TEntity, QueryCommand{TJoinEntity}}}, Action{JoinOptions})"/>
    /// overload.
    /// </summary>
    /// <typeparam name="TNext">The generated builder type that receives the join chain.</typeparam>
    /// <typeparam name="TNextEntity">The projection type <typeparamref name="TNext"/> is built over.</typeparam>
    /// <typeparam name="TJoinEntity">The entity type yielded by the applied query.</typeparam>
    /// <param name="create">Creates an empty <typeparamref name="TNext"/> bound to this builder's data context.</param>
    /// <param name="source">A lambda receiving the left-hand row and returning the applied query.</param>
    /// <param name="joinType">The APPLY kind to add.</param>
    /// <param name="options">Optional per-join configuration.</param>
    /// <returns>A new <typeparamref name="TNext"/> carrying this builder's joins plus the applied query.</returns>
    public TNext JoinAlias<TNext, TNextEntity, TJoinEntity>(
        Func<IDataContext, TNext> create,
        Expression<Func<TEntity, QueryCommand<TJoinEntity>>> source,
        JoinType joinType,
        Action<JoinOptions>? options = null)
        where TNext : EntityBuilder<TNextEntity>
        => JoinAliasApply<TNext, TNextEntity, TJoinEntity>(create, source, joinType, options);

    /// <summary>
    /// Builds an alias join over a table-shaped <paramref name="_"/>, sharing the positional join
    /// construction path (<see cref="CreateAliasJoined{TNext,TNextEntity}"/> mirrors
    /// <see cref="CreateJoined{TJoinEntity}"/>), including <c>SourceFrom</c>/CTE propagation and a
    /// pre-join <c>Where</c> being moved onto the alias projection.
    /// </summary>
    private TNext JoinAliasEntity<TNext, TNextEntity, TJoinEntity>(
        Func<IDataContext, TNext> create,
        EntityBuilder<TJoinEntity> _,
        LambdaExpression? joinCondition,
        JoinType joinType,
        Action<JoinOptions>? options)
        where TNext : EntityBuilder<TNextEntity>
    {
        if (_windows is not null)
            throw new InvalidOperationException("Named windows must be declared after joins; Window cannot be combined with a later Join.");

        if (RequireContext is InMemoryDataContext)
            throw new NotSupportedException(
                "Named alias join projections are not supported by the in-memory provider; run the query against a SQL provider.");

        var opts = new JoinOptions();
        options?.Invoke(opts);

        var join = new JoinExpression(joinCondition, joinType)
        {
            From = GetJoinSource(_),
            EntityType = joinCondition is null ? typeof(TJoinEntity) : null,
            Strictness = opts.Strictness ?? JoinStrictness.Default,
            IsGlobal = opts.IsGlobal,
            JoinHint = opts.JoinHint,
            TableHints = opts.TableHints
        };

        if (opts.SourceLock is not null)
            join.SetFrom(join.From.WithSourceLock(opts.SourceLock));

        return CreateAliasJoined<TNext, TNextEntity>(create, join, _.Ctes, ResolveAliasJoinBase());
    }

    /// <summary>
    /// Builds a correlated alias join. A SQLite CROSS JOIN keeps the function call intact
    /// for the same lowering path as the positional form.
    /// </summary>
    private TNext JoinAliasApply<TNext, TNextEntity, TJoinEntity>(
        Func<IDataContext, TNext> create,
        LambdaExpression source,
        JoinType joinType,
        Action<JoinOptions>? options)
        where TNext : EntityBuilder<TNextEntity>
    {
        ArgumentNullException.ThrowIfNull(create);
        ArgumentNullException.ThrowIfNull(source);

        // #324: an alias receiver is projection-shaped too, so the same flat transition as the positional
        // after-join builders applies: only the eight-source cap is refused (a ninth source), and slots
        // 1..n of the alias projection become the APPLY's addressable left row. The generated alias
        // surface (marker extension and instance transitions) is what makes this path reachable, and it
        // never nests the alias projection as the result's Item1.
        var leftSlots = typeof(TEntity).TryGetProjectionDimension(out var projectionDimension) ? projectionDimension : 0;
        if (leftSlots >= MaxJoinedSources)
            throw new NotSupportedException(JoinedSourceCapMessage);

        if (RequireContext is InMemoryDataContext)
            throw new NotSupportedException(joinType == JoinType.Cross
                ? "A correlated CROSS JOIN over a table-valued function is supported only by SQLite."
                : "A correlated CROSS/OUTER APPLY source is not supported by the in-memory provider; run the query against a SQL provider.");

        if (_windows is not null)
            throw new InvalidOperationException("Named windows must be declared after joins; Window cannot be combined with a later Join.");

        var opts = new JoinOptions();
        options?.Invoke(opts);

        LambdaExpression applySource;
        if (joinType == JoinType.Cross)
        {
            if (!SourceExpressionLowerer.TryCreateCorrelatedTvfApply<TJoinEntity>(source, RequireContext, out var tvfSource))
                throw new NotSupportedException("A correlated CROSS JOIN requires a direct runtime table-valued-function factory call.");

            applySource = tvfSource;
        }
        else
        {
            var body = source.Body.Type == typeof(QueryCommand) ? source.Body : Expression.Convert(source.Body, typeof(QueryCommand));
            applySource = Expression.Lambda(body, source.Parameters);
        }

        var join = new JoinExpression(null, joinType)
        {
            From = JoinSourceLock.Apply(new FromExpression(typeof(TJoinEntity)), opts),
            EntityType = typeof(TJoinEntity),
            ApplySource = applySource,
            // The left-row prefix (FROM plus preceding joins, never the applied source) is rebuilt for
            // every preparation from the command's actual prefix. An aliased CROSS JOIN root already
            // exposes slot 1 as a projection member.
            ApplyLeftSlots = leftSlots >= 2 || (joinType == JoinType.Cross && leftSlots == 1)
                ? JoinExpression.CreateApplyLeftSlots(applySource.Parameters[0], leftSlots)
                : null,
            Strictness = opts.Strictness ?? JoinStrictness.Default,
            IsGlobal = opts.IsGlobal,
            JoinHint = opts.JoinHint,
            TableHints = opts.TableHints
        };

        return CreateAliasJoined<TNext, TNextEntity>(create, join, null, ResolveAliasJoinBase());
    }

    /// <summary>
    /// Wraps an alias join into the caller-created <typeparamref name="TNext"/>, carrying this
    /// builder's query state (via <see cref="ApplyJoinStateTo{TOther}"/>), join chain, CTE declarations
    /// and a pre-join <c>Where</c> onto the alias projection. The generic analogue of
    /// <see cref="CreateJoined{TJoinEntity}"/>.
    /// </summary>
    private TNext CreateAliasJoined<TNext, TNextEntity>(
        Func<IDataContext, TNext> create,
        JoinExpression join,
        IReadOnlyList<CteDefinition>? rightCtes,
        QueryCommand? query)
        where TNext : EntityBuilder<TNextEntity>
    {
        // C1-analogue (issue #160): the alias-join re-root drops SourceEntityType/BindArrayJoinElement
        // through the shared state copy exactly like AliasRoot, so an ArrayJoinElement/LeftArrayJoinElement
        // receiver must fail closed here too. Positional CreateJoined is deliberately not guarded.
        EnsureReRootable();

        if (_joinIntos is { Count: > 0 })
            throw new NotSupportedException(
                "JoinInto cannot be combined with other joins on the same builder; declare JoinInto on a plain entity source only.");

        EnsureNoEagerLoadState("Join/Apply");

        var joined = create(RequireContext);
        ApplyJoinStateTo(joined, query);

        var joins = _joins is null ? new List<JoinExpression>() : new List<JoinExpression>(_joins);
        joins.Add(join);
        joined.Joins = joins;

        joined.Ctes = CteMerge.Merge(Ctes, rightCtes);
        ApplyWhereToAliasJoined(joined);
        ApplyPreAliasStateToAliasJoined(joined);
        return joined;
    }

    /// <summary>
    /// Re-bases the query state written before an alias join that is not covered by
    /// <see cref="ApplyWhereToAliasJoined{TNextEntity}"/> (<c>OrderBy</c>, <c>GroupBy</c>, <c>Having</c>,
    /// <c>PreWhere</c> and <c>Paging</c>) onto the extended alias projection, so a state applied before
    /// <c>.WithAlias</c> is not silently dropped when a join follows it. Only a preceding alias
    /// projection is handled: a plain/derived entity source's modifiers are carried by the join base
    /// (see <see cref="ResolveJoinBase"/>), exactly as on the positional path, so they are left alone.
    /// </summary>
    private void ApplyPreAliasStateToAliasJoined<TNextEntity>(EntityBuilder<TNextEntity> joined)
    {
        if (!typeof(TEntity).TryGetProjectionDimension(out _))
            return;

        // Paging has no lambda and is copied verbatim; it is not part of the join base for a projection
        // source (ResolveAliasJoinBase returns null there because the projection shape cannot be wrapped).
        joined.Paging = Paging;

        (ParameterExpression Param, Expression Body) Rebase(LambdaExpression source)
        {
            var param = Expression.Parameter(typeof(TNextEntity), source.Parameters[0].Name);
            var body = new RebaseAliasProjectionVisitor(source.Parameters[0], param, typeof(TNextEntity)).Visit(source.Body);
            return (param, body);
        }

        if (_preWhere is not null)
        {
            var (param, body) = Rebase(_preWhere);
            joined._preWhere = Expression.Lambda(body, param);
        }

        if (_having is not null)
        {
            var (param, body) = Rebase(_having);
            joined._having = Expression.Lambda<Func<TNextEntity, bool>>(body, param);
        }

        if (_group is not null)
        {
            var (param, body) = Rebase(_group);
            joined._group = Expression.Lambda(body, param);
        }

        if (_sorting is { Count: > 0 })
        {
            var sorting = new List<Sorting>(_sorting.Count);
            foreach (var key in _sorting)
            {
                if (key.SortExpression is LambdaExpression { Parameters.Count: 1 } sort)
                {
                    var (param, body) = Rebase(sort);
                    sorting.Add(new Sorting(in key, Expression.Lambda(body, param), null));
                }
                else
                {
                    sorting.Add(key);
                }
            }

            joined._sorting = sorting;
        }
    }

    /// <summary>
    /// Guards every alias re-root path (root alias via <see cref="AliasRoot{TNext,TNextEntity}"/> and
    /// alias join via <see cref="CreateAliasJoined{TNext,TNextEntity}"/>) against a
    /// <c>ArrayJoinElement</c>/<c>LeftArrayJoinElement</c> receiver (issue #160, C1). Such a source is a
    /// projection whose <c>Element</c> member is bound through <c>_bindArrayJoinElement</c>/
    /// <c>_sourceEntityType</c>: the shared join-state copy (<see cref="ApplyJoinStateTo{TOther}"/>)
    /// deliberately omits those flags, so re-rooting it would silently drop the element binding and fail
    /// later with an unrelated error. Fail closed at construction instead. Applied only to the alias
    /// re-root paths; the positional <see cref="CreateJoined{TJoinEntity}"/> path must observe the
    /// baseline behavior (R160-02′).
    /// </summary>
    private void EnsureReRootable()
    {
        if (_bindArrayJoinElement || _sourceEntityType is not null)
            throw new NotSupportedException(
                "An ArrayJoinElement/LeftArrayJoinElement source cannot be re-rooted as a named root/slot (WithAlias or an alias Join): a bound ARRAY JOIN element is carried by source flags the alias re-root cannot preserve. Apply the alias to a plain root source and reference the array join element without a named slot.");
    }

    /// <summary>
    /// Root-alias seam: re-roots a plain source builder into a caller-created
    /// builder whose projection shape names the root slot 1 lexically (for example
    /// <c>AliasProjection_A1_Order&lt;Order&gt;</c>), preserving the source's query state (physical table
    /// or derived source, CTE declarations, overrides, source options and hints). The generated
    /// <c>.WithAlias(Alias.X)</c> extension supplies <paramref name="create"/>. It is root-only: a
    /// builder that already carries a join, <c>JoinInto</c> or a projection shape is rejected, and the
    /// in-memory provider fails closed because it cannot project named aliases.
    /// </summary>
    /// <typeparam name="TNext">The generated builder type that receives the root alias.</typeparam>
    /// <typeparam name="TNextEntity">The root-alias projection type <typeparamref name="TNext"/> is built over.</typeparam>
    /// <param name="create">Creates an empty <typeparamref name="TNext"/> bound to this builder's data context.</param>
    /// <returns>A new <typeparamref name="TNext"/> carrying this builder's source state and no joins.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="create"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The in-memory provider cannot project named aliases, or the receiver is not the root source.</exception>
    public TNext AliasRoot<TNext, TNextEntity>(Func<IDataContext, TNext> create)
        where TNext : EntityBuilder<TNextEntity>
    {
        ArgumentNullException.ThrowIfNull(create);

        if (RequireContext is InMemoryDataContext)
            throw new NotSupportedException(
                "Named alias projections are not supported by the in-memory provider; run the query against a SQL provider.");

        if (_joins is { Count: > 0 } || _joinIntos is { Count: > 0 })
            throw new NotSupportedException(
                "WithAlias names the root source (slot 1) and must be applied before any Join/JoinInto.");

        if (typeof(TEntity).TryGetProjectionDimension(out _))
            throw new NotSupportedException(
                "WithAlias must be applied to a plain root source, not to a join or alias projection.");

        // C1 (issue #160): a bound ArrayJoinElement/LeftArrayJoinElement source is a projection whose
        // Element member is bound through _bindArrayJoinElement/_sourceEntityType. The shared join-state
        // copy deliberately omits those flags, so re-rooting such a source would silently drop the element
        // binding; fail closed at construction instead. Shared with the alias-join re-root path.
        EnsureReRootable();

        if (_windows is not null)
            throw new InvalidOperationException("Named windows must be declared after joins; Window cannot be combined with a later Join.");

        EnsureNoEagerLoadState("WithAlias");

        var rooted = create(RequireContext);
        ApplyJoinStateTo(rooted, Query);

        // A mapped-entity root carries no explicit FROM source (it is resolved from entity metadata by
        // the planner from the query's source type). After re-rooting, that source type is the projection,
        // which is not a registered entity, so the projection's slot 1 could not be resolved. Materialize
        // the mapped root's physical source once, without touching the planner: every other root kind
        // already carries an explicit source (table name, FromExpression or derived Query).
        if (rooted.SourceFrom is null && rooted.Query is null && string.IsNullOrEmpty(rooted.Table))
        {
            rooted.SourceFrom = RequireContext.GetFrom(_sourceEntityType ?? typeof(TEntity), null);
        }
        // A derived root source (From(builder) / From(QueryCommand<T>)) is carried as _query. After
        // re-rooting, the projection type would make ResolveJoinBase treat it as a joined projection that
        // cannot be joined again, even though the physical source is a derived query. Materialize it once
        // as an explicit derived-table FromExpression and clear _query, so the derived root is preserved
        // and aliased 't1', exactly like FromSql. The projection guard in ResolveJoinBase is not touched.
        else if (rooted.Query is not null)
        {
            rooted.SourceFrom = new FromExpression(rooted.Query);
            rooted.Query = null;
        }

        // Query state written before '.WithAlias' is typed over the plain root entity. Move every
        // entity-typed lambda (Where, OrderBy, GroupBy, Having, PreWhere) onto the projection's Item1 so
        // it keeps pointing at the same table after re-rooting; Paging carries no lambda and is copied
        // verbatim. A projection exposing Item1 is required for any of these, so fail closed instead of
        // silently dropping the state when it is missing.
        if (_condition is not null || _sorting is { Count: > 0 } || _group is not null
            || _having is not null || _preWhere is not null)
        {
            var item1 = ProjectionAliasCache.GetItem1Property(typeof(TNextEntity))
                ?? throw new NotSupportedException(
                    $"WithAlias requires the root projection '{typeof(TNextEntity)}' to derive from a Projection type exposing Item1.");

            (ParameterExpression Param, Expression Body) Rebind(LambdaExpression source)
            {
                var param = Expression.Parameter(typeof(TNextEntity), source.Parameters[0].Name);
                var body = new ReplaceTargetParameterVisitor(source.Parameters[0], Expression.Property(param, item1)).Visit(source.Body);
                return (param, body);
            }

            if (_condition is not null)
            {
                var (param, body) = Rebind(_condition);
                rooted.Condition = Expression.Lambda<Func<TNextEntity, bool>>(body, param);
            }

            if (_having is not null)
            {
                var (param, body) = Rebind(_having);
                rooted._having = Expression.Lambda<Func<TNextEntity, bool>>(body, param);
            }

            if (_group is not null)
            {
                var (param, body) = Rebind(_group);
                rooted._group = Expression.Lambda(body, param);
            }

            if (_preWhere is not null)
            {
                var (param, body) = Rebind(_preWhere);
                rooted._preWhere = Expression.Lambda(body, param);
            }

            if (_sorting is { Count: > 0 })
            {
                var sorting = new List<Sorting>(_sorting.Count);
                foreach (var key in _sorting)
                {
                    if (key.SortExpression is LambdaExpression { Parameters.Count: 1 } sort)
                    {
                        var (param, body) = Rebind(sort);
                        sorting.Add(new Sorting(in key, Expression.Lambda(body, param), null));
                    }
                    else
                    {
                        sorting.Add(key);
                    }
                }

                rooted._sorting = sorting;
            }
        }

        rooted.Paging = Paging;

        return rooted;
    }

    /// <summary>Carries join options onto <paramref name="target"/>, keeping its Tag/CommandTimeout (not join-carried).</summary>
    private void CopyHintsAndOverridesToJoined<TOther>(EntityBuilder<TOther> target)
    {
        if (_hintsAndOverrides is null && target._hintsAndOverrides is null)
            return;

        var source = _hintsAndOverrides ?? EntityBuilderHintsAndOverrides.Empty;
        var existing = target._hintsAndOverrides ?? EntityBuilderHintsAndOverrides.Empty;
        if (ReferenceEquals(source.Tag, existing.Tag) && source.CommandTimeout == existing.CommandTimeout)
            target._hintsAndOverrides = _hintsAndOverrides;
        else if (!source.HasJoinOptions && existing.Tag is null && existing.CommandTimeout is null)
            target._hintsAndOverrides = null;
        else
            target._hintsAndOverrides = source with { Tag = existing.Tag, CommandTimeout = existing.CommandTimeout };
    }

    /// <summary>
    /// Copies the query state a join builder carries onto <paramref name="target"/>, which may have a
    /// different projection type. Shared by the positional <see cref="CreateJoined{TJoinEntity}"/> and
    /// the alias <see cref="CreateAliasJoined{TNext,TNextEntity}"/> so both observe the same
    /// <c>_query</c>/<c>SourceFrom</c>/modifier propagation. Overrides are copied only when the source
    /// stayed unresolved for the planner (<paramref name="query"/> is <see langword="null"/>), mirroring
    /// the positional path.
    /// </summary>
    private void ApplyJoinStateTo<TOther>(EntityBuilder<TOther> target, QueryCommand? query)
    {
        target.Logger = Logger;
        target.Table = Table;
        target.Query = query;
        target.IsDistinct = IsDistinct;
        target.GroupingType = GroupingType;
        target.GroupingSets = GroupingSets;
        target.GroupByWithTotals = GroupByWithTotals;
        target.IsFinal = IsFinal;
        target.SampleRatio = SampleRatio;
        target.SampleOffset = SampleOffset;
        target.Ctes = Ctes;
        target.SourceFrom = SourceFrom;
        target.FilterScope = _filterScope;
        target.MappingVariant = _mappingVariant;
        CopyHintsAndOverridesToJoined(target);

        // Skip extras-only state when neither side has extras.
        if (_extras is null && target._extras is null)
            return;

        target.LimitByClause = LimitByClause;
        target.DistinctOnClause = DistinctOnClause;
        target.TableSampleClause = TableSampleClause;
        target.TemporalClause = TemporalClause;
        target.RowLockClause = RowLockClause;
        target.SourceLockClause = SourceLockClause;
        target.SettingsList = SettingsList;
        target.PreWhereCondition = PreWhereCondition;
        target.ArrayJoins = ArrayJoins;
        target.ArrayJoinKind = ArrayJoinKind;

        if (query is null)
        {
            target._tableNameOverride = _tableNameOverride;
            target._schemaOverride = _schemaOverride;
            target._databaseOverride = _databaseOverride;
            target._serverOverride = _serverOverride;
            target._tableExpression = _tableExpression;
        }
    }

    /// <summary>
    /// Moves a <c>Where</c> written before an alias join onto the alias projection. Two shapes are
    /// handled: a <c>Where</c> over a derived query source is re-rooted onto the projection's
    /// <c>Item1</c> (mirroring <see cref="ApplyWhereToJoined{TJoinEntity}"/>), while a <c>Where</c>
    /// written between two alias joins is over the previous alias projection and each of its members is
    /// mapped by slot onto the extended projection (<c>Item1</c>-&gt;<c>Item1</c>,
    /// <c>Item2</c>/<c>Buyer</c>-&gt;<c>Item2</c>), so the predicate keeps pointing at the table it named.
    /// </summary>
    private void ApplyWhereToAliasJoined<TNextEntity>(EntityBuilder<TNextEntity> joined)
    {
        if (_condition is null)
            return;

        var sourceParameter = _condition.Parameters[0];
        var param = Expression.Parameter(typeof(TNextEntity), sourceParameter.Name);

        if (sourceParameter.Type.TryGetProjectionDimension(out _))
        {
            var rebased = new RebaseAliasProjectionVisitor(sourceParameter, param, typeof(TNextEntity)).Visit(_condition.Body);
            joined.Condition = Expression.Lambda<Func<TNextEntity, bool>>(rebased, param);
            return;
        }

        // A plain entity source turned the pre-join Where into the join's base subquery; it must not be
        // applied twice. Only a genuine derived query source (already a QueryCommand) is re-rooted here.
        if (_query is null)
            return;

        var item1 = ProjectionAliasCache.GetItem1Property(typeof(TNextEntity))
            ?? throw new NotSupportedException(
                $"An alias join over a derived source requires the alias projection '{typeof(TNextEntity)}' to derive from a Projection type exposing Item1.");

        var item1Access = Expression.Property(param, item1);
        var body = new ReplaceTargetParameterVisitor(sourceParameter, item1Access).Visit(_condition.Body);
        joined.Condition = Expression.Lambda<Func<TNextEntity, bool>>(body, param);
    }

    /// <summary>
    /// Maps member accesses on a previous alias projection onto the extended projection by slot. A
    /// member's slot comes from <see cref="ProjectionAliasCache.GetMemberPosition"/> (the digits of
    /// <c>ItemN</c> or the <see cref="JoinSlotAttribute"/> of a generated alias), and the extended
    /// projection retains the same slot as <c>ItemN</c>.
    /// </summary>
    private sealed class RebaseAliasProjectionVisitor(ParameterExpression source, ParameterExpression target, Type targetType) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
            => ReferenceEquals(node, source) ? target : base.VisitParameter(node);

        protected override Expression VisitMember(MemberExpression node)
        {
            if (ReferenceEquals(node.Expression, source))
            {
                var position = ProjectionAliasCache.GetMemberPosition(node.Member);
                if (position >= 0)
                {
                    var itemName = "Item" + (position + 1).ToString(CultureInfo.InvariantCulture);
                    var targetMember = targetType.GetProperty(itemName, BindingFlags.Public | BindingFlags.Instance);
                    if (targetMember is not null && targetMember.PropertyType == node.Type)
                        return Expression.Property(target, targetMember);
                }
            }

            return base.VisitMember(node);
        }
    }

    /// <summary>
    /// Resolves the joined side of a <c>Join</c>. A builder over a raw table or CTE name (the
    /// <c>From(string)</c> / CTE shape) carries the name in <see cref="Table"/> rather than a
    /// <see cref="FromExpression"/>, so it must be turned back into a table source here; otherwise the
    /// join would fall back to entity metadata that does not exist for <see cref="TableAlias"/>.
    /// </summary>
    internal FromExpression GetJoinSource<TJoinEntity>(EntityBuilder<TJoinEntity> builder)
        => JoinSourceResolver.Resolve(RequireContext, builder);

    /// <summary>
    /// Adds an inner join to the derived <paramref name="query"/>, using
    /// <paramref name="joinCondition"/> as the <c>ON</c> predicate; only matching pairs survive.
    /// </summary>
    /// <param name="query">The derived query to join.</param>
    /// <param name="joinCondition">The join predicate over the two entities.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TEntity, TJoinEntity> Join<TJoinEntity>(QueryCommand<TJoinEntity> query, Expression<Func<TEntity, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options = null)
        => JoinCore(query, JoinType.Inner, joinCondition, options);
    /// <summary>
    /// Adds a left outer join to the derived <paramref name="query"/>: every left-hand row is kept,
    /// and right-hand columns are <c>NULL</c> when there is no match.
    /// </summary>
    /// <param name="query">The derived query to join.</param>
    /// <param name="joinCondition">The join predicate over the two entities.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TEntity, TJoinEntity> LeftJoin<TJoinEntity>(QueryCommand<TJoinEntity> query, Expression<Func<TEntity, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options = null)
        => JoinCore(query, JoinType.Left, joinCondition, options);
    /// <summary>
    /// Adds a right outer join to the derived <paramref name="query"/>: every right-hand row is kept,
    /// and left-hand columns are <c>NULL</c> when there is no match.
    /// </summary>
    /// <param name="query">The derived query to join.</param>
    /// <param name="joinCondition">The join predicate over the two entities.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TEntity, TJoinEntity> RightJoin<TJoinEntity>(QueryCommand<TJoinEntity> query, Expression<Func<TEntity, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options = null)
        => JoinCore(query, JoinType.Right, joinCondition, options);
    /// <summary>
    /// Adds a full outer join to the derived <paramref name="query"/>: unmatched rows from both sides
    /// are kept, with the other side's columns set to <c>NULL</c>.
    /// </summary>
    /// <param name="query">The derived query to join.</param>
    /// <param name="joinCondition">The join predicate over the two entities.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TEntity, TJoinEntity> FullJoin<TJoinEntity>(QueryCommand<TJoinEntity> query, Expression<Func<TEntity, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options = null)
        => JoinCore(query, JoinType.Full, joinCondition, options);
    /// <summary>
    /// Adds a cross join to the derived <paramref name="query"/>, producing the Cartesian product of
    /// the two sources; there is no <c>ON</c> condition.
    /// </summary>
    /// <param name="query">The derived query to join.</param>
    /// <param name="options">Optional per-join configuration; a cross join rejects every modifier at render time.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TEntity, TJoinEntity> CrossJoin<TJoinEntity>(QueryCommand<TJoinEntity> query, Action<JoinOptions>? options = null)
        => JoinCore(query, JoinType.Cross, null, options);
    /// <summary>Applies a derived query to every left-hand row (<c>CROSS APPLY</c>).</summary>
    public JoinedEntityBuilder<TEntity, TJoinEntity> CrossApply<TJoinEntity>(QueryCommand<TJoinEntity> query, Action<JoinOptions>? options = null)
        => JoinCore(query, JoinType.CrossApply, null, options);
    /// <summary>
    /// Applies a derived query to every left-hand row, preserving left-hand rows with an empty result
    /// (<c>OUTER APPLY</c>).
    /// </summary>
    public JoinedEntityBuilder<TEntity, TJoinEntity> OuterApply<TJoinEntity>(QueryCommand<TJoinEntity> query, Action<JoinOptions>? options = null)
        => JoinCore(query, JoinType.OuterApply, null, options);
    /// <summary>
    /// Applies a correlated derived query to every left-hand row (<c>CROSS APPLY</c> /
    /// <c>CROSS JOIN LATERAL</c>). <paramref name="source"/> receives the left-hand row, so the query
    /// it builds may reference its columns; there is no <c>ON</c> condition.
    /// <typeparam name="TJoinEntity">The element type yielded by the applied query.</typeparam>
    /// </summary>
    public JoinedEntityBuilder<TEntity, TJoinEntity> CrossApply<TJoinEntity>(Expression<Func<TEntity, QueryCommand<TJoinEntity>>> source, Action<JoinOptions>? options = null)
        => JoinApply<TJoinEntity>(source, JoinType.CrossApply, options);
    /// <summary>
    /// Applies a correlated derived query to every left-hand row, preserving left-hand rows with an
    /// empty result (<c>OUTER APPLY</c> / <c>LEFT JOIN LATERAL ... ON true</c>). <paramref name="source"/>
    /// receives the left-hand row, so the query it builds may reference its columns.
    /// <typeparam name="TJoinEntity">The element type yielded by the applied query.</typeparam>
    /// </summary>
    public JoinedEntityBuilder<TEntity, TJoinEntity> OuterApply<TJoinEntity>(Expression<Func<TEntity, QueryCommand<TJoinEntity>>> source, Action<JoinOptions>? options = null)
        => JoinApply<TJoinEntity>(source, JoinType.OuterApply, options);
    /// <summary>
    /// Applies a correlated derived query to every left-hand row (<c>CROSS APPLY</c> /
    /// <c>CROSS JOIN LATERAL</c>). <paramref name="source"/> receives the left-hand row, so the query
    /// it builds may reference its columns; there is no <c>ON</c> condition.
    /// <typeparam name="TJoinEntity">The element type yielded by the applied query.</typeparam>
    /// </summary>
    public JoinedEntityBuilder<TEntity, TJoinEntity> CrossApply<TJoinEntity>(Expression<Func<TEntity, EntityBuilder<TJoinEntity>>> source, Action<JoinOptions>? options = null)
        => JoinApply<TJoinEntity>(source, JoinType.CrossApply, options);
    /// <summary>
    /// Applies a correlated derived query to every left-hand row, preserving left-hand rows with an
    /// empty result (<c>OUTER APPLY</c> / <c>LEFT JOIN LATERAL ... ON true</c>). <paramref name="source"/>
    /// receives the left-hand row, so the query it builds may reference its columns.
    /// <typeparam name="TJoinEntity">The element type yielded by the applied query.</typeparam>
    /// </summary>
    public JoinedEntityBuilder<TEntity, TJoinEntity> OuterApply<TJoinEntity>(Expression<Func<TEntity, EntityBuilder<TJoinEntity>>> source, Action<JoinOptions>? options = null)
        => JoinApply<TJoinEntity>(source, JoinType.OuterApply, options);
    internal JoinedEntityBuilder<TEntity, TJoinEntity> JoinApply<TJoinEntity>(LambdaExpression source, JoinType joinType, Action<JoinOptions>? options = null)
    {
        // A projection-shaped receiver (a join chain) must use the flat transition declared on the
        // joined builder: this member would nest the projection as the result's Item1. At exactly eight
        // sources the same check is the positional ninth-source boundary (issue #324).
        if (typeof(TEntity).TryGetProjectionDimension(out var projectionDimension))
            throw new NotSupportedException(projectionDimension >= MaxJoinedSources
                ? JoinedSourceCapMessage
                : JoinProjectionApplyMessage);

        if (RequireContext is InMemoryDataContext)
            throw new NotSupportedException(joinType == JoinType.Cross
                ? "A correlated CROSS JOIN over a table-valued function is supported only by SQLite."
                : "A correlated CROSS/OUTER APPLY source is not supported by the in-memory provider; run the query against a SQL provider.");

        if (_windows is not null)
            throw new InvalidOperationException("Named windows must be declared after joins; Window cannot be combined with a later Join.");

        var opts = new JoinOptions();
        options?.Invoke(opts);

        QueryCommand? queryBase = ResolveJoinBase();

        // A runtime table-valued-function body (row => Db.MyTvf(row.Id)) is not a derived query: it is
        // lowered to the shared table-function source, keeping the outer row in the expression so the
        // correlated argument renders as a column reference. Derived-query bodies keep the old path.
        LambdaExpression applySource;
        if (SourceExpressionLowerer.TryCreateCorrelatedTvfApply<TJoinEntity>(source, RequireContext, out var tvfApplySource))
        {
            applySource = tvfApplySource;
        }
        else
        {
            if (joinType == JoinType.Cross)
                throw new NotSupportedException("A correlated CROSS JOIN requires a direct runtime table-valued-function factory call.");

            // A composed table-valued-function body (a factory call followed by builder operations) is
            // refused by name here, before the conversion below can only report a type-coercion failure.
            SourceExpressionLowerer.EnsureSupportedCorrelatedApplyBody(source, "a single-entity receiver");
            var body = source.Body.Type == typeof(QueryCommand) ? source.Body : Expression.Convert(source.Body, typeof(QueryCommand));
            applySource = Expression.Lambda(body, source.Parameters);
        }

        var joined = CreateJoined<TJoinEntity>(new JoinExpression(null, joinType)
        {
            From = JoinSourceLock.Apply(new FromExpression(typeof(TJoinEntity)), opts),
            EntityType = typeof(TJoinEntity),
            ApplySource = applySource,
            Strictness = opts.Strictness ?? JoinStrictness.Default,
            IsGlobal = opts.IsGlobal,
            JoinHint = opts.JoinHint,
            TableHints = opts.TableHints
        }, queryBase);
        ApplyWhereToJoined(joined);
        return joined;
    }
    private const int MaxJoinedSources = 8;
    private const string JoinedSourceCapMessage =
        "A correlated CROSS/OUTER APPLY after joins supports at most 8 total sources (7 preceding sources plus the applied source); a ninth positional source is not supported. Use the alias API or express the extra source inside the applied query.";
    private const string JoinProjectionApplyMessage =
        "A correlated CROSS/OUTER APPLY over a join projection needs the flat transition declared on the joined builder (JoinedEntityBuilder<T1, ..., Tn>): the inherited single-entity member would nest the projection as the result's first item.";
    /// <summary>
    /// Shared construction seam for the correlated APPLY-after-join transitions. It
    /// validates the receiver once, stores the user lambda as <see cref="JoinExpression.ApplySource"/>
    /// without compiling or evaluating it, constructs the caller's <em>flat</em>
    /// <typeparamref name="TNext"/> and carries the complete join state through
    /// <see cref="ApplyJoinStateTo{TOther}"/>, then copies the receiver's ordered joins and appends the
    /// new APPLY exactly once (a copy, never the parent list by reference).
    /// </summary>
    /// <typeparam name="TNext">The flat joined builder type the caller's factory creates.</typeparam>
    /// <typeparam name="TNextEntity">The flat projection type <typeparamref name="TNext"/> is built over.</typeparam>
    /// <typeparam name="TAppliedEntity">The element type yielded by the applied source.</typeparam>
    /// <param name="source">The correlated source lambda; stored, not executed here.</param>
    /// <param name="joinType"><see cref="JoinType.CrossApply"/> or <see cref="JoinType.OuterApply"/>.</param>
    /// <param name="options">Optional per-apply configuration, invoked immediately like every other join surface.</param>
    /// <param name="create">Creates an empty flat builder bound to this builder's data context.</param>
    /// <returns>A flat joined builder over the receiver's slots plus the applied source.</returns>
    internal TNext ApplyCorrelatedJoin<TNext, TNextEntity, TAppliedEntity>(
        LambdaExpression source,
        JoinType joinType,
        Action<JoinOptions>? options,
        Func<IDataContext, JoinExpression, TNext> create)
        where TNext : EntityBuilder<TNextEntity>
    {
        ArgumentNullException.ThrowIfNull(create);
        ArgumentNullException.ThrowIfNull(source);

        // Exact flat dimension eight plus one APPLY would be a ninth source. Refuse before building
        // anything, so no SQL is assembled and the user lambda is never executed.
        if (typeof(TEntity).TryGetProjectionDimension(out var leftDimension) && leftDimension >= MaxJoinedSources)
            throw new NotSupportedException(JoinedSourceCapMessage);

        if (RequireContext is InMemoryDataContext)
            throw new NotSupportedException(joinType == JoinType.Cross
                ? "A correlated CROSS JOIN over a table-valued function is supported only by SQLite."
                : "A correlated CROSS/OUTER APPLY source is not supported by the in-memory provider; run the query against a SQL provider.");

        if (_windows is not null)
            throw new InvalidOperationException("Named windows must be declared after joins; Window cannot be combined with a later Join.");

        if (_joinIntos is { Count: > 0 })
            throw new NotSupportedException(
                "JoinInto cannot be combined with other joins on the same builder; declare JoinInto on a plain entity source only.");

        EnsureNoEagerLoadState("Join/Apply");

        var opts = new JoinOptions();
        options?.Invoke(opts);

        // A runtime table-valued-function body (row => Db.MyTvf(row.Id)) is not a derived query: it is
        // lowered to the shared table-function source, keeping the outer row in the expression so the
        // correlated argument renders as a column reference. Derived-query bodies keep the old path.
        // This mirrors JoinApply, so the flat joined-receiver transition accepts the same sources.
        LambdaExpression applySource;
        if (SourceExpressionLowerer.TryCreateCorrelatedTvfApply<TAppliedEntity>(source, RequireContext, out var tvfApplySource))
        {
            applySource = tvfApplySource;
        }
        else
        {
            if (joinType == JoinType.Cross)
                throw new NotSupportedException("A correlated CROSS JOIN requires a direct runtime table-valued-function factory call.");

            // A composed table-valued-function body (a factory call followed by builder operations) is
            // refused by name here, before the conversion below can only report a type-coercion failure.
            SourceExpressionLowerer.EnsureSupportedCorrelatedApplyBody(source, "a joined receiver");
            var body = source.Body.Type == typeof(QueryCommand) ? source.Body : Expression.Convert(source.Body, typeof(QueryCommand));
            applySource = Expression.Lambda(body, source.Parameters);
        }

        var join = new JoinExpression(null, joinType)
        {
            From = JoinSourceLock.Apply(new FromExpression(typeof(TAppliedEntity)), opts),
            EntityType = typeof(TAppliedEntity),
            ApplySource = applySource,
            // Binding metadata is recorded before any evaluation: slot 1 is the FROM source and each
            // following slot one of the preceding ordered joins. Preparation rebuilds this list from the
            // command's actual FROM-plus-preceding-joins prefix (QueryPreparer.PrepareJoin).
            ApplyLeftSlots = leftDimension >= 2
                ? JoinExpression.CreateApplyLeftSlots(applySource.Parameters[0], leftDimension)
                : null,
            Strictness = opts.Strictness ?? JoinStrictness.Default,
            IsGlobal = opts.IsGlobal,
            JoinHint = opts.JoinHint,
            TableHints = opts.TableHints
        };

        var joined = create(RequireContext, join);
        ApplyJoinStateTo(joined, Query);

        // Copy the receiver's ordered joins, then append the new APPLY exactly once. The list is copied,
        // never aliased: a provider extension mutates a builder's own join list in place.
        var joins = _joins is null ? new List<JoinExpression>() : new List<JoinExpression>(_joins);
        joins.Add(join);
        joined.Joins = joins;

        ApplyConditionToCorrelatedJoined(joined);
        return joined;
    }
    /// <summary>
    /// Carries a <c>Where</c> written before a correlated APPLY onto the flat extended projection. A
    /// projection predicate keeps its slot (<c>p.ItemN</c> becomes <c>q.ItemN</c>), while a plain source
    /// predicate is re-rooted onto the new projection's <c>Item1</c>, mirroring the derived-source
    /// re-root of <see cref="ApplyWhereToJoined{TJoinEntity}"/>.
    /// </summary>
    private void ApplyConditionToCorrelatedJoined<TNextEntity>(EntityBuilder<TNextEntity> joined)
    {
        if (_condition is null)
            return;

        var sourceParameter = _condition.Parameters[0];
        var parameter = Expression.Parameter(typeof(TNextEntity), sourceParameter.Name);

        if (sourceParameter.Type.TryGetProjectionDimension(out _))
        {
            var rebased = new RebaseAliasProjectionVisitor(sourceParameter, parameter, typeof(TNextEntity)).Visit(_condition.Body);
            joined.Condition = Expression.Lambda<Func<TNextEntity, bool>>(rebased, parameter);
            return;
        }

        var item1 = ProjectionAliasCache.GetItem1Property(typeof(TNextEntity))
            ?? throw new NotSupportedException(
                $"A correlated APPLY after a derived source requires the projection '{typeof(TNextEntity)}' to expose Item1.");
        var item1Access = Expression.Property(parameter, item1);
        var body = new ReplaceTargetParameterVisitor(sourceParameter, item1Access).Visit(_condition.Body);
        joined.Condition = Expression.Lambda<Func<TNextEntity, bool>>(body, parameter);
    }
    /// <summary>
    /// Wraps a join into a <see cref="JoinedEntityBuilder{TEntity, TJoinEntity}"/>, carrying this
    /// builder's query modifiers (table, grouping, limits, hints, ...) onto the joined builder. Shared
    /// by the join and apply variants so they stay in sync.
    /// </summary>
    private JoinedEntityBuilder<TEntity, TJoinEntity> CreateJoined<TJoinEntity>(JoinExpression join, QueryCommand? query)
    {
        if (_joinIntos is { Count: > 0 })
            throw new NotSupportedException(
                "JoinInto cannot be combined with other joins on the same builder; declare JoinInto on a plain entity source only.");

        // A positional Join/Apply applied to a projection-shaped builder (a generated alias-join
        // builder, or any other source whose entity is a join projection) would nest that projection
        // as the result's Item1. The planner resolves the physical primary table from Item1, so a
        // nested projection cannot be mapped to a table and only fails later with a confusing
        // BuildSqlCommandException. Fail closed here, at construction, with an actionable message.
        // A derived query (query is not null) keeps its own resolution path and is unaffected.
        if (query is null && typeof(TEntity).TryGetProjectionDimension(out _))
            throw new NotSupportedException(
                "A positional Join/Apply cannot follow an alias Join: the alias projection cannot be nested as the joined source. Keep the chain alias-based, or use positional joins without aliases.");

        EnsureNoEagerLoadState("Join/Apply");

        var cb = new JoinedEntityBuilder<TEntity, TJoinEntity>(RequireContext, join);
        ApplyJoinStateTo(cb, query);
        return cb;
    }
    internal JoinedEntityBuilder<TEntity, TJoinEntity> JoinCore<TJoinEntity>(QueryCommand<TJoinEntity> query, JoinType joinType, LambdaExpression? joinCondition, Action<JoinOptions>? options = null)
    {
        if (_windows is not null)
            throw new InvalidOperationException("Named windows must be declared after joins; Window cannot be combined with a later Join.");

        var opts = new JoinOptions();
        options?.Invoke(opts);

        QueryCommand? queryBase = ResolveJoinBase();

        var joined = CreateJoined<TJoinEntity>(new JoinExpression(joinCondition, joinType)
        {
            From = JoinSourceLock.Apply(new FromExpression(query), opts),
            EntityType = joinCondition is null ? typeof(TJoinEntity) : null,
            Strictness = opts.Strictness ?? JoinStrictness.Default,
            IsGlobal = opts.IsGlobal,
            JoinHint = opts.JoinHint,
            TableHints = opts.TableHints
        }, queryBase);
        ApplyWhereToJoined(joined);
        return joined;
    }
    /// <summary>
    /// Resolves the left-hand command a <c>Join</c>/<c>Apply</c> builds on. A derived query
    /// (<c>From(query)</c>) is used directly as the join source: wrapping it in an extra subquery would
    /// hide its projection, and an anonymous projection has no entity metadata to fall back on. Only a
    /// <c>Where</c> may precede the join (it is carried onto the projection by
    /// <see cref="ApplyWhereToJoined{TJoinEntity}"/>); any other modifier must be moved into the derived
    /// query, because relocating it past the join would change the semantics.
    /// </summary>
    private QueryCommand? ResolveJoinBase()
    {
        if (_query is null)
        {
            if (_condition is null)
                return null;

            // #541 U5: a Where-only builder whose condition carries a correlated subquery keeps
            // its condition on the joined projection (re-rooted by ApplyWhereToJoined) instead of
            // wrapping it in a derived base subquery: the subquery's registry markers and outer
            // references are registered while preparing that base and do not resolve against the
            // joined root (the render crashes resolving them). Alias-projection builders keep the
            // derived-base shape (their Where handling is ApplyWhereToAliasJoined's).
            if (!typeof(TEntity).TryGetProjectionDimension(out _)
                && HasNoNonWhereModifiers()
                && ConditionContainsSubquery(_condition))
                return null;

            return ToCommand();
        }

        if (RequireContext is InMemoryDataContext)
            throw new NotSupportedException(
                "A derived query as the primary FROM source cannot be joined by the in-memory provider.");

        // A projection source can be joined only once when it is the primary FROM source (its shape
        // cannot be reconstructed). An alias join chain already carries its joins and reconstructs the
        // extended projection explicitly, so a further alias join over it is valid.
        if (typeof(TEntity).TryGetProjectionDimension(out _) && _joins is not { Count: > 0 })
            throw new NotSupportedException(
                "A derived query as the primary FROM source can be joined only once; add further joins to the derived query instead.");

        if (HasNoNonWhereModifiers())
            return _query;

        throw new NotSupportedException(
            "A derived query as the primary FROM source supports only a Where clause before Join; put OrderBy/GroupBy/Distinct and other modifiers into the derived query.");
    }

    /// <summary>
    /// Resolves the base command for an alias join. A <c>Where</c> written between two alias joins is
    /// over the previous alias projection and is moved onto the extended projection by
    /// <see cref="ApplyWhereToAliasJoined{TNextEntity}"/>; wrapping it into a derived subquery would make
    /// the second join's condition reference the previous projection shape instead. Everything else
    /// keeps the positional behavior.
    /// </summary>
    private QueryCommand? ResolveAliasJoinBase()
    {
        if (_query is null && _condition is not null && _condition.Parameters[0].Type.TryGetProjectionDimension(out _))
            return null;

        return ResolveJoinBase();
    }
    /// <summary>
    /// True when no builder modifier other than <c>Where</c> is set. Such a modifier would be relocated
    /// past the join by <c>CreateJoined</c>, changing the query's semantics, so it must be rejected
    /// instead of being silently applied on the joined projection.
    /// </summary>
    private bool HasNoNonWhereModifiers()
        => !IsDistinct && !IsFinal && SampleRatio is null && SampleOffset == 0
        && _group is null && _having is null && _sorting is null && _preWhere is null
        && _arrayJoins is null && _windows is null && _limitBy is null && _distinctOn is null
        && _tablesample is null && _temporal is null && _rowLock is null && _sourceLock is null && _settings is null
        && Paging.IsEmpty;
    /// <summary>
    /// Moves a <c>Where</c> written before the join onto the joined projection: the derived source
    /// becomes the projected item 1, so <c>d =&gt; d.X</c> is rewritten to <c>p =&gt; p.Item1.X</c> and
    /// resolved by the ordinary projection-column machinery. Only the exact lambda parameter is
    /// replaced (not every parameter of the same type), so a nested lambda over the same type keeps
    /// referring to its own parameter.
    /// </summary>
    private void ApplyWhereToJoined<TJoinEntity>(JoinedEntityBuilder<TEntity, TJoinEntity> joined)
    {
        if (_condition is null)
            return;

        // A plain-entity pre-join Where normally becomes the derived base subquery (its
        // condition already lives there); only re-root it when no derived base carries it —
        // the derived-source case above and the #541 U5 subquery case in ResolveJoinBase.
        if (_query is null && joined.Query is not null)
            return;

        var param = Expression.Parameter(typeof(Projection<TEntity, TJoinEntity>), _condition.Parameters[0].Name);
        var item1Property = typeof(Projection<TEntity, TJoinEntity>).GetProperty(nameof(Projection<TEntity, TJoinEntity>.Item1))!;
        var item1 = Expression.Property(param, item1Property);
        var body = new ReplaceTargetParameterVisitor(_condition.Parameters[0], item1).Visit(_condition.Body);
        joined.Condition = Expression.Lambda<Func<Projection<TEntity, TJoinEntity>, bool>>(body, param);
    }
    /// <summary>
    /// True when the condition lambda calls a subquery surface: a <c>SqlFunctions.Sql</c> built-in
    /// (<c>exists</c> and siblings) or a builder terminal/receiver call (scalar subquery terminals
    /// such as <c>First()</c> over a subquery builder). Used only to choose the joined-projection
    /// carry path in <see cref="ResolveJoinBase"/>; ordinary predicate method calls do not match.
    /// </summary>
    private static bool ConditionContainsSubquery(LambdaExpression condition)
    {
        var finder = new SubqueryCallFinder();
        finder.Visit(condition.Body);
        return finder.Found;
    }

    private sealed class SubqueryCallFinder : ExpressionVisitor
    {
        public bool Found { get; private set; }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            var declaring = node.Method.DeclaringType;
            if (declaring is not null
                && declaring.Name == "Sql"
                && declaring.DeclaringType == typeof(SqlFunctions))
                Found = true;
            else if (IsBuilderType(node.Object?.Type)
                || (node.Object is null && node.Arguments.Count > 0 && IsBuilderType(node.Arguments[0].Type)))
                Found = true;

            return base.VisitMethodCall(node);
        }

        private static bool IsBuilderType(Type? type)
            => type is { IsGenericType: true }
                && type.GetGenericTypeDefinition().Name.StartsWith("EntityBuilder", StringComparison.Ordinal);
    }

    /// <summary>
    /// Replaces one specific parameter node (by reference) inside an expression, leaving parameters of
    /// the same type untouched.
    /// </summary>
    private sealed class ReplaceTargetParameterVisitor(ParameterExpression target, Expression replacement) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
            => ReferenceEquals(node, target) ? replacement : base.VisitParameter(node);
    }
    /// <summary>
    /// Groups rows by <paramref name="exp"/>, a single column or an anonymous type/DTO keying on
    /// several columns.
    /// </summary>
    /// <typeparam name="TResult">The grouping key type.</typeparam>
    /// <param name="exp">The grouping key selector.</param>
    /// <returns>A builder with the grouping applied.</returns>
    public EntityBuilder<TEntity> GroupBy<TResult>(Expression<Func<TEntity, TResult>> exp)
    {
        var b = Clone();

        b._group = exp;

        return b;
    }
    /// <summary>
    /// Groups by <c>ROLLUP (columns)</c>: the grouped rows plus every prefix subtotal and the grand
    /// total. Requires a dialect that supports it (see <see cref="ISqlDialect.SupportsRollup"/>).
    /// </summary>
    public EntityBuilder<TEntity> GroupByRollup<TResult>(Expression<Func<TEntity, TResult>> exp)
    {
        var b = Clone();

        b._group = exp;
        b.GroupingType = GroupingType.Rollup;

        return b;
    }
    /// <summary>
    /// Groups by <c>CUBE (columns)</c>: the grouped rows plus every combination subtotal. Requires a
    /// dialect that supports it (see <see cref="ISqlDialect.SupportsCube"/>).
    /// </summary>
    public EntityBuilder<TEntity> GroupByCube<TResult>(Expression<Func<TEntity, TResult>> exp)
    {
        var b = Clone();

        b._group = exp;
        b.GroupingType = GroupingType.Cube;

        return b;
    }
    /// <summary>
    /// Groups by an explicit list of grouping sets, e.g. <c>GROUP BY GROUPING SETS ((a, b), (a), ())</c>.
    /// <paramref name="exp"/> declares the full grouping list (an anonymous type / DTO) and each entry of
    /// <paramref name="sets"/> is a set of 0-based indices into that list; an empty set produces the
    /// grand total. Requires a dialect that supports it (see
    /// <see cref="ISqlDialect.SupportsGroupingSets"/>).
    /// </summary>
    public EntityBuilder<TEntity> GroupByGroupingSets<TResult>(Expression<Func<TEntity, TResult>> exp, params int[][] sets)
    {
        var b = Clone();

        b._group = exp;
        b.GroupingType = GroupingType.GroupingSets;
        b.GroupingSets = sets is { Length: > 0 } ? sets : null;

        return b;
    }
    /// <summary>
    /// Attaches hints to every physical table in the query's scope: on SQL Server each table (the
    /// primary source and every joined table) gets a <c>WITH (hint, ...)</c> suffix; on
    /// PostgreSQL/MySQL/MariaDB the hints are folded into the statement-level <c>/*+ ... */</c> comment.
    /// A dialect that supports neither rejects the command with <see cref="NotSupportedException"/>.
    /// The hints are emitted verbatim, so only use trusted values.
    /// </summary>
    /// <param name="hints">The hint texts; at least one non-empty.</param>
    /// <returns>A builder with the tables-in-scope hints applied.</returns>
    /// <exception cref="ArgumentException">No non-empty hint was supplied.</exception>
    public EntityBuilder<TEntity> WithTablesInScopeHint(params string[] hints)
    {
        var names = hints is { Length: > 0 }
            ? hints.Where(h => !string.IsNullOrWhiteSpace(h)).ToArray()
            : [];

        if (names.Length == 0)
            throw new ArgumentException("A tables-in-scope hint must be a non-empty string.", nameof(hints));

        var b = Clone();
        b.TablesInScopeHints = names;
        return b;
    }
    /// <summary>
    /// Overrides identifier quoting for the commands this builder creates: when
    /// <paramref name="value"/> is <c>true</c>, physical table and column names are quoted with the
    /// provider's delimiter (<c>"id"</c> on PostgreSQL/SQLite, <c>[id]</c> on SQL Server,
    /// `` `id` `` on MySQL/MariaDB/ClickHouse); when <c>false</c>, names are emitted verbatim.
    /// Without a call the command inherits the context default set with
    /// <c>DataContextBuilder.UseQuotedIdentifiers</c>.
    /// </summary>
    public EntityBuilder<TEntity> WithQuotedIdentifiers(bool value = true)
    {
        var b = Clone();

        b.QuoteIdentifiers = value;

        return b;
    }
    /// <summary>
    /// Overrides the naming convention applied to auto-derived table/column names for the commands
    /// this builder creates (see <c>DataContextBuilder.UseNamingConvention</c> for the context default).
    /// </summary>
    public EntityBuilder<TEntity> WithNamingConvention(INamingConvention? convention)
    {
        var b = Clone();

        b.NamingConvention = convention;

        return b;
    }
    /// <summary>
    /// Overrides the letter case in which the SQL keywords of the commands this builder creates are
    /// emitted (see <c>DataContextBuilder.UseKeywordCase</c> for the context default).
    /// <see cref="KeywordCase.Upper"/> renders <c>SELECT ... FROM ...</c>; identifiers, string literals,
    /// function names, type names and raw SQL are never affected.
    /// </summary>
    /// <param name="keywordCase">The keyword case to apply.</param>
    /// <returns>A builder with the override applied.</returns>
    public EntityBuilder<TEntity> WithKeywordCase(KeywordCase keywordCase = global::NextORM.Core.KeywordCase.Upper)
    {
        var b = Clone();

        b.KeywordCase = keywordCase;

        return b;
    }
    /// <summary>
    /// Convenience form of <see cref="WithKeywordCase"/>: enables (<paramref name="value"/> is
    /// <see langword="true"/>) or disables upper-case SQL keywords for the commands this builder creates.
    /// </summary>
    /// <param name="value"><see langword="true"/> to emit keywords in upper case; otherwise lower case.</param>
    /// <returns>A builder with the override applied.</returns>
    public EntityBuilder<TEntity> WithUppercaseKeywords(bool value = true)
        => WithKeywordCase(value ? global::NextORM.Core.KeywordCase.Upper : global::NextORM.Core.KeywordCase.Lower);
    /// <summary>
    /// Attaches a query tag to the commands this builder creates. The tag is rendered as a block comment
    /// (<c>/* tag */</c>) immediately after the <c>SELECT</c> keyword on every SQL provider, so the
    /// statement is identifiable in logs, profilers and server-side query stores. It is not an optimizer
    /// hint (use <see cref="QueryCommand{TResult}.Hint(System.String[])"/> for that). Passing a new tag
    /// returns a new builder; <c>null</c> or an empty string clears it. The tag is part of the plan key.
    /// </summary>
    /// <param name="tag">The tag text to render, or <c>null</c> to clear the tag.</param>
    /// <returns>A builder with the tag applied.</returns>
    public EntityBuilder<TEntity> WithTag(string? tag)
    {
        var b = Clone();

        b.Tag = string.IsNullOrEmpty(tag) ? null : tag;

        return b;
    }
    /// <summary>
    /// Overrides the command timeout in seconds for the commands this builder creates: it takes
    /// precedence over the context default set with <c>DataContextBuilder.UseCommandTimeout</c>. A value
    /// of zero or less means the provider default. The override is part of the plan-cache key, so two
    /// otherwise identical queries with different timeouts do not share a cached command.
    /// </summary>
    /// <param name="seconds">The command timeout in seconds; zero or less uses the provider default.</param>
    /// <returns>A builder with the override applied.</returns>
    public EntityBuilder<TEntity> WithCommandTimeout(int seconds)
    {
        var b = Clone();

        b.CommandTimeout = seconds > 0 ? seconds : null;

        return b;
    }
    /// <summary>
    /// Overrides the physical table name of the primary source for this query only, for example
    /// <c>From&lt;IOrder&gt;().WithTableName("orders_archive")</c>. The mapped entity (and its columns) is
    /// unchanged, and other queries are unaffected. The name is emitted verbatim, or quoted when
    /// identifier quoting is enabled (see <see cref="WithQuotedIdentifiers"/>).
    /// </summary>
    /// <param name="name">The table name to render instead of the mapped one.</param>
    /// <returns>A builder with the override applied.</returns>
    public EntityBuilder<TEntity> WithTableName(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        EnsureSqlSourceOverride();

        var b = Clone();
        b._tableNameOverride = name;
        return b;
    }
    /// <summary>
    /// Qualifies the primary table with <paramref name="schema"/> for this query only, for example
    /// <c>From&lt;IOrder&gt;().WithSchema("sales")</c> rendering <c>sales.orders</c>. Requires a provider
    /// that can render a schema qualifier (see <see cref="ISqlDialect.MakeQualifiedTableName"/>).
    /// </summary>
    /// <param name="schema">The schema name to render before the table.</param>
    /// <returns>A builder with the override applied.</returns>
    public EntityBuilder<TEntity> WithSchema(string schema)
    {
        ArgumentException.ThrowIfNullOrEmpty(schema);
        EnsureSqlSourceOverride();

        var b = Clone();
        b._schemaOverride = schema;
        return b;
    }
    /// <summary>
    /// Qualifies the primary table with <paramref name="database"/> for this query only
    /// (<c>database.schema.table</c> on SQL Server, <c>database.table</c> on MySQL/MariaDB/ClickHouse,
    /// an attached database on SQLite). Requires a provider that opted into
    /// <see cref="ISqlDialect.SupportsCrossDatabase"/>.
    /// </summary>
    /// <param name="database">The database name to render before the table.</param>
    /// <returns>A builder with the override applied.</returns>
    public EntityBuilder<TEntity> WithDatabase(string database)
    {
        ArgumentException.ThrowIfNullOrEmpty(database);
        EnsureSqlSourceOverride();

        var b = Clone();
        b._databaseOverride = database;
        return b;
    }
    /// <summary>
    /// Qualifies the primary table with a linked <paramref name="server"/> for this query only
    /// (<c>server.database.schema.table</c>). Only SQL Server opted into
    /// <see cref="ISqlDialect.SupportsLinkedServer"/>; every other provider rejects the override with
    /// <see cref="NotSupportedException"/>.
    /// </summary>
    /// <param name="server">The linked server name to render before the table.</param>
    /// <returns>A builder with the override applied.</returns>
    public EntityBuilder<TEntity> WithServer(string server)
    {
        ArgumentException.ThrowIfNullOrEmpty(server);
        EnsureSqlSourceOverride();

        var b = Clone();
        b._serverOverride = server;
        return b;
    }
    /// <summary>
    /// Replaces the primary table access with the raw SQL <paramref name="sql"/> rendered as a derived
    /// source (<c>(sql) AS alias</c>) for this query only. The mapped entity's columns are read from the
    /// expression's result set. The fragment is emitted verbatim, so pass only trusted SQL (the caller
    /// owns validity and injection safety, as with <c>WithSql</c>). Cannot be combined with a
    /// table-name/schema/database/server override. SQL providers only.
    /// </summary>
    /// <param name="sql">The raw SQL expression to use as the table source.</param>
    /// <returns>A builder with the source replaced.</returns>
    public EntityBuilder<TEntity> WithTableExpression(string sql)
    {
        ArgumentException.ThrowIfNullOrEmpty(sql);
        EnsureSqlSourceOverride();

        var b = Clone();
        b._tableExpression = sql;
        return b;
    }

    /// <summary>
    /// Whether any per-query source override has been set on this builder.
    /// </summary>
    private bool HasSourceOverride => _tableNameOverride is not null || _schemaOverride is not null
        || _databaseOverride is not null || _serverOverride is not null || _tableExpression is not null;

    /// <summary>
    /// Rejects a source override eagerly on the in-memory provider, which has no SQL source to rewrite.
    /// The source-kind check (a physical table/entity is required) happens later in
    /// <see cref="ResolvePhysicalSource"/>.
    /// </summary>
    private void EnsureSqlSourceOverride()
    {
        if (RequireContext is InMemoryDataContext)
            throw new NotSupportedException("Per-query source overrides are not supported by the in-memory provider; run the query against a SQL provider.");
    }

    /// <summary>
    /// Resolves the command's primary source, applying the per-query overrides when any are set. Without
    /// an override the resolution is unchanged: an explicit source is used as-is, otherwise the command
    /// leaves <c>From</c> for the planner to resolve from entity metadata.
    /// </summary>
    internal FromExpression? ResolveSource()
    {
        if (_dataProvider is null)
            _ = RequireContext; // an unbound source chain has no entity metadata to fall back to

        if (!HasSourceOverride)
        {
            if (_query is not null) return new FromExpression(_query) { SubQueryHint = _subQueryHint };
            if (_from is not null)
                return _subQueryHint is null || _from.SubQuery is null
                    ? _from
                    : new FromExpression(_from.SubQuery) { SubQueryHint = _subQueryHint };
            return !string.IsNullOrEmpty(_table) ? new FromExpression(_table) { IsExplicitTableSource = true } : null;
        }

        if (_tableExpression is not null)
        {
            if (_tableNameOverride is not null || _schemaOverride is not null || _databaseOverride is not null || _serverOverride is not null)
                throw new InvalidOperationException("WithTableExpression cannot be combined with a table-name, schema, database or server override.");

            return ResolvePhysicalSource().WithOverrides(null, null, null, null, _tableExpression);
        }

        return ResolvePhysicalSource().WithOverrides(_tableNameOverride, _schemaOverride, _databaseOverride, _serverOverride, null);
    }

    /// <summary>
    /// Resolves the physical-table base a qualification/table-expression override applies to. Only a
    /// mapped entity, an explicit table name or an explicit physical <see cref="FromExpression"/> can
    /// carry one; a derived query, subquery, table-valued function or pivot is rejected.
    /// </summary>
    private FromExpression ResolvePhysicalSource()
    {
        if (_query is not null || (_from is not null && string.IsNullOrEmpty(_from.Table)))
            throw new NotSupportedException("A per-query source override can only be applied to a physical table or mapped-entity source, not a derived query, subquery, table-valued function or pivot.");

        if (_from is not null)
            return _from;

        if (!string.IsNullOrEmpty(_table))
            return new FromExpression(_table) { IsExplicitTableSource = true };

        var t = _sourceEntityType ?? typeof(TEntity);
        if (DataContextCache.Metadata.TryGetValue(t, out var entity) && !string.IsNullOrEmpty(entity.TableName))
            return new FromExpression(entity.TableName, schema: null, entity.IsTableNameAuto, t.IsInterface);

        throw new BuildSqlCommandException(
            $"Table name is not registered for type {t}. Materialize the entity first (for example with {nameof(DataContextExtensions.From)}<{t.Name}>()) so its metadata is registered.");
    }
    /// <summary>
    /// Adds <paramref name="condition"/> to the HAVING clause, which filters grouped rows. A repeated
    /// call combines the predicates with <c>and</c>.
    /// </summary>
    /// <param name="condition">The predicate each group must satisfy.</param>
    /// <returns>A builder with the added predicate.</returns>
    public EntityBuilder<TEntity> Having(Expression<Func<TEntity, bool>> condition)
    {
        var b = Clone();
        if (_having is not null && condition is not null)
        {
            var replVisitor = new ReplaceParameterExpressionVisitor(_having.Parameters[0]);
            var newBody = Expression.AndAlso(_having.Body, replVisitor.Visit(condition.Body));
            b._having = Expression.Lambda<Func<TEntity, bool>>(newBody, _having.Parameters[0]);
        }
        else
            b._having = condition;

        return b;
    }
    /// <summary>
    /// Adds an ordering key. Repeated calls append keys, so the existing order is preserved.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <param name="direction">Ascending or descending.</param>
    /// <returns>A builder with the added ordering key.</returns>
    public EntityBuilder<TEntity> OrderBy(Expression<Func<TEntity, object?>> orderExp, OrderDirection direction)
    {
        if (orderExp is null) throw new ArgumentNullException(nameof(orderExp));
        // Expand composite selectors (anonymous type / ValueTuple / Tuple / MemberInit) into one
        // Sorting per member in declaration/binding order before any clone or state change, so a
        // non-expandable composite shape fails closed with a NotSupportedException before SQL.
        var keys = BuildSortKeys(orderExp, direction, NullsPosition.Default, SortComparison.Default);
        var b = Clone();
        // _sorting is shared with the parent/siblings after a clone; detach with a new list before
        // appending so a fork never grows the parent's ordering.
        var existing = b._sorting;
        b._sorting = existing is null ? [.. keys] : [.. existing, .. keys];
        return b;
    }
    /// <summary>Adds an ascending ordering key by <paramref name="orderExp"/>.</summary>
    /// <param name="orderExp">The key selector.</param>
    /// <returns>A builder with the added ordering key.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EntityBuilder<TEntity> OrderBy(Expression<Func<TEntity, object?>> orderExp) => OrderBy(orderExp, OrderDirection.Asc);
    /// <summary>Adds an ordering key by 1-based output column index.</summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <param name="direction">Ascending or descending.</param>
    /// <returns>A builder with the added ordering key.</returns>
    public EntityBuilder<TEntity> OrderBy(int columnIdx, OrderDirection direction)
    {
        if (columnIdx < 1) throw new ArgumentException("Column index must be greater than zero", nameof(columnIdx));

        var b = Clone();
        var key = new Sorting(columnIdx) { Direction = direction };
        // See the expression overload: detach the shared ordering list before appending.
        b._sorting = b._sorting is null ? [key] : [.. b._sorting, key];
        return b;
    }
    /// <summary>Adds an ascending ordering key by 1-based output column index.</summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <returns>A builder with the added ordering key.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EntityBuilder<TEntity> OrderBy(int columnIdx) => OrderBy(columnIdx, OrderDirection.Asc);
    /// <summary>Adds a descending ordering key by <paramref name="orderExp"/>.</summary>
    /// <param name="orderExp">The key selector.</param>
    /// <returns>A builder with the added ordering key.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EntityBuilder<TEntity> OrderByDescending(Expression<Func<TEntity, object?>> orderExp) => OrderBy(orderExp, OrderDirection.Desc);
    /// <summary>Adds a descending ordering key by 1-based output column index.</summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <returns>A builder with the added ordering key.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EntityBuilder<TEntity> OrderByDescending(int columnIdx) => OrderBy(columnIdx, OrderDirection.Desc);
    /// <summary>
    /// Adds an ascending ordering key by <paramref name="orderExp"/> with the requested NULL placement.
    /// Repeated calls append keys, so the existing order is preserved.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A builder with the added ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public EntityBuilder<TEntity> OrderBy(Expression<Func<TEntity, object?>> orderExp, NullsPosition nullsPosition)
        => OrderBy(orderExp, OrderDirection.Asc, nullsPosition);
    /// <summary>
    /// Adds an ordering key by <paramref name="orderExp"/> with the given direction and NULL placement.
    /// Repeated calls append keys, so the existing order is preserved.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <param name="direction">Ascending or descending.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A builder with the added ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public EntityBuilder<TEntity> OrderBy(Expression<Func<TEntity, object?>> orderExp, OrderDirection direction, NullsPosition nullsPosition)
        => AppendOrdering(orderExp ?? throw new ArgumentNullException(nameof(orderExp)), null, direction, nullsPosition, SortComparison.Default);
    /// <summary>
    /// Adds a descending ordering key by <paramref name="orderExp"/> with the requested NULL placement.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A builder with the added ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EntityBuilder<TEntity> OrderByDescending(Expression<Func<TEntity, object?>> orderExp, NullsPosition nullsPosition)
        => OrderBy(orderExp, OrderDirection.Desc, nullsPosition);
    /// <summary>
    /// Adds an ascending ordering key by 1-based output column index with the requested NULL placement.
    /// </summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A builder with the added ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public EntityBuilder<TEntity> OrderBy(int columnIdx, NullsPosition nullsPosition)
        => OrderBy(columnIdx, OrderDirection.Asc, nullsPosition);
    /// <summary>
    /// Adds an ordering key by 1-based output column index with the given direction and NULL placement.
    /// </summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <param name="direction">Ascending or descending.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A builder with the added ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public EntityBuilder<TEntity> OrderBy(int columnIdx, OrderDirection direction, NullsPosition nullsPosition)
    {
        if (columnIdx < 1) throw new ArgumentException("Column index must be greater than zero", nameof(columnIdx));

        return AppendOrdering(expression: null, columnIdx, direction, nullsPosition, SortComparison.Default);
    }
    /// <summary>
    /// Adds a descending ordering key by 1-based output column index with the requested NULL placement.
    /// </summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A builder with the added ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EntityBuilder<TEntity> OrderByDescending(int columnIdx, NullsPosition nullsPosition)
        => OrderBy(columnIdx, OrderDirection.Desc, nullsPosition);
    /// <summary>
    /// Adds an ascending secondary ordering key by <paramref name="orderExp"/>. The key is appended after
    /// every existing key; it never replaces one.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EntityBuilder<TEntity> ThenBy(Expression<Func<TEntity, object?>> orderExp) => OrderBy(orderExp);
    /// <summary>
    /// Adds a secondary ordering key by <paramref name="orderExp"/> with the given direction. The key is
    /// appended after every existing key; it never replaces one.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <param name="direction">Ascending or descending.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    public EntityBuilder<TEntity> ThenBy(Expression<Func<TEntity, object?>> orderExp, OrderDirection direction)
        => OrderBy(orderExp, direction);
    /// <summary>
    /// Adds an ascending secondary ordering key by <paramref name="orderExp"/> with the requested NULL
    /// placement. The key is appended after every existing key; it never replaces one.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public EntityBuilder<TEntity> ThenBy(Expression<Func<TEntity, object?>> orderExp, NullsPosition nullsPosition)
        => OrderBy(orderExp, nullsPosition);
    /// <summary>
    /// Adds a secondary ordering key by <paramref name="orderExp"/> with the given direction and NULL
    /// placement. The key is appended after every existing key; it never replaces one.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <param name="direction">Ascending or descending.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public EntityBuilder<TEntity> ThenBy(Expression<Func<TEntity, object?>> orderExp, OrderDirection direction, NullsPosition nullsPosition)
        => OrderBy(orderExp, direction, nullsPosition);
    /// <summary>
    /// Adds a descending secondary ordering key by <paramref name="orderExp"/>. The key is appended after
    /// every existing key; it never replaces one.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EntityBuilder<TEntity> ThenByDescending(Expression<Func<TEntity, object?>> orderExp) => OrderByDescending(orderExp);
    /// <summary>
    /// Adds a descending secondary ordering key by <paramref name="orderExp"/> with the requested NULL
    /// placement. The key is appended after every existing key; it never replaces one.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EntityBuilder<TEntity> ThenByDescending(Expression<Func<TEntity, object?>> orderExp, NullsPosition nullsPosition)
        => OrderByDescending(orderExp, nullsPosition);
    /// <summary>
    /// Adds an ascending secondary ordering key by 1-based output column index. The key is appended after
    /// every existing key; it never replaces one.
    /// </summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EntityBuilder<TEntity> ThenBy(int columnIdx) => OrderBy(columnIdx);
    /// <summary>
    /// Adds a secondary ordering key by 1-based output column index with the given direction. The key is
    /// appended after every existing key; it never replaces one.
    /// </summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <param name="direction">Ascending or descending.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    public EntityBuilder<TEntity> ThenBy(int columnIdx, OrderDirection direction) => OrderBy(columnIdx, direction);
    /// <summary>
    /// Adds an ascending secondary ordering key by 1-based output column index with the requested NULL
    /// placement. The key is appended after every existing key; it never replaces one.
    /// </summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public EntityBuilder<TEntity> ThenBy(int columnIdx, NullsPosition nullsPosition) => OrderBy(columnIdx, nullsPosition);
    /// <summary>
    /// Adds a secondary ordering key by 1-based output column index with the given direction and NULL
    /// placement. The key is appended after every existing key; it never replaces one.
    /// </summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <param name="direction">Ascending or descending.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public EntityBuilder<TEntity> ThenBy(int columnIdx, OrderDirection direction, NullsPosition nullsPosition)
        => OrderBy(columnIdx, direction, nullsPosition);
    /// <summary>
    /// Adds a descending secondary ordering key by 1-based output column index. The key is appended after
    /// every existing key; it never replaces one.
    /// </summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EntityBuilder<TEntity> ThenByDescending(int columnIdx) => OrderByDescending(columnIdx);
    /// <summary>
    /// Adds a descending secondary ordering key by 1-based output column index with the requested NULL
    /// placement. The key is appended after every existing key; it never replaces one.
    /// </summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EntityBuilder<TEntity> ThenByDescending(int columnIdx, NullsPosition nullsPosition)
        => OrderByDescending(columnIdx, nullsPosition);
    /// <summary>
    /// Adds an ascending ordering key by <paramref name="orderExp"/> with the requested string comparison.
    /// Repeated calls append keys, so the existing order is preserved.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A builder with the added ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public EntityBuilder<TEntity> OrderBy(Expression<Func<TEntity, object?>> orderExp, SortComparison comparison)
        => OrderBy(orderExp, OrderDirection.Asc, NullsPosition.Default, comparison);
    /// <summary>
    /// Adds an ordering key by <paramref name="orderExp"/> with the given direction and string comparison.
    /// Repeated calls append keys, so the existing order is preserved.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <param name="direction">Ascending or descending.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A builder with the added ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public EntityBuilder<TEntity> OrderBy(Expression<Func<TEntity, object?>> orderExp, OrderDirection direction, SortComparison comparison)
        => AppendOrdering(orderExp ?? throw new ArgumentNullException(nameof(orderExp)), null, direction, NullsPosition.Default, comparison);
    /// <summary>
    /// Adds an ordering key by <paramref name="orderExp"/> with the given direction, NULL placement and string comparison.
    /// Repeated calls append keys, so the existing order is preserved.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <param name="direction">Ascending or descending.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A builder with the added ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member, or <paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public EntityBuilder<TEntity> OrderBy(Expression<Func<TEntity, object?>> orderExp, OrderDirection direction, NullsPosition nullsPosition, SortComparison comparison)
        => AppendOrdering(orderExp ?? throw new ArgumentNullException(nameof(orderExp)), null, direction, nullsPosition, comparison);
    /// <summary>
    /// Adds a descending ordering key by <paramref name="orderExp"/> with the requested string comparison.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A builder with the added ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EntityBuilder<TEntity> OrderByDescending(Expression<Func<TEntity, object?>> orderExp, SortComparison comparison)
        => OrderBy(orderExp, OrderDirection.Desc, NullsPosition.Default, comparison);
    /// <summary>
    /// Adds an ascending ordering key by 1-based output column index with the requested string comparison.
    /// </summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A builder with the added ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public EntityBuilder<TEntity> OrderBy(int columnIdx, SortComparison comparison)
        => OrderBy(columnIdx, OrderDirection.Asc, NullsPosition.Default, comparison);
    /// <summary>
    /// Adds an ordering key by 1-based output column index with the given direction and string comparison.
    /// </summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <param name="direction">Ascending or descending.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A builder with the added ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public EntityBuilder<TEntity> OrderBy(int columnIdx, OrderDirection direction, SortComparison comparison)
    {
        if (columnIdx < 1) throw new ArgumentException("Column index must be greater than zero", nameof(columnIdx));

        return AppendOrdering(expression: null, columnIdx, direction, NullsPosition.Default, comparison);
    }
    /// <summary>
    /// Adds an ordering key by 1-based output column index with the given direction, NULL placement and string comparison.
    /// </summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <param name="direction">Ascending or descending.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A builder with the added ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member, or <paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public EntityBuilder<TEntity> OrderBy(int columnIdx, OrderDirection direction, NullsPosition nullsPosition, SortComparison comparison)
    {
        if (columnIdx < 1) throw new ArgumentException("Column index must be greater than zero", nameof(columnIdx));

        return AppendOrdering(expression: null, columnIdx, direction, nullsPosition, comparison);
    }
    /// <summary>
    /// Adds a descending ordering key by 1-based output column index with the requested string comparison.
    /// </summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A builder with the added ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EntityBuilder<TEntity> OrderByDescending(int columnIdx, SortComparison comparison)
        => OrderBy(columnIdx, OrderDirection.Desc, NullsPosition.Default, comparison);
    /// <summary>
    /// Adds an ascending secondary ordering key by <paramref name="orderExp"/> with the requested string comparison.
    /// The key is appended after every existing key; it never replaces one.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public EntityBuilder<TEntity> ThenBy(Expression<Func<TEntity, object?>> orderExp, SortComparison comparison)
        => OrderBy(orderExp, comparison);
    /// <summary>
    /// Adds a secondary ordering key by <paramref name="orderExp"/> with the given direction and string comparison.
    /// The key is appended after every existing key; it never replaces one.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <param name="direction">Ascending or descending.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public EntityBuilder<TEntity> ThenBy(Expression<Func<TEntity, object?>> orderExp, OrderDirection direction, SortComparison comparison)
        => OrderBy(orderExp, direction, comparison);
    /// <summary>
    /// Adds a secondary ordering key by <paramref name="orderExp"/> with the given direction, NULL placement and string comparison.
    /// The key is appended after every existing key; it never replaces one.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <param name="direction">Ascending or descending.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member, or <paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public EntityBuilder<TEntity> ThenBy(Expression<Func<TEntity, object?>> orderExp, OrderDirection direction, NullsPosition nullsPosition, SortComparison comparison)
        => OrderBy(orderExp, direction, nullsPosition, comparison);
    /// <summary>
    /// Adds a descending secondary ordering key by <paramref name="orderExp"/> with the requested string comparison.
    /// The key is appended after every existing key; it never replaces one.
    /// </summary>
    /// <param name="orderExp">The key selector.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EntityBuilder<TEntity> ThenByDescending(Expression<Func<TEntity, object?>> orderExp, SortComparison comparison)
        => OrderByDescending(orderExp, comparison);
    /// <summary>
    /// Adds an ascending secondary ordering key by 1-based output column index with the requested string comparison.
    /// The key is appended after every existing key; it never replaces one.
    /// </summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public EntityBuilder<TEntity> ThenBy(int columnIdx, SortComparison comparison) => OrderBy(columnIdx, comparison);
    /// <summary>
    /// Adds a secondary ordering key by 1-based output column index with the given direction and string comparison.
    /// The key is appended after every existing key; it never replaces one.
    /// </summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <param name="direction">Ascending or descending.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public EntityBuilder<TEntity> ThenBy(int columnIdx, OrderDirection direction, SortComparison comparison) => OrderBy(columnIdx, direction, comparison);
    /// <summary>
    /// Adds a secondary ordering key by 1-based output column index with the given direction, NULL placement and string comparison.
    /// The key is appended after every existing key; it never replaces one.
    /// </summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <param name="direction">Ascending or descending.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member, or <paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public EntityBuilder<TEntity> ThenBy(int columnIdx, OrderDirection direction, NullsPosition nullsPosition, SortComparison comparison)
        => OrderBy(columnIdx, direction, nullsPosition, comparison);
    /// <summary>
    /// Adds a descending secondary ordering key by 1-based output column index with the requested string comparison.
    /// The key is appended after every existing key; it never replaces one.
    /// </summary>
    /// <param name="columnIdx">The 1-based result column index; must be greater than zero.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A builder with the appended ordering key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public EntityBuilder<TEntity> ThenByDescending(int columnIdx, SortComparison comparison)
        => OrderByDescending(columnIdx, comparison);
    /// <summary>
    /// Appends one sort key and returns the forked builder. Shared by the additive placement overloads and
    /// the <c>ThenBy</c> family; the existing <c>OrderBy</c> overloads keep their own bodies so their
    /// behavior is unchanged.
    /// </summary>
    private EntityBuilder<TEntity> AppendOrdering(Expression? expression, int? columnIdx, OrderDirection direction, NullsPosition nullsPosition, SortComparison comparison)
    {
        if (columnIdx.HasValue)
        {
            var key = new Sorting(columnIdx.Value, nullsPosition, comparison) { Direction = direction };

            var b = Clone();
            // _sorting is shared with the parent/siblings after a clone; detach with a new list before
            // appending so a fork never grows the parent's ordering.
            b._sorting = b._sorting is null ? [key] : [.. b._sorting, key];
            return b;
        }

        if (expression is null) throw new ArgumentNullException(nameof(expression));
        var orderExp = (Expression<Func<TEntity, object?>>)expression;
        // Expand composite selectors before any clone or state change.
        var keys = BuildSortKeys(orderExp, direction, nullsPosition, comparison);

        var bb = Clone();
        var existing = bb._sorting;
        bb._sorting = existing is null ? [.. keys] : [.. existing, .. keys];
        return bb;
    }

    private static List<Sorting> BuildSortKeys(Expression<Func<TEntity, object?>> orderExp, OrderDirection direction, NullsPosition nullsPosition, SortComparison comparison)
    {
        var bodies = ExpandSortKey(orderExp.Body);
        var list = new List<Sorting>(bodies.Count);
        foreach (var e in bodies)
        {
            Expression body = e.Type.IsValueType ? Expression.Convert(e, typeof(object)) : e;
            var lambda = Expression.Lambda<Func<TEntity, object?>>(body, orderExp.Parameters[0]);
            list.Add(new Sorting(lambda, nullsPosition, comparison) { Direction = direction });
        }
        return list;
    }

    private static Expression StripConvert(Expression e)
    {
        while (e is UnaryExpression ue
               && (ue.NodeType == ExpressionType.Convert || ue.NodeType == ExpressionType.ConvertChecked)
               && ue.Type == typeof(object))
        {
            e = ue.Operand;
        }
        return e;
    }

    private static List<Expression> ExpandSortKey(Expression body)
    {
        body = StripConvert(body);

        // Fail-closed: reject any expression whose static type is a composite type but which is not an
        // expandable NewExpression or a static ValueTuple/Tuple.Create call (e.g. a helper method call
        // returning a tuple, a member access or an invocation). This runs before any state change.
        if (body is MethodCallExpression mceGuard && !IsTupleCreate(mceGuard) && IsCompositeType(mceGuard.Type))
            throw Unsupported($"non-expandable method call '{mceGuard.Method.Name}' returning composite");
        if (body is MemberExpression meGuard && IsCompositeType(meGuard.Type))
            throw Unsupported($"non-expandable member access '{meGuard.Member.Name}' returning composite");
        if (body is InvocationExpression ieGuard && IsCompositeType(ieGuard.Type))
            throw Unsupported("non-expandable invocation returning composite");

        // Anonymous type: new { ... }
        if (body is NewExpression ne && IsAnonymousType(ne.Type))
        {
            if (ne.Arguments.Count == 0)
                throw Unsupported("empty anonymous type");
            var list = new List<Expression>();
            foreach (var arg in ne.Arguments)
                list.AddRange(ExpandSortKey(arg));
            if (list.Count == 0)
                throw Unsupported("empty anonymous type");
            return list;
        }

        // Tuple NewExpression: ValueTuple<...> / Tuple<...>
        if (body is NewExpression tne && IsTupleType(tne.Type))
        {
            if (tne.Arguments.Count == 0)
                throw Unsupported("empty tuple");
            var list = new List<Expression>();
            foreach (var arg in FlattenTupleArgs(tne))
                list.AddRange(ExpandSortKey(arg));
            if (list.Count == 0)
                throw Unsupported("empty tuple");
            return list;
        }

        // Tuple.Create / ValueTuple.Create
        if (body is MethodCallExpression mce && IsTupleCreate(mce))
        {
            if (mce.Arguments.Count == 0)
                throw Unsupported("empty tuple");
            var list = new List<Expression>();
            foreach (var arg in mce.Arguments)
                list.AddRange(ExpandSortKey(arg));
            if (list.Count == 0)
                throw Unsupported("empty tuple");
            return list;
        }

        // MemberInitExpression: new KeyDto { A = ..., B = ... }
        if (body is MemberInitExpression mie)
        {
            if (mie.NewExpression.Arguments.Count != 0)
                throw Unsupported("member init mixing constructor arguments with member bindings");
            if (mie.Bindings.Count == 0)
                throw Unsupported("empty member init");
            if (mie.Bindings.Any(b => b is not MemberAssignment))
                throw Unsupported("member init with non-assignment binding");
            var list = new List<Expression>();
            foreach (var b in mie.Bindings)
            {
                var ma = (MemberAssignment)b;
                list.AddRange(ExpandSortKey(ma.Expression));
            }
            if (list.Count == 0)
                throw Unsupported("empty member init");
            return list;
        }

        // Known scalar value constructions stay a single key.
        if (body is NewExpression sneScalar && IsKnownScalarConstruction(sneScalar))
        {
            return new List<Expression> { body };
        }

        // Non-expandable composite shapes (any remaining NewExpression is non-expandable).
        if (body is NewExpression sne2)
            throw Unsupported($"non-expandable constructor '{sne2.Type.Name}'");
        if (body is NewArrayExpression)
            throw Unsupported("array composite");
        if (body is ListInitExpression)
            throw Unsupported("list composite");

        // Fail-closed: any remaining composite-typed expression is non-expandable.
        if (IsCompositeType(body.Type))
            throw Unsupported($"non-expandable composite '{body.Type.Name}'");

        // Otherwise a scalar expression: single key.
        return new List<Expression> { body };
    }

    private static IEnumerable<Expression> FlattenTupleArgs(NewExpression ne)
    {
        if (ne.Arguments.Count < 8)
            return ne.Arguments;
        var result = new List<Expression>(ne.Arguments.Take(7));
        var rest = StripConvert(ne.Arguments[7]);
        if (rest is NewExpression restNe && IsTupleType(restNe.Type))
            result.AddRange(FlattenTupleArgs(restNe));
        else
            result.Add(rest);
        return result;
    }

    private static bool IsAnonymousType(Type t)
    {
        if (t is null || !t.IsClass || t.IsAbstract || t.IsNested || !t.IsGenericType)
            return false;
        if (!Attribute.IsDefined(t, typeof(CompilerGeneratedAttribute), false))
            return false;
        var name = t.Name;
        if (!(name.StartsWith("<>f__AnonymousType", StringComparison.Ordinal)
              || name.StartsWith("VB$AnonymousType", StringComparison.Ordinal)))
            return false;
        // Constructor parameters must match the declared properties (compiler-generated anonymous types).
        var ctor = t.GetConstructors().FirstOrDefault();
        if (ctor is null) return false;
        var props = t.GetProperties();
        if (ctor.GetParameters().Length != props.Length) return false;
        return true;
    }

    private static bool IsTupleType(Type t)
    {
        if (t is null || !t.IsGenericType) return false;
        var def = t.GetGenericTypeDefinition();
        var fullName = def.FullName;
        if (string.IsNullOrEmpty(fullName)) return false;
        return fullName!.StartsWith("System.ValueTuple`", StringComparison.Ordinal)
            || fullName!.StartsWith("System.Tuple`", StringComparison.Ordinal);
    }

    private static bool IsCompositeType(Type t)
    {
        if (t is null) return false;
        if (IsAnonymousType(t)) return true;
        if (IsTupleType(t)) return true;
        try
        {
            return typeof(ITuple).IsAssignableFrom(t);
        }
        catch (ArgumentException)
        {
            // Invalid generic/type arguments supplied to reflection.
            return false;
        }
        catch (AmbiguousMatchException)
        {
            // Reflection could not uniquely resolve a member.
            return false;
        }
        catch (TargetInvocationException)
        {
            // A reflected invocation threw while probing the type.
            return false;
        }
        catch (InvalidOperationException)
        {
            // The type is not in a state that supports the query.
            return false;
        }
    }

    private static bool IsTupleCreate(MethodCallExpression mce)
    {
        if (mce.Method.Name != "Create") return false;
        var dt = mce.Method.DeclaringType;
        if (dt is null) return false;
        return dt == typeof(ValueTuple) || dt == typeof(Tuple);
    }

    private static bool IsKnownScalarConstruction(NewExpression ne)
    {
        var t = ne.Type;
        return t == typeof(DateTime) || t == typeof(DateTimeOffset) || t == typeof(DateOnly)
            || t == typeof(TimeOnly) || t == typeof(TimeSpan) || t == typeof(Guid) || t == typeof(decimal);
    }

    private static NotSupportedException Unsupported(string shape)
        => new NotSupportedException($"Composite ORDER BY selector of shape '{shape}' is not supported; expand it into individual OrderBy/ThenBy keys or use a scalar selector.");
}

/// <summary>
/// Fluent query builder over a table addressed by name (<c>TableAlias</c> mode); created by
/// <c>IDataContext.From("table")</c>.
/// </summary>
public class EntityBuilder : ICloneable
{
    private readonly IDataContext _dataProvider;
    private readonly string? _table;
    internal ILogger? Logger { get; set; }
    /// <summary>The data context this named-table builder resolves sources and creates commands from.</summary>
    internal IDataContext DataProvider => _dataProvider;
    private Expression<Func<TableAlias, bool>>? _condition;
    private List<Sorting>? _sorting;
    /// <summary>The join clauses collected so far, or <c>null</c> when the query has no joins.</summary>
    protected List<JoinExpression>? _joins;
    /// <summary>CTE declarations that must be attached to commands this builder creates.</summary>
    internal IReadOnlyList<CteDefinition>? Ctes { get; set; }
    /// <summary>
    /// The join clauses collected so far on this named-table builder, or <c>null</c> when there are none.
    /// Neutral seam used by provider extensions that append a join through the same copy path.
    /// </summary>
    internal List<JoinExpression>? Joins { get => _joins; set => _joins = value; }
    /// <summary>The raw physical table name this named-table builder selects from, or <c>null</c>.</summary>
    internal string? Table => _table;
    /// <summary>
    /// Per-query override of identifier quoting (<c>null</c> inherits the context default). Set through
    /// <see cref="WithQuotedIdentifiers"/>.
    /// </summary>
    internal bool? QuoteIdentifiers { get; set; }
    /// <summary>
    /// Per-query override of the SQL keyword case (<c>null</c> inherits the context default). Set
    /// through <see cref="WithKeywordCase"/>.
    /// </summary>
    internal KeywordCase? KeywordCase { get; set; }
    /// <summary>
    /// Query tag rendered as a block comment (<c>/* tag */</c>) right after <c>SELECT</c>. Set through
    /// <see cref="WithTag"/>; <c>null</c> means no tag.
    /// </summary>
    internal string? Tag { get; set; }
    /// <summary>
    /// Per-query override of the command timeout in seconds (<c>null</c> inherits the context
    /// default). A value of zero or less means the provider default. Set through
    /// <see cref="WithCommandTimeout"/>.
    /// </summary>
    internal int? CommandTimeout { get; set; }
    /// <summary>
    /// Per-query override of the naming convention for auto-derived table/column names (<c>null</c>
    /// inherits the context default). Set through <see cref="WithNamingConvention"/>.
    /// </summary>
    internal INamingConvention? NamingConvention { get; set; }
    /// <summary>Initializes a builder in the named-table (<c>TableAlias</c>) mode.</summary>
    /// <param name="dataProvider">The data context that creates the query command.</param>
    public EntityBuilder(IDataContext dataProvider) : this(dataProvider, null) { }
    /// <summary>Initializes a builder over the table named <paramref name="table"/>.</summary>
    /// <param name="dataProvider">The data context that creates the query command.</param>
    /// <param name="table">The physical table name to select from, or <c>null</c> when it is supplied later.</param>
    public EntityBuilder(IDataContext dataProvider, string? table)
    {
        _dataProvider = dataProvider;
        _table = table;
    }
    /// <summary>
    /// Projects each row with <paramref name="exp"/> and creates the SELECT command for the named
    /// table, carrying the set filters, joins and ordering.
    /// </summary>
    /// <typeparam name="TResult">The projection type produced by <paramref name="exp"/>.</typeparam>
    /// <param name="exp">The projection expression over <see cref="TableAlias"/>.</param>
    /// <returns>The command that produces <typeparamref name="TResult"/> rows.</returns>
    public QueryCommand<TResult> Select<TResult>(Expression<Func<TableAlias, TResult>> exp)
    {
        //if (string.IsNullOrEmpty(_table)) throw new InvalidOperationException("Table must be specified");
        // Stack-only transfer record, exactly like SelectCore: no QueryDefinition is materialised (#319).
        var cmd = new QueryCommand<TResult>(_dataProvider, new QueryShape
        {
            Exp = exp,
            Condition = _condition,
            Joins = _joins?.ToArray(),
            Sorting = _sorting?.ToArray(),
            Logger = Logger,
        }, ownJoins: true);

        if (!string.IsNullOrEmpty(_table))
            cmd.From = new FromExpression(_table) { IsExplicitTableSource = true };

        if (Ctes is not null)
            cmd.Ctes = Ctes;

        cmd.QuoteIdentifiers = QuoteIdentifiers;
        cmd.NamingConvention = NamingConvention;
        cmd.KeywordCase = KeywordCase;
        cmd.Tag = Tag;
        cmd.CommandTimeout = CommandTimeout;

        return cmd;
    }
    object ICloneable.Clone()
    {
        return CloneImp();
    }
    /// <summary>
    /// Returns a copy of this builder. Because the modifier methods already return copies, this is
    /// useful to fork a query without applying a modifier.
    /// </summary>
    /// <returns>A new builder with the same state.</returns>
    public EntityBuilder Clone()
    {
        return (EntityBuilder)CloneImp();
    }
    /// <summary>
    /// Copies this builder's state onto <paramref name="dst"/>; called by <see cref="CloneImp"/>.
    /// Protected so derived builders can extend the copy with their own state.
    /// </summary>
    /// <param name="dst">The builder that receives the state.</param>
    protected virtual void CopyTo(EntityBuilder dst)
    {
        dst._condition = _condition;
        dst._sorting = _sorting;
        dst.Ctes = Ctes;
        dst.QuoteIdentifiers = QuoteIdentifiers;
        dst.NamingConvention = NamingConvention;
        dst.KeywordCase = KeywordCase;
        dst.Tag = Tag;
        dst.CommandTimeout = CommandTimeout;
    }
    /// <summary>
    /// Creates the copy returned by <see cref="Clone"/> and the explicit <c>ICloneable.Clone</c> call.
    /// Overridden by derived builders to clone their extra state.
    /// </summary>
    /// <returns>A new builder with the same state.</returns>
    protected virtual object CloneImp()
    {
        var r = new EntityBuilder(_dataProvider, _table) { Logger = Logger };

        CopyTo(r);

        return r;
    }

    /// <summary>
    /// Adds <paramref name="condition"/> to the WHERE clause over the named table. A repeated call
    /// combines the predicates with <c>and</c>. Returns a new builder; the current one is unchanged.
    /// </summary>
    /// <param name="condition">The predicate each row must satisfy.</param>
    /// <returns>A builder with the added predicate.</returns>
    public EntityBuilder Where(Expression<Func<TableAlias, bool>> condition)
    {
        var b = Clone();
        if (_condition is not null && condition is not null)
        {
            var replVisitor = new ReplaceParameterExpressionVisitor(_condition.Parameters[0]);
            var newBody = Expression.AndAlso(_condition.Body, replVisitor.Visit(condition.Body));
            b._condition = Expression.Lambda<Func<TableAlias, bool>>(newBody, _condition.Parameters[0]);
        }
        else
            b._condition = condition;

        return b;
    }

    /// <summary>
    /// Sets whether commands created by this builder quote physical table and column names.
    /// </summary>
    /// <param name="value"><see langword="true"/> to quote identifiers; otherwise, <see langword="false"/>.</param>
    /// <returns>A new builder with the override; this builder is unchanged.</returns>
    public EntityBuilder WithQuotedIdentifiers(bool value = true)
    {
        var b = Clone();

        b.QuoteIdentifiers = value;

        return b;
    }
    /// <summary>
    /// Sets the naming convention for commands created by this builder. Pass <see langword="null"/>
    /// to use the context's default convention.
    /// </summary>
    /// <param name="convention">The convention to use, or <see langword="null"/> to inherit the context default.</param>
    /// <returns>A new builder with the override; this builder is unchanged.</returns>
    public EntityBuilder WithNamingConvention(INamingConvention? convention)
    {
        var b = Clone();

        b.NamingConvention = convention;

        return b;
    }
    /// <summary>
    /// Overrides the SQL keyword case for the commands this builder creates (see
    /// <see cref="EntityBuilder{TEntity}.WithKeywordCase"/>).
    /// </summary>
    /// <param name="keywordCase">The keyword case to apply.</param>
    /// <returns>A builder with the override applied.</returns>
    public EntityBuilder WithKeywordCase(KeywordCase keywordCase = global::NextORM.Core.KeywordCase.Upper)
    {
        var b = Clone();

        b.KeywordCase = keywordCase;

        return b;
    }
    /// <summary>
    /// Overrides the command timeout in seconds for the commands this builder creates
    /// (see <see cref="EntityBuilder{TEntity}.WithCommandTimeout"/>): it takes precedence over the
    /// context default set with <c>DataContextBuilder.UseCommandTimeout</c>, and a value of zero or less
    /// means the provider default. The override is part of the plan-cache key.
    /// </summary>
    /// <param name="seconds">The command timeout in seconds; zero or less uses the provider default.</param>
    /// <returns>A builder with the override applied.</returns>
    public EntityBuilder WithCommandTimeout(int seconds)
    {
        var b = Clone();

        b.CommandTimeout = seconds > 0 ? seconds : null;

        return b;
    }
    /// <summary>
    /// Convenience form of <see cref="WithKeywordCase"/>: enables (<paramref name="value"/> is
    /// <see langword="true"/>) or disables upper-case SQL keywords for the commands this builder creates.
    /// </summary>
    /// <param name="value"><see langword="true"/> to emit keywords in upper case; otherwise lower case.</param>
    /// <returns>A builder with the override applied.</returns>
    public EntityBuilder WithUppercaseKeywords(bool value = true)
        => WithKeywordCase(value ? global::NextORM.Core.KeywordCase.Upper : global::NextORM.Core.KeywordCase.Lower);
    /// <summary>
    /// Attaches a query tag to the commands this builder creates (see
    /// <see cref="EntityBuilder{TEntity}.WithTag"/>).
    /// </summary>
    /// <param name="tag">The tag text to render, or <c>null</c> to clear the tag.</param>
    /// <returns>A builder with the tag applied.</returns>
    public EntityBuilder WithTag(string? tag)
    {
        var b = Clone();

        b.Tag = string.IsNullOrEmpty(tag) ? null : tag;

        return b;
    }
    /// <summary>
    /// Adds an inner join to <paramref name="from"/>, using <paramref name="joinCondition"/> as the
    /// <c>ON</c> predicate; only matching pairs survive.
    /// </summary>
    /// <param name="from">The named-table builder whose source is joined.</param>
    /// <param name="joinCondition">The join predicate over the two table aliases.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TableAlias, TableAlias> Join(EntityBuilder from, Expression<Func<TableAlias, TableAlias, bool>> joinCondition, Action<JoinOptions>? options = null)
        => JoinCore(from, JoinType.Inner, joinCondition, options);
    /// <summary>
    /// Adds a left outer join to <paramref name="from"/>: every left-hand row is kept, and right-hand
    /// columns are <c>NULL</c> when there is no match.
    /// </summary>
    /// <param name="from">The named-table builder whose source is joined.</param>
    /// <param name="joinCondition">The join predicate over the two table aliases.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TableAlias, TableAlias> LeftJoin(EntityBuilder from, Expression<Func<TableAlias, TableAlias, bool>> joinCondition, Action<JoinOptions>? options = null)
        => JoinCore(from, JoinType.Left, joinCondition, options);
    /// <summary>
    /// Adds a right outer join to <paramref name="from"/>: every right-hand row is kept, and left-hand
    /// columns are <c>NULL</c> when there is no match.
    /// </summary>
    /// <param name="from">The named-table builder whose source is joined.</param>
    /// <param name="joinCondition">The join predicate over the two table aliases.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TableAlias, TableAlias> RightJoin(EntityBuilder from, Expression<Func<TableAlias, TableAlias, bool>> joinCondition, Action<JoinOptions>? options = null)
        => JoinCore(from, JoinType.Right, joinCondition, options);
    /// <summary>
    /// Adds a full outer join to <paramref name="from"/>: unmatched rows from both sides are kept,
    /// with the other side's columns set to <c>NULL</c>.
    /// </summary>
    /// <param name="from">The named-table builder whose source is joined.</param>
    /// <param name="joinCondition">The join predicate over the two table aliases.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TableAlias, TableAlias> FullJoin(EntityBuilder from, Expression<Func<TableAlias, TableAlias, bool>> joinCondition, Action<JoinOptions>? options = null)
        => JoinCore(from, JoinType.Full, joinCondition, options);
    /// <summary>
    /// Adds a cross join producing the Cartesian product of the two sources; there is no <c>ON</c>
    /// condition.
    /// </summary>
    /// <param name="from">The named-table builder whose source is joined.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TableAlias, TableAlias> CrossJoin(EntityBuilder from)
        => JoinCore(from, JoinType.Cross, null);
    /// <summary>
    /// Applies <paramref name="from"/> to every left-hand row (<c>CROSS APPLY</c> /
    /// <c>CROSS JOIN LATERAL</c>); there is no <c>ON</c> condition.
    /// </summary>
    /// <param name="from">The named-table builder whose source is applied.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TableAlias, TableAlias> CrossApply(EntityBuilder from)
        => JoinCore(from, JoinType.CrossApply, null);
    /// <summary>
    /// Applies <paramref name="from"/> to every left-hand row, preserving left-hand rows with an empty
    /// result (<c>OUTER APPLY</c> / <c>LEFT JOIN LATERAL ... ON true</c>). There is no <c>ON</c>
    /// condition.
    /// </summary>
    /// <param name="from">The named-table builder whose source is applied.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TableAlias, TableAlias> OuterApply(EntityBuilder from)
        => JoinCore(from, JoinType.OuterApply, null);
    /// <summary>Adds an <c>INNER JOIN</c> over the table named <paramref name="table"/> on this named-table source.</summary>
    /// <remarks>A <see langword="null"/> <paramref name="joinCondition"/> is accepted and renders no <c>ON</c> clause, matching the explicit form over <c>ctx.From(table)</c>.</remarks>
    /// <remarks>A <see langword="null"/>, empty, or whitespace-only <paramref name="table"/> is rejected at the call site with <see cref="ArgumentNullException"/> / <see cref="ArgumentException"/> (<c>ParamName == "table"</c>), matching the explicit <c>ctx.From(table)</c> form.</remarks>
    public JoinedEntityBuilder<TableAlias, TableAlias> Join(string table, Expression<Func<TableAlias, TableAlias, bool>> joinCondition, Action<JoinOptions>? options = null)
    {
        return Join(_dataProvider.From(table), joinCondition, options);
    }
    /// <summary>Adds a <c>LEFT JOIN</c> over the table named <paramref name="table"/> on this named-table source.</summary>
    /// <remarks>A <see langword="null"/> <paramref name="joinCondition"/> is accepted and renders no <c>ON</c> clause, matching the explicit form over <c>ctx.From(table)</c>.</remarks>
    /// <remarks>A <see langword="null"/>, empty, or whitespace-only <paramref name="table"/> is rejected at the call site with <see cref="ArgumentNullException"/> / <see cref="ArgumentException"/> (<c>ParamName == "table"</c>), matching the explicit <c>ctx.From(table)</c> form.</remarks>
    public JoinedEntityBuilder<TableAlias, TableAlias> LeftJoin(string table, Expression<Func<TableAlias, TableAlias, bool>> joinCondition, Action<JoinOptions>? options = null)
    {
        return LeftJoin(_dataProvider.From(table), joinCondition, options);
    }
    /// <summary>Adds a <c>RIGHT JOIN</c> over the table named <paramref name="table"/> on this named-table source.</summary>
    /// <remarks>A <see langword="null"/> <paramref name="joinCondition"/> is accepted and renders no <c>ON</c> clause, matching the explicit form over <c>ctx.From(table)</c>.</remarks>
    /// <remarks>A <see langword="null"/>, empty, or whitespace-only <paramref name="table"/> is rejected at the call site with <see cref="ArgumentNullException"/> / <see cref="ArgumentException"/> (<c>ParamName == "table"</c>), matching the explicit <c>ctx.From(table)</c> form.</remarks>
    public JoinedEntityBuilder<TableAlias, TableAlias> RightJoin(string table, Expression<Func<TableAlias, TableAlias, bool>> joinCondition, Action<JoinOptions>? options = null)
    {
        return RightJoin(_dataProvider.From(table), joinCondition, options);
    }
    /// <summary>Adds a <c>FULL JOIN</c> over the table named <paramref name="table"/> on this named-table source.</summary>
    /// <remarks>A <see langword="null"/> <paramref name="joinCondition"/> is accepted and renders no <c>ON</c> clause, matching the explicit form over <c>ctx.From(table)</c>.</remarks>
    /// <remarks>A <see langword="null"/>, empty, or whitespace-only <paramref name="table"/> is rejected at the call site with <see cref="ArgumentNullException"/> / <see cref="ArgumentException"/> (<c>ParamName == "table"</c>), matching the explicit <c>ctx.From(table)</c> form.</remarks>
    public JoinedEntityBuilder<TableAlias, TableAlias> FullJoin(string table, Expression<Func<TableAlias, TableAlias, bool>> joinCondition, Action<JoinOptions>? options = null)
    {
        return FullJoin(_dataProvider.From(table), joinCondition, options);
    }
    /// <summary>Adds a <c>CROSS JOIN</c> over the table named <paramref name="table"/> on this named-table source.</summary>
    /// <remarks>A <see langword="null"/>, empty, or whitespace-only <paramref name="table"/> is rejected at the call site with <see cref="ArgumentNullException"/> / <see cref="ArgumentException"/> (<c>ParamName == "table"</c>), matching the explicit <c>ctx.From(table)</c> form.</remarks>
    public JoinedEntityBuilder<TableAlias, TableAlias> CrossJoin(string table, Action<JoinOptions>? options = null)
        => JoinCore(_dataProvider.From(table), JoinType.Cross, null, options);
    /// <summary>Adds a <c>CROSS APPLY</c> over the table named <paramref name="table"/> on this named-table source.</summary>
    /// <remarks>A <see langword="null"/>, empty, or whitespace-only <paramref name="table"/> is rejected at the call site with <see cref="ArgumentNullException"/> / <see cref="ArgumentException"/> (<c>ParamName == "table"</c>), matching the explicit <c>ctx.From(table)</c> form.</remarks>
    public JoinedEntityBuilder<TableAlias, TableAlias> CrossApply(string table, Action<JoinOptions>? options = null)
        => JoinCore(_dataProvider.From(table), JoinType.CrossApply, null, options);
    /// <summary>Adds an <c>OUTER APPLY</c> over the table named <paramref name="table"/> on this named-table source.</summary>
    /// <remarks>A <see langword="null"/>, empty, or whitespace-only <paramref name="table"/> is rejected at the call site with <see cref="ArgumentNullException"/> / <see cref="ArgumentException"/> (<c>ParamName == "table"</c>), matching the explicit <c>ctx.From(table)</c> form.</remarks>
    public JoinedEntityBuilder<TableAlias, TableAlias> OuterApply(string table, Action<JoinOptions>? options = null)
        => JoinCore(_dataProvider.From(table), JoinType.OuterApply, null, options);
    internal JoinedEntityBuilder<TableAlias, TableAlias> JoinCore(EntityBuilder from, JoinType joinType, LambdaExpression? joinCondition, Action<JoinOptions>? options = null)
    {
        var opts = new JoinOptions();
        options?.Invoke(opts);
        var cb = new JoinedEntityBuilder<TableAlias, TableAlias>(_dataProvider, new JoinExpression(joinCondition, joinType)
        {
            From = JoinSourceLock.Apply(new FromExpression(from._table!) { IsExplicitTableSource = true }, opts),
            EntityType = joinCondition is null ? typeof(TableAlias) : null,
            Strictness = opts.Strictness ?? JoinStrictness.Default,
            IsGlobal = opts.IsGlobal,
            JoinHint = opts.JoinHint,
            TableHints = opts.TableHints
        }) { Logger = Logger, Table = _table, Ctes = CteMerge.Merge(Ctes, from.Ctes), QuoteIdentifiers = QuoteIdentifiers, NamingConvention = NamingConvention, KeywordCase = KeywordCase };
        return cb;
    }
    /// <summary>
    /// Adds an inner join to <paramref name="_"/>, using <paramref name="joinCondition"/> as the
    /// <c>ON</c> predicate; only matching pairs survive.
    /// </summary>
    /// <param name="_">The builder for the joined entity; only its source is used.</param>
    /// <param name="joinCondition">The join predicate over the table alias and the joined entity.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> Join<TJoinEntity>(EntityBuilder<TJoinEntity> _, Expression<Func<TableAlias, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options = null)
        => JoinCore(_, JoinType.Inner, joinCondition, options);
    /// <summary>
    /// Adds a left outer join to <paramref name="_"/>: every left-hand row is kept, and right-hand
    /// columns are <c>NULL</c> when there is no match.
    /// </summary>
    /// <param name="_">The builder for the joined entity; only its source is used.</param>
    /// <param name="joinCondition">The join predicate over the table alias and the joined entity.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> LeftJoin<TJoinEntity>(EntityBuilder<TJoinEntity> _, Expression<Func<TableAlias, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options = null)
        => JoinCore(_, JoinType.Left, joinCondition, options);
    /// <summary>
    /// Adds a right outer join to <paramref name="_"/>: every right-hand row is kept, and left-hand
    /// columns are <c>NULL</c> when there is no match.
    /// </summary>
    /// <param name="_">The builder for the joined entity; only its source is used.</param>
    /// <param name="joinCondition">The join predicate over the table alias and the joined entity.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> RightJoin<TJoinEntity>(EntityBuilder<TJoinEntity> _, Expression<Func<TableAlias, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options = null)
        => JoinCore(_, JoinType.Right, joinCondition, options);
    /// <summary>
    /// Adds a full outer join to <paramref name="_"/>: unmatched rows from both sides are kept, with
    /// the other side's columns set to <c>NULL</c>.
    /// </summary>
    /// <param name="_">The builder for the joined entity; only its source is used.</param>
    /// <param name="joinCondition">The join predicate over the table alias and the joined entity.</param>
    /// <param name="options">Optional per-join configuration, for example <c>j =&gt; j.Global()</c> or <c>j =&gt; j.WithStrictness(JoinStrictness.Any)</c>.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> FullJoin<TJoinEntity>(EntityBuilder<TJoinEntity> _, Expression<Func<TableAlias, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options = null)
        => JoinCore(_, JoinType.Full, joinCondition, options);
    /// <summary>
    /// Adds a cross join producing the Cartesian product of the two sources; there is no <c>ON</c>
    /// condition.
    /// </summary>
    /// <param name="_">The builder for the joined entity; only its source is used.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> CrossJoin<TJoinEntity>(EntityBuilder<TJoinEntity> _)
        => JoinCore(_, JoinType.Cross, null);
    /// <summary>
    /// Applies <paramref name="_"/> to every left-hand row (<c>CROSS APPLY</c> /
    /// <c>CROSS JOIN LATERAL</c>); there is no <c>ON</c> condition.
    /// </summary>
    /// <param name="_">The builder for the joined entity; only its source is used.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> CrossApply<TJoinEntity>(EntityBuilder<TJoinEntity> _)
        => JoinCore(_, JoinType.CrossApply, null);
    /// <summary>
    /// Applies <paramref name="_"/> to every left-hand row, preserving left-hand rows with an empty
    /// result (<c>OUTER APPLY</c> / <c>LEFT JOIN LATERAL ... ON true</c>). There is no <c>ON</c>
    /// condition.
    /// </summary>
    /// <param name="_">The builder for the joined entity; only its source is used.</param>
    /// <returns>A builder over the joined projection.</returns>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> OuterApply<TJoinEntity>(EntityBuilder<TJoinEntity> _)
        => JoinCore(_, JoinType.OuterApply, null);
    // #159 direct Cte<T> overloads for the named-table (TableAlias) receiver. The descriptor is
    // converted with this builder's context and routed through the generic EntityBuilder-source
    // overloads, so the source resolution and CTE propagation match ctx.From(cte).

    /// <summary>Adds an inner join over the typed CTE <paramref name="cte"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinCondition">The join predicate over the table alias and the joined entity.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> Join<TJoinEntity>(Cte<TJoinEntity> cte, Expression<Func<TableAlias, TJoinEntity, bool>> joinCondition)
        => Join(cte, joinCondition, null);
    /// <summary>Adds an inner join over the typed CTE <paramref name="cte"/> with per-join <paramref name="options"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinCondition">The join predicate over the table alias and the joined entity.</param>
    /// <param name="options">Per-join configuration.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> Join<TJoinEntity>(Cte<TJoinEntity> cte, Expression<Func<TableAlias, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options)
    {
        ArgumentNullException.ThrowIfNull(cte);
        ArgumentNullException.ThrowIfNull(joinCondition);
        return Join(_dataProvider.From(cte), joinCondition, options);
    }

    /// <summary>Adds a left outer join over the typed CTE <paramref name="cte"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinCondition">The join predicate over the table alias and the joined entity.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> LeftJoin<TJoinEntity>(Cte<TJoinEntity> cte, Expression<Func<TableAlias, TJoinEntity, bool>> joinCondition)
        => LeftJoin(cte, joinCondition, null);
    /// <summary>Adds a left outer join over the typed CTE <paramref name="cte"/> with per-join <paramref name="options"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinCondition">The join predicate over the table alias and the joined entity.</param>
    /// <param name="options">Per-join configuration.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> LeftJoin<TJoinEntity>(Cte<TJoinEntity> cte, Expression<Func<TableAlias, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options)
    {
        ArgumentNullException.ThrowIfNull(cte);
        ArgumentNullException.ThrowIfNull(joinCondition);
        return LeftJoin(_dataProvider.From(cte), joinCondition, options);
    }

    /// <summary>Adds a right outer join over the typed CTE <paramref name="cte"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinCondition">The join predicate over the table alias and the joined entity.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> RightJoin<TJoinEntity>(Cte<TJoinEntity> cte, Expression<Func<TableAlias, TJoinEntity, bool>> joinCondition)
        => RightJoin(cte, joinCondition, null);
    /// <summary>Adds a right outer join over the typed CTE <paramref name="cte"/> with per-join <paramref name="options"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinCondition">The join predicate over the table alias and the joined entity.</param>
    /// <param name="options">Per-join configuration.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> RightJoin<TJoinEntity>(Cte<TJoinEntity> cte, Expression<Func<TableAlias, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options)
    {
        ArgumentNullException.ThrowIfNull(cte);
        ArgumentNullException.ThrowIfNull(joinCondition);
        return RightJoin(_dataProvider.From(cte), joinCondition, options);
    }

    /// <summary>Adds a full outer join over the typed CTE <paramref name="cte"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinCondition">The join predicate over the table alias and the joined entity.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> FullJoin<TJoinEntity>(Cte<TJoinEntity> cte, Expression<Func<TableAlias, TJoinEntity, bool>> joinCondition)
        => FullJoin(cte, joinCondition, null);
    /// <summary>Adds a full outer join over the typed CTE <paramref name="cte"/> with per-join <paramref name="options"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="joinCondition">The join predicate over the table alias and the joined entity.</param>
    /// <param name="options">Per-join configuration.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> or <paramref name="joinCondition"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> FullJoin<TJoinEntity>(Cte<TJoinEntity> cte, Expression<Func<TableAlias, TJoinEntity, bool>> joinCondition, Action<JoinOptions>? options)
    {
        ArgumentNullException.ThrowIfNull(cte);
        ArgumentNullException.ThrowIfNull(joinCondition);
        return FullJoin(_dataProvider.From(cte), joinCondition, options);
    }

    /// <summary>Adds a cross join over the typed CTE <paramref name="cte"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> CrossJoin<TJoinEntity>(Cte<TJoinEntity> cte)
        => CrossJoin(cte, null);
    /// <summary>Adds a cross join over the typed CTE <paramref name="cte"/> with per-join <paramref name="options"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="options">Per-join configuration.</param>
    /// <returns>A builder over the joined projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> CrossJoin<TJoinEntity>(Cte<TJoinEntity> cte, Action<JoinOptions>? options)
    {
        ArgumentNullException.ThrowIfNull(cte);
        return JoinCore(_dataProvider.From(cte), JoinType.Cross, null, options);
    }

    /// <summary>Applies the typed CTE <paramref name="cte"/> with <c>CROSS APPLY</c>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <returns>A builder over the applied projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> CrossApply<TJoinEntity>(Cte<TJoinEntity> cte)
        => CrossApply(cte, null);
    /// <summary>Applies the typed CTE <paramref name="cte"/> with <c>CROSS APPLY</c> and per-join <paramref name="options"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="options">Per-join configuration.</param>
    /// <returns>A builder over the applied projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> CrossApply<TJoinEntity>(Cte<TJoinEntity> cte, Action<JoinOptions>? options)
    {
        ArgumentNullException.ThrowIfNull(cte);
        return JoinCore(_dataProvider.From(cte), JoinType.CrossApply, null, options);
    }

    /// <summary>Applies the typed CTE <paramref name="cte"/> with <c>OUTER APPLY</c>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <returns>A builder over the applied projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> OuterApply<TJoinEntity>(Cte<TJoinEntity> cte)
        => OuterApply(cte, null);
    /// <summary>Applies the typed CTE <paramref name="cte"/> with <c>OUTER APPLY</c> and per-join <paramref name="options"/>.</summary>
    /// <typeparam name="TJoinEntity">The CTE's projection type.</typeparam>
    /// <param name="cte">The CTE descriptor, converted with this builder's context.</param>
    /// <param name="options">Per-join configuration.</param>
    /// <returns>A builder over the applied projection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> is <see langword="null"/>.</exception>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> OuterApply<TJoinEntity>(Cte<TJoinEntity> cte, Action<JoinOptions>? options)
    {
        ArgumentNullException.ThrowIfNull(cte);
        return JoinCore(_dataProvider.From(cte), JoinType.OuterApply, null, options);
    }
    /// <summary>Adds a <c>CROSS JOIN</c> over <typeparamref name="TJoinEntity"/> without an explicit source; <typeparamref name="TJoinEntity"/> is resolved through this builder's context (<c>From&lt;TJoinEntity&gt;()</c>) and forwarded to the source-explicit overload.</summary>
    /// <typeparam name="TJoinEntity">The entity type of the joined table.</typeparam>
    /// <param name="options">Optional per-join configuration; forwarded unchanged to the source-explicit overload.</param>
    /// <returns>A builder over the projection extended with <typeparamref name="TJoinEntity"/>.</returns>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> CrossJoin<TJoinEntity>(Action<JoinOptions>? options = null)
        => JoinCore(_dataProvider.From<TJoinEntity>(), JoinType.Cross, null, options);
    /// <summary>Adds a <c>CROSS APPLY</c> over <typeparamref name="TJoinEntity"/> without an explicit source; <typeparamref name="TJoinEntity"/> is resolved through this builder's context (<c>From&lt;TJoinEntity&gt;()</c>) and forwarded to the source-explicit overload.</summary>
    /// <typeparam name="TJoinEntity">The entity type of the joined table.</typeparam>
    /// <param name="options">Optional per-join configuration; forwarded unchanged to the source-explicit overload.</param>
    /// <returns>A builder over the projection extended with <typeparamref name="TJoinEntity"/>.</returns>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> CrossApply<TJoinEntity>(Action<JoinOptions>? options = null)
        => JoinCore(_dataProvider.From<TJoinEntity>(), JoinType.CrossApply, null, options);
    /// <summary>Adds an <c>OUTER APPLY</c> over <typeparamref name="TJoinEntity"/> without an explicit source; <typeparamref name="TJoinEntity"/> is resolved through this builder's context (<c>From&lt;TJoinEntity&gt;()</c>) and forwarded to the source-explicit overload.</summary>
    /// <typeparam name="TJoinEntity">The entity type of the joined table.</typeparam>
    /// <param name="options">Optional per-join configuration; forwarded unchanged to the source-explicit overload.</param>
    /// <returns>A builder over the projection extended with <typeparamref name="TJoinEntity"/>.</returns>
    public JoinedEntityBuilder<TableAlias, TJoinEntity> OuterApply<TJoinEntity>(Action<JoinOptions>? options = null)
        => JoinCore(_dataProvider.From<TJoinEntity>(), JoinType.OuterApply, null, options);

    internal JoinedEntityBuilder<TableAlias, TJoinEntity> JoinCore<TJoinEntity>(EntityBuilder<TJoinEntity> _, JoinType joinType, LambdaExpression? joinCondition, Action<JoinOptions>? options = null)
    {
        var opts = new JoinOptions();
        options?.Invoke(opts);
        var cb = new JoinedEntityBuilder<TableAlias, TJoinEntity>(_dataProvider, new JoinExpression(joinCondition, joinType)
        {
            From = JoinSourceLock.Apply(JoinSourceResolver.Resolve(_dataProvider, _), opts),
            EntityType = joinCondition is null ? typeof(TJoinEntity) : null,
            Strictness = opts.Strictness ?? JoinStrictness.Default,
            IsGlobal = opts.IsGlobal,
            JoinHint = opts.JoinHint,
            TableHints = opts.TableHints
        }) { Logger = Logger, Table = _table, Ctes = CteMerge.Merge(Ctes, _.Ctes), QuoteIdentifiers = QuoteIdentifiers, NamingConvention = NamingConvention, KeywordCase = KeywordCase };
        return cb;
    }
}
