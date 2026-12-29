using System.Linq.Expressions;
using System.Reflection;
using Microsoft.Extensions.Logging;

namespace NextORM.Core;

/// <summary>
/// Row-materializer axis of the in-memory provider: builds (and caches) the <c>TEntity -&gt; TResult</c>
/// delegate for a prepared command, either by reusing a scalar projection or by composing the
/// select list through <see cref="RowMaterializerBuilder"/> and <see cref="InMemoryDataContext.MapColumn"/>.
/// <para>
/// The compiled delegate is cached in the caller-owned per-instance dictionary (the context's
/// <c>_expCache</c>), so this type is stateless and shares nothing process-wide. <see cref="InMemoryDataContext.GetMap{TResult,TEntity}"/>
/// stays on the context (public API) and delegates here. Body is moved verbatim from
/// <see cref="InMemoryDataContext"/> (F13 follow-up).
/// </para>
/// </summary>
internal static class InMemoryRowMaterializer
{
    public static Func<Func<TEntity, TResult>> GetMap<TResult, TEntity>(InMemoryDataContext context, QueryCommand<TResult> queryCommand, IDictionary<ExpressionKey, Delegate> expCache)
    {
#if DEBUG
        if (!queryCommand.IsPrepared)
            throw new InvalidOperationException("Command not prepared");
#endif
        // var key = new ExpressionKey(_exp);
        // if (!(_dataProvider as SqlDataProvider).MapCache.TryGetValue(key, out var del))
        // {
        //     if (Logger?.IsEnabled(LogLevel.Information) ?? false) Logger.LogInformation("Map delegate cache miss for: {exp}", _exp);
        var resultType = queryCommand.BoxedResultType ?? typeof(TResult);
        var boxed = resultType != typeof(TResult);

        // An identity read already yields TResult. A same-type projection such as Select(n => n + 1)
        // still needs its mapper, including when the source is a derived scalar query.
        if (resultType == typeof(TEntity)
            && queryCommand.ProjectionExpression is null or { Body: ParameterExpression })
            return static () => static (TEntity e) => (TResult)(object)e!;

        return () =>
        {
            // IR interpretation path (issue #551): decode the packed select-list columns once and
            // materialize per row without compiling the projection lambda. Correlated projections
            // keep the rewrite+compile path below (counted fallback).
            if (TryBuildIrMap<TResult, TEntity>(context, queryCommand, resultType, out var irMap))
                return irMap;
            InMemoryIrFallbackCounters.Increment("project");

            Expression<Func<TEntity, TResult>> lambda;
            if (!InMemoryCorrelatedSubqueryRewriter.IsNeeded(queryCommand))
            {
                if (queryCommand.OneColumn)
                {
                    var corVisitor = new CorrelatedQueryExpressionVisitor(context, queryCommand, typeof(TEntity), context.Logger);
                    var visited = corVisitor.Visit(queryCommand.SelectList![0].Expression)!;
                    if (boxed)
                    {
                        // Boxed path: materialize the runtime result type, then box the row to object.
                        var boxParam = Expression.Parameter(typeof(TEntity));
                        var visitedBody = visited is LambdaExpression { Parameters.Count: 1 } visitedLambda
                            ? new ReplaceParameterExpressionVisitor(boxParam).Visit(visitedLambda.Body)!
                            : new ReplaceParameterExpressionVisitor(boxParam).Visit(visited)!;
                        lambda = Expression.Lambda<Func<TEntity, TResult>>(EnsureType(visitedBody, typeof(TResult)), boxParam);
                    }
                    else
                    {
                        lambda = (Expression<Func<TEntity, TResult>>)visited;
                    }
                }
                else
                {
                    var param = Expression.Parameter(typeof(TEntity));
                    var body = RowMaterializerBuilder.Build(resultType, param, queryCommand.SelectList!, queryCommand.IgnoreColumns, column => context.MapColumn(column, param), BuildDynamicColumnsAccessor<TEntity>(param));
                    lambda = Expression.Lambda<Func<TEntity, TResult>>(EnsureType(body, typeof(TResult)), param);
                }
            }
            else
            {
                var rewriter = new InMemoryCorrelatedSubqueryRewriter(context, queryCommand);
                if (queryCommand.OneColumn)
                {
                    var rewritten = rewriter.Rewrite(queryCommand.SelectList![0].Expression!);
                    if (rewritten is LambdaExpression { Parameters.Count: 1 } single && single.Parameters[0].Type == typeof(TEntity))
                        lambda = Expression.Lambda<Func<TEntity, TResult>>(EnsureType(single.Body, typeof(TResult)), single.Parameters[0]);
                    else
                    {
                        var param = Expression.Parameter(typeof(TEntity));
                        // A metadata-built column is a bare member over its own free entity parameter: bind
                        // that parameter to the lambda's before wrapping it.
                        var bound = new ReplaceParameterExpressionVisitor(param).Visit(rewritten)!;
                        lambda = Expression.Lambda<Func<TEntity, TResult>>(EnsureType(bound, typeof(TResult)), param);
                    }
                }
                else
                {
                    var param = Expression.Parameter(typeof(TEntity));

                    var body = RowMaterializerBuilder.Build(
                        resultType,
                        param,
                        queryCommand.SelectList!,
                        queryCommand.IgnoreColumns,
                        column =>
                        {
                            var rewritten = rewriter.Rewrite(column.Expression!);
                            var mapped = new ReplaceParameterExpressionVisitor(param).Visit(rewritten)!;
                            return EnsureType(mapped, column.PropertyType);
                        },
                        BuildDynamicColumnsAccessor<TEntity>(param));

                    lambda = Expression.Lambda<Func<TEntity, TResult>>(EnsureType(body, typeof(TResult)), param);
                }
            }

            lambda = (Expression<Func<TEntity, TResult>>)InMemoryScalarFunctionRewriter.Rewrite(lambda);

            if (context.Logger?.IsEnabled(LogLevel.Debug) ?? false) context.Logger.LogDebug("Get instance of {type} as: {exp}", resultType, lambda);
            var key = new ExpressionKey(lambda, queryCommand);
            if (!expCache.TryGetValue(key, out var d))
            {
                d = lambda.Compile();
                expCache[key] = d;
            }

            return (Func<TEntity, TResult>)d;
        };

        //         (_dataProvider as SqlDataProvider).MapCache[key] = del;
        //     }
    }

