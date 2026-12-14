using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// Native route for a projection command's list terminals (I7/M3).
/// </summary>
/// <remarks>
/// <para>
/// A cached <c>GroupBy(...).Select(...)</c> (or <c>Where(...).Select(...)</c>) command still pays the
/// whole pre-preparation recipe on every call: the raw descriptor is fingerprinted, the stored
/// preparation is staged into the fresh command, the normalized plan key is rebuilt and the store is
/// interrogated. On a parameter-free shape that is the entire remaining overage. This route derives a
/// value-agnostic shape from the command's own graphs instead, finds the compiled holder the miss
/// published, binds the current closure values for the invocation and executes it without the
/// ordinary preparation path.
/// </para>
/// <para>
/// Fail closed: the command must carry nothing beyond a source, a filter, a grouping key and a
/// projection. Every clause that the raw descriptor models (joins, CTEs, set operations, sorting,
/// paging, HAVING, DISTINCT, hints, samples, locks, components, naming/quoting overrides, eager and
/// collection-slot state, …) makes the command ineligible, as does an applicable global/builder filter.
/// Parameterization is bound per execution, never keyed.
/// </para>
/// </remarks>
internal static class NativeProjectionRoute
{
    /// <summary>The terminal discriminator of the shape header (a plan is never shared across terminals).</summary>
    private const int TerminalList = 2;

    /// <summary>
    /// Probes the native index for a synchronous list terminal and executes the stored holder on a hit.
    /// </summary>
    /// <typeparam name="TResult">The projected row type.</typeparam>
    /// <param name="command">The freshly built projection command.</param>
    /// <param name="params">The terminal's positional arguments; a non-empty span keeps the legacy route.</param>
    /// <param name="probe">The probe result: the rows on a hit, or the shape to publish on a miss.</param>
    internal static void Run<TResult>(QueryCommand<TResult> command, ReadOnlySpan<object?> @params, out Probe<TResult> probe)
    {
        if (!TryResolve(command, @params, out var header))
        {
            probe = default;
            return;
        }

        var condition = command.Condition as LambdaExpression;
        var group = command.GroupBy;
        var projection = command.ProjectionExpression;

        if (QueryPlanStore.TryGetNative(header, condition, group, projection, out var candidate, out var analysis)
            && candidate is not null)
        {
            using (analysis)
            {
                if (candidate.Holder is not DbPreparedQueryCommand<TResult> holder)
                {
                    probe = default;
                    return;
                }

                var values = analysis.Bind(candidate.Binder);
                if (values is null)
                {
                    probe = default;
                    return;
                }

                probe = new Probe<TResult>(command.DataContext!.ToList(BoundQueryInvocation<TResult>.Create(holder, values), @params));
                return;
            }
        }

        // Miss: capture the shape now, before preparation mutates the raw graph. A captured value list in
        // the projection or grouping is unkeyed, so Probe.Publish would refuse the shape: skip the capture
        // instead of building one that can never be stored. Checked here, on the miss path, because a hit
        // needs no capture and must not pay for this walk.
        if (HasUnkeyedValueList(command))
        {
            probe = default;
            return;
        }

        var shape = ShapeIdentity.TryCreate(header, condition, group, projection);
        probe = shape is null ? default : new Probe<TResult>(header, shape);
    }

