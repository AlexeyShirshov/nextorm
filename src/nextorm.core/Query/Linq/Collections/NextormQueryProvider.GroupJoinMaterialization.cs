using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

internal sealed partial class NextormQueryProvider<TEntity>
{
    private static bool IsGroupJoinCollectionResult(LambdaExpression selector) =>
        new UsesParameter(selector.Parameters[1]).Check(selector.Body)
        && IsGroupJoinMaterializationShape(selector.Body, selector.Parameters[0], selector.Parameters[1]);

    private MethodCallExpression? RewriteBufferedGroupJoinTerminal(Expression expression, MethodInfo terminal)
    {
        if (FindBufferedGroupJoin(expression) is not { } groupJoin)
            return null;

        var types = groupJoin.Method.GetGenericArguments();
        Action<Expression> validateInner = ValidateBufferedGroupJoinInner<TEntity>;
        validateInner.Method.GetGenericMethodDefinition().MakeGenericMethod(types[1])
            .CreateDelegate<Action<Expression>>(this)(groupJoin.Arguments[1]);
        return Expression.Call(terminal.MakeGenericMethod(types[0]), groupJoin.Arguments[0]);
    }

    private MethodCallExpression? FindBufferedGroupJoin(Expression expression) =>
        _source.DataProvider is not InMemoryDataContext
        && expression is MethodCallExpression call
        && MoveBufferedGroupJoinOperators(call) is { } groupJoin
        && groupJoin.Arguments[4] is UnaryExpression { Operand: LambdaExpression selector }
        && IsGroupJoinCollectionResult(selector)
            ? groupJoin : null;

    private void ValidateBufferedGroupJoinInner<TInner>(Expression operand) =>
        TranslateGroupJoinInner<TInner>(operand, out _);

    private MethodCallExpression? MoveBufferedGroupJoinOperators(MethodCallExpression call)
    {
        if (IsOperator(call, GroupJoinDefinition))
            return call.Arguments[4] is UnaryExpression { Operand: LambdaExpression selector }
                && IsGroupJoinCollectionResult(selector) ? call : null;

        var projects = IsOperator(call, SelectDefinition);
        var bindsResult = projects || IsOperator(call, WhereDefinition) || IsOrdering(call);
        if ((!bindsResult && !IsOperator(call, SkipDefinition) && !IsOperator(call, TakeDefinition)
                && !IsOperator(call, TakeRangeDefinition) && !IsOperator(call, ReverseDefinition))
            || call.Arguments[0] is not MethodCallExpression input
            || MoveBufferedGroupJoinOperators(input) is not { } groupJoin)
            return null;

        // GroupJoin emits one result per outer occurrence. Move row operations to the
        // outer input so paging counts groups and the join still reads every match.
        var outer = groupJoin.Arguments[0];
        var outerType = groupJoin.Method.GetGenericArguments()[0];
        var method = call.Method.GetGenericMethodDefinition();
        MethodCallExpression moved;
        if (bindsResult)
        {
            var result = (LambdaExpression)((UnaryExpression)groupJoin.Arguments[4]).Operand;
            var key = (LambdaExpression)((UnaryExpression)call.Arguments[1]).Operand;
            var group = result.Parameters[1];
            if (!projects && result.Body != group && (result.Body is not NewExpression { Members: not null } shape
                || !RelationshipKeySelectorParser.IsAnonymousType(shape.Type)))
                return null;

            var body = new BindBufferedGroupResult(key.Parameters[0], result.Body).Visit(key.Body);
            if (projects)
            {
                if (!IsGroupJoinMaterializationShape(body, result.Parameters[0], group))
                    return null;

                // Fold structural projections into the join selector. If it no longer uses
                // the group, the native scalar path can omit the inner query altogether.
                var resultTypes = groupJoin.Method.GetGenericArguments();
                resultTypes[3] = key.ReturnType;
                var selectorType = typeof(Func<,,>).MakeGenericType(outerType, group.Type, key.ReturnType);
                return Expression.Call(GroupJoinDefinition.MakeGenericMethod(resultTypes),
                    outer, groupJoin.Arguments[1], groupJoin.Arguments[2], groupJoin.Arguments[3],
                    Expression.Quote(Expression.Lambda(selectorType, body, result.Parameters)));
            }

            if (new UsesParameter(group).Check(body))
            {
                if (RawMapperFactory.IsScalarType(outerType))
                {
                    // Correlation needs a named column, not the bare scalar query parameter.
                    Func<MethodCallExpression, LambdaExpression, MethodCallExpression> nameScalar = NameBufferedGroupJoinScalar<TEntity, int>;
                    var groupJoinTypes = groupJoin.Method.GetGenericArguments();
                    groupJoin = nameScalar.Method.GetGenericMethodDefinition().MakeGenericMethod(outerType, groupJoinTypes[2])
                        .CreateDelegate<Func<MethodCallExpression, LambdaExpression, MethodCallExpression>>()(groupJoin, result);
                    outer = groupJoin.Arguments[0];
                    outerType = groupJoin.Method.GetGenericArguments()[0];
                    var namedResult = (LambdaExpression)((UnaryExpression)groupJoin.Arguments[4]).Operand;
                    body = JoinIntoSpecHelpers.ReplaceParameter(body, result.Parameters[0],
                        Expression.Property(namedResult.Parameters[0], nameof(GroupJoinScalar<TEntity>.Value)));
                    result = namedResult;
                }

                Func<MethodCallExpression, LambdaExpression, Expression, Expression> bind =
                    BindBufferedGroupPredicate<TEntity, TEntity, int>;
                body = bind.Method.GetGenericMethodDefinition().MakeGenericMethod(groupJoin.Method.GetGenericArguments()[..3])
                    .CreateDelegate<Func<MethodCallExpression, LambdaExpression, Expression, Expression>>(this)(groupJoin, result, body);
                if (new UsesParameter(group).Check(body))
                    return null;
            }

            var bound = Expression.Quote(Expression.Lambda(body, result.Parameters[0]));
            var types = IsOrdering(call) ? new[] { outerType, key.ReturnType } : [outerType];
            moved = Expression.Call(method.MakeGenericMethod(types), outer, bound);
        }
        else
        {
            var arguments = call.Arguments.Count == 1 ? new[] { outer } : [outer, call.Arguments[1]];
            moved = Expression.Call(method.MakeGenericMethod(outerType), arguments);
        }

        return groupJoin.Update(null, [moved, .. groupJoin.Arguments.Skip(1)]);
    }

