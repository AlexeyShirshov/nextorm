using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// Clone and copy support for <see cref="QueryCommand"/>: the live clone used by prepared commands and
/// the trimmed clone kept as the plan-cache key.
/// </summary>
public partial class QueryCommand
{

    internal void ResetPreparationPreservingFromForClone()
    {
        var source = _from;
        var ctes = _ctes;
        var union = _union;
        var referenced = _referencedQueries;
        ResetPreparation();
        _from = source;
        _ctes = ctes;
        _union = union;
        _referencedQueries = referenced;
    }

    internal void ReplaceUnionForVariantClone(QueryCommand? union) => _union = union;

    internal void ReplaceReferencedQueriesForVariantClone(List<QueryCommand> references) => _referencedQueries = references;

    internal void ReplaceJoinsForVariantClone(JoinExpression[] joins) => _joins = joins;

    /// <summary>
    /// Copies the complete live state (including preparation-derived state) of this command into
    /// <paramref name="dst"/>. Used when a non-generic command must be adopted by a typed wrapper without
    /// re-preparing it — the correlated evaluator executes a clone whose condition has already been
    /// rewritten to parameter placeholders, so preparing it again would discard that rewrite.
    /// </summary>
    /// <param name="dst">The target command; it must be assignable from this command's runtime state.</param>
    internal void CopyAllStateTo(QueryCommand dst)
    {
        CopyTo(dst, copyAll: true);

        // This execution flag is not part of the plan state transferred by CopyTo.
        dst.IgnoreColumns = IgnoreColumns;
    }

