using NextORM.Core;

namespace NextORM.Postgres;

/// <summary>
/// Extension methods that configure a <c>DataSessionBuilder</c> to use embedded PostgreSQL through
/// PgInline (<see cref="PgInlineDataSession"/>), mirroring <c>UseSqlite(filepath)</c>: pass the data
/// directory and every context the builder creates plans and executes against the embedded engine.
/// </summary>
public static class PgInlineDataSessionOptionsBuilderExtensions
{
    /// <summary>
    /// Configures the builder to create PgInline contexts over the embedded PostgreSQL engine at
    /// <paramref name="dataDirectory"/> (created when missing). The created context owns the engine;
    /// disposing the context disposes it.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="dataDirectory">Path of the embedded engine's data directory.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="dataDirectory"/> is null, empty or whitespace.</exception>
    public static DataSessionBuilder UsePgInline(this DataSessionBuilder builder, string dataDirectory)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory, nameof(dataDirectory));

        builder.SessionFactory = b => new PgInlineDataSession(dataDirectory, b);

        return builder;
    }
}
