using NextORM.Core;

namespace NextORM.LibSql;

/// <summary>Configures the libSQL provider on a NextORM context builder.</summary>
public static class LibSqlDataContextOptionsBuilderExtensions
{
    /// <summary>
    /// Configures a routed libSQL context. Register a topology and select its default before
    /// creating the context; the host supplies the connection, so this overload takes no
    /// connection string. Direct host connection strings are used for every topology and shard;
    /// replica options in a routed or sharded context are refused by name.
    /// </summary>
    /// <param name="builder">The builder to configure.</param>
    /// <returns>The same builder, to allow chaining.</returns>
    public static DataContextBuilder UseLibSql(this DataContextBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Factory = b => new LibSqlDataContext(b);
        return builder;
    }

    /// <summary>Uses direct remote SQL, or a manually synchronized replica if Replica Path is specified.</summary>
    public static DataContextBuilder UseLibSql(this DataContextBuilder builder, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        builder.Factory = b => new LibSqlDataContext(connectionString, b);
        return builder;
    }
}