    /// <summary>
    /// Copies the shared plan state of this command into <paramref name="dst"/>. When
    /// <paramref name="copyAll"/> is <c>true</c> the mutable query state (custom data, referenced
    /// queries, union, from and CTEs) is copied by reference for a live clone; otherwise those parts
    /// are deep-cloned so the plan-cache key cannot observe later mutations.
    /// </summary>
    /// <param name="dst">The target command.</param>
    /// <param name="copyAll">Whether to copy all state by reference instead of cloning the mutable parts.</param>
    protected virtual void CopyTo(QueryCommand dst, bool copyAll)
    {
        dst.IsAnyTerminalArtifact = IsAnyTerminalArtifact && copyAll && ReferenceEquals(_dataContext, dst._dataContext);
        dst._selectList = _selectList;
        // A raw recipe can restore this projection and then miss the normalized cache. The new
        // mapper must still read a scalar directly rather than treating it as a constructed row.
        dst.OneColumn = OneColumn;
        // Prepared-only columns travel as one payload block: an unprepared source must not make the
        // clone allocate a payload for state it does not have (issue #319).
        if (_preparedState is { } prepared)
        {
            var preparedTarget = dst.Prepared;
            preparedTarget.Analysis = null;
            preparedTarget.Result = prepared.Result;
            preparedTarget.GroupingList = prepared.GroupingList;
            preparedTarget.LimitByColumns = prepared.LimitByColumns;
            preparedTarget.DistinctOnColumns = prepared.DistinctOnColumns;
            preparedTarget.SetKeyColumns = prepared.SetKeyColumns;
            preparedTarget.SetRightKeyColumns = prepared.SetRightKeyColumns;
            preparedTarget.PerParentPartitionColumns = prepared.PerParentPartitionColumns;
            preparedTarget.PreparedArrayJoin = prepared.PreparedArrayJoin;
            preparedTarget.PreparedCondition = prepared.PreparedCondition;
            preparedTarget.PreparedHaving = prepared.PreparedHaving;
            preparedTarget.PreparedPreWhere = prepared.PreparedPreWhere;
            preparedTarget.PreWhereShapeHash = prepared.PreWhereShapeHash;
            preparedTarget.WhereValueListShape = prepared.WhereValueListShape;
            preparedTarget.PreWhereValueListShape = prepared.PreWhereValueListShape;
            // A detached command still has these predicate nodes until it is trimmed for
            // storage. Keep their emission sites for public re-entry, but not the evaluated
            // runtime: refresh must bind the current values for the destination command.
            var carryWhereSites = copyAll || (prepared.ShapeScanned && prepared.HasTopLevelInValues
                && prepared.PreparedCondition is not null);
            var carryPreWhereSites = copyAll || (prepared.ShapeScanned && prepared.HasPreWhereInValues
                && prepared.PreparedPreWhere is not null);
            preparedTarget.WhereValueSites = carryWhereSites ? prepared.WhereValueSites : null;
            preparedTarget.PreWhereValueSites = carryPreWhereSites ? prepared.PreWhereValueSites : null;
            preparedTarget.HasWhereValueSites = carryWhereSites && prepared.HasWhereValueSites;
            preparedTarget.HasPreWhereValueSites = carryPreWhereSites && prepared.HasPreWhereValueSites;
            preparedTarget.HasTopLevelInValues = prepared.HasTopLevelInValues;
            preparedTarget.HasPreWhereInValues = prepared.HasPreWhereInValues;
            // The normalized key needs the shape tokens, not the entries evaluated for execution.
            preparedTarget.LookupPartitions = copyAll ? prepared.LookupPartitions : null;
            preparedTarget.ShapeScanned = prepared.ShapeScanned;
            preparedTarget.HasUnkeyedTupleInValues = prepared.HasUnkeyedTupleInValues;
            preparedTarget.HasUnkeyedSqlShape = prepared.HasUnkeyedSqlShape;
            preparedTarget.OuterRefs = prepared.OuterRefs;
            preparedTarget.OuterRefBindings = prepared.OuterRefBindings;
            preparedTarget.BoxedResultType = prepared.BoxedResultType;
            preparedTarget.EffectiveGroupingKeys = prepared.EffectiveGroupingKeys;
            preparedTarget.EffectiveHavingMode = prepared.EffectiveHavingMode;
            preparedTarget.EffectiveHaving = prepared.EffectiveHaving;
            preparedTarget.EffectiveSourcePredicate = prepared.EffectiveSourcePredicate;
            preparedTarget.EffectiveRequireDistinct = prepared.EffectiveRequireDistinct;
            preparedTarget.PreparedComponents = prepared.PreparedComponents;
            preparedTarget.PreparedComponentsView = prepared.PreparedComponentsView;
            preparedTarget.ComponentRenderShape = null;
        }
        dst._isPrepared = _isPrepared;
        dst._srcType = _srcType;
        dst._dontCache = _dontCache;
        dst._filterScope = _filterScope;
        dst.MappingVariant = MappingVariant;
        if (!copyAll)
        {
            dst._detachedPlanMapping = PlanMapping;
            dst._detachedPlanDialect = PlanDialect;
            dst._detachedPlanNamingIdentity = _detachedPlanNamingIdentity;
        }
        dst.InValuesShapeHash = InValuesShapeHash;
        // ShapeValuesStable is deliberately not copied: a clone's evaluated InValuesPartitions are not
        // transferred either, so a clone must keep the pre-existing refresh path instead of skipping it.
        dst._hints = _hints;
        dst.Tag = Tag;
        dst.QuoteIdentifiers = QuoteIdentifiers;
        dst.ResolvedQuoteIdentifiers = ResolvedQuoteIdentifiers;
        dst.NamingConvention = NamingConvention;
        dst.ResolvedNamingConvention = ResolvedNamingConvention;
        dst.KeywordCase = KeywordCase;
        dst.ResolvedKeywordCase = ResolvedKeywordCase;
        dst.CommandTimeout = CommandTimeout;
        dst.ResolvedCommandTimeout = ResolvedCommandTimeout;
        // The eager-load strategy and shape participate in the plan key (PreparedPlanComparer), so
        // the cached clone must carry them; otherwise the hash captured at construction would not match
        // the recomputed hash in QueryPlan.GetCacheVersion and the Debug.Assert would fail.
        dst.EagerLoadMode = EagerLoadMode;
        dst.ResolvedEagerLoadMode = ResolvedEagerLoadMode;
        dst.EagerLoadShape = EagerLoadShape;
        // The collection-slot graph shape participates in the plan key too (PreparedPlanComparer), so the
        // cached clone must carry it or GetCacheVersion's recomputed hash would differ from the frozen one.
        dst.CollectionSlotShape = CollectionSlotShape;
        dst.HasPerParentEagerTopN = HasPerParentEagerTopN;
        // Outer references participate in the plan key (PreparedPlanComparer), so the cached
        // clone must carry them; otherwise the hash captured at construction would not match the
        // recomputed hash in QueryPlan.GetCacheVersion and the Debug.Assert would fail.
        // The occurrence bindings travel with the outer references so a cached clone keeps the metadata
        // needed to render its markers. They are runtime metadata only: neither is part of the plan key
        // (PreparedPlanComparer reads OuterReferences, never the binding side table).

        dst.ResultType = ResultType;
        // The type selection is shape: a clone that dropped it would materialize the source type under
        // the target result type and silently lose the cast/skip semantics.
        dst.TypeSelectionKind = TypeSelectionKind;
        dst.TypeSelectionSourceType = TypeSelectionSourceType;
        dst.Paging = Paging;
        // The terminal flags participate in the plan key (PreparedPlanComparer), so the cached
        // clone must carry them like the outer references; otherwise GetCacheVersion's Debug.Assert
        // fails and a stale plan's materializer could be reused.
        dst.DefaultOnEmpty = DefaultOnEmpty;
        dst.SingleScalar = SingleScalar;
        dst.SingleRow = SingleRow;
        dst.DocumentMode = DocumentMode;
        dst.IsDistinct = IsDistinct;
        dst.GroupingType = GroupingType;
        dst.GroupingSets = GroupingSets;
        dst.GroupByWithTotals = GroupByWithTotals;
        // The inferred SelectGroup state is derived at preparation, but `_isPrepared` travels with the
        dst.LimitBy = LimitBy;
        dst.DistinctOn = DistinctOn;
        dst.DerivedOutputColumn = DerivedOutputColumn;
        // #368: component state is stored flat; share the immutable component/prepared lists and views,
        // and drop the render-scoped shape on the clone (it belongs to the source instance).
        dst._components = _components;
        dst._componentsView = _componentsView;
        // The effective state the component contributions produced during preparation. The clone
        // constructor already copies it; a staged raw apply (ApplyPreparationFrom) targets a fresh
        // command, so it must arrive through here or the hit cannot re-extract captured parameters from
        // the component's replacement HAVING/grouping.
        dst.PerParentPaging = PerParentPaging;
        dst.PerParentPagingEmbedded = PerParentPagingEmbedded;
        dst.PerParentPartition = PerParentPartition;
        if (_rawOptions is not null || dst._rawOptions is not null)
            CopyRawOptionsTo(dst);
        dst.Final = Final;
        dst.SampleRatio = SampleRatio;
        dst.SampleOffset = SampleOffset;
        dst.IsWideNavigationCount = IsWideNavigationCount;
        dst._preWhere = _preWhere;
        dst._arrayJoins = _arrayJoins;
        dst._windows = _windows;
        dst.ArrayJoinKind = ArrayJoinKind;
        dst.BindArrayJoinElement = BindArrayJoinElement;
        dst.IndexHintKind = IndexHintKind;

        // The six lazily-created plan comparers are deliberately not copied: a comparer resolves
        // ReferencedQueries through the command it was constructed with, so sharing one between command
        // instances lets a reset/"discarded preparation" command hash through a foreign registry whose
        // ReferencedQueries is null (DEF-T327-05 NullReferenceException in VisitIndex). Every command
        // creates its own from the lazy getters.
        dst._unionType = _unionType;
        dst._setKeySelector = _setKeySelector;
        dst._setRightKeySelector = _setRightKeySelector;

        if (_preparedState is { } preparedReferences && preparedReferences.ReferencedQueries is not null)
            dst.Prepared.ReferencedQueries = preparedReferences.ReferencedQueries;

        if (copyAll)
        {
            dst._customData = _customData;
            dst._union = _union;
            dst._from = _from;
            dst._ctes = _ctes;
        }
        else
        {
            if (_from is not null)
                dst._from = _from.CloneForCache();
            if (_union is not null)
                dst._union = _union.CloneForCache();

            if (_ctes?.Count > 0)
            {
                // The cached plan must own clones of the CTE queries (like From/Union/ReferencedQueries)
                // so later re-preparation of the live command cannot mutate what the cache compares against.
                // The typed-projection flag and the recursive reference travel with the declaration: a plan
                // served from cache must keep the typed aliasing and the recursive shape validation.
                dst._ctes = _ctes.Select(c => c.WithQuery(c.Query.CloneForCache())).ToList();
            }

            if (Prep?.ReferencedQueries is { Count: > 0 } referencedQueries)
            {
                dst.Prepared.ReferencedQueries = referencedQueries.Select(it => it.CloneForCache()).ToList();
            }
        }
    }

