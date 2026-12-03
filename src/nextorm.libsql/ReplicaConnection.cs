using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using NextORM.Core;
using Turso;

namespace NextORM.LibSql;

// Keeps both lifetimes within the context-owned connection. Commands (and therefore parameters)
// come directly from the driver's connected replica, never from this adapter.
internal sealed class ReplicaConnection(TursoSyncDatabaseOptions options) : DbConnection, IExecutionConnectionAdapter
{
    private TursoConnection? _connection;
    private TursoSyncDatabase? _owner;
    private bool _disposed;

    internal TursoSyncDatabase Owner => _owner ?? throw new InvalidOperationException("Replica is not open.");
    private TursoConnection Connection => _connection ?? throw new InvalidOperationException("Replica is not open.");

    DbConnection IExecutionConnectionAdapter.ExecutionConnection => Connection;

    [AllowNull]
    public override string ConnectionString
    {
        get => string.Empty;
        set => throw new NotSupportedException("Replica options are fixed at construction.");
    }

    public override string Database => Connection.Database;
    public override string DataSource => Connection.DataSource;
    public override string ServerVersion => Connection.ServerVersion;
    public override ConnectionState State => _connection?.State ?? ConnectionState.Closed;

    public override void Open() => OpenAsync(CancellationToken.None).GetAwaiter().GetResult();

    public override async Task OpenAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (State == ConnectionState.Open)
            return;

        var owner = await TursoSyncDatabase.CreateAsync(options, cancellationToken).ConfigureAwait(false);
        try
        {
            _connection = await owner.ConnectAsync(cancellationToken).ConfigureAwait(false);
            _owner = owner;
        }
        catch
        {
            try { await owner.DisposeAsync().ConfigureAwait(false); }
            catch (Exception cleanup) when (cleanup is not OutOfMemoryException)
            {
                // The original open failure carries the driver's transport/protocol details.
            }
            throw;
        }
    }

    public override void Close() => CloseAsync().GetAwaiter().GetResult();

    public override async Task CloseAsync()
    {
        var connection = _connection;
        var owner = _owner;
        _connection = null;
        _owner = null;
        try
        {
            if (connection is not null)
                await connection.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            if (owner is not null)
                await owner.DisposeAsync().ConfigureAwait(false);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            Close();
        }
        base.Dispose(disposing);
    }

    public override void ChangeDatabase(string databaseName) => Connection.ChangeDatabase(databaseName);
    protected override DbCommand CreateDbCommand() => Connection.CreateCommand();
    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel)
        => LibSqlTransaction.Begin(Connection, isolationLevel);

}
