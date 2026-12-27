using System.Data.Common;
using NextORM.Core;

namespace NextORM.SqlServer;

/// <summary>A provider session for SQL Server.</summary>
public class SqlServerDataSession : SqlServerDataContext
{
    /// <inheritdoc cref="SqlServerDataContext.SqlServerDataContext(string, DataContextBuilder)"/>
    public SqlServerDataSession(string connectionString, DataContextBuilder optionsBuilder)
        : base(connectionString, optionsBuilder)
    {
    }

    /// <inheritdoc cref="SqlServerDataContext.SqlServerDataContext(DbConnection, DataContextBuilder)"/>
    public SqlServerDataSession(DbConnection connection, DataContextBuilder optionsBuilder)
        : base(connection, optionsBuilder)
    {
    }

    /// <inheritdoc cref="SqlServerDataContext.SqlServerDataContext(DataContextBuilder)"/>
    public SqlServerDataSession(DataContextBuilder optionsBuilder)
        : base(optionsBuilder)
    {
    }

    /// <inheritdoc cref="SqlServerDataContext.SqlServerDataContext(Version, string)"/>
    public SqlServerDataSession(Version serverVersion, string connectionString)
        : base(serverVersion, connectionString)
    {
    }

    /// <inheritdoc cref="SqlServerDataContext.SqlServerDataContext(Version, string, SqlServerVectorSearchSyntax)"/>
    public SqlServerDataSession(
        Version serverVersion,
        string connectionString,
        SqlServerVectorSearchSyntax vectorSearchSyntax)
        : base(serverVersion, connectionString, vectorSearchSyntax)
    {
    }

    /// <inheritdoc cref="SqlServerDataContext.SqlServerDataContext(Version, DbConnection)"/>
    public SqlServerDataSession(Version serverVersion, DbConnection connection)
        : base(serverVersion, connection)
    {
    }

    /// <inheritdoc cref="SqlServerDataContext.SqlServerDataContext(Version, DbConnection, SqlServerVectorSearchSyntax)"/>
    public SqlServerDataSession(
        Version serverVersion,
        DbConnection connection,
        SqlServerVectorSearchSyntax vectorSearchSyntax)
        : base(serverVersion, connection, vectorSearchSyntax)
    {
    }

    /// <inheritdoc cref="SqlServerDataContext.SqlServerDataContext(SqlServerEngineEdition, string)"/>
    public SqlServerDataSession(SqlServerEngineEdition engineEdition, string connectionString)
        : base(engineEdition, connectionString)
    {
    }

    /// <inheritdoc cref="SqlServerDataContext.SqlServerDataContext(SqlServerEngineEdition, DbConnection)"/>
    public SqlServerDataSession(SqlServerEngineEdition engineEdition, DbConnection connection)
        : base(engineEdition, connection)
    {
    }

    /// <inheritdoc cref="SqlServerDataContext.SqlServerDataContext(Version, SqlServerEngineEdition, string)"/>
    public SqlServerDataSession(Version serverVersion, SqlServerEngineEdition engineEdition, string connectionString)
        : base(serverVersion, engineEdition, connectionString)
    {
    }

    /// <inheritdoc cref="SqlServerDataContext.SqlServerDataContext(Version, SqlServerEngineEdition, DbConnection)"/>
    public SqlServerDataSession(Version serverVersion, SqlServerEngineEdition engineEdition, DbConnection connection)
        : base(serverVersion, engineEdition, connection)
    {
    }
    internal SqlServerDataSession(
        string? connectionString, DbConnection? connection, DataContextBuilder optionsBuilder,
        Version serverVersion, SqlServerEngineEdition? engineEdition, SqlServerVectorSearchSyntax vectorSearchSyntax)
        : base(connectionString, connection, optionsBuilder, serverVersion, engineEdition, vectorSearchSyntax)
    {
    }
}