    internal static bool TryBuildIrPrograms(
        QueryAnalysis analysis,
        QueryCommand queryCommand,
        out InMemoryIrInterpreter.Program[] programs,
        out SelectExpression[] selectList)
    {
        programs = [];
        selectList = [];
        // No IsNeeded gate here (issue #551): correlated projections fail decode on their
        // captured-command members and fall back naturally; the gate would also block the
        // outer command whose WHERE carries the correlation but whose projection is plain.
        var list = queryCommand.SelectList;
        if (list is not { Length: > 0 } || analysis.Result?.ColumnCursors is not { } cursors || cursors.Length != list.Length)
            return false;

        var built = new InMemoryIrInterpreter.Program?[list.Length];
        for (var i = 0; i < cursors.Length; i++)
        {
            if (cursors[i] is not { } cursor
                || !InMemoryIrInterpreter.TryBuildFromCursor(analysis, cursor, out built[i])
                || built[i] is null)
            {
                return false;
            }
        }

        programs = built!;
        selectList = list;
        return true;
    }

    internal static Func<object, object[]?, object?> BuildBoxedMap(
        InMemoryDataContext context,
        QueryAnalysis analysis,
        InMemoryIrInterpreter.Program[] programs,
        SelectExpression[] selectList,
        Type resultType,
        InMemoryIrInterpreter.CorrelationScope? correlation = null)
        => (row, parameters) =>
        {
            var env = InMemoryIrInterpreter.NewEnv(analysis, row, context, parameters: parameters);
            env.Correlation = correlation;
            var values = new object?[programs.Length];
            for (var i = 0; i < programs.Length; i++)
                values[i] = InMemoryIrInterpreter.EvalRoot(programs[i], env);
            return MaterializeProjected(values, selectList, resultType);
        };

