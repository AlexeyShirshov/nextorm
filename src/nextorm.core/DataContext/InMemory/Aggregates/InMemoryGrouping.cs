using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// Grouping and aggregate axis of the in-memory provider: detects a foldable aggregate projection
/// and evaluates a <c>GROUP BY</c> query in process (filter, group by key, fold <c>HAVING</c> and the
/// projection per group).
/// <para>
/// The compiled aggregate selector is cached in the caller-owned per-instance dictionary (the
/// context's <c>_aggregateSelectorCache</c>), so this type is stateless. The reflection-addressed
/// <c>CreateCompiledQuery</c> stays private on the context and is reached through the
/// <c>GetCompiledQuery</c> internal seam. Bodies are moved verbatim from <see cref="InMemoryDataContext"/>
/// (F13 follow-up).
/// </para>
/// </summary>
internal static class InMemoryGrouping
{
    public static Delegate? GetAggregateSelector<TEntity>(Expression? selectorBody, ParameterExpression? parameter, Type valueType, QueryCommand queryCommand, IDictionary<ExpressionKey, Delegate> aggregateSelectorCache)
        => GetAggregateSelectorCore<TEntity>(null!, selectorBody, parameter, valueType, queryCommand, aggregateSelectorCache);

    internal static Delegate? GetAggregateSelectorCore<TEntity>(InMemoryDataContext context, Expression? selectorBody, ParameterExpression? parameter, Type valueType, QueryCommand queryCommand, IDictionary<ExpressionKey, Delegate> aggregateSelectorCache)
    {
        if (selectorBody is null || parameter is null) return null;

        var key = new ExpressionKey(selectorBody, queryCommand);
        if (aggregateSelectorCache.TryGetValue(key, out var cached))
            return cached;

        // IR interpretation path (issue #551): pack the selector lambda once at preparation and
        // evaluate it per row; the authored selector is not compiled. Decode failure keeps the
        // legacy compiled selector (counted fallback).
        var selectorLambda = Expression.Lambda<Func<TEntity, object>>(
            selectorBody.Type == typeof(object) ? selectorBody : Expression.Convert(selectorBody, typeof(object)),
            parameter);
        if (InMemoryIrInterpreter.TryBuildFromLambda(selectorLambda, out var irProgram))
        {
            var interpreted = InMemoryIrInterpreter.CreateSelectorDelegate<TEntity>(irProgram!, valueType, context);
            aggregateSelectorCache[key] = interpreted;
            return interpreted;
        }

        InMemoryIrFallbackCounters.Increment("aggregate");
        var compiled = InMemoryAggregates.CompileSelector<TEntity>(selectorBody, parameter, valueType);
        aggregateSelectorCache[key] = compiled;
        return compiled;
    }

    /// <summary>
    /// Detects an aggregate projection (<c>SqlFunctions.Sql.min/max/sum/avg/count/...</c>) in a single-column
    /// select list, so the enumerator can compute the value over the whole source instead of mapping
    /// every row through the (CLR no-op) aggregate method.
    /// </summary>
    public static bool TryGetAggregate(QueryCommand queryCommand, out string? name, out ParameterExpression? parameter, out Expression? selectorBody)
        => TryGetAggregate(queryCommand, out name, out parameter, out selectorBody, out _, out _);

    /// <summary>
    /// As <see cref="TryGetAggregate(QueryCommand, out string?, out ParameterExpression?, out Expression?)"/>,
    /// plus the <c>string_agg</c> delimiter expression and FILTER body when the detected call is a
    /// <c>string_agg</c> (both <see langword="null"/> for every other aggregate).
    /// </summary>
    public static bool TryGetAggregate(QueryCommand queryCommand, out string? name, out ParameterExpression? parameter, out Expression? selectorBody, out Expression? delimiterBody, out Expression? filterBody)
    {
        name = null;
        parameter = null;
        selectorBody = null;
        delimiterBody = null;
        filterBody = null;

        if (queryCommand.SelectList is not [var column]) return false;
        if (column.Expression is not LambdaExpression lambda) return false;
        if (lambda.Body is not MethodCallExpression call) return false;
        if (call.Method.DeclaringType != typeof(CommonFunctions) && call.Method.DeclaringType != typeof(PostgresFunctions)) return false;
        if (!InMemoryAggregates.IsAggregate(call.Method.Name)) return false;

        name = call.Method.Name;
        parameter = lambda.Parameters.Count > 0 ? lambda.Parameters[0] : null;

        if (call.Arguments.Count > 0)
        {
            switch (call.Arguments[0])
            {
                // count() is emitted as a single empty-array argument for the params array.
                case NewArrayExpression { Expressions.Count: 0 }:
                case ConstantExpression { Value: object?[] { Length: 0 } }:
                    break;
                case NewArrayExpression { Expressions.Count: 1 } array:
                    selectorBody = array.Expressions[0];
                    break;
                case NewArrayExpression:
                    throw new NotSupportedException($"Aggregate '{name}' over multiple properties is not supported by the in-memory provider.");
                default:
                    selectorBody = call.Arguments[0];
                    break;
            }
        }

        if (name == nameof(CommonFunctions.string_agg) && call.Arguments.Count >= 2)
        {
            delimiterBody = call.Arguments[1];
            if (call.Arguments.Count >= 3)
                filterBody = InMemoryAggregates.GetAggregateFilterBody(call);
        }

        return true;
    }

