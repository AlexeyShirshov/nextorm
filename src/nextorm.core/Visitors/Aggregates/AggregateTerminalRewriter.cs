using System.Linq.Expressions;
using System.Reflection;
namespace NextORM.Core;

/// <summary>
/// Rewrites an <see cref="EntityBuilder{TEntity}"/> aggregate terminal used inside a subquery
/// (<c>inner.Where(...).Count()</c>) into the equivalent scalar-subquery projection: the receiver is
/// projected through <see cref="EntityBuilder{TEntity}.Select{TResult}"/> with the matching
/// <see cref="CommonFunctions"/> aggregate body, so the query renders as
/// <c>(select count(*)/count_big(*)/sum(...) from ...)</c> instead of being executed as a separate query.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Style", "IDE1006:Naming Styles", Justification = "Static readonly reflection-metadata fields (CountMI) are intentionally PascalCase as immutable lookup tables; IDE1006 is a suggestion and is not enforced by the build.")]
internal static class AggregateTerminalRewriter
{
    private static readonly MethodInfo CountMI = typeof(CommonFunctions).GetMethod(nameof(CommonFunctions.count), [typeof(object[])])!;
    private static readonly MethodInfo CountBigMI = typeof(CommonFunctions).GetMethod(nameof(CommonFunctions.count_big), [typeof(object[])])!;

    /// <summary>
    /// Builds the aggregate projection call for the terminal <paramref name="node"/>: the receiver is
    /// projected through the non-generic <see cref="IAggregateProjectionHost.SelectAggregateProjection"/>
    /// entry point, so the aggregate's runtime result type never closes a generic method at run time.
    /// </summary>
    public static MethodCallExpression Rewrite(MethodCallExpression node, Expression builderReceiver)
    {
        var entityType = builderReceiver.Type.GetGenericArguments()[0];

        LambdaExpression selectLambda;
        Type resultType;

        if (node.Method.Name is nameof(EntityBuilderExtensions.Count) or nameof(EntityBuilderExtensions.LongCount))
        {
            // Both selector-free row counts travel the same projection route; LongCount() selects the
            // 64-bit count_big(*) form, which the dialects render as count_big / toInt64(count(...)).
            var isWide = node.Method.Name == nameof(EntityBuilderExtensions.LongCount);
            var countMethod = isWide ? CountBigMI : CountMI;
            resultType = isWide ? typeof(long) : typeof(int);
            var parameter = Expression.Parameter(entityType, "e");
            // The empty params array is a compile-time constant here (count(*) over every row):
            // Expression.Constant carries it directly, so no NewArrayInit node is built at run time.
            // The count-shape consumers (NormSqlTranslator, the in-memory grouping fold and
            // SourceDataContext.IsCount) accept this constant shape alongside the NewArrayInit
            // shape the other count producers still emit.
            var body = Expression.Call(CommonFunctions.SQLExpression, countMethod, Expression.Constant(Array.Empty<object>(), typeof(object[])));
            selectLambda = Expression.Lambda(body, parameter);
        }
        else if (node.Method.Name == nameof(EntityBuilderExtensions.Avg))
        {
            // AVG's result type is declared by the selected numeric overload, not by the selector:
            // an integral selector returns a fractional nullable result. The concrete declaration is
            // resolved from the selector's own type, so the projection column keeps that contract.
            var selector = UnwrapLambda(node.Arguments[1]);
            var aggregate = CommonFunctions.AverageMethodFor(selector.Body.Type);
            resultType = aggregate.ReturnType;
            var body = Expression.Call(CommonFunctions.SQLExpression, aggregate, selector.Body);
            selectLambda = Expression.Lambda(body, selector.Parameters);
        }
        else
        {
            var selector = UnwrapLambda(node.Arguments[1]);
            var aggregateDefinition = AggregateMethodFor(node.Method.Name);

            // The variability aggregates declare `T? value` with `where T : struct`, so their declared
            // result is structurally nullable. Project it as Nullable<TResult> (the terminal's own
            // return type) and convert a non-nullable selector body to the nullable parameter;
            // without this the projection column would stay non-nullable and a SQL NULL would reach
            // the unguarded reader getter.
            if (aggregateDefinition.GetParameters()[0].ParameterType is { IsGenericType: true } nullableParameter
                && nullableParameter.GetGenericTypeDefinition() == typeof(Nullable<>))
            {
                var declaredReturn = node.Method.ReturnType;
                resultType = Nullable.GetUnderlyingType(declaredReturn) is not null ? declaredReturn : selector.ReturnType;
                var valueType = Nullable.GetUnderlyingType(resultType) ?? resultType;
                var aggregate = CloseAggregate(aggregateDefinition, valueType);
                var parameter = aggregate.GetParameters()[0].ParameterType;
                var argument = selector.Body.Type == parameter
                    ? selector.Body
                    : Expression.Convert(selector.Body, parameter);
                var nullableBody = Expression.Call(CommonFunctions.SQLExpression, aggregate, argument);
                selectLambda = Expression.Lambda(nullableBody, selector.Parameters);
            }
            else
            {
                resultType = selector.ReturnType;
                var aggregate = CloseAggregate(aggregateDefinition, resultType);
                var body = Expression.Call(CommonFunctions.SQLExpression, aggregate, selector.Body);
                selectLambda = Expression.Lambda(body, selector.Parameters);
            }
        }

        return Expression.Call(
            Expression.Convert(builderReceiver, typeof(IAggregateProjectionHost)),
            SelectAggregateProjectionMI,
            Expression.Constant(selectLambda, typeof(LambdaExpression)),
            Expression.Constant(resultType, typeof(Type)));
    }