    private static bool TryBuildIrMap<TResult, TEntity>(
        InMemoryDataContext context,
        QueryCommand<TResult> queryCommand,
        Type resultType,
        out Func<TEntity, TResult> map)
    {
        map = null!;
        var analysis = queryCommand.EnsureAnalysis();
        if (!TryBuildIrPrograms(analysis, queryCommand, out var programs, out var selectList))
            return false;

        map = entity =>
        {
            var materialized = BuildBoxedMap(context, analysis, programs, selectList, resultType)(entity!, null);
            return (TResult)InMemoryIrInterpreter.ConvertValue(materialized, resultType)!;
        };
        return true;
    }

    internal static object? MaterializeProjected(object?[] values, SelectExpression[] selectList, Type resultType)
    {
        if (values.Length == 1)
        {
            var single = values[0];
            if (single is null || resultType.IsAssignableFrom(single.GetType()))
                return single;
        }

        // Ctor determinance mirrors RowMaterializerBuilder.BuildCore (#553 CTOR-INMEM): the
        // layout-pinned constructor (first column whose recorded constructor declares this
        // result type) wins over longest-constructor re-resolution; when its arity matches the
        // column count the values bind positionally in layout order, otherwise the instance is
        // assembled member by member through the layout's bound members. Selecting the first
        // declared constructor of matching arity instead bound reversed member-init/projection
        // orders to the wrong parameter types (String->Int32 on multi-constructor DTOs).
        ConstructorInfo? ctorInfo = null;
        for (var i = 0; i < selectList.Length; i++)
        {
            if (selectList[i].MaterializerConstructor is { } pinned && pinned.DeclaringType == resultType)
            {
                ctorInfo = pinned;
                break;
            }
        }

        ctorInfo ??= ConstructorInfoResolver.GetLongestPublicConstructor(resultType);

        if (ctorInfo is not null && ctorInfo.GetParameters().Length == values.Length)
        {
            var parameters = ctorInfo.GetParameters();
            var args = new object?[values.Length];
            for (var i = 0; i < values.Length; i++)
                args[i] = InMemoryIrInterpreter.ConvertValue(values[i], parameters[i].ParameterType);
            return ctorInfo.Invoke(args);
        }

        var instance = ctorInfo is not null
            ? ctorInfo.Invoke([])
            : Activator.CreateInstance(resultType);
        if (instance is null)
            throw new InMemoryIrInterpreter.InMemoryIrUnsupportedException($"Projection type '{resultType.Name}' has no usable constructor.");
        for (var i = 0; i < selectList.Length && i < values.Length; i++)
        {
            var target = selectList[i].BoundMember
                ?? (selectList[i].PropertyName is { } propertyName ? resultType.GetProperty(propertyName) : null);
            if (target is { CanWrite: true } property)
                property.SetValue(instance, InMemoryIrInterpreter.ConvertValue(values[i], property.PropertyType));
        }
        return instance;
    }

    private static Expression EnsureType(Expression expression, Type type)
    {
        if (expression.Type == type || type.IsAssignableFrom(expression.Type))
            return expression;

        return Expression.Convert(expression, type);
    }

    // In-memory rows are already materialised objects, so a projected dynamic-columns store reads the
    // store property of the source row rather than collecting the star fields of a data record.
    private static Func<SelectExpression, int, DynamicColumns, Expression> BuildDynamicColumnsAccessor<TEntity>(ParameterExpression param)
        => (column, _, _) => Expression.Property(param, column.PropertyInfo ?? typeof(TEntity).GetProperty(column.PropertyName!)!);
}