    /// <summary>
    /// Probes the native index for an asynchronous list terminal and executes the stored holder on a hit.
    /// </summary>
    /// <typeparam name="TResult">The projected row type.</typeparam>
    /// <param name="command">The freshly built projection command.</param>
    /// <param name="params">The terminal's positional arguments; a non-empty array keeps the legacy route.</param>
    /// <param name="cancellationToken">Cancels the execution.</param>
    /// <param name="probe">The probe result: the pending rows on a hit, or the shape to publish on a miss.</param>
    internal static void RunAsync<TResult>(
        QueryCommand<TResult> command,
        object[] @params,
        CancellationToken cancellationToken,
        out Probe<TResult> probe)
    {
        if (!TryResolve(command, @params, out var header))
        {
            probe = default;
            return;
        }

        var condition = command.Condition as LambdaExpression;
        var group = command.GroupBy;
        var projection = command.ProjectionExpression;

        if (QueryPlanStore.TryGetNative(header, condition, group, projection, out var candidate, out var analysis)
            && candidate is not null)
        {
            using (analysis)
            {
                if (candidate.Holder is not DbPreparedQueryCommand<TResult> holder)
                {
                    probe = default;
                    return;
                }

                var values = analysis.Bind(candidate.Binder);
                if (values is null)
                {
                    probe = default;
                    return;
                }

                probe = new Probe<TResult>(command.DataContext!.ToListAsync(BoundQueryInvocation<TResult>.Create(holder, values), @params, cancellationToken));
                return;
            }
        }

        if (HasUnkeyedValueList(command))
        {
            probe = default;
            return;
        }

        var shape = ShapeIdentity.TryCreate(header, condition, group, projection);
        probe = shape is null ? default : new Probe<TResult>(header, shape);
    }

    /// <summary>
    /// Whether the command is a provable plain projection the native route may key, and the header
    /// identifying it.
    /// </summary>
    internal static IPreparedQueryCommand<TResult>? TryPrepare<TResult>(QueryCommand<TResult> command,
        ReadOnlySpan<object?> args, PreparationMetrics? metrics, out Probe<TResult> probe)
    {
        probe = default;
        if (!TryResolve(command, args, out var header))
            return null;

        var condition = command.Condition as LambdaExpression;
        var group = command.GroupBy;
        var projection = command.ProjectionExpression;
        if (QueryPlanStore.TryGetNative(header, condition, group, projection, out var candidate, out var analysis, metrics)
            && candidate is not null)
        {
            using (analysis)
            {
                if (candidate.Holder is not DbPreparedQueryCommand<TResult> holder)
                    return null;

                var values = analysis.Bind(candidate.Binder);
                if (values is null)
                    return null;

                var prepared = BoundQueryInvocation<TResult>.Create(holder, values);
                return metrics is null ? prepared : metrics.Complete(prepared, QueryPreparationOutcome.Hit);
            }
        }

        if (!HasUnkeyedValueList(command))
        {
            using var activity = QueryActivities.Source.StartActivity(QueryActivities.CacheKey);
            using var stage = new PreparationMetrics.Stage(metrics, QueryPreparationEvents.CacheKey);
            if (ShapeIdentity.TryCreate(header, condition, group, projection) is { } shape)
                probe = new Probe<TResult>(header, shape);
        }

        return null;
    }

    private static bool TryResolve<TResult>(QueryCommand<TResult> command, ReadOnlySpan<object?> @params, out ShapeHeader header)
    {
        header = default;

        // Explicit positional arguments are bound by the legacy path (they are not captures).
        if (!@params.IsEmpty)
            return false;

        if (command.DataContext is not DataContext context || !context.QueryCacheEnabled)
            return false;

        // A boxed wrapper command executes a runtime result type through QueryCommand<object?>; it has
        // its own holder shape and stays on the legacy route.
        if (command.BoxedResultType is not null)
            return false;

        // Mirrors the pre-preparation gates of the ordinary route (no prepared state, cacheable, no
        // caller-owned SQL, no side-effecting CTE or temporary-table materialisation, not the shared
        // Any/Count wrapper).
        if (command.IsPrepared
            || command.HasEverPrepared
            || !command.Cache
            // The shape header does not carry the mapping variant, so a native hit would execute the
            // holder compiled for another shard and read the wrong table.
            || command.MappingVariant != MappingVariant.Default
            || command.CustomData is RawSqlOverride
            || command.HasDataModifyingCte
            || command.HasTemporarySource()
            || IsSharedAnyCommand(context, command))
        {
            return false;
        }

        if (!IsPlainProjection(command))
            return false;

        // A global/builder filter is injected only during preparation, so it changes the statement
        // without changing the raw shape. Metadata-only probe; no user filter function runs.
        if (QueryCommand.HasApplicableFiltersInCommandGraph(command, context))
            return false;

        if (command.Condition is not (null or LambdaExpression))
            return false;

        // A value list in the filter makes the rendered statement follow the collection (its length and
        // null layout), which this route's value-agnostic shape cannot carry: Probe.Publish refuses every
        // such shape, and the filter's list is folded into the normalized plan key instead. Recognizing
        // that before the probe skips a capture that could never be stored. Metadata-only: no collection
        // is evaluated and no captured getter runs.
        if (command.Condition is { } filter && InValues.ContainsAnyInValues(filter))
            return false;

        if (ResolveEntityType(command) is not { } entityType)
            return false;

        header = new ShapeHeader(
            entityType,
            typeof(TResult),
            context.GetType(),
            TerminalList,
            NativeContextStamp.For(context),
            NativeSourceStamp.For(command.From));
        return true;
    }

