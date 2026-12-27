using System.Collections;
using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

/// <summary>
/// Set-operation axis of the in-memory provider: both operands of a
/// <c>UNION</c>/<c>UNION ALL</c>/<c>INTERSECT</c>/<c>EXCEPT</c> (and the <c>*ALL</c> variants) are
/// materialised and combined with SQL value semantics, then the projected ordering is applied.
/// <para>
/// The context is passed in only to reach the public <c>GetPreparedQueryCommand</c>; no instance
/// cache is touched here. Bodies are moved verbatim from <see cref="InMemoryDataContext"/> (F13
/// follow-up).
/// </para>
/// </summary>
internal static class InMemorySetOperations
{
    /// <summary>
    /// Evaluates a set operation (<c>UNION</c>/<c>UNION ALL</c>/<c>INTERSECT</c>/<c>INTERSECT ALL</c>/
    /// <c>EXCEPT</c>/<c>EXCEPT ALL</c>): both operands are materialised and combined with SQL value
    /// semantics, then the whole result is ordered/paged.
    /// </summary>
    public static IAsyncEnumerator<TResult> CreateSetOperationEnumerator<TResult>(InMemoryDataContext context, QueryCommand<TResult> queryCommand, object[]? @params, CancellationToken cancellationToken, bool bypassCache)
    {
        // A keyed set operation must be the last set operation in its chain (#510): a further
        // operation chained directly onto the keyed result is stored on the right operand node,
        // and materialising that operand would regroup the chain as
        // `left KeyedBy (right Op next)` instead of `(left KeyedBy right) Op next`. Refuse with
        // the SQL guard's reason; the supported route wraps the keyed result with From(...),
        // which arrives here as a derived source instead of a chained tail.
        if (queryCommand.UnionType is UnionType.UnionBy or UnionType.IntersectBy or UnionType.ExceptBy
            && queryCommand.UnionQuery?.UnionQuery is not null)
            throw new NotSupportedException(
                "A keyed set operation must be the last set operation in its chain; wrap the keyed result in a derived source (From(...)) before applying another set operation.");

        var left = MaterializeBuffered(context, queryCommand.CloneWithoutUnion(), @params, cancellationToken, bypassCache);

        if (queryCommand.UnionType is UnionType.UnionBy or UnionType.IntersectBy or UnionType.ExceptBy)
        {
            var keyed = CombineKeyedSet(context, queryCommand, left, @params, cancellationToken, bypassCache);
            if (queryCommand.Sorting is not null)
                keyed = InMemoryOrdering.ApplyProjectedOrdering(keyed, queryCommand);
            return new InMemoryListEnumerator<TResult>(keyed, false);
        }

        if (queryCommand.UnionQuery is not QueryCommand<TResult> rightQuery)
            throw new NotSupportedException("Set operations between different result types are not supported by the in-memory provider.");

        var right = MaterializeBuffered(context, rightQuery, @params, cancellationToken, bypassCache);

        var combined = CombineSet(left, right, queryCommand.UnionType);

        if (queryCommand.Sorting is not null)
            combined = InMemoryOrdering.ApplyProjectedOrdering(combined, queryCommand);

        return new InMemoryListEnumerator<TResult>(combined, false);
    }

    /// <summary>
    /// Fully materialises a command. Set operations are buffered, so an async source cannot be combined
    /// and is rejected instead of silently producing a wrong result.
    /// </summary>
    private static List<TResult> MaterializeBuffered<TResult>(InMemoryDataContext context, QueryCommand<TResult> queryCommand, object[]? @params, CancellationToken cancellationToken, bool bypassCache)
    {
        var enumerator = InMemoryQueryBuilder.CreateOperandEnumerator(
            context, queryCommand, @params, cancellationToken, bypassCache, applyPaging: false);


        if (enumerator is not IEnumerator<TResult> sync)
        {
            if (enumerator is IAsyncDisposable disposable)
                disposable.DisposeAsync().AsTask().GetAwaiter().GetResult();
            throw new NotSupportedException("Set operations over an async source are not supported by the in-memory provider.");
        }

        var list = new List<TResult>();
        try
        {
            while (sync.MoveNext()) list.Add(sync.Current);
        }
        finally
        {
            (sync as IDisposable)?.Dispose();
        }

        return list;
    }

    /// <summary>
    /// Evaluates a keyed set operation (#510) with the pinned rules: duplicate keys collapse to the
    /// first occurrence (left side first for <c>UnionBy</c>), and <c>null</c> keys form one key that
    /// matches <c>null</c> on the other side. The right operand of a keyed intersect/except projects
    /// the keys themselves, so it is materialized through its runtime result type.
    /// </summary>
    private static List<TResult> CombineKeyedSet<TResult>(
        InMemoryDataContext context, QueryCommand<TResult> queryCommand, List<TResult> left, object[]? @params, CancellationToken cancellationToken, bool bypassCache)
    {
        var keySelector = queryCommand.SetKeySelector
            ?? throw new NotSupportedException($"The {queryCommand.UnionType} set operation requires a key selector.");
        var keyOf = BuildKeySelector<TResult>(context, keySelector, @params);

        if (queryCommand.UnionType == UnionType.UnionBy)
        {
            if (queryCommand.UnionQuery is not QueryCommand<TResult> rightQuery)
                throw new NotSupportedException("Set operations between different result types are not supported by the in-memory provider.");
            var right = MaterializeBuffered(context, rightQuery, @params, cancellationToken, bypassCache);
            var seen = new HashSet<object?>();
            var union = new List<TResult>();
            foreach (var item in left)
                if (seen.Add(keyOf(item))) union.Add(item);
            foreach (var item in right)
                if (seen.Add(keyOf(item))) union.Add(item);
            return union;
        }

        var rightKeys = MaterializeRightKeys(context, queryCommand.UnionQuery!, @params, cancellationToken, bypassCache);
        var rightKeySet = new HashSet<object?>(rightKeys);
        var seenKeys = new HashSet<object?>();
        var result = new List<TResult>();
        foreach (var item in left)
        {
            var key = keyOf(item);
            if (!seenKeys.Add(key)) continue;
            var present = rightKeySet.Contains(key);
            if (queryCommand.UnionType == UnionType.IntersectBy ? present : !present)
                result.Add(item);
        }

        return result;
    }

