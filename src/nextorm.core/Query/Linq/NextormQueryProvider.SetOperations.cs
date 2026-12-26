using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;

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
    private static readonly MethodInfo UnionByDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.UnionBy(rows, rows, row => row == null ? null : row.ToString()))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo IntersectByDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.IntersectBy(rows, new List<string?>(), row => row == null ? null : row.ToString()))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo ExceptByDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.ExceptBy(rows, new List<string?>(), row => row == null ? null : row.ToString()))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo UnionByComparerDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.UnionBy(rows, rows, row => row == null ? null : row.ToString(), EqualityComparer<string?>.Default))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo IntersectByComparerDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.IntersectBy(rows, new List<string?>(), row => row == null ? null : row.ToString(), EqualityComparer<string?>.Default))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo ExceptByComparerDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.ExceptBy(rows, new List<string?>(), row => row == null ? null : row.ToString(), EqualityComparer<string?>.Default))).Body).Method.GetGenericMethodDefinition();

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
        if (IsOperator(call, UnionByDefinition) || IsOperator(call, UnionByComparerDefinition))
            return UnionType.UnionBy;
        if (IsOperator(call, IntersectByDefinition) || IsOperator(call, IntersectByComparerDefinition))
            return UnionType.IntersectBy;
        if (IsOperator(call, ExceptByDefinition) || IsOperator(call, ExceptByComparerDefinition))
            return UnionType.ExceptBy;

        return UnionType.None;
    }

    private static string KeyedOperationName(UnionType operation) => operation switch
    {
        UnionType.UnionBy => "UnionBy",
        UnionType.IntersectBy => "IntersectBy",
        UnionType.ExceptBy => "ExceptBy",
        _ => operation.ToString(),
    };

    private QueryCommand<TResult> TranslateKeyedSetOperation<TResult>(
        MethodCallExpression call, UnionType operation, out bool isEmpty)
    {
        if (call.Arguments.Count != 3)
            throw new NotSupportedException(
                $"NextORM does not support the comparer overload of Queryable.{KeyedOperationName(operation)}; call the overload without a comparer.");

        if (call.Arguments[2] is not UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression keySelector })
            throw UnsupportedShape();

        var keyType = call.Method.GetGenericArguments()[1];
        var core = typeof(NextormQueryProvider<TEntity>)
            .GetMethod(nameof(TranslateKeyedSetOperationCore), BindingFlags.NonPublic | BindingFlags.Instance)!
            .MakeGenericMethod(typeof(TResult), keyType);
        var args = new object?[] { call, operation, keySelector, false };
        object? result;
        try
        {
            result = core.Invoke(this, args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }

        isEmpty = (bool)args[3]!;
        return (QueryCommand<TResult>)result!;
    }

    private QueryCommand<TResult> TranslateKeyedSetOperationCore<TResult, TKey>(
        MethodCallExpression call, UnionType operation, LambdaExpression keySelector, out bool isEmpty)
    {
        var left = TranslateCommandSource<TResult>(call.Arguments[0], out var leftEmpty);
        var rightExpression = call.Arguments[1];
        var rightProvider = FindOperandProvider(rightExpression)
            ?? throw new NotSupportedException(
                "NextORM keyed set operations require two native NextORM queries; the second operand must be a NextORM query (for IntersectBy/ExceptBy, a query projecting the keys).");
        var key = (Expression<Func<TResult, TKey>>)keySelector;

        if (operation == UnionType.UnionBy)
        {
            var right = rightProvider.TranslateOperand<TResult>(rightExpression, out var rightEmpty);
            if (!ReferenceEquals(left.DataContext, right.DataContext))
                throw new NotSupportedException("NextORM set operands must use the same data context.");

            isEmpty = leftEmpty && rightEmpty;
            if (isEmpty)
                return left;
            if (leftEmpty)
            {
                var preparedRight = PrepareSetOperand(right);
                return preparedRight.UnionBy(preparedRight, key);
            }

            if (rightEmpty)
            {
                var preparedLeft = PrepareSetOperand(left);
                return preparedLeft.UnionBy(preparedLeft, key);
            }

            // The key selector is computed on the elements of both engine operands.
            return PrepareSetOperand(left).UnionBy<TKey>(PrepareSetOperand(right), key);
        }

        var rightKeys = rightProvider.TranslateOperand<TKey>(rightExpression, out var rightEmptyKeys);
        if (!ReferenceEquals(left.DataContext, rightKeys.DataContext))
            throw new NotSupportedException("NextORM set operands must use the same data context.");

        if (operation == UnionType.IntersectBy)
        {
            isEmpty = leftEmpty || rightEmptyKeys;
            if (isEmpty)
                return left;
            return PrepareSetOperand(left).IntersectBy<TKey>(PrepareSetOperand(rightKeys), key);
        }

        // ExceptBy: an empty right operand keeps the left rows, deduplicated by key.
        isEmpty = leftEmpty;
        if (isEmpty)
            return left;
        if (rightEmptyKeys)
        {
            var preparedLeft = PrepareSetOperand(left);
            return preparedLeft.UnionBy(preparedLeft, key);
        }

        return PrepareSetOperand(left).ExceptBy<TKey>(PrepareSetOperand(rightKeys), key);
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
    Task<bool> ExecuteAny<TResult>(Expression input, Expression<Func<TResult, bool>>? predicate, CancellationToken token);
    Task<TResult?> ExecuteRow<TResult>(Expression input, Expression<Func<TResult, bool>>? predicate, RowTerminal terminal, CancellationToken token);
}
