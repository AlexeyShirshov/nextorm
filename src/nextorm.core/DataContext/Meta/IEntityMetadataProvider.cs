using System.Reflection;

namespace NextORM.Core;

/// <summary>Resolves entity mapping metadata and column names for a mapping variant.</summary>
public interface IEntityMetadataProvider
{
    /// <summary>Metadata for <paramref name="entityType"/> under <paramref name="variant"/>.</summary>
    IEntityMetadata GetMetadata(Type entityType, in MappingVariant variant);

    /// <summary>Column name for <paramref name="property"/> under <paramref name="variant"/>.</summary>
    string GetColumnName(PropertyInfo property, in MappingVariant variant, INamingConvention? convention);
}

/// <summary>Metadata configured on a context whose source identity is local to that context.</summary>
internal interface IContextEntityMetadata
{
    IEntityMetadata? FindMetadata(Type entityType);
    IEntityMetadata ConfigureMetadata<TEntity>(Action<EntityMetadataBuilder<TEntity>> configure);
}
