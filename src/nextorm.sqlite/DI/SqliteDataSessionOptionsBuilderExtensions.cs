using System.Data.Common;
using NextORM.Core;

namespace NextORM.Sqlite;

/// <summary>
/// Extension methods that configure a <c>DataSessionBuilder</c> to use SQLite.
/// </summary>
public static class SqliteDataSessionOptionsBuilderExtensions
{
    /// <summary>Configures a SQLite session to use the connection supplied by the default topology.</summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder.</returns>
    public static DataSessionBuilder UseSqliteSession(this DataSessionBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.SessionFactory = b => new SqliteDataSession(b);
        return builder;
    }

    /// <summary>Configures a SQLite session to own a connection to a database file.</summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="filepath">The database file path.</param>
    /// <returns>The same builder.</returns>
    public static DataSessionBuilder UseSqliteSession(this DataSessionBuilder builder, string filepath)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrEmpty(filepath);

#if DEBUG
        if (!File.Exists(filepath))
            throw new ArgumentException($"File '{filepath}' does not exist", nameof(filepath));
#endif

        builder.SessionFactory = b => new SqliteDataSession($"Data Source='{filepath}'", b);
        return builder;
    }

    /// <summary>Configures a SQLite session to borrow the caller's connection.</summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connection">The connection, which remains owned by the caller.</param>
    /// <returns>The same builder.</returns>
    public static DataSessionBuilder UseSqliteSession(this DataSessionBuilder builder, DbConnection connection)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(connection);
        builder.SessionFactory = b => new SqliteDataSession(connection, b);
        return builder;
    }

    /// <summary>
    /// Configures a routed SQLite context. Register a topology and select its default before creating the
    /// context; the host supplies the connection, so this overload takes no connection string.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseSqlite(this DataSessionBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.SessionFactory = (b) => new SqliteDataSession(b);

        return builder;
    }

    /// <summary>
    /// Configures the builder to create SQLite contexts over the database file at
    /// <paramref name="filepath"/> (opened with <c>Data Source='{filepath}'</c>).
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="filepath">Path to the SQLite database file.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseSqlite(this DataSessionBuilder builder, string filepath)
    {
        ArgumentException.ThrowIfNullOrEmpty(filepath);

#if DEBUG
        if (!File.Exists(filepath))
            throw new ArgumentException($"File '{filepath}' does not exist");
#endif

        builder.SessionFactory = (b) => new SqliteDataSession($"Data Source='{filepath}'", b);
        return builder;
    }
    /// <summary>
    /// Configures the builder to create SQLite contexts over the caller-supplied
    /// <paramref name="connection"/>.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <param name="connection">An already-created connection owned by the caller.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseSqlite(this DataSessionBuilder builder, DbConnection connection)
    {
        builder.SessionFactory = (b) => new SqliteDataSession(connection, b);

        return builder;
    }
}
