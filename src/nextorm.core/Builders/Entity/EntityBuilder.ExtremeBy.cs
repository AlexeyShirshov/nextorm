using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <content>Native extremum-by-key selection (<c>MaxBy</c>/<c>MinBy</c>) over a mapped source.</content>
public partial class EntityBuilder<TEntity>
{
    /// <summary>
    /// Keeps only the row whose <paramref name="keySelector"/> value is greatest, as a single-row
    /// query (empty when the composed source has no rows). Keys compare with
    /// <see cref="Comparer{TKey}.Default"/> semantics, so a <see langword="null"/> key is the
    /// smallest value and can win only when every key is <see langword="null"/>. Rows tied on the
    /// greatest key are resolved deterministically: first by this query's existing ordering, then
    /// by the mapped key columns (or the remaining orderable mapped/output members when the entity
    /// has no key), so an unordered source still yields one pinned winner instead of a
    /// dialect-dependent row. The in-memory provider keeps the source enumeration order for ties.
    /// </summary>
    /// <typeparam name="TKey">The key type compared for the extremum; a tuple or anonymous key compares lexicographically component by component.</typeparam>
    /// <param name="keySelector">Selects the compared key from each row of the composed (already filtered) source.</param>
    /// <returns>A builder limited to the single extremal row.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">
    /// The builder already carries paging, a key component is not an orderable scalar, or no
    /// deterministic tie-break exists for the row type.
    /// </exception>
    public EntityBuilder<TEntity> MaxBy<TKey>(Expression<Func<TEntity, TKey>> keySelector)
        => WithExtremeBy(keySelector, isMax: true);

    /// <summary>
    /// Keeps only the row whose <paramref name="keySelector"/> value is smallest, as a single-row
    /// query (empty when the composed source has no rows). Keys compare with
    /// <see cref="Comparer{TKey}.Default"/> semantics, so a <see langword="null"/> key is the
    /// smallest value and wins over every non-<see langword="null"/> key. Ties resolve exactly as
    /// documented for <see cref="MaxBy{TKey}"/>.
    /// </summary>
    /// <typeparam name="TKey">The key type compared for the extremum; a tuple or anonymous key compares lexicographically component by component.</typeparam>
    /// <param name="keySelector">Selects the compared key from each row of the composed (already filtered) source.</param>
    /// <returns>A builder limited to the single extremal row.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">
    /// The builder already carries paging, a key component is not an orderable scalar, or no
    /// deterministic tie-break exists for the row type.
    /// </exception>
    public EntityBuilder<TEntity> MinBy<TKey>(Expression<Func<TEntity, TKey>> keySelector)
        => WithExtremeBy(keySelector, isMax: false);

    private EntityBuilder<TEntity> WithExtremeBy(LambdaExpression keySelector, bool isMax)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        if (!Paging.IsEmpty || Paging.HasWithTies)
            throw new NotSupportedException(
                "MaxBy/MinBy cannot be applied to a paged source: the extremum must be taken over the composed source rows, " +
                "so page the extremal result instead, or wrap the paged query as a derived source before applying MaxBy/MinBy.");

        var b = Clone();
        var keys = ExtremeBySupport.BuildExtremeSortKeys(keySelector, isMax);
        var sourceOrdering = ExtremeBySupport.RemoveSortKeysAlreadyPresent(b._sorting, keys);
        var fallback = ExtremeBySupport.BuildFallbackSortKeys<TEntity>(DataProvider is InMemoryDataContext);
        fallback = ExtremeBySupport.RemoveFallbackSortKeysAlreadyPresent(fallback, keys, sourceOrdering);
        // _sorting is shared with the parent/siblings after a clone; detach with a new list.
        b._sorting = [.. keys, .. sourceOrdering, .. fallback];
        b.Paging.Limit = 1;
        b._hasExplicitLimit = true;
        return b;
    }
}

/// <summary>
/// Shared construction of the extremum-by-key ordering: the pinned key ordering plus the
/// deterministic tie-break chain documented on <see cref="EntityBuilder{TEntity}.MaxBy{TKey}"/>.
/// </summary>
internal static class ExtremeBySupport
{
    /// <summary>Builds the extremal key ordering for a key selector (one key per scalar component).</summary>
    internal static List<Sorting> BuildExtremeSortKeys(LambdaExpression keySelector, bool isMax)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        if (keySelector.Parameters.Count != 1)
            throw new ArgumentException("The MaxBy/MinBy key selector must be a single-parameter lambda.", nameof(keySelector));

