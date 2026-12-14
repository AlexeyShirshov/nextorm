using System.Collections;
using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

internal sealed partial class NextormQueryProvider<TEntity> : INextormQueryProvider
{
    private static readonly MethodInfo SelectDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.Select(rows, row => row))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo WhereDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.Where(rows, row => true))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo DistinctDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.Distinct(rows))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo OrderByDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>>)
            (rows => Queryable.OrderBy(rows, row => row))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo OrderByDescendingDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>>>)
            (rows => Queryable.OrderByDescending(rows, row => row))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo ThenByDefinition =
        ((MethodCallExpression)((Expression<Func<IOrderedQueryable<TEntity>, IOrderedQueryable<TEntity>>>)
            (rows => Queryable.ThenBy(rows, row => row))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo ThenByDescendingDefinition =
        ((MethodCallExpression)((Expression<Func<IOrderedQueryable<TEntity>, IOrderedQueryable<TEntity>>>)
            (rows => Queryable.ThenByDescending(rows, row => row))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo SkipDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.Skip(rows, 1))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo TakeDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.Take(rows, 1))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo TakeRangeDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.Take(rows, Range.All))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo CountDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, int>>)
            (rows => Queryable.Count(rows))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo CountPredicateDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, int>>)
            (rows => Queryable.Count(rows, row => true))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo LongCountDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, long>>)
            (rows => Queryable.LongCount(rows))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo LongCountPredicateDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, long>>)
            (rows => Queryable.LongCount(rows, row => true))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo OfTypeDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.OfType<TEntity>(rows))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo CastDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.Cast<TEntity>(rows))).Body).Method.GetGenericMethodDefinition();

    private readonly EntityBuilder<TEntity> _source;
    private readonly QueryCommand<TEntity>? _rootCommand;

    internal NextormQueryProvider(EntityBuilder<TEntity> source)
        : this(source, null)
    {
    }

    internal NextormQueryProvider(EntityBuilder<TEntity> source, QueryCommand<TEntity>? command)
    {
        _source = source;
        _rootCommand = command;
        Root = new RootQuery(this);
    }

    internal IQueryable<TEntity> Root { get; }

    public IQueryable CreateQuery(Expression expression)
    {
        if (IsRoot(expression))
            return Root;

        if (expression is MethodCallExpression indexCall && IsOperator(indexCall, IndexDefinition))
            return CreateIndexQueryBoxed(indexCall);

        if (_rootCommand is null && expression is MethodCallExpression filter && IsOwnedFilter(filter))
            return new RootQuery(this, filter);

        if (expression is MethodCallExpression grouping && IsGrouping(grouping))
            return CreateGrouping(grouping);

        var call = RequireCommand(expression);
        Func<MethodCallExpression, IQueryable> factory = CreateUntyped<TEntity>;
        return factory.Method.GetGenericMethodDefinition().MakeGenericMethod(GetCommandElementType(call))
            .CreateDelegate<Func<MethodCallExpression, IQueryable>>(this)(call);
    }

    public IQueryable<TResult> CreateQuery<TResult>(Expression expression)
    {
        if (IsRoot(expression) && Root is IQueryable<TResult> root)
            return root;

        if (expression is MethodCallExpression indexCall && IsOperator(indexCall, IndexDefinition))
            return CreateIndexQuery<TResult>(indexCall);

        if (_rootCommand is null && expression is MethodCallExpression filter && IsOwnedFilter(filter))
        {
            if (new RootQuery(this, filter) is IQueryable<TResult> query)
                return query;

            throw new NotSupportedException("NextORM Queryable.Where preserves the source element type.");
        }

        if (expression is MethodCallExpression grouping && IsGrouping(grouping))
        {
            if (CreateGrouping(grouping) is IQueryable<TResult> typedGrouping)
                return typedGrouping;

            throw UnsupportedShape();
        }

        return CreateCommandQuery<TResult>(RequireCommand(expression));
    }

    public object? Execute(Expression expression)
    {
        if (expression is MethodCallExpression call)
        {
            if (IsLongCount(call))
                return Execute<long>(expression);

            if (IsExistenceTerminal(call))
                return Execute<bool>(expression);

            var terminal = GetRowTerminal(call);
            if (terminal != RowTerminal.None)
                return ExecuteUntypedRow(call, terminal);

            if (IsExtremeBy(call, out var extremeIsMax, out var extremeOrDefault))
            {
                if (call.Arguments.Count == 3)
                    throw ExtremeByComparerNotSupported(call);

                return ExecuteExtremeByBoxed(call, extremeIsMax, extremeOrDefault);
            }

            if (IsAggregate(call))
                return ExecuteAggregate(call);
        }

        return Execute<int>(expression);
    }

    public TResult Execute<TResult>(Expression expression)
    {
        if (expression is MethodCallExpression call)
        {
            if (typeof(TResult) == typeof(int)
                && (IsOperator(call, CountDefinition) || IsOperator(call, CountPredicateDefinition)))
                return (TResult)(object)ExecuteCardinality(call, static source => source.Count());

            if (typeof(TResult) == typeof(long) && IsLongCount(call))
                return (TResult)(object)ExecuteCardinality(call, static source => source.LongCount());

            if (typeof(TResult) == typeof(bool) && IsExistenceTerminal(call))
                return (TResult)(object)ExecuteExistenceTerminal(call);

            var terminal = GetRowTerminal(call);
            if (terminal != RowTerminal.None && call.Type == typeof(TResult))
                return ExecuteRow<TResult>(call, terminal)!;

            if (IsExtremeBy(call, out var extremeIsMax, out var extremeOrDefault))
            {
                if (call.Arguments.Count == 3)
                    throw ExtremeByComparerNotSupported(call);

                if (call.Type == typeof(TResult)
                    || (extremeOrDefault && Nullable.GetUnderlyingType(typeof(TResult)) == call.Type))
            {
                var result = ExecuteExtremeByBoxed(call, extremeIsMax, extremeOrDefault);
                return result is null && extremeOrDefault ? default! : (TResult)result!;
            }
            }

            if (call.Type == typeof(TResult) && IsAggregate(call))
                return (TResult)ExecuteAggregate(call)!;
        }

        throw TerminalNotSupported(expression);
    }

    private static bool IsLongCount(MethodCallExpression call) =>
        IsOperator(call, LongCountDefinition) || IsOperator(call, LongCountPredicateDefinition);

    private static MethodCallExpression ApplyTerminalPredicate(MethodCallExpression call) =>
        Expression.Call(WhereDefinition.MakeGenericMethod(call.Method.GetGenericArguments()[0]),
            call.Arguments[0], call.Arguments[1]);

    private TScalar ExecuteCardinality<TScalar>(
        MethodCallExpression call,
        Func<EntityBuilder<TEntity>, TScalar> executeRoot)
    {
        Expression input = call.Arguments[0];
        if (input is MethodCallExpression grouping && IsGrouping(grouping))
        {
            var predicate = call.Arguments.Count == 2 ? (LambdaExpression)((UnaryExpression)call.Arguments[1]).Operand : null;
            return CountCommand<GroupMarker, TScalar>(TranslateGroupTerminal(grouping, predicate));
        }

        if (IsRoot(input) && _rootCommand is { } root)
        {
            var predicate = call.Arguments.Count == 2
                ? (Expression<Func<TEntity, bool>>)((UnaryExpression)call.Arguments[1]).Operand
                : null;
            return CountCommand<TEntity, TScalar>(root, predicate);
        }

        if (call.Arguments.Count == 2)
            input = ApplyTerminalPredicate(call);

        // Each outer occurrence produces exactly one buffered group, even without matches.
        if (RewriteBufferedGroupJoinTerminal(input, IsLongCount(call) ? LongCountDefinition : CountDefinition) is { } groupedCount)
            return Execute<TScalar>(groupedCount);

        if (_rootCommand is null && IsOwnedSource(input))
            return executeRoot(TranslateSource(input));

        if (input is MethodCallExpression command && IsCommand(command))
        {
            Func<MethodCallExpression, TScalar> executeProjection = ExecuteProjectionCardinality<TEntity, TScalar>;
            return executeProjection.Method.GetGenericMethodDefinition()
                .MakeGenericMethod(GetCommandElementType(command), typeof(TScalar))
                .CreateDelegate<Func<MethodCallExpression, TScalar>>(this)(command);
        }

        throw TerminalNotSupported(call);
    }

    private TScalar ExecuteProjectionCardinality<TResult, TScalar>(MethodCallExpression expression)
    {
        var command = TranslateCommand<TResult>(expression, out var isEmpty);
        if (isEmpty)
            return default!;

        return CountCommand<TResult, TScalar>(command);
    }

    private static TScalar CountCommand<TResult, TScalar>(
        QueryCommand<TResult> command, Expression<Func<TResult, bool>>? predicate = null)
    {
        // A count does not materialize rows, so a statically incompatible Cast would otherwise be
        // counted instead of failing; surface the cast failure the materializer would throw.
        if (command.IncompatibleCastFailure() is { } failure)
            throw failure;

        var context = command.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
        var source = context.From(WithoutPresentationOrder(command));
        if (predicate is not null)
            source = source.Where(predicate);

        if (typeof(TScalar) == typeof(long))
            return (TScalar)(object)source.LongCount();

        return (TScalar)(object)source.Count();
    }

    private static NotSupportedException TerminalNotSupported(Expression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return new NotSupportedException("NextORM IQueryable does not support terminal Queryable operators.");
    }

    private static MethodCallExpression RequireCommand(Expression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (expression is MethodCallExpression call && IsCommand(call))
            return call;

        throw UnsupportedShape();
    }

    private static NotSupportedException UnsupportedShape() =>
        new("NextORM IQueryable supports Queryable.Select directly on its own root "
            + "or after Queryable.Where operators on that root, optionally followed by Distinct, ordering, or paging; other shapes are not supported.");

    private static bool IsCommand(MethodCallExpression call) =>
        IsOperator(call, SelectDefinition) || IsOperator(call, SelectIndexedDefinition)
        || IsOperator(call, OfTypeDefinition) || IsOperator(call, CastDefinition)
        || IsOperator(call, IndexDefinition)
        || IsOperator(call, DistinctDefinition) || IsCountBy(call) || IsDistinctBy(call) || IsOrdering(call)
        || IsOperator(call, SkipDefinition) || IsOperator(call, TakeDefinition) || IsOperator(call, TakeRangeDefinition)
        || IsOperator(call, WhereDefinition) || IsOperator(call, WhereIndexedDefinition)
        || IsJoin(call) || IsGroupResult(call)
        || IsOperator(call, ReverseDefinition) || IsCollectionOperator(call) || IsStandaloneDefaultIfEmpty(call)
        || GetSetOperation(call) != UnionType.None;

    private static bool IsPrimaryOrdering(MethodCallExpression call) =>
        IsOperator(call, OrderByDefinition) || IsOperator(call, OrderByDescendingDefinition);

    private static bool IsSecondaryOrdering(MethodCallExpression call) =>
        IsOperator(call, ThenByDefinition) || IsOperator(call, ThenByDescendingDefinition);

    private static bool IsOrdering(MethodCallExpression call) =>
        IsPrimaryOrdering(call) || IsSecondaryOrdering(call);

    private static Type GetCommandElementType(MethodCallExpression call)
    {
        if (IsOperator(call, IndexDefinition))
            return call.Type;

        var types = call.Method.GetGenericArguments();
        if (IsOperator(call, SelectIndexedDefinition))
            return types[1];
        if (IsJoin(call) || IsOperator(call, GroupJoinDefinition))
            return types[3];
        if (IsGroupResult(call))
            return types[^1];
        if (IsCountBy(call))
            return typeof(KeyValuePair<,>).MakeGenericType(types[1], typeof(int));
        if (IsOperator(call, SelectManyResultDefinition))
            return types[2];

        // Queryable.OfType/Cast take a non-generic IQueryable and a single generic argument: the
        // selection target. The source element type rides on the input expression's type.
        if (IsOperator(call, OfTypeDefinition) || IsOperator(call, CastDefinition))
            return types[0];

        return types[IsOperator(call, SelectDefinition) || IsOperator(call, SelectManyDefinition) ? 1 : 0];
    }

    private static Type GetQueryableElementType(Type queryableType)
    {
        if (queryableType.IsGenericType)
        {
            var definition = queryableType.GetGenericTypeDefinition();
            if (definition == typeof(IQueryable<>) || definition == typeof(IOrderedQueryable<>))
                return queryableType.GetGenericArguments()[0];
        }

        throw UnsupportedShape();
    }

    private static bool IsOperator(MethodCallExpression call, MethodInfo definition) =>
        call.Method.IsGenericMethod && call.Method.GetGenericMethodDefinition() == definition;

    private bool IsRoot(Expression expression) =>
        expression is ConstantExpression root && ReferenceEquals(root.Value, Root);

    private bool IsOwnedSource(Expression expression) =>
        IsRoot(expression) || (expression is MethodCallExpression call && IsOwnedFilter(call));

    private bool IsOwnedFilter(MethodCallExpression call) =>
        IsOperator(call, WhereDefinition) && IsOwnedSource(call.Arguments[0])
        && call.Arguments[1] is UnaryExpression
            { NodeType: ExpressionType.Quote, Operand: Expression<Func<TEntity, bool>> };

    private EntityBuilder<TEntity> TranslateSource(Expression expression)
    {
        if (IsRoot(expression))
            return _source;

        if (expression is MethodCallExpression call && IsOperator(call, WhereDefinition)
            && call.Arguments[1] is UnaryExpression
                { NodeType: ExpressionType.Quote, Operand: Expression<Func<TEntity, bool>> predicate })
            return TranslateSource(call.Arguments[0]).Where(predicate);

        throw UnsupportedShape();
    }

    private IQueryable CreateUntyped<TResult>(MethodCallExpression call) => CreateCommandQuery<TResult>(call);

    private IQueryable<TResult> CreateCommandQuery<TResult>(MethodCallExpression call)
    {
        if (IsSqlGroupJoinCarrier(call) || (_source.DataProvider is not InMemoryDataContext && IsOperator(call, GroupJoinDefinition)
            && call.Arguments[4] is UnaryExpression { Operand: LambdaExpression selector } && IsGroupJoinCollectionResult(selector)))
            return new SqlGroupJoinCarrier<TResult>(this, call);

        var command = TranslateCommand<TResult>(call, out var isEmpty);
        if (IsOrdering(call))
            return new OrderedQuery<TResult>(this, call, command, isEmpty);

        return new ProjectedQuery<TResult>(this, call, command, isEmpty);
    }

    private QueryCommand<TResult> TranslateCommand<TResult>(MethodCallExpression call, out bool isEmpty)
    {
        if (_source.DataProvider is not InMemoryDataContext && !IsOperator(call, GroupJoinDefinition)
            && MoveBufferedGroupJoinOperators(call) is { } groupJoin)
        {
            isEmpty = false;
            return TranslateCollection<TResult>(groupJoin);
        }

        if (IsOperator(call, OfTypeDefinition) || IsOperator(call, CastDefinition))
            return TranslateTypeSelection<TResult>(call, out isEmpty);

        if (IsOperator(call, WhereDefinition) || IsOperator(call, WhereIndexedDefinition))
        {
            if (GetLambda(call.Arguments[1]) is { } whereLambda
                && (whereLambda.Parameters.Count == 2 || IsIndexCall(call.Arguments[0])))
                return TranslateIndexedFilter<TResult>(call, whereLambda, out isEmpty);

            return TranslateProjectedFilter<TResult>(call, out isEmpty);
        }

        if (IsCountBy(call) || IsDistinctBy(call))
            return TranslateKeyOperator<TResult>(call, out isEmpty);

        if (IsOperator(call, DistinctDefinition))
        {
            var input = TranslateCommandSource<TResult>(call.Arguments[0], out isEmpty);
            if (isEmpty)
                return input;

            if (!input.Paging.IsEmpty || input.UnionQuery is not null || input.DistinctOn is not null)
                input = WrapResult(input);

            return input.Distinct();
        }

        if (IsOrdering(call))
            return TranslateOrdering<TResult>(call, out isEmpty);

        if (IsOperator(call, ReverseDefinition))
        {
            var input = TranslateCommandSource<TResult>(call.Arguments[0], out isEmpty);
            return isEmpty ? input : ReverseOrdering(input, call.Arguments[0]);
        }

        if (IsOperator(call, SkipDefinition) || IsOperator(call, TakeDefinition))
            return TranslatePaging<TResult>(call, out isEmpty);

        if (IsOperator(call, TakeRangeDefinition) && call.Arguments[1] is ConstantExpression { Value: Range range })
        {
            if (range.Start.IsFromEnd && !range.End.IsFromEnd && range.Start.Value > 0 && range.End.Value > 0)
                return TranslateTailToHeadRange<TResult>(call.Arguments[0], range, out isEmpty);

            return TranslateCommandSource<TResult>(ExpandRange<TResult>(call.Arguments[0], range), out isEmpty);
        }

        if (IsJoin(call))
            return TranslateJoin<TResult>(call, out isEmpty);

        if (IsGroupResult(call))
        {
            isEmpty = false;
            return TranslateGroupProjection<TResult>(call, call);
        }

        if (IsCollectionOperator(call))
        {
            isEmpty = false;
            return TranslateCollection<TResult>(call);
        }

        if (IsStandaloneDefaultIfEmpty(call))
        {
            isEmpty = false;
            return TranslateDefaultIfEmpty<TResult>(call);
        }

        var setOperation = GetSetOperation(call);
        if (setOperation != UnionType.None)
        {
            if (setOperation is UnionType.UnionBy or UnionType.IntersectBy or UnionType.ExceptBy)
                return TranslateKeyedSetOperation<TResult>(call, setOperation, out isEmpty);
            return TranslateSetOperation<TResult>(call, setOperation, out isEmpty);
        }

        return TranslateProjection<TResult>(call, out isEmpty);
    }

    private QueryCommand<TResult> TranslateCommandSource<TResult>(Expression expression, out bool isEmpty)
    {
        if (IsRoot(expression) && _rootCommand is QueryCommand<TResult> command)
        {
            isEmpty = false;
            RejectBufferedGroupJoinComposition(command);
            return command;
        }

        if (_rootCommand is null && typeof(TResult) == typeof(TEntity) && IsOwnedSource(expression))
        {
            isEmpty = false;
            return (QueryCommand<TResult>)(object)TranslateSource(expression).ToCommand();
        }

        var translated = TranslateCommand<TResult>(RequireCommand(expression), out isEmpty);
        RejectBufferedGroupJoinComposition(translated);
        return translated;
    }

    private static void RejectBufferedGroupJoinComposition(QueryCommand command)
    {
        if (command.CollectionSlotCarrier is CollectionSlotCarrier group && group is IBufferedGroupJoinCarrier)
            throw new NotSupportedException(group.UnsupportedTerminal());
    }

    // List materialization for enumeration terminals (ToList/foreach) over a translated command.
    // A command carrying eager-load shape must run the declared LoadWith loaders over the materialized
    // parents: executing the parent rows alone would silently return empty collections. The loaders
    // run through the split execution path regardless of the declared mode — the mode selects the
    // builder's execution strategy, and the split loaders stitch the same graphs onto the parents the
    // translated command already filtered, ordered and paged. A collection-slot carrier only supports
    // the buffered list terminals, so it materializes through ToList() instead of the preparer's
    // streaming refusal.
    private IEnumerator<TResult> EnumerateCommand<TResult>(QueryCommand<TResult> command)
    {
        if (command.CollectionSlotCarrier is not null)
            return command.ToList().GetEnumerator();

        if (_source.JoinIntos is { Count: > 0 })
            throw new NotSupportedException(
                "NextORM JoinInto declarations are not supported through the native LINQ provider: " +
                "the provider cannot stitch JoinInto collections onto translated rows. " +
                "Execute the builder query directly, or remove the JoinInto declaration.");

        if (!command.EagerLoadShape.IsEmpty)
        {
            if (typeof(TResult) != typeof(TEntity))
                throw new NotSupportedException(
                    "NextORM LoadWith eager loading cannot be combined with a LINQ projection through " +
                    "the native provider: the projection changes the result shape the loaders stitch onto. " +
                    "Materialize the entity first, or drop the LoadWith declaration.");

            if (_source.LoadSpecs is not { Count: > 0 })
                throw new NotSupportedException(
                    "NextORM LoadWith eager loading cannot be executed through the native LINQ provider " +
                    "from a QueryCommand root: the eager-load specifications are carried by the builder, " +
                    "not by the command. Root the query in the EntityBuilder instead " +
                    "(LoadWith(...).AsQueryable()).");

            var list = command.ToList();
            EntityBuilderEagerLoading.Execute(_source, (List<TEntity>)(object)list);
            return list.GetEnumerator();
        }

        return command.ToEnumerable().GetEnumerator();
    }

    // Native Queryable.OfType/Cast map onto the engine type selection once the engine backs the shape;
    // inexpressible shapes (a narrowing derived target) surface the engine's typed refusal, never a
    // provider-side identity rewrite. The operators take a non-generic IQueryable with a single generic
    // argument (the target, == TResult); the source element type is the input expression's element
    // type, and the source command is translated in that type.
    private QueryCommand<TResult> TranslateTypeSelection<TResult>(MethodCallExpression call, out bool isEmpty)
    {
        var types = call.Method.GetGenericArguments();
        if (types.Length != 1 || types[0] != typeof(TResult))
            throw UnsupportedShape();

        var sourceType = GetQueryableElementType(call.Arguments[0].Type);
        var ofType = IsOperator(call, OfTypeDefinition);
        var translate = TranslateTypeSelectionFromSourceMethod.MakeGenericMethod(sourceType, typeof(TResult));
        var args = new object?[] { call, ofType, false };
        try
        {
            var result = (QueryCommand<TResult>)translate.Invoke(this, args)!;
            isEmpty = (bool)args[2]!;
            return result;
        }
        catch (TargetInvocationException invocation) when (invocation.InnerException is not null)
        {
            // The engine's typed refusal must reach the caller as itself, not reflection-wrapped.
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(invocation.InnerException).Throw();
            throw;
        }
    }

    private static readonly MethodInfo TranslateTypeSelectionFromSourceMethod =
        typeof(NextormQueryProvider<TEntity>).GetMethod(nameof(TranslateTypeSelectionFromSource),
            BindingFlags.NonPublic | BindingFlags.Instance)!;

    private QueryCommand<TResult> TranslateTypeSelectionFromSource<TSource, TResult>(
        MethodCallExpression call, bool ofType, out bool isEmpty)
    {
        var source = TranslateCommandSource<TSource>(call.Arguments[0], out isEmpty);
        if (isEmpty)
        {
            // The source is known to produce no rows; the selection over it is empty-valued (an
            // incompatible Cast over zero rows does not fail), so materialize the emptiness into the
            // shape instead of carrying the provider-only flag onto the selection command.
            var context = source.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
            var empty = context.From(source).Where(static _ => false).ToCommand();
            isEmpty = false;
            return ofType ? empty.OfType<TResult>() : empty.Cast<TResult>();
        }

        return ofType ? source.OfType<TResult>() : source.Cast<TResult>();
    }

    private QueryCommand<TResult> TranslateProjectedFilter<TResult>(MethodCallExpression call, out bool isEmpty)
    {
        var predicates = new Stack<Expression<Func<TResult, bool>>>();
        Expression expression = call;
        while (expression is MethodCallExpression filter && IsOperator(filter, WhereDefinition)
            && (_rootCommand is not null || !IsOwnedFilter(filter)))
        {
            if (filter.Arguments[1] is not UnaryExpression
                { NodeType: ExpressionType.Quote, Operand: Expression<Func<TResult, bool>> predicate })
                throw UnsupportedShape();

            predicates.Push(predicate);
            expression = filter.Arguments[0];
        }

        if (expression is MethodCallExpression ordered && IsOrdering(ordered))
            return TranslateCommand<TResult>(FilterBeforeOrdering(ordered, predicates), out isEmpty);

        var input = TranslateCommandSource<TResult>(expression, out isEmpty);
        if (isEmpty)
            return input;
        var source = TryDerivePreservingOrder(input, out var outputSorting);
        if (source is null)
        {
            // A filter attached directly to a mapped builder runs before its native paging.
            var rewritten = _rootCommand is null && !_source.Paging.IsEmpty
                ? null : FilterWithinProjection(expression, predicates);
            return rewritten is not null ? TranslateProjection<TResult>(rewritten, out isEmpty) : throw MissingDerivedSortKey();
        }

        foreach (var predicate in predicates)
            source = source.Where(BindNamedRowNullTests(predicate, input));

        var filtered = ReadDerived(source, input);
        filtered.SetSorting(outputSorting);
        return filtered;
    }

    private static MethodCallExpression? FilterWithinProjection<TResult>(
        Expression expression, Stack<Expression<Func<TResult, bool>>> predicates)
    {
        if (FindInlineProjection(expression) is not { } original)
            return null;

        var (select, projection, input) = original;
        var where = WhereDefinition.MakeGenericMethod(projection.Parameters[0].Type);
        foreach (var predicate in predicates)
        {
            var body = InlineProjection(predicate.Body, predicate.Parameters[0], projection.Body);
            input = Expression.Call(where, input, Expression.Quote(Expression.Lambda(body, projection.Parameters)));
        }

        return select.Update(select.Object, [input, select.Arguments[1]]);
    }

    private static MethodCallExpression FilterBeforeOrdering<TResult>(
        MethodCallExpression ordered, Stack<Expression<Func<TResult, bool>>> predicates)
    {
        var orderings = new Stack<MethodCallExpression>();
        Expression input = ordered;
        while (input is MethodCallExpression ordering && IsOrdering(ordering))
        {
            orderings.Push(ordering);
            input = ordering.Arguments[0];
        }

        var where = WhereDefinition.MakeGenericMethod(typeof(TResult));
        foreach (var predicate in predicates)
            input = Expression.Call(where, input, Expression.Quote(predicate));

        // Filtering an unpaged sequence preserves the relative order of the surviving rows.
        foreach (var ordering in orderings)
            input = ordering.Update(ordering.Object, [input, ordering.Arguments[1]]);

        return (MethodCallExpression)input;
    }

    private QueryCommand<TResult> TranslatePaging<TResult>(MethodCallExpression call, out bool isEmpty)
    {
        if (call.Arguments[1] is not ConstantExpression { Value: int count })
            throw UnsupportedShape();

        var source = TranslateCommandSource<TResult>(call.Arguments[0], out isEmpty);
        if (isEmpty)
            return source;

        var take = IsOperator(call, TakeDefinition);
        if (take && count <= 0)
        {
            // NextORM's Limit(0) clears the limit. The LINQ window is known to be empty.
            isEmpty = true;
            return source;
        }

        if (!take && count <= 0)
            return source;

        // The native page can contain more rows than its nominal limit. Apply LINQ paging to
        // those rows rather than combining limits and changing the ties selected by the source.
        if (source.Paging.HasWithTies || source.UnionQuery is not null)
        {
            var wrapped = TryWrapOrderedPage(source);
            if (wrapped is null)
            {
                if (FindInlineProjection(call.Arguments[0]) is not { } original)
                    throw MissingDerivedSortKey();

                var (select, projection, rows) = original;
                var window = call.Method.GetGenericMethodDefinition().MakeGenericMethod(projection.Parameters[0].Type);
                var paged = Expression.Call(window, rows, call.Arguments[1]);
                return TranslateProjection<TResult>(select.Update(select.Object, [paged, select.Arguments[1]]), out isEmpty);
            }

            source = wrapped;
        }

        var limit = source.Paging.Limit;
        if (take)
            return source.Limit(limit == 0 ? count : Math.Min(limit, count));

        if (limit > 0 && count >= limit)
        {
            isEmpty = true;
            return source;
        }

        return source.Page(limit == 0 ? 0 : limit - count, checked(source.Paging.Offset + count));
    }

    private static Expression ExpandRange<TResult>(Expression input, Range range)
    {
        var skip = SkipDefinition.MakeGenericMethod(typeof(TResult));
        var take = TakeDefinition.MakeGenericMethod(typeof(TResult));
        var reverse = ReverseDefinition.MakeGenericMethod(typeof(TResult));
        var (start, end) = (range.Start, range.End);

        if (start.IsFromEnd && !end.IsFromEnd)
            return Expression.Call(take, input, Expression.Constant(0));

        if (!start.IsFromEnd && end.IsFromEnd)
        {
            if (start.Value > 0)
                input = Expression.Call(skip, input, Expression.Constant(start.Value));
            if (end.Value == 0)
                return input;

            // Trim the tail in reverse order, then restore the original row order.
            input = Expression.Call(skip, Expression.Call(reverse, input), Expression.Constant(end.Value));
            return Expression.Call(reverse, input);
        }

        var offset = start.IsFromEnd ? end.Value : start.Value;
        var count = start.IsFromEnd ? start.Value - end.Value : end.Value - start.Value;
        if (count <= 0)
            return Expression.Call(take, input, Expression.Constant(0));

        if (start.IsFromEnd)
            input = Expression.Call(reverse, input);
        if (offset > 0)
            input = Expression.Call(skip, input, Expression.Constant(offset));
        input = Expression.Call(take, input, Expression.Constant(count));
        return start.IsFromEnd ? Expression.Call(reverse, input) : input;
    }

    private QueryCommand<TResult> TranslateOrdering<TResult>(MethodCallExpression call, out bool isEmpty)
    {
        var input = call.Arguments[0];
        if (call.Arguments[1] is not UnaryExpression
            { NodeType: ExpressionType.Quote, Operand: LambdaExpression selector }
            || selector.Parameters[0].Type != typeof(TResult))
            throw UnsupportedShape();

        var key = Expression.Lambda<Func<TResult, object?>>(
            Expression.Convert(selector.Body, typeof(object)), selector.Parameters);
        var direction = IsOperator(call, OrderByDescendingDefinition) || IsOperator(call, ThenByDescendingDefinition)
            ? OrderDirection.Desc
            : OrderDirection.Asc;
        var isSql = _source.DataProvider is not InMemoryDataContext;
        var insertionIndex = IsSecondaryOrdering(call) ? GetPrimaryKeyCount(RequireCommand(input), isSql) : 0;
        var source = TranslateCommandSource<TResult>(input, out isEmpty);
        if (isEmpty)
            return source;

        if (!source.Paging.IsEmpty)
        {
            var page = TryWrapOrderedPage(source);
            if (page is null)
            {
                if (FindInlineProjection(input) is not { } original)
                    throw MissingDerivedSortKey();

                var (select, projection, rows) = original;
                var body = InlineProjection(selector.Body, selector.Parameters[0], projection.Body);
                var order = call.Method.GetGenericMethodDefinition()
                    .MakeGenericMethod(projection.Parameters[0].Type, selector.ReturnType);
                var ordered = Expression.Call(order, rows, Expression.Quote(Expression.Lambda(body, projection.Parameters)));
                return TranslateProjection<TResult>(select.Update(select.Object, [ordered, select.Arguments[1]]), out isEmpty);
            }

            source = page;
        }
        else if (source.UnionQuery is not null)
            source = TryWrapOrderedPage(source) ?? throw MissingDerivedSortKey();

        var command = source.OrderBy(key, direction);
        var sorting = command.Sorting!;
        if (insertionIndex < sorting.Length - 1)
        {
            // Earlier ordering survives as the tie-breaker, after this LINQ ordering's keys.
            var reordered = (Sorting[])sorting.Clone();
            Array.Copy(sorting, insertionIndex, reordered, insertionIndex + 1, sorting.Length - insertionIndex - 1);
            reordered[insertionIndex] = sorting[^1];
            sorting = reordered;
        }

        if (isSql && sorting.Length > 1)
        {
            // A repeated column cannot break a tie, and SQL Server rejects the duplicate.
            var unique = new List<Sorting>(sorting.Length);
            foreach (var sort in sorting)
            {
                if (sort.SortExpression is not LambdaExpression candidate
                    || !unique.Exists(previous => previous.SortExpression is LambdaExpression previousKey
                        && IsSameOrderingColumn(previousKey.Body, candidate.Body)))
                    unique.Add(sort);
            }

            if (unique.Count != sorting.Length)
                sorting = unique.ToArray();
        }

        if (!ReferenceEquals(sorting, command.Sorting))
            command.SetSorting(sorting);
        return command;
    }

    private static int GetPrimaryKeyCount(MethodCallExpression call, bool deduplicateColumns)
    {
        var count = 0;
        List<Expression>? seen = deduplicateColumns ? [] : null;
        while (IsOrdering(call))
        {
            var key = ((LambdaExpression)((UnaryExpression)call.Arguments[1]).Operand).Body;
            if (seen is null || !seen.Exists(previous => IsSameOrderingColumn(previous, key)))
            {
                seen?.Add(key);
                count++;
            }

            if (IsPrimaryOrdering(call))
                return count;

            call = RequireCommand(call.Arguments[0]);
        }

        throw UnsupportedShape();
    }

    private static bool IsSameOrderingColumn(Expression left, Expression right)
    {
        while (left is UnaryExpression { NodeType: ExpressionType.Convert, Type: var type } box && type == typeof(object))
            left = box.Operand;
        while (right is UnaryExpression { NodeType: ExpressionType.Convert, Type: var type } box && type == typeof(object))
            right = box.Operand;

        return left is MemberExpression { Expression: ParameterExpression }
            && right is MemberExpression { Expression: ParameterExpression }
            && SemanticExpressionEqualityComparer.Instance.Equals(left, right);
    }

    private QueryCommand<TResult> TranslateProjection<TResult>(MethodCallExpression call, out bool isEmpty)
    {
        isEmpty = false;
        if (GetLambda(call.Arguments[1]) is { Parameters.Count: 2 } indexedSelector
            && indexedSelector.Parameters[1].Type == typeof(int))
            return TranslateIndexedProjection<TResult>(call, indexedSelector, out isEmpty);

        if (IsIndexCall(call.Arguments[0]) && call.Arguments[0] is MethodCallExpression indexSource)
            return TranslateIndexedProjectionOverIndex<TResult>(call, indexSource, out isEmpty);

        if (call.Arguments[0] is MethodCallExpression grouping && IsGrouping(grouping))
            return TranslateGroupProjection<TResult>(grouping, call);

        var input = call.Arguments[0];
        var mappedRoot = input;
        while (mappedRoot is MethodCallExpression shape
            && (IsOrdering(shape) || IsOperator(shape, ReverseDefinition)
                || IsOperator(shape, SkipDefinition) || IsOperator(shape, TakeDefinition)))
            mappedRoot = shape.Arguments[0];

        if (_rootCommand is not null || !IsOwnedSource(mappedRoot))
        {
            if (call.Arguments[1] is not UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression derivedSelector }
                || call.Method.ReturnType != typeof(IQueryable<TResult>))
                throw UnsupportedShape();

            ProjectCommandResult<TResult> project = TranslateDerivedProjection<TEntity, TResult>;
            return project.Method.GetGenericMethodDefinition().MakeGenericMethod(derivedSelector.Parameters[0].Type, typeof(TResult))
                .CreateDelegate<ProjectCommandResult<TResult>>(this)(input, derivedSelector, out isEmpty);
        }

        var source = TranslateSource(mappedRoot);
        if (call.Arguments[1] is not UnaryExpression
            { NodeType: ExpressionType.Quote, Operand: Expression<Func<TEntity, TResult>> selector }
            || call.Method.ReturnType != typeof(IQueryable<TResult>))
            throw new NotSupportedException("NextORM IQueryable requires a quoted selector with the requested result type.");

        var projection = source.Select(selector);
        if (ReferenceEquals(mappedRoot, input))
            return projection;

        var shaped = TranslateCommandSource<TEntity>(input, out isEmpty);
        if (!ReferenceEquals(shaped.FromQuery, projection.FromQuery))
        {
            var derived = DerivePreservingOrder(shaped, out var sorting);
            var result = derived.Select(selector);
            result.SetSorting(sorting);
            return result;
        }

        projection.Paging = shaped.Paging;
        projection.SetSorting(shaped.Sorting);
        return projection;
    }

    private delegate QueryCommand<TResult> ProjectCommandResult<TResult>(
        Expression input, LambdaExpression selector, out bool isEmpty);

    private QueryCommand<TResult> TranslateDerivedProjection<TInput, TResult>(
        Expression input, LambdaExpression selector, out bool isEmpty)
    {
        var command = TranslateCommandSource<TInput>(input, out isEmpty);
        var projection = (Expression<Func<TInput, TResult>>)selector;
        if (isEmpty)
        {
            var context = command.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
            return context.From(command).Select(projection);
        }

        var source = TryDerivePreservingOrder(command, out var outputSorting);
        if (source is null)
        {
            if (FindInlineProjection(input) is not { } original)
                throw MissingDerivedSortKey();

            var (_, previous, rows) = original;
            var body = InlineProjection(projection.Body, projection.Parameters[0], previous.Body);
            var select = SelectDefinition.MakeGenericMethod(previous.Parameters[0].Type, typeof(TResult));
            var combined = Expression.Call(select, rows, Expression.Quote(Expression.Lambda(body, previous.Parameters)));
            return TranslateProjection<TResult>(combined, out isEmpty);
        }

        var result = projection.Body == projection.Parameters[0] && typeof(TInput) == typeof(TResult)
            && QueryCommand.TryGetNamedRowPresence(command.ProjectionExpression?.Body, out _, out _)
            ? (QueryCommand<TResult>)(QueryCommand)ReadDerived(source, command)
            : source.Select(BindNamedRowNullTests(projection, command));
        result.SetSorting(outputSorting);
        return result;
    }

    private sealed class RootQuery : IQueryable<TEntity>, INextormCommandQuery<TEntity>
    {
        private readonly NextormQueryProvider<TEntity> _provider;

        internal RootQuery(NextormQueryProvider<TEntity> provider)
        {
            _provider = provider;
            Provider = provider;
            Expression = System.Linq.Expressions.Expression.Constant(this, typeof(IQueryable<TEntity>));
        }

        internal RootQuery(NextormQueryProvider<TEntity> provider, MethodCallExpression filter)
        {
            _provider = provider;
            Provider = provider;
            Expression = filter;
        }

        public Type ElementType => typeof(TEntity);
        public Expression Expression { get; }
        public IQueryProvider Provider { get; }

        public IEnumerator<TEntity> GetEnumerator() =>
            _provider.EnumerateCommand(GetCommand());

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public QueryCommand<TEntity> GetCommand() =>
            _provider.IsRoot(Expression) && _provider._rootCommand is { } command
                ? command
                : _provider.TranslateCommandSource<TEntity>(Expression, out _);
    }

    private class ProjectedQuery<TResult>(
        NextormQueryProvider<TEntity> provider, Expression expression, QueryCommand<TResult> command, bool isEmpty)
        : IQueryable<TResult>, INextormCommandQuery<TResult>
    {
        public Type ElementType => typeof(TResult);
        public Expression Expression => expression;
        public IQueryProvider Provider => provider;

        public IEnumerator<TResult> GetEnumerator()
        {
            if (isEmpty)
                return Enumerable.Empty<TResult>().GetEnumerator();

            return provider.EnumerateCommand(command);
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public QueryCommand<TResult> GetCommand() =>
            isEmpty ? ExportEmpty(command) : command;
    }

    private sealed class OrderedQuery<TResult>(
        NextormQueryProvider<TEntity> provider, Expression expression, QueryCommand<TResult> command, bool isEmpty)
        : ProjectedQuery<TResult>(provider, expression, command, isEmpty), IOrderedQueryable<TResult>;
}
