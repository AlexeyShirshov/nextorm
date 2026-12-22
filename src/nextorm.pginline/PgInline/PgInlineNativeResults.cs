using NextORM.Core;
using PgResult = PgInline.PgResult;

namespace NextORM.Postgres;

/// <summary>
/// The buffered result of a provider-native raw command or stored-procedure call executed through
/// the PgInline engine. Cells are read through the engine's typed accessors; no ADO.NET reader or
/// stand-in is created.
/// </summary>
internal sealed class PgInlineRawResult
{
    private readonly PgResult _result;

    internal PgInlineRawResult(PgResult result)
    {
        _result = result ?? throw new ArgumentNullException(nameof(result));
    }

    /// <summary>The column names of the result set, in result order.</summary>
    public IReadOnlyList<string> Columns => _result.Columns;

    /// <summary>The number of rows in the buffered result set.</summary>
    public int RowCount => _result.Rows.Count;

    /// <summary>The affected-row count reported by the engine, or <see langword="null"/> for a query.</summary>
    public long? AffectedRows => _result.AffectedRows;

    /// <summary>The command tag reported by the engine.</summary>
    public string CommandTag => _result.CommandTag;

    /// <summary>Whether the cell at <paramref name="row"/> and <paramref name="ordinal"/> is SQL NULL.</summary>
    /// <param name="row">The zero-based row index.</param>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns><see langword="true"/> when the cell is SQL NULL.</returns>
    public bool IsNull(int row, int ordinal) => _result.IsNull(row, ordinal);

    /// <summary>Reads a cell through the engine's typed accessor.</summary>
    /// <typeparam name="T">The provider-native CLR type.</typeparam>
    /// <param name="row">The zero-based row index.</param>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The cell value.</returns>
    public T Get<T>(int row, int ordinal) => _result.Get<T>(row, ordinal);

    /// <summary>Reads a nullable cell through the engine's typed accessor.</summary>
    /// <typeparam name="T">The provider-native CLR type.</typeparam>
    /// <param name="row">The zero-based row index.</param>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The cell value, or <see langword="null"/> for SQL NULL.</returns>
    public T? GetNullable<T>(int row, int ordinal) where T : struct => _result.GetNullable<T>(row, ordinal);

    /// <summary>Reads a cell as its PostgreSQL text representation.</summary>
    /// <param name="row">The zero-based row index.</param>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns>The text representation of the cell.</returns>
    public string? GetText(int row, int ordinal) => _result.GetText(row, ordinal);

    /// <summary>Reads the first column of the first row as <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">The provider-native CLR type.</typeparam>
    /// <returns>The scalar value.</returns>
    /// <exception cref="InvalidOperationException">The result contains no row.</exception>
    public T Scalar<T>()
    {
        if (_result.Rows.Count == 0)
            throw new InvalidOperationException("The PgInline raw command returned no row to read as a scalar.");

        return _result.Get<T>(0, 0);
    }
}

/// <summary>One parameterised statement of a provider-native PgInline batch.</summary>
internal sealed class PgInlineBatchStatement
{
    /// <summary>Creates a batch statement from its SQL text and parameter descriptors.</summary>
    /// <param name="sql">The parameterised statement text (named <c>@name</c> or positional <c>$n</c> placeholders).</param>
    /// <param name="parameters">The input parameter descriptors referenced by <paramref name="sql"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="sql"/> is null, empty or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is null.</exception>
    public PgInlineBatchStatement(string sql, IReadOnlyList<ProcedureParameter> parameters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(parameters);
        Sql = sql;
        var copy = new ProcedureParameter[parameters.Count];
        for (var i = 0; i < copy.Length; i++)
            copy[i] = parameters[i];
        Parameters = copy;
    }

    /// <summary>Creates a batch statement from its SQL text and parameter list.</summary>
    /// <param name="sql">The parameterised statement text.</param>
    /// <param name="parameters">The input parameter descriptors referenced by <paramref name="sql"/>.</param>
    public PgInlineBatchStatement(string sql, params ProcedureParameter[] parameters)
        : this(sql, (IReadOnlyList<ProcedureParameter>)parameters)
    {
    }

    /// <summary>The parameterised statement text.</summary>
    public string Sql { get; }

    /// <summary>The input parameter descriptors referenced by <see cref="Sql"/>, in binding order.</summary>
    public IReadOnlyList<ProcedureParameter> Parameters { get; }
}

/// <summary>How a PgInline native batch executes its statements.</summary>
internal enum PgInlineBatchMode
{
    /// <summary>Runs the whole batch in one atomic transaction: a failure rolls back every earlier statement.</summary>
    Atomic = 0,

    /// <summary>Runs the statements in order without a batch transaction: a failure stops the batch and keeps earlier statements.</summary>
    Sequential = 1,
}

