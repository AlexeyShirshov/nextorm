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
}
