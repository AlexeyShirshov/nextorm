using NextORM.Core;

namespace NextORM.LibSql;

/// <summary>Configures the libSQL provider on a NextORM context builder.</summary>
public static class LibSqlDataContextOptionsBuilderExtensions
{
    /// <summary>Uses direct remote SQL, or a manually synchronized replica if Replica Path is specified.</summary>
    public static DataContextBuilder UseLibSql(this DataContextBuilder builder, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        builder.Factory = b => new LibSqlDataContext(connectionString, b);
        return builder;
    }
}