    // Keep the destination's mutable payload private and clear options absent on the source.
    private void CopyRawOptionsTo(QueryCommand dst)
    {
        dst.Settings = Settings;
        dst.TableHints = TableHints;
        dst.IndexHints = IndexHints;
        dst.TablesInScopeHints = TablesInScopeHints;
        dst.ForJsonClause = ForJsonClause;
        dst.ForXmlClause = ForXmlClause;
        dst.TableSample = TableSample;
        dst.Temporal = Temporal;
        dst.RowLock = RowLock;
        dst.SourceLockClause = SourceLockClause;
        dst.LimitBy = LimitBy;
        dst.DistinctOn = DistinctOn;
        dst.NavigationPaths = NavigationPaths;
        dst.JunctionChildFilter = JunctionChildFilter;
        dst.NavigationChain = NavigationChain;
        dst.OuterRegistry = OuterRegistry;
    }

    // Call on a cache key or on a command adopting a cached recipe, never on an ordinary live clone.
    // The descriptors are mutable even when the expression nodes they point at are shared.
    private void CopyPreparedColumns()
    {
        _selectList = CopyColumns(_selectList);
        if (_preparedState is { } prepared)
        {
            prepared.GroupingList = CopyColumns(prepared.GroupingList);
            prepared.LimitByColumns = CopyColumns(prepared.LimitByColumns);
            prepared.DistinctOnColumns = CopyColumns(prepared.DistinctOnColumns);
            prepared.SetKeyColumns = CopyColumns(prepared.SetKeyColumns);
            prepared.SetRightKeyColumns = CopyColumns(prepared.SetRightKeyColumns);
            prepared.PerParentPartitionColumns = CopyColumns(prepared.PerParentPartitionColumns);
        }

        static SelectExpression[]? CopyColumns(SelectExpression[]? columns)
            => columns is { Length: > 0 } ? Array.ConvertAll(columns, static column => column.Copy()) : columns;
    }

