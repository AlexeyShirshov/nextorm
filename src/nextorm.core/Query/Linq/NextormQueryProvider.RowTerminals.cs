using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

internal sealed partial class NextormQueryProvider<TEntity>
{
    private static readonly MethodInfo ReverseDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.Reverse(rows))).Body).Method.GetGenericMethodDefinition();

    private static RowTerminal GetRowTerminal(MethodCallExpression call)
    {
        if (call.Method.DeclaringType != typeof(Queryable))
            return RowTerminal.None;

        if (call.Method.Name is nameof(Queryable.ElementAt) or nameof(Queryable.ElementAtOrDefault))
        {
            if (call.Arguments is not [_, ConstantExpression { Value: int or Index }])
                return RowTerminal.None;

            return call.Method.Name == nameof(Queryable.ElementAt) ? RowTerminal.ElementAt : RowTerminal.ElementAtOrDefault;
        }

        var terminal = call.Method.Name switch
        {
            nameof(Queryable.First) => RowTerminal.First,
            nameof(Queryable.FirstOrDefault) => RowTerminal.FirstOrDefault,
            nameof(Queryable.Single) => RowTerminal.Single,
            nameof(Queryable.SingleOrDefault) => RowTerminal.SingleOrDefault,
            nameof(Queryable.Last) => RowTerminal.Last,
            nameof(Queryable.LastOrDefault) => RowTerminal.LastOrDefault,
            _ => RowTerminal.None,
        };

        if (call.Arguments.Count == 1 || call.Arguments is [_, UnaryExpression { NodeType: ExpressionType.Quote }])
            return terminal;

        if (terminal is RowTerminal.FirstOrDefault or RowTerminal.LastOrDefault or RowTerminal.SingleOrDefault
            && call.Arguments is [_, ConstantExpression]
                or [_, UnaryExpression { NodeType: ExpressionType.Quote }, ConstantExpression])
            return terminal;

        return RowTerminal.None;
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

        if (call.Arguments.Count >= 2 && call.Arguments[1] is UnaryExpression { NodeType: ExpressionType.Quote })
            input = ApplyTerminalPredicate(call);

        var explicitDefault = call.Arguments.Count >= 2 ? call.Arguments[^1] as ConstantExpression : null;
        if (FindBufferedGroupJoin(input) is { } groupJoin)
            return ExecuteBufferedGroupJoinRow<TResult>(groupJoin, terminal, explicitDefault);

        var (command, single) = PrepareRow<TResult>(input, terminal);
        if (command is null)
        {
            if (terminal is RowTerminal.FirstOrDefault or RowTerminal.SingleOrDefault or RowTerminal.LastOrDefault)
                return explicitDefault is null ? default : (TResult?)explicitDefault.Value;

            throw new InvalidOperationException("Sequence contains no elements");
        }

        if (explicitDefault is not null)
            return ReadRowWithDefault(command, (TResult?)explicitDefault.Value, single);

        return (single, AllowsEmpty(terminal)) switch
        {
            (true, true) => command.SingleOrDefault(),
            (true, false) => command.Single(),
            (false, true) => command.FirstOrDefault(),
            _ => command.First(),
        };
    }

    private (QueryCommand<TResult>? Command, bool Single) PrepareRow<TResult>(Expression input, RowTerminal terminal)
    {
        var command = TranslateCommandSource<TResult>(input, out var isEmpty);
        if (isEmpty)
            return default;

        if (terminal is RowTerminal.Last or RowTerminal.LastOrDefault)
            return (ReverseOrdering(command, input).Limit(1), false);

        if (command.UnionQuery is not null || command.Paging.HasWithTies)
        {
            if (terminal is RowTerminal.Single or RowTerminal.SingleOrDefault)
                command = WrapResult(WithoutPresentationOrder(command));
            else if (TryWrapOrderedPage(command) is { } ordered)
                command = ordered;
            else
            {
                var take = Expression.Call(TakeDefinition.MakeGenericMethod(typeof(TResult)), input, Expression.Constant(1));
                command = TranslatePaging<TResult>(take, out _);
            }
        }

        // Native row terminals set a limit on the command they receive. Use a private clone,
        // and preserve an existing one-row limit when checking for a single result.
        if (command.Paging.Limit == 1 || terminal is RowTerminal.First or RowTerminal.FirstOrDefault)
        {
            return (command.Limit(1), false);
        }

        return (command.Limit(2), true);
    }

    private static bool AllowsEmpty(RowTerminal terminal) =>
        terminal is RowTerminal.FirstOrDefault or RowTerminal.SingleOrDefault or RowTerminal.LastOrDefault;

    private TResult? ExecuteBufferedGroupJoinRow<TResult>(MethodCallExpression groupJoin, RowTerminal terminal,
        ConstantExpression? explicitDefault)
        => FinishBufferedRow(PrepareBufferedRow<TResult>(groupJoin, terminal).ToList(), terminal, explicitDefault);

    private QueryCommand<TResult> PrepareBufferedRow<TResult>(MethodCallExpression groupJoin, RowTerminal terminal)
    {
        var outerType = groupJoin.Method.GetGenericArguments()[0];
        var outer = groupJoin.Arguments[0];
        if (terminal is RowTerminal.Last or RowTerminal.LastOrDefault)
            outer = Expression.Call(ReverseDefinition.MakeGenericMethod(outerType), outer);

        var single = terminal is RowTerminal.Single or RowTerminal.SingleOrDefault;
        return PrepareBufferedGroupJoinPage<TResult>(groupJoin, outer, single ? 2 : 1);
    }

    private static TResult? FinishBufferedRow<TResult>(List<TResult> rows, RowTerminal terminal,
        ConstantExpression? explicitDefault)
    {
        if (rows.Count > 1)
            throw new InvalidOperationException("Sequence contains more than one element");

        if (rows.Count == 1)
            return rows[0];

        if (terminal is RowTerminal.FirstOrDefault or RowTerminal.SingleOrDefault or RowTerminal.LastOrDefault)
            return explicitDefault is null ? default : (TResult?)explicitDefault.Value;

        throw new InvalidOperationException("Sequence contains no elements");
    }

    private static TResult? ReadRowWithDefault<TResult>(QueryCommand<TResult> command, TResult? defaultValue, bool single)
    {
        using var rows = command.ToEnumerable().GetEnumerator();
        if (!rows.MoveNext())
            return defaultValue;

        var result = rows.Current;
        if (single && rows.MoveNext())
            throw new InvalidOperationException("Sequence contains more than one element");

        return result;
    }

    private TResult? ExecuteElementAt<TResult>(MethodCallExpression call, RowTerminal terminal)
    {
        var value = ((ConstantExpression)call.Arguments[1]).Value;
        var offset = value is Index index ? (index.IsFromEnd ? index.Value - 1 : index.Value) : (int)value!;
        if (FindBufferedGroupJoin(call.Arguments[0]) is { } groupJoin)
            return ExecuteBufferedGroupJoinElementAt<TResult>(groupJoin, offset, value is Index { IsFromEnd: true }, terminal);

        var source = TranslateCommandSource<TResult>(call.Arguments[0], out var isEmpty);
        var limit = source.Paging.HasWithTies ? 0 : source.Paging.Limit;
        if (!isEmpty && offset >= 0 && (limit == 0 || offset < limit))
        {
            if (source.Sorting is not { Length: > 0 })
                throw new NotSupportedException("NextORM LINQ ElementAt requires explicit ordering.");

            QueryCommand<TResult> page;
            if (value is not Index { IsFromEnd: true }
                && (source.UnionQuery is not null || source.Paging.HasWithTies))
            {
                if (TryWrapOrderedPage(source) is { } ordered)
                {
                    page = ordered.Page(1, checked(ordered.Paging.Offset + offset));
                }
                else
                {
                    var skip = Expression.Call(SkipDefinition.MakeGenericMethod(typeof(TResult)),
                        call.Arguments[0], Expression.Constant(offset));
                    var take = Expression.Call(TakeDefinition.MakeGenericMethod(typeof(TResult)), skip, Expression.Constant(1));
                    page = TranslatePaging<TResult>(take, out isEmpty);
                }
            }
            else
            {
                if (value is Index { IsFromEnd: true })
                    source = ReverseOrdering(source, call.Arguments[0]);

                page = source.Page(1, checked(source.Paging.Offset + offset));
            }

            if (!isEmpty)
            {
                using var rows = page.ToEnumerable().GetEnumerator();
                if (rows.MoveNext())
                    return rows.Current;
            }
        }

        if (terminal == RowTerminal.ElementAtOrDefault)
            return default;

        throw new ArgumentOutOfRangeException("index");
    }

    private TResult? ExecuteBufferedGroupJoinElementAt<TResult>(MethodCallExpression groupJoin, int offset, bool fromEnd,
        RowTerminal terminal)
    {
        var outer = groupJoin.Arguments[0];
        var outerType = groupJoin.Method.GetGenericArguments()[0];
        Func<Expression, int, bool> canRead = CanReadGroupJoinPosition<TEntity>;
        if (offset >= 0 && canRead.Method.GetGenericMethodDefinition().MakeGenericMethod(outerType)
                .CreateDelegate<Func<Expression, int, bool>>(this)(outer, offset))
        {
            if (fromEnd)
                outer = Expression.Call(ReverseDefinition.MakeGenericMethod(outerType), outer);

            if (offset > 0)
                outer = Expression.Call(SkipDefinition.MakeGenericMethod(outerType), outer, Expression.Constant(offset));

            var rows = ReadBufferedGroupJoinPage<TResult>(groupJoin, outer, count: 1);
            if (rows.Count != 0)
                return rows[0];
        }

        if (terminal == RowTerminal.ElementAtOrDefault)
            return default;

        throw new ArgumentOutOfRangeException("index");
    }

    private bool CanReadGroupJoinPosition<TOuter>(Expression outer, int offset)
    {
        var source = TranslateCommandSource<TOuter>(outer, out var isEmpty);
        if (isEmpty || !source.Paging.HasWithTies && source.Paging.Limit > 0 && offset >= source.Paging.Limit)
            return false;

        if (source.Sorting is not { Length: > 0 })
            throw new NotSupportedException("NextORM LINQ ElementAt requires explicit ordering.");

        return true;
    }

    private List<TResult> ReadBufferedGroupJoinPage<TResult>(MethodCallExpression groupJoin, Expression outer, int count)
        => PrepareBufferedGroupJoinPage<TResult>(groupJoin, outer, count).ToList();

    private QueryCommand<TResult> PrepareBufferedGroupJoinPage<TResult>(MethodCallExpression groupJoin, Expression outer, int count)
    {
        // Bound the outer rows before joining so each selected group retains all of its matches.
        var outerType = groupJoin.Method.GetGenericArguments()[0];
        var page = Expression.Call(TakeDefinition.MakeGenericMethod(outerType), outer, Expression.Constant(count));
        return TranslateCollection<TResult>(groupJoin.Update(null, [page, .. groupJoin.Arguments.Skip(1)]));
    }

    private QueryCommand<TResult> TranslateTailToHeadRange<TResult>(Expression input, Range range, out bool isEmpty)
    {
        var command = TranslateCommandSource<TResult>(input, out isEmpty);
        if (isEmpty)
            return command;

        var fromEnd = range.Start.Value;
        var fromStart = range.End.Value;
        if (!command.Paging.HasWithTies && command.Paging.Limit is > 0 && command.Paging.Limit <= fromStart)
            return TranslateCommandSource<TResult>(ExpandRange<TResult>(input, range.Start..Index.End), out isEmpty);

        if (command.DataContext is not { } context || context is InMemoryDataContext
            || command.Sorting is not { Length: > 0 } keys)
            throw new NotSupportedException(
                "NextORM LINQ Take with a start from the end and an end from the start requires an ordered SQL query.");

        var sorting = TryBindDerivedSorting(command, keys);
        var isScalar = RawMapperFactory.IsScalarType(typeof(TResult));
        if (sorting is not null)
        {
            if (!isScalar)
                return BuildRowTailToHeadRange(command, sorting, fromEnd, fromStart);

            return BuildTailToHeadRange(context.From(WithoutPresentationOrder(command)),
                static (TResult row) => row, sorting, fromEnd, fromStart);
        }

        if (FindInlineProjection(input) is not { } original)
            throw MissingDerivedSortKey();

        var (select, projection, rows) = original;
        if (!isScalar)
        {
            // A simple projection preserves row positions. Slice its input first so the
            // window can use keys that the named result does not expose.
            var take = TakeRangeDefinition.MakeGenericMethod(projection.Parameters[0].Type);
            var sliced = Expression.Call(take, rows, Expression.Constant(range));
            return TranslateProjection<TResult>(select.Update(select.Object, [sliced, select.Arguments[1]]), out isEmpty);
        }

        // Carry the scalar value and its position out of the same SELECT. The original
        // sort keys can stay on the input side even when the result does not expose them.
        Func<Expression, LambdaExpression, int, int, QueryCommand<TResult>> translate =
            TranslateProjectedTailToHeadRange<TEntity, TResult>;
        return translate.Method.GetGenericMethodDefinition()
            .MakeGenericMethod(projection.Parameters[0].Type, typeof(TResult))
            .CreateDelegate<Func<Expression, LambdaExpression, int, int, QueryCommand<TResult>>>(this)
            (rows, projection, fromEnd, fromStart);
    }

    private QueryCommand<TResult> TranslateProjectedTailToHeadRange<TInput, TResult>(
        Expression input, LambdaExpression projection, int fromEnd, int fromStart)
    {
        var command = TranslateCommandSource<TInput>(input, out _);
        var source = DerivePreservingOrder(command, out var sorting);
        if (sorting is not { Length: > 0 })
            throw MissingDerivedSortKey();

        return BuildTailToHeadRange(source, (Expression<Func<TInput, TResult>>)projection, sorting, fromEnd, fromStart);
    }

    private static QueryCommand<TResult> BuildTailToHeadRange<TInput, TResult>(
        EntityBuilder<TInput> source, Expression<Func<TInput, TResult>> valueSelector,
        Sorting[] sorting, int fromEnd, int fromStart)
    {
        Expression<Func<TResult, WindowOrder[], RangeRow<TResult>>> template =
            (value, order) => new RangeRow<TResult>
            {
                Value = value,
                Position = SqlFunctions.Sql.RowNumber64().Over(order, null)
            };
        var row = valueSelector.Parameters[0];
        var order = Expression.NewArrayInit(typeof(WindowOrder), BuildCollectionWindowOrder(sorting, row));
        var body = JoinIntoSpecHelpers.ReplaceParameter(template.Body, template.Parameters[1], order);
        body = JoinIntoSpecHelpers.ReplaceParameter(body, template.Parameters[0], valueSelector.Body);
        var numbered = source.Select(Expression.Lambda<Func<TInput, RangeRow<TResult>>>(body, row));
        var context = source.DataProvider;
        // Keep the last rows by position, then discard those beyond the exclusive end.
        var tail = context.From(numbered).OrderByDescending(static row => row.Position).Limit(fromEnd).ToCommand();
        var selected = context.From(tail).Where(RangeEndPredicate<RangeRow<TResult>>(static row => row.Position, fromStart));
        var result = selected.Select(static row => row.Value);
        if (sorting.Length == 1 && valueSelector.Body == row && BindCollectionSortKey(sorting[0], row) == row)
        {
            // Reapply the input's value ordering so composition can bind the sort key
            // across another derived source without exposing the row number.
            Expression<Func<RangeRow<TResult>, object?>> value = row => row.Value;
            result.SetSorting([new Sorting(value, sorting[0].NullsPosition, sorting[0].Comparison) { Direction = sorting[0].Direction }]);
        }
        else
        {
            Expression<Func<RangeRow<TResult>, object?>> position = row => row.Position;
            result.SetSorting([new Sorting(position)]);
        }

        return result;
    }

    private sealed class RangeRow<T>
    {
        public T Value { get; init; } = default!;
        public long Position { get; init; }
    }

    private const string RangePositionColumn = "__nextorm_range_position";

    private static Expression<Func<T, bool>> RangeEndPredicate<T>(Expression<Func<T, long>> position, int end)
    {
        // Each range has its own bound, even when nested ranges have the same predicate shape.
        var body = Expression.LessThanOrEqual(position.Body, Expression.Constant((long)end));
        return Expression.Lambda<Func<T, bool>>(body, position.Parameters);
    }

    private static void AddRangePosition<T>(QueryCommand<T> command, Sorting[] sorting)
    {
        var row = Expression.Parameter(typeof(T), "row");
        var order = Expression.NewArrayInit(typeof(WindowOrder), BuildCollectionWindowOrder(sorting, row));
        Expression<Func<WindowOrder[], long>> number = keys => SqlFunctions.Sql.RowNumber64().Over(keys, null);
        command.DerivedOutputColumn = (RangePositionColumn,
            JoinIntoSpecHelpers.ReplaceParameter(number.Body, number.Parameters[0], order));
    }

    private static QueryCommand<T> BuildRowTailToHeadRange<T>(
        QueryCommand<T> command, Sorting[] sorting, int fromEnd, int fromStart)
    {
        var context = command.DataContext!;
        var numbered = ReadDerived(context.From(WithoutPresentationOrder(command)), command);
        AddRangePosition(numbered, sorting);

        // The intermediate page keeps its position as a SQL column, while the final
        // projection uses the same entity or named column shape as the original input.
        Expression<Func<T, long>> position = value => SqlFunctions.Column<long>(value!, RangePositionColumn);
        var tail = ReadDerived(context.From(numbered)
            .OrderByDescending(value => SqlFunctions.Column<long>(value!, RangePositionColumn)).Limit(fromEnd), command);
        tail.DerivedOutputColumn = (RangePositionColumn, position.Body);

        var selected = context.From(tail).Where(RangeEndPredicate(position, fromStart));
        var result = ReadDerived(selected, command);
        result.SetSorting(sorting);
        return result;
    }

    private QueryCommand<TResult> ReverseOrdering<TResult>(QueryCommand<TResult> source, Expression input)
    {
        if (source.Sorting is not { Length: > 0 })
            throw new NotSupportedException("NextORM LINQ reverse ordering requires explicit ordering.");

        if (source.UnionQuery is not null || !source.Paging.IsEmpty)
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
