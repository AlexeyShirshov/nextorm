using System.Data;
using System.Data.Common;

namespace NextORM.Postgres;

/// <summary>
/// ADO.NET connection facade over the PgInline engine owned by a <see cref="PgInlineDataSession"/>.
/// PgInline has no ADO.NET driver, so this connection lets the ordinary <see cref="NextORM.Core.DataSession"/>
/// execution pipeline (planner, plan cache, transactions, materialisers) run against the embedded
/// engine: connections are cheap facades over the one engine session, <c>Open</c>/<c>Close</c> only
/// flip facade state, and commands dispatch through the engine (or the active native transaction).
/// </summary>
internal sealed class PgInlineDbConnection : DbConnection
{
    private string _connectionString = string.Empty;
    private ConnectionState _state = ConnectionState.Closed;
    private bool _disposed;
    private PgInlinePostgresExecutor? _executor;

    internal PgInlineDbConnection(PgInlinePostgresExecutor executor)
    {
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
    }

    /// <summary>
    /// Creates an unattached facade connection in the Closed state, for the first-engine-open
    /// report: connection-opening events for the opening must be raised before the executor
    /// (and its engine) exists, so the connection is attached to the freshly constructed
    /// executor only when the opening completes. Commands cannot run on an unattached facade.
    /// </summary>
    internal PgInlineDbConnection()
    {
    }

    /// <summary>
    /// Attaches this facade to the executor whose construction opened the engine. Called exactly
    /// once, after successful construction and before the connection-opened events.
    /// </summary>
    /// <exception cref="InvalidOperationException">The facade is already attached to an executor.</exception>
    internal void AttachExecutor(PgInlinePostgresExecutor executor)
    {
        ArgumentNullException.ThrowIfNull(executor);
        if (_executor is not null)
            throw new InvalidOperationException("This PgInlineDbConnection is already attached to an executor.");

        _executor = executor;
    }

    /// <summary>The shared executor behind every facade connection of one context.</summary>
    /// <exception cref="InvalidOperationException">The facade is not attached to an executor yet (its engine opening is still in progress).</exception>
    internal PgInlinePostgresExecutor Executor => _executor
        ?? throw new InvalidOperationException("This PgInlineDbConnection is not attached to an opened executor yet; the engine opening it reports has not completed construction.");

    /// <summary>The engine owned by <see cref="Executor"/>.</summary>
    internal global::PgInline.PgInline Engine => Executor.Engine;

    /// <summary>The native transaction currently begun on this facade, if any.</summary>
    internal PgInlineDbTransaction? CurrentTransaction { get; private set; }

    /// <inheritdoc/>
#pragma warning disable CS8765 // The framework annotates these setters as accepting null while the getters return non-null; assignments coalesce null to empty.
    public override string ConnectionString
    {
        get => _connectionString;
        set => _connectionString = value ?? string.Empty;
    }
#pragma warning restore CS8765

    /// <inheritdoc/>
    public override string Database => "pginline";

    /// <inheritdoc/>
    public override string DataSource => string.Empty;

    /// <inheritdoc/>
    public override string ServerVersion => string.Empty;

    /// <inheritdoc/>
    public override ConnectionState State => _state;

    /// <inheritdoc/>
    public override void Open()
    {
        ThrowIfDisposed();
        _state = ConnectionState.Open;
    }

    /// <inheritdoc/>
    public override void Close() => _state = ConnectionState.Closed;

    /// <inheritdoc/>
    public override void ChangeDatabase(string databaseName)
        => throw new NotSupportedException("The embedded PgInline engine has a single database; switching databases is not supported.");

    /// <inheritdoc/>
    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel)
    {
        ThrowIfDisposed();
        ThrowIfTransactionActive();

        var transaction = new PgInlineDbTransaction(this, Engine.BeginTransaction(ToPgIsolationLevel(isolationLevel), readOnly: false));
        CurrentTransaction = transaction;
        return transaction;
    }

    /// <inheritdoc/>
    protected override async ValueTask<DbTransaction> BeginDbTransactionAsync(IsolationLevel isolationLevel, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        ThrowIfTransactionActive();

        var inner = await Engine.BeginTransactionAsync(ToPgIsolationLevel(isolationLevel), readOnly: false, cancellationToken).ConfigureAwait(false);
        var transaction = new PgInlineDbTransaction(this, inner);
        CurrentTransaction = transaction;
        return transaction;
    }

    /// <inheritdoc/>
    protected override DbCommand CreateDbCommand() => new PgInlineDbCommand(this);

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            CurrentTransaction?.Dispose();
            CurrentTransaction = null;
            _state = ConnectionState.Closed;
        }

        base.Dispose(disposing);
    }

    internal void EndTransaction(PgInlineDbTransaction transaction)
    {
        if (ReferenceEquals(CurrentTransaction, transaction))
            CurrentTransaction = null;
    }

    internal void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(PgInlineDbConnection));
    }

    private void ThrowIfTransactionActive()
    {
        if (CurrentTransaction is { IsCompleted: false })
            throw new InvalidOperationException(
                "A transaction is already active on this PgInline connection; commit or roll it back before beginning another one. " +
                "Nested or concurrent transactions are not supported.");
    }

    private static global::PgInline.PgIsolationLevel ToPgIsolationLevel(IsolationLevel isolationLevel) => isolationLevel switch
    {
        IsolationLevel.Serializable => global::PgInline.PgIsolationLevel.Serializable,
        IsolationLevel.RepeatableRead => global::PgInline.PgIsolationLevel.RepeatableRead,
        // PostgreSQL has no ReadUncommitted: it behaves as ReadCommitted.
        _ => global::PgInline.PgIsolationLevel.ReadCommitted,
    };
}
