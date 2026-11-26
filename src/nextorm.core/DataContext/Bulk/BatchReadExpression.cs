using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

// Start with scalar mapped members and primitive comparisons/arithmetic. Do not admit arbitrary
// methods, properties on closures, or computed values that a translator can inline into the SQL.
internal static class BatchReadExpression
{
    internal static bool IsSupported(Type entityType, Expression? condition, LambdaExpression projection)
        => (condition is null || condition is LambdaExpression filter && IsSupportedPredicate(entityType, filter))
            && IsSupportedLambda(entityType, projection);

    internal static bool IsSupportedPredicate(Type entityType, LambdaExpression predicate)
        => IsSupportedLambda(entityType, predicate);

    private static bool IsSupportedLambda(Type entityType, LambdaExpression lambda)
        => lambda.Parameters is { Count: 1 } && lambda.Parameters[0].Type == entityType
            && IsSupported(lambda.Parameters[0], lambda.Body);

    private static bool IsSupported(ParameterExpression row, Expression node, bool comparisonOperand = false)
    {
        if (!IsScalar(node.Type))
            return false;

        if (IsColumn(row, node))
            return true;

        return node switch
        {
            ConstantExpression { Value: not null } => true,
            MemberExpression { Member: FieldInfo field, Expression: ConstantExpression closure }
                when comparisonOperand && node.Type != typeof(bool)
                    && !field.IsStatic && field.DeclaringType == closure.Type && closure.Value is not null
                    && closure.Type.IsDefined(typeof(CompilerGeneratedAttribute)) => true,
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

    // A captured field is proven bindable only on a comparison against a direct column. Other
    // subexpressions can fold or inline it even if another occurrence uses the same parameter name.
    private static bool IsColumn(ParameterExpression row, Expression node)
        => node switch
        {
            MemberExpression { Member: PropertyInfo property, Expression: var owner }
                => ReferenceEquals(owner, row) && property.DeclaringType == row.Type,
            MethodCallExpression { Object: var source, Arguments: [ConstantExpression { Value: string }] } call
                => ReferenceEquals(source, row) && call.Method.DeclaringType == typeof(TableAlias)
                    && TableAliasAccessors.IsAccessor(call.Method.Name),
            _ => false,
        };

    private static bool IsScalar(Type type)
        => type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte)
            || type == typeof(bool);
}
