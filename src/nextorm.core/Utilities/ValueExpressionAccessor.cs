using System.Linq.Expressions;
using System.Reflection;
using Microsoft.Extensions.Logging;

namespace NextORM.Core;

// The accessor is built from typed slot reads. Only the evaluator's local
// argument list sees the original constants; SQL plan keys still decide which values shape SQL.
internal sealed class ValueExpressionAccessor : ExpressionVisitor
{
    private delegate object? ValueAccessor(object? arguments);

    private static readonly ParameterExpression Arguments = Expression.Parameter(typeof(object), "arguments");
    private static readonly UnaryExpression ArgumentList = Expression.Convert(Arguments, typeof(List<object?>));
    private static readonly MethodInfo ReadArgument = typeof(List<object?>).GetProperty("Item")!.GetMethod!;

    private bool _canCache = true;
    private List<object?>? _values;

    // A slot already describes the path (issue #552): walk the descriptor's member chain over the
    // live receiver directly. No key is built and no delegate cache is consulted — the slot
    // descriptor compiled into the layout is the whole source description.
    internal static object? ReadSlot(ShapeCapture capture, object receiver, IQueryRegistry registry)
    {
        _ = registry;
        object? value = receiver;
        try
        {
            foreach (var member in capture.Path)
                value = member is PropertyInfo property
                    ? property.GetValue(value)
                    : ((FieldInfo)member).GetValue(value);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            // Match the compiled delegate's semantics: a throwing getter surfaces its own
            // exception, not the reflection wrapper (PlanSearchAdmissionTests probe-boom).
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }

        return value;
    }

    internal static object? Evaluate(Expression expression, IQueryRegistry registry, ILogger? logger, bool subquery = false)
    {
        if (expression is ConstantExpression constant)
            return constant.Value;

        var rewriter = new ValueExpressionAccessor();
        var body = rewriter.Visit(expression)!;
        if (!rewriter._canCache)
        {
            if (subquery)
                LogSubqueryMiss(logger, expression);
            return EvaluateUncached(expression);
        }

        // Issue #552: the rewritten body is compiled for this evaluation instead of being looked
        // up by ExpressionKey in a process-wide delegate cache; the argument list carries the
        // live constants, so the value always comes from the current invocation.
        var accessor = Compile<ValueAccessor>(body);
        var value = accessor(rewriter._values);
        if (subquery)
            LogSubqueryMiss(logger, expression);
        else if (logger?.IsEnabled(LogLevel.Trace) ?? false)
            logger.LogTrace("Value expression evaluated. Value: {Value}", value);
        else if (logger?.IsEnabled(LogLevel.Debug) ?? false)
            logger.LogDebug("Value expression evaluated");

        return value;
    }

    private static void LogSubqueryMiss(ILogger? logger, Expression expression)
    {
        if (logger?.IsEnabled(LogLevel.Trace) ?? false)
            logger.LogTrace("Subquery expression miss: {Expression}", expression);
        else if (logger?.IsEnabled(LogLevel.Debug) ?? false)
            logger.LogDebug("Subquery expression miss");
    }

    internal static object? EvaluateCollection(Expression expression, IQueryRegistry registry)
    {
        if (expression is ConstantExpression constant)
            return constant.Value;

        var rewriter = new ValueExpressionAccessor();
        var body = rewriter.Visit(expression)!;
        if (!rewriter._canCache)
            return EvaluateUncached(expression);

        _ = registry;
        var accessor = Compile<Func<object?, object?>>(body);
        return accessor(rewriter._values);
    }

    private static TDelegate Compile<TDelegate>(Expression body) where TDelegate : Delegate
        => Expression.Lambda<TDelegate>(Expression.Convert(body, typeof(object)), Arguments).Compile();

    private static object? EvaluateUncached(Expression expression)
        => Expression.Lambda<Func<object?>>(Expression.Convert(expression, typeof(object))).Compile()();

    public override Expression? Visit(Expression? node)
    {
        if (node is null || !_canCache)
            return node;

        // Only the synthetic Arguments parameter appears in a cache key. Expressions with
        // lexical scopes, registry indices, or unknown nodes still evaluate locally.
        if (node is ConstantExpression or MemberExpression or MethodCallExpression or BinaryExpression
            or UnaryExpression or ConditionalExpression or NewExpression or NewArrayExpression
            or ListInitExpression or MemberInitExpression or DefaultExpression or TypeBinaryExpression)
            return base.Visit(node);

        _canCache = false;
        return node;
    }

    protected override Expression VisitConstant(ConstantExpression node)
    {
        var values = _values ??= [];
        var access = Expression.Call(ArgumentList, ReadArgument, Expression.Constant(values.Count));
        values.Add(node.Value);
        return Expression.Convert(access, node.Type);
    }
}
