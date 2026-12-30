using System.Data.Common;
using NextORM.Core;

namespace NextORM.Postgres;

/// <summary>
/// Extension methods that configure a <c>DataSessionBuilder</c> to use PostgreSQL.
/// </summary>
public static class PostgresDataSessionOptionsBuilderExtensions
{
    /// <summary>
    /// Configures a routed PostgreSQL session. Register a topology and select its default before creating
    /// the session; the host supplies the connection, so this overload takes no connection string.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UsePostgresSession(this DataSessionBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.SessionFactory = (b) => new PostgresDataSession(b);

        return builder;
    }

    /// <summary>
    /// Configures the builder to create PostgreSQL sessions that own a connection built from
    /// <paramref name="connectionString"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connectionString">The PostgreSQL connection string.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UsePostgresSession(this DataSessionBuilder builder, string connectionString)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        builder.SessionFactory = (b) => new PostgresDataSession(connectionString, b);

        return builder;
    }
    /// <summary>
    /// Configures the builder to create PostgreSQL sessions over the caller-supplied
    /// <paramref name="connection"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connection">An already-created connection owned by the caller.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UsePostgresSession(this DataSessionBuilder builder, DbConnection connection)
    {
        builder.SessionFactory = (b) => new PostgresDataSession(connection, b);

        return builder;
    }

    /// <summary>
    /// Configures a routed PostgreSQL context. Register a topology and select its default before creating
    /// the context; the host supplies the connection, so this overload takes no connection string.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UsePostgres(this DataSessionBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.SessionFactory = (b) => new PostgresDataSession(b);

        return builder;
    }

    /// <summary>
    /// Configures the builder to create PostgreSQL contexts that own a connection built from
    /// <paramref name="connectionString"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connectionString">The PostgreSQL connection string.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UsePostgres(this DataSessionBuilder builder, string connectionString)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        builder.SessionFactory = (b) => new PostgresDataSession(connectionString, b);

        return builder;
    }
    /// <summary>
    /// Configures the builder to create PostgreSQL contexts over the caller-supplied
    /// <paramref name="connection"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connection">An already-created connection owned by the caller.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UsePostgres(this DataSessionBuilder builder, DbConnection connection)
    {
        builder.SessionFactory = (b) => new PostgresDataSession(connection, b);

        return builder;
    }
}
