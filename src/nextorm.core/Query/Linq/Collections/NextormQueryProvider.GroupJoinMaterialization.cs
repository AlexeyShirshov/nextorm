using System.Linq.Expressions;

namespace NextORM.Core;

internal sealed partial class NextormQueryProvider<TEntity>
{
    private const string GroupJoinOrdinalColumn = "__nextorm_group_join_ordinal";

    private static bool IsGroupJoinCollectionResult(LambdaExpression selector) =>
        new UsesParameter(selector.Parameters[1]).Check(selector.Body)
        && IsGroupJoinMaterializationShape(selector.Body, selector.Parameters[0], selector.Parameters[1]);

    private static bool IsGroupJoinMaterializationShape(Expression expression, ParameterExpression outer, ParameterExpression group) =>
        expression switch
        {
            ParameterExpression parameter => parameter == outer || parameter == group,
            MemberExpression { Expression: var owner } => owner == outer,
            ConstantExpression => true,
            NewExpression constructor => constructor.Arguments.All(argument =>
                IsGroupJoinMaterializationShape(argument, outer, group)),
            MemberInitExpression { NewExpression.Arguments.Count: 0 } initializer => initializer.Bindings.All(binding =>
                binding is MemberAssignment assignment && IsGroupJoinMaterializationShape(assignment.Expression, outer, group)),
            _ => false,
        };

    private static QueryCommand<TResult> TranslateMaterializedGroupJoin<TOuter, TInner, TKey, TResult>(
        EntityBuilder<TOuter> left, Sorting[]? leftSorting, QueryCommand<TInner> right,
        Expression<Func<TOuter, TKey>> outerKey, Expression<Func<TInner, TKey>> innerKey,
        Expression<Func<TOuter, IEnumerable<TInner>, TResult>> result)
    {
        var namedInner = right.ProjectionExpression?.Body is
            NewExpression { Members.Count: > 0 } or MemberInitExpression { Bindings.Count: > 0 };
        var mappedInner = DataContextCache.Metadata.TryGetValue(typeof(TInner), out var innerMapping) && innerMapping.Properties.Count > 0
            && (right.ProjectionExpression?.Body is null or ParameterExpression || IsWholeMappedJoinItem<TInner>(right.ProjectionExpression));
        if (typeof(TOuter).IsValueType || typeof(TInner).IsValueType
            || !DataContextCache.Metadata.TryGetValue(typeof(TOuter), out var outerMapping) || outerMapping.Properties.Count == 0
            || (!namedInner && !mappedInner))
            throw new NotSupportedException("NextORM LINQ buffered GroupJoin requires a mapped reference-type outer source and a mapped or flat named reference-type inner source.");

        var match = Expression.Lambda<Func<TOuter, TInner, bool>>(
            MatchJoinKey(outerKey.Body, innerKey.Body), outerKey.Parameters[0], innerKey.Parameters[0]);
        var context = left.DataProvider;
        var numberedLeft = left.ToCommand();
        var leftKeys = leftSorting is { Length: > 0 } ? leftSorting : [GroupJoinDefaultOrder<TOuter>(outerKey.Parameters[0], outerMapping)];
        numberedLeft.DerivedOutputColumn = (GroupJoinOrdinalColumn, BuildGroupJoinOrdinal(leftKeys, outerKey.Parameters[0]));

        var rightSource = DerivePreservingOrder(right, out var rightSorting);
        var markedRight = ReadDerived(rightSource, right);
        markedRight.DerivedOutputColumn = (QueryCommand.NamedRowPresenceColumn, rightSorting is { Length: > 0 }
            ? BuildGroupJoinOrdinal(rightSorting, innerKey.Parameters[0]) : Expression.Constant(1));

        // Give every outer occurrence its own identity before joining, including duplicate keys and rows.
        // A negative ordinal identifies left-join padding; no value from the inner object is a sentinel.
        Expression<Func<TOuter, TInner, QueryableGroupRow<TOuter, TInner>>> row = (outer, inner) =>
            new QueryableGroupRow<TOuter, TInner>(outer, inner,
                SqlFunctions.Column<long?>(inner!, QueryCommand.NamedRowPresenceColumn) == null
                    ? -SqlFunctions.Column<long>(outer!, GroupJoinOrdinalColumn)
                    : SqlFunctions.Column<long>(outer!, GroupJoinOrdinalColumn));
        if (namedInner)
        {
            var shape = Reproject<TInner>(right.ProjectionExpression!.Body);
            var present = NamedRowIsPresent(ReadNamedRowPresence(shape.Parameters[0]));
            var value = new BindNamedDefault(shape.Parameters[0], present, fallback: null, useOutputNames: true).Visit(shape.Body);
            var nullableRow = Expression.Condition(present, value, Expression.Constant(null, typeof(TInner)));
            var inner = row.Parameters[1];
            var construction = (NewExpression)row.Body;
            var item = JoinIntoSpecHelpers.ReplaceParameter(nullableRow, shape.Parameters[0], inner);
            row = row.Update(construction.Update([construction.Arguments[0], item, construction.Arguments[2]]), row.Parameters);
        }

        Expression<Func<TOuter, object?>> orderLeft = outer => SqlFunctions.Column<long>(outer!, GroupJoinOrdinalColumn);
        Expression<Func<TInner, object?>> orderRight = inner => SqlFunctions.Column<long?>(inner!, QueryCommand.NamedRowPresenceColumn);
        var rows = ProjectCollectionJoin(context.From(numberedLeft).LeftJoin(markedRight, match), row,
            [new Sorting(orderLeft)], rightSorting is null ? [] : [new Sorting(orderRight)], preserveLeft: true);
        rows.NeedsOuterJoinNullSettings = true;

        return new QueryCommand<TResult>(context, new QueryDefinition())
        {
            CollectionSlotCarrier = new BufferedGroupJoin<TOuter, TInner, TResult>(rows, result.Compile()),
        };
    }

