using System.Xml;

namespace NextORM.OData;

/// <summary>
/// One-call generation of an OData <c>$metadata</c> document from Nextorm entity types.
/// </summary>
/// <remarks>
/// Each supplied type is resolved through the standard Nextorm metadata provider (the same
/// attributes, key conventions and cached mappings a query would use) and becomes an entity
/// type in the generated document; a keyed type also becomes an entity set, while a keyless
/// type is emitted without a key and without an entity set. The destination overloads stream
/// the document through an <see cref="XmlWriter"/> straight into the caller's stream/writer
/// (for example a web response body) instead of materializing a string first; the destinations
/// stay open and remain the caller's to dispose. For a supplied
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
    /// <exception cref="InvalidOperationException">The supplied model is inconsistent; see <see cref="ODataModelBuilder.Generate()"/>.</exception>
    /// <exception cref="NotSupportedException">A mapped property has no OData representation.</exception>
    public static string Generate(string namespaceName, params Type[] entityTypes)
        => CreateBuilder(namespaceName, entityTypes).Generate();

    /// <summary>
    /// Writes an OData 4.0 CSDL <c>$metadata</c> document for the supplied entity types directly
    /// to <paramref name="destination"/> through an <see cref="XmlWriter"/> — no document string
    /// is materialized. The model is fully resolved and validated before the first byte is
    /// written, so a model error leaves the destination untouched. Output is UTF-8 without a
    /// BOM, with CRLF line endings and two-space indentation. The destination stays open
    /// (it is flushed, not closed) and remains the caller's to dispose — pass a response
    /// body stream here when serving <c>$metadata</c> from a web pipeline.
    /// </summary>
    /// <param name="namespaceName">
    /// The EDM namespace every generated type lives in: a dotted sequence of identifiers.
    /// </param>
    /// <param name="destination">The caller-owned stream that receives the document.</param>
    /// <param name="entityTypes">The Nextorm entity CLR types to describe.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="namespaceName"/> is not a valid namespace, or <paramref name="destination"/> is not writable.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    /// An element of <paramref name="entityTypes"/> or <paramref name="destination"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">The supplied model is inconsistent; see <see cref="ODataModelBuilder.Generate()"/>.</exception>
    /// <exception cref="NotSupportedException">A mapped property has no OData representation.</exception>
    public static void Generate(string namespaceName, Stream destination, params Type[] entityTypes)
        => CreateBuilder(namespaceName, entityTypes).Generate(destination);

    /// <summary>
    /// Writes an OData 4.0 CSDL <c>$metadata</c> document for the supplied entity types directly
    /// to <paramref name="destination"/> through an <see cref="XmlWriter"/>. The model is fully
    /// resolved and validated before the first character is written, so a model error leaves
    /// the destination untouched. The declaration and characters follow the destination's
    /// encoding; indentation is two spaces with CRLF line endings. The destination stays
    /// open (it is flushed, not closed) and remains the caller's to dispose.
    /// </summary>
    /// <param name="namespaceName">
    /// The EDM namespace every generated type lives in: a dotted sequence of identifiers.
    /// </param>
    /// <param name="destination">The caller-owned writer that receives the document.</param>
    /// <param name="entityTypes">The Nextorm entity CLR types to describe.</param>
    /// <exception cref="ArgumentException"><paramref name="namespaceName"/> is not a valid namespace.</exception>
    /// <exception cref="ArgumentNullException">
    /// An element of <paramref name="entityTypes"/> or <paramref name="destination"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">The supplied model is inconsistent; see <see cref="ODataModelBuilder.Generate()"/>.</exception>
    /// <exception cref="NotSupportedException">A mapped property has no OData representation.</exception>
    public static void Generate(string namespaceName, TextWriter destination, params Type[] entityTypes)
        => CreateBuilder(namespaceName, entityTypes).Generate(destination);

    /// <summary>
    /// Writes an OData 4.0 CSDL <c>$metadata</c> document for the supplied entity types through
    /// the caller's <paramref name="writer"/> — the writer's own settings (encoding, indentation,
    /// line endings, conformance) govern the output. The model is fully resolved and validated
    /// before the first character is written, so a model error leaves the writer untouched.
    /// The writer is flushed but not disposed and remains the caller's to dispose.
    /// </summary>
    /// <param name="namespaceName">
    /// The EDM namespace every generated type lives in: a dotted sequence of identifiers.
    /// </param>
    /// <param name="writer">The caller-owned writer that receives the document.</param>
    /// <param name="entityTypes">The Nextorm entity CLR types to describe.</param>
    /// <exception cref="ArgumentException"><paramref name="namespaceName"/> is not a valid namespace.</exception>
    /// <exception cref="ArgumentNullException">
    /// An element of <paramref name="entityTypes"/> or <paramref name="writer"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">The supplied model is inconsistent; see <see cref="ODataModelBuilder.Generate()"/>.</exception>
    /// <exception cref="NotSupportedException">A mapped property has no OData representation.</exception>
    public static void Generate(string namespaceName, XmlWriter writer, params Type[] entityTypes)
        => CreateBuilder(namespaceName, entityTypes).Generate(writer);

    private static ODataModelBuilder CreateBuilder(string namespaceName, Type[] entityTypes)
    {
        ArgumentNullException.ThrowIfNull(entityTypes);
        var builder = new ODataModelBuilder(namespaceName);
        foreach (var entityType in entityTypes)
        {
            ArgumentNullException.ThrowIfNull(entityType);
            builder.Entity(entityType, ODataModelBuilder.ResolveMetadata(entityType));
        }
        return builder;
    }
}
