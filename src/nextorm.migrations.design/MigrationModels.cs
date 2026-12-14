using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace NextORM.Core;

/// <summary>Selects the CLR models for an offline migration set.</summary>
public static class MigrationModels
{
    /// <summary>Combines explicitly included types with directly annotated models in the selected assemblies.</summary>
    /// <param name="assemblies">The loaded assemblies that own this migration set's annotated models.</param>
    /// <param name="explicitModels">Additional types to include, even without a table attribute.</param>
    /// <returns>A deduplicated model list for a provider's migration history generator.</returns>
    [RequiresUnreferencedCode("Assembly discovery requires model types and their metadata to be preserved. Use an explicit model list for trimmed applications.")]
    public static Type[] Discover(IEnumerable<Assembly> assemblies, params Type[] explicitModels)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        ArgumentNullException.ThrowIfNull(explicitModels);
        var models = new HashSet<Type>();
        foreach (var model in explicitModels)
        {
            ArgumentNullException.ThrowIfNull(model);
            models.Add(model);
        }

        foreach (var assembly in assemblies.Distinct())
        {
            ArgumentNullException.ThrowIfNull(assembly);
            foreach (var type in assembly.GetTypes())
            {
                if (!type.ContainsGenericParameters
                    && (type.IsInterface || (type.IsClass && !type.IsAbstract))
                    && (type.IsDefined(typeof(TableAttribute), inherit: false)
                        || type.IsDefined(typeof(SqlTableAttribute), inherit: false)))
                    models.Add(type);
            }
        }

        return models.ToArray();
    }
}
