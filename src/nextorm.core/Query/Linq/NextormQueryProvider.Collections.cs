using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

internal sealed partial class NextormQueryProvider<TEntity>
{
    private static readonly MethodInfo SelectManyDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.SelectMany(rows, row => Array.Empty<TEntity>()))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo SelectManyResultDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.SelectMany(rows, row => Array.Empty<TEntity>(), (left, right) => right))).Body)
        .Method.GetGenericMethodDefinition();
    private static readonly MethodInfo GroupJoinDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.GroupJoin(rows, rows, left => left, right => right, (left, group) => left))).Body)
        .Method.GetGenericMethodDefinition();

    private static bool IsCollectionOperator(MethodCallExpression call) =>
        IsOperator(call, SelectManyDefinition) || IsOperator(call, SelectManyResultDefinition)
        || IsOperator(call, GroupJoinDefinition);

    private EntityBuilder<TInput> TranslateCollectionSource<TInput>(Expression expression)
    {
        if (_rootCommand is null && typeof(TInput) == typeof(TEntity) && IsOwnedSource(expression))
            return (EntityBuilder<TInput>)(object)TranslateSource(expression);

        var command = TranslateCommandSource<TInput>(expression, out var isEmpty);
        if (command.DataContext is InMemoryDataContext)
            return ToCollectionSource(command, isEmpty);

        var context = command.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
        if (!isEmpty && command.Sorting is { Length: > 0 })
            throw new NotSupportedException("NextORM LINQ SelectMany requires unordered SQL operands.");

        return context.From(isEmpty ? ExportEmpty(command) : command);
    }

    private static EntityBuilder<TInput> ToCollectionSource<TInput>(QueryCommand<TInput> command, bool isEmpty)
    {
        if (command.DataContext is not InMemoryDataContext context)
            throw new NotSupportedException("NextORM LINQ SelectMany and GroupJoin are only available on the in-memory provider.");

        return context.From(isEmpty ? ExportEmpty(command) : command);
    }

    private QueryCommand<TResult> TranslateCollection<TResult>(MethodCallExpression call)
    {
        var arguments = call.Method.GetGenericArguments();
        if (GetCommandElementType(call) != typeof(TResult))
            throw UnsupportedShape();

        if (IsOperator(call, GroupJoinDefinition))
        {
            Func<MethodCallExpression, QueryCommand<TResult>> groupJoin = TranslateGroupJoin<TEntity, TEntity, int, TResult>;
            return groupJoin.Method.GetGenericMethodDefinition().MakeGenericMethod(arguments)
                .CreateDelegate<Func<MethodCallExpression, QueryCommand<TResult>>>(this)(call);
        }

        if (IsOperator(call, SelectManyDefinition))
        {
            Func<MethodCallExpression, QueryCommand<TResult>> flatten = TranslateSelectMany<TEntity, TResult>;
            return flatten.Method.GetGenericMethodDefinition().MakeGenericMethod(arguments)
                .CreateDelegate<Func<MethodCallExpression, QueryCommand<TResult>>>(this)(call);
        }

        Func<MethodCallExpression, QueryCommand<TResult>> selectMany = TranslateSelectMany<TEntity, TEntity, TResult>;
        return selectMany.Method.GetGenericMethodDefinition().MakeGenericMethod(arguments)
            .CreateDelegate<Func<MethodCallExpression, QueryCommand<TResult>>>(this)(call);
    }

    private QueryCommand<TResult> TranslateSelectMany<TInput, TResult>(MethodCallExpression call)
    {
        var selector = GetCollectionLambda<Func<TInput, IEnumerable<TResult>>>(call.Arguments[1]);
        var left = TranslateCollectionSource<TInput>(call.Arguments[0]);
        return left.DataProvider is InMemoryDataContext
            ? left.SelectMany(selector).Select(static value => value)
            : TranslateSqlSelectMany(left, selector, static (_, right) => right);
    }

    private QueryCommand<TResult> TranslateSelectMany<TInput, TCollection, TResult>(MethodCallExpression call)
    {
        var collection = GetCollectionLambda<Func<TInput, IEnumerable<TCollection>>>(call.Arguments[1]);
        var result = GetCollectionLambda<Func<TInput, TCollection, TResult>>(call.Arguments[2]);
        var left = TranslateCollectionSource<TInput>(call.Arguments[0]);
        return left.DataProvider is InMemoryDataContext
            ? left.SelectMany(collection, result).Select(static value => value)
            : TranslateSqlSelectMany(left, collection, result);
    }

    private static QueryCommand<TResult> TranslateSqlSelectMany<TInput, TCollection, TResult>(
        EntityBuilder<TInput> left,
        Expression<Func<TInput, IEnumerable<TCollection>>> collection,
        Expression<Func<TInput, TCollection, TResult>> result)
    {
        var source = TypeFacts.UnwrapConvert(collection.Body);
        var inner = Expression.Parameter(typeof(TCollection), "inner");
        var predicates = new Stack<Expression>();
        while (source is MethodCallExpression filter && IsOperator(filter, WhereDefinition))
        {
            var predicate = GetCollectionLambda<Func<TCollection, bool>>(filter.Arguments[1]);
            predicates.Push(JoinIntoSpecHelpers.ReplaceParameter(predicate.Body, predicate.Parameters[0], inner));
            source = filter.Arguments[0];
        }

        if (ReadCapturedSource(source) is not IQueryable<TCollection> { Provider: INextormQueryProvider provider } query)
            throw new NotSupportedException("SelectMany over arbitrary CLR collections is only available on the in-memory provider. SQL SelectMany requires a captured native query, optionally followed by Queryable.Where.");

        var right = provider.TranslateOperand<TCollection>(query.Expression, out var isEmpty);
        if (!ReferenceEquals(left.DataProvider, right.DataContext))
            throw new NotSupportedException("NextORM LINQ SelectMany operands must use the same data context.");
        if (!left.Paging.IsEmpty || left.Sorting is { Count: > 0 } || (!isEmpty && right.Sorting is { Length: > 0 }))
            throw new NotSupportedException("NextORM LINQ SelectMany requires unordered SQL operands with paging inside a derived query.");
        if (isEmpty)
            right = ExportEmpty(right);

        if (predicates.Count == 0)
            return ProjectJoin(left.CrossJoin(right), result);

        var match = predicates.Pop();
        while (predicates.TryPop(out var predicate))
            match = Expression.AndAlso(match, predicate);

        var condition = Expression.Lambda<Func<TInput, TCollection, bool>>(match, collection.Parameters[0], inner);
        return ProjectJoin(left.Join(right, condition), result);
    }

    private static object? ReadCapturedSource(Expression source)
    {
        if (source is ConstantExpression constant)
            return constant.Value;

        // Do not invoke a user method or property getter to discover the SQL operand.
        if (source is MemberExpression { Member: FieldInfo field, Expression: { } owner }
            && ReadCapturedSource(owner) is { } target)
            return field.GetValue(target);

        return null;
    }

    private QueryCommand<TResult> TranslateGroupJoin<TInput, TInner, TKey, TResult>(MethodCallExpression call)
    {
        var left = TranslateCollectionSource<TInput>(call.Arguments[0]);
        if (left.DataProvider is not InMemoryDataContext)
            throw new NotSupportedException("NextORM LINQ GroupJoin is only available on the in-memory provider.");
        var rightProvider = FindOperandProvider(call.Arguments[1])
            ?? throw new NotSupportedException("NextORM LINQ group joins require two native NextORM queries.");
        var rightCommand = rightProvider.TranslateOperand<TInner>(call.Arguments[1], out var isEmpty);
        var right = ToCollectionSource(rightCommand, isEmpty);
        if (!ReferenceEquals(left.DataProvider, right.DataProvider))
            throw new NotSupportedException("NextORM LINQ group join operands must use the same data context.");

        var outerKey = GetCollectionLambda<Func<TInput, TKey>>(call.Arguments[2]);
        var innerKey = GetCollectionLambda<Func<TInner, TKey>>(call.Arguments[3]);
        var result = GetCollectionLambda<Func<TInput, IEnumerable<TInner>, TResult>>(call.Arguments[4]);
        return left.GroupJoin(right, outerKey, innerKey, result).Select(static value => value);
    }

    private static Expression<TDelegate> GetCollectionLambda<TDelegate>(Expression expression) =>
        expression is UnaryExpression { NodeType: ExpressionType.Quote, Operand: Expression<TDelegate> lambda }
            ? lambda
            : throw UnsupportedShape();
}
