using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace NextORM.Core;

/// <summary>Selects the CLR models for an offline migration set.</summary>
public static class MigrationModels
{
    /// <summary>
    /// Combines explicitly included types with directly annotated models in the selected assemblies,
    /// using the Core <see cref="EntityMetadataModels.Discover"/> scope contract.
    /// </summary>
    /// <param name="assemblies">The loaded assemblies that own this migration set's annotated models.</param>
    /// <param name="explicitModels">Additional types to include, even without a table attribute.</param>
    /// <returns>A deduplicated model list for a provider's migration history generator.</returns>
    [RequiresUnreferencedCode("Assembly discovery requires model types and their metadata to be preserved. Use an explicit model list for trimmed applications.")]
    public static Type[] Discover(IEnumerable<Assembly> assemblies, params Type[] explicitModels)
        => [.. EntityMetadataModels.Discover(assemblies, explicitModels)];

    /// <summary>
    /// Initializes metadata for annotated models in the selected assemblies (plus any explicit
    /// models) through the Core <see cref="EntityMetadataModels.Initialize(IEnumerable{Assembly}, Type[])"/>
    /// scope, then returns every model type published in the default entity metadata.
    /// </summary>
    /// <remarks>
    /// Automatic discovery includes only closed, non-abstract classes and interfaces directly
    /// marked with <see cref="TableAttribute"/> or <see cref="SqlTableAttribute"/> in the supplied
    /// assemblies, so the scope initialized here contains annotated entities plus the explicit
    /// models, which are included regardless of annotations but must be initializable. The
    /// returned list is a snapshot of all of <see cref="DataContextCache.Metadata"/> after that
    /// initialization: types published before the call — for example a fluent mapping registered
    /// by a static constructor, or an entity the caller initialized or registered fluently
    /// beforehand — are therefore included as well, even without a table attribute. Types that
    /// were never published as entity metadata (DTOs, convention-based POCOs nobody initialized
    /// or registered) remain excluded. Metadata is published through the ordinary default
    /// metadata path, preserving fluent, generated and startup registrations. Unlike
    /// <see cref="Discover(IEnumerable{Assembly}, Type[])"/>, metadata errors fail here, before
    /// the factory returns its model list, and the snapshot order is the metadata cache order,
    /// not the discovery order.
    /// </remarks>
    /// <param name="assemblies">The loaded assemblies that own this migration set's annotated models.</param>
    /// <param name="explicitModels">Additional types to initialize, even without a table attribute.</param>
    /// <returns>Every type in the default entity metadata snapshot, for <see cref="MigrationDesignTime"/>.</returns>
    [RequiresUnreferencedCode("Assembly discovery and reflective metadata initialization require model types and their metadata to be preserved. Use an explicit model list for trimmed applications.")]
    public static Type[] InitializeFromMetadata(IEnumerable<Assembly> assemblies, params Type[] explicitModels)
    {
        EntityMetadataModels.Initialize(assemblies, explicitModels);
        return [.. DataContextCache.Metadata.Keys];
    }
}
