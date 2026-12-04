using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

internal sealed partial class NextormQueryProvider<TEntity>
{
    private static readonly MethodInfo JoinDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.Join(rows, rows, left => left, right => right, (left, right) => left))).Body)
        .Method.GetGenericMethodDefinition();

    private delegate QueryCommand<T> JoinTranslator<T>(MethodCallExpression call, out bool isEmpty);

    private QueryCommand<TResult> TranslateJoin<TResult>(MethodCallExpression call, out bool isEmpty)
    {
        var types = call.Method.GetGenericArguments();
        if (types[3] != typeof(TResult))
            throw UnsupportedShape();

        JoinTranslator<TResult> translate = TranslateJoinCore<TEntity, TEntity, TResult>;
        return translate.Method.GetGenericMethodDefinition().MakeGenericMethod(types[0], types[1], typeof(TResult))
            .CreateDelegate<JoinTranslator<TResult>>(this)(call, out isEmpty);
    }

    private QueryCommand<TResult> TranslateJoinCore<TLeft, TRight, TResult>(MethodCallExpression call, out bool isEmpty)
    {
        var leftExpression = call.Arguments[0];
        EntityBuilder<TLeft> left;
        var leftEmpty = false;
        if (typeof(TLeft) == typeof(TEntity) && IsOwnedSource(leftExpression))
            left = (EntityBuilder<TLeft>)(object)TranslateSource(leftExpression);
        else
        {
            var command = TranslateCommandSource<TLeft>(leftExpression, out leftEmpty);
            if (!leftEmpty && (!command.Paging.IsEmpty || command.Sorting is { Length: > 0 }))
                throw new NotSupportedException("NextORM LINQ requires an unordered, unpaged projected left join source.");

            var context = command.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
            left = context.From(command);
        }

        var rightProvider = FindOperandProvider(call.Arguments[1])
            ?? throw new NotSupportedException("NextORM LINQ joins require two native NextORM queries.");
        var right = rightProvider.TranslateOperand<TRight>(call.Arguments[1], out var rightEmpty);
        isEmpty = leftEmpty || rightEmpty;
        if (!ReferenceEquals(left.DataProvider, right.DataContext))
            throw new NotSupportedException("NextORM LINQ join operands must use the same data context.");
        if (!left.Paging.IsEmpty)
            throw new NotSupportedException("NextORM LINQ cannot join a paged left source.");

        if (call.Arguments[2] is not UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression leftKey }
            || call.Arguments[3] is not UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression rightKey }
            || call.Arguments[4] is not UnaryExpression
                { NodeType: ExpressionType.Quote, Operand: Expression<Func<TLeft, TRight, TResult>> selector })
            throw UnsupportedShape();

        var match = MatchJoinKey(leftKey.Body, rightKey.Body);
        var condition = Expression.Lambda<Func<TLeft, TRight, bool>>(match, leftKey.Parameters[0], rightKey.Parameters[0]);
        return ProjectJoin(left.Join(right, condition), selector);
    }

    private static QueryCommand<TResult> ProjectJoin<TLeft, TRight, TResult>(
        JoinedEntityBuilder<TLeft, TRight> joined, Expression<Func<TLeft, TRight, TResult>> selector)
    {
        var row = Expression.Parameter(typeof(Projection<TLeft, TRight>), "row");
        var first = Expression.Property(row, nameof(Projection<TLeft, TRight>.Item1));
        var second = Expression.Property(row, nameof(Projection<TLeft, TRight>.Item2));
        var body = new BindJoinResult(selector.Parameters[0], selector.Parameters[1], first, second).Visit(selector.Body);
        return joined.Select(Expression.Lambda<Func<Projection<TLeft, TRight>, TResult>>(body, row));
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
