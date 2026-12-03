using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

internal sealed class WebFilter(WebContext context, WebMapping map, ParameterExpression parameter,
    string prefix = "", int depth = 0)
{
    internal string Render(Expression expression) => expression switch
    {
        BinaryExpression b when Operator(b.NodeType) is { } op && SupportedOperator(b) =>
            $"({Render(b.Left)} {op} {Render(b.Right)})",
        UnaryExpression { NodeType: ExpressionType.Not, Type: var type } n when type == typeof(bool) => $"not ({Render(n.Operand)})",
        MemberExpression { Expression: var owner, Member: PropertyInfo p } when owner == parameter && IsScalar(p.PropertyType) =>
            prefix + map.Resolve(p).Name,
        MethodCallExpression m when m.Method.DeclaringType == typeof(Enumerable) && m.Method.Name == nameof(Enumerable.Any) => Any(m),
        _ when TryValue(expression, out var value) => Literal(value),
        _ => throw new NotSupportedException($"Unsupported OData filter expression ({expression.NodeType}).")
    };

    private string Any(MethodCallExpression call)
    {
        if (call.Arguments[0] is not MemberExpression { Member: PropertyInfo p } member || member.Expression != parameter)
            throw new NotSupportedException("OData Any requires a mapped collection navigation.");
        var name = prefix + map.Resolve(p).Name;
        var child = context.Mapping(call.Method.GetGenericArguments()[0]);
        if (call.Arguments.Count == 1)
            return name + "/any()";
        if (call.Arguments[1] is not LambdaExpression lambda)
            throw new NotSupportedException("OData Any requires a child predicate expression.");
        var alias = "n" + depth.ToString(CultureInfo.InvariantCulture);
        var filter = new WebFilter(context, child, lambda.Parameters[0], alias + "/", depth + 1);
        return $"{name}/any({alias}:{filter.Render(lambda.Body)})";
    }

    private static string? Operator(ExpressionType node) => node switch
    {
        ExpressionType.Equal => "eq", ExpressionType.NotEqual => "ne",
        ExpressionType.GreaterThan => "gt", ExpressionType.GreaterThanOrEqual => "ge",
        ExpressionType.LessThan => "lt", ExpressionType.LessThanOrEqual => "le",
        ExpressionType.AndAlso => "and", ExpressionType.OrElse => "or", _ => null
    };

    private static bool SupportedOperator(BinaryExpression expression) => expression.Method is null ||
        expression.Method.DeclaringType == typeof(string) || expression.Method.DeclaringType == typeof(decimal) ||
        expression.Method.DeclaringType == typeof(Guid) || expression.Method.DeclaringType == typeof(DateTimeOffset);

    private static bool TryValue(Expression expression, out object? value)
    {
        if (expression is ConstantExpression constant)
        {
            value = constant.Value;
            return true;
        }
        if (expression is MemberExpression { Member: FieldInfo field, Expression: { } owner } &&
            TryValue(owner, out var instance) && instance is not null)
        {
            value = field.GetValue(instance);
            return true;
        }
        if (expression is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } convert &&
            Nullable.GetUnderlyingType(convert.Type) == convert.Operand.Type)
            return TryValue(convert.Operand, out value);
        value = null;
        return false;
    }

    internal static bool IsScalar(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(string) || type == typeof(bool) || type == typeof(int) || type == typeof(long) ||
            type == typeof(short) || type == typeof(byte) || type == typeof(decimal) || type == typeof(double) ||
            type == typeof(float) || type == typeof(Guid) || type == typeof(DateTimeOffset) || type == typeof(DateOnly);
    }

    private static string Literal(object? value) => value switch
    {
        null => "null",
        string text => "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'",
        bool flag => flag ? "true" : "false",
        DateTimeOffset date => date.ToString("O", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        double number when !double.IsFinite(number) => throw new NotSupportedException("Non-finite OData filter value."),
        float number when !float.IsFinite(number) => throw new NotSupportedException("Non-finite OData filter value."),
        IFormattable scalar when IsScalar(value.GetType()) => scalar.ToString(null, CultureInfo.InvariantCulture),
        _ => throw new NotSupportedException("Unsupported OData filter value type.")
    };
}
