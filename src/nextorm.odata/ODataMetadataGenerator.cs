namespace NextORM.OData;

/// <summary>
/// One-call generation of an OData <c>$metadata</c> document from Nextorm entity types.
/// </summary>
/// <remarks>
/// Each supplied type is resolved through the standard Nextorm metadata provider (the same
/// attributes, key conventions and cached mappings a query would use) and becomes an entity
/// type in the generated document; a keyed type also becomes an entity set, while a keyless
/// type is emitted without a key and without an entity set. For a supplied
/// <see cref="Core.IEntityMetadata"/> model or a fluent mapping, use
/// <see cref="ODataModelBuilder"/> directly.
/// </remarks>
public static class ODataMetadataGenerator
{
    /// <summary>
    /// Generates an OData 4.0 CSDL <c>$metadata</c> document for the supplied entity types.
    /// </summary>
    /// <param name="namespaceName">
    /// The EDM namespace every generated type lives in: a dotted sequence of identifiers.
    /// </param>
    /// <param name="entityTypes">The Nextorm entity CLR types to describe.</param>
    /// <returns>The complete <c>$metadata</c> XML document.</returns>
    /// <exception cref="ArgumentException"><paramref name="namespaceName"/> is not a valid namespace.</exception>
    /// <exception cref="ArgumentNullException">An element of <paramref name="entityTypes"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The supplied model is inconsistent; see <see cref="ODataModelBuilder.Generate"/>.</exception>
    /// <exception cref="NotSupportedException">A mapped property has no OData representation.</exception>
    public static string Generate(string namespaceName, params Type[] entityTypes)
    {
        ArgumentNullException.ThrowIfNull(entityTypes);
        var builder = new ODataModelBuilder(namespaceName);
        foreach (var entityType in entityTypes)
        {
            ArgumentNullException.ThrowIfNull(entityType);
            builder.Entity(entityType, ODataModelBuilder.ResolveMetadata(entityType));
        }
        return builder.Generate();
    }
}
