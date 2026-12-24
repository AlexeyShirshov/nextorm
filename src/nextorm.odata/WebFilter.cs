using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Xml;

namespace NextORM.Core;

internal sealed class WebFilter(WebContext context, WebMapping map, ParameterExpression parameter,
    string prefix = "", int depth = 0, WebFilter? outer = null, Func<Expression, string?>? substitute = null)
{
    internal string Render(Expression expression) => expression switch
    {
        _ when substitute?.Invoke(expression) is { } replacement => replacement,
        BinaryExpression { NodeType: ExpressionType.Add, Method.DeclaringType: var owner } b when owner == typeof(string) =>
            $"concat({Render(b.Left)},{Render(b.Right)})",
        BinaryExpression { NodeType: ExpressionType.Equal or ExpressionType.NotEqual } comparison
            when EnumComparison(comparison) is { } enumComparison => enumComparison,
        BinaryExpression comparison when CoalesceComparison(comparison) is { } coalesced => coalesced,
        BinaryExpression b when Operator(b.NodeType) is { } op && SupportedOperator(b) =>
            $"({Render(b.Left)} {op} {Render(b.Right)})",
        UnaryExpression { NodeType: ExpressionType.Not, Type: var type } n when type == typeof(bool) => $"not ({Render(n.Operand)})",
        UnaryExpression { NodeType: ExpressionType.Negate } n when IsNumeric(n.Type) => $"(-{Render(n.Operand)})",
        ConditionalExpression conditional when context.Supports401 =>
            $"case({Render(conditional.Test)}:{Render(conditional.IfTrue)},true:{Render(conditional.IfFalse)})",
        BinaryExpression { NodeType: ExpressionType.Coalesce, Conversion: null } b when context.Supports401 =>
            $"case({Render(b.Left)} ne null:{Render(b.Left)},true:{Render(b.Right)})",
        UnaryExpression { NodeType: ExpressionType.Convert, Method: null } conversion
            when Nullable.GetUnderlyingType(conversion.Type) == conversion.Operand.Type => Render(conversion.Operand),
        UnaryExpression { NodeType: ExpressionType.Convert, Method: null } conversion
            when IsWideningNumericConversion(conversion.Operand.Type, conversion.Type) =>
            $"cast({Render(conversion.Operand)},Edm.{(Nullable.GetUnderlyingType(conversion.Type) ?? conversion.Type).Name})",
        MemberExpression { Expression: { } receiver, Member.Name: nameof(Nullable<int>.Value) }
            when Nullable.GetUnderlyingType(receiver.Type) is not null => Render(receiver),
        MemberExpression { Expression: { } receiver, Member.Name: nameof(Nullable<int>.HasValue) }
            when Nullable.GetUnderlyingType(receiver.Type) is not null => $"({Render(receiver)} ne null)",
        MemberExpression { Expression: { } receiver, Member: PropertyInfo property }
            when PropertyFunction(property) is { } function => $"{function}({Render(receiver)})",
        MemberExpression { Expression: MemberExpression { Expression: { } timestamp, Member.Name: nameof(DateTimeOffset.Offset) },
            Member.Name: nameof(TimeSpan.TotalMinutes) } when timestamp.Type == typeof(DateTimeOffset) =>
            $"totaloffsetminutes({Render(timestamp)})",
        MemberExpression { Expression: null, Member: { DeclaringType: var owner, Name: nameof(DateTimeOffset.UtcNow) } }
            when owner == typeof(DateTimeOffset) => "now()",
        MemberExpression { Expression: null, Member: { DeclaringType: var owner, Name: nameof(DateTimeOffset.MinValue) } }
            when owner == typeof(DateTimeOffset) => "mindatetime()",
        MemberExpression { Expression: null, Member: { DeclaringType: var owner, Name: nameof(DateTimeOffset.MaxValue) } }
            when owner == typeof(DateTimeOffset) => "maxdatetime()",
        MemberExpression member when IsScalar(member.Type) && Path(member) is { } path => path,
        MemberExpression { Expression: { } collection, Member.Name: "Count" } when CollectionPath(collection) is { } path =>
            path + "/$count",
        ParameterExpression p when ParameterPath(p) is { } path && IsScalar(p.Type) => path.TrimEnd('/'),
        MethodCallExpression m when IsEnumerable(m) &&
            m.Method.Name is nameof(Enumerable.Any) or nameof(Enumerable.All) => CollectionPredicate(m),
        MethodCallExpression m when IsEnumerable(m) && m.Arguments.Count == 1 &&
            m.Method.Name is nameof(Enumerable.Count) or nameof(Enumerable.LongCount) &&
            CollectionPath(m.Arguments[0]) is { } path => path + "/$count",
        MethodCallExpression m when IsEnumerable(m) && m.Method.Name == nameof(Enumerable.Contains) &&
            m.Arguments.Count == 2 => Contains(m.Arguments[0], m.Arguments[1]),
        MethodCallExpression m when m.Method.DeclaringType == typeof(MemoryExtensions) &&
            m.Method.Name == nameof(MemoryExtensions.Contains) && m.Arguments.Count == 2 &&
            SpanArray(m.Arguments[0]) is { } array => Contains(array, m.Arguments[1]),
        MethodCallExpression { Object: { } collection } m when m.Method.DeclaringType is { IsGenericType: true } owner &&
            owner.GetGenericTypeDefinition() == typeof(List<>) && m.Method.Name == nameof(List<int>.Contains) =>
            Contains(collection, m.Arguments[0]),
        MethodCallExpression { Object: { } enumValue } m when m.Method.DeclaringType == typeof(Enum) &&
            m.Method.Name == nameof(Enum.HasFlag) => $"({Render(Unbox(enumValue))} has {Render(Unbox(m.Arguments[0]))})",
        MethodCallExpression m when m.Method.DeclaringType == typeof(ODataFunctions) &&
            m.Method.Name is nameof(ODataFunctions.Call) or nameof(ODataFunctions.CallBound) => ExplicitCall(m),
        MethodCallExpression m when m.Method.DeclaringType == typeof(ODataFunctions) && m.Method.Name == nameof(ODataFunctions.Expression) &&
            TryValue(m.Arguments[0], out var argument) && argument is string text && !string.IsNullOrWhiteSpace(text) => text,
        MethodCallExpression m when m.Method.DeclaringType == typeof(Math) && m.Method.Name == nameof(Math.Round) &&
            m.Arguments.Count == 2 && TryValue(m.Arguments[1], out var rounding) &&
            Equals(rounding, MidpointRounding.AwayFromZero) => $"round({Render(m.Arguments[0])})",
        MethodCallExpression { Method.DeclaringType: var owner, Method.Name: nameof(DateOnly.FromDateTime) } m
            when owner == typeof(DateOnly) && DateTimeReceiver(m.Arguments[0], allowDate: true) is { } date => $"date({Render(date)})",
        MethodCallExpression { Method.DeclaringType: var owner, Method.Name: nameof(TimeOnly.FromDateTime) } m
            when owner == typeof(TimeOnly) && DateTimeReceiver(m.Arguments[0], allowDate: false) is { } time => $"time({Render(time)})",
        MethodCallExpression { Object: { } receiver } m when m.Method.DeclaringType == typeof(string) &&
            m.Arguments.Count == 2 && m.Arguments[0].Type == typeof(string) &&
            TryValue(m.Arguments[1], out var comparison) && Equals(comparison, StringComparison.Ordinal) &&
            StringMatch(m.Method.Name) is { } match => $"{match}({Render(receiver)},{Render(m.Arguments[0])})",
        MethodCallExpression m when MethodFunction(m.Method) is { } function => RenderFunction(function, m),
        _ when TryValue(expression, out var value) => Literal(value),
        _ => throw new NotSupportedException($"Unsupported OData filter expression ({expression.NodeType}).")
    };

    // A coalesce inside a comparison needs no value-level conditional in the
    // $filter syntax: (left ?? right) op value is (left op value) when left is
    // not null, (right op value) otherwise. The case(...) form emitted for a
    // bare coalesce is rejected by OData services, so expand the comparison
    // into the two branches joined over the null test instead.
    private string? CoalesceComparison(BinaryExpression comparison)
    {
        if (comparison.NodeType is not (ExpressionType.Equal or ExpressionType.NotEqual or
                ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual or
                ExpressionType.LessThan or ExpressionType.LessThanOrEqual) ||
            !SupportedOperator(comparison))
            return null;
        BinaryExpression? coalesce = null;
        Expression? other = null;
        var flipped = false;
        if (comparison.Left is BinaryExpression { NodeType: ExpressionType.Coalesce } left)
        {
            coalesce = left;
            other = comparison.Right;
        }
        else if (comparison.Right is BinaryExpression { NodeType: ExpressionType.Coalesce } right)
        {
            coalesce = right;
            other = comparison.Left;
            flipped = true;
        }
        if (coalesce is null || other is null)
            return null;
        var fallback = coalesce.Conversion ?? coalesce.Right;
        var operand = Render(coalesce.Left);
        var whenNotNull = flipped
            ? RenderComparison(comparison.NodeType, other, coalesce.Left)
            : RenderComparison(comparison.NodeType, coalesce.Left, other);
        var whenNull = flipped
            ? RenderComparison(comparison.NodeType, other, fallback)
            : RenderComparison(comparison.NodeType, fallback, other);
        return $"((({operand} ne null) and {whenNotNull}) or (({operand} eq null) and {whenNull}))";
    }

    private string RenderComparison(ExpressionType node, Expression left, Expression right)
    {
        (left, right) = AlignOperandTypes(left, right);
        return Render(Expression.MakeBinary(node, left, right));
    }

    private static (Expression Left, Expression Right) AlignOperandTypes(Expression left, Expression right)
    {
        if (left.Type == right.Type)
            return (left, right);
        if (Nullable.GetUnderlyingType(left.Type) == right.Type)
            return (left, Expression.Convert(right, left.Type));
        if (Nullable.GetUnderlyingType(right.Type) == left.Type)
            return (Expression.Convert(left, right.Type), right);
        return (left, right);
    }

    private string CollectionPredicate(MethodCallExpression call)
    {
        var name = CollectionPath(call.Arguments[0])
            ?? throw new NotSupportedException("OData Any and All require a mapped collection.");
        if (call.Arguments.Count == 1)
            return name + "/any()";
        var predicate = call.Arguments[1];
        if (predicate is UnaryExpression { NodeType: ExpressionType.Quote } quote)
            predicate = quote.Operand;
        if (predicate is not LambdaExpression lambda)
            throw new NotSupportedException("OData Any and All require a child predicate expression.");
        var type = lambda.Parameters[0].Type;
        var child = IsScalar(type) ? map : context.Mapping(type);
        var alias = "n" + depth.ToString(CultureInfo.InvariantCulture);
        var filter = new WebFilter(context, child, lambda.Parameters[0], alias + "/", depth + 1, this);
        var operation = call.Method.Name == nameof(Enumerable.All) ? "all" : "any";
        return $"{name}/{operation}({alias}:{filter.Render(lambda.Body)})";
    }

    private string Contains(Expression source, Expression argument)
    {
        var item = Render(argument);
        if (CollectionPath(source) is { } path)
        {
            var alias = "n" + depth.ToString(CultureInfo.InvariantCulture);
            return $"{path}/any({alias}:({alias} eq {item}))";
        }

        IEnumerable<string> values;
        if (source is NewArrayExpression { NodeType: ExpressionType.NewArrayInit } array &&
            array.Expressions.All(expression => TryValue(expression, out _)))
            values = array.Expressions.Select(Render);
        else if (TryValue(source, out var value) && value is System.Collections.IEnumerable items)
            values = items.Cast<object?>().Select(Literal);
        else
            throw new NotSupportedException("OData Contains requires a collection path or a captured list of scalar values.");

        var literals = values.ToArray();
        if (literals.Length == 0)
            return "false";
        return context.Supports401 ? $"({item} in ({string.Join(',', literals)}))" :
            "(" + string.Join(" or ", literals.Select(literal => $"({item} eq {literal})")) + ")";
    }

    private string ExplicitCall(MethodCallExpression call)
    {
        var bound = call.Method.Name == nameof(ODataFunctions.CallBound);
        var nameIndex = bound ? 1 : 0;
        if (!TryValue(call.Arguments[nameIndex], out var value) || value is not string name ||
            call.Arguments[nameIndex + 1] is not NewArrayExpression { NodeType: ExpressionType.NewArrayInit } arguments)
            throw new NotSupportedException("OData Call requires a function name and inline arguments.");
        foreach (var segment in name.Split('.'))
            WebMapping.ValidateName(segment);
        if (bound)
        {
            var binding = Unbox(call.Arguments[0]) switch
            {
                ParameterExpression p => ParameterPath(p) is "" ? "$it" : ParameterPath(p)?.TrimEnd('/'),
                MemberExpression member => Path(member),
                _ => null
            };
            name = (binding ?? throw new NotSupportedException("An OData bound function requires a mapped resource.")) + "/" + name;
        }
        return name + "(" + string.Join(',', arguments.Expressions.Select(RenderArgument)) + ")";

        string RenderArgument(Expression argument)
        {
            argument = Unbox(argument);
            if (argument is MethodCallExpression named && named.Method.DeclaringType == typeof(ODataFunctions) &&
                named.Method.Name == nameof(ODataFunctions.Parameter))
            {
                if (!TryValue(named.Arguments[0], out var parameterName) || parameterName is not string text)
                    throw new NotSupportedException("OData function parameter names must be known before the request.");
                return WebMapping.ValidateName(text) + "=" + Render(named.Arguments[1]);
            }
            return Render(argument);
        }
    }

    private string? EnumComparison(BinaryExpression expression)
    {
        var left = EnumOperand(expression.Left, out var enumType);
        var right = EnumOperand(expression.Right, out var otherType);
        var type = enumType ?? otherType;
        if (type is null || enumType is not null && otherType is not null && enumType != otherType)
            return null;
        return $"({RenderOperand(left, enumType)} {Operator(expression.NodeType)} {RenderOperand(right, otherType)})";

        string RenderOperand(Expression operand, Type? operandType)
        {
            if (operandType is not null)
                return Render(operand);
            if (TryValue(operand, out var value))
                return Literal(value is null ? null : Enum.ToObject(type, value));
            throw new NotSupportedException("OData cannot compare an enum to a numeric expression.");
        }
    }

    private static Expression EnumOperand(Expression operand, out Type? enumType)
    {
        if (operand is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } convert &&
            (Nullable.GetUnderlyingType(convert.Operand.Type) ?? convert.Operand.Type).IsEnum)
            operand = convert.Operand;
        var type = Nullable.GetUnderlyingType(operand.Type) ?? operand.Type;
        enumType = type.IsEnum ? type : null;
        return operand;
    }

    private static Expression Unbox(Expression expression) =>
        expression is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } box &&
        (box.Type == typeof(object) || box.Type == typeof(Enum)) ? box.Operand : expression;

    private static Expression? SpanArray(Expression expression) => expression switch
    {
        UnaryExpression { NodeType: ExpressionType.Convert, Operand.Type.IsArray: true } conversion => conversion.Operand,
        MethodCallExpression { Method.Name: "op_Implicit", Arguments: [var array] } when array.Type.IsArray => array,
        _ => null
    };

    private static Expression? DateTimeReceiver(Expression expression, bool allowDate) =>
        expression is MemberExpression { Expression: { } receiver, Member.Name: var name } &&
        receiver.Type == typeof(DateTimeOffset) &&
        (name == nameof(DateTimeOffset.DateTime) || allowDate && name == nameof(DateTimeOffset.Date)) ? receiver : null;

    private string? ParameterPath(ParameterExpression p) => p == parameter ? prefix : outer?.OuterPath(p);

    private string? OuterPath(ParameterExpression p) => p == parameter
        ? (depth == 0 ? "$it/" : prefix)
        : outer?.OuterPath(p);

    private string? Path(MemberExpression member)
    {
        if (member is not { Member: PropertyInfo property, Expression: { } owner })
            return null;
        if (owner is ParameterExpression p && ParameterPath(p) is { } root)
            return root + (owner.Type == map.Type ? map : context.Mapping(owner.Type)).Resolve(property).Name;
        if (owner is MemberExpression parent && !IsScalar(parent.Type) && Path(parent) is { } path)
            return path + "/" + context.Mapping(owner.Type).Resolve(property).Name;
        return null;
    }

    private string? CollectionPath(Expression expression) =>
        !IsScalar(expression.Type) && typeof(System.Collections.IEnumerable).IsAssignableFrom(expression.Type) &&
        expression is MemberExpression member ? Path(member) : null;

    private static bool IsEnumerable(MethodCallExpression call) =>
        call.Method.DeclaringType == typeof(Enumerable) || call.Method.DeclaringType == typeof(Queryable);

    private static string? PropertyFunction(PropertyInfo property)
    {
        if (property.DeclaringType == typeof(string) && property.Name == nameof(string.Length))
            return "length";
        if (property.DeclaringType == typeof(TimeSpan) && property.Name == nameof(TimeSpan.TotalSeconds))
            return "totalseconds";
        if (property.DeclaringType != typeof(DateOnly) && property.DeclaringType != typeof(DateTimeOffset) &&
            property.DeclaringType != typeof(TimeOnly))
            return null;
        return property.Name switch
        {
            nameof(DateTimeOffset.Year) => "year",
            nameof(DateTimeOffset.Month) => "month",
            nameof(DateTimeOffset.Day) => "day",
            nameof(DateTimeOffset.Hour) => "hour",
            nameof(DateTimeOffset.Minute) => "minute",
            nameof(DateTimeOffset.Second) => "second",
            _ => null
        };
    }

    private static string? MethodFunction(MethodInfo method)
    {
        var parameters = method.GetParameters();
        if (method.DeclaringType == typeof(string))
        {
            if (method.IsStatic)
                return method.Name == nameof(string.Concat) && parameters.Length == 2 &&
                    parameters[0].ParameterType == typeof(string) && parameters[1].ParameterType == typeof(string)
                    ? "concat" : null;

            if (parameters.Length == 1 && parameters[0].ParameterType == typeof(string))
                return StringMatch(method.Name);

            if (method.Name == nameof(string.Substring))
                return "substring";
            if (parameters.Length == 0)
                return method.Name switch
                {
                    nameof(string.ToLower) or nameof(string.ToLowerInvariant) => "tolower",
                    nameof(string.ToUpper) or nameof(string.ToUpperInvariant) => "toupper",
                    nameof(string.Trim) => "trim",
                    _ => null
                };
        }

        if ((method.DeclaringType == typeof(Math) || method.DeclaringType == typeof(MathF)) && parameters.Length == 1)
            return method.Name switch
            {
                nameof(Math.Floor) => "floor",
                nameof(Math.Ceiling) => "ceiling",
                _ => null
            };

        return null;
    }

    private static string? StringMatch(string name) => name switch
    {
        nameof(string.Contains) => "contains",
        nameof(string.StartsWith) => "startswith",
        nameof(string.EndsWith) => "endswith",
        nameof(string.IndexOf) => "indexof",
        _ => null
    };

    private static bool IsWideningNumericConversion(Type source, Type destination)
    {
        source = Nullable.GetUnderlyingType(source) ?? source;
        destination = Nullable.GetUnderlyingType(destination) ?? destination;
        return source == typeof(float) && destination == typeof(double) ||
            (source == typeof(byte) || source == typeof(short) || source == typeof(int) || source == typeof(long)) &&
            (destination == typeof(float) || destination == typeof(double) || destination == typeof(decimal) ||
             destination == typeof(long) && source != typeof(long) ||
             destination == typeof(int) && (source == typeof(byte) || source == typeof(short)));
    }

    private string RenderFunction(string function, MethodCallExpression call)
    {
        var arguments = call.Arguments.Select(Render);
        if (call.Object is { } receiver)
            arguments = arguments.Prepend(Render(receiver));
        return $"{function}({string.Join(',', arguments)})";
    }

    private static string? Operator(ExpressionType node) => node switch
    {
        ExpressionType.Equal => "eq", ExpressionType.NotEqual => "ne",
        ExpressionType.GreaterThan => "gt", ExpressionType.GreaterThanOrEqual => "ge",
        ExpressionType.LessThan => "lt", ExpressionType.LessThanOrEqual => "le",
        ExpressionType.AndAlso => "and", ExpressionType.OrElse => "or",
        ExpressionType.Add => "add", ExpressionType.Subtract => "sub",
        ExpressionType.Multiply => "mul", ExpressionType.Divide => "div",
        ExpressionType.Modulo => "mod", _ => null
    };

    private static bool SupportedOperator(BinaryExpression expression)
    {
        if (expression.NodeType is ExpressionType.Add or ExpressionType.Subtract or
            ExpressionType.Multiply or ExpressionType.Divide or ExpressionType.Modulo)
        {
            if (expression.NodeType is ExpressionType.Add or ExpressionType.Subtract &&
                expression.Method?.DeclaringType is { } type &&
                (type == typeof(TimeSpan) || type == typeof(DateTimeOffset)))
                return true;
            if (expression.NodeType is ExpressionType.Multiply or ExpressionType.Divide &&
                expression.Method?.DeclaringType == typeof(TimeSpan) && expression.Left.Type == typeof(TimeSpan) &&
                IsNumeric(expression.Right.Type))
                return true;
            return IsNumeric(expression.Type) && (expression.Method is null || expression.Method.DeclaringType == typeof(decimal));
        }
        return expression.Method is null ||
            expression.Method.DeclaringType == typeof(string) || expression.Method.DeclaringType == typeof(decimal) ||
            expression.Method.DeclaringType == typeof(Guid) || expression.Method.DeclaringType == typeof(DateTimeOffset) ||
            expression.Method.DeclaringType == typeof(DateOnly) || expression.Method.DeclaringType == typeof(TimeOnly) ||
            expression.Method.DeclaringType == typeof(TimeSpan);
    }

    private static bool IsNumeric(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(int) || type == typeof(long) || type == typeof(decimal) ||
            type == typeof(float) || type == typeof(double);
    }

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
            type == typeof(float) || type == typeof(Guid) || type == typeof(DateTimeOffset) || type == typeof(DateOnly) ||
            type == typeof(TimeOnly) || type == typeof(TimeSpan) || type == typeof(byte[]) || type.IsEnum;
    }

    private static string Literal(object? value) => value switch
    {
        null => "null",
        string text => "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'",
        bool flag => flag ? "true" : "false",
        DateTimeOffset date => date.ToString("O", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        TimeOnly time => time.ToString("HH:mm:ss.fffffff", CultureInfo.InvariantCulture),
        TimeSpan duration => "duration'" + XmlConvert.ToString(duration) + "'",
        byte[] bytes => "binary'" + Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_') + "'",
        Enum member => EnumLiteral(member),
        double number when !double.IsFinite(number) => NonFinite(number),
        float number when !float.IsFinite(number) => NonFinite(number),
        IFormattable scalar when IsScalar(value.GetType()) => scalar.ToString(null, CultureInfo.InvariantCulture),
        _ => throw new NotSupportedException("Unsupported OData filter value type.")
    };

    private static string EnumLiteral(Enum member)
    {
        var type = member.GetType();
        var name = type.GetCustomAttribute<ODataTypeNameAttribute>()?.Name
            ?? throw new NotSupportedException("OData enum literals require a qualified EDM type name.");
        foreach (var segment in name.Split('.'))
            WebMapping.ValidateName(segment);
        var members = member.ToString().Split(',', StringSplitOptions.TrimEntries);
        foreach (var value in members)
            WebMapping.ValidateName(value);
        return name + "'" + string.Join(',', members) + "'";
    }

    private static string NonFinite(double value) => double.IsNaN(value) ? "NaN" : value > 0 ? "INF" : "-INF";
}
