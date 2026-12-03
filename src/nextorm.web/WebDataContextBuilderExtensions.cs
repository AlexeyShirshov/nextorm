namespace NextORM.Core;

/// <summary>Configures the read-only OData provider for Nextorm.</summary>
public static class WebDataContextBuilderExtensions
{
    /// <summary>Uses an OData v4 service with the context's standard entity metadata.</summary>
    /// <param name="builder">The context builder.</param>
    /// <param name="serviceRoot">The root URL of the OData service.</param>
    /// <returns>The same context builder.</returns>
    public static DataContextBuilder UseOData(this DataContextBuilder builder, Uri serviceRoot)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(serviceRoot);
        builder.Factory = options => new WebDataContext(options, new WebContext(serviceRoot)
        {
            MetadataProvider = options.EntityMetadataProvider,
            NamingConvention = options.NamingConvention,
        });
        return builder;
    }
}
