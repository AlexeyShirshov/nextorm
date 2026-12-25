using System.Collections;
using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

/// <summary>
/// Query-preparation axis of the in-memory provider: builds the compiled query, the enumerator
/// factory and the enumerator itself.
/// <para>
/// The reflection-addressed entry points stay as thin wrappers on <see cref="InMemoryDataContext"/>
/// (identical signatures and visibility) and delegate here, so
/// <c>typeof(InMemoryDataContext).GetMethod(nameof(...), NonPublic | Instance)</c> and
/// <c>Expression.Call(@this, mi...)</c> keep resolving unchanged. Compiled delegates are cached in
/// the caller-owned per-instance dictionaries (<see cref="InMemoryDataContext.ExpressionsCache"/> etc.),
/// so caching stays per-instance and the embedded <c>Expression.Constant(context)</c> still calls
/// back into the context the delegate was compiled for. Bodies are moved verbatim from
/// <see cref="InMemoryDataContext"/> (F13 follow-up).
/// </para>
/// </summary>
internal static class InMemoryQueryBuilder
{
    public static IPreparedQueryCommand<TResult> GetPreparedQueryCommand<TResult>(InMemoryDataContext context, QueryCommand<TResult> queryCommand, bool createEnumerator, bool storeInCache, PreparedCommandCache cache, CancellationToken cancellationToken)
    {
        // The command-reuse policy travels as this call's parameter only: None means a command per
        // execution, so the in-memory plan cache is neither read nor filled. QueryCommand.Cache (shared,
        // sticky) is never touched.
        if (cache == PreparedCommandCache.None)
            storeInCache = false;

        QueryPlan? queryPlan = null;
        IPreparedQueryCommand<TResult>? planCache = null;

        if (!queryCommand.IsPrepared) queryCommand.PrepareCommand(false, cancellationToken);
        else queryCommand.RefreshInValuesShape();
        var analysis = queryCommand.EnsureAnalysis();

        // Raw SQL (WithSql / PrepareFromSql) cannot be rendered by the in-memory provider, which
        // evaluates the expression tree instead. Reject it explicitly rather than silently running the
        // generated shape and ignoring the supplied statement.
        if (queryCommand.CustomData is RawSqlOverride)
            throw new NotSupportedException(
                "Raw SQL (WithSql/PrepareFromSql) is not supported by the in-memory provider; run the statement against a SQL provider.");

        // A raw SQL fragment used as a composable FROM source (FromSql) has no expression tree to
        // evaluate, so reject it here too instead of materialising a phantom/default row.
        if (queryCommand.From?.RawSqlSource is not null || HasRawSqlJoin(queryCommand))
            throw new NotSupportedException(
                "Raw SQL as a FROM source (FromSql) is not supported by the in-memory provider; run the query against a SQL provider.");

        // Correlated subqueries are evaluated per outer row by the in-memory materializer/condition
        // rewriter. A correlated GROUP BY/HAVING still reaches the grouping path with markers it cannot
        // bind, so reject it explicitly instead of returning wrong data.
        if (queryCommand.OuterReferences is { Count: > 0 } && (queryCommand.GroupBy is not null || queryCommand.PreparedHaving is not null))
            throw new NotSupportedException(
                "Correlated subqueries in a grouped query are not supported by the in-memory provider; run the query against a SQL provider.");

        // Rejected here, before the row materializer is compiled: the projection of a bound ARRAY JOIN
        // references the ArrayJoinProjection parameter, which the in-memory materializer cannot bind.
        if (queryCommand.ArrayJoinExpressions is { Count: > 0 })
            throw new NotSupportedException("The ARRAY JOIN clause is not supported by the in-memory provider.");

        if (queryCommand.Cache && storeInCache)
        {
            queryPlan = new QueryPlan(queryCommand, null, default, null, analysis);
            QueryIrDiagnostics.OnPlanLookup(queryCommand, analysis);
            if (context.CommandIndex.TryGetValue(queryPlan, out var planCache2)) planCache = planCache2 as IPreparedQueryCommand<TResult>;
        }

        if (planCache is null)
        {
            var irState = TryBuildIrState(context, queryCommand, analysis, queryCommand.EntityType!);
            InMemoryPreparedQueryCommand<TResult> ce;
            if (irState is not null)
            {
                // Validation parity: the legacy factory creation carries the rejection checks
                // (LIMIT BY/DISTINCT ON/locks/hints/PREWHERE/ARRAY JOIN/TVF/PIVOT, raw sources).
                // Building (and discarding) it keeps those throws identical on the IR path.
                _ = BuildCreateEnumeratorDelegate(context, queryCommand, cancellationToken);

                // Interpreter path (issue #551): no generic compiled-query dispatch at all —
                // execution evaluates the decoded packed programs held in the state.
                ce = new InMemoryPreparedQueryCommand<TResult>(irState,
                    (cmd, prepared, p, ct) => CreateIrEnumeratorCore(context, cmd, prepared, p, ct)
                        ?? (IAsyncEnumerator<TResult>)InvokeUnwrapped(
                            typeof(InMemoryQueryBuilder).GetMethods(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
                                .First(m => m.Name == nameof(CreateEnumerator) && m.GetParameters().Length == 5)
                                .MakeGenericMethod(typeof(TResult), cmd.EntityType!),
                            [context, cmd, prepared, p, ct])!,
                    queryCommand)
                {
                    IrState = irState,
                };
            }
            else
            {
                var @this = Expression.Constant(context);
                var param = Expression.Parameter(typeof(QueryCommand<TResult>));
                var callExp = Expression.Call(@this, InMemoryDataContext.miCreateCompiledQuery.MakeGenericMethod(typeof(TResult), queryCommand.EntityType!),
                    param
                );

                var key = new ExpressionKey(callExp, queryCommand);
                Func<QueryCommand<TResult>, object> createCompiledQueryDelegate;
                if (!context.ExpressionsCache.TryGetValue(key, out var del))
                {
                    // Direct delegate (issue #551 ADJ-ENUM): the compiled-query factory is a plain
                    // method call, so no Expression.Compile wrapper is needed on this path.
                    var compiledMethod = GetMethod(nameof(CreateCompiledQueryDirect)).MakeGenericMethod(typeof(TResult), queryCommand.EntityType!);
                    createCompiledQueryDelegate = cmd => InvokeUnwrapped(compiledMethod, [context, cmd])!;
                    context.ExpressionsCache[key] = createCompiledQueryDelegate;
                }
                else
                    createCompiledQueryDelegate = (Func<QueryCommand<TResult>, object>)del;

                ce = new InMemoryPreparedQueryCommand<TResult>(createCompiledQueryDelegate(queryCommand), BuildCreateEnumeratorDelegate(context, queryCommand, cancellationToken), queryCommand);
            }
            ce.Enumerator = ce.CreateEnumerator(queryCommand, ce, null, cancellationToken)!;

            planCache = ce;

            if (storeInCache && queryCommand.Cache)
            {
                context.CommandIndex[queryPlan!.GetCacheVersion()] = planCache;
                QueryIrDiagnostics.OnPlanPublish(queryCommand);
            }

        }

        return planCache!;
    }

    private static InMemoryIrState? TryBuildIrState<TResult>(
        InMemoryDataContext context,
        QueryCommand<TResult> queryCommand,
        QueryAnalysis analysis,
        Type entityType)
    {
        // Subquery/LINQ sources and CTE bodies keep the legacy dispatch (their execution
        // shapes are not single-source row streams). Set operations get a minimal state:
        // the set-operation enumerator materializes both operands through prepared commands
        // (each interpreted) and ignores this command's own map/condition.
        if (queryCommand.From?.SubQuery is not null
            || queryCommand.From?.LinqSource is not null
            || queryCommand.Ctes is { Count: > 0 })
            return null;

        if (queryCommand.UnionQuery is not null)
        {
            return new InMemoryIrState
            {
                Analysis = analysis,
                Map = row => row,
            };
        }

        var resultType = queryCommand.BoxedResultType ?? typeof(TResult);

        // Map (boxed): identity for entity results, packed columns otherwise.
        Func<object, object?> map;
        InMemoryIrInterpreter.Program[]? mapPrograms = null;
        SelectExpression[]? mapSelectList = null;
        if (resultType == entityType)
        {
            map = row => row;
        }
        else
        {
            if (!InMemoryRowMaterializer.TryBuildIrPrograms(analysis, queryCommand, out var programs, out var selectList))
            {
                InMemoryIrFallbackCounters.Increment("project");
                return null;
            }
            mapPrograms = programs;
            mapSelectList = selectList;
            map = InMemoryRowMaterializer.BuildBoxedMap(context, analysis, programs, selectList, resultType);
        }

        // Condition: packed WHERE root (markers bind from execution @params on inner clones).
        InMemoryIrInterpreter.Program? conditionProgram = null;
        var conditionRawOnly = false;
        if (analysis.WhereCursor is { } whereCursor)
        {
            if (!InMemoryIrInterpreter.TryBuildFromCursor(analysis, whereCursor, out var cursorProgram))
            {
                InMemoryIrFallbackCounters.Increment("filter");
                return null;
            }
            var hasOuterMarkers = cursorProgram!.Ops.Any(operation =>
                operation.NodeType == ExpressionType.New && operation.ResultType.Name == "OuterRefMarker");
            if (hasOuterMarkers)
            {
                conditionProgram = cursorProgram;
                conditionRawOnly = true;
            }
            else if (!InMemoryCorrelatedSubqueryRewriter.IsNeeded(queryCommand)
                || cursorProgram.SubqueriesByOp is { Count: > 0 })
            {
                conditionProgram = cursorProgram;
            }
            else
            {
                InMemoryIrFallbackCounters.Increment("filter");
                return null;
            }
        }

        // Grouping keys / having.
        InMemoryIrInterpreter.Program[]? groupKeyPrograms = null;
        if (analysis.GroupingKeyCursors.Length > 0)
        {
            var built = new InMemoryIrInterpreter.Program?[analysis.GroupingKeyCursors.Length];
            for (var i = 0; i < built.Length; i++)
            {
                if (analysis.GroupingKeyCursors[i] is not { } keyCursor
                    || !InMemoryIrInterpreter.TryBuildFromCursor(analysis, keyCursor, out built[i])
                    || built[i] is null)
                {
                    InMemoryIrFallbackCounters.Increment("group-key");
                    return null;
                }
            }
            groupKeyPrograms = built!;
        }

        InMemoryIrInterpreter.Program? havingProgram = null;
        if (analysis.HavingCursor is { } havingCursor)
        {
            if (!InMemoryIrInterpreter.TryBuildFromCursor(analysis, havingCursor, out havingProgram))
            {
                InMemoryIrFallbackCounters.Increment("group-having");
                return null;
            }
        }

        // Terminal aggregate detection from the single packed column program.
        (string Name, InMemoryIrInterpreter.Program Program, int SelectorIndex)? aggregate = null;
        if (mapPrograms is { Length: 1 })
        {
            var program = mapPrograms[0];
            var rootIndex = program.Ops.Length > 0 && program.Ops[0].NodeType == ExpressionType.Lambda
                ? program.Ops[0].ChildIndex ?? -1
                : 0;
            if (rootIndex >= 0 && program.Ops[rootIndex].NodeType == ExpressionType.Call
                && program.Ops[rootIndex].Symbol is MethodInfo aggregateMethod
                && InMemoryAggregates.IsAggregate(aggregateMethod.Name))
            {
                var callOp = program.Ops[rootIndex];
                var operands = callOp.CallOperands ?? [];
                var firstArg = callOp.HasCallReceiver && operands.Length > 1 ? operands[1] : operands.Length > 0 ? operands[0] : -1;
                if (firstArg >= 0)
                {
                    var first = program.Ops[firstArg];
                    if (first.NodeType is ExpressionType.NewArrayInit or ExpressionType.NewArrayBounds
                        && first.ArrayElements is { Length: 1 } single)
                    {
                        aggregate = (aggregateMethod.Name, program, single[0]);
                    }
                    else if (!(first.NodeType is ExpressionType.NewArrayInit or ExpressionType.NewArrayBounds) || first.ArrayElements is not { Length: 0 })
                    {
                        aggregate = (aggregateMethod.Name, program, firstArg);
                    }
                    else
                    {
                        aggregate = (aggregateMethod.Name, program, -1);
                    }
                }
            }
        }

        Func<object, object[]?, bool>? condition = conditionProgram is null
            ? null
            : (row, parameters) => InMemoryIrInterpreter.EvalBool(
                conditionProgram,
                InMemoryIrInterpreter.NewEnv(analysis, row, context, parameters: parameters));

        return new InMemoryIrState
        {
            Analysis = analysis,
            ConditionProgram = conditionProgram,
            ConditionRawOnly = conditionRawOnly,
            Condition = condition,
            Map = map,
            MapPrograms = mapPrograms,
            MapSelectList = mapSelectList,
            GroupKeyPrograms = groupKeyPrograms,
            HavingProgram = havingProgram,
            Aggregate = aggregate,
        };
    }

    private static InMemoryPreparedQueryCommand<TResult> GetCacheEntry<TResult>(InMemoryDataContext context, QueryCommand<TResult> queryCommand, CancellationToken cancellationToken)
    {
        return (InMemoryPreparedQueryCommand<TResult>)GetPreparedQueryCommand(context, queryCommand, false, true, PreparedCommandCache.Connection, cancellationToken);
    }

    public static CreateEnumeratorDelegate<TResult> BuildCreateEnumeratorDelegate<TResult>(InMemoryDataContext context, QueryCommand<TResult> queryCommand, CancellationToken cancellationToken)
    {
        if (queryCommand.LimitBy is not null)
            throw new NotSupportedException("The LIMIT BY clause is not supported by the in-memory provider.");

        if (queryCommand.DistinctOn is not null)
            throw new NotSupportedException("The DISTINCT ON clause is not supported by the in-memory provider.");

        if (queryCommand.TableSample is not null)
            throw new NotSupportedException("The TABLESAMPLE modifier is not supported by the in-memory provider.");

        if (queryCommand.Temporal is not null)
            throw new NotSupportedException("The FOR SYSTEM_TIME clause is not supported by the in-memory provider.");

        if (queryCommand.RowLock is not null)
            throw new NotSupportedException("The FOR UPDATE/FOR SHARE clause is not supported by the in-memory provider.");

        // A source-only lock (RowLock == null) must not bypass the restriction: the in-memory provider has
        // no row-lock concept at all.
        if (queryCommand.SourceLockClause is not null || HasJoinSourceLock(queryCommand))
            throw new NotSupportedException("Source-level row locking (FOR UPDATE OF/FOR SHARE OF) is not supported by the in-memory provider.");

        if (queryCommand.Paging.HasWithTies)
            throw new NotSupportedException("The WITH TIES page modifier is not supported by the in-memory provider.");

        if (queryCommand.Final || queryCommand.SampleRatio is not null || queryCommand.Settings is { Count: > 0 })
            throw new NotSupportedException("The FINAL/SAMPLE/SETTINGS query modifiers are not supported by the in-memory provider.");

        if (queryCommand.TablesInScopeHints is { Count: > 0 }
            || queryCommand.TableHints is { Count: > 0 }
            || queryCommand.From?.SubQueryHint is not null
            || HasJoinHint(queryCommand))
            throw new NotSupportedException("Table/join/subquery/tables-in-scope hints are not supported by the in-memory provider.");

        if (queryCommand.PreWhere is not null)
            throw new NotSupportedException("The PREWHERE clause is not supported by the in-memory provider.");

        if (queryCommand.ArrayJoinExpressions is { Count: > 0 })
            throw new NotSupportedException("The ARRAY JOIN clause is not supported by the in-memory provider.");

        if (queryCommand.From?.TableFunction is not null)
            throw new NotSupportedException("Table-valued function sources are not supported by the in-memory provider.");

        if (queryCommand.From?.Pivot is not null)
            throw new NotSupportedException("The PIVOT/UNPIVOT source construct is not supported by the in-memory provider.");

        if (queryCommand.From?.LinqSource is { } linqSource)
            return InMemoryLinqSource.BuildLinqSourceDelegate<TResult>(linqSource, context, InMemoryDataContext.miApplySelectMany, InMemoryDataContext.miApplyGroupJoin, InMemoryDataContext.miCreateEnumeratorAdapter);

        // A set operation over a derived source must take the generic factory below, whose
        // CreateEnumerator routes on UnionQuery first, only when a keyed set operation (#510) is
        // involved — in this command's own chain or inside the derived source: the derived-source
        // delegate would execute only the left operand and silently drop the keyed operation. A
        // purely unkeyed operation over a derived source keeps the pre-existing derived-source
        // behaviour unchanged.
        if (queryCommand.From?.SubQuery is not null && !InvolvesKeyedSetOperation(queryCommand))
        {
            if (!string.IsNullOrEmpty(queryCommand.From.Table))
                throw new DataContextException("Cannot use table as source for in-memory provider");

            var subQuery = queryCommand.From.SubQuery;
            var subQueryType = subQuery.GetType();
            if (!subQueryType.IsGenericType)
                throw new DataContextException("Cannot use table as source for in-memory provider");

            var resultType = subQueryType.GenericTypeArguments[0];

            //var delPayload = subQuery.GetOrAddPayload(() =>
            //{

            // Direct delegate (issue #551 ADJ-ENUM): subquery enumeration is a plain generic
            // call chain, dispatched through a closed generic helper at preparation time.
            var helper = typeof(InMemoryQueryBuilder).GetMethod(nameof(CreateSubQueryEnumerator), BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(typeof(TResult), resultType);
            CreateEnumeratorDelegate<TResult> del = (cmd, prepared, p, ct) =>
                (IAsyncEnumerator<TResult>)InvokeUnwrapped(helper, [context, cmd, prepared, p, ct])!;
            return del;
        }
        else
        {
            // var delPayload = queryCommand.GetOrAddPayload(() =>
            // {

            var @this = Expression.Constant(context);
            var p1 = Expression.Parameter(typeof(QueryCommand<TResult>));
            var p2 = Expression.Parameter(typeof(InMemoryPreparedQueryCommand<TResult>));
            var p3 = Expression.Parameter(typeof(CancellationToken));
            var p4 = Expression.Parameter(typeof(object[]));
            var callExp = Expression.Call(@this, InMemoryDataContext.miCreateEnumerator.MakeGenericMethod(typeof(TResult), queryCommand.EntityType!),
                p1, p2, p4, p3
            );

            var key = new ExpressionKey(callExp, queryCommand);
            CreateEnumeratorDelegate<TResult> factory;
            if (!context.ExpressionsCache.TryGetValue(key, out var d))
            {
                // Direct delegate (issue #551 ADJ-ENUM), cached under the same key as before.
                var enumeratorMethod = GetMethod(nameof(CreateEnumeratorDirect)).MakeGenericMethod(typeof(TResult), queryCommand.EntityType!);
                factory = (cmd, prepared, p, ct) => (IAsyncEnumerator<TResult>)InvokeUnwrapped(enumeratorMethod, [context, cmd, prepared, p, ct])!;
                context.ExpressionsCache[key] = factory;
            }
            else
                factory = (CreateEnumeratorDelegate<TResult>)d;

            return factory;
        }
    }

    /// <summary>
    /// Whether routing <paramref name="queryCommand"/> through the generic set-operation factory
    /// is required by a keyed set operation (#510): the command carries a set operation and a
    /// keyed node appears in its own union chain or inside its derived source's chain.
    /// </summary>
    private static bool InvolvesKeyedSetOperation(QueryCommand queryCommand)
        => queryCommand.UnionQuery is not null
            && (ContainsKeyedSetOperation(queryCommand) || ContainsKeyedSetOperation(queryCommand.From?.SubQuery));

    private static bool ContainsKeyedSetOperation(QueryCommand? command)
    {
        for (var current = command; current is not null; current = current.UnionQuery)
        {
            if (current.UnionQuery is not null
                && current.UnionType is UnionType.UnionBy or UnionType.IntersectBy or UnionType.ExceptBy)
                return true;
        }

        return false;
    }

    public static IAsyncEnumerator<TResult> CreateAsyncEnumerator<TResult>(InMemoryDataContext context, QueryCommand<TResult> queryCommand, object[]? @params, CancellationToken cancellationToken)
    {
        var cacheEntry = GetCacheEntry(context, queryCommand, cancellationToken);
        var enumerator = cacheEntry.CreateEnumerator(cacheEntry.QueryCommand, cacheEntry, @params, cancellationToken)!;
        return InMemoryPaging.Apply(enumerator, cacheEntry.QueryCommand.Paging);
    }

    public static IAsyncEnumerator<TResult> CreateEnumerator<TResult, TEntity>(InMemoryDataContext context, QueryCommand<TResult> queryCommand, InMemoryPreparedQueryCommand<TResult> cacheEntry, object[] @params, CancellationToken cancellationToken)
    {
        if (queryCommand.UnionQuery is not null)
            return InMemorySetOperations.CreateSetOperationEnumerator(context, queryCommand, @params, cancellationToken);

        if (cacheEntry.Resolver is not null)
            return cacheEntry.Resolver(@params);

        object? v = null;

        IEnumerable<TEntity>? data = cacheEntry.Data as IEnumerable<TEntity>;
        if (data is not null)
            goto next;

        if (cacheEntry.Data is not IAsyncEnumerable<TEntity> asyncData)
        {
            if (!context.Data.TryGetValue(typeof(TEntity), out v) || v is not IAsyncEnumerable<TEntity> av)
                goto next;

            asyncData = av;
        }

        cacheEntry.Data = asyncData;
        if (InMemoryGrouping.TryGetAggregate(queryCommand, out var asyncAggregateName, out _, out _))
            throw new NotSupportedException($"Aggregate '{asyncAggregateName}' over an async source is not supported by the in-memory provider.");
        if (queryCommand.GroupBy is not null)
            throw new NotSupportedException("GroupBy over an async source is not supported by the in-memory provider.");
        return CreateEnumeratorAdapter(context, queryCommand, cacheEntry, asyncData.GetAsyncEnumerator(cancellationToken), @params);

    next:
        {

            if (queryCommand.Joins is { Length: > 0 } && !typeof(TEntity).IsAssignableTo(typeof(IProjection)))
                throw new NotSupportedException($"The {queryCommand.Joins[0].JoinType} join is not supported by the in-memory provider.");

            if (queryCommand.Joins?.Length > 0 && typeof(TEntity).IsAssignableTo(typeof(IProjection)))
            {
                // A generated alias projection exposes Buyer/Approver-like members that the engine's
                // Projection<T1..Tn> materializer cannot fill. Refuse it explicitly instead of failing
                // later with an InvalidCastException when the built projection is cast to TEntity.
                if (typeof(TEntity).HasJoinSlotMembers())
                    throw new NotSupportedException(
                        "Named alias join projections are not supported by the in-memory provider; run the query against a SQL provider.");

                var dim = 2;
                object? joinResult = null;
                Type? firstType = null;
                for (var idx = 0; idx < queryCommand.Joins.Length; idx++)
                {
                    var join = queryCommand.Joins[idx];

                    firstType ??= join.JoinCondition?.Parameters[0].Type ?? typeof(TEntity).GetGenericArguments()[0];
                    var secondType = join.JoinCondition?.Parameters[1].Type ?? join.EntityType
                        ?? throw new NotSupportedException($"A {join.JoinType} join requires a join condition or an entity type");

                    var prjType = InMemoryProjectionFactory.CreateProjectionType(firstType, secondType, dim);

                    var @this = Expression.Constant(context);
                    var p1 = Expression.Parameter(typeof(QueryCommand));
                    var p2 = Expression.Parameter(typeof(object));
                    var p3 = Expression.Parameter(typeof(JoinExpression));
                    var p4 = Expression.Parameter(typeof(int));
                    var callExp = Expression.Call(@this, InMemoryDataContext.miLoopJoin.MakeGenericMethod(firstType, secondType, prjType),
                        p1,
                        Expression.Convert(p2, typeof(IEnumerable<>).MakeGenericType(firstType)),
                        p3,
                        p4
                    );
                    var key = new ExpressionKey(callExp, queryCommand);
                    if (!context.ExpressionsCache.TryGetValue(key, out var del))
                    {
                        // Direct dispatch (issue #551 ADJ-ENUM): a closed generic helper invoked
                        // through a cached invoker instance; no Expression.Compile wrapper.
                        var loopMethod = typeof(InMemoryQueryBuilder).GetMethod(nameof(LoopJoinCall), BindingFlags.NonPublic | BindingFlags.Static)!
                            .MakeGenericMethod(firstType, secondType, prjType);
                        var d = new LoopJoinInvoker(context, loopMethod).Invoke;
                        context.ExpressionsCache[key] = d;
                        del = d;
                    }

                    joinResult = ((Func<QueryCommand, object?, JoinExpression, int, object>)del)(queryCommand, joinResult, join, dim);

                    firstType = prjType;

                    dim++;
                }

                data = (IEnumerable<TEntity>)joinResult!;
            }
            else if (data is null)
            {
                if (v is not IEnumerable<TEntity> ev)
                    ev = Array.Empty<TEntity>();

                data = ev;
            }

            // #148-B R2.1: a many-to-many collection counts only the junction rows whose mapped child
            // exists. The in-memory provider applies this as a source filter (it cannot nest a child-key
            // subquery in a correlated subcommand's condition); the child key set is read from the
            // current context data once per enumerator, so the descriptor is never baked into a plan.
            if (queryCommand.JunctionChildFilter is { } junctionChildFilter)
                data = ApplyJunctionChildFilter(context, data!, junctionChildFilter);

            // Gates read the Roots snapshot (issue #551 strip): authored GroupBy/Sorting fields
            // on the command may be stripped after preparation without losing the clause.
            var dispatchAnalysis = queryCommand.EnsureAnalysis();
            if (queryCommand.GroupBy is not null || dispatchAnalysis.GroupingKeyCursors.Length > 0)
                return InMemoryGrouping.CreateGroupedEnumerator<TResult, TEntity>(context, queryCommand, cacheEntry, data!, @params);

            if (queryCommand.Sorting is not null || dispatchAnalysis.SortingCursors.Length > 0)
            {
                data = InMemoryOrdering.ApplyOrdering(context, data, queryCommand, context.SortingSelectorCache);
            }
            cacheEntry.Data = data;

            if (cacheEntry.IrState?.Aggregate is { } irAggregate)
            {
                var foldedValues = new List<object?>();
                foreach (var row in data!)
                {
                    var boxed = (object)row!;
                    if (cacheEntry.IrState.Condition is { } irCondition && !irCondition(boxed, @params))
                        continue;
                    foldedValues.Add(irAggregate.SelectorIndex < 0
                        ? boxed
                        : InMemoryIrInterpreter.Eval(irAggregate.Program, irAggregate.SelectorIndex,
                            InMemoryIrInterpreter.NewEnv(cacheEntry.IrState.Analysis, boxed, context, parameters: @params)));
                }

                var folded = InMemoryIrInterpreter.FoldAggregate(irAggregate.Name, foldedValues);
                return new InMemoryScalarEnumerator<TResult>((TResult)InMemoryIrInterpreter.ConvertValue(folded, typeof(TResult))!);
            }

            if (cacheEntry.IrState is null && InMemoryGrouping.TryGetAggregate(queryCommand, out var aggregateName, out var aggregateParam, out var aggregateBody))
            {
                if (cacheEntry.CompiledQuery is not InMemoryCompiledQuery<TResult, TEntity> aggregateCompiled)
                {
                    aggregateCompiled = (InMemoryCompiledQuery<TResult, TEntity>)CreateCompiledQuery<TResult, TEntity>(context, queryCommand);
                    cacheEntry.CompiledQuery = aggregateCompiled;
                }

                // Aggregates must see the same filtered rows as the mapped path: apply WHERE before
                // folding, otherwise Count/Sum/... would include rows the query excludes.
                var aggregatePredicate = aggregateCompiled.ConditionDirect;
                if (aggregateCompiled.ConditionFactory is not null && @params is not null)
                    aggregatePredicate = aggregateCompiled.ConditionFactory(@params);

                var aggregateSource = aggregatePredicate is null ? data! : data!.Where(aggregatePredicate);

                var aggregateValueType = aggregateBody?.Type ?? typeof(object);
                var aggregateSelector = InMemoryGrouping.GetAggregateSelectorCore<TEntity>(context, aggregateBody, aggregateParam, aggregateValueType, queryCommand, context.AggregateSelectorCache);
                var aggregateValue = InMemoryAggregates.Compute(aggregateSource, aggregateName!, aggregateSelector, new AggregateTypeInfo(typeof(TEntity), typeof(TResult), aggregateValueType));

                return new InMemoryScalarEnumerator<TResult>((TResult)aggregateValue!);
            }

            if (cacheEntry.IrState is { } irEnumeratorState)
            {
                return new InMemoryIrEnumerator<TResult>(
                    data!.Cast<object>(),
                    irEnumeratorState.Condition,
                    irEnumeratorState.Map,
                    @params,
                    queryCommand.IsDistinct,
                    cancellationToken);
            }

            if (cacheEntry.Enumerator is not InMemoryEnumerator<TResult, TEntity> enumerator)
            {
                if (cacheEntry.CompiledQuery is not InMemoryCompiledQuery<TResult, TEntity> compiledQuery)
                {
                    compiledQuery = (InMemoryCompiledQuery<TResult, TEntity>)CreateCompiledQuery<TResult, TEntity>(context, queryCommand);
                    cacheEntry.CompiledQuery = compiledQuery;
                }

                enumerator = new InMemoryEnumerator<TResult, TEntity>(compiledQuery, cancellationToken, queryCommand.IsDistinct);
                enumerator.Init(data!, @params);
                cacheEntry.Enumerator = enumerator;
            }
            else
            {
                enumerator.Init(data!, @params);
            }

            // The compiled plan does not change between calls, so cache a resolver that only
            // re-initialises the enumerator with new parameter values.
            var resolvedEnumerator = enumerator;
            var resolvedData = data!;
            cacheEntry.Resolver = p => { resolvedEnumerator.Init(resolvedData, p); return resolvedEnumerator; };

            return enumerator;
        }
    }

    public static IAsyncEnumerator<TResult> CreateEnumeratorAdapter<TResult, TEntity>(InMemoryDataContext context, QueryCommand<TResult> queryCommand, InMemoryPreparedQueryCommand<TResult> cacheEntry, IAsyncEnumerator<TEntity> enumerator, object[]? @params)
    {
        if (queryCommand.Joins is { Length: > 0 } && !typeof(TEntity).IsAssignableTo(typeof(IProjection)))
            throw new NotSupportedException($"The {queryCommand.Joins[0].JoinType} join is not supported by the in-memory provider.");

        if (queryCommand.Joins?.Length > 0 && typeof(TEntity).IsAssignableTo(typeof(IProjection)))
        {
            throw new NotImplementedException("joins");
        }

        if (cacheEntry.IrState is { } adapterState)
        {
            if (adapterState.Aggregate is { } adapterAggregate)
            {
                if (enumerator is not IEnumerator<TEntity> syncAdapter)
                    throw new NotSupportedException($"Aggregate '{adapterAggregate.Name}' over an async subquery is not supported by the in-memory provider.");

                var foldedValues = new List<object?>();
                try
                {
                    while (syncAdapter.MoveNext())
                    {
                        var boxed = (object)syncAdapter.Current!;
                        if (adapterState.Condition is { } adapterCondition && !adapterCondition(boxed, null))
                            continue;
                        foldedValues.Add(adapterAggregate.SelectorIndex < 0
                            ? boxed
                            : InMemoryIrInterpreter.Eval(adapterAggregate.Program, adapterAggregate.SelectorIndex,
                                InMemoryIrInterpreter.NewEnv(adapterState.Analysis, boxed, context)));
                    }
                }
                finally
                {
                    (syncAdapter as IDisposable)?.Dispose();
                }

                var folded = InMemoryIrInterpreter.FoldAggregate(adapterAggregate.Name, foldedValues);
                return new InMemoryScalarEnumerator<TResult>((TResult)InMemoryIrInterpreter.ConvertValue(folded, typeof(TResult))!);
            }

            return new InMemoryIrAdapterEnumerator<TResult, TEntity>(
                enumerator,
                adapterState.Condition,
                adapterState.Map,
                null,
                queryCommand.IsDistinct);
        }

        if (cacheEntry.CompiledQuery is not InMemoryCompiledQuery<TResult, TEntity> compiledQuery)
        {
            compiledQuery = (InMemoryCompiledQuery<TResult, TEntity>)CreateCompiledQuery<TResult, TEntity>(context, queryCommand);
            cacheEntry.CompiledQuery = compiledQuery;
        }

        if (queryCommand.GroupBy is not null)
        {
            var rows = new List<TEntity>();
            InMemoryLinqSource.Materialize(enumerator, rows);
            return InMemoryGrouping.CreateGroupedEnumerator(context, queryCommand, cacheEntry, rows, @params);
        }

        // An aggregate over a subquery (for example ctx.From(cmd).Count()) is not a per-row map: fold
        // the buffered subquery rows instead. Only a buffered subquery can be folded synchronously.
        if (InMemoryGrouping.TryGetAggregate(queryCommand, out var aggregateName, out var aggregateParam, out var aggregateBody))
        {
            if (enumerator is not IEnumerator<TEntity> sync)
                throw new NotSupportedException($"Aggregate '{aggregateName}' over an async subquery is not supported by the in-memory provider.");

            var rows = new List<TEntity>();
            try
            {
                while (sync.MoveNext()) rows.Add(sync.Current);
            }
            finally
            {
                (sync as IDisposable)?.Dispose();
            }

            if (compiledQuery.ConditionDirect is not null)
                rows = rows.Where(compiledQuery.ConditionDirect).ToList();

            var aggregateValueType = aggregateBody?.Type ?? typeof(object);
            var aggregateSelector = InMemoryGrouping.GetAggregateSelectorCore<TEntity>(context, aggregateBody, aggregateParam, aggregateValueType, queryCommand, context.AggregateSelectorCache);
            var aggregateValue = InMemoryAggregates.Compute(rows, aggregateName!, aggregateSelector, new AggregateTypeInfo(typeof(TEntity), typeof(TResult), aggregateValueType));

            return new InMemoryScalarEnumerator<TResult>((TResult)aggregateValue!);
        }

        if (queryCommand.Sorting is { Length: > 0 })
            enumerator = InMemoryOrdering.OrderEnumerator(context, enumerator, queryCommand);

        return new InMemoryEnumeratorAdapter<TResult, TEntity>(compiledQuery, enumerator, queryCommand.IsDistinct);
    }

    public static PreparedQueryCommand<TResult, TEntity> CreateCompiledQuery<TResult, TEntity>(InMemoryDataContext context, QueryCommand<TResult> query)
    {
        Func<TEntity, object[]?, bool>? conditionDelegate = null;
        Func<object[]?, Func<TEntity, bool>>? conditionFactory = null;
        Func<TEntity, bool>? conditionDirect = null;

        // IR interpretation path (issue #551): the packed WHERE root is decoded once at
        // preparation and evaluated per row; the authored condition tree and compiled delegates
        // are not consulted. Entry is gated on the analysis role cursor (Roots snapshot), not
        // on the authored PreparedCondition field, so stripping authored trees after
        // preparation still executes (fresh miss, OQ-551-2). Correlated outer conditions keep
        // the rewrite+compile path (counted fallback): their packed roots contain
        // captured-command members the decoder refuses by design. A correlated inner clone's
        // adopted packed root still carries OuterRefMarker operands; its effective (already
        // rewritten to Parameter placeholders) condition is packed instead and bound from the
        // per-row outer values.
        var analysis = query.EnsureAnalysis();
        Expression<Func<TEntity, bool>>? condition = query.PreparedCondition as Expression<Func<TEntity, bool>>;
        if (condition is not null && InMemoryCorrelatedSubqueryRewriter.IsNeeded(query))
            condition = (Expression<Func<TEntity, bool>>)new InMemoryCorrelatedSubqueryRewriter(context, query).Rewrite(condition);

        InMemoryIrInterpreter.Program? irProgram = null;
        var irRawOnly = false;
        if (analysis.WhereCursor is { } whereCursor
            && InMemoryIrInterpreter.TryBuildFromCursor(analysis, whereCursor, out var cursorProgram))
        {
            var hasOuterMarkers = cursorProgram!.Ops.Any(operation =>
                operation.NodeType == ExpressionType.New && operation.ResultType.Name == "OuterRefMarker");
            if (hasOuterMarkers)
            {
                // Correlated inner clone: the adopted packed root carries OuterRefMarker
                // operands; bind them from the per-row outer values (execution @params)
                // through the factory delegate (never the direct delegate).
                irProgram = cursorProgram;
                irRawOnly = true;
            }
            else if (!InMemoryCorrelatedSubqueryRewriter.IsNeeded(query)
                || cursorProgram!.SubqueriesByOp is { Count: > 0 })
            {
                // Correlated terminals (exists/in/scalar) resolve through the referenced-query
                // annotation and the correlated plan; the legacy rewrite is only the fallback
                // when no subquery annotation exists.
                irProgram = cursorProgram;
            }
        }

        if (irProgram is not null)
        {
            conditionDelegate = (entity, parameters) => InMemoryIrInterpreter.EvalBool(
                irProgram,
                InMemoryIrInterpreter.NewEnv(analysis, entity, context, parameters: parameters));
            // The enumerator's List/Array fast paths consume only typed predicates, and the
            // raw delegate only with a non-null parameter array: positional programs also get
            // the factory; parameter-free programs also get the direct delegate so the
            // predicate is never skipped (captures are read from IR slots, not @params).
            if (!irRawOnly && !irProgram.Ops.Any(operation => operation.Operand.Kind == IrOperandKind.PositionalParameter))
            {
                conditionDirect = entity => InMemoryIrInterpreter.EvalBool(
                    irProgram,
                    InMemoryIrInterpreter.NewEnv(analysis, entity, context));
            }
            else
            {
                conditionFactory = parameters => entity => InMemoryIrInterpreter.EvalBool(
                    irProgram,
                    InMemoryIrInterpreter.NewEnv(analysis, entity, context, parameters: parameters));
            }
        }
        else if (condition is not null)
        {
            if (analysis.WhereCursor is not null)
                InMemoryIrFallbackCounters.Increment("filter");
            var key = new ExpressionKey(condition, query);
            if (!context.ExpressionsCache.TryGetValue(key, out var d))
            {
                var bindParam = Expression.Parameter(typeof(object[]));
                var replaceParam = new ParameterBinderVisitor(bindParam);
                var lambda = (LambdaExpression)replaceParam.Visit(condition)!;

                var @params = new List<ParameterExpression>(lambda.Parameters) { bindParam };
                conditionDelegate = Expression.Lambda<Func<TEntity, object[]?, bool>>(lambda.Body, @params).Compile();
                context.ExpressionsCache[key] = conditionDelegate;
            }
            else
                conditionDelegate = (Func<TEntity, object[]?, bool>?)d;

            (conditionFactory, conditionDirect) = InMemoryConditionFactory.GetConditionPredicates(context, query, condition, context.ConditionFactoryCache, context.ConditionDirectCache);
        }

        return new InMemoryCompiledQuery<TResult, TEntity>(context.GetMap<TResult, TEntity>(query), conditionDelegate, conditionFactory, conditionDirect);
    }

    private static object? InvokeUnwrapped(MethodInfo method, object?[] args)
    {
        try
        {
            return method.Invoke(null, args);
        }
        catch (System.Reflection.TargetInvocationException tie) when (tie.InnerException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(tie.InnerException).Throw();
            throw;
        }
    }

    private static MethodInfo GetMethod(string name)
        => typeof(InMemoryQueryBuilder).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!;

    private static object CreateCompiledQueryDirect<TResult, TEntity>(InMemoryDataContext context, QueryCommand<TResult> cmd)
        => context.GetCompiledQuery<TResult, TEntity>(cmd);

    private static IAsyncEnumerator<TResult> CreateEnumeratorDirect<TResult, TEntity>(
        InMemoryDataContext context, QueryCommand<TResult> cmd, InMemoryPreparedQueryCommand<TResult> prepared, object[]? @params, CancellationToken cancellationToken)
        => context.CreateEnumeratorForBuilder<TResult, TEntity>(cmd, prepared, @params!, cancellationToken);

    // Object-row core for the interpreter path (issue #551): sync in-memory sources only, no
    // runtime generic dispatch — joins go through the existing reflective invoker (rooted
    // instantiations), grouping/sorting/aggregation evaluate decoded programs over boxed rows.
    // Returns null for async sources (legacy generic path handles them, AOT boundary).
    private static IAsyncEnumerator<TResult>? CreateIrEnumeratorCore<TResult>(
        InMemoryDataContext context,
        QueryCommand<TResult> queryCommand,
        InMemoryPreparedQueryCommand<TResult> cacheEntry,
        object[]? @params,
        CancellationToken cancellationToken)
    {
        if (cacheEntry.IrState is not { } state)
            return null;
        // Correlated ORDER BY keeps the legacy dispatch: its selector rewrite is typed over
        // the entity parameter and cannot rebind onto the object-row core.
        if (state.Analysis.SortingCursors.Length > 0
            && InMemoryCorrelatedSubqueryRewriter.IsNeeded(queryCommand))
            return null;
        // Subquery/LINQ sources and CTE bodies keep the legacy dispatch (their execution
        // shapes are not single-source row streams); set operations dispatch directly.
        if (queryCommand.From?.SubQuery is not null
            || queryCommand.From?.LinqSource is not null
            || queryCommand.Ctes is { Count: > 0 })
            return null;

        if (queryCommand.UnionQuery is not null)
            return InMemorySetOperations.CreateSetOperationEnumerator(context, queryCommand, @params, cancellationToken);
        var entityType = queryCommand.EntityType!;
        if (!context.Data.TryGetValue(entityType, out var stored) || stored is not IEnumerable)
            return null;

        var data = ((IEnumerable)stored).Cast<object>().ToList();

        if (queryCommand.Joins is { Length: > 0 })
        {
            var dim = 2;
            object? joinResult = null;
            Type? firstType = null;
            foreach (var join in queryCommand.Joins)
            {
                firstType ??= join.JoinCondition?.Parameters[0].Type ?? entityType.GetGenericArguments()[0];
                var secondType = join.JoinCondition?.Parameters[1].Type ?? join.EntityType
                    ?? throw new NotSupportedException($"A {join.JoinType} join requires a join condition or an entity type");
                var prjType = InMemoryProjectionFactory.CreateProjectionType(firstType, secondType, dim);
                var loopMethod = GetMethod(nameof(LoopJoinCall)).MakeGenericMethod(firstType, secondType, prjType);
                joinResult = InvokeUnwrapped(loopMethod, [context, queryCommand, joinResult, join, dim]);
                data = ((IEnumerable)joinResult!).Cast<object>().ToList();
                firstType = prjType;
                dim++;
            }
        }

        if (queryCommand.JunctionChildFilter is { } junctionFilter)
        {
            var childKeys = new HashSet<object?>();
            if (context.Data.TryGetValue(junctionFilter.ChildType, out var childData) && childData is IEnumerable children)
            {
                foreach (var child in children)
                    childKeys.Add(junctionFilter.ChildKey.GetValue(child));
            }
            data = data.Where(row =>
            {
                var key = junctionFilter.JunctionForeignKey.GetValue(row);
                return key is not null && childKeys.Contains(key);
            }).ToList();
        }

        var analysis = state.Analysis;
        if (state.GroupKeyPrograms is not null)
            return InMemoryGrouping.CreateGroupedEnumerator<TResult, object>(context, queryCommand, cacheEntry, data, @params);

        if (analysis.SortingCursors.Length > 0)
            data = InMemoryOrdering.ApplyOrdering(context, data, queryCommand, context.SortingSelectorCache).Cast<object>().ToList();

        if (state.Aggregate is { } aggregate)
        {
            var values = new List<object?>();
            foreach (var row in data)
            {
                if (state.Condition is { } condition && !condition(row, @params))
                    continue;
                values.Add(aggregate.SelectorIndex < 0
                    ? row
                    : InMemoryIrInterpreter.Eval(aggregate.Program, aggregate.SelectorIndex,
                        InMemoryIrInterpreter.NewEnv(analysis, row, context, parameters: @params)));
            }
            var folded = InMemoryIrInterpreter.FoldAggregate(aggregate.Name, values);
            return new InMemoryScalarEnumerator<TResult>((TResult)InMemoryIrInterpreter.ConvertValue(folded, typeof(TResult))!);
        }

        return new InMemoryIrEnumerator<TResult>(
            data,
            state.Condition,
            state.Map,
            @params,
            queryCommand.IsDistinct,
            cancellationToken);
    }

    private sealed class LoopJoinInvoker(InMemoryDataContext context, MethodInfo method)
    {
        internal object Invoke(QueryCommand cmd, object? left, JoinExpression join, int dim)
            => InvokeUnwrapped(method, [context, cmd, left, join, dim])!;
    }

    private static object LoopJoinCall<TLeft, TRight, TResult>(
        InMemoryDataContext context, QueryCommand cmd, object? left, JoinExpression join, int dim)
        => context.LoopJoinForBuilder<TLeft, TRight, TResult>(cmd, (IEnumerable<TLeft>?)left, join, dim);

    private static IAsyncEnumerator<TResult> CreateSubQueryEnumerator<TResult, TSub>(
        InMemoryDataContext context, QueryCommand<TResult> queryCommand, InMemoryPreparedQueryCommand<TResult> prepared, object[]? @params, CancellationToken cancellationToken)
    {
        var subQuery = (QueryCommand<TSub>)(object)queryCommand.FromQuery!;
        var enumerator = context.CreateAsyncEnumeratorForBuilder(subQuery, @params, cancellationToken);
        return CreateEnumeratorAdapter(context, queryCommand, prepared, enumerator, @params);
    }

    private static IEnumerable<TEntity> ApplyJunctionChildFilter<TEntity>(InMemoryDataContext context, IEnumerable<TEntity> data, JunctionChildFilter filter)
    {
        // #148-B R2.1: keep only the junction rows whose mapped child key exists in the registered child
        // data. The key set is read once per enumerator from the live context data, so a later WithData is
        // observed and no data is baked into the compiled plan.
        var childKeys = new HashSet<object?>();
        if (context.Data.TryGetValue(filter.ChildType, out var childData) && childData is IEnumerable children)
        {
            foreach (var child in children)
                childKeys.Add(filter.ChildKey.GetValue(child));
        }

        return data.Where(entity =>
        {
            var key = filter.JunctionForeignKey.GetValue(entity);
            return key is not null && childKeys.Contains(key);
        });
    }

    private static bool HasRawSqlJoin(QueryCommand queryCommand)
    {
        var joins = queryCommand.Joins;
        if (joins is null)
            return false;

        for (var i = 0; i < joins.Length; i++)
        {
            if (joins[i].From?.RawSqlSource is not null)
                return true;
        }

        return false;
    }

    private static bool HasJoinHint(QueryCommand queryCommand)
    {
        var joins = queryCommand.Joins;
        if (joins is null)
            return false;

        for (var i = 0; i < joins.Length; i++)
        {
            if (joins[i].JoinHint is not null || joins[i].TableHints is { Count: > 0 })
                return true;
        }

        return false;
    }

    private static bool HasJoinSourceLock(QueryCommand queryCommand)
    {
        var joins = queryCommand.Joins;
        if (joins is null)
            return false;

        for (var i = 0; i < joins.Length; i++)
        {
            if (joins[i].From.SourceLock is not null)
                return true;
        }

        return false;
    }
}
