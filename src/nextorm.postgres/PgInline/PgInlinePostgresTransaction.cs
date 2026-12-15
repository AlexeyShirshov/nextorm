namespace NextORM.Postgres;

/// <summary>
/// A consumer-owned local synchronous native transaction on the PgInline engine owned by one
/// <see cref="PgInlinePostgresExecutor"/>. Instances are created only by
/// <see cref="PgInlinePostgresExecutor.BeginNativeTransaction"/>; the consumer owns the outcome and
/// ends the transaction explicitly with <see cref="Commit"/> or <see cref="Rollback"/>.
/// </summary>
/// <remarks>
/// The transaction runs on the executor's single PgInline session with the provider default
/// isolation (<c>ReadCommitted</c>, not read-only), inside one engine lifetime. While it is active,
/// the supported executor operations are
/// <see cref="PgInlinePostgresExecutor.ExecuteInsertReturning{TEntity, TResult}(NextORM.Core.InsertReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/>,
/// <see cref="PgInlinePostgresExecutor.ToList{TResult}(NextORM.Core.IDataContext, NextORM.Core.QueryCommand{TResult}, PgInlinePostgresTransaction)"/>,
/// <see cref="PgInlinePostgresExecutor.ExecuteUpdateReturning{TEntity, TResult}(NextORM.Core.UpdateReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/> and
/// <see cref="PgInlinePostgresExecutor.ExecuteDeleteReturning{TEntity, TResult}(NextORM.Core.DeleteReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/>;
/// every other executor entry point refuses loudly instead of implicitly joining, auto-committing or
/// ending it. Disposing the transaction without <see cref="Commit"/> or <see cref="Rollback"/>
/// rolls it back. The handle is not thread-safe, mirroring the underlying session.
/// </remarks>
public sealed class PgInlinePostgresTransaction : IDisposable
{
    private readonly PgInlinePostgresExecutor _owner;
    private readonly global::PgInline.PgTransaction _inner;
    private bool _disposed;

    internal PgInlinePostgresTransaction(PgInlinePostgresExecutor owner, global::PgInline.PgTransaction inner)
    {
        _owner = owner;
        _inner = inner;
    }

    internal PgInlinePostgresExecutor Owner => _owner;

    internal global::PgInline.PgTransaction Inner => _inner;

    /// <summary>Whether the transaction has ended (committed, rolled back, or disposed).</summary>
    public bool IsCompleted => _disposed || _inner.IsCompleted;

    /// <summary>
    /// Commits the transaction: the work done inside it persists. After a successful commit the
    /// executor's session accepts further supported work.
    /// </summary>
    /// <exception cref="InvalidOperationException">The transaction is already completed.</exception>
    public void Commit()
    {
        ThrowIfCompleted(nameof(Commit));
        try
        {
            _inner.Commit();
        }
        finally
        {
            _owner.EndNativeTransaction(this);
        }
    }

    /// <summary>
    /// Rolls the transaction back: the work done inside it is undone. After a successful rollback
    /// the executor's session accepts further supported work.
    /// </summary>
    /// <exception cref="InvalidOperationException">The transaction is already completed.</exception>
    public void Rollback()
    {
        ThrowIfCompleted(nameof(Rollback));
        try
        {
            _inner.Rollback();
        }
        finally
        {
            _owner.EndNativeTransaction(this);
        }
    }

    /// <summary>
    /// Disposes the transaction. If it is still active it is rolled back first; after
    /// <see cref="Commit"/> or <see cref="Rollback"/> disposal only releases the handle.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
            return;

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
                    _owner.EndNativeTransaction(this);
                }
            }
        }
        finally
        {
            _inner.Dispose();
        }
    }

    private void ThrowIfCompleted(string operation)
    {
        if (IsCompleted)
            throw new InvalidOperationException(
                $"Cannot {operation.ToLowerInvariant()} the PgInline native transaction: it is already completed " +
                "(committed, rolled back or disposed). Begin a new transaction for further work.");
    }
}
