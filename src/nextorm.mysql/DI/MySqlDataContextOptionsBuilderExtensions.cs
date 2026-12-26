using System.Data.Common;
using NextORM.Core;

namespace NextORM.MySql;

/// <summary>
/// Extension methods that configure a <c>DataContextBuilder</c> to use MySQL.
/// </summary>
public static class MySqlDataContextOptionsBuilderExtensions
{
    /// <summary>
    /// Configures a routed MySQL session. Register a topology and select its default before creating the
    /// session; the host supplies the connection, so this overload takes no connection string.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataContextBuilder UseMySqlSession(this DataContextBuilder builder)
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
    public static DataContextBuilder UseMySqlSession(this DataContextBuilder builder, string connectionString)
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
    public static DataContextBuilder UseMySqlSession(this DataContextBuilder builder, DbConnection connection)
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
    public static DataContextBuilder UseMySql(this DataContextBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Factory = (b) => new MySqlDataContext(b);

        return builder;
    }

    /// <summary>
    /// Configures the builder to create MySQL contexts that own a connection built from
    /// <paramref name="connectionString"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connectionString">The MySQL connection string.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataContextBuilder UseMySql(this DataContextBuilder builder, string connectionString)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        builder.Factory = (b) => new MySqlDataContext(connectionString, b);

        return builder;
    }
    /// <summary>
    /// Configures the builder to create MySQL contexts over the caller-supplied
    /// <paramref name="connection"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connection">An already-created connection owned by the caller.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataContextBuilder UseMySql(this DataContextBuilder builder, DbConnection connection)
    {
        builder.Factory = (b) => new MySqlDataContext(connection, b);

        return builder;
    }
}
