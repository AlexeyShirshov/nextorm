using System.Linq.Expressions;

namespace NextORM.Core;

internal sealed partial class NextormQueryProvider<TEntity>
{
    private static bool IsExtremeBy(MethodCallExpression call, out bool isMax, out bool orDefault)
    {
        isMax = false;
        orDefault = false;
        if (call.Method.DeclaringType == typeof(Queryable)
            && call.Method.Name is nameof(Queryable.MaxBy) or nameof(Queryable.MinBy))
        {
            isMax = call.Method.Name == nameof(Queryable.MaxBy);
            return call.Arguments.Count is 2 or 3;
        }

        if (call.Method.DeclaringType == typeof(NextormQueryableExtensions)
            && call.Method.Name is nameof(NextormQueryableExtensions.MaxByOrDefault)
                or nameof(NextormQueryableExtensions.MinByOrDefault))
        {
            isMax = call.Method.Name == nameof(NextormQueryableExtensions.MaxByOrDefault);
            orDefault = true;
            return call.Arguments.Count == 2;
        }

        return false;
    }

    private static NotSupportedException ExtremeByComparerNotSupported(MethodCallExpression call)
        => new($"NextORM does not support Queryable.{call.Method.Name} with a custom comparer: " +
               "the comparer overloads have no engine extremum-by-key equivalent and are not translated " +
               "(mirroring linq2db). Call the overload without a comparer; keys then compare with " +
               "Comparer<TKey>.Default semantics (null is the smallest key).");

    private object? ExecuteExtremeByBoxed(MethodCallExpression call, bool isMax, bool orDefault)
    {
        Func<MethodCallExpression, bool, bool, object?> execute = ExecuteExtremeByCoreBoxed<TEntity>;
        return execute.Method.GetGenericMethodDefinition().MakeGenericMethod(call.Type)
            .CreateDelegate<Func<MethodCallExpression, bool, bool, object?>>(this)(call, isMax, orDefault);
    }

    private object? ExecuteExtremeByCoreBoxed<TElement>(MethodCallExpression call, bool isMax, bool orDefault)
        => ExecuteExtremeByCore<TElement>(call, isMax, orDefault);

    private object? ExecuteExtremeByCore<TElement>(MethodCallExpression call, bool isMax, bool orDefault)
    {
        if (call.Arguments.Count != 2
            || call.Arguments[1] is not UnaryExpression
                { NodeType: ExpressionType.Quote, Operand: LambdaExpression selector })
            throw TerminalNotSupported(call);

        var command = TranslateCommandSource<TElement>(call.Arguments[0], out var isEmpty);
        if (isEmpty)
        {
            if (orDefault)
                return default(TElement);
            throw new InvalidOperationException("Sequence contains no elements");
        }

        var extreme = command.Paging.IsEmpty && !command.Paging.HasWithTies
            && command.UnionQuery is null && command.DistinctOn is null && command.LimitBy is null
            ? command.WithExtremeBy(selector, isMax)
            : WrapExtremeBy(command, selector, isMax);

        using var rows = extreme.ToEnumerable().GetEnumerator();
        if (rows.MoveNext())
            return rows.Current;

        if (orDefault)
            return default(TElement);

        throw new InvalidOperationException("Sequence contains no elements");
    }

    // A paged, set-operation, DISTINCT ON or LIMIT BY source must first produce its own rows; the
    // extremum is then taken over that derived result. The source ordering is captured as the
    // tie-break (rebound onto the derived output columns) ahead of the deterministic fallback.
    private static QueryCommand<TElement> WrapExtremeBy<TElement>(
        QueryCommand<TElement> command, LambdaExpression selector, bool isMax)
    {
        var context = command.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
        var reboundSorting = command.Sorting is { Length: > 0 } sorting
            ? TryBindDerivedSorting(command, sorting)
            : [];
        if (reboundSorting is null)
            throw MissingDerivedSortKey();

        var reboundKey = FindDerivedSortKey<TElement>(command.ProjectionExpression, new Sorting(selector))
            ?? throw new NotSupportedException(
                "NextORM LINQ MaxBy/MinBy cannot bind its key selector on the derived source: the key must be built from the projected output columns.");

        var keys = ExtremeBySupport.BuildExtremeSortKeys(reboundKey, isMax);
        var sourceOrdering = ExtremeBySupport.RemoveSortKeysAlreadyPresent(reboundSorting, keys);
        var fallback = ExtremeBySupport.BuildFallbackSortKeys<TElement>(context is InMemoryDataContext);
        fallback = ExtremeBySupport.RemoveFallbackSortKeysAlreadyPresent(fallback, keys, sourceOrdering);
        var limited = WrapResult(WithoutPresentationOrder(command)).Limit(1);
        limited.SetSorting([.. keys, .. sourceOrdering, .. fallback]);
        return limited;
    }
}