    /// <summary>
    /// Prepares the rows a <c>string_agg</c> fold sees: the source in its enumeration order
    /// (query/group input order — never sorted here), screened by the aggregate FILTER when the
    /// call carries one, plus the delimiter evaluated from its expression position against the
    /// first surviving row. An empty surviving set yields a <see langword="null"/> delimiter,
    /// which the fold turns into a <see langword="null"/> result.
    /// </summary>
    public static List<TEntity> PrepareStringAggRows<TEntity>(IEnumerable<TEntity> source, Expression? delimiterBody, Expression? filterBody, ParameterExpression? parameter, out string? delimiter)
    {
        var rows = source is List<TEntity> list ? new List<TEntity>(list) : source.ToList();

        if (filterBody is not null && parameter is not null)
        {
            var predicate = InMemoryAggregates.CompileAggregateFilter<TEntity>(filterBody, parameter);
            rows = rows.Where(predicate).ToList();
        }

        delimiter = delimiterBody is not null && parameter is not null
            ? InMemoryAggregates.EvaluateDelimiter(delimiterBody, parameter, rows.FirstOrDefault())
            : null;

        return rows;
    }

    /// <summary>
    /// Evaluates a <c>GROUP BY</c> query in process: the source is filtered, grouped by the key
    /// selector, and for each group the <c>HAVING</c> predicate and the projection are evaluated with
    /// aggregate calls folded to per-group constants. ORDER BY is applied to the projected rows,
    /// matching SQL where grouping precedes ordering.
    /// </summary>
    public static IAsyncEnumerator<TResult> CreateGroupedEnumerator<TResult, TEntity>(
        InMemoryDataContext context,
        QueryCommand<TResult> queryCommand,
        InMemoryPreparedQueryCommand<TResult> cacheEntry,
        IEnumerable<TEntity> data,
        object[]? @params,
        Func<object, object[]?, bool>? boundCondition = null)
    {
        if ((queryCommand.EnsureAnalysis().Roots.ProjectionExpression ?? queryCommand.ProjectionExpression) is not LambdaExpression projection)
            throw new NotSupportedException("GroupBy requires a projection in the in-memory provider.");

        if (queryCommand.GroupingType != GroupingType.None)
            throw new NotSupportedException("The ROLLUP/CUBE grouping modifiers are not supported by the in-memory provider.");

        if (queryCommand.GroupByWithTotals)
            throw new NotSupportedException("The GROUP BY ... WITH TOTALS modifier is not supported by the in-memory provider.");

        Func<TEntity, bool>? predicate;
        if ((boundCondition ?? cacheEntry.IrState?.Condition) is { } irCondition)
        {
            predicate = row => irCondition((object)row!, @params);
        }
        else
        {
            if (cacheEntry.CompiledQuery is not InMemoryCompiledQuery<TResult, TEntity> compiled)
            {
                compiled = (InMemoryCompiledQuery<TResult, TEntity>)context.GetCompiledQuery<TResult, TEntity>(queryCommand);
                cacheEntry.CompiledQuery = compiled;
            }

            predicate = compiled.ConditionDirect;
            if (compiled.ConditionFactory is not null && @params is not null)
                predicate = compiled.ConditionFactory(@params);
        }

        var source = predicate is null ? data : data.Where(predicate);

        var entityParam = (ParameterExpression)projection.Parameters[0];
        var analysis = queryCommand.EnsureAnalysis();

        // IR interpretation path (issue #551): grouping keys, HAVING and the grouped projection
        // are decoded packed roots evaluated per group; each part falls back to the legacy
        // compiled selector only on decode failure (counted per part).
        var keyPrograms = new List<InMemoryIrInterpreter.Program>();
        var irKeys = analysis.GroupingKeyCursors.Length > 0;
        if (irKeys)
        {
            foreach (var cursor in analysis.GroupingKeyCursors)
            {
                if (cursor is not { } keyCursor
                    || !InMemoryIrInterpreter.TryBuildFromCursor(analysis, keyCursor, out var keyProgram))
                {
                    irKeys = false;
                    break;
                }
                keyPrograms.Add(keyProgram!);
            }
            if (!irKeys)
                InMemoryIrFallbackCounters.Increment("group-key");
        }

        Func<TEntity, object?>? keySelector = null;
        if (!irKeys)
        {
            var keySelectorBody = Expression.Convert(queryCommand.GroupBy!.Body, typeof(object));
            keySelector = Expression.Lambda<Func<TEntity, object?>>(keySelectorBody, (ParameterExpression)queryCommand.GroupBy.Parameters[0]).Compile();
        }

        InMemoryIrInterpreter.Program? havingProgram = null;
        if (queryCommand.Having is not null || analysis.HavingCursor is not null)
        {
            if (analysis.HavingCursor is { } havingCursor
                && InMemoryIrInterpreter.TryBuildFromCursor(analysis, havingCursor, out havingProgram))
            {
                // Interpreted below per group.
            }
            else
            {
                havingProgram = null;
                InMemoryIrFallbackCounters.Increment("group-having");
            }
        }

        var mapPrograms = new List<InMemoryIrInterpreter.Program>();
        var mapCursors = analysis.Result?.ColumnCursors;
        var mapSelectList = queryCommand.SelectList;
        var irMap = mapCursors is not null
            && mapSelectList is not null
            && mapCursors.Length == mapSelectList.Length;
        if (irMap)
        {
            foreach (var cursor in mapCursors!)
            {
                if (cursor is not { } mapCursor
                    || !InMemoryIrInterpreter.TryBuildFromCursor(analysis, mapCursor, out var mapProgram))
                {
                    irMap = false;
                    break;
                }
                mapPrograms.Add(mapProgram!);
            }
            if (!irMap)
                InMemoryIrFallbackCounters.Increment("group-map");
        }

        // Grouping by value: anonymous types and records expose structural equality. A linear scan
        // keeps null keys working without a null-hostile dictionary key.
        var keys = new List<object?>();
        var groups = new List<List<TEntity>>();
        foreach (var row in source)
        {
            var key = irKeys
                ? keyPrograms.Select(program => InMemoryIrInterpreter.EvalRoot(program,
                    InMemoryIrInterpreter.NewEnv(analysis, row, context))).ToArray()
                : keySelector!(row);
            var found = false;
            for (var i = 0; i < keys.Count; i++)
            {
                if (KeysEqual(keys[i], key))
                {
                    groups[i].Add(row);
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                keys.Add(key);
                groups.Add([row]);
            }
        }

        var results = new List<TResult>(groups.Count);
        foreach (var group in groups)
        {
            var groupRows = group.Cast<object?>().ToList();
            if (queryCommand.Having is not null || havingProgram is not null)
            {
                if (havingProgram is not null)
                {
                    var havingEnv = InMemoryIrInterpreter.NewEnv(analysis, group[0], context);
                    havingEnv.GroupRows = groupRows;
                    if (!InMemoryIrInterpreter.EvalBool(havingProgram, havingEnv)) continue;
                }
                else if (queryCommand.Having is { } havingLambda)
                {
                    var havingParam = (ParameterExpression)havingLambda.Parameters[0];
                    var havingBody = new InMemoryGroupAggregateVisitor<TEntity>(group, havingParam).Visit(havingLambda.Body);
                    var having = Expression.Lambda<Func<TEntity, bool>>(havingBody, havingParam).Compile();
                    if (!having(group[0])) continue;
                }
                else
                {
                    throw new NotSupportedException("HAVING without an authored lambda or a decodable packed root is not supported by the in-memory provider.");
                }
            }

            if (irMap)
            {
                var mapEnv = InMemoryIrInterpreter.NewEnv(analysis, group[0], context);
                mapEnv.GroupRows = groupRows;
                var values = mapPrograms
                    .Select(program => InMemoryIrInterpreter.EvalRoot(program, mapEnv))
                    .ToArray();
                var materialized = InMemoryRowMaterializer.MaterializeProjected(values, queryCommand.SelectList!, typeof(TResult));
                results.Add((TResult)InMemoryIrInterpreter.ConvertValue(materialized, typeof(TResult))!);
            }
            else
            {
                var projectionBody = new InMemoryGroupAggregateVisitor<TEntity>(group, entityParam).Visit(projection.Body);
                var map = Expression.Lambda<Func<TEntity, TResult>>(projectionBody, entityParam).Compile();
                results.Add(map(group[0]));
            }
        }

        if (queryCommand.Sorting is not null)
            results = InMemoryOrdering.ApplyProjectedOrdering(results, queryCommand);

        return new InMemoryListEnumerator<TResult>(results, queryCommand.IsDistinct);
    }
    private static bool KeysEqual(object? left, object? right)
    {
        if (left is object?[] leftVector && right is object?[] rightVector)
        {
            if (leftVector.Length != rightVector.Length)
                return false;
            for (var i = 0; i < leftVector.Length; i++)
            {
                if (!InMemoryIrInterpreter.ValuesEqual(leftVector[i], rightVector[i]))
                    return false;
            }
            return true;
        }
        return Equals(left, right);
    }

}
