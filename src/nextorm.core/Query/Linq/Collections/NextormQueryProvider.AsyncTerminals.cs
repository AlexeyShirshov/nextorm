using System.Linq.Expressions;

namespace NextORM.Core;

internal enum RowTerminal
{
    None,
    First,
    FirstOrDefault,
    Single,
    SingleOrDefault,
    Last,
    LastOrDefault,
    ElementAt,
    ElementAtOrDefault,
}

internal sealed partial class NextormQueryProvider<TEntity>
{
    async Task<TResult?> INextormQueryProvider.ExecuteRow<TResult>(
        Expression input, Expression<Func<TResult, bool>>? predicate, RowTerminal terminal, CancellationToken token)
        where TResult : default
    {
        input = ApplyAsyncPredicate(input, predicate);
        if (FindBufferedGroupJoin(input) is { } groupJoin)
        {
            var rows = await PrepareBufferedRow<TResult>(groupJoin, terminal).ToListAsync(token).ConfigureAwait(false);
            return FinishBufferedRow(rows, terminal, explicitDefault: null);
        }

        var (command, single) = PrepareRow<TResult>(input, terminal);
        if (command is null)
            return AllowsEmpty(terminal) ? default : throw new InvalidOperationException("Sequence contains no elements");

        if (AllowsEmpty(terminal))
            return await (single ? command.SingleOrDefaultAsync(token) : command.FirstOrDefaultAsync(token)).ConfigureAwait(false);

        return await (single ? command.SingleAsync(token) : command.FirstAsync(token)).ConfigureAwait(false);
    }

    Task<bool> INextormQueryProvider.ExecuteAny<TResult>(
        Expression input, Expression<Func<TResult, bool>>? predicate, CancellationToken token)
    {
        if (input is MethodCallExpression grouping && IsGrouping(grouping))
        {
            var grouped = TranslateGroupTerminal(grouping, predicate);
            var context = grouped.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
            return context.From(grouped).AnyAsync(token);
        }

        if (input is MethodCallExpression
            && RewriteBufferedGroupJoinTerminal(ApplyAsyncPredicate(input, predicate), AnyDefinition) is { } groupedAny)
        {
            Func<Expression, CancellationToken, Task<bool>> execute = ExecuteAnyOperand<TEntity>;
            return execute.Method.GetGenericMethodDefinition().MakeGenericMethod(groupedAny.Method.GetGenericArguments()[0])
                .CreateDelegate<Func<Expression, CancellationToken, Task<bool>>>(this)(groupedAny.Arguments[0], token);
        }

        if (_rootCommand is null && typeof(TResult) == typeof(TEntity) && IsOwnedSource(input))
        {
            var source = TranslateSource(input);
            return (predicate is Expression<Func<TEntity, bool>> condition ? source.Where(condition) : source).AnyAsync(token);
        }

        var projected = PrepareProjectedExistence<TResult>(input);
        if (projected is null)
            return Task.FromResult(false);

        return (predicate is null ? projected : projected.Where(predicate)).AnyAsync(token);
    }

    private Task<bool> ExecuteAnyOperand<TResult>(Expression input, CancellationToken token) =>
        ((INextormQueryProvider)this).ExecuteAny<TResult>(input, predicate: null, token);

    private static Expression ApplyAsyncPredicate<TResult>(Expression input, Expression<Func<TResult, bool>>? predicate) =>
        predicate is null ? input
            : Expression.Call(WhereDefinition.MakeGenericMethod(typeof(TResult)), input, Expression.Quote(predicate));
}