    private static MethodCallExpression NameBufferedGroupJoinScalar<TOuter, TKey>(MethodCallExpression groupJoin, LambdaExpression result)
    {
        Expression<Func<TOuter, GroupJoinScalar<TOuter>>> projection = value => new GroupJoinScalar<TOuter> { Value = value };
        var arguments = groupJoin.Method.GetGenericArguments();
        arguments[0] = typeof(GroupJoinScalar<TOuter>);
        var select = Expression.Call(SelectDefinition.MakeGenericMethod(typeof(TOuter), arguments[0]),
            groupJoin.Arguments[0], Expression.Quote(projection));
        var outerKey = GetCollectionLambda<Func<TOuter, TKey>>(groupJoin.Arguments[2]);
        var key = BindGroupJoinScalarKey(outerKey, out var valueColumn);
        var group = result.Parameters[1];
        var selectorType = typeof(Func<,,>).MakeGenericType(arguments[0], group.Type, result.ReturnType);
        var resultBody = JoinIntoSpecHelpers.ReplaceParameter(result.Body, result.Parameters[0], valueColumn);
        var selector = Expression.Lambda(selectorType, resultBody, key.Parameters[0], group);
        return Expression.Call(GroupJoinDefinition.MakeGenericMethod(arguments), select, groupJoin.Arguments[1],
            Expression.Quote(key), groupJoin.Arguments[3], Expression.Quote(selector));
    }

    private sealed class BindBufferedGroupResult(ParameterExpression parameter, Expression result) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == parameter ? result : node;

