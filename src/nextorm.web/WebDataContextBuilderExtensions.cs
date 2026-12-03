namespace NextORM.Core;

/// <summary>Configures the read-only OData provider for Nextorm.</summary>
public static class WebDataContextBuilderExtensions
{
    /// <summary>Uses an OData v4 service with the context's standard entity metadata.</summary>
    /// <param name="builder">The context builder.</param>
    /// <param name="serviceRoot">The root URL of the OData service.</param>
    /// <returns>The same context builder.</returns>
    public static DataContextBuilder UseOData(this DataContextBuilder builder, Uri serviceRoot) =>
        UseOData(builder, serviceRoot, new Version(4, 0));

    /// <summary>Uses an OData 4.0 or 4.01 service with the context's standard entity metadata.</summary>
    public static DataContextBuilder UseOData(this DataContextBuilder builder, Uri serviceRoot, Version protocolVersion)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(serviceRoot);
        ArgumentNullException.ThrowIfNull(protocolVersion);
        builder.Factory = options => new WebDataContext(options, new WebContext(serviceRoot, protocolVersion)
        {
            MetadataProvider = options.EntityMetadataProvider,
            NamingConvention = options.NamingConvention,
        });
        return builder;
    }
}
