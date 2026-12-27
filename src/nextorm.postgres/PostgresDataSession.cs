using System.Data.Common;
using NextORM.Core;

namespace NextORM.Postgres;

/// <summary>A provider session for PostgreSQL.</summary>
public class PostgresDataSession : PostgresDataContext
{
    /// <inheritdoc cref="PostgresDataContext.PostgresDataContext(string, DataContextBuilder)"/>
    public PostgresDataSession(string connectionString, DataContextBuilder optionsBuilder)
        : base(connectionString, optionsBuilder)
    {
    }

    /// <inheritdoc cref="PostgresDataContext.PostgresDataContext(DbConnection, DataContextBuilder)"/>
    public PostgresDataSession(DbConnection connection, DataContextBuilder optionsBuilder)
        : base(connection, optionsBuilder)
    {
    }

    /// <inheritdoc cref="PostgresDataContext.PostgresDataContext(DataContextBuilder)"/>
    public PostgresDataSession(DataContextBuilder optionsBuilder)
        : base(optionsBuilder)
    {
    }

    /// <inheritdoc cref="PostgresDataContext.PostgresDataContext(string, DataContextBuilder, Version)"/>
    public PostgresDataSession(string connectionString, DataContextBuilder optionsBuilder, Version? serverVersion)
        : base(connectionString, optionsBuilder, serverVersion)
    {
    }

    /// <inheritdoc cref="PostgresDataContext.PostgresDataContext(DbConnection, DataContextBuilder, Version)"/>
    public PostgresDataSession(DbConnection connection, DataContextBuilder optionsBuilder, Version? serverVersion)
        : base(connection, optionsBuilder, serverVersion)
    {
    }
}
