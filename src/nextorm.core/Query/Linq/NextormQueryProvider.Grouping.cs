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
        : IQueryable<IGrouping<TKey, TElement>>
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
