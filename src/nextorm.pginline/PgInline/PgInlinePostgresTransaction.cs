namespace NextORM.Postgres;

/// <summary>
/// A consumer-owned local native transaction on the PgInline engine owned by one
/// <see cref="PgInlinePostgresExecutor"/>. Instances are created only by
/// <see cref="PgInlinePostgresExecutor.BeginNativeTransaction"/> (synchronous) or
/// <see cref="PgInlinePostgresExecutor.BeginNativeTransactionAsync"/> (asynchronous); the consumer
/// owns the outcome and ends the transaction explicitly with <see cref="Commit"/>/
/// <see cref="Rollback"/> or <see cref="CommitAsync"/>/<see cref="RollbackAsync"/> matching the
/// mode it was begun in.
/// </summary>
/// <remarks>
/// The transaction runs on the executor's single PgInline session with the provider default
/// isolation (<c>ReadCommitted</c>, not read-only), inside one engine lifetime. While a
/// synchronous transaction is active, the supported executor operations are
/// <see cref="PgInlinePostgresExecutor.ExecuteInsertReturning{TEntity, TResult}(NextORM.Core.InsertReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/>,
/// <see cref="PgInlinePostgresExecutor.ToList{TResult}(NextORM.Core.IDataContext, NextORM.Core.QueryCommand{TResult}, PgInlinePostgresTransaction)"/>,
/// <see cref="PgInlinePostgresExecutor.ExecuteUpdateReturning{TEntity, TResult}(NextORM.Core.UpdateReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/> and
/// <see cref="PgInlinePostgresExecutor.ExecuteDeleteReturning{TEntity, TResult}(NextORM.Core.DeleteReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/>;
/// while an asynchronous transaction is active, the supported operations are
/// <see cref="PgInlinePostgresExecutor.ExecuteInsertReturningAsync{TEntity, TResult}(NextORM.Core.InsertReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/>,
/// <see cref="PgInlinePostgresExecutor.ToListAsync{TResult}(NextORM.Core.IDataContext, NextORM.Core.QueryCommand{TResult}, PgInlinePostgresTransaction)"/> and
/// <see cref="PgInlinePostgresExecutor.ExecuteUpdateReturningAsync{TEntity, TResult}(NextORM.Core.UpdateReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/> and
/// <see cref="PgInlinePostgresExecutor.ExecuteDeleteReturningAsync{TEntity, TResult}(NextORM.Core.DeleteReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/>.
/// Synchronous and asynchronous calls do not mix: a synchronous operation on an
/// asynchronously begun transaction (and vice versa) is refused before any database I/O of that
/// call, without joining, auto-committing or ending the transaction. Every other executor entry
/// point likewise refuses loudly instead of implicitly joining, auto-committing or ending it.
/// A synchronous transaction also supports one named savepoint: <see cref="CreateSavepoint"/>
/// records it, <see cref="RollbackToSavepoint"/> undoes only the work done after it, and
/// <see cref="ReleaseSavepoint"/> (before any rollback-to) removes it without undoing or committing
/// anything, leaving the transaction active. An asynchronous transaction supports one
/// <see cref="CreateSavepointAsync"/> and one <see cref="RollbackToSavepointAsync"/>;
/// asynchronous release is not supported.
/// Disposing the transaction without an explicit commit or rollback rolls it back synchronously
/// (this synchronous <see cref="Dispose"/> guarantee is preserved for both modes;
/// <c>DisposeAsync</c> is not offered on this handle). The handle is not thread-safe, mirroring
/// the underlying session.
/// </remarks>
public sealed class PgInlinePostgresTransaction : IDisposable
{
    private readonly PgInlinePostgresExecutor _owner;
    private readonly global::PgInline.PgTransaction _inner;
    private readonly bool _begunAsync;
    private bool _disposed;
    private string? _savepointName;
    private bool _savepointRolledBack;
    private bool _savepointReleased;

    internal PgInlinePostgresTransaction(PgInlinePostgresExecutor owner, global::PgInline.PgTransaction inner, bool begunAsync = false)
    {
        _owner = owner;
        _inner = inner;
        _begunAsync = begunAsync;
    }

    internal PgInlinePostgresExecutor Owner => _owner;

    internal global::PgInline.PgTransaction Inner => _inner;

    internal bool IsBegunAsync => _begunAsync;

    internal void ThrowIfBegunAsync(string operation, string alternative)
    {
        if (!_begunAsync)
            return;

        throw new InvalidOperationException(
            $"Cannot {operation} synchronously: this PgInline native transaction was begun asynchronously " +
            $"(BeginNativeTransactionAsync) and does not accept synchronous operations; {alternative}. " +
            "The refused synchronous call does not join, auto-commit or end the transaction.");
    }

