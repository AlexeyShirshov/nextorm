using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

// Support scalar expressions and flat projections of direct scalar columns. Do not admit arbitrary
// methods, properties on closures, or computed values that a translator can inline into the SQL.
internal static class BatchReadExpression
{
    private const int MaxProjectionColumns = 32;

    internal static bool IsSupported(
        Type entityType, Expression? condition, LambdaExpression projection, bool allowTimeOnly, SelectExpression[]? preparedColumns = null)
        => (condition is null || condition is LambdaExpression filter && IsSupportedPredicate(entityType, filter))
            && projection.Parameters is { Count: 1 } && projection.Parameters[0].Type == entityType
            && IsSupportedProjection(projection.Parameters[0], projection.Body, allowTimeOnly, preparedColumns);

    internal static bool IsSupportedPredicate(Type entityType, LambdaExpression predicate)
        => predicate.Parameters is { Count: 1 } && predicate.Parameters[0].Type == entityType
            && IsSupportedPredicate(predicate.Parameters[0], predicate.Body);

    private static bool IsSupportedPredicate(ParameterExpression row, Expression node)
        => node switch
        {
            BinaryExpression { Method: null, Conversion: null, NodeType: ExpressionType.AndAlso or ExpressionType.OrElse } logical
                => IsSupportedPredicate(row, logical.Left) && IsSupportedPredicate(row, logical.Right),
            BinaryExpression comparison when IsSupportedMappedReadComparison(row, comparison) => true,
            UnaryExpression { NodeType: ExpressionType.Not, Method: null, Operand: MemberExpression column }
                => IsMappedBooleanColumn(row, column),
            UnaryExpression
            {
                NodeType: ExpressionType.Not, Method: null,
                Operand: BinaryExpression { Method: null, Conversion: null, NodeType: ExpressionType.AndAlso or ExpressionType.OrElse } group,
            } => IsSupportedPredicate(row, group),
            UnaryExpression { NodeType: ExpressionType.Not, Method: null, Operand: BinaryExpression comparison }
                => IsSupportedMappedReadComparison(row, comparison),
            _ => IsSupported(row, node),
        };

    private static bool IsSupportedMappedReadComparison(ParameterExpression row, BinaryExpression comparison)
        => IsMappedCaptureComparison(row, comparison) || IsMappedNullCheck(row, comparison)
            || IsMappedColumnComparison(row, comparison);

    internal static bool IsMappedBooleanColumn(ParameterExpression row, Expression node)
        => node is MemberExpression && node.Type == typeof(bool) && IsColumn(row, node);

    internal static bool IsMappedColumnComparison(ParameterExpression row, BinaryExpression comparison)
        => IsMappedComparison(comparison)
            && comparison is { Left: MemberExpression left, Right: MemberExpression right }
            && left.Type == right.Type && IsMappedComparisonType(left.Type) && IsColumn(row, left) && IsColumn(row, right);

    // A literal null fixes the SQL's null-test shape. A nullable capture can change that shape.
    internal static bool IsMappedNullCheck(ParameterExpression row, BinaryExpression comparison)
    {
        if (comparison is not { Conversion: null, NodeType: ExpressionType.Equal or ExpressionType.NotEqual })
            return false;

        // String and decimal comparisons can carry their CLR operator. Exclude custom operators.
        var method = comparison.Method;
        if (method is not null && (!method.IsSpecialName
            || method.Name != (comparison.NodeType == ExpressionType.Equal ? "op_Equality" : "op_Inequality")))
        {
            return false;
        }

        return IsMappedNullOperand(row, comparison.Left, comparison.Right, method?.DeclaringType)
            || IsMappedNullOperand(row, comparison.Right, comparison.Left, method?.DeclaringType);
    }

    private static bool IsMappedNullOperand(ParameterExpression row, Expression column, Expression value, Type? operatorType)
    {
        if (value is not ConstantExpression { Value: null }
            || column is not MemberExpression || column.Type != value.Type || !IsColumn(row, column))
        {
            return false;
        }

        var underlying = Nullable.GetUnderlyingType(column.Type);
        var valueType = underlying ?? column.Type;
        return (operatorType is null || operatorType == valueType)
            && (valueType == typeof(string) || underlying is not null && (underlying == typeof(decimal) || IsScalar(underlying)));
    }