    /// <summary>
    /// Whether the command carries a value list in an unkeyed position — the projection or the grouping —
    /// that <see cref="Probe{TResult}.Publish"/> refuses, so a captured shape could never be stored. A
    /// captured collection follows its contents and a tuple list its arity/null layout, so both are
    /// matched; an inline scalar list is keyed by the projection graph and deliberately not matched.
    /// The filter is checked separately, before the probe. Each clause is one metadata-only walk: no
    /// collection is evaluated and no captured getter runs.
    /// </summary>
    private static bool HasUnkeyedValueList(QueryCommand command)
        => (command.ProjectionExpression is { } projection && InValues.ContainsUnkeyedInValues(projection))
            || (command.GroupBy is { } grouping && InValues.ContainsUnkeyedInValues(grouping));

    /// <summary>
    /// The entity type the command reads from. A projection command created through <c>Select</c> does
    /// not carry it (the source type is only filled for a derived root), so the projection's own
    /// parameter is the authoritative source — the same resolution the filter probe uses.
    /// </summary>
    private static Type? ResolveEntityType(QueryCommand command)
        => command.EntityType ?? LambdaParameterReader.FirstType(command.ProjectionExpression);

    /// <summary>
    /// Whether the command is the one shared by the <c>Any</c>/<c>Count</c>/<c>All</c> terminals. The
    /// shared command is never keyed natively: it is replaced per call, so a native plan would be stale.
    /// </summary>
    private static bool IsSharedAnyCommand(DataContext context, QueryCommand command)
    {
        var anyCommand = context.AnyCommand;
        return anyCommand is { IsValueCreated: true } && ReferenceEquals(anyCommand.Value, command);
    }

    /// <summary>
    /// Whether the command carries exactly the state the native shape models: a plain table source, an
    /// optional filter, an optional grouping key and a projection.
    /// </summary>
    internal static bool IsPlainProjection(QueryCommand command, bool preparedBatchRead = false, bool allowDeferredBatchSource = false)
        // The strict-only exclusions are plain property reads and come first, so a widened shape (join,
        // sort, paging, CTE, set operation) skips the shared core's expression visitors entirely.
        => command.Joins is not { Length: > 0 }
            && command.Sorting is not { Length: > 0 }
            && command.Paging.Limit == 0
            && command.Paging.Offset == 0
            && !command.Paging.HasWithTies
            && command.Ctes is not { Count: > 0 }
            && command.UnionType == UnionType.None
            && HasPlainProjectionCore(command, preparedBatchRead, allowDeferredBatchSource);

    /// <summary>
    /// Whether a fresh command may lease the raw probe view for a direct holder hit (issue #459 E3):
    /// the strict plain guard widened by flat joins, ordering/paging and a simple grouping (the
    /// grouping shape itself is already restricted by the shared core — no totals, grouping sets or
    /// HAVING). The caller additionally requires a closure-free probe for this widened shape, so the
    /// receiver-type structural binder is never extended to joins, sorting or grouping.
    /// </summary>
    internal static bool IsPlainProjectionForRawDirect(QueryCommand command)
        => HasPlainProjectionCore(command, preparedBatchRead: false, allowDeferredBatchSource: false)
            && command.Ctes is not { Count: > 0 }
            && command.UnionType == UnionType.None
            && HasPlainJoins(command.Joins);

