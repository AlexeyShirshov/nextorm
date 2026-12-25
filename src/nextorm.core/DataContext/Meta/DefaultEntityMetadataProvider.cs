using System.Reflection;

namespace NextORM.Core;

/// <summary>Resolves metadata by using the standard reflection-based entity mapping.</summary>
public sealed class DefaultEntityMetadataProvider : IEntityMetadataProvider
{
    /// <inheritdoc />
    public IEntityMetadata GetMetadata(Type entityType, in MappingVariant variant)
    {
        ArgumentNullException.ThrowIfNull(entityType);
        EntityMetadataStartup.NoteResolution(entityType);

        if (variant == MappingVariant.Default)
        {
            // The per-entity publication lock serializes the check-build-configure-publish sequence
            // for this entity, so competing first resolutions configure the candidate exactly once
            // and a cache hit returns the already configured mapping without rerunning delegates.
            using (EntityMetadataStartup.AcquirePublicationLock(entityType, "metadata", variant))
            {
                lock (DataContextCache.MetadataRegistrationGate)
                {
                    if (DataContextCache.Metadata.TryGetValue(entityType, out var metadata))
                        return metadata;
                }

                var built = EntityMetadataStartup.ApplyToCandidate(BuildMetadata(entityType), entityType);
                lock (DataContextCache.MetadataRegistrationGate)
                {
                    if (DataContextCache.Metadata.TryGetValue(entityType, out var metadata))
                        return metadata;
                    DataContextCache.Metadata[entityType] = built;
                    return built;
                }
            }
        }

        using (EntityMetadataStartup.AcquirePublicationLock(entityType, "scoped", variant))
        {
            if (DataContextCache.ScopedMetadata.TryGetValue((entityType, variant), out var scoped))
                return scoped;

            var built = EntityMetadataStartup.ApplyToCandidate(BuildMetadata(entityType), entityType);
            return DataContextCache.ScopedMetadata.GetOrAdd((entityType, variant), built);
        }
    }

    /// <inheritdoc />
    public string GetColumnName(PropertyInfo property, in MappingVariant variant, INamingConvention? convention)
    {
        ArgumentNullException.ThrowIfNull(property);
        var metadata = GetMetadata(property.DeclaringType ?? throw new ArgumentException("Property must have a declaring type.", nameof(property)), variant);
        var mapped = metadata.Properties.FirstOrDefault(p => p.PropertyInfo == property);
        if (mapped is null)
            return convention?.ColumnName(property.Name) ?? property.Name;
        return mapped.IsColumnNameAuto && convention is not null
            ? convention.ColumnName(mapped.ColumnName)
            : mapped.ColumnName;
    }

    private static IEntityMetadata BuildMetadata(Type entityType)
    {
        // A type the source generator described is built from that description, without reflecting over
        // its members. Everything else keeps the reflective auto-build.
        if (GeneratedEntityMetadata.TryGet(entityType, out var generated))
            return generated();

        var builderType = typeof(EntityMetadataBuilder<>).MakeGenericType(entityType);
        var builder = Activator.CreateInstance(builderType)
            ?? throw new InvalidOperationException($"Could not create metadata builder for {entityType}.");
        return (IEntityMetadata)(builderType.GetMethod(nameof(EntityMetadataBuilder<object>.AutoBuild))!.Invoke(builder, null)
            ?? throw new InvalidOperationException($"Could not build metadata for {entityType}."));
    }
}