        protected override Expression VisitMember(MemberExpression node)
        {
            var owner = Visit(node.Expression);
            if (owner is NewExpression { Members: { } members } shape
                && RelationshipKeySelectorParser.IsAnonymousType(shape.Type)
                && members.IndexOf(node.Member) is var index and >= 0)
                return shape.Arguments[index];

            return node.Update(owner);
        }
    }

    private Expression BindBufferedGroupPredicate<TOuter, TInner, TKey>(
        MethodCallExpression groupJoin, LambdaExpression result, Expression predicate)
    {
        var inner = TranslateGroupJoinInner<TInner>(groupJoin.Arguments[1], out var isEmpty);
        var context = _source.DataProvider;

        var outerKey = GetCollectionLambda<Func<TOuter, TKey>>(groupJoin.Arguments[2]);
        var innerKey = GetCollectionLambda<Func<TInner, TKey>>(groupJoin.Arguments[3]);
        var match = isEmpty ? Expression.Constant(false)
            : MatchJoinKey(JoinIntoSpecHelpers.ReplaceParameter(outerKey.Body, outerKey.Parameters[0], result.Parameters[0]),
                innerKey.Body);
        return new BindBufferedGroupAggregates<TInner>(result.Parameters[1], innerKey.Parameters[0], match,
            context.From(WithoutPresentationOrder(inner)), isEmpty).Visit(predicate);
    }

    private sealed class BindBufferedGroupAggregates<TInner>(ParameterExpression group, ParameterExpression inner,
        Expression match, EntityBuilder<TInner> source, bool isEmpty) : ExpressionVisitor
    {
        private static readonly MethodInfo WhereMethod = GetOperator(rows => rows.Where(row => true));
        private static readonly MethodInfo AnyMethod = GetOperator(rows => rows.Any());
        private static readonly MethodInfo AnyPredicateMethod = GetOperator(rows => rows.Any(row => true));
        private static readonly MethodInfo AllMethod = GetOperator(rows => rows.All(row => true));
        private static readonly MethodInfo CountMethod = GetOperator(rows => rows.Count());
        private static readonly MethodInfo CountPredicateMethod = GetOperator(rows => rows.Count(row => true));
        private static readonly MethodInfo LongCountMethod = GetOperator(rows => rows.LongCount());
        private static readonly MethodInfo LongCountPredicateMethod = GetOperator(rows => rows.LongCount(row => true));
        private static readonly Expression<Func<EntityBuilder<TInner>, Expression<Func<TInner, bool>>, bool>> Exists =
            (rows, predicate) => SqlFunctions.Sql.exists(rows.Where(predicate));
        private static readonly Expression<Func<EntityBuilder<TInner>, Expression<Func<TInner, bool>>, int>> Count =
            (rows, predicate) => rows.Where(predicate).Count();
        private static readonly Expression<Func<EntityBuilder<TInner>, Expression<Func<TInner, bool>>, long>> LongCount =
            (rows, predicate) => rows.Where(predicate).LongCount();

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Arguments.Count == 0)
                return base.VisitMethodCall(node);

            var all = IsOperator(node, AllMethod);
            var count = IsOperator(node, CountMethod) || IsOperator(node, CountPredicateMethod);
            var longCount = IsOperator(node, LongCountMethod) || IsOperator(node, LongCountPredicateMethod);
            if (!all && !count && !longCount && !IsOperator(node, AnyMethod) && !IsOperator(node, AnyPredicateMethod))
                return base.VisitMethodCall(node);

            var operand = node.Arguments[0];
            Stack<LambdaExpression>? filters = null;
            while (operand is MethodCallExpression where && IsOperator(where, WhereMethod))
            {
                (filters ??= new()).Push((LambdaExpression)where.Arguments[1]);
                operand = where.Arguments[0];
            }

            if (operand != group)
                return base.VisitMethodCall(node);

            var condition = match;
            // Keep an empty match set as a subquery: a literal cannot order a SQL Server window.
            if (!isEmpty)
            {
                if (filters is not null)
                {
                    foreach (var filterPredicate in filters)
                    {
                        var test = JoinIntoSpecHelpers.ReplaceParameter(filterPredicate.Body, filterPredicate.Parameters[0], inner);
                        condition = Expression.AndAlso(condition, test);
                    }
                }

                if (node.Arguments.Count == 2)
                {
                    var predicate = (LambdaExpression)node.Arguments[1];
                    var body = JoinIntoSpecHelpers.ReplaceParameter(predicate.Body, predicate.Parameters[0], inner);
                    // Only rows passing the preceding Where filters can violate All.
                    var test = all ? Expression.Condition(body, Expression.Constant(false), Expression.Constant(true)) : body;
                    condition = Expression.AndAlso(condition, test);
                }
            }

            var filter = Expression.Quote(Expression.Lambda<Func<TInner, bool>>(condition, inner));
            LambdaExpression template = count ? Count : longCount ? LongCount : Exists;
            var subquery = JoinIntoSpecHelpers.ReplaceParameter(template.Body, template.Parameters[0], Expression.Constant(source));
            subquery = JoinIntoSpecHelpers.ReplaceParameter(subquery, template.Parameters[1], filter);
            return all ? Expression.Not(subquery) : subquery;
        }

        private static MethodInfo GetOperator<TResult>(Expression<Func<IEnumerable<TInner>, TResult>> expression) =>
            ((MethodCallExpression)expression.Body).Method.GetGenericMethodDefinition();
    }

    private static bool IsGroupJoinMaterializationShape(Expression expression, ParameterExpression outer, ParameterExpression group) =>
        expression switch
        {
            ParameterExpression parameter => parameter == outer || parameter == group,
            MemberExpression { Expression: var owner } => owner == outer
                || owner is MemberExpression { Expression: ParameterExpression carrier, Member.DeclaringType: { IsGenericType: true } type }
                    && carrier == outer && type.GetGenericTypeDefinition() == typeof(GroupJoinScalar<TEntity>).GetGenericTypeDefinition(),
            ConstantExpression => true,
            NewExpression constructor => constructor.Arguments.All(argument =>
                IsGroupJoinMaterializationShape(argument, outer, group)),
            MemberInitExpression { NewExpression.Arguments.Count: 0 } initializer => initializer.Bindings.All(binding =>
                binding is MemberAssignment assignment && IsGroupJoinMaterializationShape(assignment.Expression, outer, group)),
            _ => false,
        };

    private static QueryCommand<TResult> TranslateMaterializedGroupJoin<TOuter, TInner, TKey, TResult>(
        EntityBuilder<TOuter> left, Sorting[]? leftSorting, LambdaExpression? leftProjection, QueryCommand<TInner> right,
        Expression<Func<TOuter, TKey>> outerKey, Expression<Func<TInner, TKey>> innerKey,
        Func<TOuter, IEnumerable<TInner>, TResult> result)
    {
        // Name scalar values before adding a window column. Once a derived source has two
        // outputs, its bare parameter no longer identifies the original scalar unambiguously.
        if (RawMapperFactory.IsScalarType(typeof(TOuter)))
        {
            var scalar = left.Select(static value => new GroupJoinScalar<TOuter> { Value = value });
            var key = BindGroupJoinScalarKey(outerKey, out var valueColumn);
            var sorting = leftSorting?.Select(sort => BindJoinSort(sort, key.Parameters[0], valueColumn)).ToArray();
            return TranslateMaterializedGroupJoin(left.DataProvider.From(scalar), sorting, scalar.ProjectionExpression,
                right, key, innerKey, (row, matches) => result(row.Value, matches));
        }

        if (RawMapperFactory.IsScalarType(typeof(TInner)))
        {
            var source = DerivePreservingOrder(right, out var sorting);
            var scalar = source.Select(static value => new GroupJoinScalar<TInner> { Value = value });
            scalar.SetSorting(sorting);
            return TranslateMaterializedGroupJoin(left, leftSorting, leftProjection, scalar, outerKey,
                BindGroupJoinScalarKey(innerKey, out _),
                (row, matches) => result(row, matches.Select(static match => match.Value).ToList()));
        }

        var outerShape = ReadGroupJoinShape<TOuter>(leftProjection);
        var innerShape = ReadGroupJoinShape<TInner>(right.ProjectionExpression);

        var match = Expression.Lambda<Func<TOuter, TInner, bool>>(
            MatchJoinKey(outerKey.Body, innerKey.Body), outerKey.Parameters[0], innerKey.Parameters[0]);
        var context = left.DataProvider;
        var numberedLeft = outerShape is null ? left.ToCommand() : left.Select(outerShape);
        var leftKeys = leftSorting is { Length: > 0 } ? leftSorting : [GroupJoinDefaultOrder(outerKey.Parameters[0], outerShape)];
        var ordinal = BuildGroupJoinOrdinal(leftKeys, outerKey.Parameters[0]);
        numberedLeft.DerivedOutputColumn = (QueryCommand.NamedRowPresenceColumn, Expression.Lambda(ordinal, outerKey.Parameters));

        var rightSource = DerivePreservingOrder(right, out var rightSorting);
        var markedRight = ReadDerived(rightSource, right);
        markedRight.DerivedOutputColumn = (QueryCommand.NamedRowPresenceColumn, rightSorting is { Length: > 0 }
            ? BuildGroupJoinOrdinal(rightSorting, innerKey.Parameters[0]) : Expression.Constant(1));

        // Give every outer occurrence its own identity before joining, including duplicate keys and rows.
        // A negative ordinal identifies left-join padding; no value from the inner object is a sentinel.
        Expression<Func<TOuter, TInner, QueryableGroupRow<TOuter, TInner>>> row = (outer, inner) =>
            new QueryableGroupRow<TOuter, TInner>(outer, inner,
                SqlFunctions.Column<long?>(inner!, QueryCommand.NamedRowPresenceColumn) == null
                    ? -SqlFunctions.Column<long>(outer!, QueryCommand.NamedRowPresenceColumn)
                    : SqlFunctions.Column<long>(outer!, QueryCommand.NamedRowPresenceColumn));
        var construction = (NewExpression)row.Body;
        if (outerShape is not null || innerShape is not null)
        {
            var outerValue = outerShape is null ? construction.Arguments[0] : ReadMarkedGroupJoinRow(outerShape, row.Parameters[0]);
            var innerValue = innerShape is null ? construction.Arguments[1] : ReadMarkedGroupJoinRow(innerShape, row.Parameters[1]);
            row = row.Update(construction.Update([outerValue, innerValue, construction.Arguments[2]]), row.Parameters);
        }

        Expression<Func<TOuter, object?>> orderLeft = outer => SqlFunctions.Column<long>(outer!, QueryCommand.NamedRowPresenceColumn);
        Expression<Func<TInner, object?>> orderRight = inner => SqlFunctions.Column<long?>(inner!, QueryCommand.NamedRowPresenceColumn);
        var rows = ProjectCollectionJoin(context.From(numberedLeft).LeftJoin(markedRight, match), row,
            [new Sorting(orderLeft)], rightSorting is null ? [] : [new Sorting(orderRight)], preserveLeft: true);
        rows.NeedsOuterJoinNullSettings = true;

        return new QueryCommand<TResult>(context, new QueryDefinition())
        {
            CollectionSlotCarrier = new BufferedGroupJoin<TOuter, TInner, TResult>(rows, result),
        };
    }

    private static Expression ReadMarkedGroupJoinRow<T>(Expression<Func<T, T>> shape, ParameterExpression source)
    {
        var row = shape.Parameters[0];
        var present = NamedRowIsPresent(ReadNamedRowPresence(row));
        var value = new BindNamedDefault(row, present, fallback: null, useOutputNames: true).Visit(shape.Body);
        var nullableRow = Expression.Condition(present, value, Expression.Constant(null, typeof(T)));
        return JoinIntoSpecHelpers.ReplaceParameter(nullableRow, row, source);
    }

    private sealed class GroupJoinScalar<T>
    {
        public T Value { get; init; } = default!;
    }

    private static Expression<Func<GroupJoinScalar<T>, TKey>> BindGroupJoinScalarKey<T, TKey>(
        Expression<Func<T, TKey>> key, out MemberExpression value)
    {
        var row = Expression.Parameter(typeof(GroupJoinScalar<T>), "row");
        value = Expression.Property(row, nameof(GroupJoinScalar<T>.Value));
        return Expression.Lambda<Func<GroupJoinScalar<T>, TKey>>(
            JoinIntoSpecHelpers.ReplaceParameter(key.Body, key.Parameters[0], value), row);
    }

    private static Expression<Func<T, T>>? ReadGroupJoinShape<T>(LambdaExpression? projection)
    {
        if (!typeof(T).IsValueType && projection?.Body is { } shape && (shape switch
            {
                NewExpression { Members.Count: > 0 } constructor => constructor.Arguments.All(value => RawMapperFactory.IsScalarType(value.Type)),
                MemberInitExpression { NewExpression.Arguments.Count: 0, Bindings.Count: > 0 } initializer =>
                    initializer.Bindings.All(binding => binding is MemberAssignment assignment && RawMapperFactory.IsScalarType(assignment.Expression.Type)),
                _ => false,
            }))
            return Reproject<T>(shape);

        if (!typeof(T).IsValueType && DataContextCache.Metadata.TryGetValue(typeof(T), out var metadata)
            && metadata.Properties.Count > 0
            && (projection?.Body is null or ParameterExpression || IsWholeMappedJoinItem<T>(projection)))
            return null;

        throw new NotSupportedException("NextORM LINQ buffered GroupJoin requires scalar, mapped reference-type, or flat named reference-type operands.");
    }

    private static Sorting GroupJoinDefaultOrder<T>(ParameterExpression row, Expression<Func<T, T>>? shape)
    {
        Expression key;
        if (shape is not null)
        {
            var member = shape.Body is NewExpression constructor ? constructor.Members![0]
                : ((MemberInitExpression)shape.Body).Bindings[0].Member;
            key = Expression.MakeMemberAccess(row, member);
        }
        else
        {
            var properties = DataContextCache.Metadata[typeof(T)].Properties;
            var property = properties.FirstOrDefault(static column => column.IsKey
                    && RawMapperFactory.IsScalarType(column.PropertyInfo.PropertyType))
                ?? properties.FirstOrDefault(static column => RawMapperFactory.IsScalarType(column.PropertyInfo.PropertyType))
                ?? throw new NotSupportedException("NextORM LINQ buffered GroupJoin needs a scalar column for numbering.");
            key = Expression.Property(row, property.PropertyInfo);
        }

        return new Sorting(Expression.Lambda<Func<T, object?>>(Expression.Convert(key, typeof(object)), row));
    }

    private static Expression BuildGroupJoinOrdinal(Sorting[] sorting, ParameterExpression row)
    {
        Expression<Func<WindowOrder[], long>> ordinal = order => SqlFunctions.Sql.RowNumber64().Over(order, null);
        var keys = Expression.NewArrayInit(typeof(WindowOrder), BuildCollectionWindowOrder(sorting, row));
        return JoinIntoSpecHelpers.ReplaceParameter(ordinal.Body, ordinal.Parameters[0], keys);
    }

    private sealed class BufferedGroupJoin<TOuter, TInner, TResult>(
        QueryCommand<QueryableGroupRow<TOuter, TInner>> rows,
        Func<TOuter, IEnumerable<TInner>, TResult> result)
        : CollectionSlotCarrier<TResult>, IBufferedGroupJoinCarrier, IAsyncCollectionSlotCarrier<TResult>
    {
        internal override string UnsupportedTerminal() =>
            "NextORM LINQ GroupJoin with a collection result supports enumeration and list and array materialization, synchronously or asynchronously.";

        internal override List<TResult> ToList(ReadOnlySpan<object?> @params) =>
            CollectGroups(rows.ToList(@params), CancellationToken.None);

        async Task<List<TResult>> IAsyncCollectionSlotCarrier<TResult>.ToListAsync(CancellationToken cancellationToken, object[] args)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var materialized = await rows.ToListAsync(cancellationToken, args).ConfigureAwait(false);
            return CollectGroups(materialized, cancellationToken);
        }

        private List<TResult> CollectGroups(List<QueryableGroupRow<TOuter, TInner>> materialized, CancellationToken cancellationToken)
        {
            var output = new List<TResult>();
            List<TInner>? group = null;
            TOuter outer = default!;
            long ordinal = 0;
            foreach (var row in materialized)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var current = Math.Abs(row.Rank);
                if (current != ordinal)
                {
                    if (group is not null)
                        output.Add(result(outer, group));

                    ordinal = current;
                    outer = row.Key;
                    group = [];
                }

                if (row.Rank > 0)
                    group!.Add(row.Element);
            }

            if (group is not null)
                output.Add(result(outer, group));

            return output;
        }
    }
}

internal interface IBufferedGroupJoinCarrier;
