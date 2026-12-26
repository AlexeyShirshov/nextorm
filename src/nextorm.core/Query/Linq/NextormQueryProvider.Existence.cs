using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

internal sealed partial class NextormQueryProvider<TEntity>
{
    private static readonly MethodInfo AnyDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, bool>>)
            (rows => Queryable.Any(rows))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo AnyPredicateDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, bool>>)
            (rows => Queryable.Any(rows, row => true))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo AllDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, bool>>)
            (rows => Queryable.All(rows, row => true))).Body).Method.GetGenericMethodDefinition();
    private static readonly MethodInfo ContainsDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, TEntity, bool>>)
            ((rows, item) => Queryable.Contains(rows, item))).Body).Method.GetGenericMethodDefinition();

    private static bool IsExistenceTerminal(MethodCallExpression call) =>
        IsOperator(call, AnyDefinition) || IsOperator(call, AnyPredicateDefinition)
        || IsOperator(call, AllDefinition) || IsOperator(call, ContainsDefinition);

    private bool ExecuteExistenceTerminal(MethodCallExpression call)
    {
        var input = call.Arguments[0];
        var all = IsOperator(call, AllDefinition);
        var contains = IsOperator(call, ContainsDefinition);
        if (!contains && input is MethodCallExpression grouping && IsGrouping(grouping))
        {
            var groupPredicate = call.Arguments.Count == 2 ? (LambdaExpression)((UnaryExpression)call.Arguments[1]).Operand : null;
            if (all)
            {
                var fails = Expression.Condition(groupPredicate!.Body, Expression.Constant(false), Expression.Constant(true));
                groupPredicate = Expression.Lambda(fails, groupPredicate.Parameters);
            }

            var grouped = TranslateGroupTerminal(grouping, groupPredicate);
            var context = grouped.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
            return ExecuteExists(context.From(grouped)) != all;
        }

        if (!contains && input is MethodCallExpression)
        {
            Expression selection = input;
            if (all && call.Arguments[1] is UnaryExpression { Operand: LambdaExpression allPredicate })
            {
                // The logical operator binds a standalone EXISTS to the query registry before
                // CASE checks the condition; SQL UNKNOWN still fails the predicate.
                var condition = Expression.OrElse(allPredicate.Body, Expression.Constant(false));
                var fails = Expression.Condition(condition, Expression.Constant(false), Expression.Constant(true));
                selection = Expression.Call(WhereDefinition.MakeGenericMethod(allPredicate.Parameters[0].Type),
                    input, Expression.Quote(Expression.Lambda(fails, allPredicate.Parameters)));
            }
            else if (call.Arguments.Count == 2)
            {
                selection = ApplyTerminalPredicate(call);
            }

            if (RewriteBufferedGroupJoinTerminal(selection, AnyDefinition) is { } groupedAny)
                return Execute<bool>(groupedAny) != all;
        }

        if (_rootCommand is null && !contains && call.Arguments.Count == 2 && IsOwnedSource(input)
            && call.Arguments[1] is UnaryExpression
                { NodeType: ExpressionType.Quote, Operand: Expression<Func<TEntity, bool>> predicate })
            return IsMatch(TranslateSource(input), predicate, all);

        if (_rootCommand is null && call.Arguments.Count == 1 && IsOwnedSource(input))
            return TranslateSource(input).Any();

        if (input is MethodCallExpression command && IsCommand(command))
        {
            Func<MethodCallExpression, bool, bool, bool> execute = ExecuteProjectedExistence<TEntity>;
            return execute.Method.GetGenericMethodDefinition().MakeGenericMethod(GetCommandElementType(command))
                .CreateDelegate<Func<MethodCallExpression, bool, bool, bool>>(this)(call, all, contains);
        }

        if (IsRoot(input) && _rootCommand is not null)
            return ExecuteProjectedExistence<TEntity>(call, all, contains);

        throw TerminalNotSupported(call);
    }

    private bool ExecuteProjectedExistence<TResult>(MethodCallExpression call, bool all, bool contains)
    {
        var source = PrepareProjectedExistence<TResult>(call.Arguments[0]);
        if (source is null)
            return all;
        if (call.Arguments.Count == 1)
            return ExecuteExists(source);

        Expression<Func<TResult, bool>> predicate;
        if (contains)
        {
            var parameter = Expression.Parameter(typeof(TResult), "row");
            // Queryable.Contains without a comparer is supported for native scalar values.
            if (!RawMapperFactory.IsScalarType(typeof(TResult)) || typeof(TResult) == typeof(byte[])
                || call.Arguments[1].Type != typeof(TResult))
                throw TerminalNotSupported(call);

            var item = call.Arguments[1];
            if (item is ConstantExpression { Value: not null } literal)
            {
                // Bind non-null values as parameters, including boxed values of nullable types.
                var value = (TResult)literal.Value;
                Expression<Func<TResult>> parameterValue = () => value;
                item = parameterValue.Body;
            }

            predicate = Expression.Lambda<Func<TResult, bool>>(
                Expression.Equal(parameter, item), parameter);
        }
        else if (call.Arguments[1] is UnaryExpression
            { NodeType: ExpressionType.Quote, Operand: Expression<Func<TResult, bool>> condition })
            predicate = condition;
        else
            throw TerminalNotSupported(call);

        return IsMatch(source, predicate, all);
    }

    private EntityBuilder<TResult>? PrepareProjectedExistence<TResult>(Expression input)
    {
        var command = TranslateCommandSource<TResult>(input, out var isEmpty);
        if (isEmpty)
            return null;

        // Existence checks do not materialize rows, but incompatible Cast must still fail.
        if (command.IncompatibleCastFailure() is { } failure)
            throw failure;

        var context = command.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
        return context.From(WithoutPresentationOrder(command));
    }

    private static bool IsMatch<TResult>(
        EntityBuilder<TResult> source, Expression<Func<TResult, bool>> predicate, bool all)
    {
        if (!all)
            return ExecuteExists(source.Where(predicate));

        // A row for which the predicate is SQL UNKNOWN must also fail All.
        var fails = Expression.Lambda<Func<TResult, bool>>(
            Expression.Condition(predicate.Body, Expression.Constant(false), Expression.Constant(true)),
            predicate.Parameters);
        return !ExecuteExists(source.Where(fails));
    }

    private static bool ExecuteExists<TResult>(EntityBuilder<TResult> source) =>
        source.IsShardScoped ? source.Any() : source.AnyCommand().ExecuteScalar();
}