/// <summary>The rollback outcome reported by a failed PgInline native batch.</summary>
internal enum PgInlineBatchRollback
{
    /// <summary>The engine did not report whether a rollback was performed.</summary>
    NotRequested = 0,

    /// <summary>The batch's earlier statements were rolled back.</summary>
    RolledBack = 1,

    /// <summary>The engine could not determine the rollback outcome.</summary>
    Unknown = 2,
}

/// <summary>The buffered result of a provider-native PgInline batch.</summary>
internal sealed class PgInlineBatchResult
{
    private readonly PgInlineRawResult[] _results;

    internal PgInlineBatchResult(IReadOnlyList<PgResult> results)
    {
        _results = new PgInlineRawResult[results.Count];
        for (var i = 0; i < _results.Length; i++)
            _results[i] = new PgInlineRawResult(results[i]);
    }

    /// <summary>One result per executed statement, in execution order.</summary>
    public IReadOnlyList<PgInlineRawResult> Results => _results;
}

/// <summary>
/// Thrown when a statement of a provider-native PgInline batch fails. Carries the failed statement
/// index, the results completed before the failure and the engine's rollback outcome.
/// </summary>
internal sealed class PgInlineBatchException : Exception
{
    internal PgInlineBatchException(PgInline.PgBatchException inner)
        : base(inner.Message, inner)
    {
        FailedIndex = inner.FailedIndex;
        Rollback = inner.Rollback switch
        {
            PgInline.PgBatchRollback.RolledBack => PgInlineBatchRollback.RolledBack,
            PgInline.PgBatchRollback.Unknown => PgInlineBatchRollback.Unknown,
            _ => PgInlineBatchRollback.NotRequested,
        };
        CompletedResults = new PgInlineBatchResult(inner.CompletedResults).Results;
        CleanupError = inner.CleanupError;
    }

    /// <summary>The zero-based index of the statement that failed.</summary>
    public int FailedIndex { get; }

    /// <summary>The engine's rollback outcome for the failed batch.</summary>
    public PgInlineBatchRollback Rollback { get; }

    /// <summary>The results of the statements that completed before the failure, in execution order.</summary>
    public IReadOnlyList<PgInlineRawResult> CompletedResults { get; }

    /// <summary>The cleanup error reported by the engine, or <see langword="null"/> when cleanup succeeded.</summary>
    public Exception? CleanupError { get; }
}

/// <summary>The outcome of a provider-native PgInline COPY transfer.</summary>
internal sealed class PgInlineCopyResult
{
    internal PgInlineCopyResult(PgInline.PgCopyResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        Rows = result.Rows;
        BytesTransferred = result.BytesTransferred;
        ColumnCount = result.ColumnCount;
        Format = result.Format.ToString();
        CommandTag = result.CommandTag;
    }

    /// <summary>The number of rows transferred by the COPY statement.</summary>
    public long Rows { get; }

    /// <summary>The number of payload bytes transferred by the COPY statement.</summary>
    public long BytesTransferred { get; }

    /// <summary>The number of columns transferred by the COPY statement.</summary>
    public int ColumnCount { get; }

    /// <summary>The wire format used by the transfer (<c>Text</c> or <c>Binary</c>).</summary>
    public string Format { get; }

    /// <summary>The command tag reported by the engine.</summary>
    public string CommandTag { get; }
}

/// <summary>One prepared statement of a fluent PgInline batch: its translated SQL and bound parameter values.</summary>
internal sealed class PgInlineBatchStep
{
    internal PgInlineBatchStep(string sql, global::PgInline.PgParameter[] parameters)
    {
        Sql = sql;
        Parameters = parameters;
    }

    internal string Sql { get; }

    internal global::PgInline.PgParameter[] Parameters { get; }
}

/// <summary>
/// Fluent provider-native batch over Nextorm builders: collects side-effecting Nextorm mutations
/// (<see cref="Insert{TEntity}"/>, <see cref="Update{TEntity}"/>, <see cref="Delete{TEntity}"/>),
/// verbatim raw statements and one result-bearing Nextorm query, then executes every statement in
/// execution order as one PgInline batch. The whole batch runs on the executor's single PgInline
/// session; in <see cref="PgInlineBatchMode.Atomic"/> mode a failure rolls back every earlier
/// statement, and in <see cref="PgInlineBatchMode.Sequential"/> mode a failure stops the batch and
/// keeps already completed statements. Created by <see cref="PgInlinePostgresExecutor.Batch()"/>.
/// </summary>
internal sealed class PgInlineBatchBuilder
{
    private readonly PgInlinePostgresExecutor _executor;
    private readonly PgInlineBatchMode _mode;
    private readonly List<PgInlineBatchStep> _steps = [];
    private IDataContext? _context;
    private bool _hasResult;

