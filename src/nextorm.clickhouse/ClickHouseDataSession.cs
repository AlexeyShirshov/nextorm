using System.Data.Common;
using ClickHouse.Driver;
using ClickHouse.Driver.ADO;
using NextORM.Core;

namespace NextORM.ClickHouse;

/// <summary>A provider session for ClickHouse.</summary>
public class ClickHouseDataSession : ClickHouseDataContext
{
    /// <inheritdoc cref="ClickHouseDataContext.ClickHouseDataContext(string, DataContextBuilder)"/>
    public ClickHouseDataSession(string connectionString, DataContextBuilder optionsBuilder)
        : base(connectionString, optionsBuilder)
    {
    }

    /// <inheritdoc cref="ClickHouseDataContext.ClickHouseDataContext(Version, string, DataContextBuilder)"/>
    public ClickHouseDataSession(Version serverVersion, string connectionString, DataContextBuilder optionsBuilder)
        : base(serverVersion, connectionString, optionsBuilder)
    {
    }

    /// <inheritdoc cref="ClickHouseDataContext.ClickHouseDataContext(DbConnection, DataContextBuilder)"/>
    public ClickHouseDataSession(DbConnection connection, DataContextBuilder optionsBuilder)
        : base(connection, optionsBuilder)
    {
    }

    /// <inheritdoc cref="ClickHouseDataContext.ClickHouseDataContext(DataContextBuilder)"/>
    public ClickHouseDataSession(DataContextBuilder optionsBuilder)
        : base(optionsBuilder)
    {
    }

    /// <inheritdoc cref="ClickHouseDataContext.ClickHouseDataContext(Version, DbConnection, DataContextBuilder)"/>
    public ClickHouseDataSession(Version serverVersion, DbConnection connection, DataContextBuilder optionsBuilder)
        : base(serverVersion, connection, optionsBuilder)
    {
    }

    /// <inheritdoc cref="ClickHouseDataContext.ClickHouseDataContext(ClickHouseClient, DataContextBuilder)"/>
    public ClickHouseDataSession(ClickHouseClient client, DataContextBuilder optionsBuilder)
        : base(client, optionsBuilder)
    {
    }

    /// <inheritdoc cref="ClickHouseDataContext.ClickHouseDataContext(ClickHouseDataSource, DataContextBuilder)"/>
    public ClickHouseDataSession(ClickHouseDataSource dataSource, DataContextBuilder optionsBuilder)
        : base(dataSource, optionsBuilder)
    {
    }
}
