using System.Data.Common;

namespace NextORM.Core;

/// <summary>Base class for database-backed provider sessions.</summary>
public abstract class DataSession : DataContext
{
    /// <summary>Initializes a session using the existing provider connection ownership rules.</summary>
    /// <param name="connectionString">The connection string for an owned connection, if supplied.</param>
    /// <param name="providedConnection">A caller-owned connection, if supplied.</param>
    /// <param name="optionsBuilder">The provider options.</param>
    protected DataSession(string? connectionString, DbConnection? providedConnection, DataContextBuilder optionsBuilder)
        : base(connectionString, providedConnection, optionsBuilder)
    {
    }
}
