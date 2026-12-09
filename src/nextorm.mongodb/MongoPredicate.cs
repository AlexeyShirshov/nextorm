using System.Linq.Expressions;
using System.Reflection;
using MongoDB.Bson;
using NextORM.Core;

namespace NextORM.MongoDB;

internal static class MongoPredicate
{
    internal static BsonDocument Translate(Expression? condition, MongoMapping mapping)
        => condition switch
        {
            null => new BsonDocument(),
            LambdaExpression { Parameters.Count: 1 } lambda => Translate(lambda.Body, lambda.Parameters[0], mapping),
            _ => throw MongoQuery.Unsupported(),
        };

    private static BsonDocument Translate(Expression expression, ParameterExpression parameter, MongoMapping mapping)
    {
        if (expression is BinaryExpression binary)
        {
            if (binary.NodeType is ExpressionType.AndAlso or ExpressionType.OrElse)
                return new BsonDocument(binary.NodeType == ExpressionType.AndAlso ? "$and" : "$or",
                    new BsonArray { Translate(binary.Left, parameter, mapping), Translate(binary.Right, parameter, mapping) });

            if (DirectMember(binary.Left, parameter) is { } left)
                return Compare(mapping.Property(left), binary.NodeType, Value(binary.Right));
            if (DirectMember(binary.Right, parameter) is { } right)
                return Compare(mapping.Property(right), Reverse(binary.NodeType), Value(binary.Left));
        }
        if (expression is UnaryExpression { NodeType: ExpressionType.Not } not)
            return new BsonDocument("$nor", new BsonArray { Translate(not.Operand, parameter, mapping) });
        if (expression.Type == typeof(bool) && DirectMember(expression, parameter) is { } member)
            return Compare(mapping.Property(member), ExpressionType.Equal, true);
        if (expression is ConstantExpression { Value: bool flag })
            return flag ? new BsonDocument() : new BsonDocument("$expr", BsonBoolean.False);
        throw MongoQuery.Unsupported();
    }

    internal static MemberInfo? DirectMember(Expression? expression, ParameterExpression parameter)
        => expression is MemberExpression member && member.Expression == parameter ? member.Member : null;

    private static object? Value(Expression expression) => expression switch
    {
        ConstantExpression value => value.Value,
        MemberExpression { Member: FieldInfo field, Expression: not null } member => field.GetValue(Value(member.Expression)),
        UnaryExpression { NodeType: ExpressionType.Convert, Method: null } convert
            when Nullable.GetUnderlyingType(convert.Type) == convert.Operand.Type => Value(convert.Operand),
        _ => throw MongoQuery.Unsupported(),
    };

    private static BsonDocument Compare(IPropertyMetadata property, ExpressionType operation, object? value)
    {
        var op = operation switch
        {
            ExpressionType.Equal => "$eq",
            ExpressionType.NotEqual => "$ne",
            ExpressionType.GreaterThan => "$gt",
            ExpressionType.GreaterThanOrEqual => "$gte",
            ExpressionType.LessThan => "$lt",
            ExpressionType.LessThanOrEqual => "$lte",
            _ => throw MongoQuery.Unsupported(),
        };
        var encoded = MongoMapping.Encode(property, value);
        if (encoded.IsBsonArray || encoded.IsBsonDocument)
            throw MongoQuery.Unsupported();
        return new BsonDocument(MongoMapping.Field(property), new BsonDocument(op, encoded));
    }

    private static ExpressionType Reverse(ExpressionType operation) => operation switch
    {
        ExpressionType.GreaterThan => ExpressionType.LessThan,
        ExpressionType.GreaterThanOrEqual => ExpressionType.LessThanOrEqual,
        ExpressionType.LessThan => ExpressionType.GreaterThan,
        ExpressionType.LessThanOrEqual => ExpressionType.GreaterThanOrEqual,
        _ => operation,
    };
}