    internal void ThrowIfBegunSynchronously(string operation, string alternative)
    {
        if (_begunAsync)
            return;

        throw new InvalidOperationException(
            $"Cannot {operation} asynchronously: this PgInline native transaction was begun synchronously " +
            $"(BeginNativeTransaction) and does not accept asynchronous operations; {alternative}. " +
            "The refused asynchronous call does not join, auto-commit or end the transaction.");
    }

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
        ThrowIfBegunAsync("commit the transaction", "use CommitAsync instead");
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
    /// Asynchronously commits the transaction: the work done inside it persists. Valid only on a
    /// transaction begun with <see cref="PgInlinePostgresExecutor.BeginNativeTransactionAsync"/>;
    /// after a successful commit the executor's session accepts further supported work.
    /// </summary>
    /// <returns>A task that completes when the commit has finished.</returns>
    /// <exception cref="InvalidOperationException">
    /// The transaction is already completed, or it was begun synchronously (use <see cref="Commit"/>).
    /// </exception>
    public async Task CommitAsync()
    {
        ThrowIfCompleted("commit");
        ThrowIfBegunSynchronously("commit the transaction", "use Commit instead");
        try
        {
            await _inner.CommitAsync(CancellationToken.None).ConfigureAwait(false);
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
        ThrowIfBegunAsync("roll back the transaction", "use RollbackAsync instead");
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
    /// Asynchronously rolls the transaction back: the work done inside it is undone. Valid only
    /// on a transaction begun with <see cref="PgInlinePostgresExecutor.BeginNativeTransactionAsync"/>;
    /// after a successful rollback the executor's session accepts further supported work.
    /// </summary>
    /// <returns>A task that completes when the rollback has finished.</returns>
    /// <exception cref="InvalidOperationException">
    /// The transaction is already completed, or it was begun synchronously (use <see cref="Rollback"/>).
    /// </exception>
    public async Task RollbackAsync()
    {
        ThrowIfCompleted("roll back");
        ThrowIfBegunSynchronously("roll back the transaction", "use Rollback instead");
        try
        {
            await _inner.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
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
        ThrowIfBegunAsync("create a savepoint in the transaction", "async savepoints are not supported by this synchronous method; use CreateSavepointAsync instead");
        ThrowIfSavepointAlreadyCreated(name);

        _inner.Savepoint(name);
        _savepointName = name;
    }

    /// <summary>Creates the one named savepoint supported by an asynchronously begun transaction.</summary>
    /// <param name="name">The savepoint name, following the rules of <see cref="CreateSavepoint"/>.</param>
    /// <returns>A task that completes when the savepoint has been created.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a valid savepoint name.</exception>
    /// <exception cref="InvalidOperationException">
    /// The transaction is completed, was begun synchronously, or already created a savepoint.
    /// </exception>
    public async Task CreateSavepointAsync(string name)
    {
        ValidateSavepointName(name);
        ThrowIfCompleted("create a savepoint in");
        ThrowIfBegunSynchronously("create a savepoint in the transaction", "use CreateSavepoint instead");
        ThrowIfSavepointAlreadyCreated(name);

        await _inner.SavepointAsync(name, CancellationToken.None).ConfigureAwait(false);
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
        ThrowIfBegunAsync("roll back to a savepoint in the transaction", "async savepoints are not supported by this synchronous method; use RollbackToSavepointAsync instead");
        var savepointName = GetRollbackSavepointName(name, nameof(CreateSavepoint));

        _inner.RollbackTo(savepointName);
        _savepointRolledBack = true;
    }

    /// <summary>
    /// Rolls back once to the named savepoint on an asynchronously begun transaction, undoing
    /// only the work after it and leaving the transaction active. <see cref="CommitAsync"/>
    /// persists the earlier work; <see cref="RollbackAsync"/> still undoes it.
    /// </summary>
    /// <param name="name">The exact, case-sensitive name passed to <see cref="CreateSavepointAsync"/>.</param>
    /// <returns>A task that completes when the partial rollback has finished.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a valid savepoint name.</exception>
    /// <exception cref="InvalidOperationException">
    /// The transaction is completed, was begun synchronously, has no matching savepoint,
    /// or already rolled back to it.
    /// </exception>
    public async Task RollbackToSavepointAsync(string name)
    {
        ValidateSavepointName(name);
        ThrowIfCompleted("roll back to a savepoint in");
        ThrowIfBegunSynchronously("roll back to a savepoint in the transaction", "use RollbackToSavepoint instead");
        var savepointName = GetRollbackSavepointName(name, nameof(CreateSavepointAsync));

        await _inner.RollbackToAsync(savepointName, CancellationToken.None).ConfigureAwait(false);
        _savepointRolledBack = true;
    }

    /// <summary>
    /// Releases the savepoint created by <see cref="CreateSavepoint"/> before any
    /// <see cref="RollbackToSavepoint"/>: the savepoint is removed, so it can no longer be
    /// rolled back to or released again, but the work done before and after it stays in the
    /// still-active transaction — releasing neither commits nor ends the transaction. A later
    /// <see cref="Commit"/> persists all of that work, <see cref="Rollback"/> discards it, and more work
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
        ThrowIfBegunAsync("release a savepoint in the transaction", "use ReleaseSavepointAsync instead");

        _inner.Release(GetReleaseSavepointName(name, nameof(CreateSavepoint)));
        _savepointReleased = true;
    }

    /// <summary>
    /// Releases the one named savepoint of an asynchronously begun transaction before any
    /// rollback to that savepoint. Work on both sides of the savepoint remains uncommitted
    /// in the active transaction, and no further savepoint can be created.
    /// </summary>
    /// <param name="name">The exact, case-sensitive name passed to <see cref="CreateSavepointAsync"/>.</param>
    /// <returns>A task that completes when the savepoint has been released.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a valid savepoint name.</exception>
    /// <exception cref="InvalidOperationException">
    /// The transaction is completed or was begun synchronously, the name does not match an existing
    /// savepoint, or this savepoint has already been rolled back to or released.
    /// </exception>
    public async Task ReleaseSavepointAsync(string name)
    {
        ValidateSavepointName(name);
        ThrowIfCompleted("release a savepoint in");
        ThrowIfBegunSynchronously("release a savepoint in the transaction", "use ReleaseSavepoint instead");

        await _inner.ReleaseAsync(GetReleaseSavepointName(name, nameof(CreateSavepointAsync)), CancellationToken.None)
            .ConfigureAwait(false);
        _savepointReleased = true;
    }

    /// <summary>
    /// Disposes the transaction synchronously. If it is still active it is rolled back first —
    /// for an asynchronously begun transaction exactly as for a synchronous one; after an
    /// explicit commit or rollback (synchronous or asynchronous) disposal only releases the
    /// handle. No asynchronous dispose is offered on this handle.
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

    private void ThrowIfSavepointAlreadyCreated(string name)
    {
        if (_savepointName is not null)
            throw new InvalidOperationException(
                $"Cannot create savepoint '{name}': the PgInline native transaction already has the " +
                $"savepoint '{_savepointName}' created; only one savepoint is supported in a transaction, " +
                "even after releasing it or rolling back to it.");
    }

    private string GetRollbackSavepointName(string name, string createOperation)
    {
        var savepointName = _savepointName;
        if (savepointName is null)
            throw new InvalidOperationException(
                $"Cannot roll back to savepoint '{name}': the PgInline native transaction has no " +
                $"savepoint created; call {createOperation}(name) before rolling back to it.");

        if (!string.Equals(name, savepointName, StringComparison.Ordinal))
            throw new InvalidOperationException(
                $"Cannot roll back to savepoint '{name}': it does not match the savepoint " +
                $"'{savepointName}' created in this transaction (unknown savepoint name); " +
                $"pass the exact name given to {createOperation}.");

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

        return savepointName;
    }

    private string GetReleaseSavepointName(string name, string createOperation)
    {
        var savepointName = _savepointName;
        if (savepointName is null)
            throw new InvalidOperationException(
                $"Cannot release savepoint '{name}': the PgInline native transaction has no " +
                $"savepoint created; call {createOperation}(name) before releasing it.");

        if (!string.Equals(name, savepointName, StringComparison.Ordinal))
            throw new InvalidOperationException(
                $"Cannot release savepoint '{name}': it does not match the savepoint " +
                $"'{savepointName}' created in this transaction (unknown savepoint name); " +
                $"pass the exact name given to {createOperation}.");

        if (_savepointRolledBack)
            throw new InvalidOperationException(
                $"Cannot release savepoint '{name}': the transaction was already rolled back " +
                "to this savepoint; releasing a savepoint after a rollback-to is not supported " +
                "in this slice. Commit or roll the transaction back instead.");

        if (_savepointReleased)
            throw new InvalidOperationException(
                $"Cannot release savepoint '{name}': the savepoint was already released; " +
                "a repeated release is not supported. Commit or roll the transaction back instead.");

        return savepointName;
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
