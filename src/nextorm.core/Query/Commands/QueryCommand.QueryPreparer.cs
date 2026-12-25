using Microsoft.Extensions.Logging;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

public partial class QueryCommand
{
    internal const string NamedRowPresenceColumn = "__nextorm_collection_present";

    internal static bool TryGetNamedRowPresence(Expression? expression,
        [NotNullWhen(true)] out ConditionalExpression? row, [NotNullWhen(true)] out MethodCallExpression? marker)
    {
        if (expression is ConditionalExpression
            {
                IfFalse: ConstantExpression { Value: null },
                Test: BinaryExpression { NodeType: ExpressionType.NotEqual, Left: MethodCallExpression column,
                    Right: ConstantExpression { Value: null } },
            } shape
            && column.Method.DeclaringType == typeof(SqlFunctions) && column.Method.Name == nameof(SqlFunctions.Column)
            && column.Arguments[1] is ConstantExpression { Value: NamedRowPresenceColumn })
        {
            row = shape;
            marker = column;
            return true;
        }

        row = null;
        marker = null;
        return false;
    }

    /// <summary>AND-combines two single-parameter source predicates over a shared parameter.</summary>
    private static LambdaExpression CombinePredicates(LambdaExpression left, LambdaExpression right)
    {
        var param = left.Parameters.Count > 0 ? left.Parameters[0] : right.Parameters[0];
        var leftBody = left.Parameters.Count > 0
            ? new ParameterReplacer(left.Parameters[0], param).Visit(left.Body)
            : left.Body;
        var rightBody = right.Parameters.Count > 0
            ? new ParameterReplacer(right.Parameters[0], param).Visit(right.Body)
            : right.Body;
        var combined = Expression.AndAlso(leftBody!, rightBody!);
        return Expression.Lambda(combined, param);
    }

    /// <summary>
    /// Lowers an exclusive-grouping component (for example <c>SelectGroup</c>) for a source-data
    /// provider that never runs the SQL planner: runs each component's <see cref="IQueryComponent.Prepare"/>
    /// and applies the resulting grouping contribution to the effective preparation state exactly as
    /// <see cref="QueryPreparer.Prepare"/> does, so a source translator can consume
    /// <see cref="EffectiveGroupingKeys"/> and <see cref="EffectiveHaving"/> instead of the raw members.
    /// Returns <see langword="false"/> without preparing anything when the command carries no grouping
    /// contribution, leaving the baseline rejection of unsupported components untouched. Re-running the
    /// lowering resets the effective state first, so repeated invocations cannot accumulate stale state.
    /// </summary>
    internal bool TryLowerGroupingComponentsForSource()
    {
        if (Components is not { Count: > 0 } components)
            return false;

        EffectiveGroupingKeys = null;
        EffectiveHavingMode = QueryPreparationHavingMode.Unchanged;
        EffectiveHaving = null;
        EffectiveSourcePredicate = null;
        EffectiveRequireDistinct = false;
        PreparedComponents = null;

        // Source providers translate only the grouping contribution. A command carrying any other
        // contribution kind keeps its baseline rejection instead of running SQL-shaped component
        // preparation that the source translator cannot consume.
        foreach (var component in components)
        {
            if (component.Contribution != QueryComponentContribution.ExclusiveGrouping)
                return false;
        }

        var prepared = new List<IQueryComponentDescriptor>(components.Count);
        foreach (var component in components)
        {
            var descriptor = component.Prepare(new QueryComponentContext(this));
            if (descriptor is null)
                throw new BuildSqlCommandException("A query component returned a null prepared descriptor.");
            if (descriptor.Slot != component.Slot)
                throw new BuildSqlCommandException("A query component's prepared slot does not match its declared slot.");
            prepared.Add(descriptor);
        }

        IQueryPreparationDescriptor? groupingOwner = null;
        foreach (var descriptor in prepared)
        {
            if (descriptor is not IQueryPreparationDescriptor contribution)
                continue;

            if (groupingOwner is null)
            {
                groupingOwner = contribution;
            }
            else if (groupingOwner.Slot != contribution.Slot)
            {
                throw new BuildSqlCommandException(
                    "Multiple distinct exclusive grouping components are not supported: " +
                    $"'{groupingOwner.Slot.Name}' and '{contribution.Slot.Name}'.");
            }
        }

        if (groupingOwner is null)
            return false;

        var prep = groupingOwner.Preparation;
        // A source translator consumes keys/having only; a contributed source predicate would be
        // silently dropped, so such a contribution keeps the baseline rejection instead.
        if (prep.SourcePredicate is not null)
            return false;
        EffectiveGroupingKeys = prep.GroupingKeys;
        EffectiveHavingMode = prep.HavingMode;
        if (prep.HavingMode == QueryPreparationHavingMode.Replace)
            EffectiveHaving = Having is null ? prep.Having
                : prep.Having is null ? Having
                : CombinePredicates(Having, prep.Having);
        else
            EffectiveHaving = prep.Having;
        EffectiveRequireDistinct = prep.RequireDistinct;
        PreparedComponents = prepared;
        return true;
    }

    /// <summary>
    /// The build pipeline of a <see cref="QueryCommand"/>: turns the configured expression tree into the
    /// prepared pieces (<c>from</c>, joins, columns, <c>where</c>, grouping, sorting, CTEs and set
    /// operations) plus the per-part plan hashes that describe them. <see cref="PrepareCommand(CancellationToken)"/> is the
    /// only public entry point; everything here is an implementation detail of the command.
    /// </summary>
    /// <remarks>
    /// Nested on purpose. The pipeline reads and writes the command's private preparation state
    /// (<see cref="PreparedCondition"/>, <see cref="InValuesShapeHash"/>, the per-part plan hashes, ...)
    /// as well as its <c>protected</c> members. A top-level helper would force those <c>protected</c>
    /// members to <c>internal</c> — a breaking change for external subclasses of <see cref="QueryCommand"/> —
    /// so the pipeline is nested instead: same access, without enlarging the command's own method surface.
    /// </remarks>
    internal static class QueryPreparer
    {
        // The unkeyed captured-collection scans run on every preparation. Their visited set is pure
        // scratch state: reuse one per thread instead of allocating a HashSet per scan. The scans are
        // not reentrant (they only read the command graph), so clearing at entry/exit is enough.
        [ThreadStatic] private static HashSet<QueryCommand>? _unkeyedScanVisited;

        // These SELECT sources describe a row shape, not an entity mapping. Mapped table
        // sources resolved by the planner, and composed sources whose origin can be
        // inspected by the command graph walk, do not use this test.
        internal static bool IsUnmappedSqlSource(FromExpression? source) =>
            source is { SourceBinding: null } and
                ({ TableFunction: not null } or { DerivedFragment: not null } or { XmlNodes: not null });

        internal static void Prepare(QueryCommand cmd, bool dontCalculateHash, CancellationToken cancellationToken)
        {
            if (cmd._dataContext is null) throw new InvalidOperationException("Cannot prepare command in cache");

            // #249 / T353: a collection-valued projection only supports the buffered list/array terminals. Every
            // other terminal funnels through preparation, so the refusal is raised here — before any SQL is built
            // and before a plan entry exists — instead of emitting a statement whose rows cannot be projected.
            if (cmd.CollectionSlotCarrier is CollectionSlotCarrier slotCarrier)
                throw new NotSupportedException(slotCarrier.UnsupportedTerminal());
            cmd.InvalidatePlanKey();
            cmd.ResolvedQuoteIdentifiers = cmd.QuoteIdentifiers ?? cmd._dataContext.QuoteIdentifiers;
            cmd.ResolvedNamingConvention = cmd.NamingConvention ?? cmd._dataContext.NamingConvention;
            cmd.ResolvedKeywordCase = cmd.KeywordCase ?? cmd._dataContext.KeywordCase;
            cmd.ResolvedCommandTimeout = cmd.CommandTimeout is int commandTimeout && commandTimeout > 0
                ? commandTimeout
                : cmd._dataContext.CommandTimeout is int contextTimeout && contextTimeout > 0 ? contextTimeout : null;

            // Eager-load strategy: resolve the query override against the context default exactly once,
            // here, before any SQL is built or a plan is inserted. A command with no eager loads carries
            // neither an override nor a shape, so no eager-load-specific state is touched. Auto is
            // dispatched conservatively; Correlated fails closed before SQL/cache insertion.
            if (cmd.EagerLoadMode is not null || !cmd.EagerLoadShape.IsEmpty)
            {
                cmd.ResolvedEagerLoadMode = EagerLoadResolver.Resolve(cmd.EagerLoadMode, cmd._dataContext.EagerLoadMode);

                // A per-parent top-N (a child Limit/Offset/Page) is applied by the split child loader on a
                // SQL provider: the child command is lowered to a ranked derived table partitioned by the
                // child key (see SqlBuilder.MakePerParentPagingSelect). The in-memory provider has no SQL
                // window, so it retains the fail-closed rejection here, before any command executes.
                if (cmd.HasPerParentEagerTopN && !cmd._dataContext!.NeedMapping)
                    throw EntityBuilderEagerLoading.PerParentTopNNotSupported();
            }

            // The shape of captured collections (value lists, dictionary lookups) is folded into the plan
            // key only when the command participates in the plan cache; otherwise a lookup may be rendered
            // without a shape entry, so it must be evaluated on the fly instead of reusing a stale form.
            cmd.ShapeScanned = !dontCalculateHash && !cmd._dontCache;
            // Provisional: the where/pre-where shape scans below AND in whether every matched value
            // list and lookup collection is stable. A command with no such nodes keeps the stable bit.
            cmd.ShapeValuesStable = cmd.ShapeScanned;
            cmd.LookupPartitions = null;

            // Raw-source filter skips are collected for this preparation only (main source + every join),
            // then emitted once by the planner on the cache miss. A re-preparation starts from a clean list
            // so a sibling join's or a previous run's skips can never leak into the emitted set.
            cmd.PendingRawSourceFilterSkips = null;
            // CROSS/APPLY bound-join filters are deferred to the main-source pass; a re-preparation must
            // not replay a previous run's deferred filters.
            cmd.PendingCrossJoinFilters = null;
#if DEBUG
            if (cmd.Logger?.IsEnabled(LogLevel.Debug) ?? false) cmd.Logger.LogDebug("Preparing command");
#endif
            var srcType = cmd._srcType;
            if (srcType is null)
            {
                if (cmd._exp is null)
                    throw new QueryPreparationException("Lambda expression for anonymous type must exists");

                srcType = cmd._exp.Parameters[0].Type;
            }

            // #148-B D3: normalize declared reference-navigation member access into LEFT JOINs before
            // FROM/JOIN/columns/WHERE are prepared. Idempotent: a rewritten command finds no navigation
            // access on re-preparation.
            NavigationExpansion.Expand(cmd, srcType);
            // #148-B D5: a provider whose outer join fills the unmatched side with defaults (ClickHouse)
            // needs its query-local null-producing setting; inject it before the SQL is built and reject a
            // conflicting explicit setting. No-op for every other provider.
            NavigationExpansion.ApplyProviderOuterJoinNullSettings(cmd);

            if (cmd.Components is { Count: > 0 } components)
            {
                var prepared = new List<IQueryComponentDescriptor>(components.Count);
                foreach (var component in components)
                {
                    var descriptor = component.Prepare(new QueryComponentContext(cmd));
                    if (descriptor is null)
                        throw new BuildSqlCommandException("A query component returned a null prepared descriptor.");
                    if (descriptor.Slot != component.Slot)
                        throw new BuildSqlCommandException("A query component's prepared slot does not match its declared slot.");
                    prepared.Add(descriptor);
                }

                // A plain loop keeps the prepare path allocation-free (no Where/Select/Distinct chain)
                // and names both slot identities in the diagnostic.
                IQueryComponentDescriptor? firstExclusive = null;
                for (var i = 0; i < prepared.Count; i++)
                {
                    var candidate = prepared[i];
                    if (candidate.Contribution != QueryComponentContribution.ExclusiveRowSource)
                        continue;

                    if (firstExclusive is null)
                    {
                        firstExclusive = candidate;
                        continue;
                    }

                    if (firstExclusive.Slot != candidate.Slot)
                        throw new BuildSqlCommandException(
                            "Multiple distinct exclusive row-source reshape components are not supported: " +
                            $"'{firstExclusive.Slot.Name}' and '{candidate.Slot.Name}'.");
                }

                cmd.PreparedComponents = prepared;

                // D362: populate the effective (separate) preparation state from any contribution
                // descriptors. Raw command fields are never touched here.
                cmd.EffectiveGroupingKeys = null;
                cmd.EffectiveHavingMode = QueryPreparationHavingMode.Unchanged;
                cmd.EffectiveHaving = null;
                cmd.EffectiveSourcePredicate = null;
                cmd.EffectiveRequireDistinct = false;

                IQueryPreparationDescriptor? groupingOwner = null;
                foreach (var descriptor in prepared)
                {
                    if (descriptor is not IQueryPreparationDescriptor contribution)
                        continue;

                    var prep = contribution.Preparation;

                    // ExclusiveGrouping slot ownership: same slot replaces, distinct slots reject.
                    if (descriptor.Contribution == QueryComponentContribution.ExclusiveGrouping)
                    {
                        if (groupingOwner is null)
                        {
                            groupingOwner = contribution;
                        }
                        else if (groupingOwner.Slot != contribution.Slot)
                        {
                            throw new BuildSqlCommandException(
                                "Multiple distinct exclusive grouping components are not supported: " +
                                $"'{groupingOwner.Slot.Name}' and '{contribution.Slot.Name}'.");
                        }
                    }

                    // Additive source predicate: AND all contributions.
                    if (prep.SourcePredicate is not null)
                    {
                        cmd.EffectiveSourcePredicate = cmd.EffectiveSourcePredicate is null
                            ? prep.SourcePredicate
                            : CombinePredicates(cmd.EffectiveSourcePredicate, prep.SourcePredicate);
                    }

                    // RequireDistinct: monotonic OR.
                    if (prep.RequireDistinct)
                        cmd.EffectiveRequireDistinct = true;
                }

                if (groupingOwner is not null)
                {
                    var prep = groupingOwner.Preparation;
                    cmd.EffectiveGroupingKeys = prep.GroupingKeys;
                    cmd.EffectiveHavingMode = prep.HavingMode;
                    // Ownership rule: Replace carries only the ADDED condition, so the engine combines
                    // the raw source Having with it exactly once (either side may be absent). Clear
                    // carries the full replacement (used as-is, e.g. the constant projection lowers it
                    // into the pre-group WHERE).
                    if (prep.HavingMode == QueryPreparationHavingMode.Replace)
                        cmd.EffectiveHaving = cmd.Having is null ? prep.Having
                            : prep.Having is null ? cmd.Having
                            : CombinePredicates(cmd.Having, prep.Having);
                    else
                        cmd.EffectiveHaving = prep.Having;
                }

                // ExclusiveGrouping and ExclusiveRowSource are mutually exclusive.
                if (groupingOwner is not null && prepared.Any(d => d.Contribution == QueryComponentContribution.ExclusiveRowSource))
                {
                    throw new BuildSqlCommandException(
                        "An exclusive grouping component cannot be combined with an exclusive row-source reshape.");
                }

                // #362: an exclusive reshape is the same ranked-derived-source shape the built-in
                // lowering refuses to compose, so the engine (not the component) enforces the full
                // rejection boundary. The check is repeated at render time, where the prepared select
                // list exists and the window-function boundary becomes observable.
                QueryComponentCompatibility.EnsureExclusiveReshapeCompatible(cmd);
            }
            else
            {
                cmd.PreparedComponents = null;
                cmd.EffectiveGroupingKeys = null;
                cmd.EffectiveHavingMode = QueryPreparationHavingMode.Unchanged;
                cmd.EffectiveHaving = null;
                cmd.EffectiveSourcePredicate = null;
                cmd.EffectiveRequireDistinct = false;
            }

            FromExpression? from = cmd._from ?? cmd._dataContext.GetFrom(srcType, cmd);
            PrepareFrom(from, dontCalculateHash, cancellationToken, cmd);
            from = AttachPrimarySourceLock(cmd, from);
            var joinPlanHash = PrepareJoin(cmd, dontCalculateHash, cancellationToken);
            var (selectList, columnsPlanHash) = PrepareColumns(cmd, dontCalculateHash, srcType, cancellationToken);
            // #148-B D5/A7: reject an unlifted non-nullable value scalar read through a reference
            // navigation, naming the path and result type instead of materializing a silent default.
            NavigationExpansion.ValidateProjectionNullability(cmd, selectList);
            var baseCondition = InjectMainSourceFilters(cmd, srcType);
            if (cmd.EffectiveSourcePredicate is not null && baseCondition is not null)
                baseCondition = CombinePredicates(baseCondition, cmd.EffectiveSourcePredicate);
            else if (cmd.EffectiveSourcePredicate is not null)
                baseCondition = cmd.EffectiveSourcePredicate;
            var wherePlanHash = PrepareWhere(cmd, baseCondition, dontCalculateHash, cancellationToken);
            PreparePreWhere(cmd, dontCalculateHash, cancellationToken);
            PrepareArrayJoin(cmd, cancellationToken);

            var (groupingList, groupingPlanHash) = PrepareGrouping(cmd, dontCalculateHash, cancellationToken);
            var limitByColumns = PrepareLimitBy(cmd, cancellationToken);
            var distinctOnColumns = PrepareDistinctOn(cmd, cancellationToken);
            var perParentPartitionColumns = PreparePerParentPartition(cmd, cancellationToken);
            PrepareWindows(cmd, dontCalculateHash);
            var sortingPlanHash = PrepareSorting(cmd, selectList, dontCalculateHash, cancellationToken);

            cmd._union?.PrepareCommand(dontCalculateHash, cancellationToken);
            if (cmd._union is { } union)
                TransferNestedFilterSkips(union, cmd);
            var (setKeyColumns, setRightKeyColumns) = PrepareSetKeyColumns(cmd, selectList, cancellationToken);
            PrepareCtes(cmd, dontCalculateHash, cancellationToken);
            PrepareHints(cmd, dontCalculateHash);

            // A tuple value list renders a parameter/SQL shape that follows the captured collection, but
            // only the WHERE/PREWHERE shape is folded into the plan key. A tuple membership in HAVING, a
            // JOIN ON, a SELECT column or a nested subquery is therefore not keyed: flag the command so
            // the planner suppresses the call-local cache instead of reusing a stale plan.
            cmd.HasUnkeyedTupleInValues = ScanUnkeyedTupleInValues(cmd);

            cmd._selectList = selectList ?? [];
            var preparedColumns = cmd.Prepared;
            preparedColumns.GroupingList = groupingList ?? [];
            preparedColumns.LimitByColumns = limitByColumns ?? [];
            preparedColumns.DistinctOnColumns = distinctOnColumns ?? [];
            preparedColumns.SetKeyColumns = setKeyColumns ?? [];
            preparedColumns.SetRightKeyColumns = setRightKeyColumns ?? [];
            preparedColumns.PerParentPartitionColumns = perParentPartitionColumns ?? [];
            cmd._srcType = srcType;
            cmd._from = from;
            cmd.HasUnkeyedSqlShape = ScanUnkeyedSqlShape(cmd);
            cmd._isPrepared = true;
            cmd.HasEverPrepared = true;
            InlineReferencedSelfProjectionOuterReferences(cmd, selectList);

            cmd.ColumnsPlanHash = columnsPlanHash == 7 ? 0 : columnsPlanHash;
            cmd.JoinPlanHash = joinPlanHash == 7 ? 0 : joinPlanHash;
            cmd.SortingPlanHash = sortingPlanHash == 7 ? 0 : sortingPlanHash;
            cmd.WherePlanHash = wherePlanHash == 7 ? 0 : wherePlanHash;
            cmd.GroupingPlanHash = groupingPlanHash == 7 ? 0 : groupingPlanHash;
            cmd.FromPlanHash = dontCalculateHash ? 0 : cmd.GetFromExpressionPlanEqualityComparer().GetHashCode(from);

            if (!dontCalculateHash && cmd._union is not null)
            {
                unchecked
                {
                    var h = 7 * 13 + ((int)cmd._unionType);
                    // Hash the right-hand command itself, not the comparer instance. Calling the
                    // parameterless GetHashCode() resolved to object.GetHashCode(), i.e. the comparer's
                    // identity, so a freshly built command chain produced a different hash than the
                    // cached plan and every set operation missed the plan cache.
                    h = h * 13 + cmd.GetQueryPlanEqualityComparer().GetHashCode(cmd._union);
                    if (cmd._setKeySelector is { } setKeySelector)
                        h = h * 13 + cmd.GetExpressionPlanEqualityComparer().GetHashCode(setKeySelector);
                    if (cmd._setRightKeySelector is { } setRightKeySelector)
                        h = h * 13 + cmd.GetExpressionPlanEqualityComparer().GetHashCode(setRightKeySelector);
                    cmd.UnionPlanHash = h;
                }
            }

            if (!dontCalculateHash)
            {
                if (cmd._referencedQueries?.Count == 1)
                {
                    cmd.ReferencedQueriesPlanHash = cmd.GetQueryPlanEqualityComparer().GetHashCode(cmd._referencedQueries[0]);
                }
                else if (cmd._referencedQueries?.Count > 1)
                {
                    XxHash32 hash = new();
                    unchecked
                    {
                        for (var (i, cnt) = (0, cmd._referencedQueries.Count); i < cnt; i++)
                        {
                            var item = cmd._referencedQueries[i];
                            hash.Add(item, cmd.GetQueryPlanEqualityComparer());
                        }
                        cmd.ReferencedQueriesPlanHash = hash.ToHashCode();
                    }
                }
            }
        }

        /// <summary>
        /// Re-evaluates the captured-collection shape (value lists and dictionary lookups) of an
        /// already-prepared command. An implicit-cache command can be reused with a collection that was
        /// grown or reassigned between executions, so the plan key must follow the current shape or a
        /// stale (wrong parameter count) plan would be reused. When the command was first prepared
        /// without hashing, the shape is folded in here for the first time.
        /// </summary>
        internal static void RefreshInValuesShape(QueryCommand cmd)
        {
            if (!cmd.Cache || (cmd.PreparedCondition is null && cmd.PreparedPreWhere is null))
                return;

            if (!cmd.ShapeScanned)
            {
                // The command was first prepared without hashing (storeInCache:false) and is now reused
                // through the cache, so its shape was never folded in. Do it now, once, before the normal
                // refresh path: otherwise a captured-collection lookup inside the condition would not be
                // in LookupPartitions and would be refused as sitting outside the condition.
                //
                // A provider without a row-value constructor must reject a tuple value list here as well,
                // before its shape is evaluated (same pinned message as the prepare-time preflight).
                EnsureProviderSupportsTupleInValues(cmd, cmd.PreparedCondition);
                EnsureProviderSupportsTupleInValues(cmd, cmd.PreparedPreWhere);
                cmd.LookupPartitions = null;
                Dictionary<Expression, InValuesPartition>? initial = null;
                var stable = true;

                if (cmd.PreparedCondition is not null)
                {
                    cmd.InValuesShapeHash = InValues.ComputeShapeHash(cmd.PreparedCondition, cmd, out var wherePartitions, out cmd.Prepared.WhereValueListShape, out var whereStable);
                    cmd.HasTopLevelInValues = cmd.Prepared.WhereValueListShape is not null;
                    stable &= whereStable;
                    initial = wherePartitions;
                    unchecked
                    {
                        cmd.WherePlanHash = (cmd.Prep?.WhereBasePlanHash ?? 0) * 13 + cmd.InValuesShapeHash;
                    }
                }

                if (cmd.PreparedPreWhere is not null)
                {
                    cmd.PreWhereShapeHash = InValues.ComputeShapeHash(cmd.PreparedPreWhere, cmd, out var preWherePartitions, out cmd.Prepared.PreWhereValueListShape, out var preStable);
                    cmd.HasPreWhereInValues = cmd.Prepared.PreWhereValueListShape is not null;
                    stable &= preStable;

                    if (preWherePartitions is { Count: > 0 })
                    {
                        initial ??= new Dictionary<Expression, InValuesPartition>(ReferenceEqualityComparer.Instance);

                        foreach (var (key, value) in preWherePartitions)
                            initial[key] = value;
                    }
                }

                cmd.InValuesPartitions = initial;
                cmd.ShapeValuesStable = stable;
                cmd.ShapeScanned = true;
                return;
            }

            // A stable shape (inline constants only) cannot change between executions, so the hash and
            // partitions computed by the first scan stay valid and the per-execution rebuild is skipped.
            if (cmd.ShapeValuesStable) return;

            // The shapes are recomputed from scratch: a captured collection or dictionary may have been
            // grown or reassigned between executions of the cached plan.
            cmd.LookupPartitions = null;
            Dictionary<Expression, InValuesPartition>? merged = null;

            if (cmd.HasTopLevelInValues && cmd.PreparedCondition is not null)
            {
                cmd.InValuesShapeHash = InValues.ComputeShapeHash(cmd.PreparedCondition, cmd, out var wherePartitions, out cmd.Prepared.WhereValueListShape, out _);
                merged = wherePartitions;
                unchecked
                {
                    cmd.WherePlanHash = (cmd.Prep?.WhereBasePlanHash ?? 0) * 13 + cmd.InValuesShapeHash;
                }
            }

            if (cmd.HasPreWhereInValues && cmd.PreparedPreWhere is not null)
            {
                cmd.PreWhereShapeHash = InValues.ComputeShapeHash(cmd.PreparedPreWhere, cmd, out var preWherePartitions, out cmd.Prepared.PreWhereValueListShape, out _);

                if (preWherePartitions is { Count: > 0 })
                {
                    merged ??= new Dictionary<Expression, InValuesPartition>(ReferenceEqualityComparer.Instance);

                    foreach (var (key, value) in preWherePartitions)
                        merged[key] = value;
                }
            }

            cmd.InValuesPartitions = merged;
        }

        private static void PrepareFrom(FromExpression? from, bool dontCalculateHash, CancellationToken cancellationToken, QueryCommand owner)
        {
            if (from?.SubQuery is not null)
            {
                if (!from.SubQuery._isPrepared)
                    from.SubQuery.PrepareCommand(dontCalculateHash, cancellationToken);

                TransferNestedFilterSkips(from.SubQuery, owner);
            }

            // A projection-source marker (a typed or data-modifying CTE read, or an equivalent derived
            // shape) exposes its readable columns through the command stored as ColumnShape. Prepare it
            // here, before PrepareColumns consults ColumnShape.SelectList for the identity/whole-shape
            // reuse path, so an already-built shape is never mistaken for an empty one.
            if (from?.ColumnShape is not null && !from.ColumnShape._isPrepared)
            {
                from.ColumnShape.PrepareCommand(dontCalculateHash, cancellationToken);
                TransferNestedFilterSkips(from.ColumnShape, owner);
            }

            if (from?.Pivot is not null)
                PrepareFrom(from.Pivot.Inner, dontCalculateHash, cancellationToken, owner);
        }

        /// <summary>
        /// Validates and attaches the source-level row lock requested for the primary source. The lock is
        /// transferred from <see cref="QueryCommand.SourceLockClause"/> onto the resolved source so it
        /// travels through clone/equality/plan-key like any other source metadata. Fail-closed:
        /// a whole-query lock cannot be combined with a source lock (they would be ambiguous); a
        /// source lock is only valid on a physical table source; and a dialect whose lock renderer does
        /// not opt into <see cref="ILockRenderer.SupportsSourceLocks"/> (MariaDB, SQLite, ClickHouse,
        /// in-memory) rejects it before any SQL is emitted.
        /// </summary>
        private static FromExpression? AttachPrimarySourceLock(QueryCommand cmd, FromExpression? from)
        {
            var primaryLock = cmd.SourceLockClause;
            var joins = cmd.Joins;
            var hasJoinSourceLock = joins is not null && Array.Exists(joins, static j => j.From.SourceLock is not null);
            if (primaryLock is null && !hasJoinSourceLock)
                return from;

            if (cmd.RowLock is not null)
                throw new InvalidOperationException(
                    "A whole-query ForUpdate/ForShare cannot be combined with a source-level lock; lock either the whole query or specific sources.");

            if (primaryLock is not null)
            {
                if (from is null || !IsLockablePhysicalSource(cmd, from))
                    throw new NotSupportedException(
                        "A source-level lock (FOR UPDATE OF) can only target a physical table source, not a derived/subquery/CTE/FromSql source.");

                from = from.WithSourceLock(primaryLock);
            }

            if (joins is not null)
            {
                for (var i = 0; i < joins.Length; i++)
                {
                    if (joins[i].From.SourceLock is not null && !IsLockablePhysicalSource(cmd, joins[i].From))
                        throw new NotSupportedException(
                            "A source-level lock (FOR UPDATE OF) can only target a physical table source, not an APPLY/derived/table-valued join source.");
                }
            }

            // The dialect capability is enforced when SQL is assembled (SqlBuilder) and by the in-memory
            // guard; it is not reachable from the engine-agnostic IDataContext here.
            return from;
        }

        /// <summary>
        /// Whether <paramref name="from"/> is a plain physical table source a source-level lock can target:
        /// a named table that is not a derived subquery, raw SQL, table expression, table-valued function,
        /// XML row-set, pivot or a declared CTE read.
        /// </summary>
        private static bool IsLockablePhysicalSource(QueryCommand cmd, FromExpression from)
            => !string.IsNullOrEmpty(from.Table)
                && from.SubQuery is null
                && from.TableFunction is null
                && from.Pivot is null
                && from.XmlNodes is null
                && from.RawSqlSource is null
                && from.TableExpressionOverride is null
                && from.ColumnShape is null
                && (cmd._ctes is not { Count: > 0 } ctes || !System.Linq.Enumerable.Any(ctes, c => string.Equals(c.Name, from.Table, StringComparison.OrdinalIgnoreCase)));

        // Moves the raw-source filter skips collected while preparing a nested command (a derived table,
        // CTE body, set-operation branch or correlated applied source) into the owning preparation, so the
        // planner emits them on the owner's cache miss. The child list is drained so a later or shared
        // preparation can never replay the warning (no duplication on a cache hit).
        private static void TransferNestedFilterSkips(QueryCommand child, QueryCommand owner)
        {
            if (ReferenceEquals(child, owner) || child.PendingRawSourceFilterSkips is not { Count: > 0 } childSkips)
                return;

            (owner.PendingRawSourceFilterSkips ??= []).AddRange(childSkips);
            child.PendingRawSourceFilterSkips = null;
        }

        private static void PrepareCtes(QueryCommand cmd, bool noHash, CancellationToken cancellationToken)
        {
            if (cmd._ctes is { Count: > 0 })
            {
                // A CTE body may itself carry a WITH (a query built as With(...).From(...) passed as the
                // body of another With). Flatten the declaration tree into one ordered list before the
                // plan hash is taken and before the SQL pass, so every provider sees a single top-level
                // WITH (SQL Server rejects WITH inside a derived table). Definitions are shared, not
                // mutated.
                cmd._ctes = CteHoister.Hoist(cmd._ctes);

                var dialect = (cmd._dataContext as DataContext)?.Dialect;

                for (var (i, cnt) = (0, cmd._ctes!.Count); i < cnt; i++)
                {
                    var cte = cmd._ctes[i];

                    // Fail closed before anything else happens to a CTE: on a dialect that requires
                    // UNION ALL in a recursive CTE (SQL Server), a legacy distinct UNION must not reach
                    // the body preparation, execution or the plan cache.
                    cte.EnsureRecursiveUnionSupported(dialect);

                    if (cte.RecursiveReference is { } recursive)
                    {
                        // The typed recursive step shape is validated on every preparation (not only on
                        // the cache miss), so the plan cache cannot bypass the anchor/step contract.
                        if (!cte.Query.IsPrepared)
                            cte.Query.PrepareCommand(noHash, cancellationToken);

                        TransferNestedFilterSkips(cte.Query, cmd);
                        ValidateRecursiveShape(cte, recursive);
                        continue;
                    }

                    if (!cte.Query.IsPrepared)
                        cte.Query.PrepareCommand(noHash, cancellationToken);
                    TransferNestedFilterSkips(cte.Query, cmd);

                    // An INSERT ... SELECT used as a data-modifying CTE body renders its source select
                    // in the enclosing statement, so the source must be prepared like any other command.
                    if (cte.Mutation is { Source: { } mutationSource })
                    {
                        if (!mutationSource.IsPrepared)
                            mutationSource.PrepareCommand(noHash, cancellationToken);
                        TransferNestedFilterSkips(mutationSource, cmd);
                    }

                    // A data-modifying CTE is a side-effecting statement: never share its plan, because
                    // the mutation's shape (row count, target columns) is not fully captured by the CTE
                    // query. The planner detects the mutation through QueryCommand.HasDataModifyingCte
                    // and bypasses the plan cache call-locally (storeInCache := false) rather than
                    // mutating the command's sticky Cache flag here, which would leak to every later
                    // query on a shared context command.
                }
            }

            // A declaration nested anywhere else (a derived-table subquery, a correlated reference or a
            // set-operation branch) cannot be hoisted into the top-level WITH; fail before emitting the
            // non-portable nested form instead of rendering invalid SQL. Commands without declarations
            // are checked too, so `From(<query that carries a WITH>)` fails fast rather than nesting.
            // Iteration 14 proposal 3: a leaf command (no own declaration, no outgoing command edge can
            // carry one) cannot hide an unhoisted declaration, so the diagnostic walk is skipped. Any
            // edge keeps the unchanged check, so a declaration below a SubQuery/ColumnShape/Pivot/join/
            // union/reference/temp-table/LINQ source still fails fast.
            if (CteHoister.HasOutgoingCommandEdges(cmd))
                CteHoister.EnsureNoUnhoistedCtes(cmd, cmd._ctes ?? Array.Empty<CteDefinition>());

            if (cmd._ctes is not { Count: > 0 } || cmd._dontCache || noHash)
                return;

            XxHash32 hash = new();
            unchecked
            {
                for (var (i, cnt) = (0, cmd._ctes.Count); i < cnt; i++)
                {
                    var cte = cmd._ctes[i];
                    hash.Add(cte.Name);
                    hash.Add(cte.Recursive);
                    hash.Add(cte.TypedProjection);
                    if (cte.MaxRecursion is int maxRecursion)
                        hash.Add(maxRecursion);
                    // Hash the body without its own nested declarations: after the hoist above they are
                    // already represented as separate top-level entries, and the equivalent flat
                    // With(...).With(...) chain carries no nested list on the body. Including them here
                    // would double-count and give the nested and flat forms different plan keys.
                    hash.Add(cmd.GetQueryPlanEqualityComparer().GetCteBodyHashCode(cte.Query));
                }
                cmd.CtesPlanHash = hash.ToHashCode();
            }
        }

