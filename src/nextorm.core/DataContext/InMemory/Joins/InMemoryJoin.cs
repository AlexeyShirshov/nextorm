using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// Join axis of the in-memory provider: evaluates an <c>INNER</c>/<c>LEFT</c>/<c>RIGHT</c>/
/// <c>FULL</c>/<c>CROSS</c> join row by row over the context's registered data. The
/// reflection-addressed <see cref="InMemoryDataContext"/> entry point (<c>miLoopJoin</c>) stays a thin
/// wrapper and delegates here; the projection rows come from
/// <see cref="InMemoryProjectionFactory"/>. Body is moved verbatim from <see cref="InMemoryDataContext"/>
/// (F13 follow-up).
/// </summary>
internal static class InMemoryJoin
{
    public static IEnumerable<TResult> LoopJoin<TLeft, TRight, TResult>(InMemoryDataContext context, QueryCommand queryCommand, IEnumerable<TLeft>? leftData, JoinExpression join, int dim, object[]? parameters, CancellationToken cancellationToken, bool bypassCache)
    {
        if (join.From.TableFunction is not null)
            throw new NotSupportedException("Table-valued function sources are not supported by the in-memory provider.");

        if (join.From.Pivot is not null)
            throw new NotSupportedException("The PIVOT/UNPIVOT source construct is not supported by the in-memory provider.");

        if (join.Strictness is not JoinStrictness.Default)
            throw new NotSupportedException($"The {join.Strictness} join modifier is not supported by the in-memory provider.");

        if (join.JoinType is JoinType.Semi or JoinType.Anti or JoinType.Paste)
            throw new NotSupportedException($"The {join.JoinType} join is not supported by the in-memory provider.");

        if (join.IsGlobal)
            throw new NotSupportedException("The GLOBAL join modifier is not supported by the in-memory provider.");

        if (leftData is null)
        {
            //var dataPayload = queryCommand.GetNotNullOrAddPayload(() => new InMemoryDataPayload<TLeft>(Array.Empty<TLeft>().AsEnumerable()));
            if (!context.Data.TryGetValue(typeof(TLeft), out var vl))
            {
                vl = Array.Empty<TLeft>();
            }
            leftData = (IEnumerable<TLeft>)vl!;
        }

        IEnumerable<TRight> joinPayload;
        if (join.From.SubQuery is QueryCommand<TRight> right)
        {
            // Execute the derived operand once per invocation; the nested loop can revisit
            // its rows without reevaluating the operand's filter or projection.
            var rows = new List<TRight>();
            var enumerator = InMemoryQueryBuilder.CreateOperandEnumerator(context, right, parameters, cancellationToken, bypassCache);
            if (enumerator is not IEnumerator<TRight> sync)
            {
                enumerator.DisposeAsync().GetAwaiter().GetResult();
                throw new NotSupportedException("An async right join operand is not supported by the in-memory provider.");
            }
            using (sync)
            {
                while (sync.MoveNext())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    rows.Add(sync.Current);
                }
            }
            joinPayload = rows;
        }
        else if (join.From.SubQuery is not null)
            throw new NotSupportedException("The right join operand does not match the in-memory join row type.");
        else
            joinPayload = context.Data.TryGetValue(typeof(TRight), out var data)
                ? (IEnumerable<TRight>)data!
                : Array.Empty<TRight>();

        var res = new List<TResult>();
        var condition = GetJoinCondition<TLeft, TRight>(context, queryCommand, join, dim);

        switch (join.JoinType)
        {
            case JoinType.Cross:
            case JoinType.FullCross:
                foreach (var item in leftData)
                {
                    foreach (var itemInner in joinPayload)
                    {
                        res.Add((TResult)InMemoryProjectionFactory.CreateProjection(item, itemInner, dim));
                    }
                }
                break;

            case JoinType.Inner:
                {

                    foreach (var item in leftData)
                    {
                        foreach (var itemInner in joinPayload)
                        {
                            if (condition(item, itemInner))
                            {
                                res.Add((TResult)InMemoryProjectionFactory.CreateProjection(item, itemInner, dim));
                            }
                        }
                    }
                }
                break;

            case JoinType.Left:
                {

                    foreach (var item in leftData)
                    {
                        var matched = false;
                        foreach (var itemInner in joinPayload)
                        {
                            if (condition(item, itemInner))
                            {
                                matched = true;
                                res.Add((TResult)InMemoryProjectionFactory.CreateProjection(item, itemInner, dim));
                            }
                        }

                        if (!matched)
                            res.Add((TResult)InMemoryProjectionFactory.CreateProjection(item, default(TRight)!, dim));
                    }
                }
                break;

            case JoinType.Right:
                {

                    foreach (var itemInner in joinPayload)
                    {
                        var matched = false;
                        foreach (var item in leftData)
                        {
                            if (condition(item, itemInner))
                            {
                                matched = true;
                                res.Add((TResult)InMemoryProjectionFactory.CreateProjection(item, itemInner, dim));
                            }
                        }

                        if (!matched)
                            res.Add((TResult)InMemoryProjectionFactory.CreateProjection(default(TLeft)!, itemInner, dim));
                    }
                }
                break;

            case JoinType.Full:
                {

                    foreach (var item in leftData)
                    {
                        var matched = false;
                        foreach (var itemInner in joinPayload)
                        {
                            if (condition(item, itemInner))
                            {
                                matched = true;
                                res.Add((TResult)InMemoryProjectionFactory.CreateProjection(item, itemInner, dim));
                            }
                        }

                        if (!matched)
                            res.Add((TResult)InMemoryProjectionFactory.CreateProjection(item, default(TRight)!, dim));
                    }

                    foreach (var itemInner in joinPayload)
                    {
                        var matched = false;
                        foreach (var item in leftData)
                        {
                            if (condition(item, itemInner))
                            {
                                matched = true;
                                break;
                            }
                        }

                        if (!matched)
                            res.Add((TResult)InMemoryProjectionFactory.CreateProjection(default(TLeft)!, itemInner, dim));
                    }
                }
                break;

            default:
                throw new NotSupportedException(join.JoinType.ToString());
        }

        return res;
    }

    // IR interpretation path (issue #551): decode the packed join-condition root once per join
    // and evaluate it per pair; the authored JoinCondition lambda is not compiled. Decode
    // failure keeps the legacy compiled condition (counted fallback).
    private static Func<TLeft, TRight, bool> GetJoinCondition<TLeft, TRight>(
        InMemoryDataContext context, QueryCommand queryCommand, JoinExpression join, int dim)
    {
        var analysis = queryCommand.EnsureAnalysis();
        var joinIndex = dim - 2;
        if (joinIndex >= 0 && joinIndex < analysis.JoinConditionCursors.Length
            && analysis.JoinConditionCursors[joinIndex] is { } cursor
            && InMemoryIrInterpreter.TryBuildFromCursor(analysis, cursor, out var program))
        {
            return (left, right) => InMemoryIrInterpreter.EvalBool(
                program!,
                InMemoryIrInterpreter.NewEnv(analysis, left, context, sources: [left, right]));
        }

        if (join.JoinCondition is null)
            return static (_, _) => true;

        InMemoryIrFallbackCounters.Increment("join");
        return InMemoryProjectionFactory.CompileJoinCondition<TLeft, TRight>(join);
    }
}
