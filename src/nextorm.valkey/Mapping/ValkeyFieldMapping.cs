using NextORM.Core;

namespace NextORM.Valkey;

/// <summary>Source document representation.</summary>
public enum ValkeyStorageKind
{
    /// <summary>Hash fields.</summary>
    Hash,
    /// <summary>JSON paths.</summary>
    Json
}

/// <summary>Search index attribute type.</summary>
public enum ValkeyFieldKind
{
    /// <summary>Numeric attribute.</summary>
    Numeric,
    /// <summary>Tag attribute.</summary>
    Tag,
    /// <summary>Full-text attribute.</summary>
    Text,
    /// <summary>Vector attribute.</summary>
    Vector
}

/// <summary>How entity identity is loaded.</summary>
public enum ValkeyKeyMode
{
    /// <summary>No identity mapping.</summary>
    None,
    /// <summary>Use the returned document key.</summary>
    ReturnedKey,
    /// <summary>Use a mapped stored field or path.</summary>
    StoredField
}

/// <summary>Which raw state represents a CLR null.</summary>
public enum ValkeyNullSemantics
{
    /// <summary>A value must be present and non-null.</summary>
    Required,
    /// <summary>An absent hash field represents null.</summary>
    HashAbsent,
    /// <summary>A missing JSON path represents null.</summary>
    JsonMissing,
    /// <summary>An explicit JSON null represents null.</summary>
    JsonNull
}

/// <summary>TAG schema semantics.</summary>
/// <param name="Separator">Separator, if configured.</param>
/// <param name="CaseSensitive">Whether the index preserves case.</param>
/// <param name="MultiValue">Whether the field indexes multiple tags.</param>
public sealed record ValkeyTagOptions(char? Separator, bool CaseSensitive, bool MultiValue);

/// <summary>Vector schema and optional source payload representation.</summary>
/// <param name="Dimension">Number of components.</param>
/// <param name="Metric">Index distance metric.</param>
/// <param name="Algorithm">Index search algorithm.</param>
/// <param name="ElementType">Index element type.</param>
/// <param name="StoredPayload">Whether the stored value is a readable HASH blob or JSON array.</param>
public sealed record ValkeyVectorOptions(
    int Dimension, string Metric, string Algorithm, string ElementType, bool StoredPayload = false);

/// <summary>Explicit mapping from an entity property to a Search attribute and source location.</summary>
/// <param name="PropertyName">CLR property name.</param>
/// <param name="Alias">Search attribute name.</param>
/// <param name="StoragePath">Hash field or JSON path.</param>
/// <param name="Kind">Search attribute type.</param>
/// <param name="Loadable">Whether the source value is required to be loadable.</param>
/// <param name="Sortable">Whether the index is required to support sorting.</param>
/// <param name="NullSemantics">Raw representation of a CLR null.</param>
/// <param name="Converter">The converter declared in Nextorm property metadata.</param>
/// <param name="TagOptions">Required TAG semantics for a tag attribute.</param>
/// <param name="Vector">Required vector schema for a vector attribute.</param>
public sealed record ValkeyFieldMapping(
    string PropertyName,
    string Alias,
    string StoragePath,
    ValkeyFieldKind Kind,
    bool Loadable = true,
    bool Sortable = false,
    ValkeyNullSemantics NullSemantics = ValkeyNullSemantics.Required,
    IPropertyValueConverter? Converter = null,
    ValkeyTagOptions? TagOptions = null,
    ValkeyVectorOptions? Vector = null);
