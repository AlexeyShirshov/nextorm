using System.Data;

namespace NextORM.Postgres;

/// <summary>
/// A consumer-owned local native transaction on the PgInline engine owned by one
/// <see cref="PgInlinePostgresExecutor"/>. Instances are created only by
/// <see cref="PgInlinePostgresExecutor.BeginNativeTransaction()"/>,
/// <see cref="PgInlinePostgresExecutor.BeginNativeTransaction(IsolationLevel)"/> and their
/// asynchronous counterparts; the consumer owns the outcome and ends the transaction explicitly
/// with <see cref="Commit"/>/<see cref="Rollback"/> or <see cref="CommitAsync(CancellationToken)"/>/
/// <see cref="RollbackAsync(CancellationToken)"/> matching the mode it was begun in.
/// </summary>
/// <remarks>
/// The transaction runs on the executor's single PgInline session inside one engine lifetime.
/// Synchronous and asynchronous calls never mix: an operation whose mode differs from the mode the
/// transaction was begun in is refused before any database I/O of that call, without joining,
/// auto-committing or ending the transaction. Several named savepoints are supported in one
/// transaction: <see cref="CreateSavepoint"/> records one at the current point,
/// <see cref="RollbackToSavepoint"/> undoes only the work done after it (and removes savepoints
/// created after it, keeping the target available for further rollbacks or release), and
/// <see cref="ReleaseSavepoint"/> removes it and later savepoints without undoing or committing
/// anything. Disposing the handle without an explicit commit or rollback rolls it back; asynchronous
/// disposal rolls an active transaction back asynchronously and preserves an outcome already chosen
/// explicitly. The handle is not thread-safe, mirroring the underlying session.
/// </remarks>
internal sealed class PgInlinePostgresTransaction : IDisposable, IAsyncDisposable
{
    private readonly PgInlinePostgresExecutor _owner;
    private readonly global::PgInline.PgTransaction _inner;
    private readonly bool _begunAsync;
    private readonly List<string> _savepoints = [];
    private bool _disposed;

    internal PgInlinePostgresTransaction(
        PgInlinePostgresExecutor owner,
        global::PgInline.PgTransaction inner,
        bool begunAsync = false,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted)
    {
        _owner = owner;
        _inner = inner;
        _begunAsync = begunAsync;
        IsolationLevel = isolationLevel;
    }

    internal PgInlinePostgresExecutor Owner => _owner;

    internal global::PgInline.PgTransaction Inner => _inner;

    internal bool IsBegunAsync => _begunAsync;

    /// <summary>The isolation level requested when the transaction was begun.</summary>
    public IsolationLevel IsolationLevel { get; }

