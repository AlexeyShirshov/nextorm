using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

internal sealed partial class NextormQueryProvider<TEntity>
{
    private static readonly MethodInfo ReverseDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.Reverse(rows))).Body).Method.GetGenericMethodDefinition();

    private enum RowTerminal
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

    private static RowTerminal GetRowTerminal(MethodCallExpression call)
    {
        if (call.Method.DeclaringType != typeof(Queryable))
            return RowTerminal.None;

        if (call.Arguments is [_, ConstantExpression { Value: int or Index }])
        {
            return call.Method.Name switch
            {
                nameof(Queryable.ElementAt) => RowTerminal.ElementAt,
                nameof(Queryable.ElementAtOrDefault) => RowTerminal.ElementAtOrDefault,
                _ => RowTerminal.None,
            };
        }

        if (call.Arguments.Count != 1 && call.Arguments is not [_, UnaryExpression { NodeType: ExpressionType.Quote }])
            return RowTerminal.None;

        return call.Method.Name switch
        {
            nameof(Queryable.First) => RowTerminal.First,
            nameof(Queryable.FirstOrDefault) => RowTerminal.FirstOrDefault,
            nameof(Queryable.Single) => RowTerminal.Single,
            nameof(Queryable.SingleOrDefault) => RowTerminal.SingleOrDefault,
            nameof(Queryable.Last) => RowTerminal.Last,
            nameof(Queryable.LastOrDefault) => RowTerminal.LastOrDefault,
            _ => RowTerminal.None,
        };
    }

    private object? ExecuteUntypedRow(MethodCallExpression call, RowTerminal terminal)
    {
        Func<MethodCallExpression, RowTerminal, object?> execute = ExecuteBoxedRow<TEntity>;
        return execute.Method.GetGenericMethodDefinition().MakeGenericMethod(call.Type)
            .CreateDelegate<Func<MethodCallExpression, RowTerminal, object?>>(this)(call, terminal);
    }

    private object? ExecuteBoxedRow<TResult>(MethodCallExpression call, RowTerminal terminal) =>
        ExecuteRow<TResult>(call, terminal);

    private TResult? ExecuteRow<TResult>(MethodCallExpression call, RowTerminal terminal)
    {
        var input = call.Arguments[0];
        if (terminal is RowTerminal.ElementAt or RowTerminal.ElementAtOrDefault)
            return ExecuteElementAt<TResult>(call, terminal);

        if (call.Arguments.Count == 2)
            input = ApplyTerminalPredicate(call);

        var command = TranslateCommandSource<TResult>(input, out var isEmpty);
        if (isEmpty)
        {
            if (terminal is RowTerminal.FirstOrDefault or RowTerminal.SingleOrDefault or RowTerminal.LastOrDefault)
                return default;

            throw new InvalidOperationException("Sequence contains no elements");
        }

        if (terminal is RowTerminal.Last or RowTerminal.LastOrDefault)
        {
            var reversed = ReverseOrdering(command, input);
            return terminal == RowTerminal.LastOrDefault ? reversed.FirstOrDefault() : reversed.First();
        }

        if (command.UnionQuery is not null || command.Paging.HasWithTies)
        {
            if (terminal is RowTerminal.Single or RowTerminal.SingleOrDefault)
                command = WrapResult(WithoutPresentationOrder(command));
            else
            {
                var source = DerivePreservingOrder(command, out var sorting);
                command = ReadDerived(source, command);
                command.SetSorting(sorting);
            }
        }

        // Native row terminals set a limit on the command they receive. Use a private clone,
        // and preserve an existing one-row limit when checking for a single result.
        if (command.Paging.Limit == 1 || terminal is RowTerminal.First or RowTerminal.FirstOrDefault)
        {
            var first = command.Limit(1);
            return terminal is RowTerminal.FirstOrDefault or RowTerminal.SingleOrDefault
                ? first.FirstOrDefault()
                : first.First();
        }

        var single = command.Limit(2);
        return terminal == RowTerminal.SingleOrDefault ? single.SingleOrDefault() : single.Single();
    }

    private TResult? ExecuteElementAt<TResult>(MethodCallExpression call, RowTerminal terminal)
    {
        var source = TranslateCommandSource<TResult>(call.Arguments[0], out var isEmpty);
        var value = ((ConstantExpression)call.Arguments[1]).Value;
        var offset = value is Index index ? (index.IsFromEnd ? index.Value - 1 : index.Value) : (int)value!;
        var limit = source.Paging.HasWithTies ? 0 : source.Paging.Limit;
        if (!isEmpty && offset >= 0 && (limit == 0 || offset < limit))
        {
            if (source.UnionQuery is not null || source.Sorting is not { Length: > 0 })
                throw new NotSupportedException("NextORM LINQ ElementAt requires explicit ordering on a query without set operations.");

            if (value is Index { IsFromEnd: true })
                source = ReverseOrdering(source, call.Arguments[0]);
            else if (source.Paging.HasWithTies)
                source = TryWrapOrderedPage(source) ?? throw MissingDerivedSortKey();

            using var rows = source.Page(1, checked(source.Paging.Offset + offset)).ToEnumerable().GetEnumerator();
            if (rows.MoveNext())
                return rows.Current;
        }

        if (terminal == RowTerminal.ElementAtOrDefault)
            return default;

        throw new ArgumentOutOfRangeException("index");
    }

    private QueryCommand<TResult> ReverseOrdering<TResult>(QueryCommand<TResult> source, Expression input)
    {
        if (source.UnionQuery is not null || source.Sorting is not { Length: > 0 })
            throw new NotSupportedException("NextORM LINQ reverse ordering requires an ordered query without set operations.");

        if (!source.Paging.IsEmpty)
        {
            var page = TryWrapOrderedPage(source);
            if (page is null)
            {
                if (FindInlineProjection(input) is not { } original)
                    throw MissingDerivedSortKey();

                var (select, projection, rows) = original;
                var reverse = Expression.Call(ReverseDefinition.MakeGenericMethod(projection.Parameters[0].Type), rows);
                return TranslateProjection<TResult>(select.Update(select.Object, [reverse, select.Arguments[1]]), out _);
            }

            source = page;
        }

        var reversed = (Sorting[])source.Sorting!.Clone();
        for (var i = 0; i < reversed.Length; i++)
        {
            ref var key = ref reversed[i];
            key.Direction = key.Direction == OrderDirection.Asc ? OrderDirection.Desc : OrderDirection.Asc;
            key.NullsPosition = key.NullsPosition switch
            {
                NullsPosition.First => NullsPosition.Last,
                NullsPosition.Last => NullsPosition.First,
                _ => NullsPosition.Default,
            };
        }

        var command = source.Page(0, 0);
        command.SetSorting(reversed);
        return command;
    }
}
