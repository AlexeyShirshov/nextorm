using System.Collections.Frozen;
using System.Reflection;
using NextORM.Core;

namespace NextORM.Valkey;

internal sealed class BoundValkeyMapping
{
    private readonly FrozenDictionary<string, IPropertyMetadata> _properties;
    private readonly IPropertyValueConverter? _keyConverter;

    internal BoundValkeyMapping(IEntityMetadata metadata)
    {
        if (metadata is not EntityMetadata { ProviderMetadata: ValkeyIndexMetadata index })
            throw new InvalidOperationException("Configure the Valkey index with HasValkeyIndex in From<T>(cfg).");
        Metadata = metadata;
        IndexName = index.IndexName;
        StorageKind = index.StorageKind;
        KeyMode = index.KeyMode;

        var properties = new Dictionary<string, IPropertyMetadata>(StringComparer.Ordinal);
        var aliases = new HashSet<string>(StringComparer.Ordinal);
        var fields = new List<ValkeyFieldMapping>();
        foreach (var property in metadata.Properties)
        {
            if (property is not PropertyMetadata { ProviderMetadata: ValkeyFieldMapping field })
                continue;
            ValidateReadable(property);
            if (!properties.TryAdd(field.PropertyName, property) || !aliases.Add(field.Alias))
                throw Configuration($"property '{field.PropertyName}' has a duplicate mapping or alias '{field.Alias}'");
            var bound = field with { Converter = property.Converter };
            ValidateField(bound, property.PropertyInfo);
            fields.Add(bound);
        }

        if (KeyMode != ValkeyKeyMode.None)
        {
            var keys = metadata.Properties.Where(property => property.IsKey).Take(2).ToArray();
            if (keys is not [var key])
                throw Configuration("identity mode requires exactly one property declared with Key()");
            ValidateReadable(key);
            KeyProperty = key.PropertyInfo.Name;
            if (KeyMode == ValkeyKeyMode.StoredField)
            {
                if (!fields.Exists(field => field.PropertyName == KeyProperty && field.Loadable
                    && field.Vector is not { StoredPayload: false }))
                    throw Configuration($"stored identity property '{KeyProperty}' must be a loadable mapped field");
            }
            else
            {
                if (!properties.TryAdd(KeyProperty, key))
                    throw Configuration($"returned identity property '{KeyProperty}' cannot also map to an index field");
                _keyConverter = key.Converter;
                if (_keyConverter is null ||
                    (_keyConverter.ProviderType != typeof(string) && _keyConverter.ProviderType != typeof(byte[])))
                    throw Configuration($"returned identity property '{KeyProperty}' requires a string or byte[] key converter");
            }
        }

        Fields = fields.AsReadOnly();
        _properties = properties.ToFrozenDictionary(StringComparer.Ordinal);
    }

    internal IEntityMetadata Metadata { get; }
    internal string IndexName { get; }
    internal ValkeyStorageKind StorageKind { get; }
    internal ValkeyKeyMode KeyMode { get; }
    internal string? KeyProperty { get; }
    internal IReadOnlyList<ValkeyFieldMapping> Fields { get; }
    internal PropertyInfo GetProperty(string name) => _properties[name].PropertyInfo;

    internal object? DecodeAggregateText(ValkeyFieldMapping field, ReadOnlyMemory<byte> raw)
    {
        ValidateProjection(field);
        var type = GetProperty(field.PropertyName).PropertyType;
        return CheckDecodedType(ValkeyValueDecoder.DecodeAggregateText(field, type, raw.Span), type);
    }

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
            var type = GetProperty(field.PropertyName).PropertyType;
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
        if (_keyConverter is not { } converter)
            throw Configuration("no returned key mapping");
        try
        {
            return CheckDecodedType(converter.ConvertFromProvider(converter.ProviderType == typeof(string)
                ? ValkeyValueDecoder.DecodeText(key.Span) : key.ToArray()), GetProperty(KeyProperty!).PropertyType);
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

    private void ValidateReadable(IPropertyMetadata property)
    {
        var member = property.PropertyInfo;
        if (member.GetMethod is not { IsPublic: true, IsStatic: false } || member.GetIndexParameters().Length != 0)
            throw Configuration($"'{member.Name}' is not a readable public property in Nextorm entity metadata");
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

internal sealed record ValkeyIndexSchema(
    string IndexName, ValkeyStorageKind StorageKind, IReadOnlyDictionary<string, ValkeySchemaField> Fields)
{
    internal int SearchResultWindow { get; init; } = 10_000;
}

internal sealed record ValkeySchemaField(
    string StoragePath, ValkeyFieldKind Kind, bool Loadable, bool Sortable,
    ValkeyTagOptions? TagOptions = null, ValkeyVectorOptions? Vector = null);
