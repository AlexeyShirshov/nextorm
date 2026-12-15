using System.Xml;

namespace NextORM.OData;

/// <summary>
/// Collects the Nextorm entity types of an OData model and renders their CSDL <c>$metadata</c>
/// document. Each registered entity becomes an OData entity type; a keyed entity also becomes
/// an entity set, while a keyless entity type is emitted without a <c>Key</c> and without an
/// entity set (an OData entity set requires a keyed type, and no key is invented). The entity
/// set name defaults to the mapped table name (<see cref="Core.IEntityMetadata.TableName"/>) when
/// the mapping declares one, and to the CLR type name otherwise.
/// </summary>
/// <remarks>
/// This builder is the supplied-model entry point of the <c>nextorm.odata</c> package: register
/// entities by CLR type (resolved through the standard Nextorm metadata), by an explicitly built
/// <see cref="Core.IEntityMetadata"/>, or through a fluent <c>From&lt;T&gt;</c>-style
/// <see cref="Core.EntityMetadataBuilder{T}"/> configuration, then call <see cref="Generate()"/>.
/// The builder is a mutable collector and is not thread-safe; generation is a pure function of
/// the registered model and may be repeated.
/// </remarks>
public sealed class ODataModelBuilder
{
    private readonly List<Registration> _registrations = new();
    private readonly Dictionary<Type, string> _entitySetNames = new();
    private string _containerName = "Default";

    /// <summary>
    /// Creates a builder for the CSDL schema with the given namespace, for example
    /// <c>new ODataModelBuilder("MyApp")</c> or <c>"MyApp.Model"</c>.
    /// </summary>
    /// <param name="namespaceName">
    /// The EDM namespace every generated type lives in. It must be a dotted sequence of
    /// identifiers (letters, digits and underscores, not starting with a digit).
    /// </param>
    /// <exception cref="ArgumentException">
    /// <paramref name="namespaceName"/> is empty, whitespace, or not a dotted identifier sequence.
    /// </exception>
    public ODataModelBuilder(string namespaceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(namespaceName);
        ODataIdentifiers.ThrowIfInvalidNamespace(namespaceName);
        NamespaceName = namespaceName;
    }

    /// <summary>The EDM namespace every generated type lives in.</summary>
    public string NamespaceName { get; }

    /// <summary>The name of the generated entity container.</summary>
    public string ContainerName => _containerName;

    /// <summary>
    /// Sets the entity container name. The default is <c>Default</c>.
    /// </summary>
    /// <param name="containerName">A CSDL identifier.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="containerName"/> is not a valid identifier.</exception>
    public ODataModelBuilder EntityContainer(string containerName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(containerName);
        ODataIdentifiers.ThrowIfInvalidIdentifier(containerName, nameof(containerName));
        _containerName = containerName;
        return this;
    }

    /// <summary>
    /// Registers an entity type, resolving its Nextorm mapping through the standard metadata
    /// provider (<see cref="Core.DefaultEntityMetadataProvider"/>): attributes, key conventions
    /// and any mapping already published into the process-wide metadata cache apply.
    /// </summary>
    /// <typeparam name="T">The entity CLR type.</typeparam>
    /// <returns>This builder, for chaining.</returns>
    public ODataModelBuilder Entity<T>()
    {
        var entityType = typeof(T);
        return Entity(entityType, ResolveMetadata(entityType));
    }

    /// <summary>
    /// Registers an entity type with an explicit fluent mapping, built exactly like a
    /// <c>From&lt;T&gt;(cfg =&gt; ...)</c> configuration: the supplied
    /// <see cref="Core.EntityMetadataBuilder{T}"/> declares the table, columns, keys and
    /// relationships the generated metadata describes.
    /// </summary>
    /// <typeparam name="T">The entity CLR type.</typeparam>
    /// <param name="configure">Configures the entity mapping.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
    public ODataModelBuilder Entity<T>(Action<Core.EntityMetadataBuilder<T>> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new Core.EntityMetadataBuilder<T>();
        configure(builder);
        return Entity(typeof(T), builder.Build());
    }

    /// <summary>
    /// Registers an entity type from an explicitly supplied Nextorm mapping — the model a context
    /// or another extension already resolved, including non-default mapping variants.
    /// </summary>
    /// <param name="entityType">The entity CLR type; its simple name becomes the entity type name.</param>
    /// <param name="metadata">The supplied mapping for <paramref name="entityType"/>.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The same entity type is registered twice, or its name is not a valid CSDL identifier.
    /// </exception>
    public ODataModelBuilder Entity(Type entityType, Core.IEntityMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(entityType);
        ArgumentNullException.ThrowIfNull(metadata);

        var name = ODataIdentifiers.SimpleName(entityType);
        if (_registrations.Any(r => r.EntityType == entityType))
            throw new InvalidOperationException($"Entity type '{entityType.FullName}' is already registered in this OData model.");
        if (_registrations.Any(r => string.Equals(r.Name, name, StringComparison.Ordinal)))
            throw new InvalidOperationException($"Entity type name '{name}' is already used by another registered entity type; OData entity type names must be unique within the namespace.");

        _registrations.Add(new Registration(entityType, name, metadata));
        return this;
    }