    /// <summary>
    /// Only a single EXCEPT or INTERSECT has one plain body to restore on a direct hit.
    /// </summary>
    internal static bool IsPlainSetOperation(QueryCommand command)
        => command.UnionType is UnionType.Except or UnionType.Intersect
            && command.UnionQuery is { UnionQuery: null } operand
            && IsPlainProjection(operand)
            && HasPlainProjectionCore(command, preparedBatchRead: false, allowDeferredBatchSource: false)
            && command.Ctes is not { Count: > 0 }
            && command.Sorting is not { Length: > 0 }
            && command.Joins is not { Length: > 0 }
            && command.Paging.Limit == 0
            && command.Paging.Offset == 0
            && !command.Paging.HasWithTies;

    /// <summary>
    /// Whether the command is a plain projection (flat joins allowed, as for the raw-direct route)
    /// over exactly one named, non-recursive, untyped, non-mutating CTE whose fresh body is a
    /// strict plain projection — no set operations, nested CTEs or other clauses at either level.
    /// </summary>
    internal static bool IsPlainSingleCteProjection(QueryCommand command)
        => command.Ctes is { Count: 1 } ctes
            && ctes[0] is { Recursive: false, TypedProjection: false, Mutation: null, RecursiveReference: null, MaxRecursion: null }
            && !string.IsNullOrEmpty(ctes[0].Name)
            && HasPlainProjectionCore(command, preparedBatchRead: false, allowDeferredBatchSource: false)
            && command.UnionType == UnionType.None
            && command.UnionQuery is null
            && HasPlainJoins(command.Joins)
            && IsPlainProjection(ctes[0].Query);

    /// <summary>
    /// Whether every join is a flat table join the raw token stream proves exactly: an APPLY source
    /// is compared by expression shape alone (its captures are suppressed in the stream), so a
    /// closure-free proof could never cover it, and a JoinInto identity carries eager state the
    /// direct holder does not replay. Join headers, conditions and plain sources are tokenised.
    /// </summary>
    private static bool HasPlainJoins(JoinExpression[]? joins)
    {
        if (joins is null)
            return true;

        for (var i = 0; i < joins.Length; i++)
        {
            if (joins[i].ApplySource is not null || joins[i].JoinIntoIdentity is not null)
                return false;
        }

        return true;
    }

    /// <summary>
    /// The state every plain-projection consumer shares: a plain table source, an optional filter,
    /// an optional simple grouping key and a projection — and nothing else (no DISTINCT, tagged,
    /// component, scalar/aggregate terminal, eager/collection, naming or mutable clause state).
    /// Sorting, joins, set operations, paging and CTE presence are gated by each caller on top of
    /// this core (the single-CTE direct proof excepted, which gates them itself).
    /// </summary>
    private static bool HasPlainProjectionCore(QueryCommand command, bool preparedBatchRead, bool allowDeferredBatchSource)
        => command.ProjectionExpression is not null
            && ResolveEntityType(command) is not null
            && !command.IsDistinct
            && !command.Final
            && command.SampleRatio is null
            && command.SampleOffset == 0
            && !command.GroupByWithTotals
            && command.GroupingType == GroupingType.None
            && command.GroupingSets is not { Count: > 0 }
            && command.Settings is not { Count: > 0 }
            && command.Hints is null
            && command.Tag is null
            && command.TableHints is null
            && command.IndexHints is null
            && command.TablesInScopeHints is null
            && command.LimitBy is null
            && command.DistinctOn is null
            && command.TableSample is null
            && command.Temporal is null
            && command.RowLock is null
            && command.SourceLockClause is null
            && command.Having is null
            && command.PreWhere is null
            && command.ArrayJoins is not { Length: > 0 }
            && command.Windows is not { Count: > 0 }
            && command.NavigationPaths is null or { Count: 0 }
            && !command.PerParentPaging
            && !command.PerParentPagingEmbedded
            && !command.HasPerParentEagerTopN
            && !command.DocumentMode
            && !command.IgnoreColumns
            && !command.SingleRow
            && (!command.OneColumn || preparedBatchRead)
            && !command.DefaultOnEmpty
            && !command.SingleScalar
            && !command.IdentitySlotAliases
            && command.EagerLoadMode is null
            && command.PerParentPartition is null
            && command.CollectionSlotShape.IsEmpty
            && command.EagerLoadShape.IsEmpty
            && command.CollectionSlotCarrier is null
            && command.ComponentsState.IsEmpty
            && command.QuoteIdentifiers is null
            && command.NamingConvention is null
            && command.KeywordCase is null
            && command.CommandTimeout is null
            && IsPlainSource(command.From, allowDeferredBatchSource);