    private static bool IsSupportedProjection(ParameterExpression row, Expression body, bool allowTimeOnly, SelectExpression[]? preparedColumns)
    {
        switch (body)
        {
            case NewExpression { Constructor: { } constructor, Arguments.Count: >= 2 and <= MaxProjectionColumns } projection
                when !TypeFacts.IsSingleColumnProjection(body.Type) && !TypeFacts.IsValueTupleType(body.Type):
            {
                var parameters = preparedColumns is null ? null : constructor.GetParameters();
                if (preparedColumns is not null && preparedColumns.Length != projection.Arguments.Count)
                    return false;

                for (var i = 0; i < projection.Arguments.Count; i++)
                {
                    if (!IsProjectedColumn(row, projection.Arguments[i], parameters?[i].Name, allowTimeOnly, preparedColumns, i))
                        return false;
                }

                return true;
            }
            case MemberInitExpression { NewExpression.Arguments.Count: 0, Bindings.Count: >= 2 and <= MaxProjectionColumns } projection:
            {
                if (preparedColumns is not null && preparedColumns.Length != projection.Bindings.Count)
                    return false;

                for (var i = 0; i < projection.Bindings.Count; i++)
                {
                    if (projection.Bindings[i] is not MemberAssignment { Member: PropertyInfo property } assignment
                        || !IsProjectedColumn(row, assignment.Expression, property.Name, allowTimeOnly, preparedColumns, i))
                        return false;
                }

                return true;
            }
            case MemberExpression { Member: PropertyInfo property } when IsAdditionalMappedProjectionType(body.Type, allowTimeOnly):
                return TypeFacts.IsSingleColumnProjection(body.Type) && (preparedColumns is null or { Length: 1 })
                    && IsProjectedColumn(row, body, property.Name, allowTimeOnly, preparedColumns, 0);
            case MethodCallExpression accessor when IsNamedDecimalProjection(accessor):
                return (preparedColumns is null or { Length: 1 })
                    && IsProjectedColumn(row, accessor, preparedColumns?[0].PropertyName, allowTimeOnly, preparedColumns, 0);
            default:
                return IsSupported(row, body);
        }
    }

    // Constructor parameters and initializer members determine the output names. Verify that
    // preparation kept that layout: the shape uses those symbols, not a mutable select list.
    private static bool IsProjectedColumn(
        ParameterExpression row, Expression expression, string? name, bool allowTimeOnly, SelectExpression[]? preparedColumns, int index)
        => (IsScalar(expression.Type) || expression is MemberExpression && IsAdditionalMappedProjectionType(expression.Type, allowTimeOnly)
                || IsNamedDecimalProjection(expression))
            && IsColumn(row, expression)
            && (preparedColumns is null || (preparedColumns[index] is
                {
                     Converter: null, ProjectionItem: null, IsProjectionOutputReference: false, IsLobStreaming: false,
                    Expression: { } selected,
                } prepared
                && prepared.PropertyType == expression.Type && prepared.PropertyName == name
                && MatchesColumn(row, expression, selected)));

    // A direct mapped projection doesn't bind these values or run comparison/literal lowering.
    // A named decimal projection passes the same direct-column check separately.
    private static bool IsAdditionalMappedProjectionType(Type type, bool allowTimeOnly)
    {
        var underlying = Nullable.GetUnderlyingType(type);
        var valueType = underlying ?? type;
        return valueType == typeof(string) || valueType == typeof(decimal) || valueType == typeof(byte[])
            || valueType == typeof(float) || valueType == typeof(double)
            || valueType == typeof(uint) || valueType == typeof(ulong)
            || valueType == typeof(DateTime) || valueType == typeof(DateTimeOffset) || valueType == typeof(Guid)
            || valueType == typeof(TimeSpan)
            || (allowTimeOnly && valueType == typeof(TimeOnly))
            || (underlying is not null && IsScalar(underlying));
    }

    private static bool IsNamedDecimalProjection(Expression expression)
        => expression is MethodCallExpression { Method.Name: nameof(TableAlias.GetDecimal) }
            && expression.Type == typeof(decimal);

    private static bool MatchesColumn(ParameterExpression row, Expression expression, Expression selected)
    {
        // Preparation retains the entire selector for a scalar projection.
        if (selected is LambdaExpression { Parameters: [var parameter] } selector && ReferenceEquals(row, parameter))
        {
            selected = selector.Body;
        }

        return (expression, selected) switch
        {
            (MemberExpression expected, MemberExpression actual)
                => ReferenceEquals(row, actual.Expression) && expected.Member == actual.Member,
            (MethodCallExpression { Arguments: [ConstantExpression { Value: string name }] } expected,
                MethodCallExpression { Arguments: [ConstantExpression { Value: string selectedName }] } actual)
                => ReferenceEquals(row, actual.Object) && expected.Method == actual.Method && name == selectedName,
            _ => false,
        };
    }

