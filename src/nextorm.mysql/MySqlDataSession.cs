using System.Data.Common;
using NextORM.Core;

namespace NextORM.MySql;

/// <summary>A provider session for MySQL.</summary>
public class MySqlDataSession : MySqlDataContext
{
    /// <summary>Creates a session that owns the connection created from the connection string.</summary>
    /// <param name="connectionString">The MySQL connection string.</param>
    /// <param name="optionsBuilder">The provider options.</param>
    public MySqlDataSession(string connectionString, DataContextBuilder optionsBuilder)
        : base(connectionString, optionsBuilder)
    {
    }

    /// <summary>Creates a session that borrows a caller-owned connection.</summary>
    /// <param name="connection">The caller-owned connection.</param>
    /// <param name="optionsBuilder">The provider options.</param>
    public MySqlDataSession(DbConnection connection, DataContextBuilder optionsBuilder)
        : base(connection, optionsBuilder)
    {
    }

    /// <summary>Creates a session using the connection supplied by the default configured topology.</summary>
    /// <param name="optionsBuilder">The provider options, including routing and a default topology.</param>
    public MySqlDataSession(DataContextBuilder optionsBuilder)
        : base(optionsBuilder)
    {
    }
}