        /// <summary>
        /// Folds the statement-level query hints into the plan key. Hints change the emitted SQL, so a
        /// command with hints must not share a cached plan with an otherwise identical command without
        /// them (or with different ones).
        /// </summary>
        private static void PrepareHints(QueryCommand cmd, bool noHash)
        {
            if (cmd._hints is not { Count: > 0 } hints) return;
            if (cmd._dontCache || noHash) return;

            XxHash32 hash = new();
            unchecked
            {
                for (var (i, cnt) = (0, hints.Count); i < cnt; i++)
                    hash.Add(hints[i]);

                cmd.HintsPlanHash = hash.ToHashCode();
            }
        }

        private static readonly MethodInfo CountAllMI = typeof(CommonFunctions).GetMethod(nameof(CommonFunctions.count), [typeof(object[])])!;
    private static readonly MethodInfo AbsMI = typeof(Math).GetMethod(nameof(Math.Abs), [typeof(long)])!;

    /// <summary>
    /// Wraps a scalar-subquery projection in a
    /// <c>case when count(*) &gt; 1 then &lt;numeric overflow&gt; else value end</c> guard so a dialect
    /// without scalar-subquery cardinality enforcement (SQLite) raises a database error on a second row
    /// instead of silently returning the first. Non-numeric projections are left untouched; the dialect
    /// rejects those (<see cref="QueryCommand.IsCardinalityGuardable"/>).
    /// </summary>
    private static Expression WrapSingleScalarCardinalityGuard(Expression expression)
    {
        if (expression is not LambdaExpression lambda || !QueryCommand.IsCardinalityGuardable(lambda.Body.Type))
            return expression;

        var count = Expression.Call(CommonFunctions.SQLExpression, CountAllMI, Expression.NewArrayInit(typeof(object)));
        var moreThanOne = Expression.GreaterThan(count, Expression.Constant(1));
        var overflow = Expression.Call(AbsMI, Expression.Constant(long.MinValue));
        var body = Expression.Condition(moreThanOne, Expression.Convert(overflow, lambda.Body.Type), lambda.Body);
        return Expression.Lambda(body, lambda.Parameters);
    }

    private static (SelectExpression[]?, int) PrepareColumns(QueryCommand cmd, bool noHash, Type? srcType, CancellationToken cancellationToken)
        {
            var selectList = cmd._selectList;
            // A reused select list already carries its scalar/row shape. Reset the flag only
            // when preparing a new list or when the caller is ignoring columns altogether.
            if (selectList is null || cmd.IgnoreColumns)
                cmd.OneColumn = false;

            int columnsPlanHash = 7;
            if (selectList is null && !cmd.IgnoreColumns)
            {
                if (cmd._from is { BatchTableVariableOwner: not null, ColumnShape: { SelectList: { } tableColumns } shape }
                    && (cmd.ProjectionType ?? srcType) == shape.ResultType
                    && cmd._joins is not { Length: > 0 }
                    && (cmd._exp is null || cmd._exp.Body is ParameterExpression))
                {
                    if (!cmd._dontCache && !noHash)
                    {
                        var comparer = cmd.GetSelectExpressionPlanEqualityComparer();
                        foreach (var column in tableColumns)
                            columnsPlanHash = unchecked(columnsPlanHash * 13 + comparer.GetHashCode(column));
                    }

                    return (tableColumns, columnsPlanHash);
                }

                var contextMetadata = cmd._dataContext as IContextEntityMetadata;
                if (cmd._exp is not null)
                {
                    // Resolve the projection source metadata once: it is consulted for every projected
                    // column (duration unit, converter), so the shared lookup is not repeated per column.
                    var srcMetadata = srcType is null ? null : FindRegisteredMetadata(contextMetadata, srcType);

                    // JSON-only preparation: an explicit construction that contains nested objects, arrays
                    // or expanded entity items is captured as a recursive JSON shape and its scalar
                    // descendants are lowered into this select list. The captured shape is stored on the
                    // command for the JSON layer; ordinary preparation is untouched when the projection is
                    // flat or the command was not prepared by the JSON terminal.
                    if (cmd.JsonShapeMode
                        && TryPrepareJsonShapeColumns(cmd, noHash, srcMetadata, cancellationToken, out var jsonRoot, out var jsonColumns, out var jsonColumnsPlanHash))
                    {
                        cmd.JsonShape = jsonRoot;
                        return (jsonColumns, jsonColumnsPlanHash);
                    }

                    // §6: a System.Tuple is not a supported whole-row shape for a column-shape source
                    // (a typed CTE, or a data-modifying CTE read). The tuple is projected as one opaque
                    // column, which the typed member reader cannot address: an identity read renders an
                    // empty select list and an ItemN read a positional expression with no row operand
                    // ("().fN"), i.e. broken SQL. Fail fast with a clear message instead. ValueTuple is
                    // already rejected while classifying the defining body; the legacy derived-table path
                    // shares this pre-existing limitation (see the code-smells review finding 65).
                    if (cmd._from?.ColumnShape?.SelectList is { Length: > 0 } columnShape)
                    {
                        for (var i = 0; i < columnShape.Length; i++)
                        {
                            if (TypeFacts.IsTupleType(columnShape[i].PropertyType))
                                throw new NotSupportedException(
                                    $"The projection source '{cmd._from.Table}' exposes the System.Tuple column '{columnShape[i].PropertyType}', which cannot be read through a typed CTE; project the tuple's elements as separate columns instead.");
                        }
                    }

                    // A bare member projection of a value-converted property is a single column whose
                    // converter has to reach materialization; computed once so the scalar branch and its
                    // condition do not each scan the entity metadata. A typed-CTE projection source
                    // (ColumnShape) carries its defining select list, so a member read over it inherits
                    // the converter even when the projection type itself has no entity metadata (for
                    // example an anonymous or DTO shape).
                    var bodyConverter = cmd._exp.Body is MemberExpression
                        ? ResolveConverter(srcMetadata, cmd._exp.Body) ?? ResolveShapeConverter(cmd, cmd._exp.Body)
                        : null;

                    // A streaming named-column accessor projects one LOB column even though its CLR type
                    // (Stream/TextReader) is not one of the scalar types in IsSingleColumnProjection.
                    var bodyIsStreaming = TableAliasAccessors.IsStreaming(cmd._exp.Body);

                    // Ordered pre-classification guards (§T313, #313). The column-shape branches below
                    // decide how a body becomes a select list; a body that matches none of them falls
                    // through to complex row materialization, where an enum result type surfaces as a
                    // CLR constructor failure. Both guards therefore run before the classification chain
                    // and never reach it: first the DateTimeOffset fail-closed guard shared with the
                    // projection visitor (a bare Select(x => value.DayOfWeek) never visits its receiver
                    // chain), then the enum scalar refusal, which is bypassed by a value converter.
                    //
                    // These two guards apply only when NeedMapping is true: mapping a row back from columns
                    // is what a bare enum / untranslated DateTimeOffset scalar body cannot survive, while
                    // the in-memory provider materializes its projections itself and evaluating such a
                    // member client-side is a supported behaviour there (plan revision r2).
                    if (cmd._dataContext!.NeedMapping)
                    {
                        MemberTranslator.ThrowIfUnsupportedDateTimeOffsetAccess(cmd._exp.Body);

                        if (bodyConverter is null
                            && (Nullable.GetUnderlyingType(cmd._exp.Body.Type) ?? cmd._exp.Body.Type).IsEnum)
                            throw new NotSupportedException(
                                "Enum scalar projections without a value converter are not supported in a server-side query.");
                    }

                    // A whole-projection (identity) read over a column-shape source
                    // (a data-modifying CTE or an equivalent derived shape) reuses that slot-tagged shape
                    // instead of falling through with no columns. TryBuildProjectionSelectList's reuse
                    // branch supplies the per-slot columns and their stored aliases.
                    if (TypeFacts.UnwrapConvert(cmd._exp.Body) is ParameterExpression
                        && cmd._from?.ColumnShape is not null
                        && (cmd.ProjectionType ?? srcType!).IsAssignableTo(typeof(IProjection))
                        && TryBuildProjectionSelectList(cmd, noHash, cmd.ProjectionType ?? srcType!, cancellationToken, out var identityProjectionColumns))
                    {
                        selectList = identityProjectionColumns;
                        if (!cmd._dontCache && !noHash)
                            for (var i = 0; i < identityProjectionColumns.Length; i++) unchecked
                            {
                                columnsPlanHash = columnsPlanHash * 13 + identityProjectionColumns[i].PlanHashCode;
                            }
                    }
                    // A scalar (single-column) projection source read as a whole value reuses its one
                    // readable column. The source parameter has no member to resolve, so without this the
                    // scalar read would render an empty select list.
                    else if (TypeFacts.UnwrapConvert(cmd._exp.Body) is ParameterExpression
                        && cmd._from?.ColumnShape?.SelectList is { Length: 1 } scalarShape
                        && TypeFacts.IsSingleColumnProjection(scalarShape[0].PropertyType))
                    {
                        cmd.OneColumn = true;
                        selectList = [ProjectionOutputColumn(scalarShape[0])];
                        if (!cmd._dontCache && !noHash) unchecked
                        {
                            columnsPlanHash = columnsPlanHash * 13 + scalarShape[0].PlanHashCode;
                        }
                    }
                    // A whole-projection (identity) read over a mapped single physical source
                    // (From<T>().Select(x => x)) reuses the ordinary entity column selection and its
                    // cache instead of falling through with no columns (#306). The column-shape arms
                    // above keep precedence: a typed-CTE/derived source is resolved from its own
                    // defining select list, and this arm is reached only when there is no ColumnShape.
                    // A joined projection item is a member read and stays in the branch below, so a
                    // bare parameter body can only mean the source itself. The projected type must be
                    // exactly the source/entity type: a whole-object conversion to an unrelated type
                    // (`(object)x`) is not an identity projection and must not become one. A
                    // dynamic-columns-store entity is refused here rather than cached without its
                    // store column, which would poison the shared SelectListCache entry the ordinary
                    // projection-less path builds for the same type.
                    //
                    // T356 (#347): the arm also requires at least one mapped property, which is exactly
                    // the condition under which EntitySelectListBuilder.Build yields columns. The metadata
                    // cache can hold an auto-registered entry for a scalar CLR type (the raw/bind path
                    // registers any result type), and such an entry maps no properties: it is not a
                    // mapped entity. Building from it produced an EMPTY list that was written to
                    // SelectListCache under the scalar type, so every later identity read of a
                    // single-column derived source of that type resolved to a zero-column projection
                    // ("select ... from" with no items / "The prepared select list is empty"). With the
                    // guard the scalar arm below owns that shape, warm and cold alike.
                    else if (TypeFacts.UnwrapConvert(cmd._exp.Body) is ParameterExpression
                        && cmd._from?.ColumnShape is null
                        && cmd._dataContext!.NeedMapping
                        && cmd._exp.Body.Type == (cmd.ProjectionType ?? srcType)
                        && FindRegisteredMetadata(contextMetadata, cmd._exp.Body.Type) is { } identityMeta
                        && identityMeta.DynamicColumnsStore is null
                        && identityMeta.Properties.Count > 0)
                    {
                        var identityType = cmd._exp.Body.Type;
                        // An empty entry is never a usable column shape: treat it as a miss so a
                        // hand-seeded or legacy empty entry cannot shadow the ordinary build. This
                        // cannot create one, because the arm requires mapped properties and the helper
                        // emits exactly one column per property.
                        if (contextMetadata is not null
                            || !DataContextCache.SelectListCache.TryGetValue(identityType, out var identityColumns)
                            || identityColumns.Length == 0)
                        {
                            // Same helper the ordinary projection-less path uses; the per-column plan
                            // hash is folded in below and stored with the entry so a later read of
                            // either shape sees the identical cached metadata.
                            var (identityBuiltColumns, _) = EntitySelectListBuilder.Build(identityType, identityMeta, cancellationToken);
                            identityColumns = identityBuiltColumns;
                            if (!cmd._dontCache && !noHash)
                            {
                                for (var i = 0; i < identityColumns.Length; i++)
                                    identityColumns[i].PlanHashCode = cmd.GetSelectExpressionPlanEqualityComparer().GetHashCode(identityColumns[i]);
                                if (contextMetadata is null)
                                    DataContextCache.SelectListCache[identityType] = identityColumns;
                            }
                        }

                        selectList = identityColumns;
                        if (!cmd._dontCache && !noHash) unchecked
                        {
                            for (var i = 0; i < selectList.Length; i++)
                                columnsPlanHash = columnsPlanHash * 13 + selectList[i].PlanHashCode;
                        }
                    }
                    else if (cmd._dataContext!.NeedMapping && PrepareNullableNamedRow(cmd, cancellationToken) is { } nullableRow)
                    {
                        selectList = nullableRow;
                        if (!cmd._dontCache && !noHash)
                        {
                            var comparer = cmd.GetSelectExpressionPlanEqualityComparer();
                            foreach (var column in nullableRow)
                            {
                                column.PlanHashCode = comparer.GetHashCode(column);
                                columnsPlanHash = unchecked(columnsPlanHash * 13 + column.PlanHashCode);
                            }
                        }
                    }
                    else if (TryGetDirectEntityItem(cmd, out var directItemType, out var directSlot, out var directMemberName, out var directItemExpression))
                    {
                        // A direct whole-entity projection of a recognized joined projection item
                        // (Select(p => p.ItemN)): expand the item into its mapped scalar columns so the
                        // SQL path reads exactly the selected entity's columns (the agreed equivalent of
                        // tN.*), tagged so the materializer rebuilds the entity and yields null on the
                        // missing outer-join side. Recognized before the scalar-member branches and only
                        // for a confirmed Projection<T...>.ItemN.
                        if (cmd._dataContext!.NeedMapping)
                        {
                            var directColumns = new List<SelectExpression>();
                            if (!TryExpandEntityItem(directItemType, directItemExpression, directSlot, null, null, directColumns, cancellationToken))
                            {
                                // The recognizer already proved a mapped entity, so a refused expansion
                                // means the build was cancelled. Never leave the select list empty.
                                cancellationToken.ThrowIfCancellationRequested();
                                throw new QueryPreparationException(
                                    $"Cannot expand the projected entity item '{directItemType.Name}'; it is not a supported mapped entity.");
                            }

                            selectList = directColumns.ToArray();
                            for (var i = 0; i < selectList.Length; i++)
                            {
                                selectList[i].Index = i;
                                if (!cmd._dontCache && !noHash)
                                {
                                    selectList[i].PlanHashCode = cmd.GetSelectExpressionPlanEqualityComparer().GetHashCode(selectList[i]);
                                    columnsPlanHash = columnsPlanHash * 13 + selectList[i].PlanHashCode;
                                }
                            }
                        }
                        else
                        {
                            // The in-memory source row already carries the entity item (or the outer-join
                            // null), so read the item object itself instead of re-materializing it from
                            // flattened columns; a scalar-default presence heuristic would turn a present
                            // all-default entity into a missing one.
                            cmd.OneColumn = true;
                            var directVisitor = new CorrelatedQueryExpressionVisitor(cmd._dataContext!, cmd, cancellationToken, cmd._dataContext!.Logger) { ProjectionMode = true };
                            var directSelect = directVisitor.Visit(cmd._exp);
                            var directColumn = new SelectExpression(directItemType)
                            {
                                Index = 0,
                                PropertyName = directMemberName,
                                Expression = directSelect,
                            };
                            if (!cmd._dontCache && !noHash)
                            {
                                directColumn.PlanHashCode = cmd.GetSelectExpressionPlanEqualityComparer().GetHashCode(directColumn);
                                columnsPlanHash = columnsPlanHash * 13 + directColumn.PlanHashCode;
                            }

                            selectList = [directColumn];
                        }
                    }
                    // A top-level generic ValueTuple.Create factory call is the same unsupported
                    // projection as the explicit ValueTuple constructor below: no classification
                    // branch produces a select list for it, so without this guard it reaches row
                    // materialization and leaks the raw constructor-arity ArgumentException. Refuse it
                    // during preparation, before dialect dispatch. The guard is top-level only (a
                    // nested factory inside an anonymous/DTO member keeps its existing diagnostic) and
                    // mapping-only (the in-memory provider evaluates projections client-side and keeps
                    // its measured baseline).
                    else if (cmd._dataContext!.NeedMapping
                        && cmd._exp.Body is MethodCallExpression valueTupleFactory
                        && valueTupleFactory.Method is { IsStatic: true } valueTupleFactoryMethod
                        && valueTupleFactoryMethod.Name == nameof(ValueTuple.Create)
                        && valueTupleFactoryMethod.DeclaringType == typeof(ValueTuple)
                        && valueTupleFactoryMethod.IsGenericMethod
                        && valueTupleFactoryMethod.GetGenericArguments().Length is >= 1 and <= 8
                        && IsValueTupleFactoryResult(valueTupleFactory.Type))
                    {
                        throw new NotSupportedException(
                            $"The ValueTuple projection '{valueTupleFactory.Type}' at Select position 0 is not supported; project an explicit type or use Tuple.Create.");
                    }
                    else if (cmd._exp.Body is NewExpression ctor && !TypeFacts.IsSingleColumnProjection(ctor.Type))
                    {
                        // A ValueTuple construction is not a supported Select projection: this path
                        // expands a NewExpression into one column per constructor argument, which would
                        // split the tuple into ItemN columns the row mapper cannot bind (and a typed CTE
                        // read renders a broken positional element expression). There is no tuple-column
                        // support in this classification path; fail fast rather than emit a wrong shape.
                        // The native row-value surface (Tuple.Create / Tuple<...>) is rendered as a single
                        // column by TupleSqlTranslator; ValueTuple gets no new support here.
                        if (TypeFacts.IsValueTupleType(ctor.Type))
                            throw new NotSupportedException(
                                $"The ValueTuple projection '{ctor.Type}' at Select position 0 is not supported; project an explicit type or use Tuple.Create.");

                        var args = ctor.Arguments;
                        var argsCount = args.Count;

                        var expanded = new List<SelectExpression>(argsCount);

                        var innerQueryVisitor = new CorrelatedQueryExpressionVisitor(cmd._dataContext!, cmd, cancellationToken, cmd._dataContext!.Logger) { ProjectionMode = true };
                        using var outerScope = innerQueryVisitor.PushOuter(cmd._exp.Parameters[0]);
                        var isGroupRow = cmd._dataContext!.NeedMapping
                            && ctor.Type.IsGenericType && ctor.Type.GetGenericTypeDefinition() == typeof(QueryableGroupRow<,>);
                        for (var idx = 0; idx < argsCount; idx++)
                        {
                            cancellationToken.ThrowIfCancellationRequested();

                            var arg = args[idx];
                            var ctorParam = ctor.Constructor!.GetParameters()[idx];

                            if (isGroupRow && idx < 2 && arg is NewExpression { Constructor: { } valueConstructor,
                                Members: not null, Arguments.Count: > 0 } valueShape
                                && valueShape.Arguments.All(value => TypeFacts.IsSingleColumnProjection(value.Type)
                                    || RawMapperFactory.IsScalarType(value.Type)))
                            {
                                var item = new ProjectionEntityItem(idx, arg.Type, null) { ValueConstructor = valueConstructor };
                                for (var component = 0; component < valueShape.Arguments.Count; component++)
                                {
                                    var value = valueShape.Arguments[component];
                                    var column = BuildColumn(value, value.Type, $"{ctorParam.Name}_{component}", null);
                                    column.ProjectionItem = item;
                                    expanded.Add(column);
                                }

                                continue;
                            }

                            // An entity-typed projection item (for example Right = p.Item2) is expanded
                            // into its mapped scalar columns so the SQL row mapper can read them; the
                            // materializer rebuilds the entity from the group (and produces null when
                            // every column is SQL NULL, i.e. the missing side of an outer join).
                            if (cmd._dataContext!.NeedMapping
                                && (TryExpandNullableNamedRow(arg, idx, ctor.Members?[idx] as PropertyInfo, innerQueryVisitor, expanded)
                                    || TryExpandEntityItem(ctorParam.ParameterType, arg, idx, null, innerQueryVisitor, expanded, cancellationToken, isSourceRow: IsSourceRowExpression(cmd, arg))))
                                continue;

                            // Carry authored members into the mapper instead of resolving them from the result type by name.
                            expanded.Add(BuildColumn(arg, ctorParam.ParameterType, ctorParam.Name!, ctor.Members?[idx] as PropertyInfo));
                        }

                        SelectExpression BuildColumn(Expression argument, Type type, string name, PropertyInfo? member)
                        {
                            var (durationUnit, durationPrecision) = ResolveDuration(srcMetadata, argument);
                            var converter = ResolveConverter(srcMetadata, argument) ?? ResolveShapeConverter(cmd, argument);
                            var column = new SelectExpression(type)
                            {
                                Index = expanded.Count,
                                PropertyName = name,
                                MaterializerMember = member,
                                Expression = innerQueryVisitor.Visit(argument),
                                DurationUnit = durationUnit,
                                DurationPrecision = durationPrecision,
                                ProviderType = converter?.ProviderType,
                                Converter = converter,
                                IsLobStreaming = TableAliasAccessors.IsStreaming(argument),
                            };
                            column.DefaultOnNull = !column.Nullable && CorrelatedQueryExpressionVisitor.IsOrDefaultScalar(argument);
                            TagWideCountNarrowing(column, cmd);
                            return column;
                        }

                        selectList = expanded.ToArray();
                        for (var i = 0; i < selectList.Length; i++)
                            selectList[i].Index = i;

                        if (!cmd._dontCache && !noHash) unchecked
                        {
                            for (var i = 0; i < selectList.Length; i++)
                            {
                                selectList[i].PlanHashCode = cmd.GetSelectExpressionPlanEqualityComparer().GetHashCode(selectList[i]);
                                columnsPlanHash = columnsPlanHash * 13 + selectList[i].PlanHashCode;
                            }
                        }
                    }
                    else if (TypeFacts.IsSingleColumnProjection(cmd._exp.Body.Type)
                         // Boxing a scalar changes the CLR result type, not the SQL column shape.
                         || (cmd._exp.Body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked,
                                 Type: var boxedType, Method: null } boxed
                             && boxedType == typeof(object)
                             && TypeFacts.IsSingleColumnProjection(boxed.Operand.Type))
                         || (cmd._exp.Body is MemberExpression { Member.DeclaringType: { IsGenericType: true } owner }
                             && owner.GetGenericTypeDefinition() == typeof(SqlFunctions.IRangeMinusMultiRow<>))
                        || bodyIsStreaming
                        || (cmd._exp.Body is not NewExpression && TypeFacts.IsTupleType(cmd._exp.Body.Type))
                        || bodyConverter is not null)
                    {

                        cmd.OneColumn = true;
                        var innerQueryVisitor = new CorrelatedQueryExpressionVisitor(cmd._dataContext!, cmd, cancellationToken, cmd._dataContext!.Logger) { ProjectionMode = true };
                        var selectExp = innerQueryVisitor.Visit(cmd._exp);
                        var (scalarDurationUnit, scalarDurationPrecision) = ResolveDuration(srcMetadata, cmd._exp.Body);

                        // SQL supplies the operand type; the mapper boxes the result after null handling.
                        var columnType = cmd._exp.Body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked,
                                Type: var boxedResultType, Method: null } conversion
                            && boxedResultType == typeof(object) && TypeFacts.IsSingleColumnProjection(conversion.Operand.Type)
                                ? conversion.Operand.Type
                                : cmd._exp.Body.Type;
                        var selExp = new SelectExpression(columnType)
                        {
                            // The output alias of a direct member projection (x.Id) is the member name;
                            // storing it lets a typed CTE read over this shape resolve the member by its
                            // output alias (FindQueryCommand matches PropertyName). An unaliased computed
                            // scalar has no member name, so it carries a stable generated output name
                            // instead; a typed CTE declaration aliases it and the consumer references it.
                            PropertyName = (TypeFacts.UnwrapConvert(cmd._exp.Body) as MemberExpression)?.Member.Name,
                            Expression = selectExp,
                            DurationUnit = scalarDurationUnit,
                            DurationPrecision = scalarDurationPrecision,
                            ProviderType = bodyConverter?.ProviderType,
                            Converter = bodyConverter,
                            IsLobStreaming = bodyIsStreaming,
                        };
                        // An unaliased computed scalar carries no member name; give it a stable output
                        // identifier so a typed CTE declaration can alias it and a consumer can read it.
                        if (selExp.PropertyName is null)
                            selExp.OutputName = "c0";
                        // A dialect that does not enforce scalar-subquery cardinality (SQLite) would
                        // silently return the first row for Single/SingleOrDefault, so wrap the
                        // projection in a guard that raises a database error on a second row.
                        if (cmd.SingleScalar
                            && (cmd._dataContext as DataContext)?.Dialect is { EnforcesScalarSubqueryCardinality: false })
                            selExp.Expression = WrapSingleScalarCardinalityGuard(selExp.Expression);
                        selExp.DefaultOnNull = !selExp.Nullable && CorrelatedQueryExpressionVisitor.IsOrDefaultScalar(cmd._exp.Body);
                        TagWideCountNarrowing(selExp, cmd);
                        if (!cmd._dontCache && !noHash)
                            selExp.PlanHashCode = cmd.GetSelectExpressionPlanEqualityComparer().GetHashCode(selExp);

                        if (!cmd._dontCache && !noHash) unchecked
                            {
                                columnsPlanHash = columnsPlanHash * 13 + selExp.PlanHashCode;
                            }

                        selectList = [selExp];
                    }
                    else if (cmd._exp.Body is MemberInitExpression init)
                    {
                        var bindings = init.Bindings;
                        var bindingsCount = bindings.Count;

                        selectList = new SelectExpression[bindingsCount];

                        var innerQueryVisitor = new CorrelatedQueryExpressionVisitor(cmd._dataContext!, cmd, cancellationToken, cmd._dataContext!.Logger) { ProjectionMode = true };
                        using var outerScope = innerQueryVisitor.PushOuter(cmd._exp.Parameters[0]);
                        for (var idx = 0; idx < bindingsCount; idx++)
                        {
                            cancellationToken.ThrowIfCancellationRequested();

                            var binding = bindings[idx] as MemberAssignment;
                            var (bindingDurationUnit, bindingDurationPrecision) = ResolveDuration(srcMetadata, binding!.Expression);
                            var bindingConverter = ResolveConverter(srcMetadata, binding.Expression) ?? ResolveShapeConverter(cmd, binding.Expression);

                            var selExp = new SelectExpression(((PropertyInfo)binding!.Member).PropertyType)
                            {
                                Index = idx,
                                PropertyName = binding.Member.Name!,
                                // The member is already resolved here; carry it for the materializer so it
                                // binds the member-init slot through the column instead of re-resolving
                                // it from the runtime-typed result type by name. Not PropertyInfo: a
                                // projected DTO column is not entity-derived.
                                MaterializerMember = binding.Member as PropertyInfo,
                                Expression = innerQueryVisitor.Visit(binding.Expression),
                                DurationUnit = bindingDurationUnit,
                                DurationPrecision = bindingDurationPrecision,
                                ProviderType = bindingConverter?.ProviderType,
                                Converter = bindingConverter,
                                IsLobStreaming = TableAliasAccessors.IsStreaming(binding.Expression),
                            };
                            selExp.DefaultOnNull = !selExp.Nullable && CorrelatedQueryExpressionVisitor.IsOrDefaultScalar(binding.Expression);
                            TagWideCountNarrowing(selExp, cmd);
                            if (!cmd._dontCache && !noHash)
                                selExp.PlanHashCode = cmd.GetSelectExpressionPlanEqualityComparer().GetHashCode(selExp);
                            selectList[idx] = selExp;

                            if (!cmd._dontCache && !noHash) unchecked
                                {

                                    columnsPlanHash = columnsPlanHash * 13 + selExp.PlanHashCode;
                                }
                        }


                    }
                    // A bare top-level DOM scalar projection (x => x.Doc where Doc is a bare
                    // JsonObject/JsonDocument/JsonElement property with no [JsonColumn] converter) is
                    // not handled by any projection shape: the single-column branch only recognizes the
                    // exact JsonNode type, so no branch matches and the select list would stay empty
                    // (the row mapper then fails with an opaque "Incorrect number of arguments for
                    // constructor"). Fail early with a clear message instead. The wrapped form
                    // (Select(x => new { x.Doc })) expands through the NewExpression branch above and an
                    // attributed [JsonColumn] DOM property carries a converter, so neither is affected.
                    else if (TypeFacts.UnwrapConvert(cmd._exp.Body) is MemberExpression domMember
                        && TypeFacts.IsBareDomScalar(domMember.Type))
                    {
                        throw new NotSupportedException(
                            $"The bare top-level scalar projection '{domMember.Type}' at Select position 0 is not supported; project it inside a named shape (for example Select(x => new {{ x.Doc }}) or a DTO) instead.");
                    }
                    // A bare projection of a range-returning PostgreSQL function over a mapped
                    // [RangeColumns] pair has no scalar SQL form and no projection shape, so without this
                    // guard the select list stays empty and the row mapper fails with the opaque
                    // "Incorrect number of arguments for constructor". Reject it during preparation with
                    // the same diagnostic the rendering guards produce. The check is metadata-only (no
                    // visitor construction, no cache mutation) and only classifies the existing
                    // RangeReturning set; anonymous projections and predicates keep their earlier
                    // translator path unchanged.
                    else if (RangeColumnsSqlTranslator.IsRangeReturningOverPair(cmd._exp.Body, srcType, out var rangeReturningName))
                    {
                        RangeColumnsSqlTranslator.ThrowRangeReturningOverPair(rangeReturningName!);
                    }
                    // Final invariant: a structural direct-projection read (Select(p => p.ItemN)) that no
                    // earlier branch handled and whose item is not a mapped entity must fail closed. The
                    // scalar/tuple/DOM branches above run first, so this guard never masks a supported
                    // scalar; it only prevents an empty select list for a non-mapped reference-type item.
                    else if (TryGetProjectionItemMember(cmd, out var unmappedItemType, out _, out _, out _)
                        && RequiresMappingButUnmapped(cmd, unmappedItemType))
                    {
                        throw new NotSupportedException(
                            $"The projection item '{unmappedItemType}' at Select position 0 is not a mapped entity and cannot be projected as a whole; project its columns explicitly or use a mapped entity type.");
                    }
                    // A cast of the item to an unrelated result type is not a supported whole-entity
                    // projection either; fail closed rather than emit an empty select list.
                    else if (IsUnrelatedCastOfProjectionItem(cmd, out var castItemType))
                    {
                        throw new NotSupportedException(
                            $"The projection item '{castItemType}' at Select position 0 is cast to an unrelated result type and cannot be projected as a whole; project its columns explicitly or use a mapped entity type.");
                    }
                }
                else
                {
                    if (srcType is null)
                        throw new QueryPreparationException("Lambda expression or source type must exists");

                    if ((cmd.ProjectionType ?? srcType) == srcType
                        && TypeFacts.IsSingleColumnProjection(srcType)
                        && cmd._from?.ColumnShape?.SelectList is { Length: 1 } scalarIdentityShape
                        && scalarIdentityShape[0].PropertyType == srcType)
                    {
                        // A scalar (single-column) projection source read as a whole value (for example
                        // ctx.From(scalarCte).ToList()): the source parameter has no member to resolve, so
                        // reuse the shape's one readable column instead of falling into entity mapping.
                        cmd.OneColumn = true;
                        selectList = [ProjectionOutputColumn(scalarIdentityShape[0])];
                        if (!cmd._dontCache && !noHash) unchecked
                        {
                            columnsPlanHash = columnsPlanHash * 13 + scalarIdentityShape[0].PlanHashCode;
                        }
                    }
                    else if (cmd._dataContext!.NeedMapping
                        && (cmd.ProjectionType ?? srcType).IsAssignableTo(typeof(IProjection))
                        && TryBuildProjectionSelectList(cmd, noHash, cmd.ProjectionType ?? srcType, cancellationToken, out var projectionColumns))
                    {
                        selectList = projectionColumns;
                        if (!cmd._dontCache && !noHash)
                            for (var i = 0; i < projectionColumns.Length; i++) unchecked
                            {
                                columnsPlanHash = columnsPlanHash * 13 + projectionColumns[i].PlanHashCode;
                            }
                    }
                    else if (cmd._dataContext!.NeedMapping)
                    {
                        // T300 (#300): a single-column scalar derived source (a member projection,
                        // a computed scalar exposed by the derived boundary, or a set-operation
                        // command) materialises as a scalar. This branch runs BEFORE the process-wide
                        // SelectListCache read below: that entry can have been created by an earlier
                        // scalar read for object materialisation, and reusing it left OneColumn false,
                        // which produced "Cannot get ctor from System.Int32" only on the warm path.
                        // The branch therefore neither reads nor writes SelectListCache.
                        if (cmd._from?.ColumnShape is null
                            && cmd._from?.SubQuery?.SelectList is { Length: 1 } scalarDerivedShape
                            && (cmd.ProjectionType ?? srcType) == srcType
                            && TypeFacts.IsSingleColumnProjection(srcType)
                            && scalarDerivedShape[0].PropertyType == srcType)
                        {
                            var scalarDerivedColumn = scalarDerivedShape[0];
                            if (scalarDerivedColumn.PropertyName is null && scalarDerivedColumn.OutputName is null)
                            {
                                throw new QueryPreparationException(
                                    "Cannot materialize scalar derived source: its single output column has no usable SQL name. " +
                                    "Project to a named property, for example Select(v => new { Value = v }).");
                            }

                            cmd.OneColumn = true;
                            var scalarPassThrough = DerivedPassThroughColumn(scalarDerivedColumn, cmd.NamingConvention);
                            // The identifier the inner projection actually emits decides the consumer's
                            // reference. A pure, unconverted column reference is emitted bare, so the
                            // derived table exposes the member's physical column name — which may differ
                            // from the member name only by case (PostgreSQL and ClickHouse resolve quoted
                            // identifiers case-sensitively, so "Id" is not "id"). A converted or computed
                            // projection is aliased to the stored member name by the shared alias rule
                            // (SqlSourceRenderer.MakeColumn marks a cast with NeedAliasForColumn), so the
                            // member name is the identifier and must be kept. DerivedPassThroughColumn
                            // already applies the same emission rule to SqlFunctions.Column references.
                            if (scalarDerivedColumn.PropertyName is { } scalarPropertyName
                                && TryGetUnconvertedColumnMember(scalarDerivedColumn, out var scalarProperty))
                            {
                                var physicalName = scalarProperty.GetPropertyColumnName(cmd.NamingConvention);
                                if (physicalName.Length > 0
                                    && !string.Equals(physicalName, scalarPropertyName, StringComparison.Ordinal)
                                    && string.Equals(physicalName, scalarPropertyName, StringComparison.OrdinalIgnoreCase))
                                    scalarPassThrough.OutputName = physicalName;
                            }

                            selectList = [scalarPassThrough];
                            if (!cmd._dontCache && !noHash) unchecked
                            {
                                columnsPlanHash = columnsPlanHash * 13 + scalarDerivedColumn.PlanHashCode;
                            }
                        }
                        else
                        {
                            var entityMeta = FindRegisteredMetadata(contextMetadata, srcType);
                            if (entityMeta is not null
                                && entityMeta.DynamicColumnsStore is not null
                                && cmd.Joins is { Length: > 0 })
                                throw new NotSupportedException("A dynamic-columns store is only supported for a query over a single physical source; the query has joins.");

                            if (contextMetadata is not null || !DataContextCache.SelectListCache.TryGetValue(srcType, out selectList))
                            {
                                if (entityMeta is not null)
                                {
                                    // The projection is built by the shared helper (also used by raw-command
                                    // mapping); the helper throws on cancellation and never returns a partial
                                    // list, so its Completed element is always true (the former incomplete
                                    // handling here is gone). The per-column plan hash is folded in here so the
                                    // cached column shape stays identical to the previous inline build.
                                    var (columns, _) = EntitySelectListBuilder.Build(srcType, entityMeta, cancellationToken);
                                    selectList = columns;

                                    if (entityMeta.DynamicColumnsStore is { } dynamicStore)
                                    {
                                        var withStore = new SelectExpression[selectList.Length + 1];
                                        selectList.CopyTo(withStore, 0);
                                        withStore[selectList.Length] = new SelectExpression(typeof(Dictionary<string, object?>))
                                        {
                                            Index = selectList.Length,
                                            PropertyName = dynamicStore.PropertyInfo.Name,
                                            PropertyInfo = dynamicStore.PropertyInfo,
                                            IsDynamicColumnsStore = true,
                                        };
                                        selectList = withStore;
                                    }

                                    if (!cmd._dontCache && !noHash)
                                        for (var i = 0; i < selectList.Length; i++) unchecked
                                            {
                                                selectList[i].PlanHashCode = cmd.GetSelectExpressionPlanEqualityComparer().GetHashCode(selectList[i]);
                                                columnsPlanHash = columnsPlanHash * 13 + selectList[i].PlanHashCode;
                                            }

                                    if (contextMetadata is null && selectList.Length > 0)
                                        DataContextCache.SelectListCache[srcType] = selectList;
                                }

                                // Additive fallback: a metadata-less derived source read without a projection
                                // still has to expose the derived subquery's own projection columns, exactly
                                // as the column-shape (typed CTE) branches reuse ColumnShape. This is what
                                // lets the intermediate command built by From(EntityBuilder<TShape>) for a
                                // typed PIVOT/UNPIVOT result (a no-projection read of a derived shape with no
                                // entity metadata) prepare. The block runs only where this branch previously
                                // threw, so every query that prepares today keeps its existing path, SQL and
                                // plan key. It never writes SelectListCache (a metadata-less shape key would
                                // collide across different subqueries), never touches _dontCache and never
                                // mutates the source command.
                                if (!(selectList?.Length > 0)
                                    && cmd._from?.ColumnShape is null
                                    && cmd._from?.SubQuery?.SelectList is { Length: > 0 } derivedShape
                                    && TryGetReusableDerivedShape(derivedShape, out var reusableShape))
                                {
                                    if (reusableShape.Length == 1
                                        && TypeFacts.IsSingleColumnProjection(reusableShape[0].PropertyType))
                                    {
                                        // A single scalar column stands for the whole row, mirroring the
                                        // scalar reuse branch.
                                        cmd.OneColumn = true;
                                        selectList = [DerivedPassThroughColumn(reusableShape[0], cmd.NamingConvention)];
                                    }
                                    else
                                    {
                                        // The derived table passes its source's projection through,
                                        // mirroring the identity reuse branch. Each column is cloned so the
                                        // consumer references the derived table's own output identifiers
                                        // instead of re-rendering the inner defining expression (which would
                                        // re-alias the underlying source column the derived table no longer
                                        // exposes).
                                        selectList = Array.ConvertAll(reusableShape, c => DerivedPassThroughColumn(c, cmd.NamingConvention));
                                    }

                                    if (!cmd._dontCache && !noHash) unchecked
                                    {
                                        for (var i = 0; i < selectList.Length; i++)
                                            columnsPlanHash = columnsPlanHash * 13 + selectList[i].PlanHashCode;
                                    }
                                }

                                if (!(selectList?.Length > 0))
                                {
                                    // #294: this guard is a projection-SHAPE restriction, not an
                                    // anonymous-type requirement. A derived source whose own select list
                                    // exists but cannot be passed through (TryGetReusableDerivedShape
                                    // refused it: a projected member needs re-translation against the
                                    // derived source) is reported with the derived diagnostic and the
                                    // outer-Select rewrite; every other unmapped source is reported with
                                    // the no-mapped-columns message. Only the message is selected here —
                                    // the refusal predicate, the fallback gates above and the recursion
                                    // guard in the helper are unchanged, and no translation is re-run.
                                    var derivedSourceUnreusable = cmd._from?.ColumnShape is null
                                        && cmd._from?.SubQuery?.SelectList is { Length: > 0 };
                                    throw new QueryPreparationException(derivedSourceUnreusable
                                        ? "Cannot materialize this derived source without an explicit outer Select: its projected columns cannot be reused safely (row-member expressions require re-translation). Add an outer Select, for example Select(x => x.Id). This restriction applies to anonymous types and DTOs alike."
                                        : "Cannot materialize this source because it has no mapped columns or reusable projection. Use a mapped source or specify an explicit Select with named columns.");
                                }
                            }
                            else if (!cmd._dontCache && !noHash)
                            {
                                for (var (i, cnt) = (0, selectList.Length); i < cnt; i++) unchecked
                                    {
                                        var selExp = selectList[i];

                                        columnsPlanHash = columnsPlanHash * 13 + selExp.PlanHashCode;
                                    }
                            }
                        }
                    }
                }
            }

