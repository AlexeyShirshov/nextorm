using System.Linq.Expressions;
using System.Reflection;
using MongoDB.Bson;
using NextORM.Core;

namespace NextORM.MongoDB;

internal sealed class MongoProjection(MongoMapping mapping)
{
    private static readonly MethodInfo ReadMethod = ((Func<BsonDocument, IPropertyMetadata, object?>)MongoMapping.Read).Method;
    private readonly ParameterExpression _document = Expression.Parameter(typeof(BsonDocument));
    private readonly BsonDocument _fields = new();

    internal (BsonDocument Fields, Func<BsonDocument, TResult> Read) Create<TResult>(LambdaExpression? projection)
    {
        var body = projection is null || projection.Parameters.Count == 1 && projection.Body == projection.Parameters[0]
            ? Entity(typeof(TResult))
            : projection.Parameters.Count == 1 ? Project(projection.Body, projection.Parameters[0]) : throw MongoQuery.Unsupported();
        if (_fields.ElementCount == 0)
            throw MongoQuery.Unsupported();
        if (!_fields.Contains("_id"))
            _fields.Add("_id", 0);
        return (_fields, Expression.Lambda<Func<BsonDocument, TResult>>(body, _document).Compile());
    }

    private MemberInitExpression Entity(Type type)
    {
        if (type.IsAbstract || (!type.IsValueType && type.GetConstructor(Type.EmptyTypes) is null))
            throw MongoQuery.Unsupported();
        var bindings = new List<MemberBinding>();
        foreach (var property in mapping.Properties)
        {
            if (property.PropertyInfo.SetMethod?.IsPublic != true)
                throw MongoQuery.Unsupported();
            bindings.Add(Expression.Bind(property.PropertyInfo, Read(property)));
        }
        return Expression.MemberInit(Expression.New(type), bindings);
    }

    private Expression Project(Expression expression, ParameterExpression source)
        => expression switch
        {
            NewExpression init => init.Update(init.Arguments.Select(argument => Field(argument, source))),
            MemberInitExpression init => init.Update(
                init.NewExpression.Update(init.NewExpression.Arguments.Select(argument => Field(argument, source))),
                init.Bindings.Select(binding => binding is MemberAssignment assignment
                    ? Expression.Bind(assignment.Member, Field(assignment.Expression, source))
                    : throw MongoQuery.Unsupported())),
            _ => Field(expression, source),
        };

    private Expression Field(Expression expression, ParameterExpression source)
        => MongoPredicate.DirectMember(expression, source) is { } member
            ? Read(mapping.Property(member))
            : throw MongoQuery.Unsupported();

    private UnaryExpression Read(IPropertyMetadata property)
    {
        _fields.Set(MongoMapping.Field(property), 1);
        return Expression.Convert(Expression.Call(ReadMethod, _document, Expression.Constant(property, typeof(IPropertyMetadata))), property.PropertyInfo.PropertyType);
    }
}
