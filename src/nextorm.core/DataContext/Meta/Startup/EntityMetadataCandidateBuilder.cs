using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// The restricted candidate view handed to a process-wide startup delegate registered through
/// <see cref="EntityMetadataStartup.Register(Action{EntityMetadataCandidateBuilder})"/>: the actual
/// entity mapping about to be published, reduced to the explicitly supported edits — the global
/// query filters and the table name/schema.
/// </summary>
/// <remarks>
/// The delegate cannot replace the mapping graph: there is no way to supply a whole metadata
/// instance, and every detail the delegate leaves untouched (properties, relationships, dynamic
/// columns store, shard key, provider metadata) is preserved exactly as the mapping source built
/// it. The builder is live only for the duration of the delegate call; mutating it afterwards
/// throws. If the delegate makes no edit, the candidate instance is published unchanged.
/// </remarks>
public sealed class EntityMetadataCandidateBuilder
{
    internal EntityMetadataCandidateState State { get; }

    internal EntityMetadataCandidateBuilder(IEntityMetadata candidate, Type entityType)
        => State = new EntityMetadataCandidateState(candidate, entityType);

    /// <summary>The entity type whose mapping is the candidate.</summary>
    public Type EntityType => State.EntityType;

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
    public EntityMetadataCandidateBuilder WithTableName(string tableName)
    {
        State.WithTableName(tableName);
        return this;
    }

    /// <summary>Sets the mapped schema/owner for the table.</summary>
    /// <param name="schema">The schema/owner to publish.</param>
    /// <returns>This builder, for chaining.</returns>
    public EntityMetadataCandidateBuilder WithSchema(string schema)
    {
        State.WithSchema(schema);
        return this;
    }

    /// <summary>
    /// Adds an anonymous global query filter, combined with <c>and</c> with the candidate's other
    /// anonymous filters and effective from the first applicable query.
    /// </summary>
    /// <param name="filter">The filter predicate over the entity type.</param>
    /// <returns>This builder, for chaining.</returns>
    public EntityMetadataCandidateBuilder HasQueryFilter(LambdaExpression filter)
    {
        State.HasQueryFilter(null, filter, null);
        return this;
    }

    /// <summary>
    /// Adds or replaces a named global query filter, or removes its slot when
    /// <paramref name="filter"/> is <see langword="null"/>. A null, empty or whitespace key declares
    /// an anonymous (additive) filter.
    /// </summary>
    /// <param name="filterKey">The filter key, or <see langword="null"/>/empty for an anonymous filter.</param>
    /// <param name="filter">The filter predicate, or <see langword="null"/> to remove the named slot.</param>
    /// <returns>This builder, for chaining.</returns>
    public EntityMetadataCandidateBuilder HasQueryFilter(string? filterKey, LambdaExpression? filter)
    {
        State.HasQueryFilter(filterKey, filter, null);
        return this;
    }

    /// <summary>
    /// Adds or replaces a named global query filter in builder-function form, or removes its slot
    /// when <paramref name="filter"/> is <see langword="null"/>. The function must be a
    /// <c>Func&lt;EntityBuilder&lt;TEntity&gt;, IDataContext, EntityBuilder&lt;TEntity&gt;&gt;</c> for
    /// the candidate entity type. A null, empty or whitespace key declares an anonymous filter.
    /// </summary>
    /// <param name="filterKey">The filter key, or <see langword="null"/>/empty for an anonymous filter.</param>
    /// <param name="filter">The builder-function filter, or <see langword="null"/> to remove the named slot.</param>
    /// <returns>This builder, for chaining.</returns>
    public EntityMetadataCandidateBuilder HasQueryFilter(string? filterKey, Delegate? filter)
    {
        State.HasQueryFilter(filterKey, null, filter);
        return this;
    }

    internal IEntityMetadata Build() => State.Build();

    internal void Freeze() => State.Freeze();
}

