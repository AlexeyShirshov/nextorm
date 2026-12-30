namespace NextORM.Core;

/// <summary>
/// Extension methods that configure a <see cref="DataSessionBuilder"/> to use the in-memory provider.
/// </summary>
public static class InMemoryDataSessionBuilderExtensions
{
    /// <summary>Configures the session factory to create an <see cref="InMemoryDataSession"/>.</summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder.</returns>
    public static DataSessionBuilder UseInMemorySession(this DataSessionBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.SessionFactory = b => new InMemoryDataSession(b);
        return builder;
    }

    /// <summary>
    /// Configures the builder to create <see cref="InMemoryDataSession"/> instances. The returned
    /// context is obtained through <see cref="DataSessionBuilder.CreateDataSession"/> (or resolved as
    /// <see cref="IDataSession"/> from dependency injection) and seeded through its
    /// <see cref="InMemoryDataSession.Data"/> dictionary, exactly like a directly constructed one.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// Builder-option contract of the in-memory context, enforced when
    /// <see cref="DataSessionBuilder.CreateDataSession"/> snapshots the builder:
    /// <list type="bullet">
    /// <item><b>Applied:</b> the logger factory (<see cref="DataSessionBuilder.UseLoggerFactory"/>),
    /// sensitive-data logging (<see cref="DataSessionBuilder.LogSensitiveData"/>) and the query-cache
    /// switch (<see cref="DataSessionBuilder.UseQueryCache"/>) are snapshotted onto the context.</item>
    /// <item><b>Refused:</b> query, connection and preparation interceptors, entity access policies,
    /// a command timeout, a naming convention, identifier quoting, SQL keyword case, multiline batch
    /// SQL, a non-default eager-load mode, custom metadata/variant providers, routing topologies and
    /// sharding. The in-memory context evaluates expression trees in process — it has no connection,
    /// no command and no SQL — so creation throws <see cref="InvalidOperationException"/> naming each
    /// refused option instead of silently dropping it. Absent (default) options never block creation.</item>
    /// </list>
    /// Direct construction with <see cref="InMemoryDataSession.InMemoryDataSession()"/> is unchanged
    /// and does not require this registration.
    /// </remarks>
    public static DataSessionBuilder UseInMemoryContext(this DataSessionBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.SessionFactory = b => new InMemoryDataSession(b);
        return builder;
    }
}