        var elements = new List<Expression>();
        CollectElements(StripObjectConvert(keySelector.Body), elements);
        if (elements.Count == 0)
            throw new NotSupportedException("MaxBy/MinBy requires a non-empty key selector.");

        var direction = isMax ? OrderDirection.Desc : OrderDirection.Asc;
        var keys = new List<Sorting>(elements.Count);
        foreach (var element in elements)
        {
            var type = element.Type;
            var underlying = Nullable.GetUnderlyingType(type) ?? type;
            if (underlying == typeof(byte[]) || !RawMapperFactory.IsScalarType(type))
                throw new NotSupportedException(
                    $"MaxBy/MinBy key component of type '{type.FullName}' is not an orderable scalar; " +
                    "use a comparable scalar key (numeric, string, boolean, DateTime, Guid, enum, ...) or a tuple/anonymous key of such components.");

            // Comparer<TKey>.Default treats null as the smallest value: pinned explicitly per
            // component so the placement never depends on the dialect default.
            var nulls = type.IsValueType && Nullable.GetUnderlyingType(type) is null
                ? NullsPosition.Default
                : isMax ? NullsPosition.Last : NullsPosition.First;
            Expression body = type.IsValueType ? Expression.Convert(element, typeof(object)) : element;
            var lambda = Expression.Lambda(body, keySelector.Parameters[0]);
            keys.Add(new Sorting(lambda, nulls, SortComparison.Default) { Direction = direction });
        }

