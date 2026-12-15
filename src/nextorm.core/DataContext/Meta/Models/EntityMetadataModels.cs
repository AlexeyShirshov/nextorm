using System.Collections.ObjectModel;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace NextORM.Core;

/// <summary>
/// Selects entity model types for a scope and initializes their entity metadata without a data
/// context or a database connection.
/// </summary>
/// <remarks>
/// <para>
/// The model scope is the explicit types plus every type in the supplied assemblies directly marked
/// with <see cref="TableAttribute"/> or <see cref="SqlTableAttribute"/>. Assembly discovery includes
/// closed interfaces and closed non-abstract classes and skips open generic types, abstract classes
/// and unannotated types. Explicit types are included regardless of their annotations or assembly
/// membership, but an open generic type cannot be initialized. Discovery reads assembly metadata only:
/// it does not consult or populate <see cref="DataContextCache.Metadata"/> and never connects to a
/// database.
/// </para>
/// <para>
/// Initialization resolves each selected type through the same metadata publication paths as ordinary
/// resolution: an existing published mapping (including a fluent mapping), generated metadata and
/// process-wide startup registrations apply, and the resolved mapping is cached normally.
/// Initialization does not extend cache lifetime or retain a metadata instance beyond the returned
/// snapshot.
/// </para>
/// <para>
/// Assembly scanning and reflective metadata building require model types, properties and attributes
/// to be preserved when trimming or publishing with Native AOT. <see cref="Discover(IEnumerable{Assembly}, Type[])"/>
/// and <see cref="Initialize(IEnumerable{Assembly}, Type[])"/> are annotated with
/// <see cref="RequiresUnreferencedCodeAttribute"/>; trimmed applications should pass an explicit model
/// list whose metadata is preserved. These APIs do not claim to be trimming- or Native-AOT-safe.
/// </para>
/// </remarks>
public static class EntityMetadataModels
{
    private static readonly DefaultEntityMetadataProvider DefaultProvider = new();
    private static readonly MethodInfo ResolveDefaultMethod = typeof(EntityMetadataModels)
        .GetMethod(nameof(ResolveDefaultCore), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>
    /// Combines explicit model types with directly annotated model types discovered in the supplied
    /// assemblies, removing duplicate types while preserving first-seen order.
    /// </summary>
    /// <param name="assemblies">The loaded assemblies whose annotated models belong to the scope.</param>
    /// <param name="explicitModels">Additional types to include, even without a table attribute.</param>
    /// <returns>The deduplicated model types in the scope.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="assemblies"/>, <paramref name="explicitModels"/>, an explicit model or an
    /// assembly is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">An assembly could not provide all of its types.</exception>
    [RequiresUnreferencedCode("Assembly discovery requires model types and their table attributes to be preserved. Pass an explicit model list for trimmed applications.")]
    public static IReadOnlyList<Type> Discover(IEnumerable<Assembly> assemblies, params Type[] explicitModels)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        ArgumentNullException.ThrowIfNull(explicitModels);
        var models = new List<Type>();
        var seen = new HashSet<Type>();
        foreach (var model in explicitModels)
        {
            ArgumentNullException.ThrowIfNull(model);
            if (seen.Add(model))
                models.Add(model);
        }

        foreach (var assembly in assemblies.Distinct())
        {
            ArgumentNullException.ThrowIfNull(assembly);
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                var loaderExceptions = ex.LoaderExceptions
                    .OfType<Exception>()
                    .Select(exception => exception.Message)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                var detail = loaderExceptions.Length == 0
                    ? "no loader exception details were reported"
                    : string.Join("; ", loaderExceptions);
                throw new InvalidOperationException(
                    $"Could not load all types from assembly '{assembly.FullName}': {detail}", ex);
            }

            foreach (var type in types)
            {
                if (!type.ContainsGenericParameters
                    && (type.IsInterface || (type.IsClass && !type.IsAbstract))
                    && (type.IsDefined(typeof(TableAttribute), inherit: false)
                        || type.IsDefined(typeof(SqlTableAttribute), inherit: false))
                    && seen.Add(type))
                {
                    models.Add(type);
                }
            }
        }