    /// <summary>
    /// The statically known non-generic projection entry point; see
    /// <see cref="IAggregateProjectionHost"/>.
    /// </summary>
    private static readonly MethodInfo SelectAggregateProjectionMI =
        typeof(IAggregateProjectionHost).GetMethod(nameof(IAggregateProjectionHost.SelectAggregateProjection))!;

    private static LambdaExpression UnwrapLambda(Expression expression) => expression switch
    {
        UnaryExpression { NodeType: ExpressionType.Quote } quote => (LambdaExpression)quote.Operand,
        LambdaExpression lambda => lambda,
        _ => throw new NotSupportedException($"Expected a selector lambda, got '{expression.NodeType}'.")
    };

    private static MethodInfo AggregateMethodFor(string methodName) => methodName switch
    {
        nameof(EntityBuilderExtensions.Sum) => CommonFunctions.SumMI,
        nameof(EntityBuilderExtensions.Min) => CommonFunctions.MinMI,
        nameof(EntityBuilderExtensions.Max) => CommonFunctions.MaxMI,
        nameof(EntityBuilderExtensions.Avg) => CommonFunctions.AvgMI,
        nameof(EntityBuilderExtensions.Stdev) => CommonFunctions.StdevMI,
        nameof(EntityBuilderExtensions.Stdevp) => CommonFunctions.StdevpMI,
        nameof(EntityBuilderExtensions.Var) => CommonFunctions.VarMI,
        nameof(EntityBuilderExtensions.Varp) => CommonFunctions.VarpMI,
        _ => throw new NotSupportedException($"The aggregate terminal '{methodName}' is not supported inside a subquery.")
    };

    private enum AggregateKind { Sum, Min, Max, Stdev, Stdevp, Var, Varp }

    private static readonly CommonFunctions Functions = (CommonFunctions)CommonFunctions.SQLExpression.Value!;

    /// <summary>
    /// Closes an aggregate definition over <paramref name="valueType"/>. The enumerated scalar
    /// types take a statically closed route: the closed <see cref="MethodInfo"/> is read from a
    /// typed delegate over the marker method (<c>sum&lt;T&gt;</c> and friends), whose native code
    /// exists in every image that references the dispatch, so no generic method is constructed
    /// at run time. Shapes outside the enumerated scalar set (for example enum selectors) keep
    /// the previous <see cref="MethodInfo.MakeGenericMethod(Type[])"/> route, preserving their
    /// JIT behavior exactly.
    /// </summary>
    private static MethodInfo CloseAggregate(MethodInfo definition, Type valueType)
    {
        var closed = definition.Name switch
        {
            nameof(CommonFunctions.sum) => ClosedFor(valueType, AggregateKind.Sum),
            nameof(CommonFunctions.min) => ClosedFor(valueType, AggregateKind.Min),
            nameof(CommonFunctions.max) => ClosedFor(valueType, AggregateKind.Max),
            nameof(CommonFunctions.stdev) => ClosedVariabilityFor(valueType, AggregateKind.Stdev),
            nameof(CommonFunctions.stdevp) => ClosedVariabilityFor(valueType, AggregateKind.Stdevp),
            nameof(CommonFunctions.var) => ClosedVariabilityFor(valueType, AggregateKind.Var),
            nameof(CommonFunctions.varp) => ClosedVariabilityFor(valueType, AggregateKind.Varp),
            _ => null
        };
        // Single fallback for shapes outside the enumerated scalar set.
        return closed ?? definition.MakeGenericMethod(valueType);
    }

