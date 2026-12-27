using NextORM.Core;

namespace NextORM.Postgres;

/// <summary>
/// Extension methods that configure a <c>DataSessionBuilder</c> to use the driver-free
/// PostgreSQL SQL dialect (<see cref="PostgresSqlDataSession"/>): the created context plans
/// parameterized PostgreSQL statements without any ADO.NET driver and never connects.
/// </summary>
public static class PostgresSqlDataSessionOptionsBuilderExtensions
{
    /// <summary>
    /// Configures an unversioned planning-only PostgreSQL context: every supported SQL form is
    /// emitted, and no connection is ever opened.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UsePostgresSql(this DataSessionBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.SessionFactory = b => new PostgresSqlDataSession(b);

        return builder;
    }

    /// <summary>
    /// Configures a version-aware planning-only PostgreSQL context for
    /// <paramref name="serverVersion"/> (or unset when <see langword="null"/>): version-gated
    /// SQL forms are emitted only for a server version that supports them.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="serverVersion">The PostgreSQL server version, or <see langword="null"/> for unset. Immutable per context type.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    /// <exception cref="InvalidOperationException">A different version was already registered for the context type.</exception>
    public static DataSessionBuilder UsePostgresSql(this DataSessionBuilder builder, Version? serverVersion)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.SessionFactory = b => new PostgresSqlDataSession(b, serverVersion);

        return builder;
    }
}
