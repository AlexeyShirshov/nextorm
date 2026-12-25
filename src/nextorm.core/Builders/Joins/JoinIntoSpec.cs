using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

/// <summary>
/// Stable identity of one <c>JoinInto</c> declaration, folded into the join's plan key so two
/// declarations that render the same SQL but target different keys/collections do not share a cached
/// plan. The predicate itself is compared separately through the join condition.
/// </summary>
internal sealed class JoinIntoIdentity : IEquatable<JoinIntoIdentity>
{
    /// <summary>The parent entity type.</summary>
    public required Type ParentType { get; init; }

    /// <summary>The joined child entity type.</summary>
    public required Type ChildType { get; init; }

    /// <summary>The join kind.</summary>
    public required JoinType JoinType { get; init; }

    /// <summary>The qualified name of the parent collection member, or <see langword="null"/> when the selector is not a property access.</summary>
    public string? CollectionMember { get; init; }

    /// <summary>The foreign-key and principal-key member names that tie the two sides together.</summary>
    public required string[] KeyMembers { get; init; }

    /// <summary>
    /// The junction type of a many-to-many declaration, or <see langword="null"/> for a non-many-to-many
    /// declaration. Two many-to-many declarations that target the same child and
    /// collection but use different junctions render different SQL and must not share a plan.
    /// </summary>
    public Type? JunctionType { get; init; }

    /// <summary>
    /// The junction mapping folded into the plan identity: the junction type followed by its four key
    /// list member names (parent key, child key, junction parent foreign key, junction child foreign
    /// key), in that order. Empty for a non-many-to-many declaration.
    /// </summary>
    public string[] JunctionKeyMembers { get; init; } = [];

    /// <summary>
    /// The occurrence scope of a many-to-many declaration: the junction foreign-key member names the
    /// <c>row_number()</c> partitions by, or <see langword="null"/> for a non-many-to-many declaration.
    /// It distinguishes the multiplicity token's scope in the plan key.
    /// </summary>
    public string? OccurrenceScope { get; init; }