    private static Sorting GroupJoinDefaultOrder<TOuter>(ParameterExpression row, IEntityMetadata metadata)
    {
        var property = metadata.Properties.FirstOrDefault(static column => column.IsKey
                && RawMapperFactory.IsScalarType(column.PropertyInfo.PropertyType))
            ?? metadata.Properties.FirstOrDefault(static column => RawMapperFactory.IsScalarType(column.PropertyInfo.PropertyType))
            ?? throw new NotSupportedException("NextORM LINQ buffered GroupJoin needs a scalar column for numbering.");
        return new Sorting(Expression.Lambda<Func<TOuter, object?>>(
            Expression.Convert(Expression.Property(row, property.PropertyInfo), typeof(object)), row));
    }

    private static Expression BuildGroupJoinOrdinal(Sorting[] sorting, ParameterExpression row)
    {
        Expression<Func<WindowOrder[], long>> ordinal = order => SqlFunctions.Sql.RowNumber64().Over(order, null);
        var keys = Expression.NewArrayInit(typeof(WindowOrder), BuildCollectionWindowOrder(sorting, row));
        return JoinIntoSpecHelpers.ReplaceParameter(ordinal.Body, ordinal.Parameters[0], keys);
    }

    private sealed class BufferedGroupJoin<TOuter, TInner, TResult>(
        QueryCommand<QueryableGroupRow<TOuter, TInner>> rows,
        Func<TOuter, IEnumerable<TInner>, TResult> result) : CollectionSlotCarrier<TResult>, IBufferedGroupJoinCarrier
    {
        internal override string UnsupportedTerminal() =>
            "NextORM LINQ GroupJoin with a collection result supports synchronous enumeration, ToList, and ToArray.";

        internal override List<TResult> ToList(ReadOnlySpan<object?> @params)
        {
            var output = new List<TResult>();
            List<TInner>? group = null;
            TOuter outer = default!;
            long ordinal = 0;
            foreach (var row in rows.ToList(@params))
            {
                var current = Math.Abs(row.Rank);
                if (current != ordinal)
                {
                    if (group is not null)
                        output.Add(result(outer, group));

                    ordinal = current;
                    outer = row.Key;
                    group = [];
                }

                if (row.Rank > 0)
                    group!.Add(row.Element);
            }

            if (group is not null)
                output.Add(result(outer, group));

            return output;
        }
    }
}

internal interface IBufferedGroupJoinCarrier;