    /// <summary>Whether the transaction has ended (committed, rolled back, or disposed).</summary>
    public bool IsCompleted => _disposed || _inner.IsCompleted;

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
            _savepoints.Clear();
            _owner.EndNativeTransaction(this);
        }
    }

    /// <summary>
    /// Asynchronously commits the transaction with cancellation support: the work done inside it
    /// persists. Valid only on a transaction begun with
    /// <see cref="PgInlinePostgresExecutor.BeginNativeTransactionAsync()"/> or its overloads; after a
    /// successful commit the executor's session accepts further supported work.
    /// </summary>
    /// <param name="cancellationToken">Cancels the commit request.</param>
    /// <returns>A task that completes when the commit has finished.</returns>
    /// <exception cref="InvalidOperationException">
    /// The transaction is already completed, or it was begun synchronously (use <see cref="Commit"/>).
    /// </exception>
    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        ThrowIfCompleted("commit");
        ThrowIfBegunSynchronously("commit the transaction", "use Commit instead");
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await _inner.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _savepoints.Clear();
            _owner.EndNativeTransaction(this);
        }
    }

    /// <summary>Asynchronously commits the transaction without cancellation, using <see cref="CancellationToken.None"/>.</summary>
    /// <returns>A task that completes when the commit has finished.</returns>
    public Task CommitAsync() => CommitAsync(CancellationToken.None);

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
            _savepoints.Clear();
            _owner.EndNativeTransaction(this);
        }
    }

    /// <summary>
    /// Asynchronously rolls the transaction back with cancellation support: the work done inside it
    /// is undone. Valid only on a transaction begun with
    /// <see cref="PgInlinePostgresExecutor.BeginNativeTransactionAsync()"/> or its overloads; after a
    /// successful rollback the executor's session accepts further supported work.
    /// </summary>
    /// <param name="cancellationToken">Cancels the rollback request.</param>
    /// <returns>A task that completes when the rollback has finished.</returns>
    /// <exception cref="InvalidOperationException">
    /// The transaction is already completed, or it was begun synchronously (use <see cref="Rollback"/>).
    /// </exception>
    public async Task RollbackAsync(CancellationToken cancellationToken)
    {
        ThrowIfCompleted("roll back");
        ThrowIfBegunSynchronously("roll back the transaction", "use Rollback instead");
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await _inner.RollbackAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _savepoints.Clear();
            _owner.EndNativeTransaction(this);
        }
    }

    /// <summary>Asynchronously rolls the transaction back without cancellation, using <see cref="CancellationToken.None"/>.</summary>
    /// <returns>A task that completes when the rollback has finished.</returns>
    public Task RollbackAsync() => RollbackAsync(CancellationToken.None);

    /// <summary>
    /// Creates a named savepoint at the current point of the work done inside the transaction. A
    /// later <see cref="RollbackToSavepoint"/> undoes only the work done after it; the work before
    /// it stays and the transaction stays active. Several savepoints with distinct names may be
    /// created in one transaction.
    /// </summary>
    /// <param name="name">
    /// The savepoint name: 1–63 characters, starting with a letter or underscore and followed by
    /// letters, digits, underscores or dollar signs. The same exact name must be passed to
    /// <see cref="RollbackToSavepoint"/> or <see cref="ReleaseSavepoint"/>.
    /// </param>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is <see langword="null"/>, empty, whitespace, or not a valid
    /// savepoint name (see <paramref name="name"/>).
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The transaction is already completed, was begun asynchronously, or already has an active
    /// savepoint with the same name.
    /// </exception>
    public void CreateSavepoint(string name)
    {
        ValidateSavepointName(name);
        ThrowIfCompleted("create a savepoint in");
        ThrowIfBegunAsync("create a savepoint in the transaction", "async savepoints are not supported by this synchronous method; use CreateSavepointAsync instead");
        ThrowIfSavepointActive(name);

        _inner.Savepoint(name);
        _savepoints.Add(name);
    }

    /// <summary>
    /// Creates a named savepoint on an asynchronously begun transaction with cancellation support.
    /// </summary>
    /// <param name="name">The savepoint name, following the rules of <see cref="CreateSavepoint"/>.</param>
    /// <param name="cancellationToken">Cancels the savepoint request.</param>
    /// <returns>A task that completes when the savepoint has been created.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a valid savepoint name.</exception>
    /// <exception cref="InvalidOperationException">
    /// The transaction is completed, was begun synchronously, or already has an active savepoint with the same name.
    /// </exception>
    public async Task CreateSavepointAsync(string name, CancellationToken cancellationToken)
    {
        ValidateSavepointName(name);
        ThrowIfCompleted("create a savepoint in");
        ThrowIfBegunSynchronously("create a savepoint in the transaction", "use CreateSavepoint instead");
        ThrowIfSavepointActive(name);
        cancellationToken.ThrowIfCancellationRequested();

        await _inner.SavepointAsync(name, cancellationToken).ConfigureAwait(false);
        _savepoints.Add(name);
    }

    /// <summary>Creates a named savepoint on an asynchronously begun transaction without cancellation.</summary>
    /// <param name="name">The savepoint name, following the rules of <see cref="CreateSavepoint"/>.</param>
    /// <returns>A task that completes when the savepoint has been created.</returns>
    public Task CreateSavepointAsync(string name) => CreateSavepointAsync(name, CancellationToken.None);

    /// <summary>
    /// Rolls the transaction back to the named active savepoint: the work done after it is undone,
    /// the work done before it stays, and the transaction remains active. Savepoints created after
    /// the named one are removed; the named savepoint remains available for a repeated rollback-to
    /// or a later release.
    /// </summary>
    /// <param name="name">The exact name passed to <see cref="CreateSavepoint"/>.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is <see langword="null"/>, empty, whitespace, or not a valid savepoint name.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The transaction is already completed, was begun asynchronously, or has no active savepoint
    /// with that name.
    /// </exception>
    public void RollbackToSavepoint(string name)
    {
        ValidateSavepointName(name);
        ThrowIfCompleted("roll back to a savepoint in");
        ThrowIfBegunAsync("roll back to a savepoint in the transaction", "async savepoints are not supported by this synchronous method; use RollbackToSavepointAsync instead");
        var index = RequireActiveSavepoint(name, "roll back to", nameof(CreateSavepoint));

        _inner.RollbackTo(name);
        if (index + 1 < _savepoints.Count)
            _savepoints.RemoveRange(index + 1, _savepoints.Count - index - 1);
    }

    /// <summary>
    /// Rolls an asynchronously begun transaction back to the named active savepoint with
    /// cancellation support, using the same semantics as <see cref="RollbackToSavepoint"/>.
    /// </summary>
    /// <param name="name">The exact, case-sensitive name passed to <see cref="CreateSavepointAsync(string)"/>.</param>
    /// <param name="cancellationToken">Cancels the partial rollback request.</param>
    /// <returns>A task that completes when the partial rollback has finished.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a valid savepoint name.</exception>
    /// <exception cref="InvalidOperationException">
    /// The transaction is completed, was begun synchronously, or has no active savepoint with that name.
    /// </exception>
    public async Task RollbackToSavepointAsync(string name, CancellationToken cancellationToken)
    {
        ValidateSavepointName(name);
        ThrowIfCompleted("roll back to a savepoint in");
        ThrowIfBegunSynchronously("roll back to a savepoint in the transaction", "use RollbackToSavepoint instead");
        var index = RequireActiveSavepoint(name, "roll back to", nameof(CreateSavepointAsync));
        cancellationToken.ThrowIfCancellationRequested();

        await _inner.RollbackToAsync(name, cancellationToken).ConfigureAwait(false);
        if (index + 1 < _savepoints.Count)
            _savepoints.RemoveRange(index + 1, _savepoints.Count - index - 1);
    }

    /// <summary>Rolls an asynchronously begun transaction back to the named savepoint without cancellation.</summary>
    /// <param name="name">The exact, case-sensitive name passed to <see cref="CreateSavepointAsync(string)"/>.</param>
    /// <returns>A task that completes when the partial rollback has finished.</returns>
    public Task RollbackToSavepointAsync(string name) => RollbackToSavepointAsync(name, CancellationToken.None);

    /// <summary>
    /// Releases the named active savepoint (and any savepoints created after it). The work done
    /// before and after it stays in the still-active transaction; releasing neither commits nor ends
    /// the transaction.
    /// </summary>
    /// <param name="name">The exact name passed to <see cref="CreateSavepoint"/>.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is <see langword="null"/>, empty, whitespace, or not a valid savepoint name.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The transaction is already completed, was begun asynchronously, or has no active savepoint
    /// with that name.
    /// </exception>
    public void ReleaseSavepoint(string name)
    {
        ValidateSavepointName(name);
        ThrowIfCompleted("release a savepoint in");
        ThrowIfBegunAsync("release a savepoint in the transaction", "async savepoints are not supported by this synchronous method; use ReleaseSavepointAsync instead");
        var index = RequireActiveSavepoint(name, "release", nameof(CreateSavepoint));

        _inner.Release(name);
        _savepoints.RemoveRange(index, _savepoints.Count - index);
    }

    /// <summary>
    /// Releases the named active savepoint (and any savepoints created after it) on an
    /// asynchronously begun transaction with cancellation support, using the same semantics as
    /// <see cref="ReleaseSavepoint"/>.
    /// </summary>
    /// <param name="name">The exact, case-sensitive name passed to <see cref="CreateSavepointAsync(string)"/>.</param>
    /// <param name="cancellationToken">Cancels the release request.</param>
    /// <returns>A task that completes when the savepoint has been released.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a valid savepoint name.</exception>
    /// <exception cref="InvalidOperationException">
    /// The transaction is completed, was begun synchronously, or has no active savepoint with that name.
    /// </exception>
    public async Task ReleaseSavepointAsync(string name, CancellationToken cancellationToken)
    {
        ValidateSavepointName(name);
        ThrowIfCompleted("release a savepoint in");
        ThrowIfBegunSynchronously("release a savepoint in the transaction", "use ReleaseSavepoint instead");
        var index = RequireActiveSavepoint(name, "release", nameof(CreateSavepointAsync));
        cancellationToken.ThrowIfCancellationRequested();

        await _inner.ReleaseAsync(name, cancellationToken).ConfigureAwait(false);
        _savepoints.RemoveRange(index, _savepoints.Count - index);
    }

    /// <summary>Releases the named active savepoint on an asynchronously begun transaction without cancellation.</summary>
    /// <param name="name">The exact, case-sensitive name passed to <see cref="CreateSavepointAsync(string)"/>.</param>
    /// <returns>A task that completes when the savepoint has been released.</returns>
    public Task ReleaseSavepointAsync(string name) => ReleaseSavepointAsync(name, CancellationToken.None);

    /// <summary>
    /// Disposes the transaction synchronously. If it is still active it is rolled back first — for
    /// an asynchronously begun transaction exactly as for a synchronous one; after an explicit
    /// commit or rollback disposal only releases the handle.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _savepoints.Clear();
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

    /// <summary>
    /// Asynchronously disposes the transaction. An active transaction is rolled back asynchronously
    /// so no uncommitted work survives disposal; an outcome already chosen by an explicit commit or
    /// rollback is preserved.
    /// </summary>
    /// <returns>A task that completes when the transaction handle has been released.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;
        _savepoints.Clear();
        try
        {
            if (!_inner.IsCompleted)
            {
                if (_begunAsync)
                {
                    await _inner.DisposeAsync().ConfigureAwait(false);
                }
                else
                {
                    _inner.Rollback();
                    await _inner.DisposeAsync().ConfigureAwait(false);
                }
            }
            else
            {
                await _inner.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            _owner.EndNativeTransaction(this);
        }
    }

    private void ThrowIfCompleted(string operation)
    {
        if (IsCompleted)
            throw new InvalidOperationException(
                $"Cannot {operation} the PgInline native transaction: it is already completed " +
                "(committed, rolled back or disposed). Begin a new transaction for further work.");
    }

    private void ThrowIfSavepointActive(string name)
    {
        if (_savepoints.Contains(name, StringComparer.Ordinal))
            throw new InvalidOperationException(
                $"Cannot create savepoint '{name}': the PgInline native transaction already has an active " +
                $"savepoint named '{name}'; pass a distinct name, or roll back to or release the existing one first.");
    }

    private int RequireActiveSavepoint(string name, string operation, string createOperation)
    {
        for (var i = _savepoints.Count - 1; i >= 0; i--)
        {
            if (string.Equals(_savepoints[i], name, StringComparison.Ordinal))
                return i;
        }

        if (_savepoints.Count == 0)
            throw new InvalidOperationException(
                $"Cannot {operation} savepoint '{name}': the PgInline native transaction has no savepoint created; " +
                $"call {createOperation}(name) before using it.");

        throw new InvalidOperationException(
            $"Cannot {operation} savepoint '{name}': it does not match any active savepoint created in this transaction " +
            $"(unknown savepoint name); pass the exact name given to {createOperation}. Savepoints destroyed by an earlier " +
            "rollback-to or release are no longer available.");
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
