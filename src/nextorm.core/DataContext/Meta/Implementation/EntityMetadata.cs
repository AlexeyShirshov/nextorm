using System.Reflection;

namespace NextORM.Core;

internal class EntityMetadata : IEntityMetadata
{
    private readonly IReadOnlyList<IPropertyMetadata> _propertiesMeta;
    private readonly Dictionary<PropertyInfo, IPropertyMetadata> _propertiesByInfo;

    public EntityMetadata(string? tableName, IReadOnlyList<IPropertyMetadata> propertiesMetas, bool isTableNameAuto = false, IPropertyMetadata? dynamicColumnsStore = null, IReadOnlyList<IQueryFilterMetadata>? filters = null, IReadOnlyList<IRelationshipMetadata>? relationships = null, string? schema = null)
    {
        _propertiesMeta = propertiesMetas;
        TableName = tableName;
        Schema = schema;
        IsTableNameAuto = isTableNameAuto;
        DynamicColumnsStore = dynamicColumnsStore;
        Filters = filters ?? Array.Empty<IQueryFilterMetadata>();
        Relationships = relationships ?? Array.Empty<IRelationshipMetadata>();

        // Indexed once at construction: property resolution runs per projected column and per
        // comparison operand, so the linear scan is on the prepare hot path.
        var byInfo = new Dictionary<PropertyInfo, IPropertyMetadata>(propertiesMetas.Count);
        for (var i = 0; i < propertiesMetas.Count; i++)
        {
            var property = propertiesMetas[i];
            byInfo.TryAdd(property.PropertyInfo, property);
        }

        _propertiesByInfo = byInfo;
    }

    public IReadOnlyList<IPropertyMetadata> Properties => _propertiesMeta;
    public string? TableName { get; }
    public string? Schema { get; private set; }
    public bool IsTableNameAuto { get; }

    public IPropertyMetadata? DynamicColumnsStore { get; }

    public IReadOnlyList<IQueryFilterMetadata> Filters { get; }

    public IReadOnlyList<IRelationshipMetadata> Relationships { get; }

    internal IReadOnlyList<PropertyInfo>? ShardKey { get; init; }
    internal object? ProviderMetadata { get; init; }
    internal string? AttributeSchema { get; set; }

    internal void MoveDeclaredSchemaToAttribute()
    {
        AttributeSchema = Schema;
        Schema = null;
    }

    /// <summary>Looks up a mapped property by its CLR member; <see langword="null"/> when it is not mapped.</summary>
    internal IPropertyMetadata? FindProperty(PropertyInfo property)
    {
        if (_propertiesByInfo.TryGetValue(property, out var metadata))
            return metadata;

        // A member reflected against a base type keeps that ReflectedType, so it does not compare equal
        // to the derived entity's PropertyInfo in the dictionary. Fall back to the declared-property
        // identity for inherited members (rare, one linear pass on a miss).
        for (var i = 0; i < _propertiesMeta.Count; i++)
        {
            if (MemberInfoExtensions.SameProperty(_propertiesMeta[i].PropertyInfo, property))
                return _propertiesMeta[i];
        }

        return null;
    }
}
