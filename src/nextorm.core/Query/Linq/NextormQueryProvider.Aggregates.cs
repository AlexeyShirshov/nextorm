using System.Linq.Expressions;

namespace NextORM.Core;

internal sealed partial class NextormQueryProvider<TEntity>
{
    private static bool IsAggregate(MethodCallExpression call) =>
        call.Method.DeclaringType == typeof(Queryable)
        && call.Method.Name is nameof(Queryable.Sum) or nameof(Queryable.Average)
            or nameof(Queryable.Min) or nameof(Queryable.Max)
        && (call.Arguments.Count == 1 || call.Arguments is [_, UnaryExpression { NodeType: ExpressionType.Quote }]);

    private object? ExecuteAggregate(MethodCallExpression call)
    {
        var selector = call.Arguments.Count == 2
            ? ((UnaryExpression)call.Arguments[1]).Operand as LambdaExpression
            : null;
        var sourceType = call.Method.GetParameters()[0].ParameterType.GetGenericArguments()[0];
        var parameter = selector?.Parameters[0] ?? Expression.Parameter(sourceType, "row");
        var value = selector?.Body ?? parameter;
        if (!RawMapperFactory.IsScalarType(value.Type) || value.Type == typeof(byte[]))
            throw TerminalNotSupported(call);

        var aggregate = BuildAggregateExpression(call, value);
        Func<Expression, ParameterExpression, Expression, object?> execute = ExecuteAggregateQuery<TEntity, TEntity>;
        var run = execute.Method.GetGenericMethodDefinition().MakeGenericMethod(sourceType, aggregate.Type)
            .CreateDelegate<Func<Expression, ParameterExpression, Expression, object?>>(this);
        var result = run(call.Arguments[0], parameter, aggregate);

        if (result is not null)
            return result;
        if (call.Method.Name == nameof(Queryable.Sum))
            return Activator.CreateInstance(Nullable.GetUnderlyingType(call.Type) ?? call.Type);
        if (call.Type.IsValueType && Nullable.GetUnderlyingType(call.Type) is null)
            throw new InvalidOperationException("Sequence contains no elements");

        return null;
    }

    private static MethodCallExpression BuildAggregateExpression(MethodCallExpression call, Expression value)
    {
        if (call.Method.Name == nameof(Queryable.Average))
            return Expression.Call(CommonFunctions.SQLExpression, CommonFunctions.AverageMethodFor(value.Type), value);

        var method = call.Method.Name switch
        {
            nameof(Queryable.Sum) => CommonFunctions.SumMI,
            nameof(Queryable.Min) => CommonFunctions.MinMI,
            nameof(Queryable.Max) => CommonFunctions.MaxMI,
            _ => throw TerminalNotSupported(call),
        };

        // SQL returns NULL for empty inputs; retain it until applying the LINQ terminal's rule.
        if (value.Type.IsValueType && Nullable.GetUnderlyingType(value.Type) is null)
            value = Expression.Convert(value, typeof(Nullable<>).MakeGenericType(value.Type));

        return Expression.Call(CommonFunctions.SQLExpression, method.MakeGenericMethod(value.Type), value);
    }

    private object? ExecuteAggregateQuery<TSource, TValue>(
        Expression input, ParameterExpression parameter, Expression aggregate)
    {
        EntityBuilder<TSource> source;
        if (typeof(TSource) == typeof(TEntity) && IsOwnedSource(input) && _rootCommand is null)
        {
            source = (EntityBuilder<TSource>)(object)TranslateSource(input);
            if (!source.Paging.IsEmpty)
                throw new NotSupportedException("NextORM LINQ aggregates on a paged mapped root require a projection.");
        }
        else
        {
            var command = TranslateCommandSource<TSource>(input, out var isEmpty);
            if (isEmpty)
                return null;

            var context = command.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
            source = context.From(WithoutPresentationOrder(command));
        }

        var scalar = source.SelectParent(Expression.Lambda<Func<TSource, TValue>>(aggregate, parameter));
        scalar.SingleRow = true;
        return scalar.ExecuteScalar();
    }
}
