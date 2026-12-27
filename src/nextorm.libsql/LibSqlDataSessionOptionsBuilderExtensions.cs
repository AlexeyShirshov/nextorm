using NextORM.Core;

namespace NextORM.LibSql;

/// <summary>Configures the libSQL provider on a NextORM context builder.</summary>
public static class LibSqlDataSessionOptionsBuilderExtensions
{
    /// <summary>
    /// Configures a routed libSQL context. Register a topology and select its default before
    /// creating the context; the host supplies the connection, so this overload takes no
    /// connection string. Direct host connection strings are used for every topology and shard;
    /// replica options in a routed or sharded context are refused by name.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataSessionBuilder UseLibSql(this DataSessionBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.SessionFactory = b => new LibSqlDataSession(b);
        return builder;
    }

    /// <summary>Uses direct remote SQL, or a manually synchronized replica if Replica Path is specified.</summary>
    public static DataSessionBuilder UseLibSql(this DataSessionBuilder builder, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        builder.SessionFactory = b => new LibSqlDataSession(connectionString, b);
        return builder;
    }
}
