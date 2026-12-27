using System.Data.Common;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using NextORM.Core;

namespace NextORM.Postgres;

/// <summary>
/// Executes a parameterized Nextorm PostgreSQL query through the published standalone PgInline
/// engine (an embedded PostgreSQL server running in the calling process) and materialises the
/// buffered result with the ordinary Nextorm row materialisation. This is the first native slice
/// of issue #461: the statement text and the parameter values come from the same planner a normal
/// <see cref="PostgresSqlDataContext"/> query uses, but execution and reading use only the PgInline
/// API — no Npgsql and no ADO.NET objects participate in this path, including planning, which
/// renders through a neutral (ADO-free) planner representation — and
/// <c>nextorm.core</c> carries no PgInline dependency.
/// </summary>
/// <remarks>
/// Ownership: the executor opens the PgInline engine for the data directory in its constructor and
/// owns it; disposing the executor disposes the engine. While an engine lifetime is active, a
/// second open of the same data directory in the process fails; after a clean disposal the same
/// directory can be reopened in the same process (PgInline 0.1.12), so a host creates one
/// executor per data directory at a time. The caller keeps ownership of the
/// <see cref="IDataContext"/> passed to <see cref="ToList{TResult}(IDataContext, QueryCommand{TResult})"/>
/// (for an insert, the context the builder was created on).
/// The slice is synchronous and buffered: streaming, batches, COPY, procedures and
/// routing are not part of it, and a query, insert, update or delete that needs one of them (a non-default mapping
/// variant, an open context transaction, entity-access policies) is refused loudly instead of
/// silently running somewhere else. One consumer-owned local synchronous native transaction is
/// supported for the insert, query, update and delete forms (<see cref="BeginNativeTransaction()"/> +
/// <see cref="ExecuteInsertReturning{TEntity, TResult}(InsertReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/> +
/// <see cref="ToList{TResult}(IDataContext, QueryCommand{TResult}, PgInlinePostgresTransaction)"/> +
/// <see cref="ExecuteUpdateReturning{TEntity, TResult}(UpdateReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/> +
/// <see cref="ExecuteDeleteReturning{TEntity, TResult}(DeleteReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/>);
/// while it is active every other entry point refuses loudly instead of implicitly joining,
/// auto-committing or ending it. One consumer-owned local asynchronous native transaction is
/// supported for the insert, query, update and delete forms (<see cref="BeginNativeTransactionAsync()"/> +
/// <see cref="ExecuteInsertReturningAsync{TEntity, TResult}(InsertReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/> +
/// <see cref="ToListAsync{TResult}(IDataContext, QueryCommand{TResult}, PgInlinePostgresTransaction)"/> +
/// <see cref="ExecuteUpdateReturningAsync{TEntity, TResult}(UpdateReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/> +
/// <see cref="ExecuteDeleteReturningAsync{TEntity, TResult}(DeleteReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/> +
/// <see cref="PgInlinePostgresTransaction.CommitAsync()"/>/<see cref="PgInlinePostgresTransaction.RollbackAsync()"/>);
/// while it is active every synchronous entry point likewise refuses loudly instead of implicitly
/// joining the asynchronous transaction. Opening the engine itself is synchronous (the executor
/// constructor); the async transaction begins on the already-open engine, and synchronous and
/// asynchronous calls never mix inside one transaction. Planning on this path is per call and ADO-free (the statement
/// is rendered neutrally without storing it in the shared plan cache), so no cache semantics are
/// claimed yet.
/// </remarks>
internal sealed partial class PgInlinePostgresExecutor : IDisposable, IAsyncDisposable
{
    private static readonly MethodInfo IsDBNullMI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.IsDBNull))!;
    private static readonly MethodInfo GetInt16MI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.GetInt16))!;
    private static readonly MethodInfo GetInt32MI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.GetInt32))!;
    private static readonly MethodInfo GetInt64MI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.GetInt64))!;
    private static readonly MethodInfo GetStringMI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.GetString))!;
    private static readonly MethodInfo GetDecimalMI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.GetDecimal))!;
    private static readonly MethodInfo GetBooleanMI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.GetBoolean))!;
    private static readonly MethodInfo GetDoubleMI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.GetDouble))!;
    private static readonly MethodInfo GetSingleMI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.GetSingle))!;
    private static readonly MethodInfo GetDateTimeMI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.GetDateTime))!;
    private static readonly MethodInfo GetDateTimeOffsetMI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.GetDateTimeOffset))!;
    private static readonly MethodInfo GetGuidMI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.GetGuid))!;
    private static readonly MethodInfo GetDateOnlyMI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.GetDateOnly))!;
    private static readonly MethodInfo GetTimeOnlyMI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.GetTimeOnly))!;
    private static readonly MethodInfo GetByteArrayMI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.GetByteArray))!;
    private static readonly MethodInfo GetJsonElementMI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.GetJsonElement))!;
    private static readonly MethodInfo GetTextMI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.GetText))!;
    private static readonly MethodInfo OpenStreamMI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.OpenStream))!;
    private static readonly MethodInfo OpenTextReaderMI = typeof(IPgInlineRow).GetMethod(nameof(IPgInlineRow.OpenTextReader))!;
    private static readonly MethodInfo ToInt32MI = typeof(Convert).GetMethod(nameof(Convert.ToInt32), [typeof(long)])!;
    private static readonly MethodInfo ParseInt32ArrayMI = typeof(PgInlinePostgresExecutor).GetMethod(nameof(ParseInt32Array), BindingFlags.NonPublic | BindingFlags.Static)!;

    private readonly global::PgInline.PgInline _engine;
    private readonly Func<string, global::PgInline.PgTypeInfo> _resolveParameterType;
    private bool _disposed;
    private PgInlinePostgresTransaction? _activeNativeTransaction;

    /// <summary>
    /// Opens the embedded PgInline PostgreSQL engine on <paramref name="dataDirectory"/> (created
    /// when missing) in the calling process. The executor owns the opened engine.
    /// </summary>
    /// <param name="dataDirectory">The embedded server's data directory.</param>
    /// <exception cref="ArgumentException"><paramref name="dataDirectory"/> is null, empty or whitespace.</exception>
    public PgInlinePostgresExecutor(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        _engine = global::PgInline.PgInline.Open(dataDirectory);
        _resolveParameterType = _engine.GetTypeInfo;
    }

    /// <summary>The engine this executor owns, for the builder context that executes through this executor.</summary>
    internal global::PgInline.PgInline Engine => _engine;

    /// <summary>
    /// Begins the one consumer-owned local synchronous native transaction on this executor's
    /// PgInline session, with the provider default isolation. The returned handle owns the outcome:
    /// <see cref="PgInlinePostgresTransaction.Commit"/> persists the work done inside it and
    /// <see cref="PgInlinePostgresTransaction.Rollback"/> (or disposing the handle) undoes it; after
    /// either normal ending the session accepts further supported work. The insert, query, update and delete forms
    /// run inside it, through
    /// <see cref="ExecuteInsertReturning{TEntity, TResult}(InsertReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/>,
    /// <see cref="ToList{TResult}(IDataContext, QueryCommand{TResult}, PgInlinePostgresTransaction)"/>,
    /// <see cref="ExecuteUpdateReturning{TEntity, TResult}(UpdateReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/> and
    /// <see cref="ExecuteDeleteReturning{TEntity, TResult}(DeleteReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/>;
    /// while the transaction is active every other entry point refuses loudly instead of implicitly
    /// joining, auto-committing or ending it. The transaction also supports one named savepoint
    /// (<see cref="PgInlinePostgresTransaction.CreateSavepoint"/> /
    /// <see cref="PgInlinePostgresTransaction.RollbackToSavepoint"/> /
    /// <see cref="PgInlinePostgresTransaction.ReleaseSavepoint"/>): rolling back to it undoes
    /// only the work done after it and leaves the transaction active, while releasing it (before
    /// any rollback-to) removes it without undoing or committing anything.
    /// </summary>
    /// <returns>The active native transaction handle.</returns>
    /// <exception cref="InvalidOperationException">
    /// A native transaction is already active on this executor (nested or concurrent transactions
    /// are not supported); commit or roll it back first.
    /// </exception>
    public PgInlinePostgresTransaction BeginNativeTransaction()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_activeNativeTransaction is { IsCompleted: false })
            throw new InvalidOperationException(
                "A native PgInline transaction is already active on this executor; nested or concurrent " +
                "transactions are not supported. Commit or roll it back before beginning another one.");

        var transaction = new PgInlinePostgresTransaction(this, _engine.BeginTransaction());
        _activeNativeTransaction = transaction;
        return transaction;
    }

    /// <summary>
    /// Asynchronously begins the one consumer-owned local native transaction on this executor's
    /// already-open PgInline session, with the provider default isolation. This is the async
    /// counterpart of <see cref="BeginNativeTransaction()"/> for the accepted single-row
    /// parameterized <c>INSERT … RETURNING</c> form, the accepted buffered parameterized
    /// single-table <c>SELECT</c> form and the accepted parameterized single-table
    /// <c>UPDATE … WHERE … RETURNING</c> form and the accepted parameterized single-table
    /// <c>DELETE … WHERE … RETURNING</c> form: the returned handle is used only through
    /// <see cref="ExecuteInsertReturningAsync{TEntity, TResult}(InsertReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/>,
    /// <see cref="ToListAsync{TResult}(IDataContext, QueryCommand{TResult}, PgInlinePostgresTransaction)"/>,
    /// <see cref="ExecuteUpdateReturningAsync{TEntity, TResult}(UpdateReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/> and
    /// <see cref="ExecuteDeleteReturningAsync{TEntity, TResult}(DeleteReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/>
    /// and ended explicitly with <see cref="PgInlinePostgresTransaction.CommitAsync()"/> or
    /// <see cref="PgInlinePostgresTransaction.RollbackAsync()"/> (disposing the handle without an
    /// explicit ending still rolls it back synchronously). Opening the engine itself stays
    /// synchronous (the executor constructor); only the transaction begins asynchronously here.
    /// Synchronous and asynchronous operations never mix inside one transaction: while the
    /// asynchronous transaction is active, every synchronous entry point (including the
    /// synchronous transactional overloads, <see cref="PgInlinePostgresTransaction.Commit"/>/
    /// <see cref="PgInlinePostgresTransaction.Rollback"/> and the savepoint methods) refuses
    /// before any database I/O instead of implicitly joining, auto-committing or ending it, and
    /// a second begin — synchronous or asynchronous — is refused the same way.
    /// </summary>
    /// <returns>A task yielding the active native transaction handle.</returns>
    /// <exception cref="InvalidOperationException">
    /// A native transaction is already active on this executor (nested or concurrent transactions
    /// are not supported); commit or roll it back first.
    /// </exception>
    public async Task<PgInlinePostgresTransaction> BeginNativeTransactionAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_activeNativeTransaction is { IsCompleted: false })
            throw new InvalidOperationException(
                "A native PgInline transaction is already active on this executor; nested or concurrent " +
                "transactions are not supported. Commit or roll it back before beginning another one.");

        var inner = await _engine.BeginTransactionAsync().ConfigureAwait(false);
        var transaction = new PgInlinePostgresTransaction(this, inner, begunAsync: true);
        _activeNativeTransaction = transaction;
        return transaction;
    }

    internal void EndNativeTransaction(PgInlinePostgresTransaction transaction)
    {
        if (ReferenceEquals(_activeNativeTransaction, transaction))
            _activeNativeTransaction = null;
    }

    private void ThrowIfNativeTransactionActive(string operation)
    {
        if (_activeNativeTransaction is { IsCompleted: false })
            throw new NotSupportedException(
                $"The PgInline {operation} path does not run while a native transaction is active on this " +
                "executor and will not implicitly join, auto-commit or end it; commit or roll the active " +
                "transaction back first, or use a transactional overload matching its mode inside it " +
                "(the synchronous insert/query/update/delete overloads, or the async INSERT … RETURNING, async SELECT and async UPDATE … RETURNING and async DELETE … RETURNING overloads).");
    }

    /// <summary>
    /// Executes <paramref name="query"/> — planned against the PostgreSQL dialect of
    /// <paramref name="context"/> — through PgInline and materialises every row into
    /// <typeparamref name="TResult"/>. The query's captured parameter values decide the result
    /// exactly as they do on the Npgsql path; only the transport differs.
    /// </summary>
    /// <typeparam name="TResult">The materialised row type.</typeparam>
    /// <param name="context">A PostgreSQL context supplying the dialect and planning; it is never connected on this path.</param>
    /// <param name="query">The prepared-on-call fluent query command (for example the result of a <c>Where(...)</c> builder chain).</param>
    /// <returns>Every result row, materialised in result-set order.</returns>
    /// <exception cref="ArgumentException"><paramref name="context"/> does not use a PostgreSQL dialect.</exception>
    /// <exception cref="NotSupportedException">
    /// The query or context needs a facility outside this slice (routing variant, open transaction,
    /// entity-access policies, a pending batch, or a column/parameter type with no PgInline mapping).
    /// </exception>
    public List<TResult> ToList<TResult>(IDataContext context, QueryCommand<TResult> query)
        => ToListCore(context, query, storeInCache: true);

    /// <summary>
    /// Executes <paramref name="query"/> exactly as
    /// <see cref="ToList{TResult}(IDataContext, QueryCommand{TResult})"/>, but inside the
    /// consumer-owned native transaction <paramref name="transaction"/>: the statement runs on that
    /// transaction's PgInline session, so it sees the state created by the transactional insert in
    /// the same still-open transaction (including its uncommitted rows) before any commit. Reading
    /// does not end the transaction; nothing is persisted until the consumer commits, and rolling
    /// the transaction back undoes both the insert and what the query saw. All of the
    /// non-transactional overload's pre-read refusals apply unchanged; the row mapper is validated
    /// before dispatch, so an unsupported projection refuses before any database I/O of this call.
    /// </summary>
    /// <typeparam name="TResult">The materialised row type.</typeparam>
    /// <param name="context">A PostgreSQL context supplying the dialect and planning; it is never connected on this path.</param>
    /// <param name="query">The prepared-on-call fluent query command (for example the result of a <c>Where(...)</c> builder chain).</param>
    /// <param name="transaction">The active native transaction begun on this executor.</param>
    /// <returns>Every result row visible inside the transaction, materialised in result-set order.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="context"/> does not use a PostgreSQL dialect, or
    /// <paramref name="transaction"/> belongs to a different executor.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="transaction"/> is already completed or is not this executor's active transaction.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The query or context needs a facility outside this slice (a JOIN/multi-source, WITH/CTE,
    /// UNION/set-operation, array-join or derived/subquery source shape, a routing variant, an
    /// open ADO.NET transaction or external enlistment, entity-access policies, or a
    /// column/parameter type with no PgInline mapping). The refusal happens before any database
    /// I/O of this call and does not change the active transaction's outcome.
    /// </exception>
    public List<TResult> ToList<TResult>(
        IDataContext context,
        QueryCommand<TResult> query,
        PgInlinePostgresTransaction transaction)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(transaction);

        if (!ReferenceEquals(transaction.Owner, this))
            throw new ArgumentException(
                "The supplied native transaction belongs to a different PgInlinePostgresExecutor; begin the " +
                "transaction on the executor that runs the query.", nameof(transaction));

        if (transaction.IsCompleted)
            throw new InvalidOperationException(
                "The supplied native transaction is already completed (committed, rolled back or disposed); " +
                "begin a new transaction for further work.");

        if (!ReferenceEquals(_activeNativeTransaction, transaction))
            throw new InvalidOperationException(
                "The supplied native transaction is not this executor's active transaction; only the " +
                "transaction returned by BeginNativeTransaction() on this executor runs the query.");

        transaction.ThrowIfBegunAsync("execute the query", "async SELECT is not supported synchronously; use ToListAsync instead");

        var (sql, pgParameters, mapper) = PrepareTransactionalQuery(context, query);

        var result = transaction.Inner.Query(sql, pgParameters);
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    /// <summary>
    /// Asynchronously executes <paramref name="query"/> exactly as
    /// <see cref="ToList{TResult}(IDataContext, QueryCommand{TResult}, PgInlinePostgresTransaction)"/>,
    /// but inside the consumer-owned native transaction <paramref name="transaction"/> begun with
    /// <see cref="BeginNativeTransactionAsync()"/>: the statement is dispatched through that
    /// transaction's asynchronous PgInline query, so it sees the state created by the asynchronous
    /// transactional insert in the same still-open transaction (including its uncommitted rows)
    /// before any commit. Reading does not end the transaction; nothing is persisted until the
    /// consumer ends it with <see cref="PgInlinePostgresTransaction.CommitAsync()"/> or
    /// <see cref="PgInlinePostgresTransaction.RollbackAsync()"/>, and rolling it back undoes both the
    /// insert and what the query saw. Valid only on an asynchronously begun transaction — a
    /// synchronously begun one refuses this entry before any database I/O, without joining or
    /// ending it. All of the synchronous transactional overload's pre-read refusals apply unchanged;
    /// the row mapper is validated before dispatch, so an unsupported projection refuses before any
    /// database I/O of this call.
    /// </summary>
    /// <typeparam name="TResult">The materialised row type.</typeparam>
    /// <param name="context">A PostgreSQL context supplying the dialect and planning; it is never connected on this path.</param>
    /// <param name="query">The prepared-on-call fluent query command (for example the result of a <c>Where(...)</c> builder chain).</param>
    /// <param name="transaction">The active native transaction begun asynchronously on this executor.</param>
    /// <returns>A task yielding every result row visible inside the transaction, materialised in result-set order.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="context"/> does not use a PostgreSQL dialect, or
    /// <paramref name="transaction"/> belongs to a different executor.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="transaction"/> is already completed, is not this executor's active
    /// transaction, or was begun synchronously.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The query or context needs a facility outside this slice (a JOIN/multi-source, WITH/CTE,
    /// UNION/set-operation, array-join or derived/subquery source shape, a routing variant, an
    /// open ADO.NET transaction or external enlistment, entity-access policies, or a
    /// column/parameter type with no PgInline mapping). The refusal happens before any database
    /// I/O of this call and does not change the active transaction's outcome.
    /// </exception>
    public Task<List<TResult>> ToListAsync<TResult>(
        IDataContext context,
        QueryCommand<TResult> query,
        PgInlinePostgresTransaction transaction)
        => ToListAsync(context, query, transaction, CancellationToken.None);

    /// <summary>
    /// Asynchronously executes <paramref name="query"/> inside the active asynchronous native
    /// transaction with cancellation support; see
    /// <see cref="ToListAsync{TResult}(IDataContext, QueryCommand{TResult}, PgInlinePostgresTransaction)"/>.
    /// A pre-cancelled token refuses the call before any database I/O without ending the transaction.
    /// </summary>
    /// <typeparam name="TResult">The materialised row type.</typeparam>
    /// <param name="context">A PostgreSQL context supplying the dialect and planning.</param>
    /// <param name="query">The prepared-on-call fluent query command.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <param name="cancellationToken">Cancels preparation and execution.</param>
    /// <returns>A task yielding every result row visible inside the transaction.</returns>
    public async Task<List<TResult>> ToListAsync<TResult>(
        IDataContext context,
        QueryCommand<TResult> query,
        PgInlinePostgresTransaction transaction,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(transaction);

        if (!ReferenceEquals(transaction.Owner, this))
            throw new ArgumentException(
                "The supplied native transaction belongs to a different PgInlinePostgresExecutor; begin the " +
                "transaction on the executor that runs the query.", nameof(transaction));

        if (transaction.IsCompleted)
            throw new InvalidOperationException(
                "The supplied native transaction is already completed (committed, rolled back or disposed); " +
                "begin a new transaction for further work.");

        if (!ReferenceEquals(_activeNativeTransaction, transaction))
            throw new InvalidOperationException(
                "The supplied native transaction is not this executor's active transaction; only the " +
                "transaction returned by BeginNativeTransactionAsync() on this executor runs the query.");

        transaction.ThrowIfBegunSynchronously("execute the query", "use ToList instead");
        cancellationToken.ThrowIfCancellationRequested();

        var (sql, pgParameters, mapper) = PrepareTransactionalQuery(context, query);

        var result = await transaction.Inner
            .QueryAsync(sql, new global::PgInline.PgCommandOptions(cancellationToken, null), pgParameters)
            .ConfigureAwait(false);
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    private (string Sql, PgInline.PgParameter[] Parameters, Func<IPgInlineRow, TResult> Mapper)
        PrepareTransactionalQuery<TResult>(IDataContext context, QueryCommand<TResult> query)
    {
        if (context is not DataContext dataContextDialect || dataContextDialect.Dialect is not PostgresDialect)
            throw new ArgumentException(
                "The PgInline query path requires a database context whose dialect is PostgreSQL; the supplied context renders a different dialect or is not a database context.",
                nameof(context));

        var dialect = (PostgresDialect)dataContextDialect.Dialect;

        if (query.MappingVariant != MappingVariant.Default)
            throw new NotSupportedException(
                "The PgInline query path does not route mapping variants yet; execute the query under the default variant.");

        if (context is ITransactionManager transactionManager && transactionManager.CurrentTransaction is not null)
            throw new NotSupportedException(
                "The PgInline query path does not join an open ADO.NET transaction; commit or roll it back first. " +
                "The native-transaction overload does not accept an open ADO.NET transaction either.");

        if (dataContextDialect.HasEntityAccessPolicy || DataContext.StaticEntityAccessPolicies is { Length: > 0 })
            throw new NotSupportedException(
                "The PgInline query path does not evaluate entity-access policies yet and refuses to bypass them silently.");

        // Neutral planning: the planner renders the statement and the parameter descriptors
        // (name + CLR value) without constructing any DbCommand/DbParameter — the ADO-free
        // representation this path requires (issue #461, criterion 461.2).
        var neutral = dataContextDialect.PrepareNeutralQuery(query, CancellationToken.None);

        // Transactional shape boundary: this entry runs a simple parameterized SELECT from ONE
        // ordinary table only. Planning above is in-memory rendering with no database I/O yet, so
        // refusing the shapes below still precedes dispatch; the prepared command now carries its
        // final Joins/Ctes/Source state. The non-transactional entry keeps its wider accepted
        // behavior unchanged.
        if (query.Joins is { Length: > 0 })
            throw new NotSupportedException(
                "The PgInline transactional query path executes a simple single-table SELECT only and refuses JOIN/multi-source queries (including self-joins) before dispatch; run a single-table query inside the transaction instead.");

        if (query.Ctes is { Count: > 0 })
            throw new NotSupportedException(
                "The PgInline transactional query path executes a simple single-table SELECT only and refuses WITH/CTE queries (including read-only CTEs) before dispatch; run a direct single-table query inside the transaction instead.");

        if (query.UnionQuery is not null)
            throw new NotSupportedException(
                "The PgInline transactional query path executes a simple single-table SELECT only and refuses UNION/set-operation queries before dispatch; run a single-table query inside the transaction instead.");

        if (query.ArrayJoins is { Length: > 0 })
            throw new NotSupportedException(
                "The PgInline transactional query path executes a simple single-table SELECT only and refuses array-join queries before dispatch; run a single-table query inside the transaction instead.");

        var from = query.From;
        if (from is null || from.SubQuery is not null || from.TableFunction is not null || from.Pivot is not null
            || from.TemporarySource is not null || from.HasColumnShape || from.RawSqlSource is not null
            || from.DerivedFragment is not null || from.LinqSource is not null || from.XmlNodes is not null)
            throw new NotSupportedException(
                "The PgInline transactional query path requires one ordinary table as its source and refuses derived-table, subquery, CTE, temporary, table-function and other non-table sources before dispatch; run a direct single-table query inside the transaction instead.");

        var (names, pgParameters) = ConvertParameters(neutral.Parameters);

        var sql = PgInlineSqlTranslator.Translate(neutral.Sql, names);

        // Build (and thereby validate) the row mapper BEFORE dispatching the read: every mapped
        // rejection branch (LOB-streaming, converter, unmapped column type) refuses this call
        // before any database I/O, and the active transaction is left unchanged.
        var mapper = BuildMapper<TResult>(neutral.SelectList, neutral.OneColumn, dialect);

        return (sql, pgParameters, mapper);
    }

    /// <summary>
    /// Executes a simple parameterized single-row <c>INSERT … RETURNING</c> built through Nextorm
    /// (<see cref="InsertReturningBuilder{TEntity, TResult}"/> from
    /// <c>Returning()</c>/<c>Returning(projection)</c>) on the owned PgInline engine and
    /// materialises the rows the statement itself returns. The statement text and parameter values
    /// come from the same PostgreSQL mutation renderer the Npgsql path uses, rendered through the
    /// neutral (ADO-free) seam; execution and reading use only the PgInline API.
    /// </summary>
    /// <typeparam name="TEntity">The inserted entity type.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="insert">The returning insert builder; its context supplies the dialect and planning and is never connected on this path.</param>
    /// <returns>The rows returned by the insert's <c>RETURNING</c> clause, materialised in result-set order.</returns>
    /// <exception cref="ArgumentException">The builder's context does not use a PostgreSQL dialect.</exception>
    /// <exception cref="NotSupportedException">
    /// The insert or context needs a facility outside this slice (a multi-row, bulk or
    /// insert-select insert, an identity terminal, <c>OUTPUT … INTO</c>, a conflict clause, a
    /// non-default mapping variant, an open transaction, entity-access policies, dynamic columns,
    /// a column-reference value, or a parameter/column type with no PgInline mapping). The refusal
    /// happens before any data is changed.
    /// </exception>
    public List<TResult> ExecuteInsertReturning<TEntity, TResult>(InsertReturningBuilder<TEntity, TResult> insert)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(insert);
        ThrowIfNativeTransactionActive("INSERT … RETURNING");

        return ExecuteInsertReturningCore(insert, nativeTransaction: null);
    }

    /// <summary>
    /// Executes the same simple parameterized single-row <c>INSERT … RETURNING</c> as
    /// <see cref="ExecuteInsertReturning{TEntity, TResult}(InsertReturningBuilder{TEntity, TResult})"/>,
    /// but inside the consumer-owned native transaction <paramref name="transaction"/>: the
    /// statement runs on that transaction's PgInline session and the returned rows are materialised
    /// from that same mutation. Nothing is persisted until the consumer commits; rolling the
    /// transaction back (or disposing its handle) undoes the insert. All of the non-transactional
    /// overload's pre-write refusals apply unchanged, before any data is changed.
    /// </summary>
    /// <typeparam name="TEntity">The inserted entity type.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="insert">The returning insert builder; its context supplies the dialect and planning and is never connected on this path.</param>
    /// <param name="transaction">The active native transaction begun on this executor.</param>
    /// <returns>The rows returned by the insert's <c>RETURNING</c> clause, materialised in result-set order.</returns>
    /// <exception cref="ArgumentException">
    /// The builder's context does not use a PostgreSQL dialect, or <paramref name="transaction"/>
    /// belongs to a different executor.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="transaction"/> is already completed or is not this executor's active transaction.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The insert or context needs a facility outside this slice (the same refusals as the
    /// non-transactional overload). The refusal happens before any data is changed and does not
    /// change the active transaction's outcome.
    /// </exception>
    public List<TResult> ExecuteInsertReturning<TEntity, TResult>(
        InsertReturningBuilder<TEntity, TResult> insert,
        PgInlinePostgresTransaction transaction)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(insert);
        ArgumentNullException.ThrowIfNull(transaction);

        if (!ReferenceEquals(transaction.Owner, this))
            throw new ArgumentException(
                "The supplied native transaction belongs to a different PgInlinePostgresExecutor; begin the " +
                "transaction on the executor that runs the insert.", nameof(transaction));

        if (transaction.IsCompleted)
            throw new InvalidOperationException(
                "The supplied native transaction is already completed (committed, rolled back or disposed); " +
                "begin a new transaction for further work.");

        if (!ReferenceEquals(_activeNativeTransaction, transaction))
            throw new InvalidOperationException(
                "The supplied native transaction is not this executor's active transaction; only the " +
                "transaction returned by BeginNativeTransaction() on this executor runs the insert.");

        transaction.ThrowIfBegunAsync("execute the insert", "use ExecuteInsertReturningAsync instead");

        return ExecuteInsertReturningCore(insert, transaction);
    }

    /// <summary>
    /// Asynchronously executes the same simple parameterized single-row <c>INSERT … RETURNING</c>
    /// as <see cref="ExecuteInsertReturning{TEntity, TResult}(InsertReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/>,
    /// but inside the consumer-owned native transaction <paramref name="transaction"/> begun with
    /// <see cref="BeginNativeTransactionAsync()"/>: the statement is dispatched through that
    /// transaction's asynchronous PgInline query, and the returned rows are materialised from that
    /// same mutation. Nothing is persisted until the consumer ends the transaction with
    /// <see cref="PgInlinePostgresTransaction.CommitAsync()"/>; rolling it back asynchronously (or
    /// disposing its handle) undoes the insert. Valid only on an asynchronously begun transaction —
    /// a synchronously begun one refuses this entry before any database I/O, without joining or
    /// ending it. All of the non-transactional overload's pre-write refusals apply unchanged,
    /// before any data is changed.
    /// </summary>
    /// <typeparam name="TEntity">The inserted entity type.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="insert">The returning insert builder; its context supplies the dialect and planning and is never connected on this path.</param>
    /// <param name="transaction">The active native transaction begun asynchronously on this executor.</param>
    /// <returns>A task yielding the rows returned by the insert's <c>RETURNING</c> clause, materialised in result-set order.</returns>
    /// <exception cref="ArgumentException">
    /// The builder's context does not use a PostgreSQL dialect, or <paramref name="transaction"/>
    /// belongs to a different executor.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="transaction"/> is already completed, is not this executor's active
    /// transaction, or was begun synchronously.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The insert or context needs a facility outside this slice (the same refusals as the
    /// non-transactional overload). The refusal happens before any data is changed and does not
    /// change the active transaction's outcome.
    /// </exception>
    public Task<List<TResult>> ExecuteInsertReturningAsync<TEntity, TResult>(
        InsertReturningBuilder<TEntity, TResult> insert,
        PgInlinePostgresTransaction transaction)
        => ExecuteInsertReturningAsync(insert, transaction, CancellationToken.None);

    /// <summary>
    /// Asynchronously executes <paramref name="insert"/> inside the active asynchronous native
    /// transaction with cancellation support; see
    /// <see cref="ExecuteInsertReturningAsync{TEntity, TResult}(InsertReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/>.
    /// A pre-cancelled token refuses the call before any database I/O without changing data or
    /// ending the transaction.
    /// </summary>
    /// <typeparam name="TEntity">The inserted entity type.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="insert">The returning insert builder.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <param name="cancellationToken">Cancels preparation and execution.</param>
    /// <returns>A task yielding the rows returned by the insert's RETURNING clause.</returns>
    public async Task<List<TResult>> ExecuteInsertReturningAsync<TEntity, TResult>(
        InsertReturningBuilder<TEntity, TResult> insert,
        PgInlinePostgresTransaction transaction,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(insert);
        ArgumentNullException.ThrowIfNull(transaction);

        if (!ReferenceEquals(transaction.Owner, this))
            throw new ArgumentException(
                "The supplied native transaction belongs to a different PgInlinePostgresExecutor; begin the " +
                "transaction on the executor that runs the insert.", nameof(transaction));

        if (transaction.IsCompleted)
            throw new InvalidOperationException(
                "The supplied native transaction is already completed (committed, rolled back or disposed); " +
                "begin a new transaction for further work.");

        if (!ReferenceEquals(_activeNativeTransaction, transaction))
            throw new InvalidOperationException(
                "The supplied native transaction is not this executor's active transaction; only the " +
                "transaction returned by BeginNativeTransactionAsync() on this executor runs the insert.");

        transaction.ThrowIfBegunSynchronously("execute the insert", "use ExecuteInsertReturning synchronously instead");
        cancellationToken.ThrowIfCancellationRequested();

        return await ExecuteInsertReturningAsyncCore(insert, transaction, cancellationToken).ConfigureAwait(false);
    }

    private (string Sql, PgInline.PgParameter[] Parameters, Func<IPgInlineRow, TResult> Mapper)
        PrepareInsertReturning<TEntity, TResult>(InsertReturningBuilder<TEntity, TResult> insert)
    {
        var context = insert.ReturningContext;
        if (context is not DataContext dataContextDialect || dataContextDialect.Dialect is not PostgresDialect)
            throw new ArgumentException(
                "The PgInline INSERT … RETURNING path requires a database context whose dialect is PostgreSQL; the builder's context renders a different dialect or is not a database context.",
                nameof(insert));

        var dialect = (PostgresDialect)dataContextDialect.Dialect;

        if (insert.IsIdentityFunctionForm)
            throw new NotSupportedException(
                "The PgInline INSERT … RETURNING path does not execute the identity-function terminal form (ReturningIdentity() without a column selector); use Returning()/Returning(projection) or ReturningIdentity(selector)/ReturningKey() for a row-returning insert.");

        insert.ValidateReturningFilters();

        var command = insert.BuildMutationCommand();

        if (command.MappingVariant != MappingVariant.Default)
            throw new NotSupportedException(
                "The PgInline INSERT … RETURNING path does not route mapping variants yet; execute the insert under the default variant.");

        if (command.OutputInto is not null)
            throw new NotSupportedException(
                "The PgInline INSERT … RETURNING path does not execute OUTPUT … INTO; return the rows to the caller instead.");

        if (command.ConflictSelect is not null && dialect is not SqlDialectBase { SupportsOnConflictDoSelect: true })
            throw new NotSupportedException(
                "The PgInline INSERT … RETURNING path executes ON CONFLICT DO SELECT only when the configured PostgreSQL dialect targets PostgreSQL 19 or later; the current dialect does not support that conflict-select form.");

        if (command.IsBulkReturning || command.KeepIdentity)
            throw new NotSupportedException(
                "The PgInline INSERT … RETURNING path does not execute bulk-returning or identity-override inserts; build a plain or RETURNING insert instead.");

        if (command.DynamicColumns is not null)
            throw new NotSupportedException(
                "The PgInline INSERT … RETURNING path does not write dynamic columns yet; insert the mapped columns only.");

        if (command.ReturningColumns is not { Count: > 0 })
            throw new NotSupportedException(
                "The PgInline INSERT … RETURNING path requires a RETURNING projection; the insert returns no columns.");

        foreach (var column in command.Columns)
            foreach (var value in column.Values)
                if (value.IsColumn)
                    throw new NotSupportedException(
                        $"The PgInline INSERT … RETURNING path does not bind column-reference values (column '{column.Property.PropertyInfo.Name}'); pass a plain value instead.");

        if (context is ITransactionManager transactionManager && transactionManager.CurrentTransaction is not null)
            throw new NotSupportedException(
                "The PgInline INSERT … RETURNING path does not join an open ADO.NET transaction; commit or roll it back first. " +
                "The native-transaction overload does not accept an open ADO.NET transaction either.");

        if (dataContextDialect.HasEntityAccessPolicy || DataContext.StaticEntityAccessPolicies is { Length: > 0 })
            throw new NotSupportedException(
                "The PgInline INSERT … RETURNING path does not evaluate entity-access policies yet and refuses to bypass them silently.");

        // Neutral planning: the mutation renderer produces the statement and the parameter
        // descriptors (name + CLR value) without constructing any DbCommand/DbParameter.
        var neutral = dataContextDialect.PrepareNeutralMutation(command);
        var (names, pgParameters) = ConvertParameters(neutral.Parameters);
        var sql = PgInlineSqlTranslator.Translate(neutral.Sql, names);

        // Build (and thereby validate) the RETURNING mapper BEFORE executing the mutation:
        // every mapped rejection branch (LOB-streaming, converter, unmapped column type) must
        // refuse the insert before any data changes, never after the write. This ordering is
        // DML-specific; the read-only ToList path has no write to protect.
        var mapper = BuildMapper<TResult>(insert.ReturningSelectList, insert.ReturningOneColumn, dialect);

        return (sql, pgParameters, mapper);
    }

    private List<TResult> ExecuteInsertReturningCore<TEntity, TResult>(
        InsertReturningBuilder<TEntity, TResult> insert,
        PgInlinePostgresTransaction? nativeTransaction)
    {
        var (sql, pgParameters, mapper) = PrepareInsertReturning(insert);

        var result = nativeTransaction is null
            ? QueryPrepared(sql, pgParameters, storeInCache: true)
            : nativeTransaction.Inner.Query(sql, pgParameters);
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    private async Task<List<TResult>> ExecuteInsertReturningAsyncCore<TEntity, TResult>(
        InsertReturningBuilder<TEntity, TResult> insert,
        PgInlinePostgresTransaction transaction,
        CancellationToken cancellationToken)
    {
        // Same preparation as the synchronous core: every refusal above (unsupported shapes,
        // policies, an open ADO.NET transaction, an unsupported RETURNING mapping) happens
        // before dispatch, so a refused async insert changes no data and leaves the active
        // transaction's outcome unchanged. Only the dispatch itself is asynchronous here.
        var (sql, pgParameters, mapper) = PrepareInsertReturning(insert);

        var result = await transaction.Inner
            .QueryAsync(sql, new global::PgInline.PgCommandOptions(cancellationToken, null), pgParameters)
            .ConfigureAwait(false);
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    /// <summary>
    /// Executes a simple parameterized single-table <c>UPDATE … WHERE … RETURNING</c> built
    /// through Nextorm (<see cref="UpdateReturningBuilder{TEntity, TResult}"/> from
    /// <c>Returning()</c>/<c>Returning(projection)</c>) on the owned PgInline engine and
    /// materialises the rows the statement itself returns. Only rows matching the explicit
    /// predicate are changed, and the typed result comes from that same mutation's
    /// <c>RETURNING</c> clause. The statement text and parameter values come from the same
    /// PostgreSQL mutation renderer the Npgsql path uses, rendered through the neutral
    /// (ADO-free) seam; execution and reading use only the PgInline API.
    /// </summary>
    /// <typeparam name="TEntity">The updated entity type.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="update">The returning update builder; its context supplies the dialect and planning and is never connected on this path.</param>
    /// <returns>The rows returned by the update's <c>RETURNING</c> clause, materialised in result-set order.</returns>
    /// <exception cref="ArgumentException">The builder's context does not use a PostgreSQL dialect.</exception>
    /// <exception cref="NotSupportedException">
    /// The update or context needs a facility outside this slice (no explicit limiting predicate,
    /// a join or CTE in the predicate source, a column-reference or expression assignment, a
    /// converter-backed written column, <c>OUTPUT … INTO</c>, dynamic columns, a non-default
    /// mapping variant, an open transaction, entity-access policies, or a parameter/column type
    /// with no PgInline mapping). The refusal happens before any data is changed.
    /// </exception>
    public List<TResult> ExecuteUpdateReturning<TEntity, TResult>(UpdateReturningBuilder<TEntity, TResult> update)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(update);
        ThrowIfNativeTransactionActive("UPDATE … RETURNING");

        return ExecuteUpdateReturningCore(update, nativeTransaction: null);
    }

    /// <summary>
    /// Executes the same simple parameterized single-table <c>UPDATE … WHERE … RETURNING</c> as
    /// <see cref="ExecuteUpdateReturning{TEntity, TResult}(UpdateReturningBuilder{TEntity, TResult})"/>,
    /// but inside the consumer-owned native transaction <paramref name="transaction"/>: the
    /// statement runs on that transaction's PgInline session, only rows matching the explicit
    /// predicate are changed, and the returned rows are materialised from that same mutation.
    /// Updating does not end the transaction; nothing is persisted until the consumer commits, and
    /// rolling the transaction back (or disposing its handle) undoes the update. All of the
    /// non-transactional overload's pre-write refusals apply unchanged, before any data is changed.
    /// </summary>
    /// <typeparam name="TEntity">The updated entity type.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="update">The returning update builder; its context supplies the dialect and planning and is never connected on this path.</param>
    /// <param name="transaction">The active native transaction begun on this executor.</param>
    /// <returns>The rows returned by the update's <c>RETURNING</c> clause, materialised in result-set order.</returns>
    /// <exception cref="ArgumentException">
    /// The builder's context does not use a PostgreSQL dialect, or <paramref name="transaction"/>
    /// belongs to a different executor.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="transaction"/> is already completed or is not this executor's active transaction.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The update or context needs a facility outside this slice (the same refusals as the
    /// non-transactional overload). The refusal happens before any data is changed and does not
    /// change the active transaction's outcome.
    /// </exception>
    public List<TResult> ExecuteUpdateReturning<TEntity, TResult>(
        UpdateReturningBuilder<TEntity, TResult> update,
        PgInlinePostgresTransaction transaction)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(update);
        ArgumentNullException.ThrowIfNull(transaction);

        if (!ReferenceEquals(transaction.Owner, this))
            throw new ArgumentException(
                "The supplied native transaction belongs to a different PgInlinePostgresExecutor; begin the " +
                "transaction on the executor that runs the update.", nameof(transaction));

        if (transaction.IsCompleted)
            throw new InvalidOperationException(
                "The supplied native transaction is already completed (committed, rolled back or disposed); " +
                "begin a new transaction for further work.");

        if (!ReferenceEquals(_activeNativeTransaction, transaction))
            throw new InvalidOperationException(
                "The supplied native transaction is not this executor's active transaction; only the " +
                "transaction returned by BeginNativeTransaction() on this executor runs the update.");

        transaction.ThrowIfBegunAsync("execute the update", "async UPDATE is not supported synchronously; use ExecuteUpdateReturningAsync instead");

        return ExecuteUpdateReturningCore(update, transaction);
    }

    private (string Sql, PgInline.PgParameter[] Parameters, Func<IPgInlineRow, TResult> Mapper)
        PrepareUpdateReturning<TEntity, TResult>(UpdateReturningBuilder<TEntity, TResult> update)
    {
        var context = update.DataContext;
        if (context is not DataContext dataContextDialect || dataContextDialect.Dialect is not PostgresDialect)
            throw new ArgumentException(
                "The PgInline UPDATE … RETURNING path requires a database context whose dialect is PostgreSQL; the builder's context renders a different dialect or is not a database context.",
                nameof(update));

        var dialect = (PostgresDialect)dataContextDialect.Dialect;

        if (update.HasOutputInto)
            throw new NotSupportedException(
                "The PgInline UPDATE … RETURNING path does not execute OUTPUT … INTO; return the rows to the caller instead.");

        var command = (UpdateCommand)update.BuildMutationCommand();

        if (command.MappingVariant != MappingVariant.Default)
            throw new NotSupportedException(
                "The PgInline UPDATE … RETURNING path does not route mapping variants yet; execute the update under the default variant.");

        if (command.ReturningColumns is not { Count: > 0 })
            throw new NotSupportedException(
                "The PgInline UPDATE … RETURNING path requires a RETURNING projection; the update returns no columns.");

        if (command.OutputInto is not null)
            throw new NotSupportedException(
                "The PgInline UPDATE … RETURNING path does not execute OUTPUT … INTO; return the rows to the caller instead.");

        if (command.DynamicColumns is not null)
            throw new NotSupportedException(
                "The PgInline UPDATE … RETURNING path does not write dynamic columns yet; update the mapped columns only.");

        if (command.HasManagedTemporaryTarget)
            throw new NotSupportedException(
                "The PgInline UPDATE … RETURNING path does not execute updates on managed temporary targets; update a mapped table instead.");

        if (command.Source.Joins is { Length: > 0 })
            throw new NotSupportedException(
                "The PgInline UPDATE … RETURNING path does not execute UPDATE with a JOIN; build a single-table update instead.");

        if (command.Source.Ctes is { Count: > 0 })
            throw new NotSupportedException(
                "The PgInline UPDATE … RETURNING path does not execute updates whose predicate source carries a CTE; build a plain single-table update instead.");

        if (!update.HasExplicitPredicate && command.Keys is not { Count: > 0 })
            throw new NotSupportedException(
                "The PgInline UPDATE … RETURNING path requires an explicit limiting predicate; call Where(...) so only matching rows are updated.");

        if (context is ITransactionManager transactionManager && transactionManager.CurrentTransaction is not null)
            throw new NotSupportedException(
                "The PgInline UPDATE … RETURNING path does not join an open ADO.NET transaction; commit or roll it back first. " +
                "The native-transaction overload does not accept an open ADO.NET transaction either.");

        if (dataContextDialect.HasEntityAccessPolicy || DataContext.StaticEntityAccessPolicies is { Length: > 0 })
            throw new NotSupportedException(
                "The PgInline UPDATE … RETURNING path does not evaluate entity-access policies yet and refuses to bypass them silently.");

        // Neutral planning: the mutation renderer produces the statement and the parameter
        // descriptors (name + CLR value) without constructing any DbCommand/DbParameter.
        var neutral = dataContextDialect.PrepareNeutralMutation(command);
        var (names, pgParameters) = ConvertParameters(neutral.Parameters);
        var sql = PgInlineSqlTranslator.Translate(neutral.Sql, names);

        // Build (and thereby validate) the RETURNING mapper BEFORE executing the mutation:
        // every mapped rejection branch (LOB-streaming, converter, unmapped column type) must
        // refuse the update before any data changes, never after the write.
        var mapper = BuildMapper<TResult>(update.ReturningSelectList, update.ReturningOneColumn, dialect);

        return (sql, pgParameters, mapper);
    }

    private List<TResult> ExecuteUpdateReturningCore<TEntity, TResult>(
        UpdateReturningBuilder<TEntity, TResult> update,
        PgInlinePostgresTransaction? nativeTransaction)
    {
        var (sql, pgParameters, mapper) = PrepareUpdateReturning(update);

        var result = nativeTransaction is null
            ? QueryPrepared(sql, pgParameters, storeInCache: true)
            : nativeTransaction.Inner.Query(sql, pgParameters);
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    /// <summary>
    /// Asynchronously executes the same simple parameterized single-table <c>UPDATE … WHERE … RETURNING</c>
    /// as <see cref="ExecuteUpdateReturning{TEntity, TResult}(UpdateReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/>,
    /// but inside the consumer-owned native transaction <paramref name="transaction"/> begun with
    /// <see cref="BeginNativeTransactionAsync()"/>: the statement is dispatched through that
    /// transaction's asynchronous PgInline query, only rows matching the explicit predicate are
    /// changed, and the returned rows are materialised from that same mutation. Updating does
    /// not end the transaction; nothing is persisted until the consumer ends the transaction with
    /// <see cref="PgInlinePostgresTransaction.CommitAsync()"/>; rolling it back asynchronously (or
    /// disposing its handle) undoes the update. Valid only on an asynchronously begun transaction —
    /// a synchronously begun one refuses this entry before any database I/O, without joining or
    /// ending it. All of the non-transactional overload's pre-write refusals apply unchanged,
    /// before any data is changed.
    /// </summary>
    /// <typeparam name="TEntity">The updated entity type.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="update">The returning update builder; its context supplies the dialect and planning and is never connected on this path.</param>
    /// <param name="transaction">The active native transaction begun asynchronously on this executor.</param>
    /// <returns>A task yielding the rows returned by the update's <c>RETURNING</c> clause, materialised in result-set order.</returns>
    /// <exception cref="ArgumentException">
    /// The builder's context does not use a PostgreSQL dialect, or <paramref name="transaction"/>
    /// belongs to a different executor.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="transaction"/> is already completed, is not this executor's active
    /// transaction, or was begun synchronously.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The update or context needs a facility outside this slice (the same refusals as the
    /// non-transactional overload). The refusal happens before any data is changed and does not
    /// change the active transaction's outcome.
    /// </exception>
    public Task<List<TResult>> ExecuteUpdateReturningAsync<TEntity, TResult>(
        UpdateReturningBuilder<TEntity, TResult> update,
        PgInlinePostgresTransaction transaction)
        => ExecuteUpdateReturningAsync(update, transaction, CancellationToken.None);

    /// <summary>
    /// Asynchronously executes <paramref name="update"/> inside the active asynchronous native
    /// transaction with cancellation support; see
    /// <see cref="ExecuteUpdateReturningAsync{TEntity, TResult}(UpdateReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/>.
    /// A pre-cancelled token refuses the call before any database I/O without changing data or
    /// ending the transaction.
    /// </summary>
    /// <typeparam name="TEntity">The updated entity type.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="update">The returning update builder.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <param name="cancellationToken">Cancels preparation and execution.</param>
    /// <returns>A task yielding the rows returned by the update's RETURNING clause.</returns>
    public async Task<List<TResult>> ExecuteUpdateReturningAsync<TEntity, TResult>(
        UpdateReturningBuilder<TEntity, TResult> update,
        PgInlinePostgresTransaction transaction,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(update);
        ArgumentNullException.ThrowIfNull(transaction);

        if (!ReferenceEquals(transaction.Owner, this))
            throw new ArgumentException(
                "The supplied native transaction belongs to a different PgInlinePostgresExecutor; begin the " +
                "transaction on the executor that runs the update.", nameof(transaction));

        if (transaction.IsCompleted)
            throw new InvalidOperationException(
                "The supplied native transaction is already completed (committed, rolled back or disposed); " +
                "begin a new transaction for further work.");

        if (!ReferenceEquals(_activeNativeTransaction, transaction))
            throw new InvalidOperationException(
                "The supplied native transaction is not this executor's active transaction; only the " +
                "transaction returned by BeginNativeTransactionAsync() on this executor runs the update.");

        transaction.ThrowIfBegunSynchronously("execute the update", "use ExecuteUpdateReturning synchronously instead");
        cancellationToken.ThrowIfCancellationRequested();

        return await ExecuteUpdateReturningAsyncCore(update, transaction, cancellationToken).ConfigureAwait(false);
    }

    private async Task<List<TResult>> ExecuteUpdateReturningAsyncCore<TEntity, TResult>(
        UpdateReturningBuilder<TEntity, TResult> update,
        PgInlinePostgresTransaction transaction,
        CancellationToken cancellationToken)
    {
        // Same preparation as the synchronous core: every refusal above (unsupported shapes,
        // policies, an open ADO.NET transaction, an unsupported RETURNING mapping) happens
        // before dispatch, so a refused async update changes no data and leaves the active
        // transaction's outcome unchanged. Only the dispatch itself is asynchronous here.
        var (sql, pgParameters, mapper) = PrepareUpdateReturning(update);

        var result = await transaction.Inner
            .QueryAsync(sql, new global::PgInline.PgCommandOptions(cancellationToken, null), pgParameters)
            .ConfigureAwait(false);
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    /// <summary>
    /// Executes a simple parameterized single-table <c>DELETE … WHERE … RETURNING</c> built
    /// through Nextorm (<see cref="DeleteReturningBuilder{TEntity, TResult}"/> from
    /// <c>Returning()</c>/<c>Returning(projection)</c>) on the owned PgInline engine and
    /// materialises the rows the statement itself returns. Only rows matching the explicit
    /// predicate are deleted, and the typed result comes from that same mutation's
    /// <c>RETURNING</c> clause; when nothing matches, nothing is deleted and no row is returned.
    /// The statement text and parameter values come from the same PostgreSQL mutation renderer
    /// the Npgsql path uses, rendered through the neutral (ADO-free) seam; execution and reading
    /// use only the PgInline API.
    /// </summary>
    /// <typeparam name="TEntity">The deleted entity type.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="delete">The returning delete builder; its context supplies the dialect and planning and is never connected on this path.</param>
    /// <returns>The rows returned by the delete's <c>RETURNING</c> clause, materialised in result-set order; empty when no row matched.</returns>
    /// <exception cref="ArgumentException">The builder's context does not use a PostgreSQL dialect.</exception>
    /// <exception cref="NotSupportedException">
    /// The delete or context needs a facility outside this slice (no explicit limiting predicate,
    /// a full-table <c>All()</c> delete, a bounded <c>Limit()</c>/ordered delete, a key-only delete,
    /// a join or CTE in the predicate source, <c>OUTPUT … INTO</c>, a non-default mapping variant,
    /// an open transaction, entity-access policies, or a parameter/column type with no PgInline
    /// mapping). The refusal happens before any data is changed.
    /// </exception>
    public List<TResult> ExecuteDeleteReturning<TEntity, TResult>(DeleteReturningBuilder<TEntity, TResult> delete)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(delete);
        ThrowIfNativeTransactionActive("DELETE … RETURNING");

        return ExecuteDeleteReturningCore(delete, nativeTransaction: null);
    }

    /// <summary>
    /// Executes the same simple parameterized single-table <c>DELETE … WHERE … RETURNING</c> as
    /// <see cref="ExecuteDeleteReturning{TEntity, TResult}(DeleteReturningBuilder{TEntity, TResult})"/>,
    /// but inside the consumer-owned native transaction <paramref name="transaction"/>: the
    /// statement runs on that transaction's PgInline session, only rows matching the explicit
    /// predicate are deleted, and the returned rows are materialised from that same mutation.
    /// Deleting does not end the transaction; nothing is persisted until the consumer commits, and
    /// rolling the transaction back (or disposing its handle) restores the deleted row. All of the
    /// non-transactional overload's pre-write refusals apply unchanged, before any data is changed.
    /// </summary>
    /// <typeparam name="TEntity">The deleted entity type.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="delete">The returning delete builder; its context supplies the dialect and planning and is never connected on this path.</param>
    /// <param name="transaction">The active native transaction begun on this executor.</param>
    /// <returns>The rows returned by the delete's <c>RETURNING</c> clause, materialised in result-set order; empty when no row matched.</returns>
    /// <exception cref="ArgumentException">
    /// The builder's context does not use a PostgreSQL dialect, or <paramref name="transaction"/>
    /// belongs to a different executor.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="transaction"/> is already completed or is not this executor's active transaction.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The delete or context needs a facility outside this slice (the same refusals as the
    /// non-transactional overload). The refusal happens before any data is changed and does not
    /// change the active transaction's outcome.
    /// </exception>
    public List<TResult> ExecuteDeleteReturning<TEntity, TResult>(
        DeleteReturningBuilder<TEntity, TResult> delete,
        PgInlinePostgresTransaction transaction)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(delete);
        ArgumentNullException.ThrowIfNull(transaction);

        if (!ReferenceEquals(transaction.Owner, this))
            throw new ArgumentException(
                "The supplied native transaction belongs to a different PgInlinePostgresExecutor; begin the " +
                "transaction on the executor that runs the delete.", nameof(transaction));

        if (transaction.IsCompleted)
            throw new InvalidOperationException(
                "The supplied native transaction is already completed (committed, rolled back or disposed); " +
                "begin a new transaction for further work.");

        if (!ReferenceEquals(_activeNativeTransaction, transaction))
            throw new InvalidOperationException(
                "The supplied native transaction is not this executor's active transaction; only the " +
                "transaction returned by BeginNativeTransaction() on this executor runs the delete.");

        transaction.ThrowIfBegunAsync("execute the delete", "async DELETE is not supported synchronously; use ExecuteDeleteReturningAsync instead");

        return ExecuteDeleteReturningCore(delete, transaction);
    }

    private (string Sql, PgInline.PgParameter[] Parameters, Func<IPgInlineRow, TResult> Mapper)
        PrepareDeleteReturning<TEntity, TResult>(DeleteReturningBuilder<TEntity, TResult> delete)
    {
        var context = delete.DataContext;
        if (context is not DataContext dataContextDialect || dataContextDialect.Dialect is not PostgresDialect)
            throw new ArgumentException(
                "The PgInline DELETE … RETURNING path requires a database context whose dialect is PostgreSQL; the builder's context renders a different dialect or is not a database context.",
                nameof(delete));

        var dialect = (PostgresDialect)dataContextDialect.Dialect;

        if (delete.HasOutputInto)
            throw new NotSupportedException(
                "The PgInline DELETE … RETURNING path does not execute OUTPUT … INTO; return the rows to the caller instead.");

        if (delete.HasBoundedDelete)
            throw new NotSupportedException(
                "The PgInline DELETE … RETURNING path does not execute a bounded Limit() or ordered delete; call Where(...) without Limit() so the predicate alone selects the deleted rows.");

        if (!delete.HasExplicitPredicate && !delete.IsAll)
            throw new NotSupportedException(
                "The PgInline DELETE … RETURNING path requires an explicit limiting predicate or an explicit full-table All() delete; call Where(...) or All(...) so the target rows are explicit.");

        var command = (DeleteCommand)delete.BuildMutationCommand();

        if (command.MappingVariant != MappingVariant.Default)
            throw new NotSupportedException(
                "The PgInline DELETE … RETURNING path does not route mapping variants yet; execute the delete under the default variant.");

        if (command.ReturningColumns is not { Count: > 0 })
            throw new NotSupportedException(
                "The PgInline DELETE … RETURNING path requires a RETURNING projection; the delete returns no columns.");

        if (command.OutputInto is not null)
            throw new NotSupportedException(
                "The PgInline DELETE … RETURNING path does not execute OUTPUT … INTO; return the rows to the caller instead.");

        if (command.Keys is { Count: > 0 })
            throw new NotSupportedException(
                "The PgInline DELETE … RETURNING path does not execute a key-only delete; call Where(...) so the predicate selects the deleted rows.");

        if (command.BoundedKeys is not null)
            throw new NotSupportedException(
                "The PgInline DELETE … RETURNING path does not execute a bounded Limit() delete; call Where(...) without Limit().");

        if (command.Condition is { } condition)
        {
            if (condition.Joins is { Length: > 0 })
                throw new NotSupportedException(
                    "The PgInline DELETE … RETURNING path does not execute DELETE with a JOIN; build a single-table delete instead.");

            if (condition.Ctes is { Count: > 0 })
                throw new NotSupportedException(
                    "The PgInline DELETE … RETURNING path does not execute deletes whose predicate source carries a CTE; build a plain single-table delete instead.");

            if (condition.HasTemporarySource())
                throw new NotSupportedException(
                    "The PgInline DELETE … RETURNING path does not execute deletes over temporary sources; build a plain single-table delete instead.");

            if (!condition.Paging.IsEmpty || condition.Sorting is { Length: > 0 })
                throw new NotSupportedException(
                    "The PgInline DELETE … RETURNING path does not execute a bounded Limit() or ordered delete; call Where(...) without Limit() or ordering.");
        }

        if (context is ITransactionManager transactionManager && transactionManager.CurrentTransaction is not null)
            throw new NotSupportedException(
                "The PgInline DELETE … RETURNING path does not join an open ADO.NET transaction; commit or roll it back first. " +
                "The native-transaction overload does not accept an open ADO.NET transaction either.");

        if (dataContextDialect.HasEntityAccessPolicy || DataContext.StaticEntityAccessPolicies is { Length: > 0 })
            throw new NotSupportedException(
                "The PgInline DELETE … RETURNING path does not evaluate entity-access policies yet and refuses to bypass them silently.");

        // Neutral planning: the mutation renderer produces the statement and the parameter
        // descriptors (name + CLR value) without constructing any DbCommand/DbParameter.
        var neutral = dataContextDialect.PrepareNeutralMutation(command);
        var (names, pgParameters) = ConvertParameters(neutral.Parameters);
        var sql = PgInlineSqlTranslator.Translate(neutral.Sql, names);

        // Build (and thereby validate) the RETURNING mapper BEFORE executing the mutation:
        // every mapped rejection branch (LOB-streaming, converter, unmapped column type) must
        // refuse the delete before any data changes, never after the write.
        var mapper = BuildMapper<TResult>(delete.ReturningSelectList, delete.ReturningOneColumn, dialect);

        return (sql, pgParameters, mapper);
    }

    private List<TResult> ExecuteDeleteReturningCore<TEntity, TResult>(
        DeleteReturningBuilder<TEntity, TResult> delete,
        PgInlinePostgresTransaction? nativeTransaction)
    {
        var (sql, pgParameters, mapper) = PrepareDeleteReturning(delete);

        var result = nativeTransaction is null
            ? QueryPrepared(sql, pgParameters, storeInCache: true)
            : nativeTransaction.Inner.Query(sql, pgParameters);
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    /// <summary>
    /// Asynchronously executes the same simple parameterized single-table <c>DELETE … WHERE … RETURNING</c>
    /// as <see cref="ExecuteDeleteReturning{TEntity, TResult}(DeleteReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/>,
    /// but inside the consumer-owned native transaction <paramref name="transaction"/> begun with
    /// <see cref="BeginNativeTransactionAsync()"/>: the statement is dispatched through that
    /// transaction's asynchronous PgInline query, only rows matching the explicit predicate are
    /// deleted, and the returned rows are materialised from that same mutation (empty when no row
    /// matched). Deleting does not end the transaction; nothing is persisted until the consumer
    /// ends the transaction with <see cref="PgInlinePostgresTransaction.CommitAsync()"/>; rolling it
    /// back asynchronously (or disposing its handle) restores the deleted row. Valid only on an
    /// asynchronously begun transaction — a synchronously begun one refuses this entry before any
    /// database I/O, without joining or ending it. All of the non-transactional overload's
    /// pre-write refusals apply unchanged, before any data is changed.
    /// </summary>
    /// <typeparam name="TEntity">The deleted entity type.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="delete">The returning delete builder; its context supplies the dialect and planning and is never connected on this path.</param>
    /// <param name="transaction">The active native transaction begun asynchronously on this executor.</param>
    /// <returns>A task yielding the rows returned by the delete's <c>RETURNING</c> clause, materialised in result-set order; empty when no row matched.</returns>
    /// <exception cref="ArgumentException">
    /// The builder's context does not use a PostgreSQL dialect, or <paramref name="transaction"/>
    /// belongs to a different executor.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="transaction"/> is already completed, is not this executor's active
    /// transaction, or was begun synchronously.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// The delete or context needs a facility outside this slice (the same refusals as the
    /// non-transactional overload). The refusal happens before any data is changed and does not
    /// change the active transaction's outcome.
    /// </exception>
    public Task<List<TResult>> ExecuteDeleteReturningAsync<TEntity, TResult>(
        DeleteReturningBuilder<TEntity, TResult> delete,
        PgInlinePostgresTransaction transaction)
        => ExecuteDeleteReturningAsync(delete, transaction, CancellationToken.None);

    /// <summary>
    /// Asynchronously executes <paramref name="delete"/> inside the active asynchronous native
    /// transaction with cancellation support; see
    /// <see cref="ExecuteDeleteReturningAsync{TEntity, TResult}(DeleteReturningBuilder{TEntity, TResult}, PgInlinePostgresTransaction)"/>.
    /// A pre-cancelled token refuses the call before any database I/O without changing data or
    /// ending the transaction.
    /// </summary>
    /// <typeparam name="TEntity">The deleted entity type.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="delete">The returning delete builder.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <param name="cancellationToken">Cancels preparation and execution.</param>
    /// <returns>A task yielding the rows returned by the delete's RETURNING clause.</returns>
    public async Task<List<TResult>> ExecuteDeleteReturningAsync<TEntity, TResult>(
        DeleteReturningBuilder<TEntity, TResult> delete,
        PgInlinePostgresTransaction transaction,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(delete);
        ArgumentNullException.ThrowIfNull(transaction);

        if (!ReferenceEquals(transaction.Owner, this))
            throw new ArgumentException(
                "The supplied native transaction belongs to a different PgInlinePostgresExecutor; begin the " +
                "transaction on the executor that runs the delete.", nameof(transaction));

        if (transaction.IsCompleted)
            throw new InvalidOperationException(
                "The supplied native transaction is already completed (committed, rolled back or disposed); " +
                "begin a new transaction for further work.");

        if (!ReferenceEquals(_activeNativeTransaction, transaction))
            throw new InvalidOperationException(
                "The supplied native transaction is not this executor's active transaction; only the " +
                "transaction returned by BeginNativeTransactionAsync() on this executor runs the delete.");

        transaction.ThrowIfBegunSynchronously("execute the delete", "use ExecuteDeleteReturning synchronously instead");
        cancellationToken.ThrowIfCancellationRequested();

        return await ExecuteDeleteReturningAsyncCore(delete, transaction, cancellationToken).ConfigureAwait(false);
    }

    private async Task<List<TResult>> ExecuteDeleteReturningAsyncCore<TEntity, TResult>(
        DeleteReturningBuilder<TEntity, TResult> delete,
        PgInlinePostgresTransaction transaction,
        CancellationToken cancellationToken)
    {
        // Same preparation as the synchronous core: every refusal above (unsupported shapes,
        // policies, an open ADO.NET transaction, an unsupported RETURNING mapping) happens
        // before dispatch, so a refused async delete changes no data and leaves the active
        // transaction's outcome unchanged. Only the dispatch itself is asynchronous here.
        var (sql, pgParameters, mapper) = PrepareDeleteReturning(delete);

        var result = await transaction.Inner
            .QueryAsync(sql, new global::PgInline.PgCommandOptions(cancellationToken, null), pgParameters)
            .ConfigureAwait(false);
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    /// <summary>Executes a parameterless setup statement (DDL / seed data) on the owned engine.</summary>
    /// <param name="sql">The statement text.</param>
    internal void Execute(string sql)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _engine.Execute(sql);
    }

    /// <summary>Reads the first column of the first row of a parameterless statement as <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">The scalar result type.</typeparam>
    /// <param name="sql">The statement text.</param>
    /// <returns>The scalar value.</returns>
    internal T Scalar<T>(string sql)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _engine.Scalar<T>(sql, []);
    }

    /// <summary>
    /// Disposes the owned PgInline engine. An active native transaction is rolled back first
    /// (disposing its handle does the same), so no transaction outlives the executor.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        try
        {
            _activeNativeTransaction?.Dispose();
            _activeNativeTransaction = null;
            DisposePreparedPlans();
        }
        finally
        {
            _engine.Dispose();
        }
    }

    /// <summary>Asynchronously disposes the owned PgInline engine.</summary>
    /// <returns>A task that completes when the engine is disposed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;
        try
        {
            if (_activeNativeTransaction is { } transaction)
            {
                await transaction.DisposeAsync().ConfigureAwait(false);
                _activeNativeTransaction = null;
            }

            await DisposePreparedPlansAsync().ConfigureAwait(false);
        }
        finally
        {
            await _engine.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static Func<IPgInlineRow, TResult> BuildMapper<TResult>(SelectExpression[] selectList, bool oneColumn, PostgresDialect dialect, bool streaming = false)
    {
        var param = Expression.Parameter(typeof(IPgInlineRow), "row");
        Expression body;
        if (oneColumn)
        {
            body = MapColumn(selectList[0], param, dialect, streaming);
            if (body.Type != typeof(TResult))
                body = ArrayResultConverter.EmitConvert(body, typeof(TResult));
        }
        else
        {
            body = RowMaterializerBuilder.Build(
                typeof(TResult),
                param,
                selectList,
                ignoreColumns: false,
                column => MapColumn(column, param, dialect, streaming),
                mapDynamicColumns: null,
                isNull: column => Expression.Call(param, IsDBNullMI, Expression.Constant(column.Index)),
                allowImplicitStructMemberInit: true);
        }

        return Expression.Lambda<Func<IPgInlineRow, TResult>>(body, param).Compile();
    }

    private static Expression MapColumn(SelectExpression column, Expression param, PostgresDialect dialect, bool streaming = false)
    {
        if (column.IsLobStreaming)
        {
            if (!streaming)
                throw new NotSupportedException(
                    $"Column '{column.PropertyName}' is a streaming LOB column and cannot be materialized by the buffered PgInline query path; stream the row with Stream/StreamAsync, or read the value as buffered byte[]/string.");

            return MapStreamingColumn(column, param);
        }

        if (column.Converter is { } converter)
            return MapConvertedColumn(column, param, converter, dialect);

        var readType = column.ReaderType ?? column.PropertyType;
        var realType = Nullable.GetUnderlyingType(readType) ?? readType;
        var index = Expression.Constant(column.Index);

        Expression getter;
        if (column.IsWideCountNarrowed && realType == typeof(int))
        {
            var raw = Expression.Call(param, GetInt64MI, index);
            getter = Expression.Call(ToInt32MI, raw);
        }
        else if (realType == typeof(int[]))
        {
            getter = Expression.Call(ParseInt32ArrayMI, Expression.Call(param, GetTextMI, index));
        }
        else if (TryVectorGetter(realType, param, index, out var vectorGetter))
        {
            getter = vectorGetter;
        }
        else if (realType.IsEnum)
        {
            var underlying = Enum.GetUnderlyingType(realType);
            var raw = Expression.Call(param, AccessorFor(underlying, column), index);
            getter = Expression.Convert(raw, realType);
        }
        else
        {
            getter = Expression.Call(param, AccessorFor(realType, column), index);
        }

        return ApplyNullPolicy(column, getter, param);
    }

    private static Expression MapStreamingColumn(SelectExpression column, Expression param)
    {
        if (column.PropertyType != typeof(Stream) && column.PropertyType != typeof(TextReader))
            throw new NotSupportedException(
                $"Streaming LOB column '{column.PropertyName}' has projection type '{column.PropertyType.FullName}'; only Stream and TextReader projections are supported on the PgInline streaming query path.");

        var method = column.PropertyType == typeof(TextReader) ? OpenTextReaderMI : OpenStreamMI;
        Expression call = Expression.Call(param, method, Expression.Constant(column.Index));
        if (column.Nullable)
            return Expression.Condition(
                Expression.Call(param, IsDBNullMI, Expression.Constant(column.Index)),
                Expression.Constant(null, column.PropertyType),
                call);

        return call;
    }

    private static bool TryVectorGetter(Type realType, Expression param, Expression index, out Expression getter)
    {
        MethodInfo? parse = null;
        if (realType == typeof(PgVector))
            parse = PgVectorParseMI;
        else if (realType == typeof(PgHalfVector))
            parse = PgHalfVectorParseMI;
        else if (realType == typeof(PgSparseVector))
            parse = PgSparseVectorParseMI;
        else if (realType == typeof(PgBit))
            parse = PgBitParseMI;
        else if (realType == typeof(Vector))
            parse = VectorFromTextMI;

        if (parse is null)
        {
            getter = null!;
            return false;
        }

        getter = Expression.Call(parse, Expression.Call(param, GetTextMI, index));
        return true;
    }


    private static int[] ParseInt32Array(string? text)
    {
        if (text is null)
            throw new InvalidOperationException(
                "The PgInline query path cannot materialise a null integer[] text value; SQL NULL columns are handled by the null policy before this getter runs.");

        var trimmed = text.Trim();
        if (trimmed.Length < 2 || trimmed[0] != '{' || trimmed[^1] != '}')
            throw new FormatException($"The PgInline query path cannot parse the integer[] text value '{text}'.");

        var inner = trimmed[1..^1];
        if (inner.Length == 0)
            return Array.Empty<int>();

        if (inner.Contains('{') || inner.Contains('}'))
            throw new FormatException("The PgInline query path materialises one-dimensional integer[] values only; multidimensional arrays are not supported.");

        var parts = inner.Split(',');
        var result = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            var token = parts[i].Trim().Trim('"');
            if (string.Equals(token, "NULL", StringComparison.OrdinalIgnoreCase))
                throw new FormatException("The PgInline query path cannot materialise an integer[] containing a NULL element into int[].");
            result[i] = int.Parse(token, CultureInfo.InvariantCulture);
        }

        return result;
    }

    private static Expression MapConvertedColumn(SelectExpression column, Expression param, IPropertyValueConverter converter, PostgresDialect dialect)
    {
        if (converter is IJsonColumnConverter json)
            converter = json.Resolve(dialect);

        var providerType = converter.ProviderType;
        var realProviderType = Nullable.GetUnderlyingType(providerType) ?? providerType;
        var index = Expression.Constant(column.Index);
        Expression providerGetter;
        if (realProviderType == typeof(int[]))
        {
            providerGetter = Expression.Call(ParseInt32ArrayMI, Expression.Call(param, GetTextMI, index));
        }
        else if (TryVectorGetter(realProviderType, param, index, out var vectorGetter))
        {
            providerGetter = vectorGetter;
        }
        else if (realProviderType.IsEnum)
        {
            var underlying = Enum.GetUnderlyingType(realProviderType);
            providerGetter = Expression.Convert(
                Expression.Call(param, AccessorFor(underlying, column), index), realProviderType);
        }
        else
        {
            providerGetter = Expression.Call(param, AccessorFor(realProviderType, column), index);
        }

        if (providerGetter.Type != providerType)
            providerGetter = Expression.Convert(providerGetter, providerType);

        var isDbNull = Expression.Call(param, IsDBNullMI, index);
        Expression Converted(Expression providerValue)
        {
            var converted = Expression.Call(
                Expression.Constant(converter),
                ConvertFromProviderMI,
                Expression.Convert(providerValue, typeof(object)));
            return converted.Type == column.PropertyType
                ? converted
                : Expression.Convert(converted, column.PropertyType);
        }

        if (converter.ConvertsNulls)
        {
            Expression nullProvider = providerType.IsValueType
                ? Expression.Default(providerType)
                : Expression.Constant(null, providerType);
            return Converted(Expression.Condition(isDbNull, nullProvider, providerGetter));
        }

        var result = Converted(providerGetter);
        if (column.Nullable)
            return Expression.Condition(isDbNull, Expression.Constant(null, column.PropertyType), result);
        if (column.DefaultOnNull)
            return Expression.Condition(isDbNull, Expression.Default(column.PropertyType), result);
        return result;
    }

    private static Expression ApplyNullPolicy(SelectExpression column, Expression getter, Expression param)
    {
        var index = Expression.Constant(column.Index);
        if (column.Nullable)
        {
            Expression value = getter.Type == column.PropertyType
                ? getter
                : Expression.Convert(getter, column.PropertyType);
            return Expression.Condition(
                Expression.Call(param, IsDBNullMI, index),
                Expression.Constant(null, column.PropertyType),
                value);
        }

        if (column.DefaultOnNull)
        {
            Expression value = getter.Type == column.PropertyType
                ? getter
                : Expression.Convert(getter, column.PropertyType);
            return Expression.Condition(
                Expression.Call(param, IsDBNullMI, index),
                Expression.Default(column.PropertyType),
                value);
        }

        return getter.Type == column.PropertyType ? getter : Expression.Convert(getter, column.PropertyType);
    }

    private static MethodInfo AccessorFor(Type realType, SelectExpression column)
    {
        if (realType == typeof(short)) return GetInt16MI;
        if (realType == typeof(int)) return GetInt32MI;
        if (realType == typeof(long)) return GetInt64MI;
        if (realType == typeof(string)) return GetStringMI;
        if (realType == typeof(decimal)) return GetDecimalMI;
        if (realType == typeof(bool)) return GetBooleanMI;
        if (realType == typeof(double)) return GetDoubleMI;
        if (realType == typeof(float)) return GetSingleMI;
        if (realType == typeof(DateTime)) return GetDateTimeMI;
        if (realType == typeof(DateTimeOffset)) return GetDateTimeOffsetMI;
        if (realType == typeof(Guid)) return GetGuidMI;
        if (realType == typeof(DateOnly)) return GetDateOnlyMI;
        if (realType == typeof(TimeOnly)) return GetTimeOnlyMI;
        if (realType == typeof(byte[])) return GetByteArrayMI;
        if (realType == typeof(JsonElement)) return GetJsonElementMI;

        throw new NotSupportedException(
            $"Column '{column.PropertyName}' has type '{realType.FullName}', which the buffered PgInline query path does not materialise yet.");
    }
}