    private void CopyClauseCollections()
    {
        _hints = _hints?.ToArray();
        if (_rawOptions is not null)
        {
            if (TableHints is { } tableHints)
                TableHints = tableHints.ToArray();
            if (IndexHints is { } indexHints)
                IndexHints = indexHints.ToArray();
            if (TablesInScopeHints is { } scopeHints)
                TablesInScopeHints = scopeHints.ToArray();
            if (Settings is { } settings)
                Settings = settings.ToArray();
        }
        if (GroupingSets is { } sets)
            GroupingSets = sets.Select(static set => (int[])set.Clone()).ToArray();
        if (_windows is { } windows)
            _windows = RewriteWindowExpressions(windows);
    }

    /// <summary>Creates an empty command of the same concrete type for a live clone.</summary>
    /// <returns>A new command bound to this command's data context.</returns>
    protected virtual QueryCommand CreateSelf()
    {
        // Copy-constructor path: transfers the shape field by field, so no QueryDefinition record is
        // allocated on the per-step clone path.
        return new QueryCommand(_dataContext, this, forCache: false);
    }
    /// <summary>Creates an empty command of the same type for a plan-cache key, detached from the data context.</summary>
    /// <returns>A new command with the mutable expressions cleared for later copying.</returns>
    protected virtual QueryCommand CreateSelfForClone()
    {
        // The cache clone deep-clones the joins and clears the raw shape, again without a shape record.
        return new QueryCommand(null, this, forCache: true);
    }

    /// <summary>Deep-clones the join expressions so a cached plan cannot observe later mutations.</summary>
    /// <param name="joins">The joins to clone, or <c>null</c>.</param>
    /// <returns>The cloned joins, or <c>null</c> when <paramref name="joins"/> is <c>null</c>.</returns>
    protected static JoinExpression[]? CloneForCache(JoinExpression[]? joins)
    {
        if (joins is null) return null;

        var cnt = joins.Length;
        var newJoins = new JoinExpression[cnt];
        for (var idx = 0; idx < cnt; idx++)
        {
            newJoins[idx] = joins[idx].CloneForCache();
        }

        return newJoins;
    }