    private static bool IsSupported(ParameterExpression row, Expression node, bool comparisonOperand = false)
    {
        if (!IsScalar(node.Type))
            return false;

        if (IsColumn(row, node))
            return true;

        return node switch
        {
            ConstantExpression { Value: not null } => true,
            MemberExpression when comparisonOperand => node.Type != typeof(bool) && IsDirectCapture(node),
            BinaryExpression { Method: null, Conversion: null } binary
                when binary.NodeType is ExpressionType.Equal or ExpressionType.NotEqual
                    or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual
                    or ExpressionType.LessThan or ExpressionType.LessThanOrEqual
                => IsSupported(row, binary.Left, IsColumn(row, binary.Right))
                    && IsSupported(row, binary.Right, IsColumn(row, binary.Left)),
            BinaryExpression { Method: null, Conversion: null } binary
                when binary.NodeType is ExpressionType.AndAlso or ExpressionType.OrElse or ExpressionType.Add or ExpressionType.Subtract
                    or ExpressionType.Multiply or ExpressionType.Divide or ExpressionType.Modulo
                => IsSupported(row, binary.Left) && IsSupported(row, binary.Right),
            UnaryExpression { NodeType: ExpressionType.Convert, Method: null } convert
                => IsSupported(row, convert.Operand, comparisonOperand),
            _ => false,
        };
    }

    internal static bool IsMappedCaptureComparison(ParameterExpression row, BinaryExpression comparison)
        => IsMappedComparison(comparison)
            && (IsMappedCaptureComparison(row, comparison.Left, comparison.Right)
                || IsMappedCaptureComparison(row, comparison.Right, comparison.Left));

    private static bool IsMappedComparison(BinaryExpression comparison)
        => comparison is
        {
            Conversion: null, IsLifted: false,
            NodeType: ExpressionType.Equal or ExpressionType.NotEqual
                or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual
                or ExpressionType.LessThan or ExpressionType.LessThanOrEqual,
        } && (comparison.Method is null
            || comparison.Method is { IsSpecialName: true, DeclaringType: { } declaring } && declaring == typeof(decimal)
                 && comparison.Left.Type == typeof(decimal));

    private static bool IsMappedComparisonType(Type type) => IsScalar(type) || type == typeof(decimal);

    // Neither a computed operand nor a name-only accessor proves a direct mapped comparison.
    // Decimal captures are eligible here as predicate operands, not as scalar expressions.
    private static bool IsMappedCaptureComparison(ParameterExpression row, Expression column, Expression value)
        => column is MemberExpression && column.Type == value.Type
            && IsColumn(row, column) && IsMappedComparisonType(value.Type) && IsDirectCapture(value);

    private static bool IsDirectCapture(Expression node)
        => node is MemberExpression { Member: FieldInfo { IsStatic: false } field, Expression: ConstantExpression closure }
            && field.DeclaringType == closure.Type && closure.Value is not null
            && closure.Type.IsDefined(typeof(CompilerGeneratedAttribute));

    // A captured field is proven bindable only on a comparison against a direct column. Other
    // subexpressions can fold or inline it even if another occurrence uses the same parameter name.
    private static bool IsColumn(ParameterExpression row, Expression node)
        => node switch
        {
            MemberExpression { Member: PropertyInfo property, Expression: var owner }
                => ReferenceEquals(owner, row) && property.DeclaringType == row.Type,
            MethodCallExpression { Object: var source, Arguments: [ConstantExpression { Value: string name }] } call
                => ReferenceEquals(source, row) && call.Method.DeclaringType == typeof(TableAlias)
                    && IsPlainIdentifier(name) && TableAliasAccessors.IsAccessor(call.Method.Name),
            _ => false,
        };

    // An accessor can emit its argument unquoted. Only plain identifiers prove a direct column;
    // punctuation, qualification, and raw SQL fragments stay on the regular rendering path.
    internal static bool IsPlainIdentifier(ReadOnlySpan<char> name)
    {
        if (name.Length == 0 || (name[0] != '_' && !char.IsAsciiLetter(name[0])))
            return false;

        for (var i = 1; i < name.Length; i++)
            if (name[i] != '_' && !char.IsAsciiLetterOrDigit(name[i]))
                return false;

        return true;
    }

    internal static bool IsScalar(Type type)
        => type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte)
            || type == typeof(bool);
}
