using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

internal sealed partial class NextormQueryProvider<TEntity>
{
    private static readonly MethodInfo JoinDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.Join(rows, rows, left => left, right => right, (left, right) => left))).Body)
        .Method.GetGenericMethodDefinition();
    private static readonly MethodInfo LeftJoinDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.LeftJoin(rows, rows, left => left, right => right, (left, right) => left))).Body)
        .Method.GetGenericMethodDefinition();
    private static readonly MethodInfo RightJoinDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.RightJoin(rows, rows, left => left, right => right, (left, right) => right))).Body)
        .Method.GetGenericMethodDefinition();

    private static bool IsJoin(MethodCallExpression call) =>
        IsOperator(call, JoinDefinition) || IsOperator(call, LeftJoinDefinition) || IsOperator(call, RightJoinDefinition);

    private delegate QueryCommand<T> JoinTranslator<T>(MethodCallExpression call, out bool isEmpty);

    private QueryCommand<TResult> TranslateJoin<TResult>(MethodCallExpression call, out bool isEmpty)
    {
        var types = call.Method.GetGenericArguments();
        if (types[3] != typeof(TResult))
            throw UnsupportedShape();

        JoinTranslator<TResult> translate = TranslateJoinCore<TEntity, TEntity, int, TResult>;
        return translate.Method.GetGenericMethodDefinition().MakeGenericMethod(types)
            .CreateDelegate<JoinTranslator<TResult>>(this)(call, out isEmpty);
    }

    private QueryCommand<TResult> TranslateJoinCore<TLeft, TRight, TKey, TResult>(MethodCallExpression call, out bool isEmpty)
    {
        var leftExpression = call.Arguments[0];
        var joinType = IsOperator(call, LeftJoinDefinition) ? JoinType.Left
            : IsOperator(call, RightJoinDefinition) ? JoinType.Right : JoinType.Inner;
        var leftKey = GetCollectionLambda<Func<TLeft, TKey>>(call.Arguments[2]);
        var rightKey = GetCollectionLambda<Func<TRight, TKey>>(call.Arguments[3]);
        var selector = GetCollectionLambda<Func<TLeft, TRight, TResult>>(call.Arguments[4]);
        var rightProvider = FindOperandProvider(call.Arguments[1])
            ?? throw new NotSupportedException("NextORM LINQ joins require two native NextORM queries.");
        var right = rightProvider.TranslateOperand<TRight>(call.Arguments[1], out var rightEmpty);

        if (joinType != JoinType.Inner && _source.DataProvider is InMemoryDataContext)
        {
            var outer = TranslateCollectionSource<TLeft>(leftExpression, out _);
            var inner = ToCollectionSource(right, rightEmpty);
            EnsureJoinContext(outer.DataProvider, inner.DataProvider);
            isEmpty = false;
            return joinType == JoinType.Left
                ? InMemoryLeftJoin(outer, inner, leftKey, rightKey, selector)
                : InMemoryLeftJoin(inner, outer, rightKey, leftKey,
                    Expression.Lambda<Func<TRight, TLeft, TResult>>(selector.Body, selector.Parameters[1], selector.Parameters[0]));
        }

        EntityBuilder<TLeft> left;
        var leftEmpty = false;
        if (typeof(TLeft) == typeof(TEntity) && IsOwnedSource(leftExpression)
            && joinType != JoinType.Right)
            left = (EntityBuilder<TLeft>)(object)TranslateSource(leftExpression);
        else
        {
            var command = TranslateCommandSource<TLeft>(leftExpression, out leftEmpty);
            if (!leftEmpty && (!command.Paging.IsEmpty || command.Sorting is { Length: > 0 }))
                throw new NotSupportedException("NextORM LINQ requires an unordered, unpaged projected left join source.");

            var context = command.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
            left = context.From(leftEmpty ? ExportEmpty(command) : command);
        }

        isEmpty = (joinType != JoinType.Right && leftEmpty) || (joinType != JoinType.Left && rightEmpty);
        EnsureJoinContext(left.DataProvider, right.DataContext);
        if (!left.Paging.IsEmpty)
            throw new NotSupportedException("NextORM LINQ cannot join a paged left source.");

        var match = MatchJoinKey(leftKey.Body, rightKey.Body);
        var condition = Expression.Lambda<Func<TLeft, TRight, bool>>(match, leftKey.Parameters[0], rightKey.Parameters[0]);
        return ProjectJoin(left.JoinCore(rightEmpty ? ExportEmpty(right) : right, joinType, condition), selector, joinType);
    }

    private static void EnsureJoinContext(IDataContext? left, IDataContext? right)
    {
        if (!ReferenceEquals(left, right))
            throw new NotSupportedException("NextORM LINQ join operands must use the same data context.");
    }

    private sealed record JoinGroup<TLeft, TRight>(TLeft Row, IEnumerable<TRight> Matches);

    private static QueryCommand<TResult> InMemoryLeftJoin<TLeft, TRight, TKey, TResult>(
        EntityBuilder<TLeft> left, EntityBuilder<TRight> right,
        Expression<Func<TLeft, TKey>> leftKey, Expression<Func<TRight, TKey>> rightKey,
        Expression<Func<TLeft, TRight, TResult>> result)
    {
        if (default(TKey) is null)
        {
            var hasKey = typeof(TKey).IsValueType
                ? (Expression)Expression.Property(rightKey.Body, nameof(Nullable<int>.HasValue))
                : Expression.ReferenceNotEqual(rightKey.Body, Expression.Constant(null, typeof(TKey)));
            right = right.Where(Expression.Lambda<Func<TRight, bool>>(hasKey, rightKey.Parameters));
        }

        var groups = left.GroupJoin(right, leftKey, rightKey, static (row, matches) => new JoinGroup<TLeft, TRight>(row, matches));
        var group = Expression.Parameter(typeof(JoinGroup<TLeft, TRight>), "group");
        var body = JoinIntoSpecHelpers.ReplaceParameter(result.Body, result.Parameters[0],
            Expression.Property(group, nameof(JoinGroup<TLeft, TRight>.Row)));
        var selector = Expression.Lambda<Func<JoinGroup<TLeft, TRight>, TRight, TResult>>(body, group, result.Parameters[1]);
        return groups.SelectMany(static entry => entry.Matches.DefaultIfEmpty()!, selector).Select(static row => row);
    }

    private static QueryCommand<TResult> ProjectJoin<TLeft, TRight, TResult>(
        JoinedEntityBuilder<TLeft, TRight> joined, Expression<Func<TLeft, TRight, TResult>> selector, JoinType joinType)
    {
        var row = Expression.Parameter(typeof(Projection<TLeft, TRight>), "row");
        var first = Expression.Property(row, nameof(Projection<TLeft, TRight>.Item1));
        var second = Expression.Property(row, nameof(Projection<TLeft, TRight>.Item2));
        var body = new BindJoinResult(selector.Parameters[0], selector.Parameters[1],
            joinType == JoinType.Right ? DefaultMissingScalar(first) : first,
            joinType is JoinType.Left or JoinType.OuterApply ? DefaultMissingScalar(second) : second).Visit(selector.Body);
        return joined.Select(Expression.Lambda<Func<Projection<TLeft, TRight>, TResult>>(body, row));
    }

    private static Expression DefaultMissingScalar(MemberExpression value)
    {
        var type = value.Type;
        if (!type.IsValueType || Nullable.GetUnderlyingType(type) is not null || !RawMapperFactory.IsScalarType(type))
            return value;

        // SQL pads an unmatched row with NULL, while LINQ passes default(T) to the result selector.
        var nullable = typeof(Nullable<>).MakeGenericType(type);
        var defaultValue = Expression.Constant(RuntimeHelpers.GetUninitializedObject(type), type);
        return Expression.Coalesce(Expression.Convert(value, nullable), defaultValue);
    }

    private static Expression MatchJoinKey(Expression left, Expression right)
    {
        if (left is NewExpression leftKey && right is NewExpression rightKey
            && leftKey.Type == rightKey.Type && RelationshipKeySelectorParser.IsAnonymousType(leftKey.Type)
            && leftKey.Arguments.Count > 0 && leftKey.Arguments.Count == rightKey.Arguments.Count)
        {
            var match = MatchScalarKey(leftKey.Arguments[0], rightKey.Arguments[0], matchNulls: true);
            for (var i = 1; i < leftKey.Arguments.Count; i++)
                match = Expression.AndAlso(match, MatchScalarKey(leftKey.Arguments[i], rightKey.Arguments[i], matchNulls: true));

            return match;
        }

        return MatchScalarKey(left, right, matchNulls: false);
    }

    private static BinaryExpression MatchScalarKey(Expression left, Expression right, bool matchNulls)
    {
        var type = left.Type;
        if (type != right.Type || !RawMapperFactory.IsScalarType(type) || type == typeof(byte[]))
            throw new NotSupportedException("NextORM LINQ joins require scalar keys or flat anonymous keys with scalar components.");

        var equal = Expression.Equal(left, right);
        if (type.IsValueType && Nullable.GetUnderlyingType(type) is null)
            return equal;

        var nullKey = Expression.Constant(null, type);
        if (matchNulls)
            return Expression.OrElse(equal, Expression.AndAlso(Expression.Equal(left, nullKey), Expression.Equal(right, nullKey)));

        return Expression.AndAlso(
            Expression.AndAlso(Expression.NotEqual(left, nullKey), Expression.NotEqual(right, nullKey)), equal);
    }

    private sealed class BindJoinResult(
        ParameterExpression left, ParameterExpression right, Expression first, Expression second) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
        {
            if (node == left)
                return first;
            if (node == right)
                return second;

            return node;
        }
    }
}
