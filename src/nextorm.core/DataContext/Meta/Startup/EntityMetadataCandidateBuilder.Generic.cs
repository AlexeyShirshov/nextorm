using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// The typed restricted candidate view handed to a per-entity startup delegate registered through
/// <see cref="EntityMetadataStartup.Register{TEntity}(Action{EntityMetadataCandidateBuilder{TEntity}})"/>:
/// the actual <typeparamref name="T"/> mapping about to be published, reduced to the explicitly
/// supported edits — the global query filters and the table name/schema.
/// </summary>
/// <remarks>
/// The delegate cannot replace the mapping graph: there is no way to supply a whole metadata
/// instance, and every detail the delegate leaves untouched (properties, relationships, dynamic
/// columns store, shard key, provider metadata) is preserved exactly as the mapping source built
/// it. The builder is live only for the duration of the delegate call; mutating it afterwards
/// throws. If the delegate makes no edit, the candidate instance is published unchanged.
/// </remarks>
/// <typeparam name="T">The entity type whose mapping is the candidate.</typeparam>
public sealed class EntityMetadataCandidateBuilder<T>
{
    internal EntityMetadataCandidateState State { get; }

    internal EntityMetadataCandidateBuilder(IEntityMetadata candidate)
        => State = new EntityMetadataCandidateState(candidate, typeof(T));

    /// <summary>The candidate's mapped table name, or <see langword="null"/> when unmapped.</summary>
    public string? TableName => State.TableName;

    /// <summary>The candidate's mapped schema/owner, or <see langword="null"/> for an unqualified table.</summary>
    public string? Schema => State.Schema;

    /// <summary>The candidate's mapped properties, in mapping order (read-only).</summary>
    public IReadOnlyList<IPropertyMetadata> Properties => State.Properties;

    /// <summary>The candidate's global query filters, in declaration order (read-only).</summary>
    public IReadOnlyList<IQueryFilterMetadata> Filters => State.Filters;

    /// <summary>The candidate's navigation relationships (read-only).</summary>
    public IReadOnlyList<IRelationshipMetadata> Relationships => State.Relationships;

    /// <summary>The property receiving unmapped columns, or <see langword="null"/> when none is mapped.</summary>
    public IPropertyMetadata? DynamicColumnsStore => State.DynamicColumnsStore;

    /// <summary>
    /// Replaces the mapped table name. Marks the name as declared, so naming conventions no longer
    /// apply to it.
    /// </summary>
    /// <param name="tableName">The table name to publish.</param>
    /// <returns>This builder, for chaining.</returns>
    public EntityMetadataCandidateBuilder<T> WithTableName(string tableName)
    {
        State.WithTableName(tableName);
        return this;
    }

    /// <summary>Sets the mapped schema/owner for the table.</summary>
    /// <param name="schema">The schema/owner to publish.</param>
    /// <returns>This builder, for chaining.</returns>
    public EntityMetadataCandidateBuilder<T> WithSchema(string schema)
    {
        State.WithSchema(schema);
        return this;
    }

    /// <summary>
    /// Adds an anonymous global query filter that is applied to every query in which the entity
    /// participates (the primary source, joins and subqueries) unless the query calls
    /// <c>IgnoreFilters</c>. A repeated anonymous call adds another predicate; the declared
    /// anonymous filters are combined with <c>and</c>.
    /// </summary>
    /// <param name="filter">The filter predicate over the entity.</param>
    /// <returns>This builder, for chaining.</returns>
    public EntityMetadataCandidateBuilder<T> HasQueryFilter(Expression<Func<T, bool>> filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        State.HasQueryFilter(null, filter, null);
        return this;
    }

    /// <summary>
    /// Adds an anonymous global query filter whose predicate receives the executing
    /// <see cref="IDataContext"/> so it can read per-context state such as a tenant identifier.
    /// A repeated anonymous call adds another predicate; the declared anonymous filters are combined
    /// with <c>and</c>.
    /// </summary>
    /// <param name="filter">The filter predicate over the entity and the executing data context.</param>
    /// <returns>This builder, for chaining.</returns>
    public EntityMetadataCandidateBuilder<T> HasQueryFilter(Expression<Func<T, IDataContext, bool>> filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        State.HasQueryFilter(null, filter, null);
        return this;
    }

    /// <summary>
    /// Declares a named global query filter: the key occupies a slot so the filter can be targeted
    /// by the key-based <c>IgnoreFilters</c> overload. A repeated call with the same key
    /// <b>replaces</b> the earlier filter; passing a <see langword="null"/> <paramref name="filter"/>
    /// removes the slot. The predicate receives the executing <see cref="IDataContext"/>.
    /// </summary>
    /// <param name="filterKey">The filter key; null, empty or whitespace declares an anonymous filter.</param>
    /// <param name="filter">The context-aware filter predicate, or <see langword="null"/> to remove the named slot.</param>
    /// <returns>This builder, for chaining.</returns>
    public EntityMetadataCandidateBuilder<T> HasQueryFilter(string filterKey, Expression<Func<T, IDataContext, bool>>? filter)
    {
        State.HasQueryFilter(filterKey, filter, null);
        return this;
    }

    // Lower overload priority: the two-parameter function has the same shape as the context-aware
    // predicate overload, so a `null` argument (which the keyed predicate overload treats as
    // slot-removal) would otherwise be ambiguous between the two. The function form still binds for a
    // lambda that returns the builder.
    /// <summary>
    /// Declares an anonymous global query filter in the builder-function form. The function receives
    /// a builder over the entity and the executing <see cref="IDataContext"/>, and must express the
    /// filter by calling <c>Where</c>; only that predicate is merged into every query in which the
    /// entity participates. A repeated anonymous call adds another filter.
    /// </summary>
    /// <param name="filter">The filter function that appends the predicate with <c>Where</c>.</param>
    /// <returns>This builder, for chaining.</returns>
    [OverloadResolutionPriority(-1)]
    public EntityMetadataCandidateBuilder<T> HasQueryFilter(Func<EntityBuilder<T>, IDataContext, EntityBuilder<T>> filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        State.HasQueryFilter(null, null, filter);
        return this;
    }

    // Lower overload priority so `HasQueryFilter(key, null)` keeps resolving to the keyed predicate
    // overload (null removes the named slot) instead of becoming ambiguous with this function overload.
    /// <summary>
    /// Declares a named global query filter in the builder-function form: the key occupies a slot so
    /// the filter can be targeted by the key-based <c>IgnoreFilters</c> overload. A repeated call
    /// with the same key <b>replaces</b> the earlier filter; passing a <see langword="null"/>
    /// <paramref name="filter"/> removes the slot.
    /// </summary>
    /// <param name="filterKey">The filter key; null, empty or whitespace declares an anonymous filter.</param>
    /// <param name="filter">The filter function that appends the predicate with <c>Where</c>, or <see langword="null"/> to remove the named slot.</param>
    /// <returns>This builder, for chaining.</returns>
    [OverloadResolutionPriority(-1)]
    public EntityMetadataCandidateBuilder<T> HasQueryFilter(string filterKey, Func<EntityBuilder<T>, IDataContext, EntityBuilder<T>>? filter)
    {
        State.HasQueryFilter(filterKey, null, filter);
        return this;
    }

    internal IEntityMetadata Build() => State.Build();
}
