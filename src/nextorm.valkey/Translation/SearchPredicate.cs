using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using NextORM.Core;

namespace NextORM.Valkey;

internal static class SearchPredicate
{
    internal static string Render(
        Expression node, Func<MemberInfo, ValkeyFieldMapping> fieldMap, Func<Expression, object?> value)
    {
        switch (node)
        {
            case ConstantExpression { Value: true }:
                return "*";
            case ConstantExpression { Value: false }:
                return "-*";
            case UnaryExpression { NodeType: ExpressionType.Not } not:
                return "-(" + Render(not.Operand, fieldMap, value) + ")";
            case BinaryExpression { NodeType: ExpressionType.AndAlso or ExpressionType.OrElse } combine:
                return "(" + Render(combine.Left, fieldMap, value) +
                    (combine.NodeType == ExpressionType.AndAlso ? " " : "|") +
                    Render(combine.Right, fieldMap, value) + ")";
            case MethodCallExpression method when method.Method.DeclaringType == typeof(ValkeySearch) ||
                (method.Method.DeclaringType == typeof(CommonFunctions) && method.Method.Name == nameof(CommonFunctions.contains)):
                return RenderText(method, fieldMap, value);
            case MethodCallExpression method when method.Method.DeclaringType == typeof(Enumerable) &&
                method.Method.Name == nameof(Enumerable.Contains) && method.Arguments.Count == 2:
                return RenderMembership(method, fieldMap, value);
            case BinaryExpression comparison:
                return RenderComparison(comparison, fieldMap, value);
            default:
                throw Unsupported(node);
        }
    }

    private static string RenderMembership(
        MethodCallExpression call, Func<MemberInfo, ValkeyFieldMapping> fieldMap, Func<Expression, object?> value)
    {
        if (call.Arguments[1] is not MemberExpression { Expression: ParameterExpression } member)
            throw Unsupported(call);
        var mapping = fieldMap(member.Member);
        var attribute = "@" + ValkeyGrammar.FieldName(mapping.Alias) + ":";
        var values = value(call.Arguments[0]) as Array
            ?? throw new NotSupportedException("Valkey Search IN requires a one-dimensional array of values.");
        if (values.Rank != 1 || values.Length > 1_024)
            throw new NotSupportedException("Valkey Search IN requires a one-dimensional array of at most 1024 values.");
        if (values.Length == 0)
            return "-*";
        var choices = new string[values.Length];
        for (var i = 0; i < values.Length; i++)
            choices[i] = attribute + RenderEquality(mapping, values.GetValue(i), call);
        return "(" + string.Join('|', choices) + ")";
    }

    private static string RenderEquality(ValkeyFieldMapping field, object? value, Expression node)
    {
        if (value is not null && field.Converter is { } converter)
            value = converter.ConvertToProvider(value);
        if (value is string text && field is { Kind: ValkeyFieldKind.Tag, TagOptions: { CaseSensitive: true, MultiValue: false } })
            return "{" + ValkeyGrammar.Tag(text) + "}";
        if (field.Kind == ValkeyFieldKind.Numeric &&
            value is byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal)
        {
            var number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            return ValkeyGrammar.NumericRange(number, true, number, true);
        }
        throw Unsupported(node);
    }

    private static string RenderText(
        MethodCallExpression call, Func<MemberInfo, ValkeyFieldMapping> fieldMap, Func<Expression, object?> value)
    {
        if (call.Arguments.Count != 2 ||
            call.Arguments[0] is not MemberExpression { Expression: ParameterExpression } field ||
            value(call.Arguments[1]) is not string text)
            throw Unsupported(call);

        var mapping = fieldMap(field.Member);
        var attribute = "@" + ValkeyGrammar.FieldName(mapping.Alias) + ":";
        if (call.Method.Name == nameof(ValkeySearch.Tag))
        {
            if (mapping.Kind != ValkeyFieldKind.Tag)
                throw new NotSupportedException($"Valkey tag matching requires a TAG field; '{mapping.Alias}' is {mapping.Kind}.");
            return attribute + "{" + ValkeyGrammar.Tag(text) + "}";
        }
        var encoded = call.Method.Name switch
        {
            nameof(ValkeySearch.Term) or nameof(CommonFunctions.contains) => ValkeyGrammar.Term(text),
            nameof(ValkeySearch.Phrase) => ValkeyGrammar.Phrase(text),
            nameof(ValkeySearch.Prefix) => ValkeyGrammar.Prefix(text),
            _ => throw Unsupported(call)
        };
        if (mapping.Kind != ValkeyFieldKind.Text)
            throw new NotSupportedException($"Valkey full-text search requires a TEXT field; '{mapping.Alias}' is {mapping.Kind}.");
        return attribute + "(" + encoded + ")";
    }

    private static string RenderComparison(
        BinaryExpression comparison, Func<MemberInfo, ValkeyFieldMapping> fieldMap, Func<Expression, object?> value)
    {
        if (comparison.Left is not MemberExpression { Expression: ParameterExpression } field)
            throw Unsupported(comparison);

        var mapping = fieldMap(field.Member);
        var attribute = "@" + ValkeyGrammar.FieldName(mapping.Alias) + ":";
        var operand = value(comparison.Right);
        if (operand is not null && mapping.Converter is { } converter)
            operand = converter.ConvertToProvider(operand);
        var kind = comparison.NodeType;
        if (operand is string tag && mapping is
            { Kind: ValkeyFieldKind.Tag, TagOptions: { CaseSensitive: true, MultiValue: false } }
            && kind is ExpressionType.Equal or ExpressionType.NotEqual)
            return (kind == ExpressionType.NotEqual ? "-" : "") + attribute + "{" + ValkeyGrammar.Tag(tag) + "}";
        if (mapping.Kind != ValkeyFieldKind.Numeric ||
            operand is not (byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal))
            throw Unsupported(comparison);

        var number = Convert.ToDouble(operand, CultureInfo.InvariantCulture);
        var range = kind switch
        {
            ExpressionType.Equal or ExpressionType.NotEqual => ValkeyGrammar.NumericRange(number, true, number, true),
            ExpressionType.LessThan => ValkeyGrammar.NumericRange(null, false, number, false),
            ExpressionType.LessThanOrEqual => ValkeyGrammar.NumericRange(null, false, number, true),
            ExpressionType.GreaterThan => ValkeyGrammar.NumericRange(number, false, null, false),
            ExpressionType.GreaterThanOrEqual => ValkeyGrammar.NumericRange(number, true, null, false),
            _ => throw Unsupported(comparison)
        };
        return (kind == ExpressionType.NotEqual ? "-" : "") + attribute + range;
    }

    private static NotSupportedException Unsupported(Expression node) =>
        new($"Valkey Search cannot translate the predicate node '{node.NodeType}'. Use mapped NUMERIC, TAG or typed TEXT predicates.");
}