/// <summary>
/// Mutable working state behind the public candidate builders: a copy-on-edit view over the actual
/// candidate mapping. Only the query filters, table name and schema can change; everything else is
/// carried over untouched when the edited mapping is materialized.
/// </summary>
internal sealed class EntityMetadataCandidateState
{
    private readonly IEntityMetadata _original;
    private readonly List<IQueryFilterMetadata> _filters;
    private string? _tableName;
    private string? _schema;
    private bool _isTableNameAuto;
    private bool _dirty;
    private bool _frozen;

    internal EntityMetadataCandidateState(IEntityMetadata candidate, Type entityType)
    {
        _original = candidate;
        EntityType = entityType;
        _tableName = candidate.TableName;
        _schema = candidate.Schema;
        _isTableNameAuto = candidate.IsTableNameAuto;
        _filters = [.. candidate.Filters];
    }

    public Type EntityType { get; }

    public string? TableName => _tableName;

    public string? Schema => _schema;

    public IReadOnlyList<IPropertyMetadata> Properties => _original.Properties;

    public IReadOnlyList<IQueryFilterMetadata> Filters => _filters;

    public IReadOnlyList<IRelationshipMetadata> Relationships => _original.Relationships;

    public IPropertyMetadata? DynamicColumnsStore => _original.DynamicColumnsStore;

    public void WithTableName(string tableName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        ThrowIfFrozen();
        _tableName = tableName;
        _isTableNameAuto = false;
        _dirty = true;
    }

    public void WithSchema(string schema)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        ThrowIfFrozen();
        _schema = schema;
        _dirty = true;
    }

    // The same declaration rules the reflective and generated builds apply: a named filter occupies
    // a slot that a repeated key replaces and a null declaration removes; anonymous declarations are
    // additive.
    public void HasQueryFilter(string? key, LambdaExpression? lambda, Delegate? func)
    {
        ThrowIfFrozen();
        if (lambda is not null)
            ValidateLambda(lambda);
        if (lambda is not null && func is not null)
            throw new ArgumentException("A query filter must carry either a predicate lambda or a builder function, not both.");

        _dirty = true;
        if (string.IsNullOrWhiteSpace(key))
        {
            if (lambda is not null || func is not null)
                _filters.Add(new QueryFilterMetadata(QueryFilters.AnonymousKey, lambda, func));
            return;
        }

        var index = _filters.FindIndex(filter => string.Equals(filter.Key, key, StringComparison.Ordinal));
        if (lambda is null && func is null)
        {
            if (index >= 0)
                _filters.RemoveAt(index);
            return;
        }

        var metadata = new QueryFilterMetadata(key, lambda, func);
        if (index >= 0)
            _filters[index] = metadata;
        else
            _filters.Add(metadata);
    }

    private void ValidateLambda(LambdaExpression lambda)
    {
        if (lambda.Parameters.Count == 0)
            throw new ArgumentException("A query-filter predicate must take the entity as its first parameter.", nameof(lambda));

        var parameterType = lambda.Parameters[0].Type;
        if (!parameterType.IsAssignableFrom(EntityType))
            throw new ArgumentException(
                $"The query-filter predicate is over '{parameterType.Name}', not over the candidate entity '{EntityType.Name}' (or a base type of it).",
                nameof(lambda));
    }

    public IEntityMetadata Build()
    {
        Freeze();
        if (!_dirty)
            return _original;

        // Details the restricted view cannot edit ride along untouched when the candidate carries
        // them (the core mapping type): the shard key and provider metadata survive the edit.
        var core = _original as EntityMetadata;
        return new EntityMetadata(
            _tableName,
            [.. _original.Properties],
            isTableNameAuto: _isTableNameAuto,
            dynamicColumnsStore: _original.DynamicColumnsStore,
            filters: _filters.ToArray(),
            relationships: [.. _original.Relationships],
            schema: _schema)
        {
            ShardKey = core?.ShardKey,
            ProviderMetadata = core?.ProviderMetadata,
            AttributeSchema = core?.AttributeSchema,
        };
    }

    public void Freeze() => _frozen = true;

    private void ThrowIfFrozen()
    {
        if (_frozen)
            throw new InvalidOperationException(
                "The entity-metadata candidate builder is only live during the startup delegate call; the configured mapping has already been materialized.");
    }
}
