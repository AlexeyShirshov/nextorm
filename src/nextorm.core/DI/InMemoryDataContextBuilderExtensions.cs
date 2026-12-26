namespace NextORM.Core;

/// <summary>
/// Extension methods that configure a <see cref="DataContextBuilder"/> to use the in-memory provider.
/// </summary>
public static class InMemoryDataContextBuilderExtensions
{
    /// <summary>Configures the session factory to create an <see cref="InMemoryDataSession"/>.</summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder.</returns>
    public static DataContextBuilder UseInMemorySession(this DataContextBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.SessionFactory = b => new InMemoryDataSession(b);
        return builder;
    }

    /// <summary>
    /// Configures the builder to create <see cref="InMemoryDataContext"/> instances. The returned
    /// context is obtained through <see cref="DataContextBuilder.CreateDataContext"/> (or resolved as
    /// <see cref="IDataContext"/> from dependency injection) and seeded through its
    /// <see cref="InMemoryDataContext.Data"/> dictionary, exactly like a directly constructed one.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// Builder-option contract of the in-memory context, enforced when
    /// <see cref="DataContextBuilder.CreateDataContext"/> snapshots the builder:
    /// <list type="bullet">
    /// <item><b>Applied:</b> the logger factory (<see cref="DataContextBuilder.UseLoggerFactory"/>),
    /// sensitive-data logging (<see cref="DataContextBuilder.LogSensitiveData"/>) and the query-cache
    /// switch (<see cref="DataContextBuilder.UseQueryCache"/>) are snapshotted onto the context.</item>
    /// <item><b>Refused:</b> query, connection and preparation interceptors, entity access policies,
    /// a command timeout, a naming convention, identifier quoting, SQL keyword case, multiline batch
    /// SQL, a non-default eager-load mode, custom metadata/variant providers, routing topologies and
    /// sharding. The in-memory context evaluates expression trees in process — it has no connection,
    /// no command and no SQL — so creation throws <see cref="InvalidOperationException"/> naming each
    /// refused option instead of silently dropping it. Absent (default) options never block creation.</item>
    /// </list>
    /// Direct construction with <see cref="InMemoryDataContext.InMemoryDataContext()"/> is unchanged
    /// and does not require this registration.
    /// </remarks>
    public static DataContextBuilder UseInMemoryContext(this DataContextBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Factory = b => new InMemoryDataContext(b);
        return builder;
    }
}
