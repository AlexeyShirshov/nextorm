using System.Linq.Expressions;
using MongoDB.Bson;
using MongoDB.Driver;
using NextORM.Core;

namespace NextORM.MongoDB;

internal static class MongoQuery
{
    internal static MongoMapping Validate(IDataContext context, QueryCommand command)
    {
        var type = command.EntityType ?? (command.ProjectionExpression is { Parameters.Count: 1 } projection ? projection.Parameters[0].Type : null);
        if (type is null || command.From is not (null or { SourceType: not null })
            || command.From is { SourceType: var source } && source != type
            || command.Joins is { Length: > 0 } || command.UnionQuery is not null || command.GroupBy is not null
            || command.Having is not null || command.IsDistinct || command.GroupByWithTotals || command.GroupingSets is not null
            || command.DistinctOn is not null || command.LimitBy is not null || command.Paging.HasWithTies
            || command.ArrayJoinExpressions is { Count: > 0 } || command.Windows is { Count: > 0 }
            || command.ForJsonClause is not null || command.ForXmlClause is not null || command.DocumentMode
            || !command.EagerLoadShape.IsEmpty || command.Ctes is { Count: > 0 } || command.Components is { Count: > 0 }
            || command.OuterReferences is { Count: > 0 } || command.NavigationChain is not null
            || command.NavigationPaths is { Count: > 0 } || command.Temporal is not null || command.TableSample is not null
            || command.RowLock is not null || command.SourceLockClause is not null || command.PreWhere is not null
            || command.Final || command.SampleRatio is not null || command.Settings is { Count: > 0 }
            || command.Hints is { Count: > 0 } || command.IndexHints is { Count: > 0 } || command.CommandTimeout is not null
            || command.MappingVariant != MappingVariant.Default || command.NamingConvention is not null
            || command.IgnoreColumns || command.PerParentPaging || command.HasTopLevelInValues)
            throw Unsupported();
        return new MongoMapping(context, type);
    }

    internal static BsonDocument MutationFilter(IDataContext context, QueryCommand command)
    {
        var mapping = Validate(context, command);
        if (!command.Paging.IsEmpty || command.Sorting is { Length: > 0 } || command.ProjectionExpression is not null)
            throw Unsupported();
        return MongoPredicate.Translate(command.Condition, mapping);
    }

    internal static FindOptions<BsonDocument, BsonDocument> FindOptions<TResult>(QueryCommand command, MongoMapping mapping,
        out Func<BsonDocument, TResult> read)
    {
        var sort = new BsonDocument();
        if (command.Sorting is { } ordering)
        {
            foreach (var key in ordering)
            {
                if (key.SortExpression is not LambdaExpression { Parameters.Count: 1 } selector
                    || key.NullsPosition != NullsPosition.Default
                    || MongoPredicate.DirectMember(Unbox(selector.Body), selector.Parameters[0]) is not { } member)
                    throw Unsupported();
                var name = MongoMapping.Field(mapping.Property(member));
                if (sort.Contains(name))
                    throw Unsupported();
                sort.Add(name, key.Direction == OrderDirection.Desc ? -1 : 1);
            }
        }
        var projection = new MongoProjection(mapping).Create<TResult>(command.ProjectionExpression);
        read = projection.Read;
        return new FindOptions<BsonDocument, BsonDocument>
        {
            Projection = projection.Fields,
            Sort = sort.ElementCount == 0 ? null : sort,
            Skip = command.Paging.Offset == 0 ? null : command.Paging.Offset,
            Limit = command.Paging.Limit == 0 ? null : command.Paging.Limit,
        };
    }

    private static Expression Unbox(Expression expression)
        => expression is UnaryExpression { NodeType: ExpressionType.Convert, Type: var target, Method: null } boxed
            && target == typeof(object) ? boxed.Operand : expression;

    internal static NotSupportedException Unsupported() => new("This query shape is not supported by the Nextorm MongoDB provider.");
}