    private static MethodInfo? ClosedFor(Type valueType, AggregateKind kind) => valueType switch
    {
        _ when valueType == typeof(bool) => ClosedFor<bool>(kind),
        _ when valueType == typeof(bool?) => ClosedFor<bool?>(kind),
        _ when valueType == typeof(byte) => ClosedFor<byte>(kind),
        _ when valueType == typeof(byte?) => ClosedFor<byte?>(kind),
        _ when valueType == typeof(sbyte) => ClosedFor<sbyte>(kind),
        _ when valueType == typeof(sbyte?) => ClosedFor<sbyte?>(kind),
        _ when valueType == typeof(short) => ClosedFor<short>(kind),
        _ when valueType == typeof(short?) => ClosedFor<short?>(kind),
        _ when valueType == typeof(ushort) => ClosedFor<ushort>(kind),
        _ when valueType == typeof(ushort?) => ClosedFor<ushort?>(kind),
        _ when valueType == typeof(int) => ClosedFor<int>(kind),
        _ when valueType == typeof(int?) => ClosedFor<int?>(kind),
        _ when valueType == typeof(uint) => ClosedFor<uint>(kind),
        _ when valueType == typeof(uint?) => ClosedFor<uint?>(kind),
        _ when valueType == typeof(long) => ClosedFor<long>(kind),
        _ when valueType == typeof(long?) => ClosedFor<long?>(kind),
        _ when valueType == typeof(ulong) => ClosedFor<ulong>(kind),
        _ when valueType == typeof(ulong?) => ClosedFor<ulong?>(kind),
        _ when valueType == typeof(float) => ClosedFor<float>(kind),
        _ when valueType == typeof(float?) => ClosedFor<float?>(kind),
        _ when valueType == typeof(double) => ClosedFor<double>(kind),
        _ when valueType == typeof(double?) => ClosedFor<double?>(kind),
        _ when valueType == typeof(char) => ClosedFor<char>(kind),
        _ when valueType == typeof(char?) => ClosedFor<char?>(kind),
        _ when valueType == typeof(decimal) => ClosedFor<decimal>(kind),
        _ when valueType == typeof(decimal?) => ClosedFor<decimal?>(kind),
        _ when valueType == typeof(string) => ClosedFor<string>(kind),
        _ when valueType == typeof(byte[]) => ClosedFor<byte[]>(kind),
        _ when valueType == typeof(DateTime) => ClosedFor<DateTime>(kind),
        _ when valueType == typeof(DateTime?) => ClosedFor<DateTime?>(kind),
        _ when valueType == typeof(DateTimeOffset) => ClosedFor<DateTimeOffset>(kind),
        _ when valueType == typeof(DateTimeOffset?) => ClosedFor<DateTimeOffset?>(kind),
        _ when valueType == typeof(TimeSpan) => ClosedFor<TimeSpan>(kind),
        _ when valueType == typeof(TimeSpan?) => ClosedFor<TimeSpan?>(kind),
        _ when valueType == typeof(DateOnly) => ClosedFor<DateOnly>(kind),
        _ when valueType == typeof(DateOnly?) => ClosedFor<DateOnly?>(kind),
        _ when valueType == typeof(TimeOnly) => ClosedFor<TimeOnly>(kind),
        _ when valueType == typeof(TimeOnly?) => ClosedFor<TimeOnly?>(kind),
        _ when valueType == typeof(Guid) => ClosedFor<Guid>(kind),
        _ when valueType == typeof(Guid?) => ClosedFor<Guid?>(kind),
        _ => null
    };

    private static MethodInfo ClosedFor<T>(AggregateKind kind) => kind switch
    {
        AggregateKind.Sum => ((Func<T?, T?>)Functions.sum<T>).Method,
        AggregateKind.Min => ((Func<T?, T?>)Functions.min<T>).Method,
        AggregateKind.Max => ((Func<T?, T?>)Functions.max<T>).Method,
        _ => throw new NotSupportedException($"The aggregate '{kind}' has no statically closed scalar form.")
    };

    private static MethodInfo? ClosedVariabilityFor(Type valueType, AggregateKind kind) => valueType switch
    {
        _ when valueType == typeof(byte) => ClosedVariabilityFor<byte>(kind),
        _ when valueType == typeof(sbyte) => ClosedVariabilityFor<sbyte>(kind),
        _ when valueType == typeof(short) => ClosedVariabilityFor<short>(kind),
        _ when valueType == typeof(ushort) => ClosedVariabilityFor<ushort>(kind),
        _ when valueType == typeof(int) => ClosedVariabilityFor<int>(kind),
        _ when valueType == typeof(uint) => ClosedVariabilityFor<uint>(kind),
        _ when valueType == typeof(long) => ClosedVariabilityFor<long>(kind),
        _ when valueType == typeof(ulong) => ClosedVariabilityFor<ulong>(kind),
        _ when valueType == typeof(float) => ClosedVariabilityFor<float>(kind),
        _ when valueType == typeof(double) => ClosedVariabilityFor<double>(kind),
        _ when valueType == typeof(decimal) => ClosedVariabilityFor<decimal>(kind),
        _ => null
    };

    private static MethodInfo ClosedVariabilityFor<T>(AggregateKind kind) where T : struct => kind switch
    {
        AggregateKind.Stdev => ((Func<T?, T?>)Functions.stdev<T>).Method,
        AggregateKind.Stdevp => ((Func<T?, T?>)Functions.stdevp<T>).Method,
        AggregateKind.Var => ((Func<T?, T?>)Functions.var<T>).Method,
        AggregateKind.Varp => ((Func<T?, T?>)Functions.varp<T>).Method,
        _ => throw new NotSupportedException($"The aggregate '{kind}' has no statically closed variability form.")
    };

}