    private static List<object?> MaterializeRightKeys(
        InMemoryDataContext context, QueryCommand rightQuery, object[]? @params, CancellationToken cancellationToken, bool bypassCache)
    {
        var method = typeof(InMemorySetOperations).GetMethod(
            nameof(MaterializeBuffered), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(rightQuery.ResultType!);
        var materialized = (IEnumerable)method.Invoke(null, [context, rightQuery, @params, cancellationToken, bypassCache])!;
        var keys = new List<object?>();
        foreach (var key in materialized)
            keys.Add(key);
        return keys;
    }

    private static Func<TResult, object?> BuildKeySelector<TResult>(
        InMemoryDataContext context, LambdaExpression keySelector, object[]? parameters)
    {
        if (keySelector.Parameters.Count != 1)
            throw new NotSupportedException("A keyed set operation key selector must have exactly one parameter.");
        var parameter = Expression.Parameter(typeof(TResult), keySelector.Parameters[0].Name);
        var body = new ParameterReplacementVisitor(keySelector.Parameters[0], parameter).Visit(keySelector.Body)!;
        var selector = Expression.Lambda(body, parameter);
        if (!InMemoryIrInterpreter.TryBuildFromLambda(selector, out var program))
            throw new NotSupportedException("The in-memory IR interpreter cannot build the keyed set selector.");

        // This delegate belongs to the current set execution, not to a published plan.
        return row => InMemoryIrInterpreter.EvalRoot(
            program!, InMemoryIrInterpreter.NewEnv(null, row, context, parameters: parameters));
    }

    private sealed class ParameterReplacementVisitor(ParameterExpression source, ParameterExpression replacement) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
            => ReferenceEquals(node, source) ? replacement : base.VisitParameter(node);
    }

    private static List<TResult> CombineSet<TResult>(List<TResult> left, List<TResult> right, UnionType type)
    {
        var comparer = InMemoryDistinct.GetComparer<TResult>();
        switch (type)
        {
            case UnionType.All:
            {
                var all = new List<TResult>(left.Count + right.Count);
                all.AddRange(left);
                all.AddRange(right);
                return all;
            }
            case UnionType.Distinct:
            {
                var seen = new HashSet<TResult>(comparer);
                var result = new List<TResult>();
                foreach (var item in left)
                    if (seen.Add(item)) result.Add(item);
                foreach (var item in right)
                    if (seen.Add(item)) result.Add(item);
                return result;
            }
            case UnionType.Intersect:
            {
                var rightSet = new HashSet<TResult>(right, comparer);
                var seen = new HashSet<TResult>(comparer);
                var result = new List<TResult>();
                foreach (var item in left)
                    if (rightSet.Contains(item) && seen.Add(item)) result.Add(item);
                return result;
            }
            case UnionType.IntersectAll:
            {
                var counts = CountValues(right, comparer);
                var result = new List<TResult>();
                foreach (var item in left)
                {
                    var idx = FindValue(counts, item, comparer);
                    if (idx < 0 || counts[idx].Count == 0) continue;
                    counts[idx] = (counts[idx].Value, counts[idx].Count - 1);
                    result.Add(item);
                }

                return result;
            }
            case UnionType.Except:
            {
                var rightSet = new HashSet<TResult>(right, comparer);
                var seen = new HashSet<TResult>(comparer);
                var result = new List<TResult>();
                foreach (var item in left)
                    if (!rightSet.Contains(item) && seen.Add(item)) result.Add(item);
                return result;
            }
            case UnionType.ExceptAll:
            {
                var counts = CountValues(right, comparer);
                var result = new List<TResult>();
                foreach (var item in left)
                {
                    var idx = FindValue(counts, item, comparer);
                    if (idx >= 0 && counts[idx].Count > 0)
                        counts[idx] = (counts[idx].Value, counts[idx].Count - 1);
                    else
                        result.Add(item);
                }

                return result;
            }
            default:
                throw new NotSupportedException(type.ToString("G"));
        }
    }

    private static List<(TResult Value, int Count)> CountValues<TResult>(List<TResult> values, IEqualityComparer<TResult> comparer)
    {
        var counts = new List<(TResult Value, int Count)>();
        foreach (var item in values)
        {
            var idx = FindValue(counts, item, comparer);
            if (idx < 0) counts.Add((item, 1));
            else counts[idx] = (counts[idx].Value, counts[idx].Count + 1);
        }

        return counts;
    }

    private static int FindValue<TResult>(List<(TResult Value, int Count)> counts, TResult item, IEqualityComparer<TResult> comparer)
    {
        for (var i = 0; i < counts.Count; i++)
            if (comparer.Equals(counts[i].Value, item))
                return i;
        return -1;
    }
}