        return keys;
    }

    /// <summary>
    /// Builds the final deterministic tie-break keys for row type <typeparamref name="T"/>: the
    /// mapped key columns ascending, or every remaining orderable mapped/output member ascending
    /// when the type has no key. A stable in-memory source order and scalar rows need no keys:
    /// ties there keep the first source row, and equal scalars are indistinguishable.
    /// </summary>
    internal static List<Sorting> BuildFallbackSortKeys<T>(bool stableSourceOrder)
    {
        if (stableSourceOrder || RawMapperFactory.IsScalarType(typeof(T)))
            return [];

        var members = new List<MemberInfo>();
        if (DataContextCache.Metadata.TryGetValue(typeof(T), out var metadata) && metadata.Properties.Count > 0)
        {
            foreach (var property in metadata.Properties)
            {
                if (property.IsKey && property.RangeColumns is null && IsOrderable(property.PropertyInfo.PropertyType))
                    members.Add(property.PropertyInfo);
            }

            if (members.Count == 0)
            {
                foreach (var property in metadata.Properties)
                {
                    if (property.RangeColumns is null && IsOrderable(property.PropertyInfo.PropertyType))
                        members.Add(property.PropertyInfo);
                }
            }
        }
        else
        {
            foreach (var property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.CanRead && property.GetIndexParameters().Length == 0 && IsOrderable(property.PropertyType))
                    members.Add(property);
            }

            foreach (var field in typeof(T).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (IsOrderable(field.FieldType))
                    members.Add(field);
            }
        }

        if (members.Count == 0)
            throw new NotSupportedException(
                $"MaxBy/MinBy over '{typeof(T).FullName}' cannot make ties deterministic: the source carries no explicit ordering and the row type exposes no orderable key or output member to break ties with. " +
                "Add an OrderBy before MaxBy/MinBy so the first tied row in that order wins.");

        var parameter = Expression.Parameter(typeof(T), "row");
        var keys = new List<Sorting>(members.Count);
        foreach (var member in members)
        {
            var access = Expression.MakeMemberAccess(parameter, member);
            Expression body = access.Type.IsValueType ? Expression.Convert(access, typeof(object)) : access;
            keys.Add(new Sorting(Expression.Lambda(body, parameter), NullsPosition.Default, SortComparison.Default)
            {
                Direction = OrderDirection.Asc,
            });
        }

        return keys;
    }

    /// <summary>
    /// Removes source-order keys already supplied by the extremum. Within an extremum tie the key
    /// has one value, so repeating it as a source-order key cannot change the winner and some
    /// dialects reject the repeated ORDER BY column.
    /// </summary>
    internal static IReadOnlyList<Sorting> RemoveSortKeysAlreadyPresent(
        IReadOnlyList<Sorting>? sourceOrdering,
        IReadOnlyList<Sorting> extremumKeys)
    {
        if (sourceOrdering is null || sourceOrdering.Count == 0)
            return Array.Empty<Sorting>();

        List<Sorting>? filtered = null;
        for (var i = 0; i < sourceOrdering.Count; i++)
        {
            var key = sourceOrdering[i];
            var member = GetDirectSortMember(key);
            if (member is null || !ContainsDirectMember(extremumKeys, member))
            {
                filtered?.Add(key);
                continue;
            }

            if (filtered is null)
            {
                filtered = new List<Sorting>(sourceOrdering.Count - 1);
                for (var previous = 0; previous < i; previous++)
                    filtered.Add(sourceOrdering[previous]);
            }
        }

        return filtered ?? sourceOrdering;
    }

    /// <summary>
    /// Removes a fallback member key already present in the extremum or source ordering. Repeating
    /// the same SQL Server ORDER BY column is rejected; the existing occurrence already supplies
    /// the same tie-break value.
    /// </summary>
    internal static List<Sorting> RemoveFallbackSortKeysAlreadyPresent(
        List<Sorting> fallback,
        IReadOnlyList<Sorting> extremumKeys,
        IReadOnlyList<Sorting>? sourceOrdering)
    {
        List<Sorting>? filtered = null;
        for (var i = 0; i < fallback.Count; i++)
        {
            var key = fallback[i];
            var member = GetDirectSortMember(key);
            if (member is null
                || (!ContainsDirectMember(extremumKeys, member)
                    && !ContainsDirectMember(sourceOrdering, member)))
            {
                filtered?.Add(key);
                continue;
            }

            if (filtered is null)
            {
                filtered = new List<Sorting>(fallback.Count - 1);
                for (var previous = 0; previous < i; previous++)
                    filtered.Add(fallback[previous]);
            }
        }

        return filtered ?? fallback;
    }

    private static bool ContainsDirectMember(IReadOnlyList<Sorting>? sortings, MemberInfo member)
    {
        if (sortings is null)
            return false;

        for (var i = 0; i < sortings.Count; i++)
        {
            if (GetDirectSortMember(sortings[i]) is { } existing && existing.Equals(member))
                return true;
        }

        return false;
    }

    private static MemberInfo? GetDirectSortMember(Sorting sorting)
    {
        var expression = sorting.SortExpression;
        if (expression is LambdaExpression lambda)
            expression = lambda.Body;

        while (expression is UnaryExpression
               { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } conversion)
            expression = conversion.Operand;

        return expression is MemberExpression { Expression: ParameterExpression } member
            ? member.Member
            : null;
    }

    private static bool IsOrderable(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        return underlying != typeof(byte[]) && RawMapperFactory.IsScalarType(type);
    }

    private static void CollectElements(Expression expression, List<Expression> elements)
    {
        expression = StripObjectConvert(expression);
        if (expression is NewExpression constructor && constructor.Arguments.Count > 0
            && (IsAnonymousType(constructor.Type) || IsTupleType(constructor.Type)))
        {
            foreach (var argument in constructor.Arguments)
                CollectElements(argument, elements);
            return;
        }

        if (expression is MethodCallExpression call && IsTupleCreate(call))
        {
            foreach (var argument in call.Arguments)
                CollectElements(argument, elements);
            return;
        }

        elements.Add(expression);
    }

    private static Expression StripObjectConvert(Expression expression)
    {
        while (expression is UnaryExpression convert
               && (convert.NodeType == ExpressionType.Convert || convert.NodeType == ExpressionType.ConvertChecked)
               && convert.Type == typeof(object))
        {
            expression = convert.Operand;
        }

        return expression;
    }

    private static bool IsAnonymousType(Type type)
        => type.IsClass && !type.IsAbstract && !type.IsNested && type.IsGenericType
           && Attribute.IsDefined(type, typeof(CompilerGeneratedAttribute), false)
           && type.Name.StartsWith("<>f__AnonymousType", StringComparison.Ordinal);

    private static bool IsTupleType(Type type)
    {
        if (!type.IsGenericType)
            return false;
        var fullName = type.GetGenericTypeDefinition().FullName;
        return fullName is not null
               && (fullName.StartsWith("System.ValueTuple`", StringComparison.Ordinal)
                   || fullName.StartsWith("System.Tuple`", StringComparison.Ordinal));
    }

    private static bool IsTupleCreate(MethodCallExpression call)
    {
        if (call.Method.Name != "Create" || call.Object is not null)
            return false;
        var declaring = call.Method.DeclaringType;
        return declaring == typeof(ValueTuple) || declaring == typeof(Tuple);
    }
}
