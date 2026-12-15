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
/// ending it. The transaction also supports one named savepoint: <see cref="CreateSavepoint"/>
/// records it, <see cref="RollbackToSavepoint"/> undoes only the work done after it, and
/// <see cref="ReleaseSavepoint"/> (before any rollback-to) removes it without undoing or committing
/// anything, leaving the transaction active. Disposing the transaction without <see cref="Commit"/> or <see cref="Rollback"/>
/// rolls it back. The handle is not thread-safe, mirroring the underlying session.
/// </remarks>
public sealed class PgInlinePostgresTransaction : IDisposable
{
    private readonly PgInlinePostgresExecutor _owner;
    private readonly global::PgInline.PgTransaction _inner;
    private bool _disposed;
    private string? _savepointName;
    private bool _savepointRolledBack;
    private bool _savepointReleased;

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
        ThrowIfCompleted("commit");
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
        ThrowIfCompleted("roll back");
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
    /// Creates the one named savepoint this transaction supports, at the current point of the
    /// work done inside it. A later <see cref="RollbackToSavepoint"/> undoes only the work done
    /// after this savepoint; the work done before it stays, and the transaction stays active.
    /// </summary>
    /// <param name="name">
    /// The savepoint name: 1–63 characters, starting with a letter or underscore and followed by
    /// letters, digits, underscores or dollar signs. The same name must be passed to
    /// <see cref="RollbackToSavepoint"/> to roll back to this savepoint.
    /// </param>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is <see langword="null"/>, empty, whitespace, or not a valid
    /// savepoint name (see <paramref name="name"/>).
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The transaction is already completed, or a savepoint was already created in this
    /// transaction (only one savepoint is supported per transaction, even after it is
    /// released or rolled back to).
    /// </exception>
    public void CreateSavepoint(string name)
    {
        ValidateSavepointName(name);
        ThrowIfCompleted("create a savepoint in");

        if (_savepointName is not null)
            throw new InvalidOperationException(
                $"Cannot create savepoint '{name}': the PgInline native transaction already has the " +
                $"savepoint '{_savepointName}' created; only one savepoint is supported in a transaction, " +
                "even after releasing it or rolling back to it.");

        _inner.Savepoint(name);
        _savepointName = name;
    }

    /// <summary>
    /// Rolls the transaction back to the savepoint created by <see cref="CreateSavepoint"/>:
    /// the work done after the savepoint is undone, the work done before it stays, and the
    /// transaction remains active — it does not commit or end the transaction. A subsequent
    /// <see cref="Commit"/> persists only the work done before the savepoint;
    /// <see cref="Rollback"/> (or disposing the handle) still undoes the whole transaction.
    /// </summary>
    /// <param name="name">The exact name passed to <see cref="CreateSavepoint"/>.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is <see langword="null"/>, empty, whitespace, or not a valid
    /// savepoint name.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The transaction is already completed, no savepoint was created in it, <paramref name="name"/>
    /// does not match the created savepoint, the savepoint was already released, or the transaction
    /// was already rolled back to its savepoint (a repeated rollback-to is not supported).
    /// </exception>
    public void RollbackToSavepoint(string name)
    {
        ValidateSavepointName(name);
        ThrowIfCompleted("roll back to a savepoint in");

        if (_savepointName is null)
            throw new InvalidOperationException(
                $"Cannot roll back to savepoint '{name}': the PgInline native transaction has no " +
                "savepoint created; call CreateSavepoint(name) before rolling back to it.");

        if (!string.Equals(name, _savepointName, StringComparison.Ordinal))
            throw new InvalidOperationException(
                $"Cannot roll back to savepoint '{name}': it does not match the savepoint " +
                $"'{_savepointName}' created in this transaction (unknown savepoint name); " +
                "pass the exact name given to CreateSavepoint.");

        if (_savepointReleased)
            throw new InvalidOperationException(
                $"Cannot roll back to savepoint '{name}': the savepoint was already released and " +
                "no longer exists for a rollback-to; a released savepoint cannot be rolled back to. " +
                "Commit or roll the transaction back instead.");

        if (_savepointRolledBack)
            throw new InvalidOperationException(
                $"Cannot roll back to savepoint '{name}': the transaction was already rolled back " +
                "to this savepoint; a repeated rollback-to is not supported in this slice. " +
                "Commit or roll the transaction back instead.");

        _inner.RollbackTo(_savepointName);
        _savepointRolledBack = true;
    }

    /// <summary>
    /// Releases the savepoint created by <see cref="CreateSavepoint"/> before any
    /// <see cref="RollbackToSavepoint"/>: the savepoint is removed, so it can no longer be
    /// rolled back to or released again, but the work done before and after it stays in the
    /// still-active transaction — releasing neither commits nor ends the transaction. A later
    /// <see cref="Commit"/> persists all of that work, a further one discards it, and more work
    /// can be done inside the transaction after the release. Releasing does not allow creating
    /// another savepoint in the same transaction (only one creation per transaction is supported).
    /// </summary>
    /// <param name="name">The exact name passed to <see cref="CreateSavepoint"/>.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is <see langword="null"/>, empty, whitespace, or not a valid
    /// savepoint name.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The transaction is already completed, no savepoint was created in it, <paramref name="name"/>
    /// does not match the created savepoint, the transaction was already rolled back to its
    /// savepoint (releasing after a rollback-to is not supported), or the savepoint was already
    /// released (a repeated release is not supported).
    /// </exception>
    public void ReleaseSavepoint(string name)
    {
        ValidateSavepointName(name);
        ThrowIfCompleted("release a savepoint in");

        if (_savepointName is null)
            throw new InvalidOperationException(
                $"Cannot release savepoint '{name}': the PgInline native transaction has no " +
                "savepoint created; call CreateSavepoint(name) before releasing it.");

        if (!string.Equals(name, _savepointName, StringComparison.Ordinal))
            throw new InvalidOperationException(
                $"Cannot release savepoint '{name}': it does not match the savepoint " +
                $"'{_savepointName}' created in this transaction (unknown savepoint name); " +
                "pass the exact name given to CreateSavepoint.");

        if (_savepointRolledBack)
            throw new InvalidOperationException(
                $"Cannot release savepoint '{name}': the transaction was already rolled back " +
                "to this savepoint; releasing a savepoint after a rollback-to is not supported " +
                "in this slice. Commit or roll the transaction back instead.");

        if (_savepointReleased)
            throw new InvalidOperationException(
                $"Cannot release savepoint '{name}': the savepoint was already released; " +
                "a repeated release is not supported. Commit or roll the transaction back instead.");

        _inner.Release(_savepointName);
        _savepointReleased = true;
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
                $"Cannot {operation} the PgInline native transaction: it is already completed " +
                "(committed, rolled back or disposed). Begin a new transaction for further work.");
    }

    private static void ValidateSavepointName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var valid = name.Length is >= 1 and <= 63
            && (char.IsLetter(name[0]) || name[0] == '_')
            && name.All(static c => char.IsLetterOrDigit(c) || c is '_' or '$');
        if (!valid)
            throw new ArgumentException(
                $"The savepoint name '{name}' is invalid: use 1–63 characters starting with a letter " +
                "or underscore, followed by letters, digits, underscores or dollar signs.",
                nameof(name));
    }
}
