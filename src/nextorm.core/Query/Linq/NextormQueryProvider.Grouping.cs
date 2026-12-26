using System.Collections;
using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

internal sealed partial class NextormQueryProvider<TEntity>
{
    private static readonly MethodInfo GroupDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<IGrouping<int, TEntity>>>>)
            (rows => Queryable.GroupBy(rows, row => 0))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo GroupResultDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<int>>>)
            (rows => Queryable.GroupBy(rows, row => 0, (key, group) => key))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo GroupElementDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<IGrouping<int, int>>>>)
            (rows => Queryable.GroupBy(rows, row => 0, row => 0))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo GroupElementResultDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<int>>>)
            (rows => Queryable.GroupBy(rows, row => 0, row => 0, (key, group) => key))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo GroupCountDefinition =
        ((MethodCallExpression)((Expression<Func<IEnumerable<TEntity>, int>>)
            (rows => Enumerable.Count(rows))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo GroupLongCountDefinition =
        ((MethodCallExpression)((Expression<Func<IEnumerable<TEntity>, long>>)
            (rows => Enumerable.LongCount(rows))).Body).Method.GetGenericMethodDefinition();
    private static readonly Expression GroupCount = ((Expression<Func<int>>)(() => SqlFunctions.Sql.count())).Body;
    private static readonly Expression GroupLongCount = ((Expression<Func<long>>)(() => SqlFunctions.Sql.count_big())).Body;

    private static bool HasElementSelector(MethodCallExpression call) =>
        IsOperator(call, GroupElementDefinition) || IsOperator(call, GroupElementResultDefinition);

    private static bool IsGrouping(MethodCallExpression call) =>
        IsOperator(call, GroupDefinition) || IsOperator(call, GroupElementDefinition);

    private static bool IsGroupResult(MethodCallExpression call) =>
        IsOperator(call, GroupResultDefinition) || IsOperator(call, GroupElementResultDefinition);

    private QueryCommand<GroupMarker> TranslateGroupTerminal(MethodCallExpression grouping, LambdaExpression? predicate)
    {
        var types = grouping.Method.GetGenericArguments();
        Func<MethodCallExpression, LambdaExpression?, QueryCommand<GroupMarker>> translate =
            TranslateGroupTerminal<TEntity, int>;
        return translate.Method.GetGenericMethodDefinition().MakeGenericMethod(types[0], types[1])
            .CreateDelegate<Func<MethodCallExpression, LambdaExpression?, QueryCommand<GroupMarker>>>(this)(grouping, predicate);
    }

    private QueryCommand<GroupMarker> TranslateGroupTerminal<TInput, TKey>(
        MethodCallExpression grouping, LambdaExpression? predicate)
    {
        var key = GetCollectionLambda<Func<TInput, TKey>>(grouping.Arguments[1]);
        var source = TranslateGroupingSource<TInput>(grouping.Arguments[0], preserveOrder: false, out _, out _).GroupBy(key);

        if (predicate is not null)
        {
            var element = BindGroupElement<TInput>(grouping, key.Parameters[0]);
            var body = new BindGroup(predicate.Parameters[0], null, key, element).Visit(predicate.Body);
            source = source.Having(Expression.Lambda<Func<TInput, bool>>(body, key.Parameters));
        }

        return source.Select(static _ => new GroupMarker { Rows = SqlFunctions.Sql.count_big() });
    }

    private sealed class GroupMarker
    {
        public long Rows { get; init; }
    }

    private IQueryable CreateGrouping(MethodCallExpression grouping)
    {
        if (!ReferenceEquals(FindOperandProvider(grouping.Arguments[0]), this))
            throw UnsupportedShape();

        var types = grouping.Method.GetGenericArguments();
        Func<MethodCallExpression, IQueryable> create = CreateGrouping<TEntity, int, TEntity>;
        return create.Method.GetGenericMethodDefinition().MakeGenericMethod(types[0], types[1],
                HasElementSelector(grouping) ? types[2] : types[0])
            .CreateDelegate<Func<MethodCallExpression, IQueryable>>(this)(grouping);
    }

    private IQueryable CreateGrouping<TInput, TKey, TElement>(MethodCallExpression grouping) =>
        new GroupingQuery<TInput, TKey, TElement>(this, grouping);

    private EntityBuilder<TInput> TranslateGroupingSource<TInput>(
        Expression input, bool preserveOrder, out Sorting[]? sorting, out LambdaExpression? projection)
    {
        sorting = null;
        projection = null;
        if (_rootCommand is null && typeof(TInput) == typeof(TEntity) && IsOwnedSource(input))
        {
            var source = (EntityBuilder<TInput>)(object)TranslateSource(input);
            if (source.Paging.IsEmpty && source.Sorting is not { Count: > 0 })
                return source;
        }

        var command = TranslateCommandSource<TInput>(input, out var isEmpty);
        if (isEmpty)
            command = ExportEmpty(command);
        if (preserveOrder)
        {
            projection = command.ProjectionExpression;
            return DerivePreservingOrder(command, out sorting);
        }

        var context = command.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
        return context.From(WithoutPresentationOrder(command));
    }

    private IEnumerable<IGrouping<TKey, TElement>> MaterializeGroups<TInput, TKey, TElement>(MethodCallExpression grouping)
    {
        var key = GetCollectionLambda<Func<TInput, TKey>>(grouping.Arguments[1]);
        var element = BindGroupElement<TInput>(grouping, key.Parameters[0]);
        var source = TranslateGroupingSource<TInput>(grouping.Arguments[0], preserveOrder: true, out var sorting, out var inputProjection);

        if (source.DataProvider is InMemoryDataContext)
        {
            Expression<Func<TElement, TKey, QueryableGroupRow<TKey, TElement>>> project = (row, value) =>
                new QueryableGroupRow<TKey, TElement>(value, row, 0);
            foreach (var group in ReadGroups(source, key, element, project, sorting, static row => ValueTuple.Create(row.Key)))
                yield return group;
        }
        else
        {
            if (element == key.Parameters[0] && inputProjection?.Body is NewExpression { Members: not null } shape
                && shape.Arguments.All(value => TypeFacts.IsSingleColumnProjection(value.Type) || RawMapperFactory.IsScalarType(value.Type)))
            {
                var read = Reproject<TInput>(shape);
                element = JoinIntoSpecHelpers.ReplaceParameter(read.Body, read.Parameters[0], key.Parameters[0]);
            }

            IReadOnlyList<Expression> components;
            if (IsGroupKeyScalar(key.Body))
                components = [key.Body];
            else if (key.Body is NewExpression { Members: not null, Arguments.Count: > 0 } composite
                && composite.Arguments.All(IsGroupKeyScalar))
                components = composite.Arguments;
            else
                throw new NotSupportedException("NextORM LINQ group enumeration requires a scalar SQL key or a flat key of scalar SQL components.");

            Expression<Func<TElement, TKey, WindowOrder[], QueryableGroupRow<TKey, TElement>>> template =
                (row, value, orderBy) => new QueryableGroupRow<TKey, TElement>(value, row, SqlFunctions.Sql.dense_rank().Over(orderBy, null));
            Expression<Func<object?, WindowOrder>> order = value => SqlFunctions.Sql.asc(() => value);
            var orders = components.Select(component =>
                JoinIntoSpecHelpers.ReplaceParameter(order.Body, order.Parameters[0], Expression.Convert(component, typeof(object))));
            var projection = JoinIntoSpecHelpers.ReplaceParameter(
                template.Body, template.Parameters[2], Expression.NewArrayInit(typeof(WindowOrder), orders));
            var project = Expression.Lambda<Func<TElement, TKey, QueryableGroupRow<TKey, TElement>>>(
                projection, template.Parameters[0], template.Parameters[1]);
            foreach (var group in ReadGroups(source, key, element, project, sorting, static row => row.Rank))
                yield return group;
        }
    }

    private static bool IsGroupKeyScalar(Expression key) =>
        RawMapperFactory.IsScalarType(key.Type) && key.Type != typeof(byte[]);

    private static List<IGrouping<TKey, TElement>> ReadGroups<TInput, TKey, TElement, TBucket>(
        EntityBuilder<TInput> source,
        Expression<Func<TInput, TKey>> key,
        Expression element,
        Expression<Func<TElement, TKey, QueryableGroupRow<TKey, TElement>>> projection,
        Sorting[]? sorting,
        Func<QueryableGroupRow<TKey, TElement>, TBucket> bucketKey)
        where TBucket : notnull
    {
        var body = JoinIntoSpecHelpers.ReplaceParameter(projection.Body, projection.Parameters[1], key.Body);
        body = JoinIntoSpecHelpers.ReplaceParameter(body, projection.Parameters[0], element);
        var command = source.Select(Expression.Lambda<Func<TInput, QueryableGroupRow<TKey, TElement>>>(body, key.Parameters));
        command.SetSorting(sorting);
        var groups = new List<IGrouping<TKey, TElement>>();
        var buckets = new Dictionary<TBucket, MaterializedGroup<TKey, TElement>>();
        foreach (var row in command.ToEnumerable())
        {
            var bucket = bucketKey(row);
            if (!buckets.TryGetValue(bucket, out var group))
            {
                group = new MaterializedGroup<TKey, TElement>(row.Key);
                buckets.Add(bucket, group);
                groups.Add(group);
            }

            group.Add(row.Element);
        }

        return groups;
    }

    private QueryCommand<TResult> TranslateGroupProjection<TResult>(MethodCallExpression grouping, MethodCallExpression call)
    {
        var types = grouping.Method.GetGenericArguments();
        Func<MethodCallExpression, MethodCallExpression, QueryCommand<TResult>> translate =
            TranslateGrouping<TEntity, int, TEntity, TResult>;
        return translate.Method.GetGenericMethodDefinition().MakeGenericMethod(types[0], types[1],
                HasElementSelector(grouping) ? types[2] : types[0], typeof(TResult))
            .CreateDelegate<Func<MethodCallExpression, MethodCallExpression, QueryCommand<TResult>>>(this)(grouping, call);
    }

    private static Expression BindGroupElement<TInput>(MethodCallExpression grouping, ParameterExpression parameter)
    {
        if (!HasElementSelector(grouping))
            return parameter;

        if (grouping.Arguments[2] is not UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression selector }
            || selector.Parameters.Count != 1 || selector.Parameters[0].Type != typeof(TInput))
            throw UnsupportedShape();

        return JoinIntoSpecHelpers.ReplaceParameter(selector.Body, selector.Parameters[0], parameter);
    }

    private QueryCommand<TResult> TranslateGrouping<TInput, TKey, TElement, TResult>(
        MethodCallExpression grouping, MethodCallExpression call)
    {
        var key = GetCollectionLambda<Func<TInput, TKey>>(grouping.Arguments[1]);
        var element = BindGroupElement<TInput>(grouping, key.Parameters[0]);
        var source = TranslateGroupingSource<TInput>(grouping.Arguments[0], preserveOrder: false, out _, out _);

        Expression body;
        if (ReferenceEquals(grouping, call) && call.Arguments[^1] is UnaryExpression
            { NodeType: ExpressionType.Quote, Operand: Expression<Func<TKey, IEnumerable<TElement>, TResult>> result })
        {
            body = new BindGroup(result.Parameters[1], result.Parameters[0], key, element).Visit(result.Body);
        }
        else if (call.Arguments[1] is UnaryExpression
            { NodeType: ExpressionType.Quote, Operand: Expression<Func<IGrouping<TKey, TElement>, TResult>> projection })
        {
            body = new BindGroup(projection.Parameters[0], null, key, element).Visit(projection.Body);
        }
        else
            throw UnsupportedShape();

        return source.GroupBy(key).Select(Expression.Lambda<Func<TInput, TResult>>(body, key.Parameters));
    }

    private static readonly MethodInfo CountByDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<KeyValuePair<int, int>>>>)
            (rows => Queryable.CountBy(rows, row => 0))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo CountByComparerDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<KeyValuePair<int, int>>>>)
            (rows => Queryable.CountBy(rows, row => 0, EqualityComparer<int>.Default))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo DistinctByDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.DistinctBy(rows, row => row))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo DistinctByComparerDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.DistinctBy(rows, row => row, EqualityComparer<TEntity>.Default))).Body).Method.GetGenericMethodDefinition();

    private static bool IsCountBy(MethodCallExpression call) =>
        IsOperator(call, CountByDefinition) || IsOperator(call, CountByComparerDefinition);

    private static bool IsDistinctBy(MethodCallExpression call) =>
        IsOperator(call, DistinctByDefinition) || IsOperator(call, DistinctByComparerDefinition);

    private static void RejectKeyComparer(MethodCallExpression call, string operatorName)
    {
        if (call.Arguments.Count < 3)
            return;

        var comparer = call.Arguments[2];
        if (comparer is ConstantExpression { Value: null })
            return;

        object? value;
        try
        {
            value = Expression.Lambda<Func<object?>>(Expression.Convert(comparer, typeof(object))).Compile()();
        }
        catch (Exception ex)
        {
            throw new NotSupportedException(
                $"NextORM Queryable.{operatorName} does not support a custom IEqualityComparer: the comparer argument cannot be evaluated to null (default equality).", ex);
        }

        if (value is not null)
            throw new NotSupportedException(
                $"NextORM Queryable.{operatorName} does not support a custom IEqualityComparer: pass null for default equality.");
    }

    private static MethodInfo GetKeyOperatorMethod(string name) =>
        typeof(NextormQueryProvider<TEntity>).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)
        ?? throw UnsupportedShape();

    private QueryCommand<TResult> TranslateKeyOperator<TResult>(MethodCallExpression call, out bool isEmpty)
    {
        var types = call.Method.GetGenericArguments();
        if (IsCountBy(call))
        {
            RejectKeyComparer(call, nameof(Queryable.CountBy));
            var method = GetKeyOperatorMethod(nameof(TranslateCountBy)).MakeGenericMethod(types[0], types[1]);
            isEmpty = false;
            return (QueryCommand<TResult>)method.Invoke(this, [call])!;
        }

        RejectKeyComparer(call, nameof(Queryable.DistinctBy));
        var distinctMethod = GetKeyOperatorMethod(nameof(TranslateDistinctBy)).MakeGenericMethod(types[0], types[1]);
        object?[] arguments = [call, null];
        var result = (QueryCommand<TResult>)distinctMethod.Invoke(this, arguments)!;
        isEmpty = (bool)arguments[1]!;
        return result;
    }

    private QueryCommand<KeyValuePair<TKey, int>> TranslateCountBy<TInput, TKey>(MethodCallExpression call)
    {
        var key = GetCollectionLambda<Func<TInput, TKey>>(call.Arguments[1]);
        var source = TranslateGroupingSource<TInput>(call.Arguments[0], preserveOrder: false, out _, out _);
        var pairConstructor = typeof(KeyValuePair<TKey, int>).GetConstructor([typeof(TKey), typeof(int)])
            ?? throw new NotSupportedException("NextORM Queryable.CountBy cannot construct its KeyValuePair result.");
        var body = Expression.New(pairConstructor, key.Body, GroupCount);
        return source.GroupBy(key).Select(Expression.Lambda<Func<TInput, KeyValuePair<TKey, int>>>(body, key.Parameters));
    }

    private QueryCommand<TInput> TranslateDistinctBy<TInput, TKey>(MethodCallExpression call, out bool isEmpty)
    {
        var key = GetCollectionLambda<Func<TInput, TKey>>(call.Arguments[1]);
        var input = TranslateCommandSource<TInput>(call.Arguments[0], out isEmpty);
        if (isEmpty)
            return input;

        if (TryTranslateDistinctOn(input, key) is { } distinctOn)
            return distinctOn;

        return TranslateDistinctByWindow(input, key, call);
    }

    private static QueryCommand<TInput>? TryTranslateDistinctOn<TInput>(QueryCommand<TInput> input, LambdaExpression key)
    {
        var context = input.DataContext;
        if (context is null or InMemoryDataContext
            || !input.Paging.IsEmpty || input.UnionQuery is not null || input.DistinctOn is not null
            || input.IsDistinct || input.LimitBy is not null || input.CollectionSlotCarrier is not null
            || context is not DataContext dialectContext || !SupportsDistinctOn(dialectContext))
            return null;

        var builder = context.From(input).Clone();
        builder.DistinctOnClause = new DistinctOnClause(key);
        var command = builder.ToCommand();
        Expression<Func<TInput, object?>> keySort = Expression.Lambda<Func<TInput, object?>>(
            Expression.Convert(key.Body, typeof(object)), key.Parameters);
        var sorting = new List<Sorting> { new Sorting(keySort) };
        if (input.Sorting is { Length: > 0 } existing)
        {
            foreach (var sort in existing)
            {
                if (sort.SortExpression is LambdaExpression candidate
                    && IsSameOrderingColumn(candidate.Body, key.Body))
                    continue;

                sorting.Add(sort);
            }
        }

        command.SetSorting(sorting.ToArray());
        return command;
    }

    private static bool SupportsDistinctOn(DataContext context)
    {
        try
        {
            return context.Dialect.DistinctOn is not null;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }

    // First row per key via row_number(): partition by the key and order inside the partition by the
    // source ordering when the query carries one. An unordered source has no key ordering to honour,
    // so any row per key may win; the partition keys then order the window so that dialects requiring
    // an ORDER BY inside row_number() (SQL Server) still accept it.
    private QueryCommand<TInput> TranslateDistinctByWindow<TInput>(
        QueryCommand<TInput> input, LambdaExpression key, MethodCallExpression call)
    {
        // A projected source is carried out of its pre-projection rows: the window and the projected
        // value then share the source the projection itself reads from.
        if (input.ProjectionExpression is { } projection && projection.Body is not ParameterExpression)
        {
            if (FindDistinctByInlineSource(call.Arguments[0]) is { } inline)
                return TranslateDistinctByInline<TInput>(inline, key);

            if (!RawMapperFactory.IsScalarType(typeof(TInput))
                && !(DataContextCache.Metadata.TryGetValue(typeof(TInput), out var metadata) && metadata.Properties.Count > 0))
                throw new NotSupportedException(
                    "NextORM Queryable.DistinctBy over a projected source requires an inlinable Select projection.");
        }

        EntityBuilder<TInput> source;
        Sorting[]? boundSorting;
        try
        {
            source = DerivePreservingOrder(input, out boundSorting);
        }
        catch (NotSupportedException ex)
        {
            if (FindInlineProjection(call.Arguments[0]) is { } fallback)
                return TranslateDistinctByInline<TInput>((fallback.Source, fallback.Projection), key);

            throw new NotSupportedException(
                "NextORM Queryable.DistinctBy cannot preserve the source ordering over this projection, and the projection cannot be inlined.", ex);
        }

        return TranslateDistinctByDerived(key, source, boundSorting);
    }

    // Finds a Select under any Where/ordering chain directly above it and moves those operators below
    // the projection by inlining their lambdas, so the pre-projection source carries the ordering.
    private static (Expression Source, LambdaExpression Projection)? FindDistinctByInlineSource(Expression expression)
    {
        var operators = new Stack<MethodCallExpression>();
        while (expression is MethodCallExpression call
            && (IsOperator(call, WhereDefinition) || IsOrdering(call)))
        {
            operators.Push(call);
            expression = call.Arguments[0];
        }

        if (FindInlineProjection(expression) is not { } inline)
            return null;

        var (_, projection, rows) = inline;
        while (operators.Count > 0)
        {
            var operation = operators.Pop();
            if (operation.Arguments[1] is not UnaryExpression
                { NodeType: ExpressionType.Quote, Operand: LambdaExpression lambda }
                || lambda.Parameters.Count != 1)
                return null;

            var body = InlineProjection(lambda.Body, lambda.Parameters[0], projection.Body);
            var rebound = Expression.Lambda(body, projection.Parameters);
            var method = operation.Method.GetGenericMethodDefinition().MakeGenericMethod(
                projection.Parameters[0].Type, lambda.ReturnType);
            rows = Expression.Call(method, rows, Expression.Quote(rebound));
        }

        return (rows, projection);
    }

    private QueryCommand<TInput> TranslateDistinctByDerived<TInput>(
        LambdaExpression key, EntityBuilder<TInput> source, Sorting[]? boundSorting)
    {
        var context = source.DataProvider;
        Expression<Func<TInput, WindowOrder[], Expression<Func<object?>>[], DistinctByCarrier<TInput>>> template =
            (row, order, partition) => new DistinctByCarrier<TInput>(
                row,
                SqlFunctions.Sql.row_number().Over(partition, order),
                SqlFunctions.Sql.row_number().Over(order, null));
        var row = template.Parameters[0];
        var components = GetDistinctByKeyComponents(key.Body)
            .Select(component => JoinIntoSpecHelpers.ReplaceParameter(component, key.Parameters[0], row))
            .ToArray();
        var orders = BuildDistinctByWindowOrders(boundSorting, components, row);
        var partitions = components.Select(component => Expression.Lambda<Func<object?>>(
            Expression.Convert(component, typeof(object)))).ToArray();

        var body = template.Body;
        var carrierValue = BuildCarrierValue<TInput>(row);
        if (!ReferenceEquals(carrierValue, row))
            body = JoinIntoSpecHelpers.ReplaceParameter(body, row, carrierValue);
        body = JoinIntoSpecHelpers.ReplaceParameter(body, template.Parameters[2],
            Expression.NewArrayInit(typeof(Expression<Func<object?>>), partitions));
        body = JoinIntoSpecHelpers.ReplaceParameter(body, template.Parameters[1],
            Expression.NewArrayInit(typeof(WindowOrder), orders));
        var ranked = Expression.Lambda<Func<TInput, DistinctByCarrier<TInput>>>(body, row);
        var numbered = source.Select(ranked);
        Expression<Func<DistinctByCarrier<TInput>, bool>> firstOnly = carrier => carrier.Rank == 1;
        var result = context.From(numbered).Where(firstOnly).Select(BuildDistinctByResultProjection<TInput>());
        if (boundSorting is not null)
            result.SetSorting(boundSorting);

        return result;
    }

    private QueryCommand<TInput> TranslateDistinctByInline<TInput>(
        (Expression Source, LambdaExpression Projection) inline, LambdaExpression key)
    {
        var (rows, projection) = inline;
        if (GetProjectionComponents(projection) is { } shape)
        {
            if (shape.Expressions.Length > 6)
                throw new NotSupportedException(
                    "NextORM Queryable.DistinctBy supports at most 6 projected components per row.");

            if (!shape.Expressions.All(expression =>
                    RawMapperFactory.IsScalarType(expression.Type) || TypeFacts.IsSingleColumnProjection(expression.Type)))
                throw new NotSupportedException(
                    "NextORM Queryable.DistinctBy requires scalar projected components.");

            var flatMethod = GetKeyOperatorMethod(nameof(TranslateDistinctByInlineFlatCore))
                .MakeGenericMethod(projection.Parameters[0].Type, typeof(TInput));
            return (QueryCommand<TInput>)flatMethod.Invoke(this, [rows, projection, shape, key])!;
        }

        var method = GetKeyOperatorMethod(nameof(TranslateDistinctByInlineCore))
            .MakeGenericMethod(projection.Parameters[0].Type, typeof(TInput));
        return (QueryCommand<TInput>)method.Invoke(this, [rows, projection, key])!;
    }

    private static (MemberInfo[] Members, Expression[] Expressions)? GetProjectionComponents(LambdaExpression projection)
    {
        switch (projection.Body)
        {
            case NewExpression { Members: { } members, Arguments.Count: > 0 } constructor
                when members.Count == constructor.Arguments.Count:
                return (members.ToArray(), constructor.Arguments.ToArray());
            case NewExpression constructor when constructor.Constructor is not null && constructor.Arguments.Count > 0
                && GetConstructorProjectionMembers(constructor) is { } ctorMembers:
                return (ctorMembers, constructor.Arguments.ToArray());
            case MemberInitExpression initializer when initializer.Bindings.Count > 0
                && initializer.Bindings.All(binding => binding is MemberAssignment):
                var assignments = initializer.Bindings.Cast<MemberAssignment>().ToArray();
                return (assignments.Select(assignment => assignment.Member).ToArray(),
                    assignments.Select(assignment => assignment.Expression).ToArray());
            default:
                return null;
        }
    }

    // A shape projection (anonymous or named) is carried as one flattened column per component: the
    // preparer does not expand a nested shape inside a carrier, so each component rides its own
    // carrier slot and the final projection rebuilds the shape from those slots.
    private QueryCommand<TInput> TranslateDistinctByInlineFlatCore<TSource, TInput>(
        Expression rows, LambdaExpression projection,
        (MemberInfo[] Members, Expression[] Expressions) shape, LambdaExpression key)
    {
        var pre = TranslateCommandSource<TSource>(rows, out _);
        var context = pre.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
        var preSorting = pre.Sorting is { Length: > 0 } sorting ? sorting : null;
        var source = context.From(WithoutPresentationOrder(pre));

        var row = Expression.Parameter(typeof(TSource), "row");
        var componentTypes = shape.Expressions
            .Select(expression => JoinIntoSpecHelpers.ReplaceParameter(expression, projection.Parameters[0], row))
            .Select(ForceCarrierAlias)
            .ToArray();
        var keyBody = JoinIntoSpecHelpers.ReplaceParameter(
            InlineProjection(key.Body, key.Parameters[0], projection.Body), projection.Parameters[0], row);
        var partitionComponents = GetDistinctByKeyComponents(keyBody).ToArray();
        var orders = BuildDistinctByWindowOrders(preSorting, partitionComponents, row);
        var partitions = partitionComponents.Select(component => Expression.Lambda<Func<object?>>(
            Expression.Convert(component, typeof(object)))).ToArray();

        Expression<Func<WindowOrder[], Expression<Func<object?>>[], long>> rankTemplate =
            (order, partition) => SqlFunctions.Sql.RowNumber64().Over(partition, order);
        var rankBody = JoinIntoSpecHelpers.ReplaceParameter(rankTemplate.Body, rankTemplate.Parameters[1],
            Expression.NewArrayInit(typeof(Expression<Func<object?>>), partitions));
        rankBody = JoinIntoSpecHelpers.ReplaceParameter(rankBody, rankTemplate.Parameters[0],
            Expression.NewArrayInit(typeof(WindowOrder), orders));
        Expression<Func<WindowOrder[], long>> positionTemplate =
            order => SqlFunctions.Sql.RowNumber64().Over(order, null);
        var positionBody = JoinIntoSpecHelpers.ReplaceParameter(positionTemplate.Body, positionTemplate.Parameters[0],
            Expression.NewArrayInit(typeof(WindowOrder), orders));

        var carrierType = GetFlatCarrierType(componentTypes.Select(component => component.Type).ToArray());
        var carrierConstructor = carrierType.GetConstructors()[0];
        var carrierBody = Expression.New(carrierConstructor,
            componentTypes.Append(rankBody).Append(positionBody));
        var ranked = Expression.Lambda(
            typeof(Func<,>).MakeGenericType(typeof(TSource), carrierType), carrierBody, row);
        var numbered = InvokeEntitySelect(source, ranked);

        var carrierRow = Expression.Parameter(carrierType, "row");
        var rank = Expression.Property(carrierRow, "Rank");
        var firstOnly = Expression.Lambda(
            typeof(Func<,>).MakeGenericType(carrierType, typeof(bool)),
            Expression.Equal(rank, Expression.Constant(1L)), carrierRow);
        var filtered = InvokeEntityWhere(InvokeContextFrom(context, numbered), firstOnly);

        var flatMembers = Enumerable.Range(0, componentTypes.Length)
            .Select(i =>
            {
                Expression member = Expression.Property(carrierRow, $"C{i}");
                return member.Type == shape.Expressions[i].Type
                    ? member
                    : Expression.Convert(member, shape.Expressions[i].Type);
            }).ToArray();
        Expression rebuilt = projection.Body switch
        {
            MemberInitExpression => Expression.MemberInit(Expression.New(typeof(TInput)),
                shape.Members.Select((member, i) => Expression.Bind(member, flatMembers[i])).ToArray()),
            NewExpression { Members: { } members } constructor => Expression.New(constructor.Constructor!, flatMembers, members),
            NewExpression constructor => Expression.New(constructor.Constructor!, flatMembers),
            _ => throw UnsupportedShape()
        };
        var finalProjection = Expression.Lambda(
            typeof(Func<,>).MakeGenericType(carrierType, typeof(TInput)), rebuilt, carrierRow);
        var result = (QueryCommand<TInput>)InvokeEntitySelect(filtered, finalProjection);
        if (preSorting is not null)
        {
            var byPosition = Expression.Lambda(
                typeof(Func<,>).MakeGenericType(carrierType, typeof(object)),
                Expression.Convert(Expression.Property(carrierRow, "Position"), typeof(object)), carrierRow);
            result.SetSorting([new Sorting(byPosition)]);
        }

        return result;
    }

    // A bare column carries no output alias inside a carrier, so the outer query could not address it
    // by the carrier member name; a coalesce keeps the value and forces the alias.
    private static Expression ForceCarrierAlias(Expression expression)
    {
        if (expression is not (MemberExpression or ParameterExpression))
            return expression;

        var type = expression.Type;
        if (!type.IsValueType || Nullable.GetUnderlyingType(type) is not null)
            return Expression.Coalesce(expression, expression);

        var nullable = typeof(Nullable<>).MakeGenericType(type);
        return Expression.Coalesce(
            Expression.Convert(expression, nullable), Expression.Convert(expression, nullable));
    }

    private static Type GetFlatCarrierType(Type[] components) => components.Length switch
    {
        1 => typeof(DistinctByFlat1<>).MakeGenericType(components),
        2 => typeof(DistinctByFlat2<,>).MakeGenericType(components),
        3 => typeof(DistinctByFlat3<,,>).MakeGenericType(components),
        4 => typeof(DistinctByFlat4<,,,>).MakeGenericType(components),
        5 => typeof(DistinctByFlat5<,,,,>).MakeGenericType(components),
        6 => typeof(DistinctByFlat6<,,,,,>).MakeGenericType(components),
        _ => throw new NotSupportedException("NextORM Queryable.DistinctBy supports at most 6 projected components per row.")
    };

    private static object InvokeEntitySelect(object builder, LambdaExpression lambda)
    {
        var resultType = lambda.Type.GetGenericArguments()[1];
        var method = builder.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(candidate => candidate.Name == "Select"
                && candidate.IsGenericMethodDefinition
                && candidate.GetGenericArguments().Length == 1
                && candidate.GetParameters() is [{ ParameterType: var parameter }]
                && parameter.IsGenericType
                && parameter.GetGenericTypeDefinition() == typeof(Expression<>)
                && parameter.GetGenericArguments()[0].IsGenericType
                && parameter.GetGenericArguments()[0].GetGenericTypeDefinition() == typeof(Func<,>)
                && parameter.GetGenericArguments()[0].GetGenericArguments()[0] == lambda.Parameters[0].Type)
            ?? throw new InvalidOperationException(
                $"No Select overload on {builder.GetType()} accepts {lambda.Type}.");
        return method.MakeGenericMethod(resultType).Invoke(builder, [lambda])!;
    }

    private static object InvokeEntityWhere(object builder, LambdaExpression lambda)
    {
        var method = builder.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .First(candidate => candidate.Name == "Where"
                && !candidate.IsGenericMethod
                && candidate.GetParameters() is [{ ParameterType: var parameter }]
                && parameter == typeof(Expression<>).MakeGenericType(lambda.Type));
        return method.Invoke(builder, [lambda])!;
    }

    private static object InvokeContextFrom(IDataContext context, object command)
    {
        var elementType = command.GetType().GetGenericArguments()[0];
        var method = typeof(DataContextExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(candidate => candidate.Name == "From"
                && candidate.IsGenericMethodDefinition
                && candidate.GetGenericArguments().Length == 1
                && candidate.GetParameters() is [{ ParameterType: var ctx }, { ParameterType: var parameter }]
                && ctx == typeof(IDataContext)
                && parameter.IsGenericType
                && parameter.GetGenericTypeDefinition() == typeof(QueryCommand<>));
        return method.MakeGenericMethod(elementType).Invoke(null, [context, command])!;
    }

    // The source ordering keys are hidden by the projection (for example OrderBy(Id).Select(Grp)):
    // carry the projected value and its window ranks out of the pre-projection source instead.
    private QueryCommand<TInput> TranslateDistinctByInlineCore<TSource, TInput>(
        Expression rows, LambdaExpression projection, LambdaExpression key)
    {
        var pre = TranslateCommandSource<TSource>(rows, out _);
        var context = pre.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
        var preSorting = pre.Sorting is { Length: > 0 } sorting ? sorting : null;
        var source = context.From(WithoutPresentationOrder(pre));

        var row = Expression.Parameter(typeof(TSource), "row");
        var valueBody = JoinIntoSpecHelpers.ReplaceParameter(projection.Body, projection.Parameters[0], row);
        if (RawMapperFactory.IsScalarType(typeof(TInput)))
        {
            // A bare column carries no output alias inside the carrier, so the outer query could not
            // address it as Value; the wrap keeps the value and forces the alias.
            var aliased = ForceCarrierAlias(valueBody);
            if (aliased.Type == valueBody.Type)
                valueBody = aliased;
        }
        var keyBody = JoinIntoSpecHelpers.ReplaceParameter(
            InlineProjection(key.Body, key.Parameters[0], projection.Body), projection.Parameters[0], row);
        var components = GetDistinctByKeyComponents(keyBody).ToArray();
        var orders = BuildDistinctByWindowOrders(preSorting, components, row);
        var partitions = components.Select(component => Expression.Lambda<Func<object?>>(
            Expression.Convert(component, typeof(object)))).ToArray();

        Expression<Func<WindowOrder[], Expression<Func<object?>>[], int>> rankTemplate =
            (order, partition) => SqlFunctions.Sql.row_number().Over(partition, order);
        var rankBody = JoinIntoSpecHelpers.ReplaceParameter(rankTemplate.Body, rankTemplate.Parameters[1],
            Expression.NewArrayInit(typeof(Expression<Func<object?>>), partitions));
        rankBody = JoinIntoSpecHelpers.ReplaceParameter(rankBody, rankTemplate.Parameters[0],
            Expression.NewArrayInit(typeof(WindowOrder), orders));
        Expression<Func<WindowOrder[], int>> positionTemplate =
            order => SqlFunctions.Sql.row_number().Over(order, null);
        var positionBody = JoinIntoSpecHelpers.ReplaceParameter(positionTemplate.Body, positionTemplate.Parameters[0],
            Expression.NewArrayInit(typeof(WindowOrder), orders));

        var carrierType = typeof(DistinctByRangeValue<TInput>);
        var carrierBody = Expression.MemberInit(Expression.New(carrierType),
            Expression.Bind(carrierType.GetProperty(nameof(DistinctByRangeValue<TInput>.Value))!, valueBody),
            Expression.Bind(carrierType.GetProperty(nameof(DistinctByRangeValue<TInput>.Rank))!, rankBody),
            Expression.Bind(carrierType.GetProperty(nameof(DistinctByRangeValue<TInput>.Position))!, positionBody));
        var ranked = Expression.Lambda<Func<TSource, DistinctByRangeValue<TInput>>>(carrierBody, row);
        var numbered = source.Select(ranked);
        Expression<Func<DistinctByRangeValue<TInput>, bool>> firstOnly = carrier => carrier.Rank == 1;
        Expression<Func<DistinctByRangeValue<TInput>, TInput>> whole = carrier => carrier.Value;
        var result = context.From(numbered).Where(firstOnly).Select(whole);
        if (preSorting is not null)
        {
            Expression<Func<DistinctByRangeValue<TInput>, object?>> byPosition = carrier => carrier.Position;
            result.SetSorting([new Sorting(byPosition)]);
        }

        return result;
    }

    private sealed class DistinctByRangeValue<T>
    {
        public T Value { get; init; } = default!;
        public int Rank { get; init; }
        public int Position { get; init; }
    }

    private static Expression[] BuildDistinctByWindowOrders(
        Sorting[]? sorting, IReadOnlyList<Expression> components, ParameterExpression row)
    {
        if (sorting is not null)
            return BuildCollectionWindowOrder(sorting, row).ToArray();

        Expression<Func<object?, WindowOrder>> ascending = value => SqlFunctions.Sql.asc(() => value);
        return components.Select(component => JoinIntoSpecHelpers.ReplaceParameter(
            ascending.Body, ascending.Parameters[0], Expression.Convert(component, typeof(object)))).ToArray();
    }

    private static Expression BuildCarrierValue<TInput>(ParameterExpression row)
    {
        if (RawMapperFactory.IsScalarType(typeof(TInput))
            || (DataContextCache.Metadata.TryGetValue(typeof(TInput), out var metadata) && metadata.Properties.Count > 0))
            return row;

        return BuildDistinctByValueProjection<TInput>(row);
    }

    private static IReadOnlyList<Expression> GetDistinctByKeyComponents(Expression body) =>
        body is NewExpression { Arguments.Count: > 0 } composite && !TypeFacts.IsSingleColumnProjection(body.Type)
            ? composite.Arguments
            : [body];

    private static Expression<Func<DistinctByCarrier<TInput>, TInput>> BuildDistinctByResultProjection<TInput>()
    {
        var carrier = Expression.Parameter(typeof(DistinctByCarrier<TInput>), "row");
        var value = Expression.Property(carrier, nameof(DistinctByCarrier<TInput>.Value));
        return Expression.Lambda<Func<DistinctByCarrier<TInput>, TInput>>(
            BuildDistinctByValueProjection<TInput>(value), carrier);
    }

    private static Expression BuildDistinctByValueProjection<TInput>(Expression value)
    {
        if (RawMapperFactory.IsScalarType(typeof(TInput)))
            return value;

        if (DataContextCache.Metadata.TryGetValue(typeof(TInput), out var metadata) && metadata.Properties.Count > 0
            && typeof(TInput).GetConstructor(Type.EmptyTypes) is not null)
        {
            var bindings = metadata.Properties
                .Where(property => property.PropertyInfo.SetMethod is not null)
                .Select(property => Expression.Bind(property.PropertyInfo, Expression.MakeMemberAccess(value, property.PropertyInfo)))
                .ToArray();
            if (bindings.Length == metadata.Properties.Count)
                return Expression.MemberInit(Expression.New(typeof(TInput)), bindings);
        }

        // Anonymous and named projection shapes are carried whole: expanding their members over the
        // carrier slot does not bind to derived columns, while the whole value materializes from the
        // flattened carrier columns.
        return value;
    }

    private sealed record DistinctByCarrier<T>(T Value, int Rank, int Position);

    private sealed class BindGroup(
        ParameterExpression group, ParameterExpression? key, LambdaExpression keySelector, Expression element) : ExpressionVisitor
    {
        protected override Expression VisitMember(MemberExpression node)
        {
            if (node.Expression == group && node.Member.Name == nameof(IGrouping<int, TEntity>.Key))
                return keySelector.Body;

            if ((key is not null && node.Expression == key
                    || node.Expression is MemberExpression { Expression: var receiver } keyMember
                        && receiver == group && keyMember.Member.Name == nameof(IGrouping<int, TEntity>.Key))
                && keySelector.Body is NewExpression { Members: not null } composite)
            {
                var index = composite.Members.IndexOf(node.Member);
                if (index >= 0)
                    return composite.Arguments[index];
            }

            return base.VisitMember(node);
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Arguments.Count == 1 && node.Arguments[0] == group)
            {
                if (IsOperator(node, GroupCountDefinition))
                    return GroupCount;
                if (IsOperator(node, GroupLongCountDefinition))
                    return GroupLongCount;
                if (IsGroupAggregate(node))
                    return BindAggregate(node, element);
            }

            if (IsGroupAggregate(node) && node.Arguments is [var input, LambdaExpression selector] && input == group)
            {
                var value = JoinIntoSpecHelpers.ReplaceParameter(selector.Body, selector.Parameters[0], element);
                return BindAggregate(node, value);
            }

            return base.VisitMethodCall(node);
        }

        private static bool IsGroupAggregate(MethodCallExpression call) =>
            call.Method.DeclaringType == typeof(Enumerable)
            && call.Method.Name is nameof(Enumerable.Sum) or nameof(Enumerable.Average) or nameof(Enumerable.Min) or nameof(Enumerable.Max);

        private static Expression BindAggregate(MethodCallExpression call, Expression value)
        {
            if (!RawMapperFactory.IsScalarType(value.Type) || value.Type == typeof(byte[]))
                throw new NotSupportedException("NextORM LINQ group aggregates require a scalar selector.");

            Expression aggregate = BuildAggregateExpression(call, value);
            if (call.Method.Name == nameof(Enumerable.Sum) && Nullable.GetUnderlyingType(aggregate.Type) is { } number)
                aggregate = Expression.Coalesce(aggregate, Expression.Constant(Activator.CreateInstance(number), number));

            return aggregate.Type == call.Type ? aggregate : Expression.Convert(aggregate, call.Type);
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            if (node == key)
                return keySelector.Body;
            if (node == group)
                throw new NotSupportedException("NextORM LINQ group projections support the key, Count, LongCount, and scalar aggregates.");

            return node;
        }
    }

    private sealed class MaterializedGroup<TKey, TElement>(TKey key) : IGrouping<TKey, TElement>
    {
        private readonly List<TElement> _elements = [];

        public TKey Key { get; } = key;
        internal void Add(TElement element) => _elements.Add(element);
        public IEnumerator<TElement> GetEnumerator() => _elements.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class GroupingQuery<TInput, TKey, TElement>(NextormQueryProvider<TEntity> provider, MethodCallExpression expression)
        : IQueryable<IGrouping<TKey, TElement>>, INextormLinqQuery
    {
        public Type ElementType => typeof(IGrouping<TKey, TElement>);
        public Expression Expression => expression;
        public IQueryProvider Provider => provider;

        public IEnumerator<IGrouping<TKey, TElement>> GetEnumerator() =>
            provider.MaterializeGroups<TInput, TKey, TElement>(expression).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

internal sealed record QueryableGroupRow<TKey, TElement>(TKey Key, TElement Element, long Rank);

internal sealed record DistinctByFlat1<T1>(T1 C0, long Rank, long Position);

internal sealed record DistinctByFlat2<T1, T2>(T1 C0, T2 C1, long Rank, long Position);

internal sealed record DistinctByFlat3<T1, T2, T3>(T1 C0, T2 C1, T3 C2, long Rank, long Position);

internal sealed record DistinctByFlat4<T1, T2, T3, T4>(T1 C0, T2 C1, T3 C2, T4 C3, long Rank, long Position);

internal sealed record DistinctByFlat5<T1, T2, T3, T4, T5>(T1 C0, T2 C1, T3 C2, T4 C3, T5 C4, long Rank, long Position);

internal sealed record DistinctByFlat6<T1, T2, T3, T4, T5, T6>(T1 C0, T2 C1, T3 C2, T4 C3, T5 C4, T6 C5, long Rank, long Position);
