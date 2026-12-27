using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// Ordering axis of the in-memory provider: applies <c>ORDER BY</c> to a buffered source, including
/// the projected form that orders grouped/set-operation results by select-list column index.
/// <para>
/// The compiled key selectors are held in a caller-owned dictionary (the context's per-instance
/// <c>_sortingSelectorCache</c>), so this type is stateless and does not share compiled delegates
/// process-wide. Bodies are moved verbatim from <see cref="InMemoryDataContext"/> (F13 follow-up).
/// </para>
/// </summary>
internal static class InMemoryOrdering
{
    /// <summary>Applies the query's <c>ORDER BY</c> to a buffered source using the compiled key selectors.</summary>
    public static IEnumerable<TEntity> ApplyOrdering<TEntity>(InMemoryDataContext context, IEnumerable<TEntity> data, QueryCommand queryCommand, IDictionary<ExpressionKey, Delegate> sortingSelectorCache, Func<object, object?>? projectedMap = null, object[]? parameters = null, bool bypassCache = false)
    {
        IOrderedEnumerable<TEntity>? intData = null;
        var correlation = bypassCache && InMemoryCorrelatedSubqueryRewriter.IsNeeded(queryCommand)
            ? new InMemoryIrInterpreter.CorrelationScope()
            : null;
        var sortings = queryCommand.EnsureAnalysis().Roots.Sorting ?? queryCommand.Sorting!;
        for (var sortingIndex = 0; sortingIndex < sortings.Length; sortingIndex++)
        {
            var sorting = sortings[sortingIndex];
            var del = GetSortingSelector<TEntity>(context, sorting, queryCommand, sortingSelectorCache, sortingIndex, projectedMap, parameters, correlation);
            var nullsPosition = NullsOrderingRenderer.Validate(sorting.NullsPosition);
            var comparison = Sorting.ValidateComparison(sorting.Comparison);
            IComparer<object>? comparer = null;
            if (comparison != SortComparison.Default)
            {
                EnsureOrdinalStringKey(sorting);
                comparer = new OrdinalStringKeyComparer(comparison == SortComparison.OrdinalIgnoreCase);
            }

            if (nullsPosition == NullsPosition.Default)
            {
                // A second key must extend the previous ordering instead of replacing it: Enumerable.OrderBy
                // is a fresh stable sort, so calling it again would silently make the last key primary and
                // the earlier keys (including an explicit placement) disappear. The single-key path is
                // unchanged.
                if (intData is null)
                    intData = sorting.Direction == OrderDirection.Asc ? data.OrderBy(del, comparer) : data.OrderByDescending(del, comparer);
                else
                    intData = sorting.Direction == OrderDirection.Asc ? intData.ThenBy(del, comparer) : intData.ThenByDescending(del, comparer);
            }
            else
            {
                // Placement is direction-independent, matching the SQL oracle: the rank key groups the
                // NULLs first or last (always ascending), then the value key applies the requested
                // direction inside each group.
                var nullsFirst = nullsPosition == NullsPosition.First;
                Func<TEntity, int> rank = row => del(row) is null ? (nullsFirst ? 0 : 1) : (nullsFirst ? 1 : 0);
                var ranked = intData is null ? data.OrderBy(rank) : intData.ThenBy(rank);
                intData = sorting.Direction == OrderDirection.Asc ? ranked.ThenBy(del, comparer) : ranked.ThenByDescending(del, comparer);
            }
        }
        return intData ?? data;
    }