    internal PgInlineBatchBuilder(PgInlinePostgresExecutor executor, PgInlineBatchMode mode)
    {
        _executor = executor;
        if (mode is not (PgInlineBatchMode.Atomic or PgInlineBatchMode.Sequential))
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown PgInline batch mode.");
        _mode = mode;
    }

    /// <summary>Adds a parameterised raw SQL statement to the batch; placeholders use named <c>@name</c> form.</summary>
    /// <param name="sql">The raw SQL statement text.</param>
    /// <param name="parameters">The input parameter descriptors referenced by <paramref name="sql"/>.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="sql"/> is null, empty or whitespace.</exception>
    /// <exception cref="InvalidOperationException">A result-bearing query was already added.</exception>
    public PgInlineBatchBuilder Raw(string sql, params IReadOnlyList<ProcedureParameter> parameters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(parameters);
        var (translated, values) = _executor.PrepareFluentBatchRaw(sql, parameters);
        AddStep(context: null, translated, values);
        return this;
    }

    /// <summary>Adds a side-effecting Nextorm insert to the batch; it runs before the result-bearing query.</summary>
    /// <typeparam name="TEntity">The mapped entity type inserted.</typeparam>
    /// <param name="insert">The insert builder whose values define the statement.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="insert"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A result-bearing query was already added.</exception>
    /// <exception cref="ArgumentException">The statement is bound to a different data context than earlier steps.</exception>
    public PgInlineBatchBuilder Insert<TEntity>(InsertBuilder<TEntity> insert)
    {
        ArgumentNullException.ThrowIfNull(insert);
        var context = insert.DataContext;
        var command = insert.BuildBatchCommand();
        var (sql, values) = _executor.PrepareFluentBatchMutation(context, command, "INSERT batch");
        AddStep(context, sql, values);
        return this;
    }

    /// <summary>Adds a side-effecting Nextorm update to the batch; it runs before the result-bearing query.</summary>
    /// <typeparam name="TEntity">The mapped entity type updated.</typeparam>
    /// <param name="update">The update builder whose assignments and predicate define the statement.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="update"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A result-bearing query was already added.</exception>
    /// <exception cref="ArgumentException">The statement is bound to a different data context than earlier steps.</exception>
    public PgInlineBatchBuilder Update<TEntity>(UpdateBuilder<TEntity> update)
    {
        ArgumentNullException.ThrowIfNull(update);
        var context = update.DataContext;
        var command = update.BuildBatchCommand();
        var (sql, values) = _executor.PrepareFluentBatchMutation(context, command, "UPDATE batch");
        AddStep(context, sql, values);
        return this;
    }

    /// <summary>Adds a side-effecting Nextorm delete to the batch; it runs before the result-bearing query.</summary>
    /// <typeparam name="TEntity">The mapped entity type deleted.</typeparam>
    /// <param name="delete">The delete builder whose predicate defines the statement.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="delete"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A result-bearing query was already added.</exception>
    /// <exception cref="ArgumentException">The statement is bound to a different data context than earlier steps.</exception>
    public PgInlineBatchBuilder Delete<TEntity>(DeleteBuilder<TEntity> delete)
    {
        ArgumentNullException.ThrowIfNull(delete);
        var context = delete.DataContext;
        var command = delete.BuildBatchCommand();
        var (sql, values) = _executor.PrepareFluentBatchMutation(context, command, "DELETE batch");
        AddStep(context, sql, values);
        return this;
    }

    /// <summary>
    /// Adds the single result-bearing Nextorm query and returns its typed materialisation terminal.
    /// The query is planned through the neutral PostgreSQL planner and runs after every side-effecting
    /// step in the same PgInline batch, so it sees the earlier mutations.
    /// </summary>
    /// <typeparam name="TResult">The materialised row type.</typeparam>
    /// <param name="context">A PostgreSQL context supplying the dialect and planning.</param>
    /// <param name="query">The prepared-on-call fluent query command.</param>
    /// <returns>The terminal whose <c>ToList</c>/<c>ToListAsync</c> executes the batch and materialises the query rows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="query"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A result-bearing query was already added.</exception>
    public PgInlineBatchQuery<TResult> Query<TResult>(IDataContext context, QueryCommand<TResult> query)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(query);
        if (_hasResult)
            throw new InvalidOperationException("A result-bearing query has already been added to this PgInline batch.");