        return Array.AsReadOnly(models.ToArray());
    }

    /// <summary>
    /// Discovers the model scope for the supplied assemblies and explicit types, then initializes
    /// metadata for every selected type without a data context or a database connection.
    /// </summary>
    /// <param name="assemblies">The loaded assemblies whose annotated models belong to the scope.</param>
    /// <param name="explicitModels">Additional types to include, even without a table attribute.</param>
    /// <returns>
    /// The initialized metadata keyed by model type, in the discovered model order.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="assemblies"/>, <paramref name="explicitModels"/>, an explicit model or an
    /// assembly is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">An explicit model is an open generic type.</exception>
    /// <exception cref="InvalidOperationException">
    /// An assembly could not provide all of its types, or metadata for one selected type could not be
    /// initialized.
    /// </exception>
    [RequiresUnreferencedCode("Assembly discovery and reflective metadata initialization require the model types and their metadata to be preserved. Pass an explicit model list for trimmed applications.")]
    public static IReadOnlyDictionary<Type, IEntityMetadata> Initialize(IEnumerable<Assembly> assemblies, params Type[] explicitModels)
        => Initialize(Discover(assemblies, explicitModels), MappingVariant.Default);

    /// <summary>
    /// Initializes entity metadata for the selected model types using the default metadata provider and
    /// the default mapping variant, without a data context or a database connection.
    /// </summary>
    /// <param name="models">The model types to initialize; duplicates are resolved once.</param>
    /// <returns>The initialized metadata keyed by model type, in first-seen model order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="models"/> or one of its elements is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A model type is an open generic type.</exception>
    /// <exception cref="InvalidOperationException">Metadata for a selected type could not be initialized.</exception>
    public static IReadOnlyDictionary<Type, IEntityMetadata> Initialize(IEnumerable<Type> models)
        => Initialize(models, MappingVariant.Default);

    /// <summary>
    /// Initializes entity metadata for the selected model types using the default metadata provider and
    /// the supplied mapping variant, without a data context or a database connection.
    /// </summary>
    /// <param name="models">The model types to initialize; duplicates are resolved once.</param>
    /// <param name="variant">The mapping variant to resolve.</param>
    /// <returns>The initialized metadata keyed by model type, in first-seen model order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="models"/> or one of its elements is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A model type is an open generic type.</exception>
    /// <exception cref="InvalidOperationException">Metadata for a selected type could not be initialized.</exception>
    public static IReadOnlyDictionary<Type, IEntityMetadata> Initialize(IEnumerable<Type> models, MappingVariant variant)
    {
        ArgumentNullException.ThrowIfNull(models);
        var selected = CollectModels(models);
        var metadata = new Dictionary<Type, IEntityMetadata>(selected.Count);
        foreach (var model in selected)
            metadata[model] = Resolve(model, DefaultProvider, variant);
        return new ReadOnlyDictionary<Type, IEntityMetadata>(metadata);
    }

    /// <summary>
    /// Initializes entity metadata for the selected model types using the supplied data-context
    /// configuration's metadata provider and variant resolver, without a data context or a database
    /// connection.
    /// </summary>
    /// <param name="models">The model types to initialize; duplicates are resolved once.</param>
    /// <param name="options">The mapping options whose provider and variant resolver define resolution.</param>
    /// <returns>The initialized metadata keyed by model type, in first-seen model order.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="models"/>, <paramref name="options"/> or one of the model elements is
    /// <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">A model type is an open generic type.</exception>
    /// <exception cref="InvalidOperationException">Metadata for a selected type could not be initialized.</exception>
    public static IReadOnlyDictionary<Type, IEntityMetadata> Initialize(IEnumerable<Type> models, DataContextBuilder options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return Initialize(models, options, variant: null);
    }

    /// <summary>
    /// Initializes entity metadata for the selected model types using the supplied data-context
    /// configuration's metadata provider and, unless overridden, its variant resolver, without a data
    /// context or a database connection.
    /// </summary>
    /// <param name="models">The model types to initialize; duplicates are resolved once.</param>
    /// <param name="options">The mapping options whose provider and variant resolver define resolution.</param>
    /// <param name="variant">
    /// The mapping variant to use for every model, or <see langword="null"/> to resolve each model
    /// through <see cref="DataContextBuilder.EntityVariantResolver"/>.
    /// </param>
    /// <returns>The initialized metadata keyed by model type, in first-seen model order.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="models"/>, <paramref name="options"/> or one of the model elements is
    /// <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">A model type is an open generic type.</exception>
    /// <exception cref="InvalidOperationException">Metadata for a selected type could not be initialized.</exception>
    public static IReadOnlyDictionary<Type, IEntityMetadata> Initialize(
        IEnumerable<Type> models,
        DataContextBuilder options,
        MappingVariant? variant)
    {
        ArgumentNullException.ThrowIfNull(models);
        ArgumentNullException.ThrowIfNull(options);
        var selected = CollectModels(models);
        var metadata = new Dictionary<Type, IEntityMetadata>(selected.Count);
        foreach (var model in selected)
        {
            var modelVariant = variant ?? options.EntityVariantResolver.Resolve(model);
            metadata[model] = Resolve(model, options.EntityMetadataProvider, modelVariant);
        }

        return new ReadOnlyDictionary<Type, IEntityMetadata>(metadata);
    }

    private static List<Type> CollectModels(IEnumerable<Type> models)
    {
        var selected = new List<Type>();
        var seen = new HashSet<Type>();
        foreach (var model in models)
        {
            ArgumentNullException.ThrowIfNull(model);
            if (model.ContainsGenericParameters)
                throw new ArgumentException(
                    $"Type '{model}' contains open generic parameters and cannot have entity metadata initialized.",
                    nameof(models));
            if (seen.Add(model))
                selected.Add(model);
        }

        return selected;
    }

    private static IEntityMetadata Resolve(Type entityType, IEntityMetadataProvider provider, MappingVariant variant)
    {
        try
        {
            IEntityMetadata metadata;
            if (provider is DefaultEntityMetadataProvider && variant == MappingVariant.Default)
                metadata = ResolveDefault(entityType);
            else
                metadata = provider.GetMetadata(entityType, variant);

            return metadata ?? throw new InvalidOperationException(
                $"Metadata provider returned no metadata for type '{entityType.FullName ?? entityType.Name}'.");
        }
        catch (Exception ex)
        {
            var cause = ex is TargetInvocationException { InnerException: { } inner } ? inner : ex;
            throw new InvalidOperationException(
                $"Failed to initialize entity metadata for type '{entityType.FullName ?? entityType.Name}': {cause.Message}",
                cause);
        }
    }

    private static IEntityMetadata ResolveDefault(Type entityType)
    {
        var method = ResolveDefaultMethod.MakeGenericMethod(entityType);
        try
        {
            return (IEntityMetadata)method.Invoke(null, null)!;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    private static IEntityMetadata ResolveDefaultCore<T>()
        => DataContextExtensions.ResolveMetadata<T>(dataContext: null, configEntity: null);
}