    /// <summary>
    /// Returns a live clone detached from its correlated scope: the outer references, referenced
    /// queries and outer registry are cleared, so the clone can be prepared and executed on its own by
    /// the in-memory correlated evaluator with the outer values supplied as runtime parameters.
    /// </summary>
    internal QueryCommand CloneForCorrelatedEvaluation()
    {
        var clone = (QueryCommand)((ICloneable)this).Clone();
        clone._outerRefs = null;
        clone._outerRefBindings = null;
        clone._referencedQueries = null;
        clone.OuterRegistry = null;
        return clone;
    }

    /// <summary>Returns the detached clone that is stored in the plan cache and used as the cache key.</summary>
    /// <returns>The cache clone.</returns>
    public QueryCommand CloneForCache()
    {
        var cmd = CreateSelfForClone();
        CopyTo(cmd, false);
        cmd.CopyPreparedColumns();
        cmd.CopyClauseCollections();
        return cmd;
    }

    internal QueryCommand CloneForRawRecipe(RawShape shape)
    {
        var clone = CloneForCache();
        clone.ClearReplayedRawState(shape);
        return clone;
    }

    private void ClearReplayedRawState(RawShape shape)
    {
        // The staged command and its descendants use their own components and authored clauses.
        _components = default;
        _componentsView = null;
        if (shape.UseCurrentNaming)
        {
            NamingConvention = null;
            ResolvedNamingConvention = null;
        }
        if (shape.UseCurrentWhere)
        {
            PreparedCondition = null;
            if (Prep is { } prepared)
            {
                prepared.WhereValueSites = null;
                prepared.HasWhereValueSites = false;
            }
        }
        if (shape.UseCurrentSorting)
            _sorting = null;
        if (shape.UseCurrentScalarProjection)
            _selectList![0].Expression = null;
        if (shape.UseCurrentWindows)
            _windows = null;
        if (shape.RebindGrouping)
        {
            EffectiveHaving = null;
            PreparedComponents = null;
        }
        if (shape.UnionToStage is { } unionShape)
            _union!.ClearReplayedRawState(unionShape);
        if (shape.HasCtesToStage && _ctes is { } ctes)
        {
            foreach (var definition in ctes)
            {
                if (shape.FindCteToStage(definition.Name) is { } body)
                    definition.Query.ClearReplayedRawState(body);
            }
        }
    }

    /// <summary>
    /// Releases the expression graphs of the stored plan-cache key after the prepared IR stream has been
    /// captured. Metadata, flags, list shapes, CTE declarations and the referenced-query structure stay,
    /// so <see cref="QueryPlan.QueryCommand"/> remains a useful metadata skeleton; the expressions that
    /// define plan equality are carried by the packed IR stream instead of by the command.
    /// </summary>
    internal void SkeletonizeForPreparedKey()
    {
        Clear(this, depth: 0);

        static void Clear(QueryCommand command, int depth)
        {
            command.PreparedCondition = null;
            command.PreparedHaving = null;
            command.PreparedPreWhere = null;
            command._having = null;
            command._preWhere = null;
            command._arrayJoins = null;
            command.PerParentPartition = null;
            command.LimitBy = null;
            command.DistinctOn = null;
            ClearColumns(command._selectList);

            if (command._preparedState is { } prepared)
            {
                prepared.PreparedArrayJoin = null;
                prepared.OuterRefs = null;
                prepared.OuterRefBindings = null;
                prepared.InValuesPartitions = null;
                prepared.LookupPartitions = null;
                prepared.WhereValueSites = null;
                prepared.PreWhereValueSites = null;
                prepared.HasWhereValueSites = false;
                prepared.HasPreWhereValueSites = false;
                prepared.EffectiveGroupingKeys = null;
                prepared.EffectiveHaving = null;
                prepared.EffectiveSourcePredicate = null;
                prepared.ComponentRenderShape = null;
                prepared.GroupingList = null;
                prepared.LimitByColumns = null;
                prepared.DistinctOnColumns = null;
                prepared.PerParentPartitionColumns = null;
            }

            if (command._sorting is { } sorting)
            {
                // The IR stream carries the ordering keys; the preserved hash fields keep identity.
                _ = sorting;
                command._sorting = null;
            }

            ClearSource(command._from, depth);
            if (command._joins is { } joins)
            {
                for (var i = 0; i < joins.Length; i++)
                {
                    joins[i].ClearExpressionsForPreparedKey();
                    ClearSource(joins[i].From, depth);
                }
            }

            if (command._ctes is { } ctes)
            {
                for (var i = 0; i < ctes.Count; i++)
                    ClearNested(ctes[i].Query, depth + 1);
            }

            if (command._union is { } union)
                ClearNested(union, depth + 1);

            if (command.Prep?.ReferencedQueries is { } referenced)
            {
                for (var i = 0; i < referenced.Count; i++)
                    ClearNested(referenced[i], depth + 1);
            }
        }

        static void ClearNested(QueryCommand command, int depth)
        {
            Clear(command, depth);

            // A nested body is part of the top-level key only through the IR stream; its metadata is not
            // part of the public key surface of the root command, so it can be released entirely.
            command._from = null;
            command._joins = null;
            command._selectList = null;
            command._sorting = null;
            command._windows = null;
            command._ctes = null;
            command.LimitBy = null;
            command.DistinctOn = null;
            if (command._preparedState is { } prepared)
            {
                prepared.GroupingList = null;
                prepared.LimitByColumns = null;
                prepared.DistinctOnColumns = null;
                prepared.PerParentPartitionColumns = null;
            }
        }

        static void ClearSource(FromExpression? source, int depth)
        {
            for (var current = source; current is not null;)
            {
                if (current.Pivot is { } pivot)
                {
                    current = pivot.Inner;
                    continue;
                }

                if (current.SubQuery is { } subQuery)
                    ClearNested(subQuery, depth + 1);
                if (current.ColumnShape is { } columnShape)
                    ClearNested(columnShape, depth + 1);
                return;
            }
        }

        static void ClearColumns(SelectExpression[]? columns)
        {
            if (columns is null)
                return;

            for (var i = 0; i < columns.Length; i++)
            {
                // The IR stream carries the converter identity token; the key must not own the converter
                // instance itself, even on the public (non-SQL-detaching) cache-version path.
                columns[i].DetachConverterForSqlPlanKey();
                columns[i].Expression = null;
            }
        }
    }

