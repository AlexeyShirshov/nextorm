using System.Data;
using System.Data.Common;
using Turso;

namespace NextORM.LibSql;

// Turso 0.8.3 keeps exposing Connection after completion. NextORM uses a null connection to
// detach a completed transaction before binding the next command.
internal sealed class LibSqlTransaction(TursoConnection connection, IsolationLevel isolationLevel)
    : TursoTransaction(connection, isolationLevel)
{
    private bool _completed;

    protected override DbConnection? DbConnection => _completed ? null : base.DbConnection;

    public override void Commit()
    {
        base.Commit();
        _completed = true;
    }

    public override void Rollback()
    {
        try { base.Rollback(); }
        finally { _completed = true; }
    }

    protected override void Dispose(bool disposing)
    {
        try { base.Dispose(disposing); }
        finally { _completed = true; }
    }

    internal static DbTransaction Begin(TursoConnection connection, IsolationLevel isolationLevel)
    {
        if (connection.State != ConnectionState.Open)
            throw new InvalidOperationException("The libSQL connection is not open.");
        return new LibSqlTransaction(connection, isolationLevel);
    }
}
