using System.Data.Common;
using NextORM.Core;

namespace NextORM.Sqlite;

/// <summary>A provider session for SQLite.</summary>
public class SqliteDataSession : SqliteDataContext
{
    /// <summary>Creates a session that owns the connection opened from the connection string.</summary>
    /// <param name="connectionString">The SQLite connection string.</param>
    /// <param name="optionsBuilder">The provider options.</param>
    public SqliteDataSession(string connectionString, DataContextBuilder optionsBuilder)
        : base(connectionString, optionsBuilder)
    {
    }

    /// <summary>Creates a session that borrows a caller-owned connection.</summary>
    /// <param name="connection">The caller-owned connection.</param>
    /// <param name="optionsBuilder">The provider options.</param>
    public SqliteDataSession(DbConnection connection, DataContextBuilder optionsBuilder)
        : base(connection, optionsBuilder)
    {
    }

    /// <summary>Creates a session using the connection supplied by the default configured topology.</summary>
    /// <param name="optionsBuilder">The provider options, including routing and a default topology.</param>
    public SqliteDataSession(DataContextBuilder optionsBuilder)
        : base(optionsBuilder)
    {
    }
}