    /// <inheritdoc/>
    public bool Equals(JoinIntoIdentity? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        if (ParentType != other.ParentType || ChildType != other.ChildType || JoinType != other.JoinType) return false;
        if (!string.Equals(CollectionMember, other.CollectionMember, StringComparison.Ordinal)) return false;
        if (JunctionType != other.JunctionType) return false;
        if (!string.Equals(OccurrenceScope, other.OccurrenceScope, StringComparison.Ordinal)) return false;
        if (!StringSequenceEquals(JunctionKeyMembers, other.JunctionKeyMembers)) return false;
        if (KeyMembers.Length != other.KeyMembers.Length) return false;

        for (var i = 0; i < KeyMembers.Length; i++)
        {
            if (!string.Equals(KeyMembers[i], other.KeyMembers[i], StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    private static bool StringSequenceEquals(string[] x, string[] y)
    {
        if (x.Length != y.Length) return false;

        for (var i = 0; i < x.Length; i++)
        {
            if (!string.Equals(x[i], y[i], StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as JoinIntoIdentity);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        unchecked
        {
            var hash = new XxHash32();
            hash.Add(ParentType);
            hash.Add(ChildType);
            hash.Add((int)JoinType);
            if (CollectionMember is not null)
                hash.Add(CollectionMember);

            if (JunctionType is not null)
                hash.Add(JunctionType);

            if (OccurrenceScope is not null)
                hash.Add(OccurrenceScope, StringComparer.Ordinal);

            foreach (var key in JunctionKeyMembers)
                hash.Add(key, StringComparer.Ordinal);

            foreach (var key in KeyMembers)
                hash.Add(key);

            return hash.ToHashCode();
        }
    }
}

/// <summary>
/// A single <c>JoinInto</c> declaration stored on an <see cref="EntityBuilder{TEntity}"/>: the child
/// source, the join predicate, the parent-side collection member, the join kind and the key metadata
/// used by the list terminal to group the denormalized rows and assign the child collection.
/// </summary>
/// <typeparam name="TEntity">The parent entity type the builder projects.</typeparam>
internal interface IJoinIntoSpec<TEntity>
{
    /// <summary>The join kind; only <see cref="JoinType.Inner"/> and <see cref="JoinType.Left"/> are stored.</summary>
    JoinType JoinType { get; }

    /// <summary>The parent-side collection property selected by the <c>collection</c> argument, or <c>null</c> when it is not a property access.</summary>
    PropertyInfo? CollectionProperty { get; }

    /// <summary>The <c>ON</c> predicate over the parent and child entities.</summary>
    LambdaExpression Predicate { get; }

    /// <summary>The joined child entity type.</summary>
    Type ChildEntityType { get; }

    /// <summary>
    /// The projection item types this declaration contributes, in order. A one-to-many or one-to-one
    /// declaration contributes the single child type; a many-to-many declaration contributes the link
    /// item followed by the child item. The last entry is the child the stitcher assigns.
    /// </summary>
    IReadOnlyList<Type> ItemTypes => [ChildEntityType];

    /// <summary>
    /// Whether this declaration contributes a child <b>collection</b> (one-to-many or many-to-many) as
    /// opposed to a single reference (one-to-one). Used to count the collection navigations whose joins
    /// multiply the parent rows for the <c>JoinInto.MultipleCollections</c> diagnostic. Defaults to
    /// <see langword="true"/>; the one-to-one reference spec overrides it to <see langword="false"/>.
    /// </summary>
    bool IsCollection => true;

    /// <summary>
    /// Whether this declaration is a many-to-many declaration contributing a link item before the child.
    /// Scalar and composite junctions are supported standalone and through single-query
    /// (<c>EagerLoadMode.SingleQuery</c>) loading. Defaults to <see langword="false"/>.
    /// </summary>
    bool IsManyToMany => false;

    /// <summary>The declaration identity used by the plan cache.</summary>
    JoinIntoIdentity Identity { get; }

    /// <summary>
    /// The child side's selective global-query-filter scope. Carried onto the synthesized join so the
    /// child's own filter decision (all, by type, by key or a combination) is independent of the parent's
    /// <c>IgnoreFilters()</c>.
    /// </summary>
    QueryFilterScope ChildFilterScope { get; }

    /// <summary>Reads the parent key used to deduplicate the denormalized parents.</summary>
    /// <param name="parent">The parent row.</param>
    /// <returns>The key value.</returns>
    object? GetParentKey(TEntity parent);

    /// <summary>
    /// Groups the child values of this declaration from the denormalized rows and assigns them to the
    /// matching parents, reusing the eager-load grouping/assignment semantics of <c>LoadWith</c>.
    /// </summary>
    /// <param name="parents">The deduplicated parents in first-occurrence order.</param>
    /// <param name="rows">The denormalized parent/child pairs in result order.</param>
    void AssignChildren(IReadOnlyList<TEntity> parents, IReadOnlyList<(TEntity Parent, object? Child)> rows);
}

/// <summary>
/// <see cref="IJoinIntoSpec{TEntity}"/> whose parent/child keys come from an explicitly declared
/// relationship (the overloads without key selectors). The foreign key is on the child side and the
/// principal key on the parent side.
/// </summary>
/// <typeparam name="TEntity">The parent entity type the builder projects.</typeparam>
/// <typeparam name="TChild">The child entity type.</typeparam>
internal sealed class JoinIntoSpec<TEntity, TChild> : IJoinIntoSpec<TEntity>
{
    private readonly Expression<Func<TEntity, TChild, bool>> _predicate;
    private readonly Func<TEntity, object?> _parentKey;
    private readonly Func<TChild, object?>? _childIdentity;
    private readonly EagerLoadSpec<TEntity, TChild, object> _eager;

    /// <summary>Initializes the specification from a declared relationship.</summary>
    /// <param name="child">The child source.</param>
    /// <param name="predicate">The join predicate.</param>
    /// <param name="collection">The parent-side collection selector.</param>
    /// <param name="relationship">The declared relationship that supplies the parent/child keys.</param>
    /// <param name="joinType">The join kind.</param>
    public JoinIntoSpec(
        EntityBuilder<TChild> child,
        Expression<Func<TEntity, TChild, bool>> predicate,
        Expression<Func<TEntity, ICollection<TChild>>> collection,
        IRelationshipMetadata relationship,
        JoinType joinType)
    {
        Child = child;
        _predicate = predicate;
        CollectionProperty = JoinIntoSpecHelpers.TryResolveCollectionProperty(collection);
        Relationship = relationship;
        JoinType = joinType;

        // Structural validation of the declared relationship happens here, on the demand path that will
        // render SQL, for every producer (fluent/attribute) and for a hand-written IRelationshipMetadata
        // alike: the concrete RelationshipMetadata validates its lazy keys on first read, but a custom
        // instance has no such guard. Nothing is cached before this call returns, so a rejected mapping
        // can never reach SQL or a successful plan-cache insert, and repeating the attempt rethrows.
        RelationshipResolver.ValidateRelationship(relationship);

        var principalKey = relationship.PrincipalKey.Select(static p => p.PropertyInfo).ToArray();
        var foreignKey = relationship.ForeignKey.Select(static p => p.PropertyInfo).ToArray();

        var parentKeyExpression = JoinIntoSpecHelpers.BuildKeySelector<TEntity>(principalKey);
        var childKeyExpression = JoinIntoSpecHelpers.BuildKeySelector<TChild>(foreignKey);

        _parentKey = InMemoryIrInterpreter.CreateFuncOrFallback<TEntity, object>(parentKeyExpression, "joininto-key");
        _childIdentity = JoinIntoSpecHelpers.BuildIdentitySelector<TChild>();
        _eager = new EagerLoadSpec<TEntity, TChild, object>(
            collection,
            static _ => throw new NotSupportedException("JoinInto does not run the split eager-load query."),
            parentKeyExpression,
            childKeyExpression);

        Identity = new JoinIntoIdentity
        {
            ParentType = typeof(TEntity),
            ChildType = typeof(TChild),
            JoinType = joinType,
            CollectionMember = CollectionProperty is { } property ? $"{property.DeclaringType?.FullName}.{property.Name}" : null,
            KeyMembers =
            [
                .. relationship.ForeignKey.Select(p => p.PropertyInfo.Name),
                .. relationship.PrincipalKey.Select(p => p.PropertyInfo.Name),
            ],
            // A declared many-to-many relationship carries its junction mapping; folding it (and the
            // occurrence partition scope) into the identity keeps two otherwise identical declarations
            // over different junctions from sharing a cached plan.
            JunctionType = relationship.Junction?.JunctionType,
            JunctionKeyMembers = relationship.Junction is { } junction
                ? [
                    junction.JunctionType.FullName ?? junction.JunctionType.Name,
                    .. junction.ParentKey.Select(static p => p.PropertyInfo.Name),
                    .. junction.ChildKey.Select(static p => p.PropertyInfo.Name),
                    .. junction.JunctionParentForeignKey.Select(static p => p.PropertyInfo.Name),
                    .. junction.JunctionChildForeignKey.Select(static p => p.PropertyInfo.Name),
                ]
                : [],
            OccurrenceScope = relationship.Junction is { JunctionParentForeignKey.Count: > 0, JunctionChildForeignKey.Count: > 0 } occurrence
                ? $"{occurrence.JunctionParentForeignKey[0].PropertyInfo.Name},{occurrence.JunctionChildForeignKey[0].PropertyInfo.Name}"
                : null,
        };
    }

    /// <summary>The child source, typed for the list terminal that builds the pair command.</summary>
    public EntityBuilder<TChild> Child { get; }

    /// <summary>The relationship supplying the parent/child key properties.</summary>
    public IRelationshipMetadata Relationship { get; }

    /// <inheritdoc/>
    public PropertyInfo? CollectionProperty { get; }

    /// <inheritdoc/>
    public JoinType JoinType { get; }

    /// <inheritdoc/>
    public LambdaExpression Predicate => _predicate;

    /// <inheritdoc/>
    public Type ChildEntityType => typeof(TChild);

    /// <inheritdoc/>
    public JoinIntoIdentity Identity { get; }

    /// <inheritdoc/>
    public QueryFilterScope ChildFilterScope => Child.FilterScope;

    /// <inheritdoc/>
    public object? GetParentKey(TEntity parent) => _parentKey(parent);

    /// <inheritdoc/>
    public void AssignChildren(IReadOnlyList<TEntity> parents, IReadOnlyList<(TEntity Parent, object? Child)> rows)
    {
        var grouped = new Dictionary<object, List<TChild>>();
        var seen = new HashSet<(object? ParentKey, object? ChildIdentity)>();

        foreach (var (parent, childValue) in rows)
        {
            if (childValue is not TChild child)
                continue;

            // Deduplicate within each parent (identified by the same key the eager assignment groups
            // by), so a child identity shared by two parents is kept for both, while a cartesian repeat
            // of one parent's child collapses. The identity is the child's key, or its reference when it
            // has none.
            var identity = _childIdentity is not null ? _childIdentity(child) : child;
            if (!seen.Add((_parentKey(parent), identity)))
                continue;

            _eager.AddChildren(grouped, [child]);
        }

        _eager.Assign(parents, grouped);
    }
}

/// <summary>
/// <see cref="IJoinIntoSpec{TEntity}"/> whose parent/child keys are the explicit selectors of the fallback
/// overload, for an entity pair without declared relationship metadata.
/// </summary>
/// <typeparam name="TEntity">The parent entity type the builder projects.</typeparam>
/// <typeparam name="TChild">The child entity type.</typeparam>
/// <typeparam name="TKey">The non-nullable key type shared by the two selectors.</typeparam>
internal sealed class JoinIntoSpec<TEntity, TChild, TKey> : IJoinIntoSpec<TEntity>
    where TKey : notnull
{
    private readonly Expression<Func<TEntity, TChild, bool>> _predicate;
    private readonly Func<TEntity, object?> _parentKey;
    private readonly Func<TChild, object?>? _childIdentity;
    private readonly EagerLoadSpec<TEntity, TChild, TKey> _eager;

    /// <summary>Initializes the specification from explicit key selectors.</summary>
    /// <param name="child">The child source.</param>
    /// <param name="predicate">The join predicate.</param>
    /// <param name="collection">The parent-side collection selector.</param>
    /// <param name="parentKey">Selects the parent key.</param>
    /// <param name="childKey">Selects the child key.</param>
    /// <param name="joinType">The join kind.</param>
    public JoinIntoSpec(
        EntityBuilder<TChild> child,
        Expression<Func<TEntity, TChild, bool>> predicate,
        Expression<Func<TEntity, ICollection<TChild>>> collection,
        Expression<Func<TEntity, TKey>> parentKey,
        Expression<Func<TChild, TKey>> childKey,
        JoinType joinType)
    {
        Child = child;
        _predicate = predicate;
        CollectionProperty = JoinIntoSpecHelpers.TryResolveCollectionProperty(collection);
        ParentKey = parentKey;
        ChildKey = childKey;
        JoinType = joinType;

        Func<TEntity, TKey> compiledParentKey = InMemoryIrInterpreter.CreateFuncOrFallback<TEntity, TKey>(parentKey, "joininto-key");
        _parentKey = parent => compiledParentKey(parent);
        _childIdentity = JoinIntoSpecHelpers.BuildIdentitySelector<TChild>();
        _eager = new EagerLoadSpec<TEntity, TChild, TKey>(
            collection,
            static _ => throw new NotSupportedException("JoinInto does not run the split eager-load query."),
            parentKey,
            childKey);

        Identity = new JoinIntoIdentity
        {
            ParentType = typeof(TEntity),
            ChildType = typeof(TChild),
            JoinType = joinType,
            CollectionMember = CollectionProperty is { } property ? $"{property.DeclaringType?.FullName}.{property.Name}" : null,
            KeyMembers =
            [
                JoinIntoSpecHelpers.RequireMemberName(childKey),
                JoinIntoSpecHelpers.RequireMemberName(parentKey),
            ],
        };
    }

    /// <summary>The child source, typed for the list terminal that builds the pair command.</summary>
    public EntityBuilder<TChild> Child { get; }

    /// <summary>Selects the parent key used to group the rows.</summary>
    public Expression<Func<TEntity, TKey>> ParentKey { get; }

    /// <summary>Selects the child key used to group the rows.</summary>
    public Expression<Func<TChild, TKey>> ChildKey { get; }

    /// <inheritdoc/>
    public PropertyInfo? CollectionProperty { get; }

    /// <inheritdoc/>
    public JoinType JoinType { get; }

    /// <inheritdoc/>
    public LambdaExpression Predicate => _predicate;

    /// <inheritdoc/>
    public Type ChildEntityType => typeof(TChild);

    /// <inheritdoc/>
    public JoinIntoIdentity Identity { get; }

    /// <inheritdoc/>
    public QueryFilterScope ChildFilterScope => Child.FilterScope;

    /// <inheritdoc/>
    public object? GetParentKey(TEntity parent) => _parentKey(parent);

    /// <inheritdoc/>
    public void AssignChildren(IReadOnlyList<TEntity> parents, IReadOnlyList<(TEntity Parent, object? Child)> rows)
    {
        var grouped = new Dictionary<TKey, List<TChild>>();
        var seen = new HashSet<(object? ParentKey, object? ChildIdentity)>();

        foreach (var (parent, childValue) in rows)
        {
            if (childValue is not TChild child)
                continue;

            // Deduplicate within each parent (identified by the same key the eager assignment groups
            // by), so a child identity shared by two parents is kept for both, while a cartesian repeat
            // of one parent's child collapses. The identity is the child's key, or its reference when it
            // has none.
            var identity = _childIdentity is not null ? _childIdentity(child) : child;
            if (!seen.Add((_parentKey(parent), identity)))
                continue;

            _eager.AddChildren(grouped, [child]);
        }

        _eager.Assign(parents, grouped);
    }
}

/// <summary>
/// <see cref="IJoinIntoSpec{TEntity}"/> for a one-to-one navigation: the parent holds a single reference
/// (<c>TEntity.Profile</c>) and the join is an <c>INNER</c>/<c>LEFT</c> join whose child side carries the
/// foreign key. Stitching assigns at most one child per parent and rejects a parent that matches more
/// than one distinct child.
/// </summary>
/// <typeparam name="TEntity">The parent entity type the builder projects.</typeparam>
/// <typeparam name="TChild">The child entity type.</typeparam>
internal sealed class JoinIntoReferenceSpec<TEntity, TChild> : IJoinIntoSpec<TEntity>
    where TChild : class
{
    private readonly Expression<Func<TEntity, TChild, bool>> _predicate;
    private readonly Func<TEntity, object?> _parentKey;
    private readonly Func<TChild, object?>? _childIdentity;

    /// <summary>Initializes the specification from a declared one-to-one relationship.</summary>
    /// <param name="child">The child source.</param>
    /// <param name="predicate">The join predicate.</param>
    /// <param name="navigation">The parent-side reference navigation the joined child fills.</param>
    /// <param name="relationship">The declared one-to-one relationship that supplies the parent/child keys.</param>
    /// <param name="joinType">The join kind.</param>
    public JoinIntoReferenceSpec(
        EntityBuilder<TChild> child,
        Expression<Func<TEntity, TChild, bool>> predicate,
        Expression<Func<TEntity, TChild?>> navigation,
        IRelationshipMetadata relationship,
        JoinType joinType)
    {
        Child = child;
        _predicate = predicate;
        NavigationProperty = JoinIntoSpecHelpers.TryResolveNavigationProperty(navigation)
            ?? throw new NotSupportedException(
                "JoinInto requires the navigation selector to be a property access so the declared relationship can be resolved.");
        Relationship = relationship;
        JoinType = joinType;

        // Same demand-time structural validation as the collection spec: a hand-written
        // IRelationshipMetadata is checked before either key list is read, hence before SQL and before a
        // plan-cache insert.
        RelationshipResolver.ValidateRelationship(relationship);

        var principalKey = relationship.PrincipalKey.Select(static p => p.PropertyInfo).ToArray();

        var principalKeySelector = JoinIntoSpecHelpers.BuildKeySelector<TEntity>(principalKey);
        _parentKey = InMemoryIrInterpreter.CreateFuncOrFallback<TEntity, object>(principalKeySelector, "joininto-key");
        _childIdentity = JoinIntoSpecHelpers.BuildIdentitySelector<TChild>();

        Identity = new JoinIntoIdentity
        {
            ParentType = typeof(TEntity),
            ChildType = typeof(TChild),
            JoinType = joinType,
            CollectionMember = $"{NavigationProperty.DeclaringType?.FullName}.{NavigationProperty.Name}",
            KeyMembers =
            [
                .. relationship.ForeignKey.Select(p => p.PropertyInfo.Name),
                .. relationship.PrincipalKey.Select(p => p.PropertyInfo.Name),
            ],
        };
    }

    /// <summary>The child source, typed for the list terminal that builds the pair command.</summary>
    public EntityBuilder<TChild> Child { get; }

    /// <summary>The relationship supplying the parent/child key properties.</summary>
    public IRelationshipMetadata Relationship { get; }

    /// <summary>The parent-side reference navigation the child is assigned to.</summary>
    public PropertyInfo NavigationProperty { get; }

    /// <inheritdoc/>
    public PropertyInfo? CollectionProperty => NavigationProperty;

    /// <inheritdoc/>
    public JoinType JoinType { get; }

    /// <inheritdoc/>
    public LambdaExpression Predicate => _predicate;

    /// <inheritdoc/>
    public Type ChildEntityType => typeof(TChild);

    /// <summary>A one-to-one reference navigation is not a collection, so it never raises the multi-collection diagnostic.</summary>
    public bool IsCollection => false;

    /// <inheritdoc/>
    public JoinIntoIdentity Identity { get; }

    /// <inheritdoc/>
    public QueryFilterScope ChildFilterScope => Child.FilterScope;

    /// <inheritdoc/>
    public object? GetParentKey(TEntity parent) => _parentKey(parent);

    /// <inheritdoc/>
    public void AssignChildren(IReadOnlyList<TEntity> parents, IReadOnlyList<(TEntity Parent, object? Child)> rows)
    {
        // The denormalized rows may repeat one child because a neighbouring join multiplies the rows
        // (a cartesian product). A keyed child lets the stitcher tell a repeat from a genuinely
        // different child; a keyless child has no stable identity, so a repeat is tolerated rather than
        // reported as a false "more than one child" error.
        var identities = new Dictionary<object, object?>(ReferenceEqualityComparer.Instance);

        foreach (var (parent, childValue) in rows)
        {
            if (childValue is not TChild child)
                continue;

            var identity = _childIdentity?.Invoke(child);
            if (identities.TryGetValue(parent!, out var existing))
            {
                if (identity is not null && !Equals(existing, identity))
                    throw new InvalidOperationException(
                        $"The one-to-one navigation '{typeof(TEntity).Name}.{NavigationProperty.Name}' matched more than one distinct " +
                        $"'{typeof(TChild).Name}' for a single parent; a one-to-one navigation requires at most one child per parent.");

                continue;
            }

            identities[parent!] = identity;
            NavigationProperty.SetValue(parent, child);
        }
    }
}

/// <summary>
/// Expression and reflection helpers shared by the <c>JoinInto</c> specs and the builder validation.
/// </summary>
internal static class JoinIntoSpecHelpers
{
    /// <summary>
    /// Resolves the property selected by a collection selector, unwrapping a boxing/conversion node; a
    /// field or computed expression yields <c>null</c>.
    /// </summary>
    internal static PropertyInfo? TryResolveCollectionProperty<TEntity, TChild>(
        Expression<Func<TEntity, ICollection<TChild>>> collection)
        => StripConvert(collection.Body) is MemberExpression { Member: PropertyInfo property } ? property : null;

    /// <summary>
    /// Resolves the reference navigation selected by a one-to-one selector, unwrapping a conversion
    /// node; a field or computed expression yields <c>null</c>.
    /// </summary>
    internal static PropertyInfo? TryResolveNavigationProperty<TEntity, TChild>(
        Expression<Func<TEntity, TChild?>> navigation)
        where TChild : class
        => StripConvert(navigation.Body) is MemberExpression { Member: PropertyInfo property } ? property : null;

    /// <summary>
    /// Builds the key-equality predicate <c>parentKey == childKey</c> for the single-query join. The
    /// split path compares keys with the default equality comparer (<c>Contains</c>), which works for
    /// any type; the joined predicate needs a translatable <c>Equal</c> node, so a key type without an
    /// equality operator (for example a struct with no <c>==</c> overload, or a reference type whose
    /// <c>==</c> would degrade to reference equality) is reported instead of silently producing a wrong
    /// or crashing query.
    /// </summary>
    /// <param name="parentKey">The re-rooted parent key expression.</param>
    /// <param name="childKey">The re-rooted child key expression.</param>
    /// <param name="keyType">The key type selected by both sides.</param>
    /// <param name="modeName">The mode name to mention in the rejection.</param>
    /// <returns>The equality predicate.</returns>
    /// <exception cref="NotSupportedException">The key type does not support value equality.</exception>
    internal static Expression BuildKeyEquality(Expression parentKey, Expression childKey, Type keyType, string modeName)
    {
        // A nullable foreign-key component compared with its non-nullable principal (or the reverse)
        // has no common equality operator: Expression.Equal(int?, int) throws. Lift the narrower side
        // to Nullable<T> so the lifted operator applies. This is still a plain equality — a NULL
        // component yields NULL and therefore no match, never a null-safe "null == null" — and the
        // conversion is transparent to SQL rendering (no cast is emitted for a same-underlying-type
        // nullable lift).
        var nullableType = NullableLiftTarget(parentKey.Type, childKey.Type);
        if (nullableType is not null)
        {
            if (parentKey.Type != nullableType)
                parentKey = Expression.Convert(parentKey, nullableType);

            if (childKey.Type != nullableType)
                childKey = Expression.Convert(childKey, nullableType);
        }

        Expression equality;
        try
        {
            equality = Expression.Equal(parentKey, childKey);
        }
        catch (InvalidOperationException ex)
        {
            throw new NotSupportedException(
                $"{modeName} cannot compare the key type '{keyType.Name}' because it does not define an " +
                $"equality operator, so no join predicate can be built. Use split-query loading (omit {modeName}), " +
                "which compares keys with the default equality comparer.", ex);
        }

        // For a reference type without a user-defined equality operator Expression.Equal produces
        // reference equality, which would compare child/parent instances instead of key values and match
        // nothing over a join; reject it rather than silently emitting the wrong predicate.
        if (equality is BinaryExpression { Method: null } && !keyType.IsValueType)
            throw new NotSupportedException(
                $"{modeName} cannot compare the reference key type '{keyType.Name}' by value because it does " +
                $"not define an equality operator, so the join predicate would compare references. Use split-query " +
                $"loading (omit {modeName}), which compares keys with the default equality comparer.");

        return equality;
    }

    /// <summary>
    /// Resolves the <see cref="Nullable{T}"/> type both sides must be lifted to when one side is
    /// nullable and the other is its non-nullable underlying type, or <see langword="null"/> when the
    /// two types already match (or cannot be reconciled by a nullable lift).
    /// </summary>
    private static Type? NullableLiftTarget(Type left, Type right)
    {
        if (left == right)
            return null;

        var leftUnderlying = Nullable.GetUnderlyingType(left);
        var rightUnderlying = Nullable.GetUnderlyingType(right);

        if (leftUnderlying is not null && leftUnderlying == right)
            return left;

        if (rightUnderlying is not null && rightUnderlying == left)
            return right;

        return null;
    }

    /// <summary>
    /// Resolves the property type selected by a key selector, unwrapping any conversion node, so the
    /// explicit-key overload can reject a mismatch; a non-member key expression yields <c>null</c>.
    /// </summary>
    internal static Type? TryResolveKeyType(LambdaExpression key)
        => StripConvert(key.Body) is MemberExpression member ? Unwrap(member.Type) : null;

    /// <summary>Resolves the member name selected by a key selector, or <c>null</c> when it is not a member access.</summary>
    internal static string? TryResolveMemberName(LambdaExpression key)
        => StripConvert(key.Body) is MemberExpression member ? member.Member.Name : null;

    /// <summary>
    /// Resolves the member name selected by a key selector, rejecting a computed selector: the name is
    /// part of the <c>JoinInto</c> plan identity, and a non-member expression has no unambiguous stable
    /// representation (two different computed keys would otherwise share a cached plan).
    /// </summary>
    internal static string RequireMemberName(LambdaExpression key)
        => TryResolveMemberName(key) ?? throw new NotSupportedException(
            "JoinInto explicit key selectors must be simple property or field accesses; " +
            "a computed key cannot be part of the plan identity.");

    /// <summary>
    /// Builds a boxing key selector <c>x =&gt; (object)x.Member</c> for a mapped property, used to reuse
    /// the eager-load grouping over a runtime-known key type.
    /// </summary>
    internal static Expression<Func<T, object>> BuildKeySelector<T>(PropertyInfo property)
    {
        var parameter = Expression.Parameter(typeof(T), "x");
        return Expression.Lambda<Func<T, object>>(
            Expression.Convert(Expression.Property(parameter, property), typeof(object)),
            parameter);
    }

    /// <summary>
    /// Builds a boxing key selector over an ordered list of mapped properties: a single property selects
    /// its boxed value, a composite selects a structurally-equal <see cref="JoinIntoKey"/>. Used by the
    /// declared-relationship specs so a composite principal/foreign key groups and matches on <b>every</b>
    /// component rather than only the first.
    /// </summary>
    /// <typeparam name="T">The entity type the key is read from.</typeparam>
    /// <param name="properties">The key members, in component order.</param>
    /// <returns>A selector producing the boxed key value.</returns>
    internal static Expression<Func<T, object>> BuildKeySelector<T>(IReadOnlyList<PropertyInfo> properties)
    {
        if (properties.Count == 0)
            throw new ArgumentException("A key selector needs at least one property.", nameof(properties));

        var parameter = Expression.Parameter(typeof(T), "x");
        Expression body;
        if (properties.Count == 1)
        {
            body = Expression.Convert(Expression.Property(parameter, properties[0]), typeof(object));
        }
        else
        {
            body = BuildCompositeKeyBody(parameter, properties);
        }

        return Expression.Lambda<Func<T, object>>(body, parameter);
    }

    /// <summary>
    /// Builds a boxing getter over a runtime item for an ordered list of mapped properties: a single
    /// property reads its boxed value, a composite reads a structurally-equal <see cref="JoinIntoKey"/>.
    /// Used to read a junction's composite foreign key uniformly from the path-dependent link item.
    /// </summary>
    /// <param name="properties">The member list, in component order.</param>
    /// <returns>A getter producing the boxed key value from an item.</returns>
    internal static Func<object, object?> BuildKeyGetter(IReadOnlyList<PropertyInfo> properties)
    {
        if (properties.Count == 0)
            throw new ArgumentException("A key getter needs at least one property.", nameof(properties));

        var declaringType = properties[0].DeclaringType
            ?? throw new InvalidOperationException($"The key member '{properties[0].Name}' has no declaring type.");
        var parameter = Expression.Parameter(typeof(object), "item");
        var typed = Expression.Convert(parameter, declaringType);
        Expression body;
        if (properties.Count == 1)
        {
            body = Expression.Convert(Expression.Property(typed, properties[0]), typeof(object));
        }
        else
        {
            body = BuildCompositeKeyBody(typed, properties);
        }

        var lambda = Expression.Lambda<Func<object, object?>>(body, parameter);
        if (InMemoryIrInterpreter.TryCreateFunc<object, object?>(lambda, out var interpreted))
            return interpreted;
        InMemoryIrFallbackCounters.Increment("joininto-key");
        return lambda.Compile();
    }

    /// <summary>
    /// Builds a selector over the mapped key of <typeparamref name="T"/>, used to deduplicate the child
    /// rows a cartesian (multi-collection) join repeats. A single-column key selects the boxed value; a
    /// composite key selects a structurally-equal <see cref="JoinIntoKey"/>. Returns <c>null</c> when the
    /// type declares no key property, in which case the caller falls back to reference identity. The
    /// compiled selector is cached per type; a <see langword="null"/> result is not cached so a type can
    /// be re-probed after its metadata is registered.
    /// </summary>
    internal static Func<T, object?>? BuildIdentitySelector<T>()
    {
        if (IdentitySelectorCache.TryGetValue(typeof(T), out var cached))
            return (Func<T, object?>?)cached;

        var selector = BuildIdentitySelectorCore<T>();
        if (selector is not null)
            IdentitySelectorCache[typeof(T)] = selector;

        return selector;
    }

    private static readonly ConcurrentDictionary<Type, Delegate> IdentitySelectorCache = new();

    /// <summary>
    /// Clears the process-wide cache of compiled identity selectors so the next
    /// <see cref="BuildIdentitySelector{T}"/> re-derives its key choice from the current entity metadata.
    /// Invoked by <see cref="DataContextCache.Clear()"/>: a cached selector outlives the metadata it was
    /// compiled from otherwise, and after a metadata replacement it would still return the old key.
    /// </summary>
    internal static void ClearIdentitySelectorCache() => IdentitySelectorCache.Clear();

    private static Func<T, object?>? BuildIdentitySelectorCore<T>()
    {
        if (!DataContextCache.Metadata.TryGetValue(typeof(T), out var metadata))
            return null;

        var keys = new List<PropertyInfo>();
        foreach (var property in metadata.Properties)
        {
            if (property.IsKey)
                keys.Add(property.PropertyInfo);
        }

        if (keys.Count == 0)
            return null;

        var parameter = Expression.Parameter(typeof(T), "x");
        Expression body;
        if (keys.Count == 1)
        {
            body = Expression.Convert(Expression.Property(parameter, keys[0]), typeof(object));
        }
        else
        {
            body = BuildCompositeKeyBody(parameter, keys);
        }

        var lambda = Expression.Lambda<Func<T, object?>>(body, parameter);
        if (InMemoryIrInterpreter.TryCreateFunc<T, object?>(lambda, out var interpreted))
            return interpreted;
        InMemoryIrFallbackCounters.Increment("joininto-identity");
        return lambda.Compile();
    }

    /// <summary>
    /// Builds the boxed composite <see cref="JoinIntoKey"/> expression over
    /// <paramref name="properties"/> read from <paramref name="instance"/>. Keys of two to eight components use
    /// the allocation-free inline <see cref="JoinIntoKey"/> constructors (no array/list creation); a wider
    /// key falls back to a list initializer with the <c>JoinIntoKey(IReadOnlyList&lt;object?&gt;)</c>
    /// constructor. Neither shape uses <c>Expression.NewArrayInit</c>, whose runtime array creation is
    /// annotated as requiring dynamic code.
    /// </summary>
    /// <param name="instance">The expression that yields the entity the key is read from.</param>
    /// <param name="properties">The key members, in component order.</param>
    /// <returns>The boxed composite key expression.</returns>
    private static Expression BuildCompositeKeyBody(Expression instance, IReadOnlyList<PropertyInfo> properties)
    {
        if (properties.Count is >= 2 and <= 8)
        {
            var components = new Expression[properties.Count];
            for (var i = 0; i < properties.Count; i++)
                components[i] = Expression.Convert(Expression.Property(instance, properties[i]), typeof(object));

            switch (properties.Count)
            {
                case 2:
                    return Expression.Convert(
                        Expression.New(typeof(JoinIntoKey).GetConstructor([typeof(object), typeof(object)])!, components[0], components[1]),
                        typeof(object));
                case 3:
                    return Expression.Convert(
                        Expression.New(typeof(JoinIntoKey).GetConstructor([typeof(object), typeof(object), typeof(object)])!, components[0], components[1], components[2]),
                        typeof(object));
                case 4:
                    return Expression.Convert(
                        Expression.New(typeof(JoinIntoKey).GetConstructor([typeof(object), typeof(object), typeof(object), typeof(object)])!, components[0], components[1], components[2], components[3]),
                        typeof(object));
                default:
                {
                    var parameterTypes = new Type[properties.Count];
                    Array.Fill(parameterTypes, typeof(object));
                    var factory = typeof(JoinIntoSpecHelpers).GetMethod(
                        nameof(CreateWideJoinIntoKey), BindingFlags.NonPublic | BindingFlags.Static, null, parameterTypes, null)!;
                    return Expression.Convert(Expression.Call(factory, components), typeof(object));
                }
            }
        }

        var listType = typeof(List<object?>);
        var addMethod = listType.GetMethod(nameof(List<object?>.Add))!;
        var elements = new ElementInit[properties.Count];
        for (var i = 0; i < properties.Count; i++)
        {
            elements[i] = Expression.ElementInit(
                addMethod,
                Expression.Convert(Expression.Property(instance, properties[i]), typeof(object)));
        }

        var list = Expression.ListInit(
            Expression.New(listType.GetConstructor([typeof(int)])!, Expression.Constant(properties.Count)),
            elements);
        var constructor = typeof(JoinIntoKey).GetConstructor([typeof(IReadOnlyList<object?>)])!;
        return Expression.Convert(
            Expression.New(constructor, Expression.Convert(list, typeof(IReadOnlyList<object?>))),
            typeof(object));
    }

    private static JoinIntoKey CreateWideJoinIntoKey(object? first, object? second, object? third, object? fourth, object? fifth)
        => new(new WideJoinIntoKey(first, second, third, fourth, fifth));

    private static JoinIntoKey CreateWideJoinIntoKey(object? first, object? second, object? third, object? fourth, object? fifth, object? sixth)
        => new(new WideJoinIntoKey(first, second, third, fourth, fifth, sixth));

    private static JoinIntoKey CreateWideJoinIntoKey(object? first, object? second, object? third, object? fourth, object? fifth, object? sixth, object? seventh)
        => new(new WideJoinIntoKey(first, second, third, fourth, fifth, sixth, seventh));

    private static JoinIntoKey CreateWideJoinIntoKey(object? first, object? second, object? third, object? fourth, object? fifth, object? sixth, object? seventh, object? eighth)
        => new(new WideJoinIntoKey(first, second, third, fourth, fifth, sixth, seventh, eighth));

    /// <summary>Unwraps a <see cref="Nullable{T}"/> type to its underlying type.</summary>
    internal static Type Unwrap(Type type) => Nullable.GetUnderlyingType(type) ?? type;

    /// <summary>
    /// Re-roots <paramref name="body"/> onto <paramref name="replacement"/> by replacing exactly the
    /// parameter <paramref name="source"/> (matched by reference), leaving same-typed parameters that
    /// belong to a nested lambda untouched.
    /// </summary>
    /// <param name="body">The expression body to rewrite.</param>
    /// <param name="source">The parameter to replace.</param>
    /// <param name="replacement">The expression that takes its place.</param>
    /// <returns>The rewritten expression body.</returns>
    internal static Expression ReplaceParameter(Expression body, ParameterExpression source, Expression replacement)
        => new TargetParameterReplacer(source, replacement).Visit(body);

    private sealed class TargetParameterReplacer(ParameterExpression target, Expression replacement) : ExpressionVisitor
    {
        /// <inheritdoc/>
        protected override Expression VisitParameter(ParameterExpression node)
            => ReferenceEquals(node, target) ? replacement : base.VisitParameter(node);
    }

    private static Expression StripConvert(Expression body)
    {
        while (body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unary)
            body = unary.Operand;

        return body;
    }
}

/// <summary>
/// Structural identity of an entity's composite key, used to deduplicate the child rows a cartesian
/// join repeats when the entity declares more than one key property.
/// </summary>
internal readonly struct JoinIntoKey : IEquatable<JoinIntoKey>
{
    private readonly object? _first;
    private readonly object? _second;
    private readonly object? _third;
    private readonly object? _fourth;
    private readonly IReadOnlyList<object?>? _values;
    private readonly int _count;

    /// <summary>Initializes a two-component identity from the key values in metadata order.</summary>
    /// <param name="first">The first component.</param>
    /// <param name="second">The second component.</param>
    public JoinIntoKey(object? first, object? second)
    {
        _first = first;
        _second = second;
        _count = 2;
    }

    /// <summary>Initializes a three-component identity from the key values in metadata order.</summary>
    /// <param name="first">The first component.</param>
    /// <param name="second">The second component.</param>
    /// <param name="third">The third component.</param>
    public JoinIntoKey(object? first, object? second, object? third)
    {
        _first = first;
        _second = second;
        _third = third;
        _count = 3;
    }

    /// <summary>Initializes a four-component identity from the key values in metadata order.</summary>
    /// <param name="first">The first component.</param>
    /// <param name="second">The second component.</param>
    /// <param name="third">The third component.</param>
    /// <param name="fourth">The fourth component.</param>
    public JoinIntoKey(object? first, object? second, object? third, object? fourth)
    {
        _first = first;
        _second = second;
        _third = third;
        _fourth = fourth;
        _count = 4;
    }

    /// <summary>Initializes the identity from the key values in metadata order.</summary>
    /// <param name="values">The key values.</param>
    public JoinIntoKey(object?[] values)
    {
        _values = values;
        _count = values.Length;
    }

    /// <summary>Initializes the identity from an ordered key value list.</summary>
    /// <param name="values">The key values.</param>
    public JoinIntoKey(IReadOnlyList<object?> values)
    {
        _values = values;
        _count = values.Count;
    }

    /// <summary>Reads a component by its position in the key.</summary>
    private object? ComponentAt(int index)
        => _values is not null
            ? _values[index]
            : index switch
            {
                0 => _first,
                1 => _second,
                2 => _third,
                _ => _fourth,
            };

    private static bool Same(object? left, object? right)
        => EqualityComparer<object?>.Default.Equals(left, right);

    /// <inheritdoc/>
    public bool Equals(JoinIntoKey other)
    {
        if (_count != other._count)
            return false;

        if (_values is null && other._values is null)
        {
            if (!Same(_first, other._first)) return false;
            if (_count == 1) return true;
            if (!Same(_second, other._second)) return false;
            if (_count == 2) return true;
            if (!Same(_third, other._third)) return false;
            return _count == 3 || Same(_fourth, other._fourth);
        }

        for (var i = 0; i < _count; i++)
        {
            if (!Same(ComponentAt(i), other.ComponentAt(i)))
                return false;
        }

        return true;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is JoinIntoKey other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        if (_values is not null)
        {
            for (var i = 0; i < _count; i++)
                hash.Add(_values[i]);
        }
        else
        {
            hash.Add(_first);
            if (_count > 1) hash.Add(_second);
            if (_count > 2) hash.Add(_third);
            if (_count > 3) hash.Add(_fourth);
        }

        return hash.ToHashCode();
    }
}

/// <summary>
/// Allocation-free component storage for wide composite keys (five to eight components) reached through the
/// <see cref="JoinIntoKey(IReadOnlyList{object})"/> constructor. Wider keys still use an ordered list.
/// </summary>
internal sealed class WideJoinIntoKey : IReadOnlyList<object?>
{
    private readonly object? _first;
    private readonly object? _second;
    private readonly object? _third;
    private readonly object? _fourth;
    private readonly object? _fifth;
    private readonly object? _sixth;
    private readonly object? _seventh;
    private readonly object? _eighth;
    private readonly int _count;

    public WideJoinIntoKey(object? first, object? second, object? third, object? fourth, object? fifth)
    {
        _first = first;
        _second = second;
        _third = third;
        _fourth = fourth;
        _fifth = fifth;
        _count = 5;
    }

    public WideJoinIntoKey(object? first, object? second, object? third, object? fourth, object? fifth, object? sixth)
        : this(first, second, third, fourth, fifth)
    {
        _sixth = sixth;
        _count = 6;
    }

    public WideJoinIntoKey(object? first, object? second, object? third, object? fourth, object? fifth, object? sixth, object? seventh)
        : this(first, second, third, fourth, fifth, sixth)
    {
        _seventh = seventh;
        _count = 7;
    }

    public WideJoinIntoKey(object? first, object? second, object? third, object? fourth, object? fifth, object? sixth, object? seventh, object? eighth)
        : this(first, second, third, fourth, fifth, sixth, seventh)
    {
        _eighth = eighth;
        _count = 8;
    }

    public object? this[int index]
        => index switch
        {
            0 => _first,
            1 => _second,
            2 => _third,
            3 => _fourth,
            4 => _fifth,
            5 => _sixth,
            6 => _seventh,
            _ => _eighth,
        };

    public int Count => _count;

    public IEnumerator<object?> GetEnumerator()
    {
        for (var i = 0; i < _count; i++)
            yield return this[i];
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