            if (!cmd.IgnoreColumns && cmd.DerivedOutputColumn is { } output && selectList is { Length: > 0 })
            {
                foreach (var column in selectList)
                {
                    if (column.IsDynamicColumnsStore)
                        throw new NotSupportedException("A derived query cannot add an internal column to a dynamic column store.");

                    var physicalName = column.PropertyInfo?.GetPropertyColumnName(cmd.NamingConvention);
                    if (string.Equals(output.Name, column.PropertyName, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(output.Name, column.OutputName, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(output.Name, column.PhysicalColumnName, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(output.Name, physicalName, StringComparison.OrdinalIgnoreCase))
                        throw new NotSupportedException($"The derived query already exposes a column named '{output.Name}'.");
                }

                var expression = output.Expression;
                if (expression is LambdaExpression lambda)
                {
                    // A scoped output can contain correlated expressions, just like an ordinary projection.
                    var visitor = new CorrelatedQueryExpressionVisitor(cmd._dataContext!, cmd, cancellationToken,
                        cmd._dataContext!.Logger) { ProjectionMode = true };
                    using var outerScope = visitor.PushOuter(lambda.Parameters[0]);
                    expression = visitor.Visit(lambda.Body);
                }

                var extra = new SelectExpression(expression.Type)
                {
                    PropertyName = output.Name,
                    Expression = expression,
                    Index = selectList.Length
                };
                selectList = [.. selectList, extra];
                if (!cmd._dontCache && !noHash)
                    columnsPlanHash = unchecked(columnsPlanHash * 13 + cmd.GetSelectExpressionPlanEqualityComparer().GetHashCode(extra));
            }

            return (selectList, columnsPlanHash);
        }

        private static IEntityMetadata? FindRegisteredMetadata(IContextEntityMetadata? context, Type entityType) =>
            context?.FindMetadata(entityType)
            ?? (DataContextCache.Metadata.TryGetValue(entityType, out var metadata) ? metadata : null);

        /// <summary>
        /// Captures a JSON-specific recursive shape from an explicit construction projection and lowers
        /// every scalar descendant into the prepared select list, binding each leaf to its assigned reader
        /// ordinal. Returns <see langword="false"/> when the projection does not need JSON-specific
        /// flattening (a flat shape or a non-construction body), leaving ordinary preparation in charge.
        /// </summary>
        private static bool TryPrepareJsonShapeColumns(
            QueryCommand cmd,
            bool noHash,
            IEntityMetadata? srcMetadata,
            CancellationToken cancellationToken,
            [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out JsonShapeNode? root,
            [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out SelectExpression[]? columns,
            out int columnsPlanHash)
        {
            root = null;
            columns = null;
            columnsPlanHash = 7;

            var expression = cmd._exp;
            if (expression is null || expression.Parameters.Count == 0)
                return false;

            var body = TypeFacts.UnwrapConvert(expression.Body);

            // ValueTuple has its own fail-closed rejection in the ordinary path; do not capture it here.
            // A conditional construction (a translatable predicate choosing a New/MemberInit arm against a
            // null arm) is captured so its branch presence can be lowered into a hidden sentinel column.
            if (body is not (NewExpression or MemberInitExpression or ConditionalExpression) || TypeFacts.IsValueTupleType(body.Type))
                return false;

            if (!JsonShapeNeedsCapture(cmd, body, isRoot: true))
                return false;

            var lowered = new List<SelectExpression>();
            var visitor = new CorrelatedQueryExpressionVisitor(cmd._dataContext!, cmd, cancellationToken, cmd._dataContext!.Logger) { ProjectionMode = true };
            using var outerScope = visitor.PushOuter(expression.Parameters[0]);

            var captured = BuildJsonShapeNode(cmd, visitor, srcMetadata, body, body.Type, name: null, slot: null, member: null, lowered, cancellationToken);

            for (var i = 0; i < lowered.Count; i++)
                lowered[i].Index = i;

            DisambiguateJsonLeafAliases(lowered);

            columns = lowered.ToArray();
            root = captured;
            cmd.OneColumn = false;

            if (!cmd._dontCache && !noHash)
            {
                for (var i = 0; i < columns.Length; i++)
                    unchecked
                    {
                        columns[i].PlanHashCode = cmd.GetSelectExpressionPlanEqualityComparer().GetHashCode(columns[i]);
                        columnsPlanHash = columnsPlanHash * 13 + columns[i].PlanHashCode;
                    }
            }

            return true;
        }

        /// <summary>
        /// Whether an explicit construction contains a phase-2 JSON construct that the ordinary preparer
        /// would otherwise collapse into one opaque column: a nested construction, a supported array member
        /// or an expanded entity item. A fully flat construction stays on the ordinary path.
        /// </summary>
        private static bool JsonShapeNeedsCapture(QueryCommand cmd, Expression body, bool isRoot)
        {
            var unwrapped = TypeFacts.UnwrapConvert(body);

            if (unwrapped is NewExpression ctor)
            {
                if (!isRoot)
                    return true;

                var arguments = ctor.Arguments;
                for (var i = 0; i < arguments.Count; i++)
                {
                    if (JsonShapeNeedsCapture(cmd, arguments[i], isRoot: false))
                        return true;
                }

                return false;
            }

            if (unwrapped is MemberInitExpression init)
            {
                if (!isRoot)
                    return true;

                var bindings = init.Bindings;
                for (var i = 0; i < bindings.Count; i++)
                {
                    if (bindings[i] is MemberAssignment assignment && JsonShapeNeedsCapture(cmd, assignment.Expression, isRoot: false))
                        return true;
                }

                return false;
            }

            if (unwrapped is ConditionalExpression conditional)
            {
                // A supported conditional construction (a translatable predicate choosing a New/MemberInit
                // arm against a null arm) is a capture trigger. A scalar conditional (no construction arm)
                // stays a normal leaf; an unsupported construction pairing throws here (fail-closed)
                // instead of flattening the object type into an opaque column.
                return TryGetConditionalConstruction(conditional, out _, out _);
            }

            var valueType = Nullable.GetUnderlyingType(unwrapped.Type) ?? unwrapped.Type;
            if (valueType == typeof(byte[]))
                return false;

            if (valueType.IsArray)
                return true;

            return IsJsonMappedEntity(cmd, valueType);
        }

        private static bool IsJsonMappedEntity(QueryCommand cmd, Type type)
            => cmd._dataContext!.NeedMapping
                && DataContextCache.Metadata.TryGetValue(type, out var metadata)
                && metadata.Properties.Count > 0;

        private static JsonShapeNode BuildJsonShapeNode(
            QueryCommand cmd,
            CorrelatedQueryExpressionVisitor visitor,
            IEntityMetadata? srcMetadata,
            Expression expression,
            Type declaredType,
            string? name,
            int? slot,
            MemberInfo? member,
            List<SelectExpression> lowered,
            CancellationToken cancellationToken)
        {
            var raw = expression;
            var unwrapped = TypeFacts.UnwrapConvert(expression);

            if (unwrapped is NewExpression ctor)
                return BuildJsonObjectNode(cmd, visitor, srcMetadata, ctor, name, slot, member, lowered, cancellationToken);

            if (unwrapped is MemberInitExpression init)
                return BuildJsonObjectNode(cmd, visitor, srcMetadata, init, name, slot, member, lowered, cancellationToken);

            if (unwrapped is ConditionalExpression conditional
                && TryGetConditionalConstruction(conditional, out var constructionArm, out var constructionIsTrue))
                return BuildJsonConditionalNode(cmd, visitor, srcMetadata, conditional, constructionArm, constructionIsTrue, name, slot, member, lowered, cancellationToken);

            var valueType = Nullable.GetUnderlyingType(declaredType) ?? declaredType;

            // An entity-typed member is expanded into its mapped scalar columns (reusing the ordinary
            // materializer expansion) and grouped as one JSON object carrying a slot-level presence rule.
            if (IsJsonMappedEntity(cmd, valueType))
            {
                var start = lowered.Count;
                if (TryExpandEntityItem(valueType, raw, slot ?? 0, member as PropertyInfo, visitor, lowered, cancellationToken, isSourceRow: IsSourceRowExpression(cmd, raw)))
                {
                    var count = lowered.Count - start;
                    var members = new JsonShapeNode[count];
                    var ordinals = new int[count];
                    for (var i = 0; i < count; i++)
                    {
                        var column = lowered[start + i];
                        var ordinal = start + i;
                        ordinals[i] = ordinal;
                        members[i] = JsonShapeNode.Scalar(
                            column.PropertyName,
                            column.PropertyType,
                            new JsonShapeBinding(ordinal, column.Nullable, column.DefaultOnNull));
                    }

                    return JsonShapeNode.Object(name, declaredType, members, JsonShapePresence.AnyColumnNotNull(ordinals), slot, member);
                }
            }

            var loweredColumn = AppendJsonLeafColumn(cmd, visitor, srcMetadata, raw, declaredType, name, lowered);
            var binding = new JsonShapeBinding(loweredColumn.Index, loweredColumn.Nullable, loweredColumn.DefaultOnNull);

            if (valueType != typeof(byte[]) && valueType.IsArray)
            {
                // byte[] is Base64 and must be tested before general array handling (phase-1 rule).
                return JsonShapeNode.Array(name, declaredType, BuildJsonArrayElement(valueType), binding);
            }

            return JsonShapeNode.Scalar(name, declaredType, binding);
        }

        private static JsonShapeNode BuildJsonObjectNode(
            QueryCommand cmd,
            CorrelatedQueryExpressionVisitor visitor,
            IEntityMetadata? srcMetadata,
            NewExpression ctor,
            string? name,
            int? slot,
            MemberInfo? member,
            List<SelectExpression> lowered,
            CancellationToken cancellationToken)
        {
            var arguments = ctor.Arguments;
            var members = new JsonShapeNode[arguments.Count];

            for (var i = 0; i < arguments.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var parameter = ctor.Constructor!.GetParameters()[i];
                var memberName = ResolveJsonResultMemberName(ctor.Type, parameter.Name!);
                members[i] = BuildJsonShapeNode(cmd, visitor, srcMetadata, arguments[i], parameter.ParameterType, memberName, i, null, lowered, cancellationToken);
            }

            return JsonShapeNode.Object(name, ctor.Type, members, JsonShapePresence.Always, slot, member);
        }

        private static JsonShapeNode BuildJsonObjectNode(
            QueryCommand cmd,
            CorrelatedQueryExpressionVisitor visitor,
            IEntityMetadata? srcMetadata,
            MemberInitExpression init,
            string? name,
            int? slot,
            MemberInfo? member,
            List<SelectExpression> lowered,
            CancellationToken cancellationToken)
        {
            var bindings = init.Bindings;
            var members = new JsonShapeNode[bindings.Count];

            for (var i = 0; i < bindings.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (bindings[i] is not MemberAssignment assignment)
                    throw new NotSupportedException(
                        $"The JSON projection member '{bindings[i].Member.Name}' uses a member binding other than assignment and cannot be captured.");

                var declaredType = assignment.Member switch
                {
                    PropertyInfo property => property.PropertyType,
                    FieldInfo field => field.FieldType,
                    _ => assignment.Expression.Type,
                };

                members[i] = BuildJsonShapeNode(cmd, visitor, srcMetadata, assignment.Expression, declaredType, assignment.Member.Name, i, assignment.Member, lowered, cancellationToken);
            }

            return JsonShapeNode.Object(name, init.Type, members, JsonShapePresence.Always, slot, member);
        }

        /// <summary>
        /// Recognizes a JSON conditional construction: exactly one arm is a <see cref="NewExpression"/> or
        /// <see cref="MemberInitExpression"/> and the other arm is a null value (<c>null</c> or
        /// <c>default</c>). A construction on both arms, or a construction against a non-null arm, is
        /// rejected fail-closed. A conditional with no construction arm returns <see langword="false"/> and
        /// stays on the ordinary scalar/CASE leaf path.
        /// </summary>
        private static bool TryGetConditionalConstruction(
            ConditionalExpression conditional,
            out Expression construction,
            out bool constructionIsTrue)
        {
            var trueIsConstruction = IsJsonConstructionArm(conditional.IfTrue);
            var falseIsConstruction = IsJsonConstructionArm(conditional.IfFalse);

            if (trueIsConstruction && falseIsConstruction)
                throw new NotSupportedException(
                    "A JSON conditional projection cannot construct an object on both arms; use a single construction arm and a null arm.");

            if (trueIsConstruction || falseIsConstruction)
            {
                var constructionArm = trueIsConstruction ? conditional.IfTrue : conditional.IfFalse;
                var nullArm = trueIsConstruction ? conditional.IfFalse : conditional.IfTrue;
                if (!IsJsonNullArm(nullArm))
                    throw new NotSupportedException(
                        "A JSON conditional construction requires its non-construction arm to be null; a non-null arm is not supported.");

                construction = constructionArm;
                constructionIsTrue = trueIsConstruction;
                return true;
            }

            construction = conditional;
            constructionIsTrue = false;
            return false;
        }

        private static bool IsJsonConstructionArm(Expression expression)
        {
            var unwrapped = TypeFacts.UnwrapConvert(expression);
            return unwrapped is NewExpression or MemberInitExpression && !TypeFacts.IsValueTupleType(unwrapped.Type);
        }

        private static bool IsJsonNullArm(Expression expression)
        {
            var unwrapped = TypeFacts.UnwrapConvert(expression);
            return unwrapped is ConstantExpression { Value: null } or DefaultExpression;
        }

        /// <summary>
        /// Lowers a supported conditional construction into a JSON object node carrying the construction
        /// arm's members plus a hidden nullable sentinel scalar. The sentinel is non-null exactly on the
        /// construction arm and SQL NULL on the null arm, so the existing
        /// <see cref="JsonShapePresence.AnyColumnNotNull"/> rule (fed the sentinel ordinal) decides object
        /// presence without inferring it from the visible property values; the hidden column is never a JSON
        /// member. The predicate is rendered by the existing CASE lowering, so an untranslatable predicate
        /// throws before output.
        /// </summary>
        private static JsonShapeNode BuildJsonConditionalNode(
            QueryCommand cmd,
            CorrelatedQueryExpressionVisitor visitor,
            IEntityMetadata? srcMetadata,
            ConditionalExpression conditional,
            Expression construction,
            bool constructionIsTrue,
            string? name,
            int? slot,
            MemberInfo? member,
            List<SelectExpression> lowered,
            CancellationToken cancellationToken)
        {
            var objectNode = BuildJsonShapeNode(cmd, visitor, srcMetadata, construction, construction.Type, name, slot, member, lowered, cancellationToken);

            if (objectNode.Kind != JsonShapeNodeKind.Object)
                throw new NotSupportedException(
                    "A JSON conditional construction arm must be an object construction (new or member-init).");

            var sentinelOrdinal = AppendJsonConditionalSentinel(cmd, visitor, srcMetadata, conditional.Test, constructionIsTrue, lowered);
            return JsonShapeNode.Object(
                objectNode.Name,
                objectNode.DeclaredType,
                objectNode.Members,
                JsonShapePresence.AnyColumnNotNull([sentinelOrdinal]),
                objectNode.Slot,
                objectNode.Member);
        }

        private static int AppendJsonConditionalSentinel(
            QueryCommand cmd,
            CorrelatedQueryExpressionVisitor visitor,
            IEntityMetadata? srcMetadata,
            Expression predicate,
            bool constructionIsTrue,
            List<SelectExpression> lowered)
        {
            // A non-null string on the construction arm and a SQL NULL on the null arm, rendered through the
            // existing conditional CASE lowering. String arms avoid a nullable value-type constant (which the
            // constant renderer would not inline) and keep the sentinel column type-neutral.
            var nonNull = Expression.Constant("json", typeof(string));
            var nullValue = Expression.Constant(null, typeof(string));
            var sentinel = Expression.Condition(
                predicate,
                constructionIsTrue ? nonNull : nullValue,
                constructionIsTrue ? nullValue : nonNull);

            var column = AppendJsonLeafColumn(cmd, visitor, srcMetadata, sentinel, typeof(string), propertyName: null, lowered);
            return column.Index;
        }

        private static SelectExpression AppendJsonLeafColumn(
            QueryCommand cmd,
            CorrelatedQueryExpressionVisitor visitor,
            IEntityMetadata? srcMetadata,
            Expression expression,
            Type declaredType,
            string? propertyName,
            List<SelectExpression> lowered)
        {
            var (durationUnit, durationPrecision) = ResolveDuration(srcMetadata, expression);
            var converter = ResolveConverter(srcMetadata, expression) ?? ResolveShapeConverter(cmd, expression);

            var column = new SelectExpression(declaredType)
            {
                Index = lowered.Count,
                PropertyName = propertyName,
                Expression = visitor.Visit(expression),
                DurationUnit = durationUnit,
                DurationPrecision = durationPrecision,
                ProviderType = converter?.ProviderType,
                Converter = converter,
                IsLobStreaming = TableAliasAccessors.IsStreaming(expression),
            };
            column.DefaultOnNull = !column.Nullable && CorrelatedQueryExpressionVisitor.IsOrDefaultScalar(expression);
            TagWideCountNarrowing(column, cmd);
            lowered.Add(column);
            return column;
        }

        /// <summary>
        /// The lowered JSON leaf columns are bound by reader ordinal, but their SQL aliases still carry
        /// the member name. Two same-named leaves in different object scopes are a legal JSON shape
        /// (scoping lives in the captured descriptor), yet they would emit two identical output names;
        /// SQL Server then rejects a trailing <c>ORDER BY</c> on that name as ambiguous. Give every
        /// duplicate occurrence after the first a distinct output alias. The alias is cosmetic to JSON
        /// (the writer reads by ordinal and the descriptor owns the scoped property names), so this does
        /// not change the emitted JSON.
        /// </summary>
        private static void DisambiguateJsonLeafAliases(List<SelectExpression> lowered)
        {
            Dictionary<string, int>? seen = null;
            for (var i = 0; i < lowered.Count; i++)
            {
                var column = lowered[i];
                var name = column.PropertyName;
                if (string.IsNullOrEmpty(name))
                    continue;

                seen ??= new Dictionary<string, int>(StringComparer.Ordinal);
                if (seen.TryGetValue(name!, out var count))
                {
                    seen[name!] = count + 1;
                    column.PropertyName = $"__json_{i}";
                }
                else
                {
                    seen[name!] = 1;
                }
            }
        }

        private static JsonShapeNode BuildJsonArrayElement(Type arrayType)
        {
            var elementType = arrayType.GetElementType()!;
            var valueType = Nullable.GetUnderlyingType(elementType) ?? elementType;

            if (valueType.IsArray)
                return JsonShapeNode.Array(name: null, elementType, BuildJsonArrayElement(valueType), binding: null);

            return JsonShapeNode.Scalar(name: null, elementType, binding: null);
        }

        /// <summary>
        /// Builds the JSON shape of an actual <see cref="IProjection"/> result (a bare join command or a
        /// derived identity read): the expanded select list already carries per-slot
        /// <see cref="ProjectionEntityItem"/> groups, so each slot becomes a top-level <c>ItemN</c> object
        /// with an any-column-not-null presence rule, exactly like the materializer's joined-entity
        /// rebuild. A partial/mixed projection (some columns not tagged with a slot) is rejected
        /// fail-closed rather than silently falling back to the flat phase-1 plan, which would emit mapped
        /// column names instead of <c>Item1</c>/<c>Item2</c>.
        /// </summary>
        private static JsonShapeNode? BuildJsonProjectionShape(SelectExpression[] columns, Type projectionType)
        {
            if (columns.Length == 0 || !projectionType.IsAssignableTo(typeof(IProjection)))
                return null;

            var slots = new SortedDictionary<int, List<SelectExpression>>();
            for (var i = 0; i < columns.Length; i++)
            {
                if (columns[i].ProjectionItem is not { } item)
                    throw new NotSupportedException(
                        $"The JSON projection '{projectionType.Name}' mixes slot-tagged and untagged columns at ordinal {i}; only a whole-entity Projection slot shape can be streamed as JSON.");

                if (!slots.TryGetValue(item.Slot, out var slotColumns))
                    slots[item.Slot] = slotColumns = [];

                slotColumns.Add(columns[i]);
            }

            var members = new JsonShapeNode[slots.Count];
            var memberIndex = 0;
            foreach (var pair in slots)
            {
                var slotColumns = pair.Value;
                var slotMembers = new JsonShapeNode[slotColumns.Count];
                var ordinals = new int[slotColumns.Count];
                for (var i = 0; i < slotColumns.Count; i++)
                {
                    var column = slotColumns[i];
                    ordinals[i] = column.Index;
                    slotMembers[i] = JsonShapeNode.Scalar(
                        column.PropertyName,
                        column.PropertyType,
                        new JsonShapeBinding(column.Index, column.Nullable, column.DefaultOnNull));
                }

                members[memberIndex++] = JsonShapeNode.Object(
                    $"Item{pair.Key + 1}",
                    slotColumns[0].ProjectionItem!.EntityType,
                    slotMembers,
                    JsonShapePresence.AnyColumnNotNull(ordinals),
                    pair.Key,
                    null);
            }

            return JsonShapeNode.Object(name: null, projectionType, members, JsonShapePresence.Always, slot: null, member: null);
        }

        private static string ResolveJsonResultMemberName(Type resultType, string parameterName)
        {
            var properties = resultType.GetProperties(BindingFlags.Public | BindingFlags.Instance);

            for (var i = 0; i < properties.Length; i++)
            {
                if (string.Equals(properties[i].Name, parameterName, StringComparison.Ordinal))
                    return properties[i].Name;
            }

            for (var i = 0; i < properties.Length; i++)
            {
                if (string.Equals(properties[i].Name, parameterName, StringComparison.OrdinalIgnoreCase))
                    return properties[i].Name;
            }

            return parameterName;
        }

        /// <summary>
        /// Whether a derived subquery's projection can be passed through by a no-projection consumer: every
        /// column has to stay addressable (a named output or a projection item, mirroring the shape checks
        /// of the column-shape reuse branches) and to be an already-resolved column reference rather than a
        /// row-member access. A row-member access would have to be re-translated against the derived source
        /// while the derived source is the command being rendered, which recurses; such a shape keeps the
        /// previous throwing behaviour instead of being passed through.
        /// </summary>
        private static bool TryGetReusableDerivedShape(SelectExpression[] shape, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out SelectExpression[]? reusable)
        {
            reusable = null;
            for (var i = 0; i < shape.Length; i++)
            {
                var column = shape[i];
                if (column.PropertyName is null && column.OutputName is null)
                    return false;

                if (column.Expression is { } expression
                    && TypeFacts.UnwrapConvert(expression) is MemberExpression)
                    return false;
            }

            reusable = shape;
            return true;
        }

        /// <summary>
        /// Clones a derived subquery's projection column into a consumer-side pass-through reference, so a
        /// no-projection read of that derived source renders the source's own output identifier instead of
        /// re-rendering the defining expression. Re-rendering would alias the underlying source column
        /// again (for example <c>[1] as [Q1]</c>) over a derived table that already exposes the aliased
        /// column, which the server rejects. The clone keeps the target member name (the row materializer
        /// and member translation resolve against it) and marks itself as a projection output reference to
        /// the identifier the derived table actually emits.
        /// </summary>
        /// <param name="src">The derived subquery's projection column to pass through.</param>
        /// <param name="convention">The naming convention resolving a bare member reference to its physical column name.</param>
        /// <returns>A consumer-side column referencing the derived source's output identifier.</returns>
        private static SelectExpression DerivedPassThroughColumn(SelectExpression src, INamingConvention? convention = null)
        {
            // Mirror the select-list alias rule the derived boundary actually rendered
            // (SqlBuildContext.RequireDerivedScalarOutputName, read where SqlBuilder appends the alias).
            // A named projection exposes the alias MakeColumn emits: the target member name, except for a
            // column-valued expression that already reads the source column named like the member
            // (emitted bare, so the physical/declared column name is the identifier). An unaliased
            // computed scalar has no member name: the boundary declares its generated OutputName, and
            // that is exactly the identifier the consumer must reference. Predicting anything else here
            // would make the consumer address a column the derived table does not expose.
            var outputName = src.PropertyName is { } propertyName
                ? TryGetRawAccessorColumnIdentifier(src.Expression, out var rawIdentifier)
                    ? rawIdentifier
                    : TryGetColumnCallIdentifier(src.Expression, out var columnIdentifier)
                        && string.Equals(columnIdentifier, propertyName, StringComparison.OrdinalIgnoreCase)
                        ? columnIdentifier
                        : propertyName
                : src.OutputName;

            // A bare (or boxing) column reference is emitted under its physical column name, which
            // may differ from the member name only by case; quoted identifiers are case-sensitive on
            // PostgreSQL/ClickHouse, so the pass-through must use the physical spelling on every
            // derived-consumption branch, not only the scalar-derived one.
            if (src.PropertyName is { } memberName
                && string.Equals(outputName, memberName, StringComparison.Ordinal)
                && TryGetUnconvertedColumnMember(src, out var member))
            {
                var physicalName = member.GetPropertyColumnName(convention);
                if (physicalName.Length > 0
                    && !string.Equals(physicalName, memberName, StringComparison.Ordinal)
                    && string.Equals(physicalName, memberName, StringComparison.OrdinalIgnoreCase))
                    outputName = physicalName;
            }

            return new SelectExpression(src.PropertyType)
            {
                Index = src.Index,
                PropertyName = src.PropertyName,
                // The consumer binds through the same member the source column carries; the clone must
                // not drop it, or the materializer falls back to resolving the member by name.
                PropertyInfo = src.PropertyInfo,
                MaterializerMember = src.MaterializerMember,
                Expression = src.Expression,
                OutputName = outputName,
                IsProjectionOutputReference = true,
                ProviderType = src.ProviderType,
                ReaderType = src.ReaderType,
                Converter = src.Converter,
                DurationUnit = src.DurationUnit,
                DurationPrecision = src.DurationPrecision,
                IsLobStreaming = src.IsLobStreaming,
                IsWideCountNarrowed = src.IsWideCountNarrowed,
                ProjectionItem = src.ProjectionItem,
            };
        }

        /// <summary>
        /// Reads the constant source-column name of a <c>SqlFunctions.Column&lt;T&gt;(entity, "name")</c>
        /// reference, recognised by declaring type, method name and a constant column argument.
        /// </summary>
        /// <param name="expression">The column defining expression.</param>
        /// <param name="columnIdentifier">The referenced source-column name when recognised.</param>
        /// <returns><see langword="true"/> when the expression is such a column reference.</returns>
        private static bool TryGetColumnCallIdentifier(Expression? expression, out string columnIdentifier)
        {
            columnIdentifier = string.Empty;

            if (expression is { } value
                && TypeFacts.UnwrapConvert(value) is MethodCallExpression
                {
                    Method: { DeclaringType: var declaringType, Name: nameof(SqlFunctions.Column) },
                    Arguments: [_, ConstantExpression { Value: string name }]
                }
                && declaringType == typeof(SqlFunctions))
            {
                columnIdentifier = name;
                return true;
            }

            return false;
        }

        // A raw table column accessor (x["Id"].AsInt or x.GetInt32("Id")) is emitted by
        // MakeColumn as the underlying column identifier, not as the CLR accessor member name
        // (AsInt/AsString/...). The derived-table consumer must reference that emitted identifier
        // unconditionally: the member name here is the accessor, never an output alias.
        private static bool TryGetRawAccessorColumnIdentifier(Expression? expression, out string columnIdentifier)
        {
            columnIdentifier = string.Empty;

            if (expression is { } raw
                && TypeFacts.UnwrapConvert(raw) is MemberExpression
                {
                    Member.DeclaringType: var columnType,
                    Expression: MethodCallExpression
                    {
                        Method.DeclaringType: var aliasType,
                        Arguments: [ConstantExpression { Value: string rawName }]
                    }
                }
                && columnType == typeof(TableColumn)
                && aliasType == typeof(TableAlias))
            {
                columnIdentifier = rawName;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Resolves the member of an unaliased pure column reference: a projection the derived boundary
        /// emits bare, so the identifier it exposes is the member's physical column name. Returns
        /// <see langword="false"/> for a converted or computed projection, which the boundary aliases to
        /// the stored member name; re-addressing the underlying column spelling there would reference an
        /// identifier the derived table does not expose (PostgreSQL and ClickHouse reject it). The member
        /// is taken from the stored expression without unwrapping conversions precisely so that a cast
        /// (a converted scalar such as <c>Select(v =&gt; (int?)v.Id)</c>) is not mistaken for a bare
        /// column reference.
        /// </summary>
        private static bool TryGetUnconvertedColumnMember(SelectExpression column, out MemberInfo member)
        {
            if (column.Expression is LambdaExpression lambda)
                return TryGetUnconvertedMember(lambda.Body, out member);

            if (column.Expression is { } expression)
                return TryGetUnconvertedMember(expression, out member);

            // No stored expression: a mapped entity column selected directly is emitted bare as well.
            member = column.PropertyInfo!;
            return column.PropertyInfo is not null;
        }

        private static bool TryGetUnconvertedMember(Expression expression, out MemberInfo member)
        {
            // Boxing to object (Select(p => (object)p.Name)) emits no SQL cast: the boundary renders
            // the bare physical column, exactly like the unconverted member, so it takes the same
            // physical-name path. Other conversions keep the aliased-to-member-name behavior.
            while (expression is UnaryExpression { NodeType: ExpressionType.Convert, Type: { } convertType } convert
                && convertType == typeof(object))
                expression = convert.Operand;

            if (expression is MemberExpression memberExpression)
            {
                member = memberExpression.Member;
                return true;
            }

            member = null!;
            return false;
        }

        /// <summary>
        /// Returns the column a consumer reads from a single-column projection source. A named member
        /// column is reused directly (its defining expression re-resolves to the output alias). An
        /// unaliased computed scalar carries no member name, so the consumer reads the source's stable
        /// generated output identifier instead of re-rendering the defining expression (which references
        /// the source's own input columns and would be unresolved against the source).
        /// </summary>
        private static SelectExpression ProjectionOutputColumn(SelectExpression shape)
        {
            if (shape.PropertyName is not null || shape.OutputName is not { Length: > 0 } outputName)
                return shape;

            return new SelectExpression(shape.PropertyType)
            {
                Index = shape.Index,
                PropertyName = outputName,
                Expression = shape.Expression,
                OutputName = outputName,
                IsProjectionOutputReference = true,
                ProviderType = shape.ProviderType,
                ReaderType = shape.ReaderType,
                Converter = shape.Converter,
                DurationUnit = shape.DurationUnit,
                DurationPrecision = shape.DurationPrecision,
                IsLobStreaming = shape.IsLobStreaming,
                IsWideCountNarrowed = shape.IsWideCountNarrowed,
            };
        }

        /// <summary>
        /// Builds the projection of a bare join command whose result type is an <see cref="IProjection"/>
        /// (a <c>JoinedEntityBuilder</c> used without <c>Select</c>): every entity-typed item is expanded
        /// into its mapped scalar columns, tagged with the item it belongs to so the row materializer can
        /// rebuild the entities. Returns <see langword="false"/> when the source is not such a projection,
        /// leaving the caller's existing behaviour untouched.
        /// </summary>
        private static bool TryBuildProjectionSelectList(QueryCommand cmd, bool noHash, Type srcType, CancellationToken cancellationToken, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out SelectExpression[]? selectList)
        {
            selectList = null;
            if (!srcType.IsAssignableTo(typeof(IProjection)))
                return false;

            // A derived/CTE source that already exposes a full identity shape
            // (slot-tagged item columns) is reused directly, so From("mut").ToList() materializes the
            // complete Projection without re-expanding onto non-existent physical item tables.
            if (cmd._joins is not { Length: > 0 })
            {
                var shape = cmd._from?.ColumnShape;
                if (shape?.SelectList is { Length: > 0 } derived)
                {
                    for (var i = 0; i < derived.Length; i++)
                    {
                        if (derived[i].ProjectionItem is null)
                            return false;
                    }

                    selectList = derived;
                    if (cmd.JsonShapeMode)
                        cmd.JsonShape = BuildJsonProjectionShape(derived, (cmd.ProjectionType ?? srcType));
                    return true;
                }

                return false;
            }

            var itemTypes = srcType.GetGenericArguments();
            var projectionParam = Expression.Parameter(srcType);
            var output = new List<SelectExpression>(itemTypes.Length);

            for (var i = 0; i < itemTypes.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var memberName = $"Item{i + 1}";
                var itemExpression = (Expression)Expression.Property(projectionParam, memberName);

                // The first item of a JoinInto pair command is the query's own source: it renders
                // against the main table alias, so it must not be re-rooted onto the projection
                // parameter (that would drop the alias). Later items re-root onto their ItemN.
                var reRoot = !(i == 0 && cmd.ProjectionType is not null && itemTypes[i] == cmd._srcType);

                // Every item must be a mapped entity; a scalar item cannot be expanded from an entity
                // source and is left to the caller's existing (rejecting) path rather than materialized
                // as a wrong shape. A mutation-CTE identity shape additionally accepts a metadata-less
                // derived/read-CTE item by expanding its readable CLR surface, mirroring
                // JoinedReturningProjection.ParseIdentity and the mutation's RETURNING list. The gate on
                // IdentitySlotAliases keeps ordinary joined projection queries on their existing path.
                IReadOnlyList<JoinIntoLinkKeyColumn>? linkKeyColumns = null;
                if (i > 0
                    && cmd._joins is { } projectionJoins
                    && i - 1 < projectionJoins.Length)
                {
                    linkKeyColumns = projectionJoins[i - 1].JoinIntoLinkKeyColumns;
                }

                if (!TryExpandEntityItem(itemTypes[i], itemExpression, i, srcType.GetProperty(memberName), null, output, cancellationToken, reRoot, linkKeyColumns)
                    && !(cmd.IdentitySlotAliases && TryAppendShapeItem(itemTypes[i], itemExpression, i, srcType.GetProperty(memberName), output)))
                    return false;
            }

            var columns = output.ToArray();

            // For an identity CTE shape, tag every flattened item column with the
            // collision-free per-slot alias BEFORE the per-column plan hash is computed, so the prepared
            // shape and its cached plan consistently carry the alias the mutation's RETURNING list emits.
            // The pairs are the same ordered (slot, physical column) list SqlBuilder.EnumerateIdentityMembers
            // uses, so the outer CTE read resolves p.ItemN.Property to exactly the emitted alias.
            if (cmd.IdentitySlotAliases && columns.Length > 0)
            {
                var pairs = new (int Slot, string Column)[columns.Length];
                for (var i = 0; i < columns.Length; i++)
                {
                    var column = columns[i];
                    pairs[i] = (column.ProjectionItem!.Slot,
                        column.PhysicalColumnName ?? column.PropertyName ?? column.PropertyInfo?.Name ?? "col");
                }

                var aliases = ProjectionAliasCache.AllocateIdentityAliases(pairs);
                for (var i = 0; i < columns.Length; i++)
                    columns[i].PhysicalColumnName = aliases[i];
            }

            for (var i = 0; i < columns.Length; i++)
            {
                columns[i].Index = i;
                if (!cmd._dontCache && !noHash)
                    columns[i].PlanHashCode = cmd.GetSelectExpressionPlanEqualityComparer().GetHashCode(columns[i]);
            }

            selectList = columns;
            if (cmd.JsonShapeMode)
                cmd.JsonShape = BuildJsonProjectionShape(columns, (cmd.ProjectionType ?? srcType));
            return true;
        }

        /// <summary>
        /// Structural predicate for a direct whole-entity projection item
        /// (<c>Select(p =&gt; p.ItemN)</c>): a bare property read of the joined projection parameter
        /// itself, where the property is a declared <c>ItemN</c> of that <see cref="IProjection"/> type
        /// and the result type is the item's own type. An ordinary entity-valued member (for example a
        /// mapped navigation), a nested item read or an explicit cast to an unrelated result type is not
        /// recognized. Does not consult entity metadata; the mapping gate lives in
        /// <see cref="TryGetDirectEntityItem"/> and in the final unmapped-item guard.
        /// </summary>
        private static bool TryGetProjectionItemMember(
            QueryCommand cmd,
            out Type itemType,
            out int slot,
            out string memberName,
            out Expression itemExpression)
        {
            itemType = typeof(object);
            slot = 0;
            memberName = string.Empty;
            itemExpression = cmd._exp!.Body;

            // Only a joined projection is addressed by ItemN; a plain entity projection has no items.
            if (cmd._joins is not { Length: > 0 })
                return false;

            var body = TypeFacts.UnwrapConvert(cmd._exp.Body);
            if (body is not MemberExpression { Member: PropertyInfo property } member
                || member.Expression is not ParameterExpression parameter)
                return false;

            var projectionType = parameter.Type;
            if (!projectionType.IsAssignableTo(typeof(IProjection)))
                return false;

            // The read must name a property declared by the projection type itself, not a member of a
            // nested entity reached through an ItemN (for example p.Item2.SomeNavigation).
            var name = property.Name;
            if (name.Length <= 4 || !name.StartsWith("Item", StringComparison.Ordinal))
                return false;

            if (!int.TryParse(name.AsSpan(4), out var n) || n < 1)
                return false;

            // Read the item type from the projection's generic arguments and take the member directly
            // from the expression, instead of re-resolving by name: a re-resolution could throw
            // AmbiguousMatchException on a hidden member and is not needed to prove the binding.
            var itemTypes = projectionType.GetGenericArguments();
            if (n > itemTypes.Length || property.DeclaringType != projectionType)
                return false;

            var resolvedItemType = itemTypes[n - 1];
            if (property.PropertyType != resolvedItemType)
                return false;

            // The result type must be the item's own type; a cast to an unrelated result type is deferred.
            if (cmd._exp.Body.Type != resolvedItemType)
                return false;

            slot = n - 1;
            memberName = name;
            itemType = resolvedItemType;
            itemExpression = body;
            return true;
        }

        /// <summary>
        /// True for the result type of a top-level <see cref="ValueTuple.Create"/> factory call at every
        /// factory arity (1..8). <see cref="TypeFacts.IsValueTupleType"/> recognizes arities 1..7; the
        /// 8-argument factory returns the 8-element <c>Rest</c> form, which that helper deliberately
        /// excludes, so the shape is recognized explicitly here.
        /// </summary>
        private static bool IsValueTupleFactoryResult(Type type) =>
            TypeFacts.IsValueTupleType(type)
            || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ValueTuple<,,,,,,,>));

        /// <summary>
        /// Recognizes the direct whole-entity projection of a joined projection item and confirms the
        /// SQL provider can materialize it: the structural <see cref="TryGetProjectionItemMember"/> match
        /// must hold and, on a mapping provider, the item must be a mapped entity. A scalar or otherwise
        /// non-entity item is left to the prior scalar projection behavior (and, if no earlier branch
        /// handles it, to the final unmapped-item guard).
        /// </summary>
        private static bool TryGetDirectEntityItem(
            QueryCommand cmd,
            out Type itemType,
            out int slot,
            out string memberName,
            out Expression itemExpression)
            => TryGetProjectionItemMember(cmd, out itemType, out slot, out memberName, out itemExpression)
                && !RequiresMappingButUnmapped(cmd, itemType);

        /// <summary>
        /// True when the command runs on a mapping provider and <paramref name="itemType"/> has no mapped
        /// entity metadata, so it cannot be expanded into columns.
        /// </summary>
        private static bool RequiresMappingButUnmapped(QueryCommand cmd, Type itemType)
            => cmd._dataContext!.NeedMapping
                && (!DataContextCache.Metadata.TryGetValue(itemType, out var itemMetadata) || itemMetadata.Properties.Count == 0);

        /// <summary>
        /// True when the projection is a cast of a bare joined projection item (<c>Select(p =&gt;
        /// (object)p.ItemN)</c>) to an unrelated result type: a deferred form that must fail closed
        /// instead of rendering an empty select list.
        /// </summary>
        private static bool IsUnrelatedCastOfProjectionItem(QueryCommand cmd, out Type itemType)
        {
            itemType = typeof(object);
            if (cmd._exp!.Body is not UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } convert)
                return false;

            if (TypeFacts.UnwrapConvert(convert.Operand) is not MemberExpression { Member: PropertyInfo property } member
                || member.Expression is not ParameterExpression parameter)
                return false;

            var projectionType = parameter.Type;
            if (!projectionType.IsAssignableTo(typeof(IProjection)))
                return false;

            var name = property.Name;
            if (name.Length <= 4 || !name.StartsWith("Item", StringComparison.Ordinal))
                return false;

            if (!int.TryParse(name.AsSpan(4), out var n) || n < 1)
                return false;

            var itemTypes = projectionType.GetGenericArguments();
            if (n > itemTypes.Length || property.DeclaringType != projectionType || property.PropertyType != itemTypes[n - 1])
                return false;

            itemType = itemTypes[n - 1];
            return true;
        }

        private static SelectExpression[]? PrepareNullableNamedRow(QueryCommand command, CancellationToken cancellationToken)
        {
            if (!TryGetNamedRowPresence(command._exp!.Body, out _, out _))
                return null;

            var visitor = new CorrelatedQueryExpressionVisitor(command._dataContext!, command, cancellationToken,
                command._dataContext!.Logger) { ProjectionMode = true };
            using var outer = visitor.PushOuter(command._exp.Parameters[0]);
            var columns = new List<SelectExpression>();
            return TryExpandNullableNamedRow(command._exp.Body, 0, null, visitor, columns) ? [.. columns] : null;
        }

        private static bool TryExpandNullableNamedRow(Expression expression, int slot, PropertyInfo? member,
            CorrelatedQueryExpressionVisitor visitor, List<SelectExpression> columns)
        {
            if (!TryGetNamedRowPresence(expression, out var row, out var marker))
                return false;

            switch (row.IfTrue)
            {
                case NewExpression { Members: not null, Constructor: { } constructor } shape
                    when shape.Arguments.All(static argument => RawMapperFactory.IsScalarType(argument.Type)):
                    var constructorItem = new ProjectionEntityItem(slot, row.Type, member)
                        { ValueConstructor = constructor, HasPresenceColumn = true };
                    Append(marker, member: null, constructorItem);
                    for (var i = 0; i < shape.Arguments.Count; i++)
                        Append(shape.Arguments[i], shape.Members[i], constructorItem);
                    return true;
                case MemberInitExpression { NewExpression: { Constructor: { } constructor, Arguments.Count: 0 } } shape
                    when shape.Bindings.All(static binding => binding is MemberAssignment { Member: PropertyInfo } assignment
                        && RawMapperFactory.IsScalarType(assignment.Expression.Type)):
                    var initializerItem = new ProjectionEntityItem(slot, row.Type, member)
                        { ValueConstructor = constructor, HasPresenceColumn = true };
                    Append(marker, member: null, initializerItem);
                    foreach (var binding in shape.Bindings.Cast<MemberAssignment>())
                        Append(binding.Expression, binding.Member, initializerItem);
                    return true;
                default:
                    return false;
            }

            void Append(Expression value, MemberInfo? member, ProjectionEntityItem item)
            {
                columns.Add(new SelectExpression(value.Type)
                {
                    Index = columns.Count,
                    PropertyName = member?.Name ?? NamedRowPresenceColumn,
                    MaterializerMember = member as PropertyInfo,
                    Expression = visitor.Visit(value),
                    ProjectionItem = item,
                });
            }
        }

        /// <summary>
        /// Whether a whole-entity projection item denotes the query's own source row: a bare parameter
        /// that is not one of the joined parameters injected by reference-navigation expansion. A joined
        /// principal parameter is the missing side of a LEFT JOIN, so an all-NULL group must materialize
        /// as <see langword="null"/> rather than as a present source row.
        /// </summary>
        private static bool IsSourceRowExpression(QueryCommand? cmd, Expression expression)
        {
            if (TypeFacts.UnwrapConvert(expression) is not ParameterExpression parameter)
                return false;

            if (cmd?.NavigationPaths is { } paths)
            {
                foreach (var key in paths.Keys)
                {
                    if (ReferenceEquals(key, parameter))
                        return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Expands one entity-typed projection item into its mapped scalar <see cref="SelectExpression"/>s.
        /// Each column is re-rooted onto <paramref name="itemExpression"/> (so it renders against the
        /// item's table alias) and tagged with a shared <see cref="ProjectionEntityItem"/>. Returns
        /// <see langword="false"/> when <paramref name="itemType"/> is not a mapped entity.
        /// </summary>
        private static bool TryExpandEntityItem(
            Type itemType,
            Expression itemExpression,
            int slot,
            PropertyInfo? member,
            CorrelatedQueryExpressionVisitor? visitor,
            List<SelectExpression> output,
            CancellationToken cancellationToken,
            bool reRoot = true,
            IReadOnlyList<JoinIntoLinkKeyColumn>? linkKeyColumns = null,
            bool? isSourceRow = null)
        {
            if (!DataContextCache.Metadata.TryGetValue(itemType, out var metadata) || metadata.Properties.Count == 0)
                return false;

            var (columns, _) = EntitySelectListBuilder.Build(itemType, metadata, cancellationToken);

            var group = new ProjectionEntityItem(slot, itemType, member)
            {
                // A bare joined principal parameter (a whole-reference navigation projection) is NOT
                // the source row: it is the missing side of a LEFT JOIN and must materialize as null
                // when every column reads NULL. Only the query's own root parameter is a source row.
                IsSourceRow = isSourceRow ?? itemExpression is ParameterExpression
            };

            if (linkKeyColumns is not null)
            {
                for (var i = 0; i < columns.Length; i++)
                {
                    var column = columns[i];
                    for (var keyIndex = 0; keyIndex < linkKeyColumns.Count; keyIndex++)
                    {
                        var key = linkKeyColumns[keyIndex];
                        if (column.PropertyInfo != key.LinkMember)
                            continue;

                        column.ReaderType = key.ReaderType;
                        column.ProviderType = key.ProviderType;
                        column.Converter = key.Converter;
                        column.DurationUnit = key.DurationUnit;
                        column.DurationPrecision = key.DurationPrecision;
                        break;
                    }
                }
            }

            for (var i = 0; i < columns.Length; i++)
            {
                var column = columns[i];

                if (reRoot)
                {
                    column.Expression = column.Expression switch
                    {
                        LambdaExpression { Parameters.Count: 1 } lambda
                            => new ReplaceParameterInstanceVisitor(lambda.Parameters[0], itemExpression).Visit(lambda.Body),
                        { } bare => new ReplaceParameterExpressionVisitor(itemExpression).Visit(bare),
                        null => null,
                    };
                }

                if (visitor is not null)
                    column.Expression = visitor.Visit(column.Expression!);

                column.ProjectionItem = group;
                output.Add(column);
            }

            return true;
        }

        /// <summary>
        /// Expands one metadata-less derived/read-CTE projection item (a slot whose CLR type is not a
        /// mapped entity) into its readable CLR-surface columns, tagged with the same slot group the
        /// materializer uses. Mirrors <c>JoinedReturningProjection.ShapeColumns</c> so the mutation's
        /// RETURNING aliases and this CTE read shape agree. Returns <see langword="false"/> when the item
        /// exposes no readable column, leaving the caller's rejecting path in place.
        /// </summary>
        private static bool TryAppendShapeItem(
            Type itemType,
            Expression itemExpression,
            int slot,
            PropertyInfo? member,
            List<SelectExpression> output)
        {
            var shapeColumns = JoinedReturningProjection.ShapeColumns(itemType);
            if (shapeColumns.Count == 0)
                return false;

            var group = new ProjectionEntityItem(slot, itemType, member);
            for (var i = 0; i < shapeColumns.Count; i++)
            {
                var property = shapeColumns[i];
                output.Add(new SelectExpression(property.PropertyInfo.PropertyType)
                {
                    Index = output.Count,
                    PropertyName = property.PropertyInfo.Name,
                    PropertyInfo = property.PropertyInfo,
                    Expression = Expression.Property(itemExpression, property.PropertyInfo),
                    ProjectionItem = group,
                });
            }

            return true;
        }

        // Resolves the declared duration storage unit of a directly projected entity property, so a
        // projection of a duration column (`Select(x => x.Dur)`) reads it back in the declared unit on
        // a provider without a native duration type. A non-duration or computed expression stays null.
        private static (DurationUnit? Unit, int Precision) ResolveDuration(IEntityMetadata? srcMetadata, Expression expression)
        {
            if (srcMetadata is not null
                && expression is MemberExpression { Member: PropertyInfo pi }
                && MemberTranslator.FindProperty(srcMetadata, pi) is { } property)
                return (property.DurationUnit, property.DurationPrecision);

            return (null, 0);
        }

        // Resolves the value converter of a directly projected entity property, so a scalar/anonymous
        // projection of a converted property carries the converter into materialization (the reader then
        // reads the provider representation and converts it back). A non-member or unmapped expression
        // stays null.
        private static IPropertyValueConverter? ResolveConverter(IEntityMetadata? srcMetadata, Expression expression)
        {
            expression = TypeFacts.UnwrapConvert(expression);
            if (expression is MemberExpression { Member: PropertyInfo pi })
                return MemberTranslator.ResolveProperty(pi, srcMetadata)?.Converter;

            return null;
        }

        // Resolves the value converter of a member read from a projection-source marker (a typed CTE or
        // an equivalent derived shape) when the projection type itself has no entity metadata, so an
        // anonymous or DTO shape still carries its defining select list's converter into the outer
        // materialization. The member is matched by its output alias against the shape's select list,
        // which PrepareFrom has already prepared before PrepareColumns runs.
        private static IPropertyValueConverter? ResolveShapeConverter(QueryCommand cmd, Expression expression)
        {
            expression = TypeFacts.UnwrapConvert(expression);
            if (expression is not MemberExpression { Member: PropertyInfo pi })
                return null;

            // A joined typed-CTE read exposes its converter on the join source's shape, not on the main
            // source, so a member read from the joined side would otherwise lose it and fail to
            // materialize (for example an enum stored through an EnumToStringConverter).
            if (FindShapeConverter(cmd._from?.ColumnShape, pi.Name) is { } mainConverter)
                return mainConverter;

            if (cmd._joins is { Length: > 0 } joins)
            {
                for (var j = 0; j < joins.Length; j++)
                {
                    if (FindShapeConverter(joins[j].From?.ColumnShape, pi.Name) is { } joinConverter)
                        return joinConverter;
                }
            }

            return null;
        }

        // Matches a member by its output alias against a source's prepared select list. PrepareJoin and
        // PrepareFrom run before PrepareColumns, so every shape's SelectList is populated here.
        private static IPropertyValueConverter? FindShapeConverter(QueryCommand? shapeCommand, string memberName)
        {
            var shape = shapeCommand?.SelectList;
            if (shape is null)
                return null;

            for (var i = 0; i < shape.Length; i++)
            {
                if (string.Equals(shape[i].PropertyName, memberName, StringComparison.Ordinal))
                    return shape[i].Converter;
            }

            return null;
        }

        /// <summary>
        /// Validates a typed recursive definition's step against its anchor per leaf: equal column
        /// count and, per position, the self-reference member slot, the declared CLR type, the bound
        /// provider type (converter bound type or prepared provider type) and nullability must agree.
        /// A mismatch names the CTE and the step position. Runs on every preparation (including an
        /// already-prepared body), so a cached plan cannot bypass the contract.
        /// </summary>
        private static void ValidateRecursiveShape(CteDefinition cte, CteReference reference)
        {
            var anchor = reference.AnchorShape.SelectList;
            var step = cte.Query.UnionQuery?.SelectList;

            // The shape is not available when preparation was aborted (cancellation) or the command has
            // no projection; there is nothing to compare then.
            if (anchor is not { Length: > 0 } || step is null)
                return;

            if (anchor.Length != step.Length)
                throw ShapeError(cte.Name, 0, $"the anchor projects {anchor.Length} column(s) but the recursive step projects {step.Length}.");

            for (var i = 0; i < anchor.Length; i++)
                ValidateRecursiveColumn(cte.Name, i, anchor[i], step[i]);
        }

        /// <summary>
        /// Validates one step column against the matching anchor column: the self-reference member slot,
        /// the declared CLR type, the bound provider type and nullability must agree. Exposed to the unit
        /// tests so a synthetic <see cref="SelectExpression"/> pair can drive each predicate directly —
        /// the public <c>AsRecursiveCte</c> surface fixes <c>TResult</c> across anchor and step and cannot
        /// produce most of these mismatches.
        /// <para>
        /// The nullability check is type-enforced: it only runs after <see cref="SelectExpression.PropertyType"/>
        /// equality passed, and nullability is derived from that same type, so a mismatch can never occur.
        /// It is kept as a defensive statement of the contract; see the D8 coverage note.
        /// </para>
        /// </summary>
        internal static void ValidateRecursiveColumn(string name, int position, SelectExpression anchor, SelectExpression step)
        {
            var anchorName = anchor.PropertyName ?? anchor.OutputName;

            if (TryReadSelfReferenceMember(step.Expression, out var memberName)
                && !string.Equals(memberName, anchorName, StringComparison.Ordinal))
            {
                throw ShapeError(name, position,
                    $"the step reads the self-reference member '{memberName}' at position {position}, but the anchor names that column '{anchorName}'.");
            }

            if (anchor.PropertyType != step.PropertyType)
                throw ShapeError(name, position, $"the declared CLR type differs: the anchor has {anchor.PropertyType} at position {position}, the step has {step.PropertyType}.");

            var anchorProvider = anchor.Converter?.ProviderType ?? anchor.ProviderType;
            var stepProvider = step.Converter?.ProviderType ?? step.ProviderType;
            if (anchorProvider != stepProvider)
                throw ShapeError(name, position,
                    $"the bound provider type differs: the anchor binds {anchorProvider?.Name ?? "<none>"} at position {position}, the step binds {stepProvider?.Name ?? "<none>"}.");

            var anchorNullable = Nullable.GetUnderlyingType(anchor.PropertyType) is not null;
            var stepNullable = Nullable.GetUnderlyingType(step.PropertyType) is not null;
            if (anchorNullable != stepNullable)
                throw ShapeError(name, position,
                    $"the nullability differs at position {position}: the anchor is {(anchorNullable ? "nullable" : "non-nullable")}, the step is {(stepNullable ? "nullable" : "non-nullable")}.");
        }

        private static InvalidOperationException ShapeError(string name, int position, string detail)
            => new($"The recursive common table expression '{name}' is invalid at step position {position}: {detail}");

        // Extracts the member read of the recursive self-reference from a prepared projection column.
        // Only a bare member read participates in the slot-identity contract; a computed expression has
        // no slot to compare and is skipped.
        private static bool TryReadSelfReferenceMember(Expression? expression, out string memberName)
        {
            memberName = string.Empty;
            if (expression is not null)
                expression = TypeFacts.UnwrapConvert(expression);

            if (expression is not MemberExpression { Member: PropertyInfo pi })
                return false;

            memberName = pi.Name;
            return true;
        }

        private static int PrepareJoin(QueryCommand cmd, bool noHash, CancellationToken cancellationToken)
        {
            int joinPlanHash = 7;
            if (cmd._joins is not null)
            {

                for (var (idx, cnt) = (0, cmd._joins.Length); idx < cnt; idx++)
                {
                    // Copy-on-write: builders share JoinExpression elements by reference across
                    // clones, so preparation must mutate only this command's own copy. The copy is
                    // based on the pristine original condition before any filter injection, so a
                    // sibling's already-injected filters can never leak in (a plain join whose scope
                    // disables every filter injects nothing and must stay unfiltered). The _joins array
                    // itself is per-command, so replacing the element is local to this command.
                    var join = cmd._joins[idx] = cmd._joins[idx].CloneForPreparation();

                    if (join.ApplySource is { } applySource)
                    {
                        // A correlated CROSS/OUTER APPLY source: build the derived query with the
                        // left-hand row in scope, so its column references become outer references of
                        // this command; the built command is installed as the join source and rendered
                        // like any other derived table by the apply clause.
                        //
                        // #324: the addressable left row is this command's FROM plus exactly the joins
                        // that precede this one — never the applied source and never a later join. The
                        // slots are rebuilt for every preparation from the actual prefix; the binding
                        // side table is per-preparation metadata and never a plan-key input.
                        QueryCommand.ApplyLeftOwnerScope? applyOwnerScope = null;
                        if (join.ApplyLeftSlots is { Count: > 0 })
                        {
                            join.ApplyLeftSlots = JoinExpression.CreateApplyLeftSlots(applySource.Parameters[0], idx + 1);
                            applyOwnerScope = cmd.PushApplyLeftOwner(applySource.Parameters[0], idx + 1);
                        }

                        try
                        {
                            var applyVisitor = new CorrelatedQueryExpressionVisitor(cmd._dataContext!, cmd, cancellationToken, cmd._dataContext!.Logger);
                            using var outerScope = applyVisitor.PushOuter(applySource.Parameters[0]);

                            if (XmlNodesExpression.TryCreate(applySource, applyVisitor, out var xmlNodes))
                            {
                                // The xml.nodes() rowset is not a derived query: its source is the
                                // outer row's XML column. Register the row-shape metadata (as the
                                // runtime table-function lowering does) and install the special
                                // FROM source; the apply clause renders it as <col>.nodes(...) as [alias]([col]).
                                cmd._dataContext!.From<SqlFunctions.IXmlNodesRow>();
                                join.SetFrom(new FromExpression(xmlNodes!));
                            }
                            else
                            {
                                var applyCommand = applyVisitor.BuildQueryCommand(applySource.Body);
                                if (join.JoinType == JoinType.Cross)
                                {
                                    // The factory-only builder has no query operations. Keep its function
                                    // in this frame so the normal CROSS JOIN renderer emits it directly.
                                    if (applyCommand.From is not { TableFunction: not null } functionFrom)
                                        throw new InvalidOperationException("The correlated CROSS JOIN source was not lowered to a table-valued function.");
                                    join.SetFrom(functionFrom);
                                }
                                else
                                {
                                    if (!applyCommand.IsPrepared)
                                        applyCommand.PrepareCommand(noHash, cancellationToken);
                                    TransferNestedFilterSkips(applyCommand, cmd);
                                    join.SetFrom(new FromExpression(applyCommand));
                                }
                            }
                        }
                        finally
                        {
                            applyOwnerScope?.Dispose();
                        }
                    }
                    else
                    {
                        PrepareFrom(join.From, noHash, cancellationToken, cmd);
                    }

                    InjectJoinFilters(cmd, join, idx + 1);

                    if (!cmd._dontCache && !noHash) unchecked
                    {
                        joinPlanHash = joinPlanHash * 13 + cmd.GetJoinExpressionPlanEqualityComparer().GetHashCode(join);
                    }
                }
            }

            return joinPlanHash;
        }

        private static LambdaExpression? InjectMainSourceFilters(QueryCommand cmd, Type srcType)
        {
            // A joined query (a regular Join chain or a JoinInto pair) exposes the Projection<T1, …>
            // type as its lambda parameter while its physical main source is the first table. A filter
            // lookup keyed off the projection type would miss T1's filters, so resolve the main entity
            // type from the projection's first item and re-root the filter onto Item1.
            var isProjectionSource = srcType.IsAssignableTo(typeof(IProjection))
                && srcType.GetGenericArguments().Length > 0;
            var filterEntityType = isProjectionSource ? srcType.GetGenericArguments()[0] : srcType;

            // A direct raw/named source explicitly bound to an entity carries a caller-declared output
            // column shape; its filters are applied best-effort against that shape. An unbound raw source
            // has no binding (and resolves no filters), so its behavior is unchanged. A joined command
            // exposes the Projection<T1, …> type as its lambda parameter while the physical main source is
            // T1: the binding still belongs to that main source, so the bound path runs for a projection
            // source too and re-roots the retained predicates onto the projection's main alias (Item1).
            if (cmd._from?.SourceBinding is { } binding)
                return InjectBoundSourceFilters(cmd, srcType, binding, isProjectionSource);

            // A projection-source marker (a typed or data-modifying CTE read) is not a mapped entity:
            // the source exposes projected columns, not a table mapping, so no entity filters are looked
            // up for it. The defining query already applies its own filters inside its body. An
            // explicitly bound raw source keeps the bound path above.
            var filters = cmd._from?.ColumnShape is not null
                ? Array.Empty<IQueryFilterMetadata>()
                : QueryFilterResolver.GetFilters(filterEntityType, cmd._filterScope, cmd._dataContext);
            var hasCrossJoinFilters = cmd.PendingCrossJoinFilters is { Count: > 0 };
            if (filters.Count == 0 && !hasCrossJoinFilters)
                return cmd._condition;

            var condition = cmd._condition;
            var parameter = condition is { Parameters.Count: >= 1 } typedCondition
                ? typedCondition.Parameters[0]
                : Expression.Parameter(srcType);
            Expression? body = condition?.Body;
            Expression filterTarget = isProjectionSource
                ? Expression.Property(parameter, "Item1")
                : parameter;

            for (var (i, cnt) = (0, filters.Count); i < cnt; i++)
            {
                if (!TryBuildFilterBody(filters[i], cmd._dataContext!, filterTarget, out var filterBody))
                    continue;

                body = body is null ? filterBody : Expression.AndAlso(body, filterBody);
            }

            body = AppendPendingCrossJoinFilters(cmd, parameter, body);

            return body is null ? null : Expression.Lambda(body, parameter);
        }

        // Applies the active filters to a raw/named source explicitly bound with BindEntity<TEntity>. The
        // caller declares the output columns, so each filter is first reduced to the column names it
        // depends on by walking its body (a filter-specific visitor, not a general SQL column extractor).
        // A filter whose dependencies cannot be determined, or whose columns are not all declared, is
        // skipped with a warning; the compatible filters stay applied in declaration order. Ignored/
        // disabled filters are already absent from the resolved list and do not warn.
        private static LambdaExpression? InjectBoundSourceFilters(QueryCommand cmd, Type srcType, FromExpression.EntityBinding binding, bool isProjectionSource)
        {
            var filters = QueryFilterResolver.GetFilters(binding.EntityType, cmd._filterScope, cmd._dataContext);
            if (filters.Count == 0)
                return cmd._condition;

            var condition = cmd._condition;
            var parameter = condition is { Parameters.Count: >= 1 } typedCondition
                ? typedCondition.Parameters[0]
                : Expression.Parameter(srcType);
            Expression? body = condition?.Body;

            // The filter is built against the main source's own binding/alias. In a joined command the
            // lambda parameter is the Projection<T1, …> type, so the main source alias is its Item1 —
            // never a join-side alias.
            Expression filterTarget = isProjectionSource
                ? Expression.Property(parameter, "Item1")
                : parameter;

            for (var (i, cnt) = (0, filters.Count); i < cnt; i++)
            {
                var filter = filters[i];

                // Resolve the filter to one lambda (invoking a builder-function filter exactly once) and
                // inspect that predicate; the same lambda is then merged, so the delegate never runs twice.
                if (!TryResolveFilterLambda(filter, cmd._dataContext!, out var filterLambda))
                    continue;

                if (!TryGetBoundFilterBody(cmd, binding, sourceOrdinal: 0, filter, filterLambda, filterTarget, out var filterBody))
                    continue;

                body = body is null ? filterBody : Expression.AndAlso(body, filterBody);
            }

            body = AppendPendingCrossJoinFilters(cmd, parameter, body);

            return body is null ? null : Expression.Lambda(body, parameter);
        }

        // Decides whether one resolved filter may be applied to a raw source bound with BindEntity<TEntity>
        // and, when accepted, builds its body against <paramref name="entityParameter"/> (the source's own
        // alias). Compatibility is evaluated from the predicate's proven column dependencies, never from the
        // mere emptiness of the declared shape: a constant (zero-column) predicate is applied even when the
        // caller declares no columns; a predicate with known dependencies is skipped as MissingColumns when
        // the declared shape is non-empty, and as UndeterminedColumns when the shape is empty (an empty
        // declaration cannot prove the dependency); an opaque/undetermined predicate is always skipped as
        // UndeterminedColumns. Each skip records its own warning entry.
        private static bool TryGetBoundFilterBody(
            QueryCommand cmd,
            FromExpression.EntityBinding binding,
            int sourceOrdinal,
            IQueryFilterMetadata filter,
            LambdaExpression filterLambda,
            Expression entityParameter,
            out Expression body)
        {
            body = null!;

            if (filterLambda.Parameters.Count == 0)
            {
                // A filter with no entity parameter is malformed; let the existing validation throw.
                _ = BuildFilterBody(filterLambda, cmd._dataContext!, entityParameter);
                return false;
            }

            var requirements = new FilterColumnDependencyVisitor(binding.EntityType, cmd.ResolvedNamingConvention, filterLambda.Parameters[0])
                .Analyze(filterLambda);
            if (requirements.Undetermined)
            {
                RecordRawSourceFilterSkip(cmd, binding, sourceOrdinal, filter.Key, "UndeterminedColumns", missingColumns: null);
                return false;
            }

            if (requirements.Columns.Count > 0)
            {
                if (binding.AvailableColumns.Count == 0)
                {
                    // A proven non-empty dependency set against an empty declared shape is undetermined,
                    // not a missing-column case: the caller declared nothing, so nothing can be matched.
                    RecordRawSourceFilterSkip(cmd, binding, sourceOrdinal, filter.Key, "UndeterminedColumns", missingColumns: null);
                    return false;
                }

                var missing = FilterColumnDependencyVisitor.FindMissing(requirements.Columns, binding.AvailableColumns);
                if (missing is { Count: > 0 })
                {
                    RecordRawSourceFilterSkip(cmd, binding, sourceOrdinal, filter.Key, "MissingColumns", string.Join(", ", missing));
                    return false;
                }
            }

            body = BuildFilterBody(filterLambda, cmd._dataContext!, entityParameter);
            return true;
        }

        // Collects the safe diagnostic data for one skipped filter. Only the entity type name, source
        // ordinal, filter key, reason and declared column names are stored — never SQL text, table names,
        // parameters or captured values.
        private static void RecordRawSourceFilterSkip(QueryCommand cmd, FromExpression.EntityBinding binding, int sourceOrdinal, string filterKey, string reason, string? missingColumns)
        {
            (cmd.PendingRawSourceFilterSkips ??= []).Add(
                new QueryCommand.RawSourceFilterSkip(binding.EntityType.Name, sourceOrdinal, filterKey, reason, missingColumns));
        }

        // Collects the active filters of a bound raw/named source joined with a CROSS/APPLY join. Such a
        // join has no ON clause, so the filters cannot be merged into it; they are resolved to one lambda
        // (so a builder-function filter runs once) and deferred to the main-source pass, which re-roots
        // them onto the join's projection alias in WHERE. Only inner CROSS semantics reach here: OUTER
        // APPLY and PASTE would change meaning if their predicates moved into WHERE, so they are left
        // unchanged. The child filter scope is unioned with the command's exactly like the ON path.
        private static void CollectBoundCrossJoinFilters(QueryCommand cmd, JoinExpression join, FromExpression.EntityBinding binding, int sourceOrdinal)
        {
            var scope = join.FilterScope is { } childScope
                ? childScope.Union(cmd._filterScope)
                : cmd._filterScope;

            var filters = QueryFilterResolver.GetFilters(binding.EntityType, scope, cmd._dataContext);
            if (filters.Count == 0)
                return;

            for (var (i, cnt) = (0, filters.Count); i < cnt; i++)
            {
                var filter = filters[i];
                if (!TryResolveFilterLambda(filter, cmd._dataContext!, out var filterLambda))
                    continue;

                (cmd.PendingCrossJoinFilters ??= []).Add(
                    new QueryCommand.PendingCrossJoinFilter(binding, sourceOrdinal, filter, filterLambda));
            }
        }

        // Appends the deferred bound CROSS/APPLY join filters (collected in PrepareJoin, because those
        // joins carry no ON clause) to the statement condition. Each predicate is re-rooted onto the
        // join's alias in the projection — join ordinal n surfaces as Item(n + 1), the main source being
        // Item1 — and placed in WHERE; a CROSS/APPLY join must never fabricate an ON clause. The same
        // per-filter compatibility decision and skip diagnostics as an ON filter apply, keyed by the
        // join's own source ordinal.
        private static Expression? AppendPendingCrossJoinFilters(QueryCommand cmd, Expression parameter, Expression? body)
        {
            if (cmd.PendingCrossJoinFilters is not { Count: > 0 } pending)
                return body;

            for (var (i, cnt) = (0, pending.Count); i < cnt; i++)
            {
                var item = pending[i];
                var joinAlias = Expression.Property(parameter, "Item" + (item.SourceOrdinal + 1));

                if (!TryGetBoundFilterBody(cmd, item.Binding, item.SourceOrdinal, item.Filter, item.Lambda, joinAlias, out var filterBody))
                    continue;

                body = body is null ? filterBody : Expression.AndAlso(body, filterBody);
            }

            return body;
        }

        private static void InjectJoinFilters(QueryCommand cmd, JoinExpression join, int sourceOrdinal)
        {
            if (join.From.SubQuery is not null)
                return;

            // A projection-source marker on the joined side (a typed or data-modifying CTE read) is not
            // a mapped entity, so no entity filters are injected into its ON; its defining query applies
            // its own filters inside its body. An explicitly bound raw source keeps the bound path below.
            if (join.From.ColumnShape is not null && join.From.SourceBinding is null)
                return;

            if (join.OriginalJoinCondition is not { Parameters: { Count: >= 2 } } joinCondition)
            {
                // A CROSS join / CROSS APPLY carries no ON clause. A bound raw/named source on such a
                // join still resolves its filters, but there is no predicate to attach them to, so they
                // are deferred to the statement's WHERE (the applicable placement for an inner
                // cross/apply) instead of fabricating an ON. OUTER APPLY / PASTE are excluded because a
                // WHERE predicate would change their result; their bound source keeps the prior behavior.
                if (join.From.SourceBinding is { } crossBinding
                    && join.JoinType is JoinType.Cross or JoinType.FullCross or JoinType.CrossApply)
                {
                    CollectBoundCrossJoinFilters(cmd, join, crossBinding, sourceOrdinal);
                }

                return;
            }

            // A join may carry the right-hand (child) side's own selective filter scope (single-query
            // LoadWith/JoinInto or a JoinInto child that disabled filters). The effective child scope is
            // always the union of the child's scope and the command's scope: `null` (a plain join) and an
            // empty child scope both inherit the command's whole scope, while a non-empty child scope adds
            // to it and All absorbs the union. So a parent IgnoreFilters() disables every child filter, and
            // a child IgnoreFilters(keys) is not narrowed by a selective parent scope.
            var scope = join.FilterScope is { } childScope
                ? childScope.Union(cmd._filterScope)
                : cmd._filterScope;

            var rightParameter = joinCondition.Parameters[1];
            var body = joinCondition.Body;

            if (join.From.SourceBinding is { } binding)
            {
                // The joined raw source carries its own caller binding: use that binding (never the main
                // source's or another earlier occurrence's) and apply the per-filter compatibility decision
                // against that joined source's alias. Incompatible filters are skipped individually with
                // their own warning; the compatible ones keep their place in the ON condition, so an outer
                // join's predicates stay in ON and never move into WHERE.
                var boundFilters = QueryFilterResolver.GetFilters(binding.EntityType, scope, cmd._dataContext);
                if (boundFilters.Count == 0)
                    return;

                for (var (i, cnt) = (0, boundFilters.Count); i < cnt; i++)
                {
                    var filter = boundFilters[i];
                    if (!TryResolveFilterLambda(filter, cmd._dataContext!, out var filterLambda))
                        continue;

                    if (!TryGetBoundFilterBody(cmd, binding, sourceOrdinal, filter, filterLambda, rightParameter, out var filterBody))
                        continue;

                    body = Expression.AndAlso(body, filterBody);
                }

                join.SetJoinCondition(Expression.Lambda(body, joinCondition.Parameters));
                return;
            }

            var rightType = join.EntityType ?? join.From.SourceType ?? joinCondition.Parameters[1].Type;
            var filters = QueryFilterResolver.GetFilters(rightType, scope, cmd._dataContext);
            if (filters.Count == 0)
                return;

            for (var (i, cnt) = (0, filters.Count); i < cnt; i++)
            {
                if (!TryBuildFilterBody(filters[i], cmd._dataContext!, rightParameter, out var filterBody))
                    continue;

                body = Expression.AndAlso(body, filterBody);
            }

            join.SetJoinCondition(Expression.Lambda(body, joinCondition.Parameters));
        }

        // Reduces one resolved filter to the body to AND into the source condition. A predicate filter is
        // used as declared; a builder-function filter is invoked once here (at plan build) and only the
        // predicate it added is kept. A filter that declares neither form contributes nothing.
        internal static bool TryBuildFilterBody(IQueryFilterMetadata filter, IDataContext dataContext, Expression entityParameter, out Expression body)
        {
            if (!TryResolveFilterLambda(filter, dataContext, out var filterLambda))
            {
                body = null!;
                return false;
            }

            body = BuildFilterBody(filterLambda, dataContext, entityParameter);
            return true;
        }

        // Resolves a filter to its predicate lambda, invoking a builder-function filter exactly once. A
        // filter that declares neither form contributes nothing (returns false).
        internal static bool TryResolveFilterLambda(IQueryFilterMetadata filter, IDataContext dataContext, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out LambdaExpression? filterLambda)
        {
            if (filter.Lambda is { } lambda)
            {
                filterLambda = lambda;
                return true;
            }

            if (filter.Func is not null)
            {
                filterLambda = QueryFilterFunc.Apply(filter, dataContext);
                return true;
            }

            filterLambda = null;
            return false;
        }

        private static Expression BuildFilterBody(LambdaExpression filter, IDataContext dataContext, Expression entityParameter)
        {
            if (filter.Parameters.Count == 0)
                throw new NotSupportedException($"The query filter registered for the {entityParameter.Type.Name} source declares no entity parameter.");

            var filterEntityParameter = filter.Parameters[0];
            if (!filterEntityParameter.Type.IsAssignableFrom(entityParameter.Type))
                throw new NotSupportedException($"The query filter registered for {filterEntityParameter.Type.Name} cannot be applied to the {entityParameter.Type.Name} source: the filter's entity parameter type does not match the source type.");

            var body = filter.Body;

            if (filter.Parameters.Count > 1)
            {
                var host = new QueryFilterContext(dataContext);
                var context = Expression.Property(Expression.Constant(host), nameof(QueryFilterContext.Context));
                body = new ReplaceParameterInstanceVisitor(filter.Parameters[1], context).Visit(body);
            }

            var rewritten = new ReplaceParameterInstanceVisitor(filterEntityParameter, entityParameter).Visit(body);

            // Two distinct owner-getter chains that collapse to one source name would emit duplicate
            // placeholders and fail at parameter binding; reject the ambiguity during preparation, before
            // any SQL is built or executed.
            QueryFilterContextAccessor.ValidateDistinctIdentities(rewritten);

            return rewritten;
        }

        // Walks one filter predicate and reports the SQL column names it reads off its entity parameter.
        // It is intentionally filter-specific: it maps the *root* property of each member chain (unwrapping
        // nullable/`Value` chains) through the effective entity metadata by canonical property identity,
        // so it never becomes a general SQL-expression column extractor. A captured/context read is not a
        // column; opaque whole-entity use, dynamic access or an unmapped member makes the whole filter
        // undetermined (conservative best-effort skip).
        private sealed class FilterColumnDependencyVisitor : ExpressionVisitor
        {
            private readonly INamingConvention? _convention;
            private readonly ParameterExpression _entityParameter;
            private readonly IEntityMetadata? _metadata;
            private readonly Dictionary<FilterMemberKey, IPropertyMetadata>? _byMember;
            private HashSet<ParameterExpression>? _knownParameters;

            public FilterColumnDependencyVisitor(Type entityType, INamingConvention? convention, ParameterExpression entityParameter)
            {
                _convention = convention;
                _entityParameter = entityParameter;

                // Resolve through the normal path (configured mapping wins over the auto mapping), not
                // just DataContextCache.Metadata: a bound raw source's entity may only have been resolved
                // into the auto cache by BindEntity/GetFilters.
                var metadata = DataContextExtensions.ResolveMetadata(null, entityType);
                _metadata = metadata;
                _byMember = new Dictionary<FilterMemberKey, IPropertyMetadata>(metadata.Properties.Count);
                for (var i = 0; i < metadata.Properties.Count; i++)
                {
                    var property = metadata.Properties[i].PropertyInfo;
                    _byMember[new FilterMemberKey(MemberInfoExtensions.PropertyIdentity.From(property))] = metadata.Properties[i];
                }
            }

            public bool Undetermined { get; private set; }

            public List<string> RequiredColumns { get; } = [];

            public FilterColumnRequirements Analyze(LambdaExpression filter)
            {
                // The filter's own non-entity parameters (its IDataContext parameter, if declared) are
                // not column dependencies; every *other* parameter reached from the body (a nested
                // lambda's element) leaves the root unresolved and makes the filter undetermined.
                if (filter.Parameters.Count > 1)
                {
                    _knownParameters = new HashSet<ParameterExpression>();
                    for (var i = 1; i < filter.Parameters.Count; i++)
                        _knownParameters.Add(filter.Parameters[i]);
                }

                Visit(filter.Body);
                return new FilterColumnRequirements(Undetermined, RequiredColumns);
            }

            // Returns the required column names not present (case-insensitively) in the declared shape,
            // or null when every dependency is declared.
            public static List<string>? FindMissing(IReadOnlyList<string> requiredColumns, IReadOnlyList<string> availableColumns)
            {
                List<string>? missing = null;
                for (var (i, cnt) = (0, requiredColumns.Count); i < cnt; i++)
                {
                    var required = requiredColumns[i];
                    var found = false;
                    for (var (j, availableCount) = (0, availableColumns.Count); j < availableCount; j++)
                    {
                        if (string.Equals(required, availableColumns[j], StringComparison.OrdinalIgnoreCase))
                        {
                            found = true;
                            break;
                        }
                    }

                    if (!found)
                        (missing ??= []).Add(required);
                }

                return missing;
            }

            protected override Expression VisitMember(MemberExpression node)
            {
                if (!TryGetEntityRoot(node, out var rootProperty, out var chain))
                    return base.VisitMember(node);

                // The member read directly off the entity parameter must itself be a mapped column: a
                // bound raw source declares a flat column list, so a navigation/field root can never be
                // matched against it.
                if (rootProperty is null || !TryMapColumn(rootProperty, out _))
                {
                    Undetermined = true;
                    return node;
                }

                // A chain is compatible only when its *physical* column can be proven. The SQL renderer
                // reads the column of the outermost member that names one (skipping CLR-only wrappers
                // such as Nullable.Value / string.Length / DateTime parts), so a nested chain like
                // e.Navigation.Col depends on Col's column, not on the navigation's. Tracking only the
                // root would judge the filter compatible while the physical column is deeper; a member
                // that is neither a wrapper nor a mapped column leaves the dependency unproven.
                if (!TryResolvePhysicalColumn(chain, out var column))
                {
                    Undetermined = true;
                    return node;
                }

                if (column.Length > 0)
                    RequiredColumns.Add(column);

                return node;
            }

            protected override Expression VisitParameter(ParameterExpression node)
            {
                // The entity parameter reached other than as the instance of a member chain is opaque
                // whole-entity use (a comparison, an argument, an indexer). A parameter declared by the
                // filter itself (its IDataContext parameter) is not a column dependency; any other
                // parameter — for example a nested lambda's element — leaves the root unresolved.
                if (ReferenceEquals(node, _entityParameter))
                    Undetermined = true;
                else if (_knownParameters is null || !_knownParameters.Contains(node))
                    Undetermined = true;

                return node;
            }

            // Returns the member chain from the entity parameter outward: chain[0] is read directly off
            // the parameter, chain[^1] is the node's own member. A transparent Convert/ConvertChecked
            // over the parameter (an upcast or boxing) is normalized. Returns false when the chain is
            // not rooted at the entity parameter.
            private bool TryGetEntityRoot(MemberExpression node, out PropertyInfo? rootProperty, out List<MemberInfo> chain)
            {
                rootProperty = null;
                chain = null!;
                var members = new List<MemberInfo>();
                Expression? current = node;
                while (true)
                {
                    if (current is MemberExpression member)
                    {
                        members.Add(member.Member);
                        current = member.Expression;
                        continue;
                    }

                    if (current is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unary)
                    {
                        current = unary.Operand;
                        continue;
                    }

                    break;
                }

                if (!ReferenceEquals(current, _entityParameter))
                    return false;

                members.Reverse();
                chain = members;
                rootProperty = members[0] as PropertyInfo;
                return true;
            }

            // Resolves the physical column a rooted chain reads by walking from the node's member inward,
            // skipping CLR-only wrappers, and returning the first member that maps to a column.
            private bool TryResolvePhysicalColumn(List<MemberInfo> chain, out string column)
            {
                for (var i = chain.Count - 1; i >= 0; i--)
                {
                    if (chain[i] is not PropertyInfo property)
                        break;

                    if (IsTransparentMember(property))
                        continue;

                    return TryMapAnyColumn(property, out column);
                }

                column = string.Empty;
                return false;
            }

            // A member whose SQL rendering keeps the underlying column (Nullable.Value, string.Length,
            // DateTime parts) contributes no dependency of its own.
            private static bool IsTransparentMember(PropertyInfo property)
            {
                var declaringType = property.DeclaringType;
                if (declaringType is null)
                    return false;

                if (property.Name == nameof(Nullable<int>.Value) && Nullable.GetUnderlyingType(declaringType) is not null)
                    return true;

                if (declaringType == typeof(string) && property.Name == nameof(string.Length))
                    return true;

                return declaringType == typeof(DateTime) && property.Name is
                    nameof(DateTime.Year) or nameof(DateTime.Month) or nameof(DateTime.Day)
                    or nameof(DateTime.Hour) or nameof(DateTime.Minute) or nameof(DateTime.Second)
                    or nameof(DateTime.DayOfYear);
            }

            private bool TryMapColumn(PropertyInfo property, out string column)
            {
                IPropertyMetadata? mapped = null;
                if (_byMember is not null
                    && _byMember.TryGetValue(new FilterMemberKey(MemberInfoExtensions.PropertyIdentity.From(property)), out var indexed))
                    mapped = indexed;

                mapped ??= _metadata is null ? null : MemberTranslator.FindProperty(_metadata, property);

                return TryFormatColumn(mapped, out column);
            }

            // Resolves the column of a member that is not part of the entity's own metadata (a member of
            // a nested mapped type) through that member's declaring-type metadata, mirroring the
            // renderer's column lookup.
            private bool TryMapAnyColumn(PropertyInfo property, out string column)
            {
                IPropertyMetadata? mapped = null;
                if (_byMember is not null
                    && _byMember.TryGetValue(new FilterMemberKey(MemberInfoExtensions.PropertyIdentity.From(property)), out var indexed))
                    mapped = indexed;

                mapped ??= MemberTranslator.ResolveProperty(property, _metadata);

                return TryFormatColumn(mapped, out column);
            }

            private bool TryFormatColumn(IPropertyMetadata? mapped, out string column)
            {
                column = string.Empty;

                if (mapped is null || mapped.IsDynamicColumnsStore || mapped.RangeColumns is not null)
                    return false;

                var name = mapped.ColumnName;
                if (string.IsNullOrEmpty(name))
                    return false;

                column = mapped.IsColumnNameAuto && _convention is not null ? _convention.ColumnName(name) : name;
                return true;
            }
        }

        private readonly record struct FilterMemberKey(MemberInfoExtensions.PropertyIdentity Identity);

        private readonly record struct FilterColumnRequirements(bool Undetermined, IReadOnlyList<string> Columns);

        private sealed class ReplaceParameterInstanceVisitor(ParameterExpression target, Expression replacement) : ExpressionVisitor
        {
            protected override Expression VisitParameter(ParameterExpression node)
                => ReferenceEquals(node, target) ? replacement : base.VisitParameter(node);
        }

        private static int PrepareSorting(QueryCommand cmd, SelectExpression[]? selectList, bool noHash, CancellationToken cancellationToken)
        {
            int sortingPlanHash = 7;
            if (cmd._sorting is not null)
            {
                var sortingSpan = cmd._sorting.AsSpan();
                var innerQueryVisitor = new CorrelatedQueryExpressionVisitor(cmd._dataContext!, cmd, cancellationToken, cmd._dataContext!.Logger);

                for (var (i, cnt) = (0, cmd._sorting.Length); i < cnt; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    ref var sort = ref sortingSpan[i];

                    if (sort.SortExpression is not null)
                    {
                        var sortExpression = RewriteProjectionSort(cmd, selectList, sort.SortExpression);
                        sort.PreparedExpression = innerQueryVisitor.Visit(sortExpression);

                        if (!cmd._dontCache && !noHash) unchecked
                        {

                            sortingPlanHash = sortingPlanHash * 13 + cmd.GetSortingExpressionPlanEqualityComparer().GetHashCodeRef(in sort);
                        }
                    }
                    else if (sort.ColumnIndex.HasValue)
                    {
                        if (!cmd._dontCache && !noHash) unchecked
                            {

                                sortingPlanHash = sortingPlanHash * 13 + sort.ColumnIndex.Value;
                                sortingPlanHash = sortingPlanHash * 13 + (int)sort.Comparison;
                            }
                    }
                    else
                        throw new InvalidOperationException("Expression on column index must be specified");
                }
            }

            return sortingPlanHash;
        }

        /// <summary>
        /// Rewrites an <c>ORDER BY</c> expression written over the projected result type into one over
        /// the source type, so a member of the projection resolves to the expression that produced the
        /// already-selected column (for example <c>x.Cnt</c> becomes the aggregate call). An expression
        /// already over the source type is returned unchanged, as is any expression when the command has
        /// no projection or the projection is not available.
        /// </summary>
        private static Expression RewriteProjectionSort(QueryCommand cmd, SelectExpression[]? selectList, Expression sortExpression)
        {
            if (cmd._exp is not { Parameters.Count: 1 } projection || selectList is null)
                return sortExpression;

            if (sortExpression is not LambdaExpression { Parameters.Count: 1 } lambda)
                return sortExpression;

            var sortParam = lambda.Parameters[0];
            if (sortParam.Type == projection.Parameters[0].Type)
                return sortExpression;

            Expression body;
            if (RawMapperFactory.IsScalarType(sortParam.Type)
                && selectList is [{ Expression: { } item, PropertyType: var itemType }]
                && itemType == sortParam.Type)
            {
                var value = item is LambdaExpression column ? column.Body : item;
                body = JoinIntoSpecHelpers.ReplaceParameter(lambda.Body, sortParam, value);
            }
            else
            {
                body = new ProjectionSortRewriter(sortParam, selectList, projection.Parameters[0]).Visit(lambda.Body);
            }

            return Expression.Lambda(body, projection.Parameters[0]);
        }

        /// <summary>
        /// Replaces a member access on the projected result parameter by the projection expression that
        /// produces the same column. A member that is not part of the projection is rejected, because it
        /// cannot be rendered against the source.
        /// </summary>
        private sealed class ProjectionSortRewriter(
            ParameterExpression sortParameter,
            SelectExpression[] selectList,
            ParameterExpression scalarProjectionParameter) : ExpressionVisitor
        {
            private int _nestedLambdaDepth;

            protected override Expression VisitLambda<T>(Expression<T> node)
            {
                _nestedLambdaDepth++;
                try
                {
                    return base.VisitLambda(node);
                }
                finally
                {
                    _nestedLambdaDepth--;
                }
            }

            protected override Expression VisitMember(MemberExpression node)
            {
                if (ReferenceEquals(node.Expression, sortParameter))
                {
                    // Constructor projections name their columns after the constructor parameters, which
                    // may differ from the member names only by case (KeyValuePair's key/value).
                    for (var comparison = 0; comparison < 2; comparison++)
                    {
                        var comparisonType = comparison == 0 ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                        for (var (i, cnt) = (0, selectList.Length); i < cnt; i++)
                        {
                            var item = selectList[i];
                            if (string.Equals(item.PropertyName, node.Member.Name, comparisonType) && item.Expression is not null)
                            {
                                if (_nestedLambdaDepth > 0
                                    && item.Expression is ParameterExpression projectedParameter
                                    && ReferenceEquals(projectedParameter, scalarProjectionParameter))
                                    DetachedScalarLink.Register(scalarProjectionParameter, node);

                                return item.Expression is LambdaExpression projection ? projection.Body : item.Expression;
                            }
                        }
                    }

                    throw new QueryPreparationException($"The ORDER BY member '{node.Member.Name}' is not part of the projection.");
                }

                return base.VisitMember(node);
            }
        }

        private static void InlineReferencedSelfProjectionOuterReferences(QueryCommand cmd, SelectExpression[]? selectList)
        {
            if (cmd.Paging.IsEmpty
                || selectList is not { Length: > 0 }
                || cmd.ReferencedQueries is not { Count: > 0 })
                return;

            var hasDetachedScalar = false;
            for (var i = 0; i < selectList.Length; i++)
            {
                if (selectList[i].Expression is ParameterExpression projected
                    && DetachedScalarLink.TryGet(projected, out _))
                {
                    hasDetachedScalar = true;
                    break;
                }
            }

            if (!hasDetachedScalar)
                return;

            var outerReferences = cmd.OuterReferences
                ?? (cmd.OuterRegistry as QueryCommand)?.OuterReferences;
            if (outerReferences is not { Count: > 0 })
                return;

            for (var i = 0; i < cmd.ReferencedQueries.Count; i++)
            {
                var referenced = cmd.ReferencedQueries[i];
                if (referenced.PreparedCondition is { } condition)
                    referenced.PreparedCondition = new ReferencedSelfProjectionOuterReferenceInliner(
                        cmd, selectList, outerReferences).Visit(condition);
            }
        }

        private sealed class ReferencedSelfProjectionOuterReferenceInliner(
            QueryCommand outer,
            SelectExpression[] selectList,
            IReadOnlyList<Expression> outerReferences) : ExpressionVisitor
        {
            public override Expression? Visit(Expression? node)
            {
                if (node is not null
                    && OuterReference.TryGetValue(node, out var index, out _)
                    && (uint)index < (uint)outerReferences.Count
                    && outerReferences[index] is MemberExpression
                    {
                        Expression: ParameterExpression owner,
                        Member: PropertyInfo member,
                    }
                    && owner.Type == outer.ResultType)
                {
                    for (var i = 0; i < selectList.Length; i++)
                    {
                        var item = selectList[i];
                        if (!string.Equals(item.PropertyName, member.Name, StringComparison.Ordinal)
                            || item.Expression is null)
                            continue;

                        if (item.Expression is not ParameterExpression projected
                            || !DetachedScalarLink.TryGet(projected, out _))
                            continue;

                        var replacement = item.Expression is LambdaExpression lambda ? lambda.Body : item.Expression;
                        if (replacement is ParameterExpression
                            && outer._from?.SubQuery?.ProjectionExpression is { Body: var sourceBody }
                            && sourceBody.Type == replacement.Type)
                            replacement = sourceBody;

                        return replacement.Type == node.Type ? replacement : Expression.Convert(replacement, node.Type);
                    }
                }

                return base.Visit(node);
            }
        }

        internal static class DetachedScalarLink
        {
            private static readonly ConditionalWeakTable<ParameterExpression, Expression> Links = new();

            internal static void Register(ParameterExpression parameter, Expression outerExpression)
                => Links.AddOrUpdate(parameter, outerExpression);

            internal static bool TryGet(ParameterExpression parameter, [NotNullWhen(true)] out Expression? outerExpression)
                => Links.TryGetValue(parameter, out outerExpression);
        }

        /// <summary>
        /// Metadata-only provider preflight for a tuple value list. When <paramref name="condition"/>
        /// contains a tuple <c>IN</c>/<c>Contains</c> and the bound dialect has no row-value constructor
        /// (SQL Server), throws the pinned <see cref="NotSupportedException"/> before the collection is
        /// evaluated. The dialect is resolved through the concrete <see cref="DataContext"/>; when it is
        /// unavailable the render-time translator guard remains the backstop.
        /// </summary>
        private static void EnsureProviderSupportsTupleInValues(QueryCommand cmd, Expression? condition)
        {
            if (condition is null || !InValues.ContainsTupleInValues(condition))
                return;

            if ((cmd._dataContext as DataContext)?.Dialect is { } dialect && dialect.Tuple is null)
                throw new NotSupportedException(InValues.SqlServerTupleInNotSupportedMessage);
        }

        /// <summary>
        /// Scans every clause whose captured-collection shape is <b>not</b> folded into the plan key for a
        /// tuple <c>IN</c>/<c>Contains</c> and returns <see langword="true"/> when one exists. The SELECT
        /// projection, HAVING, JOIN conditions and derived join sources, GROUP BY, ORDER BY, ARRAY JOIN,
        /// LIMIT BY / DISTINCT ON selectors, named windows, outer references, the FROM
        /// derived table / PIVOT source, set-operation operands, CTE bodies and recursively referenced
        /// subqueries are all unkeyed; only WHERE and PREWHERE fold <c>InValuesShapeHash</c> into the key
        /// and are deliberately excluded. A false positive only forgoes caching (harmless); a false
        /// negative would reuse a plan rendered for another collection shape (a wrong result).
        /// </summary>
        private static bool ScanUnkeyedTupleInValues(QueryCommand cmd)
        {
            var visited = _unkeyedScanVisited ??= new HashSet<QueryCommand>(ReferenceEqualityComparer.Instance);
            visited.Clear();
            try
            {
                return ScanUnkeyedTupleInValues(cmd, visited);
            }
            finally
            {
                visited.Clear();
            }
        }

        private static bool ScanUnkeyedTupleInValues(QueryCommand cmd, HashSet<QueryCommand> visited)
        {
            if (!visited.Add(cmd))
                return false;

            if (cmd._exp is { } projection && InValues.ContainsTupleInValues(projection))
                return true;

            if (cmd._having is { } having && InValues.ContainsTupleInValues(having))
                return true;

            if (cmd._groupExp is { } grouping && InValues.ContainsTupleInValues(grouping))
                return true;

            if (cmd._joins is { } joins)
            {
                for (var i = 0; i < joins.Length; i++)
                {
                    if (joins[i].JoinCondition is { } joinCondition && InValues.ContainsTupleInValues(joinCondition))
                        return true;

                    if (ScanUnkeyedTupleInFrom(joins[i].From, visited))
                        return true;
                }
            }

            // ORDER BY keys are not shape-keyed: a tuple value list there renders a shape-dependent SQL.
            if (cmd._sorting is { } sorting)
            {
                for (var i = 0; i < sorting.Length; i++)
                {
                    if (sorting[i].SortExpression is { } sortExpression && InValues.ContainsTupleInValues(sortExpression))
                        return true;

                    if (sorting[i].PreparedExpression is { } preparedExpression && InValues.ContainsTupleInValues(preparedExpression))
                        return true;
                }
            }

            // ClickHouse ARRAY JOIN expressions; the prepared array is what the renderer consumes.
            if (cmd.Prep?.PreparedArrayJoin is { } preparedArrayJoin)
            {
                for (var i = 0; i < preparedArrayJoin.Length; i++)
                {
                    if (InValues.ContainsTupleInValues(preparedArrayJoin[i]))
                        return true;
                }
            }
            else if (cmd._arrayJoins is { } arrayJoins)
            {
                for (var i = 0; i < arrayJoins.Length; i++)
                {
                    if (InValues.ContainsTupleInValues(arrayJoins[i]))
                        return true;
                }
            }

            if (cmd.LimitBy?.Expression is { } limitBy && InValues.ContainsTupleInValues(limitBy))
                return true;

            if (cmd.DistinctOn?.Expression is { } distinctOn && InValues.ContainsTupleInValues(distinctOn))
                return true;

            if (cmd._setKeySelector is { } setKeySelector && InValues.ContainsTupleInValues(setKeySelector))
                return true;

            if (cmd._setRightKeySelector is { } setRightKeySelector && InValues.ContainsTupleInValues(setRightKeySelector))
                return true;

            // Named windows (WINDOW ... AS (PARTITION BY ... ORDER BY ...)) are not shape-keyed.
            if (cmd._windows is { Count: > 0 } windows)
            {
                for (var i = 0; i < windows.Count; i++)
                {
                    var window = windows[i];

                    for (var p = 0; p < window.PartitionBy.Count; p++)
                    {
                        if (InValues.ContainsTupleInValues(window.PartitionBy[p]))
                            return true;
                    }

                    for (var o = 0; o < window.OrderBy.Count; o++)
                    {
                        if (InValues.ContainsTupleInValues(window.OrderBy[o].Expression))
                            return true;
                    }
                }
            }

            // Correlated outer references render against this statement and are not shape-keyed.
            if (cmd._outerRefs is { Count: > 0 } outerRefs)
            {
                for (var i = 0; i < outerRefs.Count; i++)
                {
                    if (InValues.ContainsTupleInValues(outerRefs[i]))
                        return true;
                }
            }

            // A derived table / PIVOT inner source / TVF argument renders inline in this statement.
            if (ScanUnkeyedTupleInFrom(cmd._from, visited))
                return true;

            // A set-operation operand renders with this statement's provider and its own plan key does
            // not fold the captured-collection shape.
            if (cmd._union is { } union && ScanUnkeyedTupleInValues(union, visited))
                return true;

            // Hoisted CTE bodies render in the same statement.
            if (cmd._ctes is { Count: > 0 } ctes)
            {
                for (var i = 0; i < ctes.Count; i++)
                {
                    if (ScanUnkeyedTupleInValues(ctes[i].Query, visited))
                        return true;

                    // A data-modifying CTE body carries the mutation's nested query (the INSERT ... SELECT
                    // source, the UPDATE/DELETE predicate, or a joined source); it renders inside this
                    // statement's WITH, so an unkeyed tuple value list there is a false negative. The
                    // statement is side-effecting and never cached, but the scan stays exhaustive.
                    if (ctes[i].Mutation is { Source: { } mutationSource } && ScanUnkeyedTupleInValues(mutationSource, visited))
                        return true;
                }
            }

            // A nested subquery (or a correlated apply/CTE body) renders inside this statement, so an
            // unkeyed tuple value list there also makes this command's cached plan unsafe.
            if (cmd._referencedQueries is { Count: > 0 } referenced)
            {
                for (var i = 0; i < referenced.Count; i++)
                {
                    if (ScanUnkeyedTupleInValues(referenced[i], visited))
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Scans a FROM source's rendered subqueries, commands and arguments for an unkeyed tuple value
        /// list, recursing through nested sources: a derived table, a PIVOT inner source, a table-valued
        /// function call, a data-modifying CTE read's column-shape command, a lazy temporary table's
        /// materialisation source, an in-memory LINQ source's commands and lambdas, and a SQL Server
        /// <c>xml.nodes()</c> operand. WHERE/PREWHERE nested inside a subquery are still excluded: the
        /// subquery's own plan key folds that shape, and the derived source's plan hash includes it.
        /// </summary>
        private static bool ScanUnkeyedTupleInFrom(FromExpression? from, HashSet<QueryCommand> visited)
        {
            if (from is null)
                return false;

            if (from.SubQuery is { } subQuery && ScanUnkeyedTupleInValues(subQuery, visited))
                return true;

            // A data-modifying CTE read carries the mutation's RETURNING shape command, which supplies the
            // readable columns of this source and renders through the same statement's WITH.
            if (from.ColumnShape is { } columnShape && ScanUnkeyedTupleInValues(columnShape, visited))
                return true;

            // A lazy temporary table renders its source query as CREATE TEMPORARY TABLE ... AS SELECT in
            // the same batch as this read, so an unkeyed tuple value list there is rendered too.
            if (from.TemporarySource is { } tempTable && ScanUnkeyedTupleInValues(tempTable.Source, visited))
                return true;

            // An in-memory LINQ source holds the outer/inner commands and the operator lambdas. The SQL
            // providers reject the source, but the in-memory provider evaluates the lambdas, so scan all
            // of them; a false positive only forgoes caching.
            if (from.LinqSource is { } linqSource)
            {
                if (ScanUnkeyedTupleInValues(linqSource.OuterCommand, visited))
                    return true;

                if (linqSource.InnerCommand is { } innerCommand && ScanUnkeyedTupleInValues(innerCommand, visited))
                    return true;

                if (linqSource.CollectionSelector is { } collectionSelector && InValues.ContainsTupleInValues(collectionSelector))
                    return true;

                if (linqSource.ResultSelector is { } resultSelector && InValues.ContainsTupleInValues(resultSelector))
                    return true;

                if (linqSource.OuterKeySelector is { } outerKeySelector && InValues.ContainsTupleInValues(outerKeySelector))
                    return true;

                if (linqSource.InnerKeySelector is { } innerKeySelector && InValues.ContainsTupleInValues(innerKeySelector))
                    return true;
            }

            // A SQL Server xml.nodes() rowset renders its operand as the correlated XML column expression.
            if (from.XmlNodes is { } xmlNodes && InValues.ContainsTupleInValues(xmlNodes.Operand))
                return true;

            if (from.Pivot is { } pivot)
            {
                if (pivot.AggregateColumn is { } aggregateColumn && InValues.ContainsTupleInValues(aggregateColumn))
                    return true;

                if (pivot.ForColumn is { } forColumn && InValues.ContainsTupleInValues(forColumn))
                    return true;

                if (ScanUnkeyedTupleInFrom(pivot.Inner, visited))
                    return true;
            }

            if (from.TableFunction is { } tableFunction && InValues.ContainsTupleInValues(tableFunction.Call))
                return true;

            return false;
        }

        /// <summary>
        /// Scans the rendered query graph for invocation values that affect SQL or its validation
        /// without changing the plan key.
        /// </summary>
        internal static bool ScanUnkeyedSqlShape(QueryCommand cmd)
        {
            var visited = _unkeyedScanVisited ??= new HashSet<QueryCommand>(ReferenceEqualityComparer.Instance);
            visited.Clear();
            try
            {
                return ScanUnkeyedSqlShape(cmd, visited, true);
            }
            finally
            {
                visited.Clear();
            }
        }

        private static bool ScanUnkeyedSqlShape(QueryCommand cmd, HashSet<QueryCommand> visited, bool isRoot)
        {
            if (!visited.Add(cmd))
                return false;

            // The root's WHERE/PREWHERE keys scalar list shapes, but not other runtime SQL dependencies.
            // A descendant's conditions are rendered into the owner without re-keying either shape.
            if (HasUnkeyedCondition(cmd, includeScalarInValues: !isRoot))
                return true;

            if (cmd._exp is { } projection && InValues.ContainsUnkeyedSqlShape(projection))
                return true;

            if (cmd._having is { } having && InValues.ContainsUnkeyedSqlShape(having))
                return true;

            if (cmd._groupExp is { } grouping && InValues.ContainsUnkeyedSqlShape(grouping))
                return true;

            if (cmd.EffectiveHaving is { } effectiveHaving && InValues.ContainsUnkeyedSqlShape(effectiveHaving))
                return true;

            if (cmd.EffectiveGroupingKeys is { } effectiveKeys)
            {
                for (var i = 0; i < effectiveKeys.Count; i++)
                    if (InValues.ContainsUnkeyedSqlShape(effectiveKeys[i]))
                        return true;
            }

            if (cmd._joins is { } joins)
            {
                for (var i = 0; i < joins.Length; i++)
                {
                    if (joins[i].JoinCondition is { } joinCondition && InValues.ContainsUnkeyedSqlShape(joinCondition))
                        return true;

                    if (ScanUnkeyedSqlShapeInFrom(joins[i].From, visited))
                        return true;
                }
            }

            // ORDER BY keys are not shape-keyed: a scalar value list there renders a shape-dependent SQL.
            if (cmd._sorting is { } sorting)
            {
                for (var i = 0; i < sorting.Length; i++)
                {
                    if (sorting[i].SortExpression is { } sortExpression && InValues.ContainsUnkeyedSqlShape(sortExpression))
                        return true;

                    if (sorting[i].PreparedExpression is { } preparedExpression && InValues.ContainsUnkeyedSqlShape(preparedExpression))
                        return true;
                }
            }

            // ClickHouse ARRAY JOIN expressions; the prepared array is what the renderer consumes.
            if (cmd.Prep?.PreparedArrayJoin is { } preparedArrayJoin)
            {
                for (var i = 0; i < preparedArrayJoin.Length; i++)
                {
                    if (InValues.ContainsUnkeyedSqlShape(preparedArrayJoin[i]))
                        return true;
                }
            }
            else if (cmd._arrayJoins is { } arrayJoins)
            {
                for (var i = 0; i < arrayJoins.Length; i++)
                {
                    if (InValues.ContainsUnkeyedSqlShape(arrayJoins[i]))
                        return true;
                }
            }

            if (cmd.LimitBy?.Expression is { } limitBy && InValues.ContainsUnkeyedSqlShape(limitBy))
                return true;

            if (cmd.DistinctOn?.Expression is { } distinctOn && InValues.ContainsUnkeyedSqlShape(distinctOn))
                return true;

            if (cmd._setKeySelector is { } setKeySelector && InValues.ContainsUnkeyedSqlShape(setKeySelector))
                return true;

            if (cmd._setRightKeySelector is { } setRightKeySelector && InValues.ContainsUnkeyedSqlShape(setRightKeySelector))
                return true;

            if (cmd.PerParentPartition is { } partition && InValues.ContainsUnkeyedSqlShape(partition))
                return true;

            // Named windows (WINDOW ... AS (PARTITION BY ... ORDER BY ...)) are not shape-keyed.
            if (cmd._windows is { Count: > 0 } windows)
            {
                for (var i = 0; i < windows.Count; i++)
                {
                    var window = windows[i];

                    for (var p = 0; p < window.PartitionBy.Count; p++)
                    {
                        if (InValues.ContainsUnkeyedSqlShape(window.PartitionBy[p]))
                            return true;
                    }

                    for (var o = 0; o < window.OrderBy.Count; o++)
                    {
                        if (InValues.ContainsUnkeyedSqlShape(window.OrderBy[o].Expression))
                            return true;
                    }
                }
            }

            // Correlated outer references render against this statement and are not shape-keyed.
            if (cmd._outerRefs is { Count: > 0 } outerRefs)
            {
                for (var i = 0; i < outerRefs.Count; i++)
                {
                    if (InValues.ContainsUnkeyedSqlShape(outerRefs[i]))
                        return true;
                }
            }

            // A derived table / PIVOT inner source / TVF argument renders inline in this statement.
            if (ScanUnkeyedSqlShapeInFrom(cmd._from, visited))
                return true;

            // A set-operation operand renders with this statement's provider and its own plan key does
            // not fold the captured-collection shape.
            if (cmd._union is { } union && ScanUnkeyedSqlShape(union, visited, false))
                return true;

            // Hoisted CTE bodies render in the same statement.
            if (cmd._ctes is { Count: > 0 } ctes)
            {
                for (var i = 0; i < ctes.Count; i++)
                {
                    if (ScanUnkeyedSqlShape(ctes[i].Query, visited, false))
                        return true;

                    if (ctes[i].Mutation is { Source: { } mutationSource } && ScanUnkeyedSqlShape(mutationSource, visited, false))
                        return true;
                }
            }

            // A nested subquery (or a correlated apply/CTE body) renders inside this statement, so a
            // scalar value list there also makes this command's cached plan unsafe. Its WHERE/PREWHERE is
            // scanned because the owner's plan key does not fold the referenced query's shape on a swap.
            if (cmd._referencedQueries is { Count: > 0 } referenced)
            {
                for (var i = 0; i < referenced.Count; i++)
                {
                    if (ScanUnkeyedSqlShape(referenced[i], visited, false))
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Checks both raw and prepared conditions; preparation can rewrite nodes and inject filters.
        /// </summary>
        private static bool HasUnkeyedCondition(QueryCommand cmd, bool includeScalarInValues)
            => (cmd._condition is { } condition && InValues.ContainsUnkeyedSqlShape(condition, includeScalarInValues))
            || (cmd._preWhere is { } preWhere && InValues.ContainsUnkeyedSqlShape(preWhere, includeScalarInValues))
            || (cmd.PreparedCondition is { } preparedCondition && !ReferenceEquals(preparedCondition, cmd._condition)
                && InValues.ContainsUnkeyedSqlShape(preparedCondition, includeScalarInValues))
            || (cmd.PreparedPreWhere is { } preparedPreWhere && !ReferenceEquals(preparedPreWhere, cmd._preWhere)
                && InValues.ContainsUnkeyedSqlShape(preparedPreWhere, includeScalarInValues));

        /// <summary>
        /// Scans a FROM source's rendered subqueries, commands and arguments for unkeyed SQL shape.
        /// </summary>
        private static bool ScanUnkeyedSqlShapeInFrom(FromExpression? from, HashSet<QueryCommand> visited)
        {
            if (from is null)
                return false;

            if (from.SubQuery is { } subQuery && ScanUnkeyedSqlShape(subQuery, visited, false))
                return true;

            if (from.ColumnShape is { } columnShape && ScanUnkeyedSqlShape(columnShape, visited, false))
                return true;

            if (from.TemporarySource is { } tempTable && ScanUnkeyedSqlShape(tempTable.Source, visited, false))
                return true;

            if (from.LinqSource is { } linqSource)
            {
                if (ScanUnkeyedSqlShape(linqSource.OuterCommand, visited, false))
                    return true;

                if (linqSource.InnerCommand is { } innerCommand && ScanUnkeyedSqlShape(innerCommand, visited, false))
                    return true;

                if (linqSource.CollectionSelector is { } collectionSelector && InValues.ContainsUnkeyedSqlShape(collectionSelector))
                    return true;

                if (linqSource.ResultSelector is { } resultSelector && InValues.ContainsUnkeyedSqlShape(resultSelector))
                    return true;

                if (linqSource.OuterKeySelector is { } outerKeySelector && InValues.ContainsUnkeyedSqlShape(outerKeySelector))
                    return true;

                if (linqSource.InnerKeySelector is { } innerKeySelector && InValues.ContainsUnkeyedSqlShape(innerKeySelector))
                    return true;
            }

            if (from.XmlNodes is { } xmlNodes && InValues.ContainsUnkeyedSqlShape(xmlNodes.Operand))
                return true;

            if (from.Pivot is { } pivot)
            {
                if (pivot.AggregateColumn is { } aggregateColumn && InValues.ContainsUnkeyedSqlShape(aggregateColumn))
                    return true;

                if (pivot.ForColumn is { } forColumn && InValues.ContainsUnkeyedSqlShape(forColumn))
                    return true;

                if (ScanUnkeyedSqlShapeInFrom(pivot.Inner, visited))
                    return true;
            }

            if (from.TableFunction is { } tableFunction && InValues.ContainsUnkeyedSqlShape(tableFunction.Call))
                return true;

            return false;
        }

        private static int PrepareWhere(QueryCommand cmd, LambdaExpression? condition, bool noHash, CancellationToken cancellationToken)
        {
            int wherePlanHash = 7;
            if (condition is not null)
            {
                var innerQueryVisitor = new CorrelatedQueryExpressionVisitor(cmd._dataContext!, cmd, cancellationToken, cmd._dataContext!.Logger);
                cmd.PreparedCondition = innerQueryVisitor.Visit(condition);

                // Reject a tuple value list on a provider without a row-value constructor before the
                // shape is evaluated: the pinned message must win over the evaluation-time failures
                // (null collection, null entry, arity/nested shapes) and no SQL is ever submitted.
                EnsureProviderSupportsTupleInValues(cmd, cmd.PreparedCondition);

                if (!cmd._dontCache && !noHash) unchecked
                    {

                        wherePlanHash = wherePlanHash * 13 + cmd.GetExpressionPlanEqualityComparer().GetHashCode(cmd.PreparedCondition);
                        cmd.Prepared.WhereBasePlanHash = wherePlanHash;

                        // A captured collection contributes no shape to the expression hash, so fold the
                        // evaluated value-list and lookup shape in as well; otherwise a plan built for one
                        // list length (or dictionary size) would be reused for another. The renderer
                        // reuses the evaluated partitions.
                        cmd.InValuesShapeHash = InValues.ComputeShapeHash(cmd.PreparedCondition, cmd, out var partitions, out cmd.Prepared.WhereValueListShape, out var valuesStable);
                        cmd.InValuesPartitions = partitions;
                        cmd.HasTopLevelInValues = cmd.Prepared.WhereValueListShape is not null;
                        cmd.ShapeValuesStable &= valuesStable;
                        if (cmd.HasTopLevelInValues)
                            wherePlanHash = wherePlanHash * 13 + cmd.InValuesShapeHash;
                    }
            }

            return wherePlanHash;
        }

        private static void PreparePreWhere(QueryCommand cmd, bool noHash, CancellationToken cancellationToken)
        {
            if (cmd._preWhere is null)
                return;

            var innerQueryVisitor = new CorrelatedQueryExpressionVisitor(cmd._dataContext!, cmd, cancellationToken, cmd._dataContext!.Logger);
            cmd.PreparedPreWhere = innerQueryVisitor.Visit(cmd._preWhere);

            // Same provider-first rejection as WHERE: a tuple value list must be refused before its
            // shape is evaluated.
            EnsureProviderSupportsTupleInValues(cmd, cmd.PreparedPreWhere);

            if (!cmd._dontCache && !noHash)
            {
                cmd.PreWhereShapeHash = InValues.ComputeShapeHash(cmd.PreparedPreWhere, cmd, out var partitions, out cmd.Prepared.PreWhereValueListShape, out var valuesStable);
                cmd.HasPreWhereInValues = cmd.Prepared.PreWhereValueListShape is not null;
                cmd.ShapeValuesStable &= valuesStable;

                if (partitions is { Count: > 0 })
                {
                    cmd.InValuesPartitions ??= new Dictionary<Expression, InValuesPartition>(ReferenceEqualityComparer.Instance);

                    foreach (var (key, value) in partitions)
                        cmd.InValuesPartitions[key] = value;
                }
            }
        }

        private static void PrepareArrayJoin(QueryCommand cmd, CancellationToken cancellationToken)
        {
            if (cmd._arrayJoins is not { Length: > 0 } arrayJoins)
                return;

            var innerQueryVisitor = new CorrelatedQueryExpressionVisitor(cmd._dataContext!, cmd, cancellationToken, cmd._dataContext!.Logger);
            var prepared = new Expression[arrayJoins.Length];

            for (var (i, cnt) = (0, arrayJoins.Length); i < cnt; i++)
                prepared[i] = innerQueryVisitor.Visit(arrayJoins[i]);

            cmd.Prepared.PreparedArrayJoin = prepared;
        }

        private static SelectExpression[]? PrepareLimitBy(QueryCommand cmd, CancellationToken cancellationToken)
        {
            var columns = cmd.Prep?.LimitByColumns;

            if (cmd.LimitBy is { } limitBy && columns is null)
            {
                if (limitBy.Limit <= 0)
                    throw new QueryPreparationException("LIMIT BY requires a positive row count.");

                if (limitBy.Offset < 0)
                    throw new QueryPreparationException("LIMIT BY offset must be non-negative.");

                columns = BuildKeyColumns(limitBy.Expression, "LIMIT BY", cancellationToken);
            }

            return columns;
        }

        private static SelectExpression[]? PrepareDistinctOn(QueryCommand cmd, CancellationToken cancellationToken)
        {
            var columns = cmd.Prep?.DistinctOnColumns;

            if (cmd.DistinctOn is { } distinctOn && columns is null)
                columns = BuildKeyColumns(distinctOn.Expression, "DISTINCT ON", cancellationToken);

            return columns;
        }

        /// <summary>
        /// Prepares the key columns of a keyed set operation (#510): the left key selector composed
        /// against this command and the right key selector (or, for a key-projection operand, the
        /// right operand's own select list) composed against the second operand. Both sides must
        /// produce the same number of key columns.
        /// </summary>
        private static (SelectExpression[]? Left, SelectExpression[]? Right) PrepareSetKeyColumns(
            QueryCommand cmd, SelectExpression[]? selectList, CancellationToken cancellationToken)
        {
            if (cmd._unionType is not (UnionType.UnionBy or UnionType.IntersectBy or UnionType.ExceptBy))
                return (null, null);

            if (cmd._setKeySelector is null)
                throw new NotSupportedException($"The {cmd._unionType} set operation requires a key selector.");

            var left = BuildSetKeyColumns(cmd, cmd._setKeySelector, selectList, cancellationToken);

            var right = cmd._setRightKeySelector is not null
                ? BuildSetKeyColumns(cmd._union!, cmd._setRightKeySelector, cmd._union!.SelectList, cancellationToken)
                : cmd._union!.SelectList;

            if (right is null || right.Length == 0)
                throw new NotSupportedException(
                    $"The {cmd._unionType} set operation requires the second operand to project its keys.");

            if (left.Length != right.Length)
                throw new NotSupportedException(
                    $"The {cmd._unionType} set operation requires both sides to produce the same number of key columns (left: {left.Length}, right: {right.Length}).");

            return (left, right);
        }

        private static SelectExpression[] BuildSetKeyColumns(
            QueryCommand cmd, LambdaExpression keySelector, SelectExpression[]? selectList, CancellationToken cancellationToken)
        {
            var composed = ComposeSetKeyLambda(cmd, keySelector, selectList);
            var columns = BuildKeyColumns(composed, "keyed set operation key", cancellationToken);
            for (var i = 0; i < columns.Length; i++)
            {
                columns[i].PropertyName = $"__nextorm_k{i}";
                columns[i].OutputName = null;
            }

            return columns;
        }

        /// <summary>
        /// Rewrites a key selector written over the projected result type into one over the branch's
        /// source type, mirroring <see cref="RewriteProjectionSort"/>: a member of the projection
        /// resolves to the expression that produced the already-selected column. A selector already
        /// over the source type (or a command without a projection) is returned unchanged.
        /// </summary>
        private static LambdaExpression ComposeSetKeyLambda(
            QueryCommand cmd, LambdaExpression keySelector, SelectExpression[]? selectList)
        {
            if (cmd._exp is not { Parameters.Count: 1 } projection || keySelector.Parameters.Count != 1)
                return keySelector;

            var keyParameter = keySelector.Parameters[0];
            if (keyParameter.Type == projection.Parameters[0].Type)
                return keySelector;

            Expression body;
            if (RawMapperFactory.IsScalarType(keyParameter.Type)
                && selectList is [{ Expression: { } item, PropertyType: var itemType }]
                && itemType == keyParameter.Type)
            {
                var value = item is LambdaExpression column ? column.Body : item;
                body = JoinIntoSpecHelpers.ReplaceParameter(keySelector.Body, keyParameter, value);
            }
            else
            {
                body = new ProjectionSortRewriter(keyParameter, selectList ?? [], projection.Parameters[0]).Visit(keySelector.Body);
            }

            return Expression.Lambda(body, projection.Parameters[0]);
        }

        /// <summary>
        /// Prepares the partition-key columns of a per-parent paging child command: the eager load's
        /// child key selector resolved into select expressions so the SQL builder can render the
        /// <c>partition by</c> of its <c>row_number()</c> window.
        /// </summary>
        private static SelectExpression[]? PreparePerParentPartition(QueryCommand cmd, CancellationToken cancellationToken)
        {
            var columns = cmd.Prep?.PerParentPartitionColumns;

            if (cmd.PerParentPaging && cmd.PerParentPartition is { } partition && columns is null)
                columns = BuildKeyColumns(partition, "per-parent eager top-N partition", cancellationToken);

            return columns;
        }

        /// <summary>
        /// Folds the named window definitions into the plan key: their names, partition/order keys and
        /// frames all change the emitted <c>WINDOW</c> clause, so two otherwise identical commands must
        /// not share a cached plan.
        /// </summary>
        private static void PrepareWindows(QueryCommand cmd, bool noHash)
        {
            if (cmd.Windows is not { Count: > 0 } windows)
                return;

            if (cmd._dontCache || noHash)
                return;

            var comparer = cmd.GetExpressionPlanEqualityComparer();

            XxHash32 hash = new();
            unchecked
            {
                for (var i = 0; i < windows.Count; i++)
                {
                    var window = windows[i];
                    hash.Add(window.Name);

                    for (var p = 0; p < window.PartitionBy.Count; p++)
                        hash.Add((Expression)window.PartitionBy[p], comparer);

                    for (var o = 0; o < window.OrderBy.Count; o++)
                    {
                        var key = window.OrderBy[o];
                        hash.Add((int)key.Direction);
                        hash.Add((int)key.Comparison);
                        hash.Add(key.Expression, comparer);
                    }

                    if (window.Frame is { } frame)
                    {
                        hash.Add((int)frame.Type);
                        hash.Add((int)frame.Start.Kind);
                        hash.Add(frame.Start.Offset);
                        hash.Add((int)frame.End.Kind);
                        hash.Add(frame.End.Offset);
                        if (frame.Exclusion is { } exclusion)
                            hash.Add((int)exclusion);
                    }
                }

                cmd.WindowsPlanHash = hash.ToHashCode();
            }
        }

        private static SelectExpression[] BuildKeyColumns(LambdaExpression expression, string clauseName, CancellationToken cancellationToken)
        {
            if (expression.Body is NewExpression ctor && !TypeFacts.IsSingleColumnProjection(ctor.Type))
            {
                var args = ctor.Arguments;
                var argsCount = args.Count;

                if (argsCount == 0)
                    throw new QueryPreparationException($"{clauseName} requires at least one key column.");

                var columns = new SelectExpression[argsCount];

                for (var idx = 0; idx < argsCount; idx++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var ctorParam = ctor.Constructor!.GetParameters()[idx];

                    columns[idx] = new SelectExpression(ctorParam.ParameterType)
                    {
                        Index = idx,
                        PropertyName = ctorParam.Name!,
                        Expression = args[idx]
                    };
                }

                return columns;
            }
            else
            {
                var body = expression.Body;
                return
                [
                    new SelectExpression(body.Type)
                    {
                        Index = 0,
                        PropertyName = body is MemberExpression member ? member.Member.Name : "key",
                        Expression = body
                    }
                ];
            }
        }

        private static (SelectExpression[]?, int) PrepareGrouping(QueryCommand cmd, bool noHash, CancellationToken cancellationToken)
        {
            var groupingList = cmd.Prep?.GroupingList;
            int groupingPlanHash = 7;
            if (cmd._groupExp is not null && groupingList is null)
            {
                var columns = BuildKeyColumns(cmd._groupExp, "GROUP BY", cancellationToken);
                groupingList = columns;
                groupingPlanHash = ApplyKeyColumnPlanHashes(cmd, columns, noHash, groupingPlanHash, cancellationToken);
            }
            else if (cmd.EffectiveGroupingKeys is not null && groupingList is null)
            {
                // D362: generic contribution path (additive). EffectiveGroupingKeys non-null means an
                // active grouping contribution; empty list = explicit global aggregation.
                var keys = cmd.EffectiveGroupingKeys;
                if (keys.Count > 0)
                {
                    var columns = new SelectExpression[keys.Count];
                    for (var idx = 0; idx < columns.Length; idx++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var key = keys[idx];
                        columns[idx] = new SelectExpression(key.Type)
                        {
                            Index = idx,
                            PropertyName = $"eg_key_{idx}",
                            Expression = key,
                        };
                    }
                    groupingList = columns;
                    groupingPlanHash = ApplyKeyColumnPlanHashes(cmd, columns, noHash, groupingPlanHash, cancellationToken);
                }
                // Global aggregation (empty keys): no GROUP BY list; HAVING renders as global filter.
            }

            if (cmd._having is not null)
            {
                // Run the correlated-query visitor over HAVING just like WHERE: a subquery in the
                // predicate (correlated on the grouping key or not) then registers its outer references
                // on this command and renders through the normal select path. The visited form is cached
                // on the command and preferred by the renderer.
                var innerQueryVisitor = new CorrelatedQueryExpressionVisitor(cmd._dataContext!, cmd, cancellationToken, cmd._dataContext!.Logger);
                cmd.PreparedHaving = innerQueryVisitor.Visit(cmd._having);

                if (!cmd._dontCache && !noHash) unchecked
                    {
                        // Hash the raw HAVING lambda, matching QueryPlanEqualityComparer.Equals which
                        // compares <c>Having</c>; the prepared form is a deterministic function of it and
                        // of the outer references that the plan key already covers.
                        groupingPlanHash = groupingPlanHash * 13 + cmd.GetExpressionPlanEqualityComparer().GetHashCode(cmd._having);
                    }
            }

            return (groupingList, groupingPlanHash);
        }

        /// <summary>
        /// Computes each key column's plan hash and folds it into the grouping hash with the shared
        /// <c>* 13 + PlanHashCode</c> math. Used by the explicit <c>GROUP BY</c> branch and the
        /// <c>SelectGroup</c> keyed branch so the two cannot drift.
        /// </summary>
        private static int ApplyKeyColumnPlanHashes(
            QueryCommand cmd,
            SelectExpression[] columns,
            bool noHash,
            int groupingPlanHash,
            CancellationToken cancellationToken)
        {
            for (var idx = 0; idx < columns.Length; idx++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var selExp = columns[idx];
                if (!noHash)
                    selExp.PlanHashCode = cmd.GetSelectExpressionPlanEqualityComparer().GetHashCode(selExp);

                if (!cmd._dontCache && !noHash) unchecked
                    {
                        groupingPlanHash = groupingPlanHash * 13 + selExp.PlanHashCode;
                    }
            }

            return groupingPlanHash;
        }

        /// <summary>
        /// D4: tags a materialized <see cref="int"/> column that derives from a wide navigation count,
        /// using the shared provenance test. The three projection shapes (constructor/tuple, single
        /// column, member-init) must agree, so they all call this one helper.
        /// </summary>
        private static void TagWideCountNarrowing(SelectExpression selExp, QueryCommand cmd)
        {
            selExp.IsWideCountNarrowed = selExp.PropertyType == typeof(int)
                && CorrelatedQueryExpressionVisitor.ContainsNavigationCountNarrowing(selExp.Expression, cmd);
        }

    }

    // =============================================================================================
    // T201 D201-3 — specialized top-level preparation reuse: raw descriptor + transactional apply.
    //
    // The descriptor is captured BEFORE ordinary preparation mutates the command and covers the
    // complete SQL-affecting raw graph. Verification is a raw structural differential: it must
    // never be replaced by prepared-form equality, because QueryPlanEqualityComparer compares only
    // the prepared projection/condition/grouping forms.
    // =============================================================================================

    /// <summary>
    /// Snapshot of one node of a command's <b>pre-preparation</b> graph, plus the recursive snapshot of
    /// its nested command nodes. The descriptor still retains raw user lambdas; the receiver identities
    /// used to verify them are separate tokens, not references to the receivers.
    /// </summary>
    internal sealed class RawShape
    {
        internal Type? EntityType;
        internal Type? ResultType;
        internal Type? ProjectionType;
        internal PlanMappingIdentity Mapping;
        internal object? Dialect;
        internal bool IdentitySlotAliases;
        internal bool SingleRow, IsDistinct, GroupByWithTotals, Final, DocumentMode, IgnoreColumns;
        internal bool PerParentPaging, PerParentPagingEmbedded, DefaultOnEmpty, SingleScalar;
        internal bool HasPerParentEagerTopN, BindArrayJoinElement;
        internal GroupingType GroupingType;
        internal IReadOnlyList<int[]>? GroupingSets;
        internal Paging Paging;
        internal ArrayJoinKind ArrayJoinKind;
        internal double? SampleRatio;
        internal double SampleOffset;
        internal IReadOnlyList<KeyValuePair<string, string>>? Settings;
        internal string? Tag;
        internal IReadOnlyList<string>? Hints, TableHints, IndexHints, TablesInScopeHints;
        internal IndexHintKind IndexHintKind;
        internal ForJsonClause? ForJsonClause;
        internal ForXmlClause? ForXmlClause;
        internal TableSampleClause? TableSample;
        internal TemporalClause? Temporal;
        internal LockClause? RowLock, SourceLockClause;
        internal LimitByClause? LimitBy;
        internal DistinctOnClause? DistinctOn;
        internal IReadOnlyList<WindowDefinition>? Windows;
        internal QueryFilterScope? FilterScope;
        // The seven raw settings whose Resolved* counterparts an apply overwrites (so the post-apply
        // key check cannot see a difference in them) — plus the raw indicator flags.
        internal bool? QuoteIdentifiers;
        internal object? NamingConventionIdentity;
        internal KeywordCase? KeywordCase;
        internal int? CommandTimeout;
        internal EagerLoadMode? EagerLoadMode;
        internal EagerLoadShape EagerLoadShape;
        internal CollectionSlotShape CollectionSlotShape;
        // Effective (override ?? context) forms of the settings an apply overwrites via Resolved*:
        // two contexts of the same type with different defaults must never share a candidate.
        internal bool EffectiveQuoteIdentifiers;
        internal object? EffectiveNamingConventionIdentity;
        internal KeywordCase EffectiveKeywordCase;
        internal int? EffectiveCommandTimeout;
        internal EagerLoadMode? ContextEagerLoadMode;
        // Raw expression-bearing members.
        internal LambdaExpression? Exp, Condition, Group, Having, PreWhere, PerParentPartition;
        internal LambdaExpression[]? ArrayJoins;
        internal Sorting[]? Sorting;
        internal JoinExpression[]? Joins;
        internal FromExpression? From;
        // The resolvable raw identity of the (plain) FROM source: the comparer alone is not a substitute
        // for comparing the table identity explicitly.
        internal string? FromTable;
        internal FromExpression.EntityBinding? FromBinding;
        // Nested command nodes (raw, captured before preparation).
        internal UnionType UnionType;
        internal LambdaExpression? SetKeySelector, SetRightKeySelector;
        internal RawShape? Union;
        internal CteShape[]? Ctes;
        // A lookup borrows the fresh command's components. A published graph stores only their
        // comparison data on the root, set-operation operands and CTE declarations.
        internal ComponentSet Components;
        private ComponentShape[]? _componentShapes;
        private bool _requiresStaging;
        internal RawShape? UnionToStage => Union is { _requiresStaging: true } ? Union : null;
        internal bool HasCtesToStage { get; private set; }
        internal bool RebindGrouping { get; private set; }
        internal bool UseCurrentWhere { get; private set; }
        internal bool UseCurrentSorting { get; private set; }
        internal bool UseCurrentScalarProjection { get; private set; }
        internal bool UseCurrentWindows { get; private set; }
        internal bool UseCurrentNaming { get; private set; }
        // Receiver identity at each captured-member occurrence, in traversal order. The same set of
        // owners is not enough: all occurrences must read the same owners as the staged expressions.
        internal object?[]? Closures;

        /// <summary>Structural fingerprint used only to partition candidates into buckets.</summary>
        internal int Fingerprint;

        internal RawShape WithComparisonClauses(LambdaExpression? condition, Sorting[]? sorting, LambdaExpression? projection,
            WindowDefinition[]? windows)
        {
            var copy = (RawShape)MemberwiseClone();
            copy._requiresStaging = true;
            copy.UseCurrentWhere = !ReferenceEquals(Condition, condition);
            copy.UseCurrentSorting = !ReferenceEquals(Sorting, sorting);
            copy.Condition = condition;
            copy.Sorting = sorting;
            if (projection is not null)
            {
                copy.Exp = projection;
                copy.UseCurrentScalarProjection = true;
            }
            if (windows is not null)
            {
                copy.Windows = windows;
                copy.UseCurrentWindows = true;
            }
            return copy;
        }

        internal RawShape? SnapshotForReplay(QueryCommand prepared)
        {
            if ((Ctes?.Length ?? 0) != (prepared._ctes?.Count ?? 0)
                || (Union is null) != (prepared._union is null)
                || prepared.OuterRegistry is not null
                || prepared.Prep is { ReferencedQueries.Count: > 0 } or { OuterRefs.Count: > 0 }
                || prepared.NavigationPaths is { Count: > 0 }
                || prepared.NavigationChain is not null
                || prepared.JunctionChildFilter is not null
                || !IsPlainTableSource(prepared._from))
                return null;

            if (prepared._joins is { } joins)
            {
                foreach (var join in joins)
                {
                    if (join.ApplySource is not null || !IsPlainTableSource(join.From))
                        return null;
                }
            }

            if (SnapshotComponents(prepared) is not { } replay)
                return null;
            if (Closures is { Length: > 0 })
            {
                // A structural match alone cannot let an executable snapshot own the capture.
                // Unsupported clauses still use the ordinary normalized plan.
                var detached = prepared.SnapshotRawClauses(replay);
                if (detached is null)
                    return null;
                replay = detached;
            }

            if (prepared.ResolvedNamingConvention is not null and not SnakeCaseNamingConvention
                || prepared.NamingConvention is not null and not SnakeCaseNamingConvention)
            {
                if (ReferenceEquals(replay, this))
                    replay = (RawShape)MemberwiseClone();
                replay._requiresStaging = true;
                replay.UseCurrentNaming = true;
            }

            if (GroupingSets is not null || Settings is not null || Hints is not null || TableHints is not null
                || IndexHints is not null || TablesInScopeHints is not null || Windows is not null)
            {
                if (ReferenceEquals(replay, this))
                    replay = (RawShape)MemberwiseClone();
                replay.GroupingSets = GroupingSets?.Select(static set => (int[])set.Clone()).ToArray();
                replay.Settings = Settings?.ToArray();
                replay.Hints = Hints?.ToArray();
                replay.TableHints = TableHints?.ToArray();
                replay.IndexHints = IndexHints?.ToArray();
                replay.TablesInScopeHints = TablesInScopeHints?.ToArray();
                if (!replay.UseCurrentWindows && Windows is { } windows)
                    replay.Windows = RewriteWindowExpressions(windows);
            }

            var union = Union?.SnapshotForReplay(prepared._union!);
            if (Union is not null && union is null)
                return null;

            CteShape[]? ctes = null;
            if (Ctes is { } declarations)
            {
                for (var i = 0; i < declarations.Length; i++)
                {
                    var declaration = declarations[i];
                    // Prepared declarations keep their hoisted order. Pair bodies by name.
                    var preparedBody = prepared._ctes!.FirstOrDefault(cte => cte.Name == declaration.Name);
                    var body = preparedBody is null ? null : declaration.Body.SnapshotForReplay(preparedBody.Query);
                    if (body is null)
                        return null;
                    if (!ReferenceEquals(body, declaration.Body))
                    {
                        ctes ??= (CteShape[])declarations.Clone();
                        ctes[i] = declaration.WithBody(body);
                    }
                }
            }

            if (ReferenceEquals(union, Union) && ctes is null)
                return replay;

            var copy = ReferenceEquals(replay, this) ? (RawShape)MemberwiseClone() : replay;
            copy.Union = union;
            copy.Ctes = ctes ?? Ctes;
            copy.HasCtesToStage |= ctes is not null;
            copy._requiresStaging = true;
            return copy;
        }

        private RawShape? SnapshotComponents(QueryCommand prepared)
        {
            if (Components.IsEmpty)
                return this;

            var copy = (RawShape)MemberwiseClone();
            copy._requiresStaging = true;
            var shapes = new ComponentShape[Components.Count];
            for (var i = 0; i < shapes.Length; i++)
            {
                // The grouping component's raw contract uses the command's own projection. If it
                // falls back to a projection supplied by the component, that shape isn't available here.
                if (Exp is null && Components[i] is IRawGroupingComponent)
                    return null;

                var component = ReadComponentShape(i);
                var selectors = prepared.TryGetRawGroupingSelectors(this, component.Selectors);
                copy.RebindGrouping |= selectors is not null;
                shapes[i] = component with { Selectors = selectors ?? (LambdaExpression[])component.Selectors.Clone() };
            }
            copy._componentShapes = shapes;
            copy.Components = default;
            return copy;
        }

        internal RawShape? FindCteToStage(string name)
        {
            foreach (var cte in Ctes!)
            {
                if (cte.Body._requiresStaging && string.Equals(cte.Name, name, StringComparison.Ordinal))
                    return cte.Body;
            }
            return null;
        }

        internal sealed class CteShape
        {
            internal string Name = string.Empty;
            internal bool Recursive;
            internal int? MaxRecursion;
            internal bool TypedProjection;
            internal RawShape Body = null!;

            internal CteShape WithBody(RawShape body)
            {
                var copy = (CteShape)MemberwiseClone();
                copy.Body = body;
                return copy;
            }
        }

        /// <summary>
        /// Compares the component part of two raw shapes. Selectors go through the expression comparer of
        /// the fresh command, exactly like every other expression-bearing member; the scalar identity is
        /// compared with <see cref="object.Equals(object)"/>.
        /// </summary>
        private bool ComponentsMatch(RawShape other, QueryCommand comparerSource)
        {
            var count = _componentShapes?.Length ?? Components.Count;
            if (count != (other._componentShapes?.Length ?? other.Components.Count)) return false;
            if (count == 0) return true;

            var comparer = comparerSource.GetExpressionPlanEqualityComparer();
            for (var i = 0; i < count; i++)
            {
                var left = ReadComponentShape(i);
                var right = other.ReadComponentShape(i);
                if (left.Type != right.Type || left.Slot != right.Slot || left.Contribution != right.Contribution
                    || !Equals(left.State, right.State) || left.Selectors.Length != right.Selectors.Length)
                    return false;

                for (var j = 0; j < left.Selectors.Length; j++)
                {
                    if (!comparer.Equals(left.Selectors[j], right.Selectors[j])) return false;
                }
            }

            return true;
        }

        private ComponentShape ReadComponentShape(int index)
        {
            if (_componentShapes is { } shapes)
                return shapes[index];

            var component = Components[index];
            var shape = (IQueryComponentShape)component;
            return new ComponentShape(component.GetType(), component.Slot, component.Contribution, shape.ShapeState, shape.ShapeSelectors);
        }

        private readonly record struct ComponentShape(Type Type, Type Slot, QueryComponentContribution Contribution,
            object? State, LambdaExpression[] Selectors);

        /// <summary>
        /// Full raw structural differential against another descriptor of the same graph. Uses the
        /// comparers of <paramref name="comparerSource"/> (the current fresh command) for every
        /// expression-bearing member, so member/method identity, literal-vs-parameter classification
        /// and shape-sensitive IN/PreWhere distinctions are compared the same way the plan key does.
        /// </summary>
        internal bool Matches(RawShape other, QueryCommand comparerSource)
        {
            if (ReferenceEquals(this, other)) return true;
            if (other is null) return false;

            if (EntityType != other.EntityType || ResultType != other.ResultType || ProjectionType != other.ProjectionType) return false;
            if (Mapping != other.Mapping) return false;
            if (!Equals(Dialect, other.Dialect)) return false;
            if (IdentitySlotAliases != other.IdentitySlotAliases) return false;
            if (SingleRow != other.SingleRow || IsDistinct != other.IsDistinct || GroupByWithTotals != other.GroupByWithTotals) return false;
            if (Final != other.Final || DocumentMode != other.DocumentMode || IgnoreColumns != other.IgnoreColumns) return false;
            if (PerParentPaging != other.PerParentPaging || PerParentPagingEmbedded != other.PerParentPagingEmbedded) return false;
            if (DefaultOnEmpty != other.DefaultOnEmpty || SingleScalar != other.SingleScalar) return false;
            if (HasPerParentEagerTopN != other.HasPerParentEagerTopN) return false;
            if (GroupingType != other.GroupingType) return false;
            if (!GroupingSetsEqual(GroupingSets, other.GroupingSets)) return false;
            if (Paging.Limit != other.Paging.Limit || Paging.Offset != other.Paging.Offset || Paging.HasWithTies != other.Paging.HasWithTies) return false;
            if (ArrayJoinKind != other.ArrayJoinKind || BindArrayJoinElement != other.BindArrayJoinElement) return false;
            if (SampleRatio != other.SampleRatio || SampleOffset != other.SampleOffset) return false;
            if (!SettingsEqual(Settings, other.Settings)) return false;
            if (!string.Equals(Tag, other.Tag, StringComparison.Ordinal)) return false;
            if (!StringListsEqual(Hints, other.Hints) || !StringListsEqual(TableHints, other.TableHints)) return false;
            if (!StringListsEqual(IndexHints, other.IndexHints) || !StringListsEqual(TablesInScopeHints, other.TablesInScopeHints)) return false;
            if (IndexHintKind != other.IndexHintKind) return false;
            if (!Equals(ForJsonClause, other.ForJsonClause) || !Equals(ForXmlClause, other.ForXmlClause)) return false;
            if (!Equals(TableSample, other.TableSample) || !Equals(Temporal, other.Temporal)) return false;
            if (!Equals(RowLock, other.RowLock) || !Equals(SourceLockClause, other.SourceLockClause)) return false;
            if (!Equals(LimitBy, other.LimitBy) || !Equals(DistinctOn, other.DistinctOn)) return false;
            if (!ComponentsMatch(other, comparerSource)) return false;
            if (!ClosureIdentitiesEqual(Closures, other.Closures)) return false;
            if (!FilterScopeEqual(FilterScope, other.FilterScope)) return false;

            // The seven RawDescriptorDifferential settings.
            if (QuoteIdentifiers != other.QuoteIdentifiers) return false;
            if (!ReferenceEquals(NamingConventionIdentity, other.NamingConventionIdentity)) return false;
            if (KeywordCase != other.KeywordCase) return false;
            if (CommandTimeout != other.CommandTimeout) return false;
            if (EagerLoadMode != other.EagerLoadMode) return false;
            if (!EagerLoadShape.Equals(other.EagerLoadShape)) return false;
            if (!CollectionSlotShape.Equals(other.CollectionSlotShape)) return false;

            // Effective (override ?? context) settings that an apply overwrites through Resolved*.
            if (EffectiveQuoteIdentifiers != other.EffectiveQuoteIdentifiers) return false;
            if (!ReferenceEquals(EffectiveNamingConventionIdentity, other.EffectiveNamingConventionIdentity)) return false;
            if (EffectiveKeywordCase != other.EffectiveKeywordCase) return false;
            if (EffectiveCommandTimeout != other.EffectiveCommandTimeout) return false;
            if (ContextEagerLoadMode != other.ContextEagerLoadMode) return false;

            var exp = comparerSource.GetExpressionPlanEqualityComparer();
            if (!exp.Equals(Exp, other.Exp) || !exp.Equals(Condition, other.Condition)) return false;
            if (!exp.Equals(Group, other.Group) || !exp.Equals(Having, other.Having)) return false;
            if (!exp.Equals(PreWhere, other.PreWhere) || !exp.Equals(PerParentPartition, other.PerParentPartition)) return false;
            if (!exp.Equals(SetKeySelector, other.SetKeySelector) || !exp.Equals(SetRightKeySelector, other.SetRightKeySelector)) return false;
            if (!LambdaArraysEqual(ArrayJoins, other.ArrayJoins, exp)) return false;

            if (!RawSortingEqual(Sorting, other.Sorting, exp)) return false;
            if (!comparerSource.GetJoinExpressionPlanEqualityComparer().Equals(Joins, other.Joins)) return false;
            if (!comparerSource.GetFromExpressionPlanEqualityComparer().Equals(From, other.From)) return false;
            if (!string.Equals(FromTable, other.FromTable, StringComparison.Ordinal)) return false;
            if (!Nullable.Equals(FromBinding, other.FromBinding)) return false;
            if (!WindowsEqual(Windows, other.Windows, exp)) return false;

            if (UnionType != other.UnionType) return false;
            if (!NestedEqual(Union, other.Union, comparerSource)) return false;
            return CtesEqual(Ctes, other.Ctes, comparerSource);
        }

        private static bool NestedEqual(RawShape? a, RawShape? b, QueryCommand src)
            => a is null ? b is null : b is not null && a.Matches(b, src);

        private static bool RawSortingEqual(Sorting[]? a, Sorting[]? b, ExpressionPlanEqualityComparer exp)
        {
            // A fresh sort has no prepared expression. The normalized comparer would see only
            // its direction and ordinal and could accept a different authored key in this bucket.
            if (ReferenceEquals(a, b)) return true;
            if (a is null || b is null || a.Length != b.Length) return false;
            for (var i = 0; i < a.Length; i++)
            {
                ref readonly var left = ref a[i];
                ref readonly var right = ref b[i];
                if (left.Direction != right.Direction
                    || left.NullsPosition != right.NullsPosition
                    || left.Comparison != right.Comparison
                    || left.ColumnIndex != right.ColumnIndex
                    || !exp.Equals(left.SortExpression, right.SortExpression))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Exact receiver identity at each captured occurrence. Different instances (even with equal
        /// members) cannot share a raw recipe, because its prepared expressions read their owners live.
        /// </summary>
        private static bool ClosureIdentitiesEqual(object?[]? a, object?[]? b)
        {
            if (a is null || a.Length == 0) return b is null || b.Length == 0;
            if (b is null || b.Length != a.Length) return false;
            for (var i = 0; i < a.Length; i++)
            {
                if (!ReferenceEquals(a[i], b[i])) return false;
            }

            return true;
        }

        private static bool CtesEqual(CteShape[]? a, CteShape[]? b, QueryCommand src)
        {
            if (a is null || a.Length == 0) return b is null || b.Length == 0;
            if (b is null || b.Length != a.Length) return false;

            // Paired by name, never by position after transformation (hoisting may reorder a declaration tree).
            for (var i = 0; i < a.Length; i++)
            {
                var match = false;
                for (var j = 0; j < b.Length; j++)
                {
                    if (!string.Equals(a[i].Name, b[j].Name, StringComparison.Ordinal)) continue;
                    if (a[i].Recursive != b[j].Recursive || a[i].MaxRecursion != b[j].MaxRecursion) return false;
                    if (a[i].TypedProjection != b[j].TypedProjection) return false;
                    if (!a[i].Body.Matches(b[j].Body, src)) return false;
                    match = true;
                    break;
                }

                if (!match) return false;
            }

            return true;
        }

        private static bool LambdaArraysEqual(LambdaExpression[]? a, LambdaExpression[]? b, ExpressionPlanEqualityComparer exp)
        {
            if (a is null || a.Length == 0) return b is null || b.Length == 0;
            if (b is null || b.Length != a.Length) return false;
            for (var i = 0; i < a.Length; i++)
            {
                if (!exp.Equals(a[i], b[i])) return false;
            }

            return true;
        }

        private static bool WindowsEqual(IReadOnlyList<WindowDefinition>? a, IReadOnlyList<WindowDefinition>? b, ExpressionPlanEqualityComparer exp)
        {
            if (a is null || a.Count == 0) return b is null || b.Count == 0;
            if (b is null || b.Count != a.Count) return false;
            for (var i = 0; i < a.Count; i++)
            {
                var x = a[i];
                var y = b[i];
                if (!string.Equals(x.Name, y.Name, StringComparison.Ordinal)) return false;
                if (x.PartitionBy.Count != y.PartitionBy.Count || x.OrderBy.Count != y.OrderBy.Count) return false;
                for (var p = 0; p < x.PartitionBy.Count; p++)
                {
                    if (!exp.Equals(x.PartitionBy[p], y.PartitionBy[p])) return false;
                }

                for (var o = 0; o < x.OrderBy.Count; o++)
                {
                    if (x.OrderBy[o].Direction != y.OrderBy[o].Direction) return false;
                    if (x.OrderBy[o].Comparison != y.OrderBy[o].Comparison) return false;
                    if (!exp.Equals(x.OrderBy[o].Expression, y.OrderBy[o].Expression)) return false;
                }

                if (x.Frame?.Type != y.Frame?.Type
                    || x.Frame?.Start.Kind != y.Frame?.Start.Kind
                    || x.Frame?.Start.Offset != y.Frame?.Start.Offset
                    || x.Frame?.End.Kind != y.Frame?.End.Kind
                    || x.Frame?.End.Offset != y.Frame?.End.Offset
                    || x.Frame?.Exclusion != y.Frame?.Exclusion)
                    return false;
            }

            return true;
        }

        private static bool FilterScopeEqual(QueryFilterScope? a, QueryFilterScope? b)
            => a is null ? b is null : b is not null && a.Equals(b);

        private static bool StringListsEqual(IReadOnlyList<string>? a, IReadOnlyList<string>? b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a is null || b is null || a.Count != b.Count) return false;
            for (var i = 0; i < a.Count; i++)
            {
                if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
            }

            return true;
        }

        private static bool SettingsEqual(IReadOnlyList<KeyValuePair<string, string>>? a, IReadOnlyList<KeyValuePair<string, string>>? b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a is null || b is null || a.Count != b.Count) return false;
            for (var i = 0; i < a.Count; i++)
            {
                if (!string.Equals(a[i].Key, b[i].Key, StringComparison.Ordinal)) return false;
                if (!string.Equals(a[i].Value, b[i].Value, StringComparison.Ordinal)) return false;
            }

            return true;
        }

        private static bool GroupingSetsEqual(IReadOnlyList<int[]>? a, IReadOnlyList<int[]>? b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a is null || b is null || a.Count != b.Count) return false;
            for (var s = 0; s < a.Count; s++)
            {
                if (a[s].Length != b[s].Length) return false;
                for (var i = 0; i < a[s].Length; i++)
                {
                    if (a[s][i] != b[s][i]) return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// Captures the raw descriptor of a fresh command graph, or <see langword="null"/> when any
    /// required identity cannot be obtained and proved before preparation — such a shape is
    /// <b>ineligible</b> and must take the ordinary path, never an optimistic hit.
    /// </summary>
    /// <remarks>
    /// A captured closure does not make a graph ineligible by itself: the captured values are bound as
    /// parameters at execution, so the shape records the captured <b>closure identities</b> and a hit is
    /// only possible for the very same instances, whose live members then rebind the fresh values. A
    /// captured <see cref="QueryCommand"/> still makes the graph ineligible (it can change the rendered
    /// statement without changing this shape).
    /// </remarks>
    internal static RawShape? CaptureRawShape(QueryCommand cmd) => CaptureRawShape(cmd, 0);

    private static RawShape? CaptureRawShape(QueryCommand cmd, int depth)
    {
        // Deep/cyclic graphs and any already-mutated command are ineligible.
        if (depth > 8 || cmd._isPrepared) return null;
        if (cmd._customData is not null) return null;
        // A bare entity select has a trivial prepared plan, so the raw-descriptor probe costs more than
        // the preparation it can skip. Only the root probe is suppressed; a nested CTE/union body still
        // contributes its shape to the outer descriptor.
        if (depth == 0 && IsTrivialEntitySelect(cmd)) return null;
        if (cmd._referencedQueries is { Count: > 0 } || cmd._outerRefs is { Count: > 0 }) return null;
        if (cmd.HasDataModifyingCte || cmd.HasTemporarySource()) return null;

        // A query component carries structural state that only it can describe before preparation. A
        // component that implements IQueryComponentShape names that state (slot, contribution, scalar
        // flags, selectors), and it becomes part of the raw shape; one that does not is invisible here,
        // so the whole graph stays ineligible for the recipe path — reusing a plan prepared for a
        // different component would silently change the rendered SQL.
        // #368: carry the command's allocation-free component state into the shape instead of copying
        // ComponentShape[n] and allocating a ComponentShape per capture. Every element is IQueryComponent
        // (and, because capture succeeds, IQueryComponentShape); shape data is read through the interface.
        var components = cmd.ComponentsState;
        for (var i = 0; i < components.Count; i++)
        {
            if (components[i] is not IQueryComponentShape) return null;
        }

        // The set-operation operand's descriptor is captured ONCE and travels on the root shape below.
        // Re-capturing it here just to test eligibility allocated a complete second RawShape (plus its
        // nested nodes) per set-op query and threw it away; the retained capture is the same descriptor
        // the eligibility test needs, so the duplicate is not built at all.
        RawShape? union = null;
        if (cmd._union is not null)
        {
            union = CaptureRawShape(cmd._union, depth + 1);
            if (union is null) return null;
        }

        if (!IsPlainTableSource(cmd._from)) return null;

        var joins = cmd._joins;
        if (joins is { Length: > 0 })
        {
            for (var i = 0; i < joins.Length; i++)
            {
                if (!IsPlainTableSource(joins[i].From)) return null;
            }
        }

        RawShape.CteShape[]? ctes = null;
        if (cmd._ctes is { Count: > 0 } declarations)
        {
            ctes = new RawShape.CteShape[declarations.Count];
            for (var i = 0; i < declarations.Count; i++)
            {
                var cte = declarations[i];
                // A flattened (already hoisted) declaration tree is required: CteHoister.Hoist
                // reassigns the list, so a nested declaration tree has no stable pre/post pairing.
                // A typed recursive reference owns the live anchor and cannot be staged from a recipe.
                if (cte.Mutation is not null || cte.RecursiveReference is not null || cte.Query._ctes is { Count: > 0 }) return null;

                var body = CaptureRawShape(cte.Query, depth + 1);
                if (body is null) return null;

                ctes[i] = new RawShape.CteShape
                {
                    Name = cte.Name,
                    Recursive = cte.Recursive,
                    MaxRecursion = cte.MaxRecursion,
                    TypedProjection = cte.TypedProjection,
                    Body = body,
                };
            }
        }

        var shape = new RawShape
        {
            EntityType = cmd._srcType,
            ResultType = cmd.ResultType,
            ProjectionType = cmd.ProjectionType,
            Mapping = cmd.PlanMapping,
            Dialect = cmd.PlanDialect,
            IdentitySlotAliases = cmd.IdentitySlotAliases,
            SingleRow = cmd.SingleRow,
            IsDistinct = cmd.IsDistinct,
            GroupByWithTotals = cmd.GroupByWithTotals,
            Final = cmd.Final,
            DocumentMode = cmd.DocumentMode,
            IgnoreColumns = cmd.IgnoreColumns,
            PerParentPaging = cmd.PerParentPaging,
            PerParentPagingEmbedded = cmd.PerParentPagingEmbedded,
            DefaultOnEmpty = cmd.DefaultOnEmpty,
            SingleScalar = cmd.SingleScalar,
            HasPerParentEagerTopN = cmd.HasPerParentEagerTopN,
            BindArrayJoinElement = cmd.BindArrayJoinElement,
            GroupingType = cmd.GroupingType,
            GroupingSets = cmd.GroupingSets,
            Paging = cmd.Paging,
            ArrayJoinKind = cmd.ArrayJoinKind,
            SampleRatio = cmd.SampleRatio,
            SampleOffset = cmd.SampleOffset,
            Settings = cmd.Settings,
            Tag = cmd.Tag,
            Hints = cmd._hints,
            TableHints = cmd.TableHints,
            IndexHints = cmd.IndexHints,
            TablesInScopeHints = cmd.TablesInScopeHints,
            IndexHintKind = cmd.IndexHintKind,
            ForJsonClause = cmd.ForJsonClause,
            ForXmlClause = cmd.ForXmlClause,
            TableSample = cmd.TableSample,
            Temporal = cmd.Temporal,
            RowLock = cmd.RowLock,
            SourceLockClause = cmd.SourceLockClause,
            LimitBy = cmd.LimitBy,
            DistinctOn = cmd.DistinctOn,
            Windows = cmd._windows,
            FilterScope = cmd._filterScope,
            QuoteIdentifiers = cmd.QuoteIdentifiers,
            NamingConventionIdentity = PlanObjectIdentity.For(cmd.NamingConvention),
            KeywordCase = cmd.KeywordCase,
            CommandTimeout = cmd.CommandTimeout,
            EagerLoadMode = cmd.EagerLoadMode,
            EagerLoadShape = cmd.EagerLoadShape,
            CollectionSlotShape = cmd.CollectionSlotShape,
            EffectiveQuoteIdentifiers = cmd.QuoteIdentifiers ?? cmd._dataContext?.QuoteIdentifiers ?? false,
            EffectiveNamingConventionIdentity = PlanObjectIdentity.ForNamingConvention(cmd.NamingConvention ?? cmd._dataContext?.NamingConvention),
            EffectiveKeywordCase = cmd.KeywordCase ?? cmd._dataContext?.KeywordCase ?? default,
            EffectiveCommandTimeout = cmd.CommandTimeout is int effectiveTimeout && effectiveTimeout > 0
                ? effectiveTimeout
                : cmd._dataContext?.CommandTimeout is int contextTimeout && contextTimeout > 0 ? contextTimeout : null,
            ContextEagerLoadMode = cmd._dataContext?.EagerLoadMode,
            Exp = cmd._exp,
            Condition = cmd._condition,
            Group = cmd._groupExp,
            Having = cmd._having,
            PreWhere = cmd._preWhere,
            PerParentPartition = cmd.PerParentPartition,
            ArrayJoins = cmd._arrayJoins is null ? null : (LambdaExpression[])cmd._arrayJoins.Clone(),
            Sorting = cmd._sorting is null ? null : (Sorting[])cmd._sorting.Clone(),
            Joins = joins is null ? null : (JoinExpression[])joins.Clone(),
            From = cmd._from,
            FromTable = cmd._from?.Table,
            FromBinding = cmd._from?.SourceBinding,
            UnionType = cmd._unionType,
            SetKeySelector = cmd._setKeySelector,
            SetRightKeySelector = cmd._setRightKeySelector,
            Union = union,
            Ctes = ctes,
            Components = components,
        };

        // A captured closure keeps the graph eligible only when its identity travels in the shape: the
        // captured values are bound as parameters at execution, so the same closure instance rebinds a
        // changed value into the same recipe while a different instance must build its own shape. A
        // captured QueryCommand can change the rendered statement without changing this shape, so it
        // stays ineligible exactly as before.
        if (!TryScanClosureKey(cmd, capture: true, out var closureHash, out var closures)) return null;
        shape.Closures = closures;

        // The fingerprint is the same structural identity the warm hit derives from a fresh command, so
        // the published shape and a later probe can never disagree about which bucket they belong to.
        var comparers = new RawFingerprintComparers(cmd);
        if (ComputeRawFingerprint(cmd, 0, ref comparers, closureHash) is not int fingerprint) return null;
        shape.Fingerprint = fingerprint;
        return shape;
    }

    /// <summary>
    /// Whether the command is a bare entity select with no clause that would make preparation worth a
    /// raw-descriptor probe. Such a query still goes through the ordinary plan cache; only the
    /// pre-preparation recipe attempt is skipped.
    /// </summary>
    private static bool IsTrivialEntitySelect(QueryCommand cmd)
        => cmd._srcType is not null
            && cmd._exp is null
            && cmd._condition is null
            && cmd._preWhere is null
            && cmd._having is null
            && cmd._groupExp is null
            && cmd._union is null
            && cmd._ctes is not { Count: > 0 }
            && cmd._joins is not { Length: > 0 }
            && cmd._sorting is not { Length: > 0 }
            && cmd._arrayJoins is not { Length: > 0 }
            && cmd._windows is not { Count: > 0 }
            && cmd.LimitBy is null
            && cmd.DistinctOn is null
            && cmd.Paging.Limit == 0
            && cmd.Paging.Offset == 0
            && !cmd.Paging.HasWithTies
            && cmd.NavigationPaths is null or { Count: 0 }
            && IsPlainTableSource(cmd._from);

    /// <summary>Whether a source is a plain table/CTE-name source the raw descriptor can describe.</summary>
    private static bool IsPlainTableSource(FromExpression? from)
        => from is null
            || (from.SubQuery is null && from.ColumnShape is null && from.Pivot is null
                && from.XmlNodes is null && from.RawSqlSource is null && from.TemporarySource is null
                && from.TableFunction is null && from.TableExpressionOverride is null
                && from.LinqSource is null && from.DerivedFragment is null);

    /// <summary>
    /// Whether any source of a fresh command graph resolves at least one active global/builder query
    /// filter for the live context. The warm raw-candidate probe reads the live command (a descriptor is
    /// not materialized on that path), so this is the command-based twin of
    /// <see cref="HasApplicableFiltersInRawGraph(RawShape, IDataContext?)"/> and must keep the same
    /// fail-closed traversal.
    /// </summary>
    /// <param name="cmd">The fresh command to probe.</param>
    /// <param name="dataContext">The live context whose filters would be injected.</param>
    /// <returns><see langword="true"/> when the graph must not reuse a prepared plan.</returns>
    internal static bool HasApplicableFiltersInCommandGraph(QueryCommand cmd, IDataContext? dataContext)
    {
        var commandScope = cmd._filterScope;

        // Main source: mirrors InjectMainSourceFilters.
        if (cmd._from?.SourceBinding is { } mainBinding)
        {
            if (HasApplicableFilters(mainBinding.EntityType, commandScope, dataContext))
                return true;
        }
        else if (cmd._from?.ColumnShape is null)
        {
            var mainType = cmd._srcType
                ?? (cmd._exp?.Parameters is { Count: > 0 } parameters ? parameters[0].Type : null);
            if (HasApplicableFilters(MainFilterEntityType(mainType), commandScope, dataContext))
                return true;
        }

        // Joins: mirrors InjectJoinFilters.
        if (cmd._joins is { Length: > 0 } joins)
        {
            for (var i = 0; i < joins.Length; i++)
            {
                var join = joins[i];
                var joinFrom = join.From;

                if (joinFrom is null) return true;
                if (joinFrom.SubQuery is not null) continue;
                if (joinFrom.ColumnShape is not null && joinFrom.SourceBinding is null) continue;

                var joinScope = join.FilterScope is { } childScope ? childScope.Union(commandScope) : commandScope;

                if (joinFrom.SourceBinding is { } binding)
                {
                    if (HasApplicableFilters(binding.EntityType, joinScope, dataContext)) return true;
                    continue;
                }

                if (join.OriginalJoinCondition is not { Parameters: { Count: >= 2 } } joinCondition)
                    continue;

                var rightType = join.EntityType ?? joinFrom.SourceType ?? joinCondition.Parameters[1].Type;
                if (HasApplicableFilters(rightType, joinScope, dataContext)) return true;
            }
        }

        // Nested commands: a whole-graph reuse also adopts the nested union/CTE prepared state.
        if (cmd._union is { } union && HasApplicableFiltersInCommandGraph(union, dataContext)) return true;
        if (cmd._ctes is { Count: > 0 } ctes)
        {
            for (var i = 0; i < ctes.Count; i++)
            {
                if (HasApplicableFiltersInCommandGraph(ctes[i].Query, dataContext)) return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether any source of a captured raw (pre-preparation) graph resolves at least one active
    /// global/builder query filter for the live context. Global query filters (and, in particular, the
    /// context-dependent <c>FilterFunc</c> builder-function form) are injected only during preparation
    /// (<c>InjectMainSourceFilters</c>/<c>InjectJoinFilters</c>) and are absent from the value-free raw
    /// descriptor, so a fresh command whose raw graph has any applicable filter must not adopt a
    /// predicate prepared under a different live context (a permissive-to-restrictive transfer leaks
    /// rows; the reverse drops the filter). Such a graph is ineligible for raw pre-preparation reuse.
    /// </summary>
    /// <remarks>
    /// Metadata-only: it resolves filter metadata through <see cref="QueryFilterResolver.GetFilters"/>
    /// and <b>never</b> invokes a filter's builder function or predicate. It mirrors the injection
    /// traversal exactly — the main source (<c>InjectMainSourceFilters</c>), each join with its unioned
    /// child scope (<c>InjectJoinFilters</c>) and the nested union/CTE commands — and is fail-closed: a
    /// source whose effective entity type cannot be determined is reported as filter-bearing.
    /// </remarks>
    internal static bool HasApplicableFiltersInRawGraph(RawShape shape, IDataContext? dataContext)
    {
        var commandScope = shape.FilterScope ?? QueryFilterScope.None;

        // Main source: mirrors InjectMainSourceFilters — a bound raw source resolves its binding's
        // filters under the command scope, a projection-marker source (a typed/data-modifying CTE read)
        // resolves none, and a plain entity source resolves the (projection-adjusted) main entity type.
        if (shape.FromBinding is { } mainBinding)
        {
            if (HasApplicableFilters(mainBinding.EntityType, commandScope, dataContext))
                return true;
        }
        else if (shape.From?.ColumnShape is null)
        {
            // A fresh command carries no source type before preparation: the entity type is the main
            // expression's first parameter (mirrors PrepareCommand's srcType resolution).
            var mainType = shape.EntityType
                ?? (shape.Exp?.Parameters is { Count: > 0 } parameters ? parameters[0].Type : null);
            if (HasApplicableFilters(MainFilterEntityType(mainType), commandScope, dataContext))
                return true;
        }

        // Joins: mirrors InjectJoinFilters — the effective scope is the union of the join's own scope and
        // the command's, a projection-marker join resolves none, a bound join resolves its binding's
        // filters, and a join with an ON clause resolves the right entity type.
        if (shape.Joins is { Length: > 0 } joins)
        {
            for (var i = 0; i < joins.Length; i++)
            {
                var join = joins[i];
                var joinFrom = join.From;

                // A derived-table source is never part of an eligible raw graph; a null source cannot be
                // proven filter-free, so it is treated as filter-bearing (fail closed).
                if (joinFrom is null) return true;
                if (joinFrom.SubQuery is not null) continue;
                if (joinFrom.ColumnShape is not null && joinFrom.SourceBinding is null) continue;

                var joinScope = join.FilterScope is { } childScope ? childScope.Union(commandScope) : commandScope;

                if (joinFrom.SourceBinding is { } binding)
                {
                    if (HasApplicableFilters(binding.EntityType, joinScope, dataContext)) return true;
                    continue;
                }

                // A join without an ON clause (an inner CROSS/APPLY with no binding) injects nothing.
                if (join.OriginalJoinCondition is not { Parameters: { Count: >= 2 } } joinCondition)
                    continue;

                var rightType = join.EntityType ?? joinFrom.SourceType ?? joinCondition.Parameters[1].Type;
                if (HasApplicableFilters(rightType, joinScope, dataContext)) return true;
            }
        }

        // Nested commands: a whole-graph reuse also adopts the nested union/CTE prepared state, so their
        // own filters must be considered with each nested command's own effective scope.
        if (shape.Union is { } union && HasApplicableFiltersInRawGraph(union, dataContext)) return true;
        if (shape.Ctes is { Length: > 0 } ctes)
        {
            for (var i = 0; i < ctes.Length; i++)
            {
                if (HasApplicableFiltersInRawGraph(ctes[i].Body, dataContext)) return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The entity type whose filters the main source resolves: a joined command exposes the projection
    /// type as its lambda parameter while its physical main source is the projection's first item, so a
    /// filter lookup keyed off the projection type would miss that entity's filters (see
    /// <c>InjectMainSourceFilters</c>).
    /// </summary>
    private static Type? MainFilterEntityType(Type? srcType)
    {
        if (srcType is null) return null;
        var isProjectionSource = srcType.IsAssignableTo(typeof(IProjection)) && srcType.GetGenericArguments().Length > 0;
        return isProjectionSource ? srcType.GetGenericArguments()[0] : srcType;
    }

    /// <summary>
    /// Metadata-only applicability probe: whether the source resolves at least one active filter. An
    /// entity type that cannot be determined is reported as filter-bearing (fail closed): the absence of
    /// an applicable filter cannot be proven for it, so the raw reuse path must not be taken. A synthetic
    /// source shape (a raw <c>TableAlias</c>, a joined projection) is <b>not</b> undeterminable — it
    /// resolves no metadata by design and therefore stays eligible.
    /// </summary>
    private static bool HasApplicableFilters(Type? entityType, QueryFilterScope scope, IDataContext? dataContext)
        => entityType is null || QueryFilterResolver.GetFilters(entityType, scope, dataContext).Count != 0;

    /// <summary>
    /// Collects the receiver identity at every captured access the raw shape reads (a member access whose
    /// receiver is a constant, i.e. a compiler closure or a captured instance) and rejects a captured
    /// <see cref="QueryCommand"/>, which can change the rendered statement without changing this shape.
    /// The identities are compared by reference on every raw-candidate match; the captured members are
    /// read live at execution, so a value change inside the same closure rebinds into the same recipe.
    /// </summary>
    // The closure scan runs for every eligible raw shape, including plain component-free queries. A
    // thread-static reusable scanner keeps that path allocation-free: the scan object and its list are
    // created once per thread and reset per capture, and a closure array is built only when a closure is
    // actually found (null otherwise).
    [ThreadStatic]
    private static ClosureKeyScan? _tlsClosureScan;

    private static bool TryScanClosureKey(QueryCommand cmd, bool capture, out int hash, out object?[]? closures)
    {
        var scan = _tlsClosureScan ??= new ClosureKeyScan();
        scan.Reset();
        try
        {
            scan.ScanCommand(cmd);
            hash = scan.IdentitiesHash;
            closures = capture ? scan.Snapshot() : null;
            return !scan.HasCapturedCommand && !scan.HasUnsupportedConstant
                && !scan.HasUnpublishableValueList && !scan.HasUnkeyedSqlShape;
        }
        finally
        {
            scan.Reset();
        }
    }

    /// <summary>
    /// Records each captured member's receiver identity and flags a captured command. Repeated
    /// occurrences matter: A, B, A must not stage the expressions for A, B, B.
    /// </summary>
    private sealed class ClosureKeyScan : ExpressionVisitor
    {
        private enum ScanMember { Other, Condition, Projection, Group }

        private readonly List<object?> _closures = new();
        private ScanMember _member;
        internal bool HasCapturedCommand { get; private set; }
        internal bool HasUnsupportedConstant { get; private set; }
        internal bool HasUnkeyedSqlShape { get; private set; }

        /// <summary>
        /// Whether the scanned graph carries a collection shape that needs fresh preparation:
        /// a row-dependent lookup, a top-level filter list, or an unkeyed list in projection/grouping.
        /// </summary>
        internal bool HasUnpublishableValueList { get; private set; }

        /// <summary>
        /// Ordered hash of the receiver identities added so far, so hashing the raw fingerprint does
        /// not have to materialize the array.
        /// </summary>
        internal int IdentitiesHash { get; private set; }

        internal void Reset()
        {
            _closures.Clear();
            IdentitiesHash = 0;
            HasCapturedCommand = false;
            HasUnsupportedConstant = false;
            HasUnkeyedSqlShape = false;
            HasUnpublishableValueList = false;
            _member = ScanMember.Other;
        }

        internal object?[]? Snapshot() => _closures.Count == 0 ? null : _closures.ToArray();

        internal void Scan(Expression? expression)
        {
            if (HasCapturedCommand || HasUnkeyedSqlShape || expression is null) return;
            Visit(expression);
        }

        /// <summary>
        /// Scans every raw expression-bearing member of <paramref name="cmd"/>, in the order the raw
        /// descriptor captures them. Used by the descriptor capture and by the fingerprint, so both see
        /// the same closure identities.
        /// </summary>
        internal void ScanCommand(QueryCommand cmd)
        {
            _member = ScanMember.Projection;
            Scan(cmd._exp);
            _member = ScanMember.Condition;
            Scan(cmd._condition);
            _member = ScanMember.Group;
            Scan(cmd._groupExp);
            _member = ScanMember.Other;
            Scan(cmd._having);
            Scan(cmd._preWhere);
            Scan(cmd.PerParentPartition);
            Scan(cmd.LimitBy?.Expression);
            Scan(cmd.DistinctOn?.Expression);
            Scan(cmd._setKeySelector);
            Scan(cmd._setRightKeySelector);

            if (cmd._arrayJoins is { Length: > 0 } arrayJoins)
            {
                for (var i = 0; i < arrayJoins.Length; i++)
                    Scan(arrayJoins[i]);
            }

            if (cmd._sorting is { Length: > 0 } sorting)
            {
                for (var i = 0; i < sorting.Length; i++)
                    Scan(sorting[i].SortExpression);
            }

            if (cmd._joins is { Length: > 0 } joins)
            {
                for (var i = 0; i < joins.Length; i++)
                    Scan(joins[i].JoinCondition);
            }

            if (cmd._windows is { Count: > 0 } windows)
            {
                for (var i = 0; i < windows.Count; i++)
                {
                    var window = windows[i];
                    for (var p = 0; p < window.PartitionBy.Count; p++)
                        Scan(window.PartitionBy[p]);
                    for (var o = 0; o < window.OrderBy.Count; o++)
                        Scan(window.OrderBy[o].Expression);
                }
            }

            var components = cmd.ComponentsState;
            for (var i = 0; i < components.Count; i++)
            {
                if (components[i] is not IQueryComponentShape described) continue;
                var selectors = described.ShapeSelectors;
                for (var j = 0; j < selectors.Length; j++)
                    Scan(selectors[j]);
            }
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            // The raw descriptor only sees the expression's shape and closure identity.
            if (SqlShapeDependency.IsUnkeyed(node))
            {
                HasUnkeyedSqlShape = true;
                return node;
            }

            if (!HasUnpublishableValueList)
            {
                if (_member == ScanMember.Condition && InValues.IsAnyValueListSource(node))
                    HasUnpublishableValueList = true;
                else if ((_member == ScanMember.Projection || _member == ScanMember.Group)
                    && InValues.IsUnkeyedValueListSource(node))
                    HasUnpublishableValueList = true;
                else if (node.Method.Name == "get_Item")
                    CheckRowDependentLookup(node);
            }

            return base.VisitMethodCall(node);
        }

        protected override Expression VisitIndex(IndexExpression node)
        {
            CheckRowDependentLookup(node);
            return base.VisitIndex(node);
        }

        protected override Expression VisitBinary(BinaryExpression node)
        {
            if (node.NodeType == ExpressionType.ArrayIndex)
                CheckRowDependentLookup(node);
            return base.VisitBinary(node);
        }

        private void CheckRowDependentLookup(Expression node)
        {
            if (!HasUnpublishableValueList && DictionaryLookup.TryGetLookup(node, out _, out var key)
                && key.Has<ParameterExpression>())
                HasUnpublishableValueList = true;
        }

        protected override Expression VisitMember(MemberExpression node)
        {
            // A member whose value is a command is a captured subquery: its own plan can change while
            // this shape stays identical, so the graph stays ineligible.
            if (typeof(QueryCommand).IsAssignableFrom(node.Type))
            {
                HasCapturedCommand = true;
                return node;
            }

            if (node.Expression is ConstantExpression receiver)
            {
                Add(receiver.Value);
                return node;
            }

            return base.VisitMember(node);
        }

        protected override Expression VisitConstant(ConstantExpression node)
        {
            // An executable raw snapshot would own this literal object. The normalized key can
            // snapshot known arrays and compare other payloads under weak ownership.
            HasUnsupportedConstant |= !IsImmutableSqlConstant(node.Value);
            return node;
        }

        protected override Expression VisitExtension(Expression node)
        {
            HasUnsupportedConstant = true;
            return node;
        }

        private void Add(object? value)
        {
            var token = PlanObjectIdentity.For(value);
            _closures.Add(token);
            IdentitiesHash = HashCode.Combine(IdentitiesHash, token is null ? 0 : RuntimeHelpers.GetHashCode(token));
        }
    }

    /// <summary>
    /// Computes the raw-candidate fingerprint of a fresh command graph without materializing the
    /// descriptor: every dimension the descriptor compares is folded into one structural hash —
    /// including the nested union/CTE bodies and the captured closure identities — so a warm hit can
    /// probe the raw index directly instead of building (and throwing away) a descriptor object graph.
    /// </summary>
    /// <param name="cmd">The fresh command to describe.</param>
    /// <returns>The fingerprint, or <see langword="null"/> when the graph is not describable.</returns>
    /// <remarks>
    /// The eligibility rules are exactly those of <see cref="CaptureRawShape(QueryCommand)"/>; a graph
    /// that capture would reject must never probe a candidate, because the dimensions that make it
    /// ineligible (a captured command, a derived source, an injected filter) are not all part of the
    /// normalized plan key, so the post-apply key check alone cannot reject them.
    /// <para>
    /// The fingerprint identifies a bucket, not a verified candidate. The descriptor comparison
    /// establishes equivalence before any prepared state is adopted.
    /// </para>
    /// </remarks>
    internal static int? ComputeRawFingerprint(QueryCommand cmd)
    {
        // The comparers are created once for the whole graph: each comparer owns a thread-static hashing
        // visitor, so resolving them per nested node would allocate a fresh comparer/visitor pair for
        // every CTE/union body. They resolve referenced queries through the graph they were built for,
        // and an eligible raw graph carries none (the eligibility check rejects such a command at every
        // depth), so the root instance describes the whole graph.
        var comparers = new RawFingerprintComparers(cmd);
        return ComputeRawFingerprint(cmd, 0, ref comparers);
    }

    /// <summary>
    /// The plan comparers one raw fingerprint needs, resolved once for the whole graph. Passed by
    /// <c>ref</c> so the nested recursion reuses the same instances (and their thread-static visitors).
    /// </summary>
    private readonly ref struct RawFingerprintComparers
    {
        internal readonly ExpressionPlanEqualityComparer Expression;
        internal readonly JoinExpressionPlanEqualityComparer Join;
        internal readonly FromExpressionPlanEqualityComparer From;

        internal RawFingerprintComparers(QueryCommand cmd)
        {
            Expression = cmd.GetExpressionPlanEqualityComparer();
            Join = cmd.GetJoinExpressionPlanEqualityComparer();
            From = cmd.GetFromExpressionPlanEqualityComparer();
        }
    }

    private static int? ComputeRawFingerprint(QueryCommand cmd, int depth, ref RawFingerprintComparers comparers, int? capturedClosureHash = null)
    {
        // Deep/cyclic graphs and any already-mutated command are ineligible.
        if (depth > 8 || cmd._isPrepared) return null;
        if (cmd._customData is not null) return null;
        if (depth == 0 && IsTrivialEntitySelect(cmd)) return null;
        if (cmd._referencedQueries is { Count: > 0 } || cmd._outerRefs is { Count: > 0 }) return null;
        if (cmd.HasDataModifyingCte || cmd.HasTemporarySource()) return null;
        if (!IsPlainTableSource(cmd._from)) return null;

        var components = cmd.ComponentsState;
        for (var i = 0; i < components.Count; i++)
        {
            if (components[i] is not IQueryComponentShape) return null;
        }

        if (cmd._joins is { Length: > 0 } joins)
        {
            for (var i = 0; i < joins.Length; i++)
            {
                if (!IsPlainTableSource(joins[i].From)) return null;
            }
        }

        // The nested bodies are hashed on the fly (no intermediate descriptor), so an ineligible body
        // rejects the whole graph before any candidate is probed or published.
        var cteFingerprints = cmd._ctes is { Count: > 0 } ? new int[cmd._ctes.Count] : null;
        if (cmd._ctes is { Count: > 0 } declarations)
        {
            for (var i = 0; i < declarations.Count; i++)
            {
                var cte = declarations[i];
                if (cte.Mutation is not null || cte.RecursiveReference is not null || cte.Query._ctes is { Count: > 0 }) return null;

                var body = ComputeRawFingerprint(cte.Query, depth + 1, ref comparers);
                if (body is null) return null;
                cteFingerprints![i] = body.GetValueOrDefault();
            }
        }

        int? unionFingerprint = null;
        if (cmd._union is not null)
        {
            unionFingerprint = ComputeRawFingerprint(cmd._union, depth + 1, ref comparers);
            if (unionFingerprint is null) return null;
        }

        // Closure identities partition the bucket the same way the descriptor does, and a captured
        // command makes the graph ineligible. The scan is allocation-free (thread-static scanner).
        var closureHash = capturedClosureHash.GetValueOrDefault();
        if (!capturedClosureHash.HasValue && !TryScanClosureKey(cmd, capture: false, out closureHash, out _))
            return null;

        var exp = comparers.Expression;
        XxHash32 hash = new();
        unchecked
        {
            hash.Add(cmd._srcType);
            hash.Add(cmd.ResultType);
            hash.Add(cmd.ProjectionType);
            hash.Add(cmd.IdentitySlotAliases);
            hash.Add(cmd.SingleRow);
            hash.Add(cmd.IsDistinct);
            hash.Add(cmd.GroupByWithTotals);
            hash.Add(cmd.Final);
            hash.Add(cmd.DocumentMode);
            hash.Add(cmd.IgnoreColumns);
            hash.Add(cmd.PerParentPaging);
            hash.Add(cmd.PerParentPagingEmbedded);
            hash.Add(cmd.DefaultOnEmpty);
            hash.Add(cmd.SingleScalar);
            hash.Add(cmd.HasPerParentEagerTopN);
            hash.Add(cmd.BindArrayJoinElement);
            hash.Add((int)cmd.GroupingType);
            hash.Add((int)cmd.ArrayJoinKind);
            hash.Add(cmd.QuoteIdentifiers.HasValue);
            hash.Add(cmd.QuoteIdentifiers.GetValueOrDefault());
            hash.Add(cmd.KeywordCase.HasValue);
            hash.Add((int)cmd.KeywordCase.GetValueOrDefault());
            hash.Add(cmd.CommandTimeout ?? int.MinValue);
            hash.Add(cmd.EagerLoadMode.HasValue);
            hash.Add((int)cmd.EagerLoadMode.GetValueOrDefault());
            // Effective (override ?? context) forms of the settings preparation resolves: an apply
            // overwrites the resolved values, so two contexts with different defaults must not share.
            hash.Add(cmd.QuoteIdentifiers ?? cmd._dataContext?.QuoteIdentifiers ?? false);
            hash.Add(PlanObjectIdentity.ForNamingConvention(cmd.NamingConvention ?? cmd._dataContext?.NamingConvention));
            hash.Add((int)(cmd.KeywordCase ?? cmd._dataContext?.KeywordCase ?? default));
            hash.Add(cmd.CommandTimeout is int effectiveTimeout && effectiveTimeout > 0
                ? effectiveTimeout
                : cmd._dataContext?.CommandTimeout is int contextTimeout && contextTimeout > 0 ? contextTimeout : int.MinValue);
            hash.Add(cmd._dataContext is null);
            hash.Add((int)(cmd._dataContext?.EagerLoadMode ?? default));
            hash.Add(PlanObjectIdentity.For(cmd.NamingConvention));
            cmd.EagerLoadShape.AddTo(ref hash);
            cmd.CollectionSlotShape.AddTo(ref hash);
            hash.Add(cmd.Tag);
            foreach (var hint in cmd._hints ?? []) hash.Add(hint);
            foreach (var hint in cmd.TableHints ?? []) hash.Add(hint);
            foreach (var hint in cmd.IndexHints ?? []) hash.Add(hint);
            foreach (var hint in cmd.TablesInScopeHints ?? []) hash.Add(hint);
            hash.Add((int)cmd.IndexHintKind);

            hash.Add(cmd._filterScope);
            hash.Add(cmd.Paging.Limit);
            hash.Add(cmd.Paging.Offset);
            hash.Add(cmd.Paging.HasWithTies);
            if (cmd.GroupingSets is { Count: > 0 } groupingSets)
            {
                hash.Add(groupingSets.Count);
                for (var i = 0; i < groupingSets.Count; i++)
                {
                    var set = groupingSets[i];
                    hash.Add(set.Length);
                    for (var j = 0; j < set.Length; j++) hash.Add(set[j]);
                }
            }

            if (cmd.Settings is { Count: > 0 } settings)
            {
                hash.Add(settings.Count);
                for (var i = 0; i < settings.Count; i++)
                {
                    hash.Add(settings[i].Key);
                    hash.Add(settings[i].Value);
                }
            }

            hash.Add(cmd.SampleRatio.HasValue);
            hash.Add(cmd.SampleRatio.GetValueOrDefault());
            hash.Add(cmd.SampleOffset);
            hash.Add(cmd.ForJsonClause?.GetHashCode() ?? 0);
            hash.Add(cmd.ForXmlClause?.GetHashCode() ?? 0);
            hash.Add(cmd.TableSample?.GetHashCode() ?? 0);
            hash.Add(cmd.Temporal?.GetHashCode() ?? 0);
            hash.Add(cmd.RowLock?.GetHashCode() ?? 0);
            hash.Add(cmd.SourceLockClause?.GetHashCode() ?? 0);
            hash.Add(cmd.LimitBy?.GetHashCode() ?? 0);
            hash.Add(cmd.DistinctOn?.GetHashCode() ?? 0);

            AddLambda(ref hash, cmd._exp, exp);
            AddLambda(ref hash, cmd._condition, exp);
            AddLambda(ref hash, cmd._groupExp, exp);
            AddLambda(ref hash, cmd._having, exp);
            AddLambda(ref hash, cmd._preWhere, exp);
            AddLambda(ref hash, cmd.PerParentPartition, exp);
            if (cmd._arrayJoins is { Length: > 0 } arrayJoins)
            {
                hash.Add(arrayJoins.Length);
                for (var i = 0; i < arrayJoins.Length; i++)
                    AddLambda(ref hash, arrayJoins[i], exp);
            }

            if (cmd._sorting is { Length: > 0 } sorting)
            {
                // The RAW sort key is hashed, not Sorting.PreparedExpression: a fresh command's keys are
                // unprepared, so the comparer would see a null prepared expression for every key and two
                // different ORDER BY members would share a fingerprint bucket.
                hash.Add(sorting.Length);
                for (var i = 0; i < sorting.Length; i++)
                {
                    var sortKey = sorting[i];
                    hash.Add((int)sortKey.Direction);
                    hash.Add((int)sortKey.NullsPosition);
                    hash.Add(sortKey.ColumnIndex ?? int.MinValue);
                    AddLambda(ref hash, sortKey.SortExpression, exp);
                }
            }

            if (cmd._joins is { Length: > 0 } joinList)
            {
                var joinComparer = comparers.Join;
                hash.Add(joinList.Length);
                for (var i = 0; i < joinList.Length; i++)
                    hash.Add(joinComparer.GetHashCode(joinList[i]));
            }

            hash.Add(comparers.From.GetHashCode(cmd._from));
            hash.Add(cmd._from?.Table);
            hash.Add(cmd._from?.SourceBinding is null ? 0 : RuntimeHelpers.GetHashCode(cmd._from.SourceBinding));

            if (cmd._windows is { Count: > 0 } windows)
            {
                hash.Add(windows.Count);
                for (var i = 0; i < windows.Count; i++)
                {
                    var window = windows[i];
                    hash.Add(window.Name);
                    hash.Add(window.PartitionBy.Count);
                    for (var p = 0; p < window.PartitionBy.Count; p++)
                        AddLambda(ref hash, window.PartitionBy[p], exp);
                    hash.Add(window.OrderBy.Count);
                    for (var o = 0; o < window.OrderBy.Count; o++)
                    {
                        hash.Add((int)window.OrderBy[o].Direction);
                        AddLambda(ref hash, window.OrderBy[o].Expression, exp);
                    }

                    var frame = window.Frame;
                    hash.Add(frame is null);
                    if (frame is not null)
                    {
                        hash.Add((int)frame.Type);
                        hash.Add((int)frame.Start.Kind);
                        hash.Add(frame.Start.Offset);
                        hash.Add((int)frame.End.Kind);
                        hash.Add(frame.End.Offset);
                        hash.Add(frame.Exclusion.HasValue);
                        hash.Add((int)frame.Exclusion.GetValueOrDefault());
                    }
                }
            }

            hash.Add((int)cmd._unionType);
            AddLambda(ref hash, cmd._setKeySelector, exp);
            AddLambda(ref hash, cmd._setRightKeySelector, exp);
            if (cmd._ctes is { Count: > 0 } cteDeclarations)
            {
                hash.Add(cteDeclarations.Count);
                for (var i = 0; i < cteDeclarations.Count; i++)
                {
                    var declaration = cteDeclarations[i];
                    hash.Add(declaration.Name);
                    hash.Add(declaration.Recursive);
                    hash.Add(declaration.MaxRecursion ?? int.MinValue);
                    hash.Add(declaration.TypedProjection);
                    hash.Add(cteFingerprints![i]);
                }
            }

            if (unionFingerprint is int unionFingerprintValue)
                hash.Add(unionFingerprintValue);

            if (!components.IsEmpty)
            {
                hash.Add(components.Count);
                for (var i = 0; i < components.Count; i++)
                {
                    var component = components[i];
                    hash.Add(component.Slot);
                    hash.Add((int)component.Contribution);
                    if (component is IQueryComponentShape described)
                    {
                        hash.Add(described.ShapeState?.GetHashCode() ?? 0);
                        var selectors = described.ShapeSelectors;
                        for (var j = 0; j < selectors.Length; j++)
                            hash.Add(exp.GetHashCode(selectors[j]));
                    }
                }
            }

            // Closure identity partitions the bucket, so a graph captured from one closure instance is
            // never matched against (or published over) another instance's recipe.
            hash.Add(closureHash);

            return hash.ToHashCode();
        }
    }

    private static void AddLambda(ref XxHash32 hash, Expression? expression, ExpressionPlanEqualityComparer exp)
    {
        if (expression is not null)
            hash.Add(exp.GetHashCode(expression));
    }

    /// <summary>
    /// Applies the prepared state of the stored cache-side <paramref name="clone"/> into this fresh
    /// command. Only derived/prepared members are written; the fresh command's own raw graph is left
    /// intact except for the transformed edges the preparation pipeline rewrites (<c>from</c>,
    /// <c>joins</c>, <c>ctes</c>, <c>union</c>) and the sort keys, whose prepared form preparation fills
    /// in place; the caller restores all of them on discard.
    /// </summary>
    internal void ApplyPreparationFrom(QueryCommand clone, RawShape? shape = null)
    {
        // Adopt the stored cache-side state through the same copy path the cache clone itself uses, so
        // the staged command is exactly what a normalized lookup compares against. The raw graph is
        // verified separately by the descriptor, which is what makes adopting these members sound.
        var components = _components;
        var componentsView = _componentsView;
        var currentUnion = _union;
        var currentCtes = _ctes;
        var currentWindows = _windows;
        var currentNaming = NamingConvention;
        clone.CopyTo(this, copyAll: true);
        // Shape verification covers the component contract; BuildQuery must run on the caller's
        // own component when a parameter refresh needs to render.
        _components = components;
        _componentsView = componentsView;
        if (shape is not null)
            CopyClauseCollections();
        if (shape?.UseCurrentNaming == true)
        {
            NamingConvention = currentNaming;
            ResolvedNamingConvention = currentNaming ?? _dataContext?.NamingConvention;
        }
        if (shape?.UseCurrentWindows == true)
            _windows = currentWindows;
        if (shape?.UnionToStage is { } unionShape)
            _union = StageNestedPreparation(currentUnion!, clone._union!, unionShape);
        else if (shape is not null)
            _union = _union?.CloneForCache();
        if (shape is not null && _ctes is { Count: > 0 } ctes)
        {
            // Even a body with no replay flags is a mutable command exposed on the staged query.
            // It must not be the recipe's body or one already adopted by another caller.
            var staged = new CteDefinition[ctes.Count];
            for (var i = 0; i < ctes.Count; i++)
            {
                var definition = ctes[i];
                if (!shape.HasCtesToStage || shape.FindCteToStage(definition.Name) is not { } body)
                {
                    staged[i] = definition.WithQuery(definition.Query.CloneForCache());
                    continue;
                }

                // Keep the recipe's hoisted order. Pair the caller's declaration by name rather
                // than assuming that its position is unchanged by preparation.
                var current = currentCtes!.First(cte => cte.Name == definition.Name);
                staged[i] = definition.WithQuery(StageNestedPreparation(current.Query, definition.Query, body));
            }
            _ctes = staged;
        }
        CopyPreparedColumns();
        if (shape?.UseCurrentScalarProjection == true)
            _selectList![0].Expression = _exp;

        // Members CopyTo never carries: the clone's joins come from its Definition, so they must be
        // copied explicitly so later edits to this command cannot change the stored key.
        _joins = CloneForCache(clone._joins);
        // Preparation fills Sorting.PreparedExpression in place, and that field is what the plan key
        // compares (SortingExpressionPlanEqualityComparer). A fresh command's sort keys are still raw
        // (null PreparedExpression), so leaving them in place would make every staged key of a sorted
        // query differ from the stored one and reject the candidate on every call. The stored array is
        // the same shape the raw description already proved, so copying it is what makes the staged
        // command comparable; the caller's own raw array is restored by DiscardStagedPreparation.
        var useCurrentSorting = shape?.UseCurrentSorting == true;
        _sorting = CloneJoinArray(useCurrentSorting ? _sorting : clone._sorting);
        if (useCurrentSorting && _sorting is { } sorting)
        {
            for (var i = 0; i < sorting.Length; i++)
                sorting[i].PreparedExpression = sorting[i].SortExpression;
        }
        var applied = Prepared;
        applied.WhereBasePlanHash = clone.Prep?.WhereBasePlanHash ?? 0;
        applied.PreparedArrayJoin = clone.Prep?.PreparedArrayJoin;
        if (shape?.UseCurrentWhere == true)
            applied.PreparedCondition = RawWhereForReplay(_condition);
        if (shape?.RebindGrouping == true)
            RebindRawGrouping();
    }

    private static QueryCommand StageNestedPreparation(QueryCommand current, QueryCommand recipe, RawShape shape)
    {
        // Keep both the incoming command and the recipe unchanged so rollback can restore the
        // original input and prepare it normally.
        var staged = current.Clone();
        staged.ApplyPreparationFrom(recipe, shape);
        return staged;
    }

    /// <summary>The transformed raw edges an apply overwrites, so a rejected fast path can be undone.</summary>
    internal readonly record struct RawGraphSnapshot(FromExpression? From, JoinExpression[]? Joins, IReadOnlyList<CteDefinition>? Ctes, QueryCommand? Union, Sorting[]? Sorting);

    internal RawGraphSnapshot CaptureRawGraph() => new(_from, _joins, _ctes, _union, _sorting);

    /// <summary>
    /// Discards a staged apply: every prepared member is cleared and the fresh command's own raw
    /// edges are restored, so ordinary preparation of the untouched input can run.
    /// </summary>
    internal void DiscardStagedPreparation(in RawGraphSnapshot raw)
    {
        ResetPreparation();
        _from = raw.From;
        _joins = raw.Joins;
        _ctes = raw.Ctes;
        _union = raw.Union;
        _sorting = raw.Sorting;
    }
}
