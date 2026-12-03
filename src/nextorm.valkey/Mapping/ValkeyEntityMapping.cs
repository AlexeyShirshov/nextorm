using System.Collections.Frozen;
using System.Reflection;
using NextORM.Core;

namespace NextORM.Valkey;

/// <summary>Explicit read mapping for an entity against an externally managed Search index.</summary>
/// <typeparam name="TEntity">Mapped entity type.</typeparam>
public sealed class ValkeyEntityMapping<TEntity> : IValkeyMapping
{
    private readonly FrozenDictionary<string, PropertyInfo> _properties;

    /// <summary>Creates and validates the local mapping without contacting Valkey.</summary>
    /// <param name="indexName">External Search index name.</param>
    /// <param name="storageKind">Source document representation.</param>
    /// <param name="fields">Explicit field mappings.</param>
    /// <param name="keyMode">Identity source.</param>
    /// <param name="keyProperty">Identity property, if configured.</param>
    /// <param name="keyConverter">Explicit key decoder for returned document keys.</param>
    public ValkeyEntityMapping(
        string indexName,
        ValkeyStorageKind storageKind,
        IEnumerable<ValkeyFieldMapping> fields,
        ValkeyKeyMode keyMode = ValkeyKeyMode.None,
        string? keyProperty = null,
        IPropertyValueConverter? keyConverter = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexName);
        ArgumentNullException.ThrowIfNull(fields);
        IndexName = indexName;
        StorageKind = storageKind;
        KeyMode = keyMode;
        KeyProperty = keyProperty;
        KeyConverter = keyConverter;
        if (!Enum.IsDefined(storageKind) || !Enum.IsDefined(keyMode))
            throw Configuration("invalid storage kind or identity mode");

        var byProperty = new Dictionary<string, PropertyInfo>(StringComparer.Ordinal);
        var aliases = new HashSet<string>(StringComparer.Ordinal);
        var mappings = fields.ToArray();
        foreach (var field in mappings)
        {
            ArgumentNullException.ThrowIfNull(field);
            var property = ResolveProperty(field.PropertyName);
            if (!byProperty.TryAdd(field.PropertyName, property)
                || string.IsNullOrWhiteSpace(field.Alias) || !aliases.Add(field.Alias))
                throw Configuration($"property '{field.PropertyName}' has a duplicate mapping or invalid/duplicate alias '{field.Alias}'");
            ValidateField(field, property);
        }

        if (keyMode == ValkeyKeyMode.None && (keyProperty is not null || keyConverter is not null))
            throw Configuration("identity settings require a key mode");
        if (keyMode != ValkeyKeyMode.None && string.IsNullOrWhiteSpace(keyProperty))
            throw Configuration("identity mode requires an explicit key property");
        if (keyMode == ValkeyKeyMode.StoredField
            && (keyConverter is not null || !Array.Exists(mappings, f => f.PropertyName == keyProperty && f.Loadable)))
            throw Configuration($"stored identity property '{keyProperty}' must be a loadable mapped field with no separate key converter");
        if (keyMode == ValkeyKeyMode.ReturnedKey)
        {
            var property = ResolveProperty(keyProperty!);
            if (keyConverter is null || !byProperty.TryAdd(property.Name, property)
                || (keyConverter.ProviderType != typeof(string) && keyConverter.ProviderType != typeof(byte[])))
                throw Configuration($"returned identity property '{keyProperty}' needs its own mapping and a string or byte[] key converter");
        }

        Fields = Array.AsReadOnly(mappings);
        _properties = byProperty.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>External Search index name.</summary>
    public string IndexName { get; }
    /// <summary>Source document representation.</summary>
    public ValkeyStorageKind StorageKind { get; }
    /// <summary>Identity source.</summary>
    public ValkeyKeyMode KeyMode { get; }
    /// <summary>Explicit CLR identity property name, if any.</summary>
    public string? KeyProperty { get; }
    /// <summary>Read-direction converter for returned document keys.</summary>
    public IPropertyValueConverter? KeyConverter { get; }
    /// <summary>The configured field mappings.</summary>
    public IReadOnlyList<ValkeyFieldMapping> Fields { get; }

    void IValkeyMapping.ValidateSchema(ValkeyIndexSchema schema) => ValidateSchema(schema);
    void IValkeyMapping.ValidateProjection(ValkeyFieldMapping field) => ValidateProjection(field);
    object? IValkeyMapping.DecodeField(ValkeyFieldMapping field, ReadOnlyMemory<byte>? raw) => DecodeField(field, raw);
    object? IValkeyMapping.DecodeAggregateText(ValkeyFieldMapping field, ReadOnlyMemory<byte> raw)
    {
        ValidateProjection(field);
        var type = _properties[field.PropertyName].PropertyType;
        return CheckDecodedType(ValkeyValueDecoder.DecodeAggregateText(field, type, raw.Span), type);
    }
    object? IValkeyMapping.DecodeKey(ReadOnlyMemory<byte> key) => DecodeKey(key);

    internal void ValidateProjection(ValkeyFieldMapping field)
    {
        if (!field.Loadable || field.Vector is { StoredPayload: false })
            throw Configuration($"field '{field.Alias}' for property '{field.PropertyName}' is not loadable");
    }

    internal object? DecodeField(ValkeyFieldMapping field, ReadOnlyMemory<byte>? raw)
    {
        ValidateProjection(field);
        try
        {
            var type = _properties[field.PropertyName].PropertyType;
            return CheckDecodedType(ValkeyValueDecoder.Decode(StorageKind, field, type, raw), type);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or System.Text.Json.JsonException
            or System.Text.DecoderFallbackException)
        {
            throw new InvalidOperationException(
                $"Valkey index '{IndexName}' returned an invalid value for field '{field.Alias}' (property '{field.PropertyName}').");
        }
    }