    /// <summary>
    /// Overrides the entity set name of a registered entity type. Without an override the set
    /// name is the mapped table name, or the CLR type name when the mapping declares no table.
    /// An explicit entity set for a keyless entity type is rejected by <see cref="Generate()"/>:
    /// an OData entity set requires a keyed type, and no key is invented.
    /// </summary>
    /// <param name="name">The entity set name: a CSDL identifier.</param>
    /// <param name="entityType">A registered entity CLR type.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entityType"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a valid identifier.</exception>
    public ODataModelBuilder EntitySet(string name, Type entityType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(entityType);
        ODataIdentifiers.ThrowIfInvalidIdentifier(name, nameof(name));
        _entitySetNames[entityType] = name;
        return this;
    }

    /// <summary>
    /// Renders the registered model as an OData 4.0 CSDL document (the content of a
    /// <c>$metadata</c> response): one schema in <see cref="NamespaceName"/> with an entity type
    /// per registered entity, an enum type per mapped enum property, and one entity container.
    /// </summary>
    /// <returns>The complete <c>$metadata</c> XML document.</returns>
    /// <exception cref="InvalidOperationException">
    /// The model is inconsistent: duplicated entity set names, an entity set override for an
    /// unregistered type or for a keyless entity type (which has no keys defined), a nullable
    /// key property, or a navigation whose related entity type is not part of the model.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// A mapped property has no OData representation (an unsupported CLR type, or a
    /// <see cref="Core.RangeColumnsMetadata"/> range pair).
    /// </exception>
    public string Generate()
    {
        var model = ODataModelResolver.Resolve(NamespaceName, _registrations, _entitySetNames);
        return ODataMetadataWriter.WriteToString(NamespaceName, _containerName, model);
    }

    /// <summary>
    /// Writes the registered model as an OData 4.0 CSDL document directly to
    /// <paramref name="destination"/> through an <see cref="XmlWriter"/> — no document string
    /// is materialized. The model is fully resolved and validated before the first byte is
    /// written, so a model error leaves the destination untouched. Output is UTF-8 without a
    /// BOM, with CRLF line endings and two-space indentation. The destination stays open
    /// (it is flushed, not closed) and remains the caller's to dispose — pass a response
    /// body stream here when serving <c>$metadata</c> from a web pipeline.
    /// </summary>
    /// <param name="destination">The caller-owned stream that receives the document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is not writable.</exception>
    /// <exception cref="InvalidOperationException">The model is inconsistent; see <see cref="Generate()"/>.</exception>
    /// <exception cref="NotSupportedException">A mapped property has no OData representation.</exception>
    public void Generate(Stream destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var model = ODataModelResolver.Resolve(NamespaceName, _registrations, _entitySetNames);
        ODataMetadataWriter.Write(destination, NamespaceName, _containerName, model);
    }

    /// <summary>
    /// Writes the registered model as an OData 4.0 CSDL document directly to
    /// <paramref name="destination"/> through an <see cref="XmlWriter"/>. The model is fully
    /// resolved and validated before the first character is written, so a model error leaves
    /// the destination untouched. The declaration and characters follow the destination's
    /// encoding; indentation is two spaces with CRLF line endings. The destination stays
    /// open (it is flushed, not closed) and remains the caller's to dispose.
    /// </summary>
    /// <param name="destination">The caller-owned writer that receives the document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The model is inconsistent; see <see cref="Generate()"/>.</exception>
    /// <exception cref="NotSupportedException">A mapped property has no OData representation.</exception>
    public void Generate(TextWriter destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var model = ODataModelResolver.Resolve(NamespaceName, _registrations, _entitySetNames);
        ODataMetadataWriter.Write(destination, NamespaceName, _containerName, model);
    }

    /// <summary>
    /// Writes the registered model as an OData 4.0 CSDL document through the caller's
    /// <paramref name="writer"/> — the writer's own settings (encoding, indentation, line
    /// endings, conformance) govern the output. The model is fully resolved and validated
    /// before the first character is written, so a model error leaves the writer untouched.
    /// The writer is flushed but not disposed and remains the caller's to dispose.
    /// </summary>
    /// <param name="writer">The caller-owned writer that receives the document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The model is inconsistent; see <see cref="Generate()"/>.</exception>
    /// <exception cref="NotSupportedException">A mapped property has no OData representation.</exception>
    public void Generate(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        var model = ODataModelResolver.Resolve(NamespaceName, _registrations, _entitySetNames);
        ODataMetadataWriter.Write(writer, NamespaceName, _containerName, model);
    }

    internal static Core.IEntityMetadata ResolveMetadata(Type entityType)
        => new Core.DefaultEntityMetadataProvider().GetMetadata(entityType, Core.MappingVariant.Default);

    internal sealed record Registration(Type EntityType, string Name, Core.IEntityMetadata Metadata);
}