    /// <summary>
    /// Refuses an explicit ordinal comparison on a statically non-string key before any row is
    /// compared, so the refusal does not depend on the data (an empty or single-row source included).
    /// A key whose static type is <see cref="string"/> (or an opaque <see cref="object"/> the runtime
    /// comparer then checks per value) passes; every other static type is rejected by name.
    /// </summary>
    private static void EnsureOrdinalStringKey(Sorting sorting)
    {
        if (sorting.PreparedExpression is LambdaExpression lambda)
        {
            Expression body = lambda.Body;
            while (body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } convert
                   && convert.Type == typeof(object))
            {
                body = convert.Operand;
            }

            if (body.Type != typeof(string) && body.Type != typeof(object))
                throw OrdinalStringKeyRefusal(body.Type);
        }
    }

    private static NotSupportedException OrdinalStringKeyRefusal(Type keyType)
        => new($"Ordinal sort comparison requires a string key; the key '{keyType.Name}' is not a string. " +
               "Use SortComparison.Default for non-string keys.");

    /// <summary>Compares in-memory string keys by code point, case-folded for the ignore-case form.</summary>
    private sealed class OrdinalStringKeyComparer(bool ignoreCase) : IComparer<object>
    {
        public int Compare(object? x, object? y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x is null) return y is null ? 0 : -1;
            if (y is null) return 1;

            if (x is string left && y is string right)
                return ignoreCase ? string.Compare(left, right, StringComparison.OrdinalIgnoreCase) : string.CompareOrdinal(left, right);

            throw OrdinalStringKeyRefusal(x.GetType());
        }
    }

    /// <summary>
    /// Compiles (once per expression/command pair) the ordering key selector. Without the cache an
    /// ordered query recompiled its selector on every execution, which dominated <c>Last</c>/ordered
    /// iteration.
    /// </summary>
    private static Func<TEntity, object> GetSortingSelector<TEntity>(InMemoryDataContext context, Sorting sorting, QueryCommand queryCommand, IDictionary<ExpressionKey, Delegate> sortingSelectorCache, int sortingIndex, Func<object, object?>? projectedMap, object[]? parameters, InMemoryIrInterpreter.CorrelationScope? correlation)
    {
        // IR interpretation path (issue #551): decode the packed sorting root by its role cursor
        // and evaluate the key per row; the authored ordering lambda is not compiled.
        var correlated = InMemoryCorrelatedSubqueryRewriter.IsNeeded(queryCommand);
        {
            var analysis = queryCommand.EnsureAnalysis();
            if (sortingIndex < 0)
                sortingIndex = queryCommand.Sorting is { } sortings ? Array.IndexOf(sortings, sorting) : -1;
            if (sortingIndex >= 0 && sortingIndex < analysis.SortingCursors.Length
                && analysis.SortingCursors[sortingIndex] is { } cursor
                && InMemoryIrInterpreter.TryBuildFromCursor(analysis, cursor, out var irProgram)
                && (!correlated || irProgram!.SubqueriesByOp is { Count: > 0 } || irProgram.IsIndependentSortKey))
            {
                // #559 B-04: a sorting root authored over the PROJECTED element type (set-op
                // results ordered after Select) cannot evaluate against entity rows. When the
                // root parameter type is not the row type, project the row first (the caller's
                // map delegate — the same projection the result path applies), then evaluate.
                // The IR operand's declared source type is authoritative (the authored
                // PreparedExpression may have been re-rooted onto the entity by rewriting).
                Type? rootParamType = null;
                foreach (var op in irProgram!.Ops)
                {
                    if (op.Operand.Kind == IrOperandKind.EntitySource)
                    {
                        rootParamType = op.Operand.SourceType;
                        break;
                    }
                }
                rootParamType ??= (sorting.PreparedExpression as LambdaExpression)?.Parameters.FirstOrDefault()?.Type;
                return entity =>
                {
                    var keyRow = projectedMap is not null && rootParamType is not null
                        && !rootParamType.IsInstanceOfType(entity) ? projectedMap(entity!) : (object?)entity;
                    var env = InMemoryIrInterpreter.NewEnv(analysis, keyRow, context, parameters: parameters);
                    env.Correlation = correlation;
                    if (irProgram!.SubqueriesByOp is { Count: > 0 })
                    {
                        env.CorrelatedSort = true;
                        QueryIrDiagnostics.OnInMemoryCorrelation(QueryIrDiagnostics.Stage.InMemoryCorrelatedSortKey, queryCommand);
                    }
                    else if (correlated)
                        QueryIrDiagnostics.OnInMemoryCorrelation(QueryIrDiagnostics.Stage.InMemoryIndependentSortIrKey, queryCommand);
                    return InMemoryIrInterpreter.EvalRoot(irProgram!, env)!;
                };
            }
            if (sortingIndex >= 0)
                InMemoryIrFallbackCounters.Increment("sort");
        }

        Expression<Func<TEntity, object>> expression;
        if (correlated)
        {
            var rewritten = new InMemoryCorrelatedSubqueryRewriter(context, queryCommand).Rewrite(sorting.PreparedExpression!);
            expression = rewritten is LambdaExpression { Parameters.Count: 1 } single
                ? Expression.Lambda<Func<TEntity, object>>(
                    single.Body.Type == typeof(object) ? single.Body : Expression.Convert(single.Body, typeof(object)),
                    single.Parameters[0])
                : throw new NotSupportedException("The in-memory provider supports ORDER BY expressions that are single-parameter lambdas only.");
        }
        else
        {
            // A key over a reference type (for example string) is compiled as
            // Expression<Func<TEntity, string>>: C# elides the implicit reference conversion to object in
            // an expression tree, so the runtime cast to Expression<Func<TEntity, object>> would fail.
            // Rebuild the lambda over object instead of casting, which keeps the natural key selector for
            // every nullable value and reference type.
            expression = sorting.PreparedExpression switch
            {
                Expression<Func<TEntity, object>> typed => typed,
                LambdaExpression { Parameters.Count: 1 } lambda => Expression.Lambda<Func<TEntity, object>>(
                    lambda.Body.Type == typeof(object) ? lambda.Body : Expression.Convert(lambda.Body, typeof(object)),
                    lambda.Parameters[0]),
                _ => throw new NotSupportedException("The in-memory provider supports ORDER BY expressions that are single-parameter lambdas only."),
            };
        }

        var key = new ExpressionKey(expression, queryCommand);
        if (sortingSelectorCache.TryGetValue(key, out var cached))
            return (Func<TEntity, object>)cached;

        var compiled = expression.Compile();
        sortingSelectorCache[key] = compiled;
        return compiled;
    }

    public static IAsyncEnumerator<TEntity> OrderEnumerator<TEntity>(InMemoryDataContext context,
        IAsyncEnumerator<TEntity> source, QueryCommand command, Func<object, object?>? projectedMap,
        object[]? parameters, bool bypassCache)
        => new OrderedEnumerator<TEntity>(context, source, command, projectedMap, parameters, bypassCache);

    private sealed class OrderedEnumerator<TEntity>(InMemoryDataContext context,
        IAsyncEnumerator<TEntity> source, QueryCommand command, Func<object, object?>? projectedMap,
        object[]? parameters, bool bypassCache) : IAsyncEnumerator<TEntity>, IEnumerator<TEntity>
    {
        private IEnumerator<TEntity>? _ordered;
        private bool _sourceConsumed;

        public TEntity Current => _ordered!.Current;
        object? System.Collections.IEnumerator.Current => Current;

        public bool MoveNext()
        {
            if (_ordered is null)
            {
                if (source is not IEnumerator<TEntity>)
                    throw new NotSupportedException("Synchronous enumeration over an async in-memory source is not supported.");

                var rows = new List<TEntity>();
                _sourceConsumed = true;
                InMemoryLinqSource.Materialize(source, rows);
                StartOrdering(rows);
            }

            return _ordered!.MoveNext();
        }

        public ValueTask<bool> MoveNextAsync() =>
            _ordered is not null ? ValueTask.FromResult(_ordered.MoveNext()) : BufferAsync();

        private async ValueTask<bool> BufferAsync()
        {
            var rows = new List<TEntity>();
            _sourceConsumed = true;
            await using (source.ConfigureAwait(false))
            {
                while (await source.MoveNextAsync().ConfigureAwait(false))
                    rows.Add(source.Current);
            }

            StartOrdering(rows);
            return _ordered!.MoveNext();
        }

        private void StartOrdering(List<TEntity> rows) =>
            _ordered = ApplyOrdering(context, rows, command, context.SortingSelectorCache, projectedMap,
                parameters, bypassCache).GetEnumerator();

        public void Reset() => throw new NotSupportedException();

        public void Dispose() => _ordered?.Dispose();

        public ValueTask DisposeAsync()
        {
            Dispose();
            if (_sourceConsumed)
                return ValueTask.CompletedTask;

            _sourceConsumed = true;
            return source.DisposeAsync();
        }
    }

    /// <summary>
    /// Orders projected rows by the select-list column index, as SQL does for an <c>ORDER BY</c> on a
    /// grouped query. Expression-based ordering is not supported on grouped in-memory results.
    /// </summary>
    public static List<TResult> ApplyProjectedOrdering<TResult>(List<TResult> results, QueryCommand queryCommand)
    {
        if (queryCommand.SelectList is null)
            throw new NotSupportedException("Grouped ordering requires a select list in the in-memory provider.");

        IOrderedEnumerable<TResult>? ordered = null;
        foreach (var sorting in queryCommand.Sorting!)
        {
            if (sorting.ColumnIndex is not int columnIndex)
                throw new NotSupportedException("Grouped ordering by expression is not supported by the in-memory provider; order by column index instead.");

            var propertyName = queryCommand.SelectList[columnIndex - 1].PropertyName
                ?? throw new NotSupportedException($"{nameof(Sorting)} column {columnIndex} has no name in the in-memory provider.");
            var property = typeof(TResult).GetProperty(propertyName)
                ?? throw new NotSupportedException($"Grouped result type '{typeof(TResult).Name}' has no property '{propertyName}'.");

            object Key(TResult row) => property.GetValue(row)!;

            var comparison = Sorting.ValidateComparison(sorting.Comparison);
            IComparer<object>? comparer = null;
            if (comparison != SortComparison.Default)
            {
                if (property.PropertyType != typeof(string) && property.PropertyType != typeof(object))
                    throw OrdinalStringKeyRefusal(property.PropertyType);

                comparer = new OrdinalStringKeyComparer(comparison == SortComparison.OrdinalIgnoreCase);
            }

            var nullsPosition = NullsOrderingRenderer.Validate(sorting.NullsPosition);
            if (nullsPosition == NullsPosition.Default)
            {
                ordered = sorting.Direction == OrderDirection.Asc
                    ? (ordered is null ? results.OrderBy(Key, comparer) : ordered.ThenBy(Key, comparer))
                    : (ordered is null ? results.OrderByDescending(Key, comparer) : ordered.ThenByDescending(Key, comparer));
            }
            else
            {
                var nullsFirst = nullsPosition == NullsPosition.First;
                Func<TResult, int> rank = row => Key(row) is null ? (nullsFirst ? 0 : 1) : (nullsFirst ? 1 : 0);
                var ranked = ordered is null ? results.OrderBy(rank) : ordered.ThenBy(rank);
                ordered = sorting.Direction == OrderDirection.Asc ? ranked.ThenBy(Key, comparer) : ranked.ThenByDescending(Key, comparer);
            }
        }

        return ordered?.ToList() ?? results;
    }

    /// <summary>
    /// Orders an async source by buffering it: ordering needs the whole set before the first row can
    /// be yielded, and an <see cref="IAsyncEnumerable{T}"/> cannot be re-sorted lazily.
    /// (Ported from HEAD, where the method lived in this class before main's version replaced it.)
    /// </summary>
    public static async IAsyncEnumerable<TEntity> OrderAsyncEnumerable<TEntity>(
        InMemoryDataContext context,
        IAsyncEnumerable<TEntity> source,
        QueryCommand queryCommand,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken,
        IDictionary<ExpressionKey, Delegate> sortingSelectorCache)
    {
        var data = new List<TEntity>();
        await foreach (var item in source.WithCancellation(cancellationToken).ConfigureAwait(false))
            data.Add(item);

        foreach (var item in ApplyOrdering(context, data, queryCommand, sortingSelectorCache))
            yield return item;
    }
}