    /// <summary>Whether a source is a plain table/CTE-name source the raw descriptor can describe.</summary>
    private static bool IsPlainSource(FromExpression? from, bool allowDeferredBatchSource)
        => from is null
            || (from.SubQuery is null
                && from.ColumnShape is null
                && from.Pivot is null
                && from.XmlNodes is null
                && from.RawSqlSource is null
                && (from.TemporarySource is null || allowDeferredBatchSource)
                && from.TableFunction is null
                && from.TableExpressionOverride is null);

    /// <summary>
    /// The outcome of one probe: the materialized rows on a hit, or the shape to publish after the
    /// legacy route compiled the holder on a miss. A default value is "stay on the legacy route".
    /// </summary>
    /// <typeparam name="TResult">The projected row type.</typeparam>
    internal readonly struct Probe<TResult>
    {
        private readonly ShapeHeader _header;
        private readonly ShapeKey? _shape;
        private readonly List<TResult>? _rows;
        private readonly Task<List<TResult>>? _pending;

        internal Probe(List<TResult> rows)
        {
            _header = default;
            _shape = null;
            _rows = rows;
            _pending = null;
        }

        internal Probe(Task<List<TResult>> pending)
        {
            _header = default;
            _shape = null;
            _rows = null;
            _pending = pending;
        }

        internal Probe(in ShapeHeader header, ShapeKey shape)
        {
            _header = header;
            _shape = shape;
            _rows = null;
            _pending = null;
        }

        /// <summary>Whether the route answered the call.</summary>
        internal bool Hit => _rows is not null || _pending is not null;

        /// <summary>The materialized rows on a synchronous hit.</summary>
        internal List<TResult>? Rows => _rows;

        /// <summary>The pending rows on an asynchronous hit.</summary>
        internal Task<List<TResult>>? Pending => _pending;

        /// <summary>
        /// Publishes the holder the legacy route compiled under the shape captured before preparation.
        /// A no-op for an ineligible command, a holder of another type, a parameter map that is not a
        /// provable bijection, or a preparation whose statement follows a value list instead of the plan
        /// key (the same shapes the raw recipe refuses to publish).
        /// </summary>
        /// <param name="command">The command the legacy route just prepared.</param>
        /// <param name="prepared">The holder the legacy route compiled.</param>
        /// <param name="metrics">Observations owned by the current preparation invocation.</param>
        internal void Publish(QueryCommand<TResult> command, IPreparedQueryCommand<TResult> prepared, PreparationMetrics? metrics = null)
        {
            // A native hit skips projection preparation, which obtains the executing converter.
            if (_shape is null
                || BoundQueryInvocation<TResult>.GetPlan(prepared) is not { RequiresInvocationMapper: false } holder)
                return;

            // The native key does not track computed identifiers or the shape of value lists.
            if (command.InValuesShapeHash != 0
                || command.PreWhereShapeHash != 0
                || command.HasTopLevelInValues
                || command.HasPreWhereInValues
                || command.HasUnkeyedTupleInValues
                || command.HasUnkeyedSqlShape)
            {
                return;
            }

            var binder = NativeBinder.TryCreate(_shape, holder.DbCommandParams);
            if (binder is null)
                return;

            var key = command.GetOrCreatePlanKey(null, metrics: metrics);
            var started = metrics?.Start(QueryPreparationEvents.Publication);
            if (QueryPlanStore.SetNative(_header.ContextType!, key, _shape, holder, binder))
                metrics?.Record(QueryPreparationEvents.Publication, null, started);
        }

        /// <summary>Re-reads the header this probe used (diagnostics only).</summary>
        internal ShapeHeader Header => _header;
    }
}