        var (sql, parameters, mapper) = _executor.PrepareFluentBatchQuery(context, query);
        AddStep(context, sql, parameters);
        _hasResult = true;
        var snapshot = _steps.ToArray();
        return new PgInlineBatchQuery<TResult>(_executor, _mode, snapshot, snapshot.Length - 1, mapper);
    }

    /// <summary>Executes a batch that has no result-bearing query and returns the per-statement results.</summary>
    /// <returns>The per-statement results in execution order.</returns>
    /// <exception cref="InvalidOperationException">The batch has no statements, or ends with <see cref="Query{TResult}"/>.</exception>
    public PgInlineBatchResult Execute()
    {
        if (_hasResult)
            throw new InvalidOperationException(
                "This PgInline batch ends with Query(...); call ToList/ToListAsync on that terminal, or build a mutation-only batch and call Execute().");
        if (_steps.Count == 0)
            throw new InvalidOperationException("A PgInline batch needs at least one statement.");

        return new PgInlineBatchResult(_executor.ExecuteFluentBatch(BuildCommands(), _mode).Results);
    }

    /// <summary>Asynchronously executes a batch that has no result-bearing query and returns the per-statement results.</summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the per-statement results in execution order.</returns>
    /// <exception cref="InvalidOperationException">The batch has no statements, or ends with <see cref="Query{TResult}"/>.</exception>
    public async Task<PgInlineBatchResult> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        if (_hasResult)
            throw new InvalidOperationException(
                "This PgInline batch ends with Query(...); call ToList/ToListAsync on that terminal, or build a mutation-only batch and call ExecuteAsync().");
        if (_steps.Count == 0)
            throw new InvalidOperationException("A PgInline batch needs at least one statement.");

        var result = await _executor.ExecuteFluentBatchAsync(BuildCommands(), _mode, cancellationToken).ConfigureAwait(false);
        return new PgInlineBatchResult(result.Results);
    }

    internal static global::PgInline.PgBatchCommand[] BuildCommands(PgInlineBatchStep[] steps)
    {
        var commands = new global::PgInline.PgBatchCommand[steps.Length];
        for (var i = 0; i < steps.Length; i++)
            commands[i] = new global::PgInline.PgBatchCommand(steps[i].Sql, steps[i].Parameters);
        return commands;
    }

    private global::PgInline.PgBatchCommand[] BuildCommands() => BuildCommands(_steps.ToArray());

    private void AddStep(IDataContext? context, string sql, global::PgInline.PgParameter[] parameters)
    {
        if (_hasResult)
            throw new InvalidOperationException(
                "A result-bearing query has already been added; side-effecting statements must precede Query(...).");
        if (context is not null)
        {
            if (_context is null)
                _context = context;
            else if (!ReferenceEquals(_context, context))
                throw new ArgumentException(
                    "A PgInline batch step is bound to a different data context; build every statement from the same context.",
                    nameof(context));
        }

        _steps.Add(new PgInlineBatchStep(sql, parameters));
    }
}

/// <summary>
/// Typed terminal of a <see cref="PgInlineBatchBuilder"/>: executes the whole batch in one PgInline
/// call and materialises the single result-bearing query's rows through the compiled Nextorm mapper.
/// </summary>
/// <typeparam name="TResult">The materialised row type.</typeparam>
internal sealed class PgInlineBatchQuery<TResult>
{
    private readonly PgInlinePostgresExecutor _executor;
    private readonly PgInlineBatchMode _mode;
    private readonly PgInlineBatchStep[] _steps;
    private readonly int _resultIndex;
    private readonly Func<IPgInlineRow, TResult> _mapper;

    internal PgInlineBatchQuery(
        PgInlinePostgresExecutor executor,
        PgInlineBatchMode mode,
        PgInlineBatchStep[] steps,
        int resultIndex,
        Func<IPgInlineRow, TResult> mapper)
    {
        _executor = executor;
        _mode = mode;
        _steps = steps;
        _resultIndex = resultIndex;
        _mapper = mapper;
    }

    /// <summary>Executes the whole batch and materialises the result query's rows.</summary>
    /// <returns>The materialised rows, in result-set order.</returns>
    public List<TResult> ToList()
    {
        var executed = _executor.ExecuteFluentBatch(PgInlineBatchBuilder.BuildCommands(_steps), _mode);
        return Materialise(executed.Results[_resultIndex]);
    }

    /// <summary>Asynchronously executes the whole batch and materialises the result query's rows.</summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the materialised rows in result-set order.</returns>
    public async Task<List<TResult>> ToListAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var executed = await _executor
            .ExecuteFluentBatchAsync(PgInlineBatchBuilder.BuildCommands(_steps), _mode, cancellationToken)
            .ConfigureAwait(false);
        return Materialise(executed.Results[_resultIndex]);
    }

    private List<TResult> Materialise(global::PgInline.PgResult result)
    {
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(_mapper(new PgInlineBufferedRow(result, rowIndex)));
        return rows;
    }
}