    // SQL keys are compared, not rendered. Keep the legacy cache clone executable for raw recipe
    // adoption and for the in-memory route. Walk only command edges owned by the cache clone.
    internal bool DetachSqlPlanKey(out bool requiresWeakOwner)
    {
        var rewriter = new SqlKeyExpressionRewriter();
        DetachSqlPlanKey(rewriter);
        requiresWeakOwner = rewriter.RequiresWeakOwner;
        return rewriter.Changed;
    }

    private void DetachSqlPlanKey(SqlKeyExpressionRewriter rewriter)
    {
        if (NamingConvention is not null and not SnakeCaseNamingConvention
            || ResolvedNamingConvention is not null and not SnakeCaseNamingConvention)
        {
            // Custom naming policy objects can carry request state. The key needs only identity;
            // the live command (or the separate raw recipe) keeps the translator.
            _detachedPlanNamingIdentity = PlanNamingIdentity;
            NamingConvention = null;
            ResolvedNamingConvention = null;
            rewriter.Changed = true;
        }

        if (OuterRegistry is not null)
        {
            // The prepared registry slots and precomputed hashes carry plan identity. Following this
            // reverse link would keep the live outer command (and potentially its context) alive.
            OuterRegistry = null;
            rewriter.Changed = true;
        }

        _having = (LambdaExpression?)rewriter.Visit(_having);
        // PREWHERE comparison reads the prepared predicate. The authored predicate and the
        // navigation graph exist only to prepare or execute the caller's command.
        if (_preWhere is not null || NavigationPaths is not null || NavigationChain is not null || JunctionChildFilter is not null)
        {
            _preWhere = null;
            NavigationPaths = null;
            NavigationChain = null;
            JunctionChildFilter = null;
            rewriter.Changed = true;
        }
        if (LimitBy is { } limitBy)
        {
            var selector = (LambdaExpression)rewriter.Visit(limitBy.Expression);
            if (!ReferenceEquals(selector, limitBy.Expression))
                LimitBy = limitBy with { Expression = selector };
        }
        if (DistinctOn is { } distinctOn)
        {
            var selector = (LambdaExpression)rewriter.Visit(distinctOn.Expression);
            if (!ReferenceEquals(selector, distinctOn.Expression))
                DistinctOn = distinctOn with { Expression = selector };
        }
        if (_setKeySelector is not null)
            _setKeySelector = (LambdaExpression)rewriter.Visit(_setKeySelector);
        if (_setRightKeySelector is not null)
            _setRightKeySelector = (LambdaExpression)rewriter.Visit(_setRightKeySelector);
        PerParentPartition = (LambdaExpression?)rewriter.Visit(PerParentPartition);
        if (_arrayJoins is { Length: > 0 } arrayJoins)
            _arrayJoins = Array.ConvertAll(arrayJoins, expression => (LambdaExpression)rewriter.Visit(expression));
        if (_windows is { Count: > 0 } windows)
        {
            _windows = RewriteWindowExpressions(windows, rewriter);
            rewriter.Changed = true;
        }
        RewriteColumns(_selectList);
        if (_preparedState is { } prepared)
        {
            prepared.PreparedCondition = rewriter.Visit(prepared.PreparedCondition);
            prepared.PreparedHaving = rewriter.Visit(prepared.PreparedHaving);
            prepared.PreparedPreWhere = rewriter.Visit(prepared.PreparedPreWhere);
            // The plan comparer hashes the prepared ARRAY JOIN expressions.
            if (prepared.PreparedArrayJoin is { } preparedArrayJoin)
                prepared.PreparedArrayJoin = Array.ConvertAll(preparedArrayJoin, expression => rewriter.Visit(expression)!);
            if (prepared.OuterRefBindings is not null)
            {
                prepared.OuterRefBindings = null;
                rewriter.Changed = true;
            }
            if (prepared.OuterRefs is { Count: > 0 } references)
                prepared.OuterRefs = references.ConvertAll(expression => rewriter.Visit(expression)!);
            RewriteColumns(prepared.GroupingList);
            RewriteColumns(prepared.LimitByColumns);
            RewriteColumns(prepared.DistinctOnColumns);
            RewriteColumns(prepared.SetKeyColumns);
            RewriteColumns(prepared.SetRightKeyColumns);
            RewriteColumns(prepared.PerParentPartitionColumns);
            if (prepared.PreparedComponents is { Count: > 0 } descriptors)
            {
                // The normalized comparer uses prepared descriptors, not the raw components or their
                // rendering inputs. A raw candidate still needs a separate executable copy.
                _components = default;
                _componentsView = null;
                prepared.EffectiveGroupingKeys = null;
                prepared.EffectiveHaving = null;
                prepared.EffectiveSourcePredicate = null;
                var comparison = new IQueryComponentDescriptor[descriptors.Count];
                for (var i = 0; i < comparison.Length; i++)
                {
                    var descriptor = descriptors[i];
                    if (descriptor is ISqlPlanComponentDescriptor detachable)
                    {
                        comparison[i] = detachable.ToSqlPlanKey(rewriter);
                    }
                    else
                    {
                        comparison[i] = descriptor;
                        rewriter.RequiresWeakOwner = true;
                    }
                }
                prepared.PreparedComponents = comparison;
                prepared.PreparedComponentsView = Array.AsReadOnly(comparison);
                rewriter.Changed = true;
            }
            if (prepared.ReferencedQueries is { } referenced)
                foreach (var command in referenced)
                    command.DetachSqlPlanKey(rewriter);
        }

        _from = DetachSource(_from);
        if (_joins is { } joins)
        {
            foreach (var join in joins)
            {
                join.RewriteCacheExpressions(rewriter);
                join.SetFrom(DetachSource(join.From)!);
            }
        }

        if (_sorting is { } sorting)
        {
            for (var i = 0; i < sorting.Length; i++)
            {
                ref var sort = ref sorting[i];
                var source = rewriter.Visit(sort.SortExpression);
                var preparedSort = ReferenceEquals(sort.SortExpression, sort.PreparedExpression)
                    ? source
                    : rewriter.Visit(sort.PreparedExpression);
                if (!ReferenceEquals(source, sort.SortExpression) || !ReferenceEquals(preparedSort, sort.PreparedExpression))
                    sort = new Sorting(in sort, source, preparedSort);
            }
        }

        if (_ctes is { } ctes)
        {
            CteDefinition[]? detached = null;
            for (var i = 0; i < ctes.Count; i++)
            {
                var cte = ctes[i];
                cte.Query.DetachSqlPlanKey(rewriter);
                if (cte.RecursiveReference is not null)
                {
                    // The declaration and step were validated on the live command. The CTE body
                    // and typed projection flag describe the SQL; the reference owns the live anchor.
                    detached ??= ctes.ToArray();
                    detached[i] = cte.WithQuery(cte.Query, keepRecursiveReference: false);
                    rewriter.Changed = true;
                }
            }
            if (detached is not null)
                _ctes = detached;
        }
        _union?.DetachSqlPlanKey(rewriter);

        void RewriteColumns(SelectExpression[]? columns)
        {
            if (columns is not null)
            {
                foreach (var column in columns)
                {
                    column.Expression = rewriter.Visit(column.Expression);
                    rewriter.Changed |= column.DetachConverterForSqlPlanKey();
                }
            }
        }

        FromExpression? DetachSource(FromExpression? source)
        {
            if (source is null) return null;

            var leaf = source;
            while (leaf.Pivot is { } pivot)
                leaf = pivot.Inner;
            leaf.SubQuery?.DetachSqlPlanKey(rewriter);

            var key = source.ForSqlPlanKey(rewriter);
            if (!ReferenceEquals(key, source))
                rewriter.Changed = true;
            return key;
        }
    }

