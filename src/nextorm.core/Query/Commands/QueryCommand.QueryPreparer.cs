using Microsoft.Extensions.Logging;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Linq.Expressions;
using System.Reflection;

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
        var leftBody = left.Parameters.Count > 0 && !ReferenceEquals(left.Parameters[0], param)
            ? new ParameterReplacer(left.Parameters[0], param).Visit(left.Body)
            : left.Body;
        var rightBody = right.Parameters.Count > 0 && !ReferenceEquals(right.Parameters[0], param)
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
    /// operations). <see cref="PrepareCommand(CancellationToken)"/> is the
    /// only public entry point; everything here is an implementation detail of the command.
    /// </summary>
    /// <remarks>
    /// Nested on purpose. The pipeline reads and writes the command's private preparation state
    /// (<see cref="PreparedCondition"/>, <see cref="InValuesShapeHash"/>, ...)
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

            // SQL layout depends on collection shape even for execution-local plans.
            cmd.ShapeScanned = !dontCalculateHash;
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

            using var program = new QueryAnalysis.Builder();
            var writer = program.Writer;
            var navigation = NavigationExpansion.Begin(cmd, srcType);
            writer.Navigation = navigation;
            writer.BeginLowering(cmd, cancellationToken);
            FromExpression? from = cmd._from ?? cmd._dataContext.GetFrom(srcType, cmd);
            PrepareFrom(from, dontCalculateHash, cancellationToken, cmd);
            from = AttachPrimarySourceLock(cmd, from);
            PrepareJoin(cmd, dontCalculateHash, cancellationToken);
            writer.TrackOuterSlices(cmd.OuterReferences);
            writer.TraversalClause = "sources";
            var complete = PreparedShape.WriteSources(writer, from, cmd._joins, depth: 0);
            if (cmd.Prep is { } prepState)
            {
                prepState.AppliedChildSegmentRoots = null;
                prepState.AppliedChildSegmentCounts = null;
                prepState.AppliedChildSegmentInstances = null;
            }
            writer.TraversalClause = "select";
            var selectList = PrepareColumns(cmd, dontCalculateHash, srcType, cancellationToken, writer, out var projection) ?? [];
            if (!projection)
                complete &= PreparedShape.WriteSelectList(writer, selectList);
            else
            {
                var outer = cmd._exp!.Body is NewExpression or MemberInitExpression || cmd.JsonShape is not null
                    ? cmd._exp.Parameters[0] : null;
                ReportProjectionWrapperVisits(writer, cmd, selectList);
                complete &= PreparedShape.LowerColumns(writer, selectList, outer, projection: true);
                ReportProjectionParameterVisits(writer, cmd, selectList);
            }
            var baseCondition = InjectMainSourceFilters(cmd, srcType);
            if (cmd.EffectiveSourcePredicate is not null && baseCondition is not null)
                baseCondition = CombinePredicates(baseCondition, cmd.EffectiveSourcePredicate);
            else if (cmd.EffectiveSourcePredicate is not null)
                baseCondition = cmd.EffectiveSourcePredicate;
            writer.InKeyedPredicateScope = true;
            writer.TraversalClause = "where";
            complete &= PrepareWhere(writer, cmd, baseCondition, dontCalculateHash);
            writer.TraversalClause = "prewhere";
            complete &= PreparePreWhere(writer, cmd, dontCalculateHash);
            writer.InKeyedPredicateScope = false;
            writer.TraversalClause = "arrayjoin";
            complete &= PrepareArrayJoin(cmd, writer);

            var groupingList = PrepareGrouping(cmd, cancellationToken) ?? [];
            writer.TraversalClause = "group";
            ReportGroupingWrapperVisits(writer, cmd);
            complete &= navigation is not null && cmd._groupExp is { Parameters.Count: > 0 } group
                ? PreparedShape.LowerColumns(writer, groupingList, group.Parameters[0], projection: false)
                : PreparedShape.WriteSelectList(writer, groupingList);
            ReportGroupingParameterVisits(writer, cmd);
            writer.TraversalClause = "having";
            if (cmd._having is { } having)
            {
                complete &= writer.WritePreparedRoot(having, out var normalized);
                cmd.PreparedHaving = normalized;
            }
            else
                writer.AddNull();
            var limitByColumns = PrepareLimitBy(cmd, cancellationToken);
            var distinctOnColumns = PrepareDistinctOn(cmd, cancellationToken);
            var perParentPartitionColumns = PreparePerParentPartition(cmd, cancellationToken);
            complete &= PrepareSorting(cmd, selectList, writer, cancellationToken);
            // Implicit sources are discovered by the same walk as the scalar instructions.
            // Only their generated ON clauses remain to be prepared; user joins are complete.
            if (navigation is { HasNavigation: true })
            {
                var first = cmd._joins?.Length ?? 0;
                var added = navigation.JoinExpressions;
                for (var i = 0; i < added.Length; i++)
                {
                    PrepareFrom(added[i].From, dontCalculateHash, cancellationToken, cmd);
                    InjectJoinFilters(cmd, added[i], first + i + 1);
                }
                cmd._joins = first == 0 ? added : [.. cmd._joins!, .. added];
            }
            NavigationExpansion.ApplyProviderOuterJoinNullSettings(cmd);

            cmd._union?.PrepareCommand(dontCalculateHash, cancellationToken);
            if (cmd._union is { } union)
                TransferNestedFilterSkips(union, cmd);
            var (setKeyColumns, setRightKeyColumns) = PrepareSetKeyColumns(cmd, selectList, cancellationToken);
            PrepareCtes(cmd, dontCalculateHash, cancellationToken);

            // The unkeyed tuple/SQL plan flags are recorded during the emission above (and in
            // QueryAnalysis' options/CTE emission) and materialised from the finished analysis
            // below; there is no separate graph scan on the fresh-preparation path.

            cmd._selectList = selectList;
            var preparedColumns = cmd.Prepared;
            preparedColumns.GroupingList = groupingList;
            preparedColumns.LimitByColumns = limitByColumns ?? [];
            preparedColumns.DistinctOnColumns = distinctOnColumns ?? [];
            preparedColumns.SetKeyColumns = setKeyColumns ?? [];
            preparedColumns.SetRightKeyColumns = setRightKeyColumns ?? [];
            preparedColumns.PerParentPartitionColumns = perParentPartitionColumns ?? [];
            cmd._srcType = srcType;
            cmd._from = from;
            // Cache policy only controls lookup and publication. Local compilation needs the
            // same operation stream and capture slots as a shared plan.
            var analysis = preparedColumns.Analysis = new QueryAnalysis(cmd, writer, complete);
            cmd.HasUnkeyedTupleInValues = analysis.HasUnkeyedTupleInValues;
            cmd.HasUnkeyedSqlShape = analysis.HasUnkeyedSqlShape;
            cmd._isPrepared = true;
            cmd.HasEverPrepared = true;
            InlineReferencedSelfProjectionOuterReferences(cmd, selectList);
            QueryIrDiagnostics.OnIrReady(cmd, analysis);


        }

        /// <summary>
        /// Re-evaluates the captured-collection shape (value lists and dictionary lookups) of an
        /// already-prepared command. An implicit-cache command can be reused with a collection that was
        /// grown or reassigned between executions, so the plan key must follow the current shape or a
        /// stale (wrong parameter count) plan would be reused. When the command was first prepared
        /// without hashing, the shape is folded in here for the first time. The value sites recorded
        /// at fused lowering are re-evaluated in recording order, without walking the expression tree
        /// again; commands without recorded sites (clones, rebuilt analyses) keep the tree scan.
        /// </summary>
        internal static void RefreshInValuesShape(QueryCommand cmd)
        {
            HashSet<QueryCommand>? visited = null;
            RefreshInValuesShape(cmd, ref visited);
        }

        private static void RefreshInValuesShape(QueryCommand cmd, ref HashSet<QueryCommand>? visited)
        {
            if (cmd.Prep?.Analysis?.Children is { Length: > 0 } children)
            {
                for (var i = 0; i < children.Length; i++)
                    RefreshDependency(children[i].Command, cmd, ref visited);
            }

            RefreshFromDependencies(cmd.From, cmd, ref visited);
            if (cmd.Joins is { } joins)
            {
                for (var i = 0; i < joins.Length; i++)
                    RefreshFromDependencies(joins[i].From, cmd, ref visited);
            }

            if (cmd.UnionQuery is { } union)
                RefreshDependency(union, cmd, ref visited);
            if (cmd.Ctes is { } ctes)
            {
                for (var i = 0; i < ctes.Count; i++)
                {
                    RefreshDependency(ctes[i].Query, cmd, ref visited);
                    RefreshDependency(ctes[i].Mutation?.Source, cmd, ref visited);
                }
            }

            if (cmd.Prep?.ReferencedQueries is { } references)
            {
                for (var i = 0; i < references.Count; i++)
                    RefreshDependency(references[i], cmd, ref visited);
            }

            RefreshOwnInValuesShape(cmd);
        }

        private static void RefreshDependency(QueryCommand? child, QueryCommand parent, ref HashSet<QueryCommand>? visited)
        {
            if (child is null || !child.IsPrepared || ReferenceEquals(child, parent))
                return;

            visited ??= new HashSet<QueryCommand>(ReferenceEqualityComparer.Instance) { parent };
            if (!visited.Add(child))
                return;

            RefreshInValuesShape(child, ref visited);
        }

        private static void RefreshFromDependencies(FromExpression? from, QueryCommand parent, ref HashSet<QueryCommand>? visited)
        {
            while (from is not null)
            {
                RefreshDependency(from.SubQuery, parent, ref visited);
                RefreshDependency(from.ColumnShape, parent, ref visited);
                RefreshDependency(from.TemporarySource?.Source, parent, ref visited);
                if (from.LinqSource is { } linq)
                {
                    RefreshDependency(linq.OuterCommand, parent, ref visited);
                    RefreshDependency(linq.InnerCommand, parent, ref visited);
                }

                from = from.Pivot?.Inner;
            }
        }

        /// <summary>
        /// Restores the prepared IR of nested commands that were invalidated (for example by
        /// <see cref="QueryCommand.ResetPreparation"/>) before a parent <c>Rebuild</c> folds
        /// their stream in. A nested command with its own context is re-prepared from its authored
        /// structure; a detached one stays on the existing raw path.
        /// </summary>
        internal static void EnsureDependenciesPrepared(QueryCommand command)
        {
            HashSet<QueryCommand>? visited = null;
            EnsureDependenciesPrepared(command, ref visited);
        }

        private static void EnsureDependenciesPrepared(QueryCommand cmd, ref HashSet<QueryCommand>? visited)
        {
            if (cmd.Prep?.Analysis?.Children is { Length: > 0 } children)
            {
                for (var i = 0; i < children.Length; i++)
                    PrepareDependency(children[i].Command, cmd, ref visited);
            }

            EnsureFromDependencies(cmd.From, cmd, ref visited);
            if (cmd.Joins is { } joins)
            {
                for (var i = 0; i < joins.Length; i++)
                    EnsureFromDependencies(joins[i].From, cmd, ref visited);
            }

            if (cmd.UnionQuery is { } union)
                PrepareDependency(union, cmd, ref visited);
            if (cmd.Ctes is { } ctes)
            {
                for (var i = 0; i < ctes.Count; i++)
                {
                    PrepareDependency(ctes[i].Query, cmd, ref visited);
                    PrepareDependency(ctes[i].Mutation?.Source, cmd, ref visited);
                }
            }

            if (cmd.Prep?.ReferencedQueries is { } references)
            {
                for (var i = 0; i < references.Count; i++)
                    PrepareDependency(references[i], cmd, ref visited);
            }
        }

        private static void PrepareDependency(QueryCommand? child, QueryCommand parent, ref HashSet<QueryCommand>? visited)
        {
            if (child is null || ReferenceEquals(child, parent))
                return;

            visited ??= new HashSet<QueryCommand>(ReferenceEqualityComparer.Instance) { parent };
            if (!visited.Add(child))
                return;

            if (!child.IsPrepared)
            {
                if (child.DataContext is not null)
                    child.PrepareCommand(false, CancellationToken.None);
                return;
            }

            EnsureDependenciesPrepared(child, ref visited);
        }

        private static void EnsureFromDependencies(FromExpression? from, QueryCommand parent, ref HashSet<QueryCommand>? visited)
        {
            while (from is not null)
            {
                PrepareDependency(from.SubQuery, parent, ref visited);
                PrepareDependency(from.ColumnShape, parent, ref visited);
                if (from.TemporarySource is { } temporary && !temporary.Source.HasDeferredBulkCte)
                    PrepareDependency(temporary.Source, parent, ref visited);
                if (from.LinqSource is { } linq)
                {
                    PrepareDependency(linq.OuterCommand, parent, ref visited);
                    PrepareDependency(linq.InnerCommand, parent, ref visited);
                }

                from = from.Pivot?.Inner;
            }
        }

        private static void RefreshOwnInValuesShape(QueryCommand cmd)
        {
            if (cmd.PreparedCondition is null && cmd.PreparedPreWhere is null)
                return;

            var prepared = cmd.Prep;

            if (!cmd.ShapeScanned)
            {
                // The command was first prepared without hashing (storeInCache:false) and is now reused
                // through the cache, so its shape was never folded in. Do it now, once, before the normal
                // refresh path: otherwise a captured-collection lookup inside the condition would not be
                // in LookupPartitions and would be refused as sitting outside the condition.
                //
                // A provider without a row-value constructor must reject a tuple value list here as well,
                // before any shape is evaluated (same pinned message as the prepare-time preflight), so
                // the rejection phase runs for BOTH clauses before either clause is evaluated and no
                // captured getter of either clause runs before the pinned rejection.
                EnsureTupleSupported(cmd, prepared is { HasWhereValueSites: true }, prepared?.WhereValueSites, cmd.PreparedCondition);
                EnsureTupleSupported(cmd, prepared is { HasPreWhereValueSites: true }, prepared?.PreWhereValueSites, cmd.PreparedPreWhere);
                cmd.LookupPartitions = null;
                Dictionary<Expression, InValuesPartition>? initial = null;
                var stable = true;

                if (cmd.PreparedCondition is not null)
                {
                    if (prepared is { HasWhereValueSites: true })
                    {
                        var result = EvaluateRecordedSites(cmd, prepared, prepared.WhereValueSites, ref prepared.WhereValueRuntime);
                        cmd.InValuesShapeHash = result?.ShapeHash ?? 0;
                        cmd.Prepared.WhereValueListShape = result?.Shape;
                        cmd.HasTopLevelInValues = result?.Shape is not null;
                        if (result is not null)
                            stable &= result.AllValuesStable;
                        initial = result?.Partitions;
                        MergeLookupPartitions(cmd, result?.LookupPartitions);
                    }
                    else
                    {
                        cmd.InValuesShapeHash = InValues.ComputeShapeHash(cmd.PreparedCondition, cmd, out var wherePartitions, out cmd.Prepared.WhereValueListShape, out var whereStable);
                        cmd.HasTopLevelInValues = cmd.Prepared.WhereValueListShape is not null;
                        stable &= whereStable;
                        initial = wherePartitions;
                    }
                }

                if (cmd.PreparedPreWhere is not null)
                {
                    Dictionary<Expression, InValuesPartition>? preWherePartitions;
                    if (prepared is { HasPreWhereValueSites: true })
                    {
                        var result = EvaluateRecordedSites(cmd, prepared, prepared.PreWhereValueSites, ref prepared.PreWhereValueRuntime);
                        cmd.PreWhereShapeHash = result?.ShapeHash ?? 0;
                        cmd.Prepared.PreWhereValueListShape = result?.Shape;
                        cmd.HasPreWhereInValues = result?.Shape is not null;
                        if (result is not null)
                            stable &= result.AllValuesStable;
                        preWherePartitions = result?.Partitions;
                        MergeLookupPartitions(cmd, result?.LookupPartitions);
                    }
                    else
                    {
                        cmd.PreWhereShapeHash = InValues.ComputeShapeHash(cmd.PreparedPreWhere, cmd, out preWherePartitions, out cmd.Prepared.PreWhereValueListShape, out var preStable);
                        cmd.HasPreWhereInValues = cmd.Prepared.PreWhereValueListShape is not null;
                        stable &= preStable;
                    }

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
                if (prepared is { HasWhereValueSites: true })
                {
                    var result = EvaluateRecordedSites(cmd, prepared, prepared.WhereValueSites, ref prepared.WhereValueRuntime);
                    cmd.InValuesShapeHash = result?.ShapeHash ?? 0;
                    cmd.Prepared.WhereValueListShape = result?.Shape;
                    merged = result?.Partitions;
                    MergeLookupPartitions(cmd, result?.LookupPartitions);
                }
                else
                {
                    cmd.InValuesShapeHash = InValues.ComputeShapeHash(cmd.PreparedCondition, cmd, out var wherePartitions, out cmd.Prepared.WhereValueListShape, out _);
                    merged = wherePartitions;
                }
            }

            if (cmd.HasPreWhereInValues && cmd.PreparedPreWhere is not null)
            {
                Dictionary<Expression, InValuesPartition>? preWherePartitions;
                if (prepared is { HasPreWhereValueSites: true })
                {
                    var result = EvaluateRecordedSites(cmd, prepared, prepared.PreWhereValueSites, ref prepared.PreWhereValueRuntime);
                    cmd.PreWhereShapeHash = result?.ShapeHash ?? 0;
                    cmd.Prepared.PreWhereValueListShape = result?.Shape;
                    preWherePartitions = result?.Partitions;
                    MergeLookupPartitions(cmd, result?.LookupPartitions);
                }
                else
                {
                    cmd.PreWhereShapeHash = InValues.ComputeShapeHash(cmd.PreparedPreWhere, cmd, out preWherePartitions, out cmd.Prepared.PreWhereValueListShape, out _);
                }

                if (preWherePartitions is { Count: > 0 })
                {
                    merged ??= new Dictionary<Expression, InValuesPartition>(ReferenceEqualityComparer.Instance);

                    foreach (var (key, value) in preWherePartitions)
                        merged[key] = value;
                }
            }

            cmd.InValuesPartitions = merged;
        }

        /// <summary>
        /// Re-evaluates the recorded value sites of one clause for a refresh through their prepared
        /// evaluator (no expression-tree read when the runtime exists; built once for legacy commands
        /// without a current IR). Tuple rejection is not repeated here: the first-refresh path rejects
        /// for both clauses up front, and a tuple site on a rejecting provider cannot have survived
        /// preparation.
        /// </summary>
        private static InValuesRefreshRuntime.Result? EvaluateRecordedSites(
            QueryCommand cmd, QueryCommandPreparedState prepared, InValues.ValueSite[]? sites, ref InValuesRefreshRuntime? runtime)
        {
            var active = InValuesRefreshRuntime.EvaluateOrBuild(cmd, sites, ref runtime);
            return active?.Evaluate(rejectTupleInValues: false);
        }

        private static void MergeLookupPartitions(QueryCommand cmd, Dictionary<Expression, List<LookupEntry>>? lookups)
        {
            if (lookups is not { Count: > 0 })
                return;

            cmd.LookupPartitions ??= new Dictionary<Expression, List<LookupEntry>>(ReferenceEqualityComparer.Instance);
            foreach (var (key, value) in lookups)
                cmd.LookupPartitions[key] = value;
        }

        // Rebuild writes already-normalised prepared expressions: record their value sites during
        // that same emission walk so the rebuilt analysis is a current IR whose refresh never needs
        // to fall back to an expression-tree scan.
        internal static void ArmRebuildValueSites(ShapeTokenWriter writer, QueryCommand cmd)
            => writer.ArmValueShapeObservation(cmd, ProviderRejectsTupleInValues(cmd), collect: false);

        internal static void FinishRebuildValueSites(ShapeTokenWriter writer, QueryCommand cmd, bool where)
        {
            var collector = writer.DisarmValueShapeObservation();
            var sites = collector?.ToSites();
            if (where)
            {
                cmd.Prepared.WhereValueSites = sites;
                cmd.Prepared.HasWhereValueSites = true;
                cmd.Prepared.WhereValueRuntime = InValuesRefreshRuntime.Build(cmd, sites);
            }
            else
            {
                cmd.Prepared.PreWhereValueSites = sites;
                cmd.Prepared.HasPreWhereValueSites = true;
                cmd.Prepared.PreWhereValueRuntime = InValuesRefreshRuntime.Build(cmd, sites);
            }
        }

        /// <summary>
        /// The rejection phase before the first refresh evaluation: recorded sites are checked by
        /// metadata only (no getter runs); commands without recorded sites keep the whole-tree probe.
        /// </summary>
        private static void EnsureTupleSupported(QueryCommand cmd, bool recorded, InValues.ValueSite[]? sites, Expression? condition)
        {
            if (recorded)
            {
                if (ProviderRejectsTupleInValues(cmd))
                    InValues.ShapeCollector.ThrowIfTupleValueSite(sites);
            }
            else
            {
                EnsureProviderSupportsTupleInValues(cmd, condition);
            }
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

            // Composed source commands are nested query parts too: prepare their IR with the parent so
            // no nested command reaches a plan lookup or execution without IR. A deferred bulk-insert
            // temporary source keeps its deliberate execution-time materialization/authorization step.
            if (from?.TemporarySource is { Source: { HasDeferredBulkCte: false } temporary } && !temporary.IsPrepared)
                temporary.PrepareCommand(dontCalculateHash, cancellationToken);

            if (from?.LinqSource is { } linqSource)
            {
                if (linqSource.OuterCommand is { IsPrepared: false } outerCommand)
                    outerCommand.PrepareCommand(dontCalculateHash, cancellationToken);

                if (linqSource.InnerCommand is { IsPrepared: false } innerCommand)
                    innerCommand.PrepareCommand(dontCalculateHash, cancellationToken);
            }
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
                // prepared shape is captured and before the SQL pass, so every provider sees a single top-level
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

        private static SelectExpression[]? PrepareColumns(QueryCommand cmd, bool noHash, Type? srcType,
            CancellationToken cancellationToken, ShapeTokenWriter writer, out bool projection)
        {
            projection = false;
            var selectList = cmd._selectList;
            // A reused select list already carries its scalar/row shape. Reset the flag only
            // when preparing a new list or when the caller is ignoring columns altogether.
            if (selectList is null || cmd.IgnoreColumns)
                cmd.OneColumn = false;

            if (selectList is null && !cmd.IgnoreColumns)
            {
                if (cmd._from is { BatchTableVariableOwner: not null, ColumnShape: { SelectList: { } tableColumns } shape }
                    && (cmd.ProjectionType ?? srcType) == shape.ResultType
                    && cmd._joins is not { Length: > 0 }
                    && (cmd._exp is null || cmd._exp.Body is ParameterExpression))
                {
                    return tableColumns;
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
                        && TryPrepareJsonShapeColumns(cmd, writer, srcMetadata, cancellationToken, out var jsonRoot, out var jsonColumns))
                    {
                        cmd.JsonShape = jsonRoot;
                        projection = true;
                        return jsonColumns;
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
                            // Same helper the ordinary projection-less path uses, so a later read of
                            // either shape sees the identical cached metadata.
                            var (identityBuiltColumns, _) = EntitySelectListBuilder.Build(identityType, identityMeta, cancellationToken);
                            identityColumns = identityBuiltColumns;
                            if (!cmd._dontCache && !noHash)
                            {
                                if (contextMetadata is null)
                                    DataContextCache.SelectListCache[identityType] = identityColumns;
                            }
                        }

                        selectList = identityColumns;
                    }
                    else if (cmd._dataContext!.NeedMapping && PrepareNullableNamedRow(cmd, cancellationToken) is { } nullableRow)
                    {
                        selectList = nullableRow;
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
                            }
                        }
                        else
                        {
                            // The in-memory source row already carries the entity item (or the outer-join
                            // null), so read the item object itself instead of re-materializing it from
                            // flattened columns; a scalar-default presence heuristic would turn a present
                            // all-default entity into a missing one.
                            cmd.OneColumn = true;
                            projection = true;
                            var directColumn = new SelectExpression(directItemType)
                            {
                                Index = 0,
                                PropertyName = directMemberName,
                                Expression = cmd._exp,
                            };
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

                        projection = true;
                        var ctorParameters = ctor.Constructor?.GetParameters();
                        var innerQueryVisitor = new CorrelatedQueryExpressionVisitor(cmd._dataContext!, cmd, cancellationToken, cmd._dataContext!.Logger) { ProjectionMode = true };
                        using var outerScope = innerQueryVisitor.PushOuter(cmd._exp.Parameters[0]);
                        var isGroupRow = cmd._dataContext!.NeedMapping
                            && ctor.Type.IsGenericType && ctor.Type.GetGenericTypeDefinition() == typeof(QueryableGroupRow<,>);
                        for (var idx = 0; idx < argsCount; idx++)
                        {
                            cancellationToken.ThrowIfCancellationRequested();

                            var arg = args[idx];
                            var ctorParam = ctorParameters![idx];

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
                                    || TryExpandEntityItem(ctorParam.ParameterType, arg, idx, null, writer, expanded, cancellationToken)))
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
                                // A NewExpression that constructs a property-carrying type (an anonymous
                                // type, a positional record/DTO) exposes the target members here. The row
                                // materializer binds a non-item value through this member, so it travels
                                // with the column instead of being re-resolved from the result type by
                                // name (a trimming hazard on the runtime-typed result type). It is not
                                // PropertyInfo: a projected anonymous/DTO column is not entity-derived.
                                MaterializerMember = member,
                                Expression = argument,
                                PhysicalColumnName = MemberTranslator.ResolvePhysicalColumnName(srcMetadata, argument),
                                DurationUnit = durationUnit,
                                DurationPrecision = durationPrecision,
                                ProviderType = converter?.ProviderType,
                                Converter = converter,
                                IsLobStreaming = TableAliasAccessors.IsStreaming(argument),
                            };
                            column.DefaultOnNull = !column.Nullable && CorrelatedQueryExpressionVisitor.IsOrDefaultScalar(argument);
                            return column;
                        }

                        selectList = expanded.ToArray();
                        for (var i = 0; i < selectList.Length; i++)
                            selectList[i].Index = i;

                        // Record the constructor this projection actually used on every expanded
                        // column (scalar args and entity-item groups alike): it is the layout's
                        // constructor determinance, so the materializer binds through it instead of
                        // re-resolving the longest public constructor of the result type. The builder
                        // only consumes it for the result type it declares, so entity items rebuilt
                        // from these columns keep their own constructor resolution.
                        if (ctor.Constructor is not null)
                        {
                            for (var i = 0; i < selectList.Length; i++)
                                selectList[i].MaterializerConstructor = ctor.Constructor;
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
                        projection = true;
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
                            PhysicalColumnName = MemberTranslator.ResolvePhysicalColumnName(srcMetadata, cmd._exp.Body),
                            Expression = cmd._exp,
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
                        selectList = [selExp];
                    }
                    else if (cmd._exp.Body is MemberInitExpression init)
                    {
                        var bindings = init.Bindings;
                        var bindingsCount = bindings.Count;

                        selectList = new SelectExpression[bindingsCount];

                        projection = true;
                        for (var idx = 0; idx < bindingsCount; idx++)
                        {
                            cancellationToken.ThrowIfCancellationRequested();

                            if (bindings[idx] is not MemberAssignment binding)
                                throw new NotSupportedException(
                                    $"MemberInit projection does not support {bindings[idx].BindingType} on member '{bindings[idx].Member.Name}'.");
                            var (bindingDurationUnit, bindingDurationPrecision) = ResolveDuration(srcMetadata, binding.Expression);
                            var bindingConverter = ResolveConverter(srcMetadata, binding.Expression) ?? ResolveShapeConverter(cmd, binding.Expression);

                            var selExp = new SelectExpression(((PropertyInfo)binding.Member).PropertyType)
                            {
                                Index = idx,
                                PropertyName = binding.Member.Name!,
                                PhysicalColumnName = MemberTranslator.ResolvePhysicalColumnName(srcMetadata, binding.Expression),
                                // The member is already resolved here; carry it for the materializer so it
                                // binds the member-init slot through the column instead of re-resolving
                                // it from the runtime-typed result type by name. Not PropertyInfo: a
                                // projected DTO column is not entity-derived.
                                MaterializerMember = binding.Member as PropertyInfo,
                                // The construction the member-init projection actually used (its
                                // parameterless constructor in an object initializer): recording it
                                // keeps the materializer from invoking a longer constructor with no
                                // arguments, or binding the members by constructor position, when the
                                // result type declares several constructors.
                                MaterializerConstructor = init.NewExpression.Constructor,
                                Expression = binding.Expression,
                                DurationUnit = bindingDurationUnit,
                                DurationPrecision = bindingDurationPrecision,
                                ProviderType = bindingConverter?.ProviderType,
                                Converter = bindingConverter,
                                IsLobStreaming = TableAliasAccessors.IsStreaming(binding.Expression),
                            };
                            selExp.DefaultOnNull = !selExp.Nullable && CorrelatedQueryExpressionVisitor.IsOrDefaultScalar(binding.Expression);
                            selectList[idx] = selExp;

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
                    }
                    else if (cmd._dataContext!.NeedMapping
                        && (cmd.ProjectionType ?? srcType).IsAssignableTo(typeof(IProjection))
                        && TryBuildProjectionSelectList(cmd, noHash, cmd.ProjectionType ?? srcType, cancellationToken, out var projectionColumns))
                    {
                        selectList = projectionColumns;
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
                                    // handling here is gone).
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
            }

            // Main behavior ported onto the fused preparation (#148-B A7): fail closed when a
            // projection materializes an unlifted non-nullable navigation scalar.
            NavigationExpansion.ValidateProjectionNullability(cmd, selectList);

            return selectList;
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
            ShapeTokenWriter writer,
            IEntityMetadata? srcMetadata,
            CancellationToken cancellationToken,
            [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out JsonShapeNode? root,
            [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out SelectExpression[]? columns)
        {
            root = null;
            columns = null;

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
            var captured = BuildJsonShapeNode(cmd, writer, srcMetadata, body, body.Type, name: null, slot: null, member: null, lowered, cancellationToken);

            for (var i = 0; i < lowered.Count; i++)
                lowered[i].Index = i;

            DisambiguateJsonLeafAliases(lowered);

            columns = lowered.ToArray();
            root = captured;
            cmd.OneColumn = false;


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
            ShapeTokenWriter writer,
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
                return BuildJsonObjectNode(cmd, writer, srcMetadata, ctor, name, slot, member, lowered, cancellationToken);

            if (unwrapped is MemberInitExpression init)
                return BuildJsonObjectNode(cmd, writer, srcMetadata, init, name, slot, member, lowered, cancellationToken);

            if (unwrapped is ConditionalExpression conditional
                && TryGetConditionalConstruction(conditional, out var constructionArm, out var constructionIsTrue))
                return BuildJsonConditionalNode(cmd, writer, srcMetadata, conditional, constructionArm, constructionIsTrue, name, slot, member, lowered, cancellationToken);

            var valueType = Nullable.GetUnderlyingType(declaredType) ?? declaredType;

            // An entity-typed member is expanded into its mapped scalar columns (reusing the ordinary
            // materializer expansion) and grouped as one JSON object carrying a slot-level presence rule.
            if (IsJsonMappedEntity(cmd, valueType))
            {
                var start = lowered.Count;
                if (TryExpandEntityItem(valueType, raw, slot ?? 0, member as PropertyInfo, writer, lowered, cancellationToken, isSourceRow: IsSourceRowExpression(cmd, raw)))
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

            var loweredColumn = AppendJsonLeafColumn(cmd, writer, srcMetadata, raw, declaredType, name, lowered);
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
            ShapeTokenWriter writer,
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
                members[i] = BuildJsonShapeNode(cmd, writer, srcMetadata, arguments[i], parameter.ParameterType, memberName, i, null, lowered, cancellationToken);
            }

            return JsonShapeNode.Object(name, ctor.Type, members, JsonShapePresence.Always, slot, member);
        }

        private static JsonShapeNode BuildJsonObjectNode(
            QueryCommand cmd,
            ShapeTokenWriter writer,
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

                members[i] = BuildJsonShapeNode(cmd, writer, srcMetadata, assignment.Expression, declaredType, assignment.Member.Name, i, assignment.Member, lowered, cancellationToken);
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
            ShapeTokenWriter writer,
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
            var objectNode = BuildJsonShapeNode(cmd, writer, srcMetadata, construction, construction.Type, name, slot, member, lowered, cancellationToken);

            if (objectNode.Kind != JsonShapeNodeKind.Object)
                throw new NotSupportedException(
                    "A JSON conditional construction arm must be an object construction (new or member-init).");

            var sentinelOrdinal = AppendJsonConditionalSentinel(cmd, writer, srcMetadata, conditional.Test, constructionIsTrue, lowered);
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
            ShapeTokenWriter writer,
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

            var column = AppendJsonLeafColumn(cmd, writer, srcMetadata, sentinel, typeof(string), propertyName: null, lowered);
            return column.Index;
        }

        private static SelectExpression AppendJsonLeafColumn(
            QueryCommand cmd,
            ShapeTokenWriter writer,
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
                Expression = expression,
                DurationUnit = durationUnit,
                DurationPrecision = durationPrecision,
                ProviderType = converter?.ProviderType,
                Converter = converter,
                IsLobStreaming = TableAliasAccessors.IsStreaming(expression),
            };
            column.DefaultOnNull = !column.Nullable && CorrelatedQueryExpressionVisitor.IsOrDefaultScalar(expression);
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
                MaterializerConstructor = src.MaterializerConstructor,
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
                MaterializerConstructor = shape.MaterializerConstructor,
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
            // collision-free per-slot alias BEFORE the prepared select list is finalized, so the
            // prepared shape carries the alias the mutation's RETURNING list emits.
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
                columns[i].Index = i;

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
            ShapeTokenWriter? writer,
            List<SelectExpression> output,
            CancellationToken cancellationToken,
            bool reRoot = true,
            IReadOnlyList<JoinIntoLinkKeyColumn>? linkKeyColumns = null,
            bool? isSourceRow = null)
        {
            if (!DataContextCache.Metadata.TryGetValue(itemType, out var metadata) || metadata.Properties.Count == 0)
                return false;

            if (writer is not null)
                itemExpression = writer.BindEntityItem(itemExpression);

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

        private static void PrepareJoin(QueryCommand cmd, bool noHash, CancellationToken cancellationToken)
        {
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
                                // #535 cycle2 n=2: slot recognition for the applied child is deferred
                                // into the child's own lowering traversal (fused recognizer) instead of
                                // a separate recognizer walk at construction inside this fresh interval.
                                var previousDefer = CollectionSlotBinder.DeferForAppliedChild.Value;
                                CollectionSlotBinder.DeferForAppliedChild.Value = true;
                                QueryCommand applyCommand;
                                try
                                {
                                    applyCommand = applyVisitor.BuildQueryCommand(applySource.Body);
                                }
                                finally
                                {
                                    CollectionSlotBinder.DeferForAppliedChild.Value = previousDefer;
                                }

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
                                    applyCommand.Prepared.RecordAppliedChildVisits = true;
                                    applyCommand.Prepared.AppliedOuterParameters = [applySource.Parameters[0]];
                                    if (!applyCommand.IsPrepared)
                                        applyCommand.PrepareCommand(noHash, cancellationToken);
                                    // The child was the first traversal owner of its clause subtrees
                                    // (its condition/projection can share instances with the
                                    // ApplySource tree). Its preparation recorded the authored
                                    // instances it visited per clause; transfer that ownership so the
                                    // parent's source emission reuses it segment-by-segment instead
                                    // of visiting those edges a second time.
                                    TransferAppliedChildSegments(cmd, applyCommand);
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
                }
            }

        }

        // Merges the applied child's segment-recorded ownership (recorded during the child's own
        // single preparation traversal — no separate alignment walks over the authored tree) into
        // the parent's emission-scoped segment state (#535 cycle2 n=2).
        private static void TransferAppliedChildSegments(QueryCommand cmd, QueryCommand child)
        {
            var childState = child.Prep;
            var state = cmd.Prepared;

            if (childState?.RecordedSegmentCounts is null)
                return;

            state.AppliedChildSegmentRoots ??= new Dictionary<Expression, string>(ReferenceEqualityComparer.Instance);
            // Authored clause roots from the child's clause properties (instances shared with the
            // parent's ApplySource tree): segment entry points for parameter-declaration marks.
            void AddAuthoredRoot(Expression? root, string clause)
            {
                if (root is not null)
                    state.AppliedChildSegmentRoots.TryAdd(root, clause);
            }

            AddAuthoredRoot(child.Condition, "where");
            AddAuthoredRoot(child.PreWhere, "prewhere");
            AddAuthoredRoot(child.ProjectionExpression, "select");
            AddAuthoredRoot(child.GroupBy, "group");
            AddAuthoredRoot(child.Having, "having");
            if (child.LimitBy?.Expression is { } limitByExpression)
                AddAuthoredRoot(limitByExpression, "limitby");
            if (child.DistinctOn?.Expression is { } distinctOnExpression)
                AddAuthoredRoot(distinctOnExpression, "distincton");
            if (child.Sorting is not null)
            {
                foreach (var sort in child.Sorting)
                    AddAuthoredRoot(sort.SortExpression, "order");
            }

            state.AppliedChildSegmentCounts ??= new Dictionary<string, Dictionary<Expression, int>>(StringComparer.Ordinal);
            state.AppliedChildSegmentInstances ??= new Dictionary<string, List<Expression>>(StringComparer.Ordinal);
            foreach (var (clause, byNode) in childState.RecordedSegmentCounts)
            {
                if (!state.AppliedChildSegmentCounts.TryGetValue(clause, out var target))
                    state.AppliedChildSegmentCounts[clause] = target = new Dictionary<Expression, int>(ReferenceEqualityComparer.Instance);
                foreach (var (node, count) in byNode)
                    target[node] = target.GetValueOrDefault(node) + count;
            }

            if (childState.RecordedSegmentInstances is not null)
            {
                foreach (var (clause, instances) in childState.RecordedSegmentInstances)
                {
                    if (!state.AppliedChildSegmentInstances.TryGetValue(clause, out var target))
                        state.AppliedChildSegmentInstances[clause] = target = [];
                    foreach (var node in instances)
                    {
                        if (!target.Contains(node))
                            target.Add(node);
                    }
                }
            }

            childState.RecordedSegmentCounts = null;
            childState.RecordedSegmentInstances = null;
            childState.RecordAppliedChildVisits = false;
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

        private static bool IsProjectionDecomposed(QueryCommand cmd, SelectExpression[] selectList)
        {
            if (cmd._exp is not { } lambda)
                return false;

            for (var i = 0; i < selectList.Length; i++)
                if (ReferenceEquals(selectList[i].Expression, lambda))
                    return false;

            return lambda.Body is NewExpression or MemberInitExpression;
        }

        private static void ReportProjectionWrapperVisits(ShapeTokenWriter writer, QueryCommand cmd, SelectExpression[] selectList)
        {
            if (!IsProjectionDecomposed(cmd, selectList))
                return;

            var lambda = cmd._exp!;
            writer.ReportNodeVisit(writer.TraversalClause, lambda);
            writer.ReportNodeVisit(writer.TraversalClause, lambda.Body);
            if (lambda.Body is MemberInitExpression init)
                writer.ReportNodeVisit(writer.TraversalClause, init.NewExpression);
        }

        private static void ReportProjectionParameterVisits(ShapeTokenWriter writer, QueryCommand cmd, SelectExpression[] selectList)
        {
            if (!IsProjectionDecomposed(cmd, selectList))
                return;

            foreach (var parameter in cmd._exp!.Parameters)
                writer.ReportNodeVisit(writer.TraversalClause, parameter);
        }

        private static void ReportGroupingWrapperVisits(ShapeTokenWriter writer, QueryCommand cmd)
        {
            if (cmd._groupExp is not { } lambda)
                return;

            writer.ReportNodeVisit(writer.TraversalClause, lambda);
            if (lambda.Body is NewExpression ctor && !TypeFacts.IsSingleColumnProjection(ctor.Type))
                writer.ReportNodeVisit(writer.TraversalClause, lambda.Body);
        }

        private static void ReportGroupingParameterVisits(ShapeTokenWriter writer, QueryCommand cmd)
        {
            if (cmd._groupExp is not { } lambda)
                return;

            foreach (var parameter in lambda.Parameters)
                writer.ReportNodeVisit(writer.TraversalClause, parameter);
        }

        private static bool PrepareSorting(QueryCommand cmd, SelectExpression[]? selectList, ShapeTokenWriter writer, CancellationToken cancellationToken)
        {
            writer.TraversalClause = "order";
            var complete = true;
            writer.AddBool(cmd._sorting is not null);
            if (cmd._sorting is not null)
            {
                writer.AddCount(cmd._sorting.Length);
                var sortingSpan = cmd._sorting.AsSpan();

                for (var (i, cnt) = (0, cmd._sorting.Length); i < cnt; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    ref var sort = ref sortingSpan[i];
                    PreparedShape.WriteSortHeader(writer, in sort);

                    if (sort.SortExpression is not null)
                    {
                        complete &= writer.WriteSortPreparedRoot(cmd, selectList, sort.SortExpression, out var normalized);
                        sort.PreparedExpression = normalized;
                    }
                    else if (!sort.ColumnIndex.HasValue)
                        throw new InvalidOperationException("Expression on column index must be specified");
                    else
                        complete &= writer.WriteExpressionRoot(sort.PreparedExpression);
                }
            }
            return complete;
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

            if (ProviderRejectsTupleInValues(cmd))
                throw new NotSupportedException(InValues.SqlServerTupleInNotSupportedMessage);
        }

        /// <summary>
        /// Whether the bound dialect has no row-value constructor, so a tuple value list must be
        /// rejected with the pinned message. The fused initial preparation evaluates this once and
        /// hands it to the shape collector; the refresh scan keeps the whole-tree probe above.
        /// </summary>
        private static bool ProviderRejectsTupleInValues(QueryCommand cmd)
            => (cmd._dataContext as DataContext)?.Dialect is { } dialect && dialect.Tuple is null;

        /// <summary>
        /// Legacy standalone scan kept only for <c>QueryCommand.ReplaceCommand</c>, which swaps a
        /// shared terminal's referenced query in place (no emission, hence no recorded plan
        /// flags to recompute from). Fresh preparation records the same facts during emission
        /// (see <c>ShapeTokenWriter.PlanFlags</c>) and never calls this walk.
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

        private static bool PrepareWhere(ShapeTokenWriter writer, QueryCommand cmd, LambdaExpression? condition, bool noHash)
        {
            if (condition is null)
                return writer.WriteExpressionRoot(cmd.PreparedCondition);

            // Fused initial preparation: WritePreparedRoot normalises the condition with the
            // correlated-query visitor, emits the prepared stream, records slots and value sites in
            // the same recursive traversal (no separate Visit + ComputeShapeHash pass). Arming the
            // writer makes that traversal record one value-site descriptor per matching emitted node
            // in pre-order; no collection is evaluated during the traversal.
            writer.ArmValueShapeObservation(cmd, ProviderRejectsTupleInValues(cmd), collect: !noHash);
            InValues.ShapeCollector? collector;
            bool written;
            try
            {
                written = writer.WritePreparedRoot(condition, out var normalized);
                cmd.PreparedCondition = normalized;
            }
            finally
            {
                collector = writer.DisarmValueShapeObservation();
            }

            var sites = collector?.ToSites();
            cmd.Prepared.WhereValueSites = sites;
            cmd.Prepared.HasWhereValueSites = true;
            var runtime = InValuesRefreshRuntime.Build(cmd, sites);
            cmd.Prepared.WhereValueRuntime = runtime;

            // Deferred evaluation: the tuple rejection precedes every getter, then (when
            // collecting) each recorded collection is read through its prepared accessor.
            if (ProviderRejectsTupleInValues(cmd))
                InValues.ShapeCollector.ThrowIfTupleValueSite(sites);
            var evaluated = noHash ? null : runtime?.Evaluate(rejectTupleInValues: false, seedLegacyCache: true);

            if (!noHash)
            {
                // The renderer reuses the evaluated partitions even when lookup is disabled.
                var shape = evaluated?.Shape;
                cmd.InValuesShapeHash = evaluated?.ShapeHash ?? 0;
                cmd.Prepared.WhereValueListShape = shape;
                cmd.InValuesPartitions = evaluated?.Partitions;
                cmd.LookupPartitions = evaluated?.LookupPartitions;
                cmd.HasTopLevelInValues = shape is not null;
                if (evaluated is not null)
                    cmd.ShapeValuesStable &= evaluated.AllValuesStable;
            }

            return written;
        }

        private static bool PreparePreWhere(ShapeTokenWriter writer, QueryCommand cmd, bool noHash)
        {
            if (cmd._preWhere is null)
                return writer.WriteExpressionRoot(cmd.PreparedPreWhere);

            // Same fused shape as WHERE (see PrepareWhere): normalisation, stream emission and
            // value-site recording in one traversal, deferred evaluation after the predicate is
            // finished (tuple rejection before any getter), with a rejection-only mode when the
            // scan is skipped. The recorded sites and their prepared evaluators are stored for the
            // first refresh either way.
            writer.ArmValueShapeObservation(cmd, ProviderRejectsTupleInValues(cmd), collect: !noHash);
            InValues.ShapeCollector? collector;
            bool written;
            try
            {
                written = writer.WritePreparedRoot(cmd._preWhere, out var normalized);
                cmd.PreparedPreWhere = normalized;
            }
            finally
            {
                collector = writer.DisarmValueShapeObservation();
            }

            var sites = collector?.ToSites();
            cmd.Prepared.PreWhereValueSites = sites;
            cmd.Prepared.HasPreWhereValueSites = true;
            var runtime = InValuesRefreshRuntime.Build(cmd, sites);
            cmd.Prepared.PreWhereValueRuntime = runtime;

            if (ProviderRejectsTupleInValues(cmd))
                InValues.ShapeCollector.ThrowIfTupleValueSite(sites);
            var evaluated = noHash ? null : runtime?.Evaluate(rejectTupleInValues: false, seedLegacyCache: true);

            if (!noHash)
            {
                var shape = evaluated?.Shape;
                cmd.PreWhereShapeHash = evaluated?.ShapeHash ?? 0;
                cmd.Prepared.PreWhereValueListShape = shape;
                cmd.HasPreWhereInValues = shape is not null;
                if (evaluated is not null)
                    cmd.ShapeValuesStable &= evaluated.AllValuesStable;

                if (evaluated?.Partitions is { Count: > 0 } partitions)
                {
                    cmd.InValuesPartitions ??= new Dictionary<Expression, InValuesPartition>(ReferenceEqualityComparer.Instance);

                    foreach (var (key, value) in partitions)
                        cmd.InValuesPartitions[key] = value;
                }

                if (evaluated?.LookupPartitions is { Count: > 0 } lookups)
                {
                    cmd.LookupPartitions ??= new Dictionary<Expression, List<LookupEntry>>(ReferenceEqualityComparer.Instance);
                    foreach (var (key, value) in lookups)
                        cmd.LookupPartitions[key] = value;
                }
            }

            return written;
        }

        private static bool PrepareArrayJoin(QueryCommand cmd, ShapeTokenWriter writer)
        {
            if (cmd._arrayJoins is not { Length: > 0 } arrayJoins)
                return PreparedShape.WriteExpressionList(writer, cmd.ArrayJoinExpressions);

            var prepared = new Expression[arrayJoins.Length];

            writer.AddBool(true);
            writer.AddCount(arrayJoins.Length);
            var complete = true;
            for (var i = 0; i < arrayJoins.Length; i++)
                complete &= writer.WritePreparedRoot(arrayJoins[i], out prepared[i]);

            cmd.Prepared.PreparedArrayJoin = prepared;
            return complete;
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

        // Ported from main with ComposeSetKeyLambda (its only caller): resolves projection
        // members to the expressions that produced the selected columns.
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

        /// <summary>
        /// Rewrites a key selector written over the projected result type into one over the branch's
        /// source type, mirroring the projection-sort rewrite: a member of the projection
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

        private static SelectExpression[]? PrepareGrouping(QueryCommand cmd, CancellationToken cancellationToken)
        {
            var groupingList = cmd.Prep?.GroupingList;
            if (cmd._groupExp is not null && groupingList is null)
            {
                groupingList = BuildKeyColumns(cmd._groupExp, "GROUP BY", cancellationToken);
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
                }
                // Global aggregation (empty keys): no GROUP BY list; HAVING renders as global filter.
            }

            return groupingList;
        }

    }

    // =============================================================================================
    // T201 D201-3 — specialized top-level preparation reuse: raw descriptor + transactional apply.
    //
    // The descriptor is captured BEFORE ordinary preparation mutates the command and covers the
    // complete SQL-affecting raw graph. Verification is a raw structural differential: it must
    // never be replaced by prepared-form equality, because PreparedPlanComparer compares only
    // the prepared projection/condition/grouping forms.
    // =============================================================================================

    /// <summary>
    /// Snapshot of one node of a command's <b>pre-preparation</b> graph, plus the recursive snapshot of
    /// its nested command nodes. The descriptor still retains raw user lambdas; the receiver identities
    /// used to verify them are separate tokens, not references to the receivers.
    /// </summary>
    internal sealed partial class RawShape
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
        // Whether the captured command had a data context. The fingerprint hashes the presence as a
        // bucket dimension; structural equality still uses the effective settings below.
        internal bool HasContext;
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

        // The single reusable probe-view slot. Only flat commands (no union, no CTEs, no components)
        // may lease it — nested graphs keep the owned capture route and never recurse into the view,
        // so siblings can never alias one another. The planner leases the view only for the probe
        // decision and always releases it in a finally; release resets every field (see ResetView)
        // so no closure, context or expression is retained between probes. While leased, a
        // reentrant probe on the same thread returns null (ordinary route).
        [ThreadStatic] private static RawShape? _probeView;
        [ThreadStatic] internal static bool ProbeViewActive;

        // Only the borrowed view uses these arrays. Keep them off owned descriptors.
        [ThreadStatic] private static object?[]? _probeSingleClosures;
        [ThreadStatic] private static object?[]? _probeSingleHandles;

        // Bounded thread-local pool for owned probe descriptors (the !materializeTokens, non-view
        // capture). Renting pops the entry before filling it, so a reentrant probe on this thread
        // can never alias a descriptor that is still in use; returning is licensed only for a fresh
        // owned probe tree after a normalized hit or a direct holder hit (see QueryPlanner) — never
        // for a published shape or the shared probe view above, which are not owned probe state.
        private const int OwnedProbePoolCapacity = 8;
        [ThreadStatic] private static RawShape?[]? _ownedProbePool;
        [ThreadStatic] private static int _ownedProbePoolCount;

        internal static RawShape RentProbeView() => _probeView ??= RentOwnedProbeShape();

        /// <summary>Deactivates the view lease and clears every field reference it holds.</summary>
        internal static void ReleaseProbeView()
        {
            ProbeViewActive = false;
            _probeView?.ResetView();
        }

        /// <summary>
        /// Rents an owned probe descriptor, popping it from the thread-local pool before use so a
        /// reentrant probe can never alias a descriptor still held by an outer probe. Cold pools
        /// allocate; publication captures (<c>materializeTokens</c>) never rent.
        /// </summary>
        internal static RawShape RentOwnedProbeShape()
        {
            if (_ownedProbePool is { } pool && _ownedProbePoolCount > 0)
            {
                var shape = pool[--_ownedProbePoolCount]!;
                pool[_ownedProbePoolCount] = null;
                return shape;
            }

            return new RawShape();
        }

        /// <summary>
        /// Returns a fresh owned probe tree to the bounded thread-local pool, children (union and
        /// CTE bodies) before their parent — the parent reset drops the child references. Every
        /// node's references are cleared via <see cref="ResetView"/> before it is retained, and
        /// anything beyond the bound is dropped for the GC. The caller contract is the ownership
        /// gate: only a fresh owned probe after a normalized hit past binding, or a closure-free
        /// direct holder hit after the token match, where no publication is possible — never a
        /// published shape and never the shared probe view.
        /// </summary>
        internal static void RecycleOwnedProbeShape(RawShape? shape)
        {
            if (shape is null || ReferenceEquals(shape, _probeView))
                return;

            RecycleOwnedProbeShape(shape.Union);
            if (shape.Ctes is { } ctes)
            {
                for (var i = 0; i < ctes.Length; i++)
                    RecycleOwnedProbeShape(ctes[i].Body);
            }

            shape.ResetView();
            var pool = _ownedProbePool ??= new RawShape?[OwnedProbePoolCapacity];
            if (_ownedProbePoolCount < pool.Length)
                pool[_ownedProbePoolCount++] = shape;
        }

        /// <summary>Clears all capture fields, so a released view retains no closure, context or expression.</summary>
        internal void ResetView()
        {
            EntityType = null;
            ResultType = null;
            ProjectionType = null;
            Mapping = default;
            Dialect = null;
            IdentitySlotAliases = false;
            SingleRow = IsDistinct = GroupByWithTotals = Final = DocumentMode = IgnoreColumns = false;
            PerParentPaging = PerParentPagingEmbedded = DefaultOnEmpty = SingleScalar = false;
            HasPerParentEagerTopN = BindArrayJoinElement = false;
            GroupingType = default;
            GroupingSets = null;
            Paging = default;
            ArrayJoinKind = default;
            SampleRatio = null;
            SampleOffset = 0;
            Settings = null;
            Tag = null;
            Hints = TableHints = IndexHints = TablesInScopeHints = null;
            IndexHintKind = default;
            ForJsonClause = null;
            ForXmlClause = null;
            TableSample = null;
            Temporal = null;
            RowLock = null;
            SourceLockClause = null;
            LimitBy = null;
            DistinctOn = null;
            Windows = null;
            FilterScope = null;
            QuoteIdentifiers = null;
            NamingConventionIdentity = null;
            KeywordCase = null;
            CommandTimeout = null;
            EagerLoadMode = null;
            EagerLoadShape = default;
            CollectionSlotShape = default;
            HasContext = false;
            EffectiveQuoteIdentifiers = false;
            EffectiveNamingConventionIdentity = null;
            EffectiveKeywordCase = default;
            EffectiveCommandTimeout = null;
            ContextEagerLoadMode = null;
            Exp = Condition = Group = Having = PreWhere = PerParentPartition = null;
            ArrayJoins = null;
            Sorting = null;
            Joins = null;
            From = null;
            FromTable = null;
            FromBinding = null;
            UnionType = default;
            Union = null;
            Ctes = null;
            Components = default;
            _componentShapes = null;
            _requiresStaging = false;
            HasCtesToStage = false;
            RebindGrouping = false;
            UseCurrentWhere = false;
            UseCurrentSorting = false;
            UseCurrentScalarProjection = false;
            UseCurrentWindows = false;
            UseCurrentNaming = false;
            // Clear the leased single-element references before dropping the fields, so the
            // reusable arrays retain no receiver type or live closure between probes. An owned
            // copy made by ToOwnedProbeShape holds its own clones and is unaffected. A recycled
            // owned descriptor must not clear the leased slots either: only the view itself (or a
            // descriptor still referencing the leased arrays) owns them, so recycling a nested
            // probe can never clobber an outer lease on the same thread.
            if (_probeSingleClosures is { } closures
                && (ReferenceEquals(this, _probeView) || ReferenceEquals(Closures, _probeSingleClosures)))
                closures[0] = null;
            if (_probeSingleHandles is { } handles
                && (ReferenceEquals(this, _probeView) || ReferenceEquals(Handles, _probeSingleHandles)))
                handles[0] = null;
            Closures = null;
            Fingerprint = 0;
            Tokens = null;
            Handles = null;
            Captures = null;
            ScanFlags = default;
            ProbeGeneration = 0;
            StructuralClosureMarkers = false;
            DirectClosureFreeOnly = false;
        }

        /// <summary>
        /// Whether a published shape can serve a fresh command directly from its compiled holder,
        /// without staging the recipe's prepared state onto the caller. Deliberately strict: only a
        /// flat, untransformed shape qualifies — no staging or replay transformation of any kind
        /// (every UseCurrent* flag, including UseCurrentNaming, excludes), no union/CTE nesting, and
        /// no components (whose preparation rebinds state from the live instance). Anything else
        /// keeps the staged route, which re-proves the prepared form before adopting it.
        /// </summary>
        internal bool IsDirectlyReusable => Union is null && IsUntransformed;

        private bool IsUntransformed => IsUntransformedWithoutCtes && Ctes is null;

        private bool IsUntransformedWithoutCtes =>
            !_requiresStaging
            && !UseCurrentWhere
            && !UseCurrentSorting
            && !UseCurrentScalarProjection
            && !UseCurrentWindows
            && !UseCurrentNaming
            && !RebindGrouping
            && !HasCtesToStage
            && _componentShapes is null
            && Components.IsEmpty;

        /// <summary>
        /// Both operands must be untransformed and free of captures.
        /// </summary>
        internal bool IsDirectlyReusableSetOperation =>
            IsUntransformed && Closures is not { Length: > 0 }
            && UnionType is UnionType.Except or UnionType.Intersect
            && Union is { UnionType: UnionType.None, IsDirectlyReusable: true }
            && Union.Closures is not { Length: > 0 };

        /// <summary>
        /// Direct-holder proof for one plain named CTE: closure-free and untransformed (every
        /// staging/replay flag preserved and clear) at the outer level and in the body. The
        /// declaration itself is non-recursive, untyped and mutating-free; a mutating body never
        /// reaches a shape at all (capture refuses it).
        /// </summary>
        internal bool IsDirectlyReusableSingleCte => Union is null && UnionType == UnionType.None
            && Ctes is { Length: 1 } ctes
            && IsUntransformedWithoutCtes
            && Closures is not { Length: > 0 }
            && ctes[0] is { Recursive: false, TypedProjection: false, MaxRecursion: null }
            && !string.IsNullOrEmpty(ctes[0].Name)
            && ctes[0].Body.Union is null && ctes[0].Body.UnionType == UnionType.None
            && ctes[0].Body.IsUntransformed
            && ctes[0].Body.Closures is not { Length: > 0 };

        /// <summary>
        /// Transfers the leased flat view itself as the owned probe descriptor, allocation-free:
        /// the slot is vacated and the lease deactivated, so the planner's finally release finds
        /// <see langword="null"/> and never resets the transferred shape. Only a non-structural view
        /// that borrows no clause array (and neither leased single-element array) may transfer —
        /// everything else keeps <see cref="ToOwnedProbeShape"/>, which clones exactly those arrays
        /// before preparation can mutate them in place.
        /// </summary>
        internal RawShape? TryTakeOwnership()
        {
            if (!ProbeViewActive || !ReferenceEquals(this, _probeView) || StructuralClosureMarkers
                || Sorting is not null || Joins is not null || ArrayJoins is not null
                || Ctes is not null || Union is not null
                || (Closures is not null && ReferenceEquals(Closures, _probeSingleClosures))
                || (Handles is not null && ReferenceEquals(Handles, _probeSingleHandles)))
                return null;

            _probeView = null;
            ProbeViewActive = false;
            return this;
        }

        /// <summary>
        /// Converts the leased flat probe view into an owned descriptor: the borrowed clause arrays
        /// are cloned exactly once (the owned capture clones them at capture time; the view borrows
        /// them and clones here, before ordinary preparation can mutate them in place). The view is
        /// flat by gate, so there are no nested bodies to convert.
        /// </summary>
        internal RawShape ToOwnedProbeShape()
        {
            var copy = (RawShape)MemberwiseClone();
            copy.ArrayJoins = ArrayJoins is null ? null : (LambdaExpression[])ArrayJoins.Clone();
            copy.Sorting = Sorting is null ? null : (Sorting[])Sorting.Clone();
            copy.Joins = Joins is null ? null : (JoinExpression[])Joins.Clone();
            // Detach before ResetView clears the borrowed slots.
            if (Closures is not null && ReferenceEquals(Closures, _probeSingleClosures))
                copy.Closures = (object?[])Closures.Clone();
            if (Handles is not null && ReferenceEquals(Handles, _probeSingleHandles))
                copy.Handles = (object?[])Handles.Clone();
            return copy;
        }

        // Populates every capture field from the live command. The owned form clones the clause
        // arrays; the probe-view form borrows them (ToOwnedProbeShape clones before preparation).
        internal void FillFromCapture(QueryCommand cmd, ComponentSet components, RawShape? union,
            CteShape[]? ctes, bool cloneArrays)
        {
            Tokens = null;
            Handles = null;
            Closures = null;
            Captures = null;
            ScanFlags = default;
            ProbeGeneration = 0;
            StructuralClosureMarkers = false;
            DirectClosureFreeOnly = false;
            Fingerprint = 0;
            _componentShapes = null;
            _requiresStaging = false;
            HasCtesToStage = false;
            RebindGrouping = false;
            UseCurrentWhere = false;
            UseCurrentSorting = false;
            UseCurrentScalarProjection = false;
            UseCurrentWindows = false;
            UseCurrentNaming = false;
            EntityType = cmd._srcType;
            ResultType = cmd.ResultType;
            ProjectionType = cmd.ProjectionType;
            Mapping = cmd.PlanMapping;
            Dialect = cmd.PlanDialect;
            IdentitySlotAliases = cmd.IdentitySlotAliases;
            SingleRow = cmd.SingleRow;
            IsDistinct = cmd.IsDistinct;
            GroupByWithTotals = cmd.GroupByWithTotals;
            Final = cmd.Final;
            DocumentMode = cmd.DocumentMode;
            IgnoreColumns = cmd.IgnoreColumns;
            PerParentPaging = cmd.PerParentPaging;
            PerParentPagingEmbedded = cmd.PerParentPagingEmbedded;
            DefaultOnEmpty = cmd.DefaultOnEmpty;
            SingleScalar = cmd.SingleScalar;
            HasPerParentEagerTopN = cmd.HasPerParentEagerTopN;
            BindArrayJoinElement = cmd.BindArrayJoinElement;
            GroupingType = cmd.GroupingType;
            GroupingSets = cmd.GroupingSets;
            Paging = cmd.Paging;
            ArrayJoinKind = cmd.ArrayJoinKind;
            SampleRatio = cmd.SampleRatio;
            SampleOffset = cmd.SampleOffset;
            Settings = cmd.Settings;
            Tag = cmd.Tag;
            Hints = cmd._hints;
            TableHints = cmd.TableHints;
            IndexHints = cmd.IndexHints;
            TablesInScopeHints = cmd.TablesInScopeHints;
            IndexHintKind = cmd.IndexHintKind;
            ForJsonClause = cmd.ForJsonClause;
            ForXmlClause = cmd.ForXmlClause;
            TableSample = cmd.TableSample;
            Temporal = cmd.Temporal;
            RowLock = cmd.RowLock;
            SourceLockClause = cmd.SourceLockClause;
            LimitBy = cmd.LimitBy;
            DistinctOn = cmd.DistinctOn;
            Windows = cmd._windows;
            FilterScope = cmd._filterScope;
            QuoteIdentifiers = cmd.QuoteIdentifiers;
            NamingConventionIdentity = PlanObjectIdentity.For(cmd.NamingConvention);
            KeywordCase = cmd.KeywordCase;
            CommandTimeout = cmd.CommandTimeout;
            EagerLoadMode = cmd.EagerLoadMode;
            EagerLoadShape = cmd.EagerLoadShape;
            CollectionSlotShape = cmd.CollectionSlotShape;
            EffectiveQuoteIdentifiers = cmd.QuoteIdentifiers ?? cmd._dataContext?.QuoteIdentifiers ?? false;
            EffectiveNamingConventionIdentity = PlanObjectIdentity.ForNamingConvention(cmd.NamingConvention ?? cmd._dataContext?.NamingConvention);
            EffectiveKeywordCase = cmd.KeywordCase ?? cmd._dataContext?.KeywordCase ?? default;
            EffectiveCommandTimeout = cmd.CommandTimeout is int effectiveTimeout && effectiveTimeout > 0
                ? effectiveTimeout
                : cmd._dataContext?.CommandTimeout is int contextTimeout && contextTimeout > 0 ? contextTimeout : null;
            ContextEagerLoadMode = cmd._dataContext?.EagerLoadMode;
            Exp = cmd._exp;
            Condition = cmd._condition;
            Group = cmd._groupExp;
            Having = cmd._having;
            PreWhere = cmd._preWhere;
            PerParentPartition = cmd.PerParentPartition;
            ArrayJoins = !cloneArrays ? cmd._arrayJoins
                : cmd._arrayJoins is null ? null : (LambdaExpression[])cmd._arrayJoins.Clone();
            Sorting = !cloneArrays ? cmd._sorting
                : cmd._sorting is null ? null : (Sorting[])cmd._sorting.Clone();
            Joins = !cloneArrays ? cmd._joins
                : cmd._joins is null ? null : (JoinExpression[])cmd._joins.Clone();
            From = cmd._from;
            FromTable = cmd._from?.Table;
            FromBinding = cmd._from?.SourceBinding;
            UnionType = cmd._unionType;
            Union = union;
            Ctes = ctes;
            Components = components;
            HasContext = cmd._dataContext is not null;
        }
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

            // The comparison clauses are a different expression shape from the authored one; rebuild
            // the stream now so a later finalize (or a direct compare) never sees the cloned tokens.
            _ = copy.TryBuildTokens();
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
                return FinalizeReplay(replay);

            var copy = ReferenceEquals(replay, this) ? (RawShape)MemberwiseClone() : replay;
            copy.Union = union;
            copy.Ctes = ctes ?? Ctes;
            copy.HasCtesToStage |= ctes is not null;
            copy._requiresStaging = true;
            return FinalizeReplay(copy);
        }

        /// <summary>
        /// Rebuilds the canonical stream of a replay clone after its expressions/flags were rewritten.
        /// A clone whose stream cannot be proven stays on the legacy route (the caller treats
        /// <see langword="null"/> as "do not publish a raw alias").
        /// </summary>
        private RawShape? FinalizeReplay(RawShape replay)
        {
            // A probe shape carries only its fingerprint; publishing a replay snapshot requires the
            // materialised stream. An unchanged closure-free capture already owns that stream.
            if (ReferenceEquals(replay, this) && Tokens is not null && Closures is not { Length: > 0 })
                return replay;

            // Rebuild for every replay clone (its fields may have been rewritten).
            return replay.TryBuildTokens() ? replay : null;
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
    internal static RawShape? CaptureRawShape(QueryCommand cmd) => CaptureRawShape(cmd, 0, materializeTokens: true);

    // The caller has already applied the strict plain projection guard (no nested command
    // or components). Lease just the authored fields; the ordinary IR path makes the cache decision.
    internal static RawPublicationCapture BeginRawPublication(QueryCommand cmd)
    {
        if (cmd._customData is not null || cmd._referencedQueries is { Count: > 0 }
            || cmd._outerRefs is { Count: > 0 } || !IsPlainTableSource(cmd._from))
            return default;

        var shape = RawShape.RentOwnedProbeShape();
        shape.FillFromCapture(cmd, default, null, null, cloneArrays: true);
        shape.HasContext = cmd._dataContext is not null;
        return new RawPublicationCapture(shape);
    }

    internal readonly struct RawPublicationCapture(RawShape shape) : IDisposable
    {
        internal RawShape? Materialize()
        {
            if (shape is null)
                return null;

            // SetRaw can retain this copy; returning the lease must not reset published fields.
            var owned = shape.ToOwnedProbeShape();
            if (!owned.TryBuildTokens(captureClosures: true) || owned.ScanFlags != RawScanFlags.None
                || owned.Closures is { Length: > 0 })
                return null;

            // The closure-free publication path supplies no invocation parameters or binder.
            // Record the empty slot set instead of scanning the same graph again in SetRaw.
            owned.Captures = [];
            return owned;
        }

        public void Dispose() => RawShape.RecycleOwnedProbeShape(shape);
    }

    /// <summary>
    /// Captures the probe form of a fresh command: the structural fingerprint is computed in one
    /// allocation-free stream walk and no token array is materialised. A hit streams the fresh graph
    /// against the stored tokens; only a miss rebuilds the stream for publication.
    /// </summary>
    internal static RawShape? CaptureRawShapeForProbe(QueryCommand cmd) => CaptureRawShape(cmd, 0, materializeTokens: false);

    /// <summary>
    /// Captures a flat command in the reusable thread-static view. Its clause
    /// arrays are borrowed, not cloned, and the view lives only until the planner's raw lookup
    /// decides (see <see cref="RawShape.ToOwnedProbeShape"/> for the miss conversion). While a view
    /// is leased, a reentrant probe on the same thread returns <see langword="null"/> so it cannot
    /// overwrite the outer view; the caller must release the lease with
    /// <see cref="ReleaseRawShapeView"/> on every path.
    /// </summary>
    /// <param name="cmd">The fresh command being probed.</param>
    /// <param name="attempted">
    /// <see langword="true"/> when the capture walk actually ran, so
    /// a <see langword="null"/> result there proves ineligibility and the planner must not repeat
    /// the walk through the owned capture. <see langword="false"/> means the view was never
    /// attempted (leased elsewhere, nested graph, or query components) and the owned
    /// capture route remains the single walk for this command.
    /// </param>
    internal static RawShape? CaptureRawShapeViewForProbe(QueryCommand cmd, out bool attempted)
    {
        attempted = false;
        if (RawShape.ProbeViewActive)
            return null;
        // Only plain projections can bypass command preparation. In particular scalar
        // terminals need prepared state to publish their own context-local artifact. Set
        // operations and CTE graphs never lease the flat view: they keep the owned capture
        // (and, for a closure-free plain EXCEPT/INTERSECT, the planner's owned direct hit).
        if (cmd._union is not null || cmd._ctes is { Count: > 0 })
            return null;
        // The strict plain guard keeps the single-field receiver-type structural binder. The
        // widened raw-direct guard (flat joins, ordering/paging, a simple grouping) leases the
        // same view but is marked closure-free-only: no receiver-type eligibility is extended
        // to those shapes, and a captured widened probe falls back to the staged route.
        var plain = cmd._groupExp is null && NativeProjectionRoute.IsPlainProjection(cmd);
        if (!plain && !NativeProjectionRoute.IsPlainProjectionForRawDirect(cmd))
            return null;
        RawShape.ProbeViewActive = true;
        attempted = true;
        RawShape? shape;
        try
        {
            shape = CaptureRawShape(cmd, 0, materializeTokens: false, useView: true, structuralDirect: plain);
        }
        catch
        {
            RawShape.ReleaseProbeView();
            throw;
        }
        if (shape is null)
        {
            // Ineligible or unrepresentable: clear every borrowed reference before returning null.
            RawShape.ReleaseProbeView();
            return null;
        }
        shape.DirectClosureFreeOnly = !plain;
        return shape;
    }

    // Only the direct binder may reuse a different receiver. Inspect the two roots
    // without traversing their bodies. All other raw keys retain
    // exact receiver identity.
    private static bool CanBindByReceiverType(QueryCommand cmd)
    {
        if (cmd._condition is not LambdaExpression condition
            || cmd._exp is not LambdaExpression projection)
            return false;

        // Reject positional parameters before reading either lambda's declarations.
        if (UnwrapConvert(condition.Body) is not BinaryExpression binary
            || binary.Method is not null
            || binary.NodeType is not (ExpressionType.Equal or ExpressionType.NotEqual
                or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual
                or ExpressionType.LessThan or ExpressionType.LessThanOrEqual))
            return false;

        var left = UnwrapConvert(binary.Left);
        var right = UnwrapConvert(binary.Right);
        if (right is MemberExpression { Expression: ConstantExpression })
            (left, right) = (right, left);
        if (left is not MemberExpression
            {
                Member: FieldInfo { IsStatic: false } field,
                Expression: ConstantExpression { Value: not null } receiver
            }
            || receiver.Type.IsValueType
            || !RawShape.IsScalarCaptureType(field.FieldType)
            || right is not MemberExpression entityMember
            || entityMember.Expression is not ParameterExpression memberParameter
            || entityMember.Member.DeclaringType != memberParameter.Type
            || entityMember.Member is not (PropertyInfo or FieldInfo))
            return false;

        if (!IsPlainScalarProjection(projection))
            return false;

        var entityParameter = LambdaParameterReader.Single(condition);
        if (entityParameter is null
            || entityParameter.Type == typeof(TableAlias)
            || !ReferenceEquals(memberParameter, entityParameter))
            return false;

        return true;
    }

    private static bool IsPlainScalarProjection(LambdaExpression projection)
    {
        // Member shape first; the lambda's single parameter is read only for a member read over
        // its own parameter, so other projections never pay the parameter read.
        if (UnwrapConvert(projection.Body) is not MemberExpression projectionMember
            || projectionMember.Expression is not ParameterExpression projectionParameter
            || projectionMember.Member.DeclaringType != projectionParameter.Type
            || projectionMember.Member is not (PropertyInfo or FieldInfo))
            return false;

        var singleParameter = LambdaParameterReader.Single(projection);
        return singleParameter is not null && ReferenceEquals(projectionParameter, singleParameter);
    }

    private static Expression UnwrapConvert(Expression node)
    {
        while (node is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } convert)
            node = convert.Operand;
        return node;
    }

    /// <summary>
    /// Releases the probe-view lease taken by <see cref="CaptureRawShapeViewForProbe"/> and resets
    /// the view, so it retains no closure, context or expression after the probe decision.
    /// </summary>
    internal static void ReleaseRawShapeView() => RawShape.ReleaseProbeView();

    private static RawShape? CaptureRawShape(QueryCommand cmd, int depth, bool materializeTokens, bool useView = false, bool structuralDirect = false)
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
            union = CaptureRawShape(cmd._union, depth + 1, materializeTokens, useView: false);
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

                var body = CaptureRawShape(cte.Query, depth + 1, materializeTokens, useView: false);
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

        // The owned forms allocate a descriptor and clone the clause arrays; the probe view (flat
        // root only — nested captures above always pass useView: false) rents the single thread-
        // static slot and borrows the arrays until the planner converts it. Owned probe forms
        // (!materializeTokens, not the view) rent from the bounded pool instead — popped before
        // filling, so nested and reentrant captures never alias; publication forms always allocate.
        var view = useView && depth == 0;
        var shape = view ? RawShape.RentProbeView()
            : !materializeTokens ? RawShape.RentOwnedProbeShape()
            : new RawShape();
        shape.FillFromCapture(cmd, components, union, ctes, cloneArrays: !view);
        // The receiver-type structural stream is computed inside the capture walk, so the
        // eligibility decision travels with it: only the strict plain shape may emit it.
        if (view)
            shape.StructuralClosureMarkers = structuralDirect && CanBindByReceiverType(cmd);

        // A captured closure keeps the graph eligible only when its identity travels in the shape: the
        // captured values are bound as parameters at execution, so the same closure instance rebinds a
        // changed value into the same recipe while a different instance must build its own shape. A
        // captured QueryCommand can change the rendered statement without changing this shape, so it
        // stays ineligible exactly as before.
        //
        // The capture walk performs this scan together with the token stream: one traversal collects
        // the closure identities/handles and evaluates every publishability gate. The separate
        // closure scan remains only in the diagnostic fingerprint walk.
        shape.HasContext = cmd._dataContext is not null;

        // Nested probe descriptors carry only their captured fields: the root fingerprint below
        // now collects each child's local closures and the aggregate scan flags in one walk, so a
        // child never walks its subtree a second time here and its eligibility is the root's
        // ScanFlags check at the end of the root capture, not a per-node check.
        if (!materializeTokens && depth != 0) return shape;

        // One canonical stream is the structural identity; its hash only indexes the raw buckets. The
        // probe keeps only the hash and the invocation handles; publication materialises the stream
        // and the capture slots once on the miss path.
        if (materializeTokens)
        {
            if (!shape.TryBuildTokens(captureClosures: true)) return null;
        }
        else
        {
            var fingerprint = shape.ComputeFingerprint(captureClosures: true);
            if (fingerprint is null) return null;
            shape.Fingerprint = fingerprint.Value;
        }

        // A captured command, an unsupported constant or an unkeyed/value-list shape has no publishable
        // recipe (the dense stream itself is a fine bucket key, but the apply/bind contract is not).
        return shape.ScanFlags == RawScanFlags.None ? shape : null;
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
            var mainType = cmd._srcType ?? LambdaParameterReader.FirstType(cmd._exp);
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
            var mainType = shape.EntityType ?? LambdaParameterReader.FirstType(shape.Exp);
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

    /// <summary>
    /// Stages the nested body on a private copy of the caller's command. The outer command
    /// remains unprepared, so a subsequent execution can prepare the body again and needs
    /// its live context. A detached cache clone cannot serve that purpose.
    /// </summary>
    internal void RestoreNestedPreparedBodiesFrom(QueryCommand recipe, RawShape shape)
    {
        if (shape.Union is { } operand)
            _union = StageNestedPreparation(_union!, recipe._union!, operand);
        else
        {
            var current = _ctes![0];
            var body = StageNestedPreparation(current.Query, recipe._ctes![0].Query, shape.Ctes![0].Body);
            _ctes = [current.WithQuery(body)];
        }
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
