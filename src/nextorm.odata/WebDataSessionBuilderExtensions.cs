namespace NextORM.Core;

/// <summary>Configures the read-only OData provider for Nextorm.</summary>
public static class WebDataSessionBuilderExtensions
{
    /// <summary>Uses an OData v4 service with the context's standard entity metadata.</summary>
    /// <param name="builder">The context builder.</param>
    /// <param name="serviceRoot">The root URL of the OData service.</param>
    /// <returns>The same context builder.</returns>
    public static DataSessionBuilder UseOData(this DataSessionBuilder builder, Uri serviceRoot) =>
        UseOData(builder, serviceRoot, new Version(4, 0));

    /// <summary>Uses an OData 4.0 or 4.01 service with the context's standard entity metadata.</summary>
    public static DataSessionBuilder UseOData(this DataSessionBuilder builder, Uri serviceRoot, Version protocolVersion) =>
        UseOData(builder, serviceRoot, protocolVersion, useQueryBody: false);

    /// <summary>Uses OData with optional initial query options sent in the body of a 4.01 POST to /$query.</summary>
    public static DataSessionBuilder UseOData(this DataSessionBuilder builder, Uri serviceRoot, Version protocolVersion,
        bool useQueryBody)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(serviceRoot);
        ArgumentNullException.ThrowIfNull(protocolVersion);
        builder.SessionFactory = options => new WebDataSession(options, new WebContext(serviceRoot, protocolVersion)
        {
            MetadataProvider = options.EntityMetadataProvider,
            NamingConvention = options.NamingConvention,
            UseQueryBody = useQueryBody,
        });
        return builder;
    }
}