    internal object? DecodeKey(ReadOnlyMemory<byte> key)
    {
        if (KeyMode != ValkeyKeyMode.ReturnedKey || KeyConverter is not { } converter)
            throw Configuration("no returned key mapping");
        try
        {
            return CheckDecodedType(converter.ConvertFromProvider(converter.ProviderType == typeof(string)
                ? ValkeyValueDecoder.DecodeText(key.Span) : key.ToArray()), _properties[KeyProperty!].PropertyType);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or System.Text.DecoderFallbackException)
        {
            throw new InvalidOperationException(
                $"Valkey index '{IndexName}' returned an invalid key for property '{KeyProperty}'.");
        }
    }

    private static object? CheckDecodedType(object? result, Type type)
    {
        if (result is null ? type.IsValueType && Nullable.GetUnderlyingType(type) is null
            : !(Nullable.GetUnderlyingType(type) ?? type).IsInstanceOfType(result))
            throw new FormatException();
        return result;
    }

    internal void ValidateSchema(ValkeyIndexSchema schema)
    {
        if (!string.Equals(schema.IndexName, IndexName, StringComparison.Ordinal) || schema.StorageKind != StorageKind)
            throw Configuration("index name or storage kind does not match FT.INFO");

        foreach (var field in Fields)
        {
            if (!schema.Fields.TryGetValue(field.Alias, out var actual))
                throw Configuration($"FT.INFO is missing field '{field.Alias}' for property '{field.PropertyName}'");
            if (actual.StoragePath != field.StoragePath || actual.Kind != field.Kind
                || (field.Loadable && !actual.Loadable) || (field.Sortable && !actual.Sortable)
                || field.TagOptions != actual.TagOptions || !MatchesVector(field.Vector, actual.Vector))
                throw Configuration($"FT.INFO schema mismatch for field '{field.Alias}' (property '{field.PropertyName}'); check path, kind, loading/sorting, TAG and vector settings");
        }
    }

    private static bool MatchesVector(ValkeyVectorOptions? expected, ValkeyVectorOptions? actual) =>
        expected is null ? actual is null : actual is not null
            && expected.Dimension == actual.Dimension
            && string.Equals(expected.Metric, actual.Metric, StringComparison.OrdinalIgnoreCase)
            && string.Equals(expected.Algorithm, actual.Algorithm, StringComparison.OrdinalIgnoreCase)
            && string.Equals(expected.ElementType, actual.ElementType, StringComparison.OrdinalIgnoreCase);

    private PropertyInfo ResolveProperty(string name)
    {
        if (!string.IsNullOrWhiteSpace(name)
            && typeof(TEntity).GetProperty(name, BindingFlags.Public | BindingFlags.Instance) is { GetMethod.IsPublic: true } property
            && property.GetIndexParameters().Length == 0)
            return property;
        throw Configuration($"'{name}' is not a readable public entity property");
    }

    private void ValidateField(ValkeyFieldMapping field, PropertyInfo property)
    {
        if (string.IsNullOrWhiteSpace(field.StoragePath)
            || (StorageKind == ValkeyStorageKind.Json && !field.StoragePath.StartsWith('$'))
            || !Enum.IsDefined(field.Kind)
            || (field.Kind == ValkeyFieldKind.Tag) != (field.TagOptions is not null)
            || (field.Kind == ValkeyFieldKind.Vector) != (field.Vector is not null))
            throw Configuration($"invalid path, field kind, TAG or vector settings for field '{field.Alias}' (property '{field.PropertyName}')");

        var validNull = field.NullSemantics switch
        {
            ValkeyNullSemantics.Required => true,
            ValkeyNullSemantics.HashAbsent => StorageKind == ValkeyStorageKind.Hash,
            ValkeyNullSemantics.JsonMissing or ValkeyNullSemantics.JsonNull => StorageKind == ValkeyStorageKind.Json,
            _ => false
        };
        var type = property.PropertyType;
        if (!validNull || (field.NullSemantics != ValkeyNullSemantics.Required
            && type.IsValueType && Nullable.GetUnderlyingType(type) is null && field.Converter?.ConvertsNulls != true))
            throw Configuration($"invalid null semantics for field '{field.Alias}' (property '{field.PropertyName}')");
        if (!ValkeyValueDecoder.Supports(field, type, StorageKind))
            throw Configuration($"unsupported provider type or vector payload for field '{field.Alias}' (property '{field.PropertyName}')");
    }

    private InvalidOperationException Configuration(string message) =>
        new($"Valkey mapping for index '{IndexName}': {message}.");
}

internal interface IValkeyMapping
{
    string IndexName { get; }
    ValkeyStorageKind StorageKind { get; }
    ValkeyKeyMode KeyMode { get; }
    string? KeyProperty { get; }
    IReadOnlyList<ValkeyFieldMapping> Fields { get; }
    void ValidateSchema(ValkeyIndexSchema schema);
    void ValidateProjection(ValkeyFieldMapping field);
    object? DecodeField(ValkeyFieldMapping field, ReadOnlyMemory<byte>? raw);
    object? DecodeAggregateText(ValkeyFieldMapping field, ReadOnlyMemory<byte> raw);
    object? DecodeKey(ReadOnlyMemory<byte> key);
}

internal sealed record ValkeyIndexSchema(
    string IndexName, ValkeyStorageKind StorageKind, IReadOnlyDictionary<string, ValkeySchemaField> Fields)
{
    internal int SearchResultWindow { get; init; } = 10_000;
}

internal sealed record ValkeySchemaField(
    string StoragePath, ValkeyFieldKind Kind, bool Loadable, bool Sortable,
    ValkeyTagOptions? TagOptions = null, ValkeyVectorOptions? Vector = null);
