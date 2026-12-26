using System.Data.Common;
using NextORM.Core;

namespace NextORM.MariaDb;

/// <summary>A provider session for MariaDB.</summary>
public class MariaDbDataSession : MariaDbDataContext
{
    /// <summary>Creates an unversioned session that owns the connection created from the connection string.</summary>
    /// <param name="connectionString">The MariaDB connection string.</param>
    /// <param name="optionsBuilder">The provider options.</param>
    public MariaDbDataSession(string connectionString, DataContextBuilder optionsBuilder)
        : base(connectionString, optionsBuilder)
    {
    }

    /// <summary>Creates an unversioned session that borrows a caller-owned connection.</summary>
    /// <param name="connection">The caller-owned connection.</param>
    /// <param name="optionsBuilder">The provider options.</param>
    public MariaDbDataSession(DbConnection connection, DataContextBuilder optionsBuilder)
        : base(connection, optionsBuilder)
    {
    }

    /// <summary>Creates a session using the connection supplied by the default configured topology.</summary>
    /// <param name="optionsBuilder">The provider options, including routing and a default topology.</param>
    public MariaDbDataSession(DataContextBuilder optionsBuilder)
        : base(optionsBuilder)
    {
    }

    /// <summary>Creates a version-aware session that owns the connection created from the connection string.</summary>
    /// <param name="connectionString">The MariaDB connection string.</param>
    /// <param name="optionsBuilder">The provider options.</param>
    /// <param name="serverVersion">The server version, or <see langword="null"/> for an unversioned session.</param>
    public MariaDbDataSession(string connectionString, DataContextBuilder optionsBuilder, Version? serverVersion)
        : base(connectionString, optionsBuilder, serverVersion)
    {
    }

    /// <summary>Creates a version-aware session that borrows a caller-owned connection.</summary>
    /// <param name="connection">The caller-owned connection.</param>
    /// <param name="optionsBuilder">The provider options.</param>
    /// <param name="serverVersion">The server version, or <see langword="null"/> for an unversioned session.</param>
    public MariaDbDataSession(DbConnection connection, DataContextBuilder optionsBuilder, Version? serverVersion)
        : base(connection, optionsBuilder, serverVersion)
    {
    }
}