    // Both SQL keys and raw descriptors compare the authored window syntax. Neither snapshot
    // needs to execute the selectors or borrow the live collections of partition and order keys.
    private static WindowDefinition[] RewriteWindowExpressions(IReadOnlyList<WindowDefinition> windows, ExpressionVisitor? rewriter = null)
    {
        var result = new WindowDefinition[windows.Count];
        for (var i = 0; i < result.Length; i++)
        {
            var window = windows[i];
            var partitions = new LambdaExpression[window.PartitionBy.Count];
            for (var p = 0; p < partitions.Length; p++)
                partitions[p] = (LambdaExpression?)rewriter?.Visit(window.PartitionBy[p]) ?? window.PartitionBy[p];

            var orders = new NamedWindowOrderKey[window.OrderBy.Count];
            for (var o = 0; o < orders.Length; o++)
            {
                var key = window.OrderBy[o];
                orders[o] = new NamedWindowOrderKey((LambdaExpression?)rewriter?.Visit(key.Expression) ?? key.Expression, key.Direction, key.Comparison);
            }

            result[i] = new WindowDefinition(window.Name, partitions, orders, window.Frame);
        }

        return result;
    }

    internal static bool IsImmutableSqlConstant(object? value)
        => value is Type || PreparedCommandFactory.IsShareableSeedValue(value);

