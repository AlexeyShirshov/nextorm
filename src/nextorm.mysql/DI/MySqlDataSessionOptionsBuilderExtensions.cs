using System.Data.Common;
using NextORM.Core;

namespace NextORM.MySql;

/// <summary>
/// Extension methods that configure a <c>DataSessionBuilder</c> to use MySQL.
/// </summary>
public static class MySqlDataSessionOptionsBuilderExtensions
{
    /// <summary>
    /// Configures a routed MySQL session. Register a topology and select its default before creating the
    /// session; the host supplies the connection, so this overload takes no connection string.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseMySqlSession(this DataSessionBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.SessionFactory = (b) => new MySqlDataSession(b);

        return builder;
    }

    /// <summary>
    /// Configures the builder to create MySQL sessions that own a connection built from
    /// <paramref name="connectionString"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connectionString">The MySQL connection string.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseMySqlSession(this DataSessionBuilder builder, string connectionString)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        builder.SessionFactory = (b) => new MySqlDataSession(connectionString, b);

        return builder;
    }
    /// <summary>
    /// Configures the builder to create MySQL sessions over the caller-supplied
    /// <paramref name="connection"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connection">An already-created connection owned by the caller.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseMySqlSession(this DataSessionBuilder builder, DbConnection connection)
    {
        builder.SessionFactory = (b) => new MySqlDataSession(connection, b);

        return builder;
    }

    /// <summary>
    /// Configures a routed MySQL context. Register a topology and select its default before creating the
    /// context; the host supplies the connection, so this overload takes no connection string.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseMySql(this DataSessionBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.SessionFactory = (b) => new MySqlDataSession(b);

        return builder;
    }

    /// <summary>
    /// Configures the builder to create MySQL contexts that own a connection built from
    /// <paramref name="connectionString"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connectionString">The MySQL connection string.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseMySql(this DataSessionBuilder builder, string connectionString)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        builder.SessionFactory = (b) => new MySqlDataSession(connectionString, b);

        return builder;
    }
    /// <summary>
    /// Configures the builder to create MySQL contexts over the caller-supplied
    /// <paramref name="connection"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connection">An already-created connection owned by the caller.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseMySql(this DataSessionBuilder builder, DbConnection connection)
    {
        builder.SessionFactory = (b) => new MySqlDataSession(connection, b);

        return builder;
    }
}
