using System.Data.Common;
using ClickHouse.Driver;
using ClickHouse.Driver.ADO;
using NextORM.Core;

namespace NextORM.ClickHouse;

/// <summary>
/// Extension methods that configure a <c>DataSessionBuilder</c> to use ClickHouse.
/// </summary>
public static class ClickHouseDataSessionOptionsBuilderExtensions
{
    /// <summary>
    /// Configures a routed ClickHouse session. Register a topology and select its default before creating
    /// the session; the host supplies the connection, so this overload takes no connection string.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseClickHouseSession(this DataSessionBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.SessionFactory = (b) => new ClickHouseDataSession(b);

        return builder;
    }

    /// <summary>
    /// Configures the builder to create ClickHouse sessions that own a connection built from
    /// <paramref name="connectionString"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connectionString">The ClickHouse connection string.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseClickHouseSession(this DataSessionBuilder builder, string connectionString)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        builder.SessionFactory = (b) => new ClickHouseDataSession(connectionString, b);

        return builder;
    }
    /// <summary>
    /// Configures the builder to create ClickHouse sessions over the caller-supplied
    /// <paramref name="connection"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connection">An already-created connection owned by the caller.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseClickHouseSession(this DataSessionBuilder builder, DbConnection connection)
    {
        builder.SessionFactory = (b) => new ClickHouseDataSession(connection, b);

        return builder;
    }

    /// <summary>
    /// Configures the builder to create ClickHouse sessions over the caller-supplied
    /// <paramref name="client"/>. The caller keeps ownership: the session never disposes the client, and
    /// its own connection is built from a copy of the client's settings.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="client">An already-created client owned by the caller.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
    public static DataSessionBuilder UseClickHouseSession(this DataSessionBuilder builder, ClickHouseClient client)
    {
        ArgumentNullException.ThrowIfNull(client);

        builder.SessionFactory = (b) => new ClickHouseDataSession(client, b);

        return builder;
    }

    /// <summary>
    /// Configures the builder to create ClickHouse sessions over the caller-supplied
    /// <paramref name="dataSource"/>. The caller keeps ownership: the session never disposes the data
    /// source or its pooled client, and its own connection is built from a copy of the data source's
    /// settings.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="dataSource">An already-created data source owned by the caller.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dataSource"/> is <see langword="null"/>.</exception>
    public static DataSessionBuilder UseClickHouseSession(this DataSessionBuilder builder, ClickHouseDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);

        builder.SessionFactory = (b) => new ClickHouseDataSession(dataSource, b);

        return builder;
    }

    /// <summary>
    /// Configures a routed ClickHouse context. Register a topology and select its default before creating
    /// the context; the host supplies the connection, so this overload takes no connection string.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseClickHouse(this DataSessionBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.SessionFactory = (b) => new ClickHouseDataSession(b);

        return builder;
    }

    /// <summary>
    /// Configures the builder to create ClickHouse contexts that own a connection built from
    /// <paramref name="connectionString"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connectionString">The ClickHouse connection string.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseClickHouse(this DataSessionBuilder builder, string connectionString)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);

        builder.SessionFactory = (b) => new ClickHouseDataSession(connectionString, b);

        return builder;
    }
    /// <summary>
    /// Configures the builder to create ClickHouse contexts over the caller-supplied
    /// <paramref name="connection"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connection">An already-created connection owned by the caller.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseClickHouse(this DataSessionBuilder builder, DbConnection connection)
    {
        builder.SessionFactory = (b) => new ClickHouseDataSession(connection, b);

        return builder;
    }

    /// <summary>
    /// Configures the builder to create ClickHouse contexts over the caller-supplied
    /// <paramref name="client"/>. The caller keeps ownership: the context never disposes the client, and
    /// its own connection is built from a copy of the client's settings.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="client">An already-created client owned by the caller.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
    public static DataSessionBuilder UseClickHouse(this DataSessionBuilder builder, ClickHouseClient client)
    {
        ArgumentNullException.ThrowIfNull(client);

        builder.SessionFactory = (b) => new ClickHouseDataSession(client, b);

        return builder;
    }

    /// <summary>
    /// Configures the builder to create ClickHouse contexts over the caller-supplied
    /// <paramref name="dataSource"/>. The caller keeps ownership: the context never disposes the data
    /// source or its pooled client, and its own connection is built from a copy of the data source's
    /// settings.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="dataSource">An already-created data source owned by the caller.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dataSource"/> is <see langword="null"/>.</exception>
    public static DataSessionBuilder UseClickHouse(this DataSessionBuilder builder, ClickHouseDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);

        builder.SessionFactory = (b) => new ClickHouseDataSession(dataSource, b);

        return builder;
    }
}