    internal sealed class SqlKeyExpressionRewriter : ExpressionVisitor
    {
        internal bool Changed { get; set; }
        internal bool RequiresWeakOwner { get; set; }

        protected override Expression VisitMember(MemberExpression node)
        {
            // Plan equality compares the member and declared receiver type, not the receiver.
            // QueryCommand-valued members are different: their hash resolves the referenced query.
            if (node.Expression is ConstantExpression { Value: not null and not string } receiver
                && !receiver.Type.IsValueType && !typeof(QueryCommand).IsAssignableFrom(node.Type))
            {
                Changed = true;
                return node.Update(Expression.Constant(null, receiver.Type));
            }

            return base.VisitMember(node);
        }

        protected override Expression VisitConstant(ConstantExpression node)
        {
            if (IsImmutableSqlConstant(node.Value))
                return node;

            if (node.Value is Array { Rank: 1 } array)
            {
                var copy = (Array)array.Clone();
                foreach (var value in copy)
                {
                    if (!IsImmutableSqlConstant(value))
                    {
                        RequiresWeakOwner = true;
                        return node;
                    }
                }
                // Constant array equality is structural. Freeze its values without changing their
                // types or literal semantics, so later writes cannot change the published shape.
                Changed = true;
                return Expression.Constant(copy, node.Type);
            }

            // Arbitrary values can define equality. Use their real comparison under a live
            // representative instead of rooting them or treating a hash as proof of equality.
            RequiresWeakOwner = true;
            return node;
        }

        protected override Expression VisitExtension(Expression node)
        {
            RequiresWeakOwner = true;
            return node;
        }
    }

    /// <summary>Returns a deep, independently mutable copy of this command.</summary>
    /// <returns>The cloned command.</returns>
    public QueryCommand Clone()
    {
        return (QueryCommand)(this as ICloneable).Clone();
    }
    object ICloneable.Clone()
    {
        var cmd = CreateSelf();
        CopyTo(cmd, true);
        return cmd;
    }

}
