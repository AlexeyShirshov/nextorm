using System.Globalization;
using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// Translates accesses to an entity's dynamic-columns store (<see cref="DynamicColumnsAttribute"/>)
/// inside a query expression (#493). The indexer reads a result-set column by its constant name, so
/// <c>row.Columns["value"]</c> renders as a column reference exactly like
/// <see cref="SqlFunctions.Column{T}"/>; <c>Count</c> and <c>ContainsKey</c> are schema facts of the
/// bound source — the declared available columns minus the mapped ones — and render as the constant
/// they always have for that source. On an unbound source the result-set shape is not known at
/// preparation time, so <c>Count</c>/<c>ContainsKey</c> fail closed with an actionable message
/// instead of the generic "cannot resolve column" diagnostic.
/// </summary>
internal static class DynamicColumnsStoreTranslator
{
    /// <summary>
    /// Translates a store indexer or <c>ContainsKey</c> call rooted at an entity source parameter.
    /// Returns <c>false</c> when the receiver is not the entity's dynamic-columns store.
    /// </summary>
    internal static bool TryTranslate(BaseExpressionVisitor visitor, MethodCallExpression node)
    {
        if (!TryGetStoreAccess(node.Object, out var entitySource, out var entityType, out var metadata))
            return false;

        if (node.Method.Name == "get_Item" && node.Arguments is [Expression keyExpression])
        {
            var columnName = ReadKey(keyExpression, visitor);
            DynamicColumnSet.ValidateKey(columnName);

            if (!visitor.IsParamMode)
            {
                visitor.AppendColumnReference(entitySource, columnName);
                visitor.ColumnName = columnName;
            }

            return true;
        }

        if (node.Method.Name == nameof(Dictionary<string, object?>.ContainsKey) && node.Arguments is [Expression containsKeyExpression])
        {
            var key = ReadKey(containsKeyExpression, visitor);
            var present = BoundStoreContains(visitor, entityType, metadata, key);

            if (!visitor.IsParamMode)
                visitor.Builder!.Append(present ? "1 = 1" : "1 = 0");

            return true;
        }

        throw new NotSupportedException(
            $"The dynamic-columns store method '{node.Method.Name}' is not supported in a query expression; " +
            "use the indexer with a constant column name (row.Store[\"column\"]), Count or ContainsKey.");
    }

    /// <summary>
    /// Translates <c>row.Store.Count</c> over a bound source. Returns <c>false</c> when the receiver
    /// is not the entity's dynamic-columns store.
    /// </summary>
    internal static bool TryTranslateMember(BaseExpressionVisitor visitor, MemberExpression node)
    {
        if (!TryGetStoreAccess(node.Expression, out _, out var entityType, out var metadata))
            return false;

        if (!string.Equals(node.Member.Name, nameof(Dictionary<string, object?>.Count), StringComparison.Ordinal))
        {
            throw new NotSupportedException(
                $"The dynamic-columns store member '{node.Member.Name}' is not supported in a query expression; " +
                "use Count, ContainsKey or the indexer with a constant column name (row.Store[\"column\"]).");
        }

        var count = BoundStoreCount(visitor, entityType, metadata);
        if (!visitor.IsParamMode)
            visitor.Builder!.Append(count.ToString(CultureInfo.InvariantCulture));
        return true;
    }

    internal static int BoundStoreCount(BaseExpressionVisitor visitor, Type entityType, IEntityMetadata metadata)
    {
        var available = FindBoundColumns(visitor, entityType)
            ?? throw new NotSupportedException(
                "The dynamic-columns store Count cannot be translated for an unbound source: the result-set " +
                "column count is not known at preparation time. Bind the source with BindEntity and declare " +
                "its available columns, or filter on a mapped property instead.");

        var mapped = DynamicColumnSet.MappedNames(metadata);
        var count = 0;
        for (var i = 0; i < available.Count; i++)
        {
            if (!mapped.IsMapped(available[i]))
                count++;
        }

        return count;
    }

    internal static bool BoundStoreContains(
        BaseExpressionVisitor visitor, Type entityType, IEntityMetadata metadata, string key)
    {
        var available = FindBoundColumns(visitor, entityType)
            ?? throw new NotSupportedException(
                $"Whether the dynamic-columns store contains \"{key}\" cannot be translated for an unbound " +
                "source: the result-set columns are not known at preparation time. Bind the source with " +
                "BindEntity and declare its available columns, or filter on a mapped property instead.");

        var mapped = DynamicColumnSet.MappedNames(metadata);
        for (var i = 0; i < available.Count; i++)
        {
            // The store holds exactly the declared columns that are not mapped; a mapped column is
            // never a store key (the read side strips it), so ContainsKey on one is false.
            if (!mapped.IsMapped(available[i])
                && string.Equals(available[i], key, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Recognises <c>entity.Store</c> where <c>entity</c> is a source parameter (or a projection
    /// item member over one) and <c>Store</c> is the entity type's registered dynamic-columns store.
    /// </summary>
    private static bool TryGetStoreAccess(
        Expression? expression, out Expression entitySource, out Type entityType, out IEntityMetadata metadata)
    {
        entitySource = null!;
        entityType = null!;
        metadata = null!;

        if (expression is not MemberExpression { Member: System.Reflection.PropertyInfo storeProperty, Expression: { } source })
            return false;

        if (source is not (ParameterExpression or MemberExpression))
            return false;

        var type = source.Type;
        if (!DataContextCache.Metadata.TryGetValue(type, out var found) || found.DynamicColumnsStore is null)
            return false;

        var storeInfo = found.DynamicColumnsStore.PropertyInfo;
        if (!storeProperty.Equals(storeInfo)
            && !(string.Equals(storeProperty.Name, storeInfo.Name, StringComparison.Ordinal)
                && storeInfo.DeclaringType is not null
                && storeInfo.DeclaringType.IsAssignableFrom(type)))
            return false;

        entitySource = source;
        entityType = type;
        metadata = found;
        return true;
    }

    /// <summary>The declared columns of the bound source for <paramref name="entityType"/>, when the root command is one.</summary>
    private static IReadOnlyList<string>? FindBoundColumns(BaseExpressionVisitor visitor, Type entityType)
    {
        if (visitor.QueryProvider is not QueryCommand root)
            return null;

        if (root.From?.SourceBinding is { } main && main.EntityType == entityType)
            return main.AvailableColumns;

        if (root.Joins is { } joins)
        {
            for (var i = 0; i < joins.Length; i++)
            {
                if (joins[i].From.SourceBinding is { } binding && binding.EntityType == entityType)
                    return binding.AvailableColumns;
            }
        }

        return null;
    }

    private static string ReadKey(Expression keyExpression, BaseExpressionVisitor visitor)
    {
        if (keyExpression is ConstantExpression { Value: string constant })
            return constant;

        if (!keyExpression.Has<ParameterExpression>()
            && ValueExpressionAccessor.Evaluate(keyExpression, visitor.QueryProvider, visitor.Logger) is string captured)
            return captured;

        throw new NotSupportedException(
            "A dynamic-column key in a query expression must be a constant string column name.");
    }
}
