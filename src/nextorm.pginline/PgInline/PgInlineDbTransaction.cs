using System.Data;
using System.Data.Common;

namespace NextORM.Postgres;

/// <summary>
/// ADO.NET transaction over one native PgInline transaction on the engine session owned by a
/// <see cref="PgInlineDataContext"/>. Produced by <see cref="PgInlineDbConnection"/> when the
/// context transaction manager begins a transaction; savepoints are issued by the context as
/// ordinary commands enlisted in this transaction.
/// </summary>
internal sealed class PgInlineDbTransaction : DbTransaction
{
    private readonly PgInlineDbConnection _connection;
    private readonly global::PgInline.PgTransaction _inner;
    private bool _disposed;

    internal PgInlineDbTransaction(PgInlineDbConnection connection, global::PgInline.PgTransaction inner)
    {
        _connection = connection;
        _inner = inner;
    }

    /// <summary>The native PgInline transaction behind this facade.</summary>
    internal global::PgInline.PgTransaction Inner => _inner;

    /// <summary>The facade connection that begun this transaction.</summary>
    internal PgInlineDbConnection OwnerConnection => _connection;

    /// <summary>Whether the transaction has ended (committed, rolled back, or disposed).</summary>
    internal bool IsCompleted => _disposed || _inner.IsCompleted;

    /// <inheritdoc/>
    protected override DbConnection? DbConnection => IsCompleted ? null : _connection;

    /// <inheritdoc/>
    public override IsolationLevel IsolationLevel => _inner.IsolationLevel switch
    {
        global::PgInline.PgIsolationLevel.Serializable => IsolationLevel.Serializable,
        global::PgInline.PgIsolationLevel.RepeatableRead => IsolationLevel.RepeatableRead,
        global::PgInline.PgIsolationLevel.ReadUncommitted => IsolationLevel.ReadUncommitted,
        _ => IsolationLevel.ReadCommitted,
    };

    /// <inheritdoc/>
    public override void Save(string savepointName)
    {
        ThrowIfCompleted("create a savepoint in");
        _inner.Savepoint(savepointName);
    }

    /// <inheritdoc/>
    public override Task SaveAsync(string savepointName, CancellationToken cancellationToken)
    {
        ThrowIfCompleted("create a savepoint in");
        return _inner.SavepointAsync(savepointName, cancellationToken);
    }

    /// <inheritdoc/>
    public override void Rollback(string savepointName)
    {
        ThrowIfCompleted("roll back to a savepoint in");
        _inner.RollbackTo(savepointName);
    }

    /// <inheritdoc/>
    public override Task RollbackAsync(string savepointName, CancellationToken cancellationToken)
    {
        ThrowIfCompleted("roll back to a savepoint in");
        return _inner.RollbackToAsync(savepointName, cancellationToken);
    }

    /// <inheritdoc/>
    public override void Release(string savepointName)
    {
        ThrowIfCompleted("release a savepoint in");
        _inner.Release(savepointName);
    }

    /// <inheritdoc/>
    public override Task ReleaseAsync(string savepointName, CancellationToken cancellationToken)
    {
        ThrowIfCompleted("release a savepoint in");
        return _inner.ReleaseAsync(savepointName, cancellationToken);
    }

    /// <inheritdoc/>
    public override void Commit()
    {
        ThrowIfCompleted("commit");
        try
        {
            _inner.Commit();
        }
        finally
        {
            _connection.EndTransaction(this);
        }
    }

    /// <inheritdoc/>
    public override async Task CommitAsync(CancellationToken cancellationToken)
    {
        ThrowIfCompleted("commit");
        try
        {
            await _inner.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _connection.EndTransaction(this);
        }
    }

    /// <inheritdoc/>
    public override void Rollback()
    {
        ThrowIfCompleted("roll back");
        try
        {
            _inner.Rollback();
        }
        finally
        {
            _connection.EndTransaction(this);
        }
    }

    /// <inheritdoc/>
    public override async Task RollbackAsync(CancellationToken cancellationToken)
    {
        ThrowIfCompleted("roll back");
        try
        {
            await _inner.RollbackAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _connection.EndTransaction(this);
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            try
            {
                if (!_inner.IsCompleted)
                {
                    try
                    {
                        _inner.Rollback();
                    }
                    finally
                    {
                        _connection.EndTransaction(this);
                    }
                }
            }
            finally
            {
                _inner.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    internal void ThrowIfCompleted(string operation)
    {
        if (IsCompleted)
            throw new InvalidOperationException(
                $"Cannot {operation} the PgInline transaction: it is already completed " +
                "(committed, rolled back or disposed). Begin a new transaction for further work.");
    }
}
