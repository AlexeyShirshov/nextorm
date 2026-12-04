using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

internal sealed partial class NextormQueryProvider<TEntity>
{
    private static readonly MethodInfo UnionDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.Union(rows, rows))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo ConcatDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.Concat(rows, rows))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo IntersectDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.Intersect(rows, rows))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo ExceptDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.Except(rows, rows))).Body).Method.GetGenericMethodDefinition();

    private static UnionType GetSetOperation(MethodCallExpression call)
    {
        if (IsOperator(call, UnionDefinition))
            return UnionType.Distinct;
        if (IsOperator(call, ConcatDefinition))
            return UnionType.All;
        if (IsOperator(call, IntersectDefinition))
            return UnionType.Intersect;
        if (IsOperator(call, ExceptDefinition))
            return UnionType.Except;

        return UnionType.None;
    }

    QueryCommand<TResult> INextormQueryProvider.TranslateOperand<TResult>(Expression expression, out bool isEmpty) =>
        TranslateCommandSource<TResult>(expression, out isEmpty);

    private QueryCommand<TResult> TranslateSetOperation<TResult>(
        MethodCallExpression call, UnionType operation, out bool isEmpty)
    {
        var left = TranslateCommandSource<TResult>(call.Arguments[0], out var leftEmpty);
        var rightExpression = call.Arguments[1];
        var rightProvider = FindOperandProvider(rightExpression)
            ?? throw new NotSupportedException("NextORM set operations require two native NextORM queries.");

        var right = rightProvider.TranslateOperand<TResult>(rightExpression, out var rightEmpty);
        if (!ReferenceEquals(left.DataContext, right.DataContext))
            throw new NotSupportedException("NextORM set operands must use the same data context.");

        isEmpty = (leftEmpty && rightEmpty)
            || (operation == UnionType.Intersect && (leftEmpty || rightEmpty))
            || (operation == UnionType.Except && leftEmpty);
        if (isEmpty)
            return left;

        if (operation == UnionType.All && (leftEmpty || rightEmpty))
            return leftEmpty ? right : left;

        if (leftEmpty || rightEmpty)
            return PrepareSetOperand(leftEmpty ? right : left).Distinct();

        left = PrepareSetOperand(left);
        right = PrepareSetOperand(right);

        return operation switch
        {
            UnionType.Distinct => left.Union(right),
            UnionType.All => left.UnionAll(right),
            UnionType.Intersect => left.Intersect(right),
            UnionType.Except => left.Except(right),
            _ => throw UnsupportedShape(),
        };
    }

    private static QueryCommand<TResult> PrepareSetOperand<TResult>(QueryCommand<TResult> command)
    {
        if (command.DataContext is InMemoryDataContext
            && (!command.Paging.IsEmpty || command.Sorting is { Length: > 0 }))
            throw new NotSupportedException("NextORM LINQ set operands must be unordered and unpaged.");

        // Set operations consume each complete operand. Keep row-selecting clauses
        // inside it and leave presentation ordering to the combined query.
        command = WithoutPresentationOrder(command);
        return command.UnionQuery is not null || !command.Paging.IsEmpty
            || command.DistinctOn is not null || command.LimitBy is not null
            ? WrapResult(command)
            : command;
    }

    private static INextormQueryProvider? FindOperandProvider(Expression expression)
    {
        while (expression is MethodCallExpression { Arguments.Count: > 0 } call)
            expression = call.Arguments[0];

        return expression is ConstantExpression { Value: IQueryable { Provider: INextormQueryProvider provider } }
            ? provider
            : null;
    }
}

internal interface INextormQueryProvider : IQueryProvider
{
    QueryCommand<TResult> TranslateOperand<TResult>(Expression expression, out bool isEmpty);
}
