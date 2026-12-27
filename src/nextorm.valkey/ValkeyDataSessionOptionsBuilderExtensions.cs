using NextORM.Core;
using Valkey.Glide;

namespace NextORM.Valkey;

/// <summary>
/// Extension methods that configure a <see cref="DataSessionBuilder"/> to use the Valkey provider.
/// </summary>
public static class ValkeyDataSessionOptionsBuilderExtensions
{
    /// <summary>
    /// Configures the builder to create <see cref="ValkeyDataSession"/> instances over an existing
    /// standalone GLIDE <paramref name="client"/>. The context is obtained through
    /// <see cref="DataSessionBuilder.CreateDataSession"/> (or resolved as <see cref="IDataSession"/>
    /// from dependency injection); the client identity and <paramref name="ownsClient"/> flag reach
    /// the context unchanged, exactly as with direct construction
    /// (<see cref="ValkeyDataSession.ValkeyDataSession(GlideClient, bool)"/>).
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="client">The connected standalone client.</param>
    /// <param name="ownsClient">Whether disposing a created context also disposes the client.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="builder"/> or <paramref name="client"/> is <see langword="null"/> (the same
    /// validation as direct construction).
    /// </exception>
    /// <remarks>
    /// Builder-option contract of the Valkey context, enforced when
    /// <see cref="DataSessionBuilder.CreateDataSession"/> snapshots the builder:
    /// <list type="bullet">
    /// <item><b>Applied:</b> the logger factory (<see cref="DataSessionBuilder.UseLoggerFactory"/>),
    /// sensitive-data logging (<see cref="DataSessionBuilder.LogSensitiveData"/>) and the query-cache
    /// switch (<see cref="DataSessionBuilder.UseQueryCache"/>) are snapshotted onto the context.</item>
    /// <item><b>Refused:</b> query, connection and preparation interceptors, entity access policies,
    /// a command timeout (set request/server timeouts on the GLIDE client instead), a naming
    /// convention, identifier quoting, SQL keyword case, multiline batch SQL, a non-default
    /// eager-load mode, custom metadata/variant providers, routing topologies and sharding. The
    /// Valkey provider runs read-only Search queries over a GLIDE transport — it has no SQL
    /// pipeline and no connection lifecycle to intercept — so creation throws
    /// <see cref="InvalidOperationException"/> naming each refused option instead of silently
    /// dropping it. Absent (default) options never block creation.</item>
    /// </list>
    /// Direct construction with <see cref="ValkeyDataSession.ValkeyDataSession(GlideClient, bool)"/>
    /// is unchanged and does not require this registration.
    /// </remarks>
    public static DataSessionBuilder UseValkey(this DataSessionBuilder builder, GlideClient client, bool ownsClient)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(client);
        builder.SessionFactory = b => new ValkeyDataSession(client, ownsClient, b);
        return builder;
    }

    /// <summary>
    /// Configures the builder to create <see cref="ValkeyDataSession"/> instances over an explicit
    /// transport — the internal seam the public <see cref="UseValkey(DataSessionBuilder, GlideClient, bool)"/>
    /// registration builds on, and the route unit tests use to connect builder registration to query
    /// execution through a scripted transport.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="transport">The transport created contexts query through.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="transport"/> is <see langword="null"/>.</exception>
    internal static DataSessionBuilder UseValkey(this DataSessionBuilder builder, IValkeyTransport transport)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(transport);
        builder.SessionFactory = b => new ValkeyDataSession(transport, b);
        return builder;
    }
}
