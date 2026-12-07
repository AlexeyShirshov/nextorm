using NextORM.Core;

namespace NextORM.Valkey;

/// <summary>Adds Valkey Search details to Nextorm's fluent entity metadata.</summary>
public static class ValkeyMetadataExtensions
{
    /// <summary>Maps the entity to an existing Valkey Search index.</summary>
    /// <param name="builder">The entity metadata builder.</param>
    /// <param name="indexName">The external index name.</param>
    /// <param name="storageKind">The document storage format.</param>
    /// <param name="keyMode">How the property declared with <c>Key()</c> is loaded.</param>
    /// <typeparam name="TEntity">The entity type.</typeparam>
    /// <returns>The entity metadata builder.</returns>
    public static EntityMetadataBuilder<TEntity> HasValkeyIndex<TEntity>(
        this EntityMetadataBuilder<TEntity> builder, string indexName, ValkeyStorageKind storageKind,
        ValkeyKeyMode keyMode = ValkeyKeyMode.None)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(indexName);
        if (!Enum.IsDefined(storageKind))
            throw new ArgumentOutOfRangeException(nameof(storageKind));
        if (!Enum.IsDefined(keyMode))
            throw new ArgumentOutOfRangeException(nameof(keyMode));
        builder.ProviderMetadata = new ValkeyIndexMetadata(indexName, storageKind, keyMode);
        return builder;
    }

    /// <summary>Maps the selected property to an indexed Valkey field.</summary>
    /// <param name="builder">The property metadata builder.</param>
    /// <param name="alias">The attribute name in the Search index.</param>
    /// <param name="storagePath">The hash field or JSON path.</param>
    /// <param name="kind">The indexed attribute type.</param>
    /// <param name="loadable">Whether the field can be returned in a projection.</param>
    /// <param name="sortable">Whether the index must support sorting on the field.</param>
    /// <param name="nullSemantics">The stored representation of a null value.</param>
    /// <param name="tagOptions">The schema settings for a TAG field.</param>
    /// <param name="vector">The schema settings for a VECTOR field.</param>
    /// <typeparam name="TEntity">The entity type.</typeparam>
    /// <returns>The property metadata builder.</returns>
    public static EntityPropertyBuilder<TEntity> HasValkeyField<TEntity>(
        this EntityPropertyBuilder<TEntity> builder, string alias, string storagePath, ValkeyFieldKind kind,
        bool loadable = true, bool sortable = false, ValkeyNullSemantics nullSemantics = ValkeyNullSemantics.Required,
        ValkeyTagOptions? tagOptions = null, ValkeyVectorOptions? vector = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(alias);
        ArgumentException.ThrowIfNullOrWhiteSpace(storagePath);
        builder.BuildProviderMetadata = property => new ValkeyFieldMapping(
            property.Name, alias, storagePath, kind, loadable, sortable, nullSemantics,
            TagOptions: tagOptions, Vector: vector);
        return builder;
    }
}

internal sealed record ValkeyIndexMetadata(string IndexName, ValkeyStorageKind StorageKind, ValkeyKeyMode KeyMode);
