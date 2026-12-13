using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

/// <summary>
/// Fluent terminal for an <c>INSERT</c> that returns the written rows or generated key through the
/// provider's <c>RETURNING</c>/<c>OUTPUT</c> form or its scalar identity function, started with
/// <see cref="InsertBuilder{TEntity}.Returning()"/>, <see cref="InsertBuilder{TEntity}.Returning{TResult}(Expression{Func{TEntity, TResult}})"/>,
/// <see cref="InsertBuilder{TEntity}.ReturningIdentity{TKey}(Expression{Func{TEntity, TKey}})"/>,
/// <see cref="InsertBuilder{TEntity}.ReturningIdentity{TKey}()"/> or
/// <see cref="InsertBuilder{TEntity}.ReturningKey{TKey}()"/>.
/// <para>
/// The returned rows are materialised with the same projection pipeline as a query: the entity form
/// returns <typeparamref name="TEntity"/>, the projection form returns the projected shape. Each terminal
/// executes the insert again; the builder retains the insert state. Use <see cref="Single"/> or
/// <see cref="ToList"/> to read the result synchronously, or their asynchronous counterparts.
/// </para>
/// </summary>
/// <typeparam name="TEntity">The mapped entity type inserted.</typeparam>
/// <typeparam name="TResult">The materialized row type (the entity, a scalar member or a projection).</typeparam>
public sealed class InsertReturningBuilder<TEntity, TResult> : IOutputIntoMutation
{
    private readonly InsertBuilder<TEntity> _insert;
    private readonly IReadOnlyList<IPropertyMetadata> _returningColumns;
    private readonly SelectExpression[] _selectList;
    private readonly bool _oneColumn;
    private readonly IPropertyMetadata? _identityColumn;
    private readonly bool _identityFunction;
    private readonly string? _outputIntoTable;
    private InsertConflictSelect? _conflictSelect;

    /// <summary>Returns the inserted row or the existing row matching the specified unique columns on PostgreSQL 19 or later.</summary>
    /// <param name="keys">Selects the mapped columns of a unique index.</param>
    /// <returns>A new terminal that returns matching rows without a condition or an explicit row lock.</returns>
    public InsertReturningBuilder<TEntity, TResult> OnConflictDoSelect(Expression<Func<TEntity, object?>> keys)
        => OnConflictDoSelect(keys, condition: null);

    /// <summary>Returns the inserted row or the existing row matching the specified unique columns on PostgreSQL 19 or later.</summary>
    /// <param name="keys">Selects the mapped columns of a unique index.</param>
    /// <param name="condition">An optional condition on the existing row, evaluated only on conflict.</param>
    /// <param name="lockMode">The row lock to request on conflict.</param>
    /// <returns>A new terminal with the same returning projection and a conflict-select action.</returns>
    public InsertReturningBuilder<TEntity, TResult> OnConflictDoSelect(
        Expression<Func<TEntity, object?>> keys,
        Expression<Func<TEntity, bool>>? condition,
        ConflictSelectLock lockMode = ConflictSelectLock.None)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (_identityColumn is not null || _identityFunction || _outputIntoTable is not null)
            throw new NotSupportedException("ON CONFLICT DO SELECT requires a row-returning projection.");

        return new InsertReturningBuilder<TEntity, TResult>(
            _insert, _returningColumns, _selectList, _oneColumn, projection: Projection)
        {
            _conflictSelect = new(_insert.ResolveConflictColumns(keys), lockMode, condition)
        };
    }

    internal InsertReturningBuilder(
        InsertBuilder<TEntity> insert,
        IReadOnlyList<IPropertyMetadata> returningColumns,
        SelectExpression[] selectList,
        bool oneColumn,
        IPropertyMetadata? identityColumn = null,
        bool identityFunction = false,
        LambdaExpression? projection = null,
        string? outputIntoTable = null)
    {
        _insert = insert;
        _returningColumns = returningColumns;
        _selectList = selectList;
        _oneColumn = oneColumn;
        _identityColumn = identityColumn;
        _identityFunction = identityFunction;
        Projection = projection;
        _outputIntoTable = outputIntoTable;
    }

    /// <summary>
    /// The selector that defines the returned columns, or <c>null</c> for the identity-function form
    /// (which names no column). Used to shape a data-modifying CTE read so its returned columns are
    /// typed like the <c>RETURNING</c> projection.
    /// </summary>
    internal LambdaExpression? Projection { get; }

    /// <summary>The context the insert was built on; used by out-of-ADO.NET executors (for example PgInline) that execute the insert themselves.</summary>
    internal IDataContext ReturningContext => _insert.DataContext;
    /// <summary>The returned projection, in result-set order; used by out-of-ADO.NET executors to materialise the returned rows.</summary>
    internal SelectExpression[] ReturningSelectList => _selectList;
    /// <summary>Whether the projection is a single scalar column; used by out-of-ADO.NET executors to materialise the returned rows.</summary>
    internal bool ReturningOneColumn => _oneColumn;
    /// <summary>Whether this is the scalar identity-function form, which names no column; refused by out-of-ADO.NET executors outside their slice.</summary>
    internal bool IsIdentityFunctionForm => _identityFunction;
    /// <summary>Whether this is an identity/key form carrying an identity column; refused by out-of-ADO.NET executors outside their slice.</summary>
    internal bool IsIdentityColumnForm => _identityColumn is not null;
    /// <summary>Validates the insert against the active query filters, exactly as the ADO.NET terminals do before executing.</summary>
    internal void ValidateReturningFilters() => _insert.ValidateFilters();

    /// <summary>The mapped columns the CTE body returns through <c>RETURNING</c>.</summary>
    internal IReadOnlyList<IPropertyMetadata> ReturningColumns => _returningColumns;
    /// <summary>Builds the <c>INSERT</c> command that becomes the body of a data-modifying CTE.</summary>
    internal InsertCommand BuildMutationCommand() => BuildCommand();

    internal InsertCommand BuildAdditionalCteCommand(IDataContext dataContext)
    {
        if (!ReferenceEquals(_insert.DataContext, dataContext))
            throw new ArgumentException("The insert and its CTE must use the same data context.");

        _insert.EnsureNoCteWriteFilters();
        var command = BuildMutationCommand();
        if (command.ConflictSelect is not null)
            throw new NotSupportedException("An additional INSERT CTE does not support ON CONFLICT DO SELECT.");

        return command;
    }

    /// <summary>
    /// Executes the insert and returns the single returned row (or generated key).
    /// </summary>
    /// <returns>The materialized row or key.</returns>
    /// <exception cref="InvalidOperationException">The insert writes more than one row; use <see cref="ToList"/>.</exception>
    /// <exception cref="NotSupportedException">The provider cannot return the requested value, or the context is read-only.</exception>
    public TResult Single()
    {
        EnsureSingleRow();
        return SingleCore();
    }

    /// <summary>
    /// Asynchronously executes the insert and returns the single returned row (or generated key).
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the materialized row or key.</returns>
    /// <exception cref="InvalidOperationException">The insert writes more than one row; use <see cref="ToListAsync"/>.</exception>
    /// <exception cref="NotSupportedException">The provider cannot return the requested value, or the context is read-only.</exception>
    public async Task<TResult> SingleAsync(CancellationToken cancellationToken = default)
    {
        EnsureSingleRow();
        await _insert.ValidateFiltersAsync(cancellationToken).ConfigureAwait(false);
        var executor = RequireExecutor();

        if (_identityFunction)
            return InsertBuilder<TEntity>.ConvertIdentity<TResult>(await executor.ExecuteIdentityFunction(BuildIdentityFunctionCommand(), cancellationToken).ConfigureAwait(false));

        if (_identityColumn is not null)
            return InsertBuilder<TEntity>.ConvertIdentity<TResult>(await executor.ExecuteIdentity(BuildIdentityCommand(), cancellationToken).ConfigureAwait(false));

        var rows = await executor.ExecuteReturning<TResult>(BuildCommand(), _selectList, _oneColumn, cancellationToken).ConfigureAwait(false);
        return FirstOrThrow(rows);
    }

    /// <summary>
    /// Executes the insert and returns every returned row (or key). A multi-row insert returns one entry
    /// per row where the provider supports <c>RETURNING</c>/<c>OUTPUT</c>; the scalar identity-function
    /// fallback yields a single entry.
    /// </summary>
    /// <returns>The materialized rows or keys, in result-set order.</returns>
    /// <exception cref="NotSupportedException">The provider cannot return the requested value, or the context is read-only.</exception>
    public IReadOnlyList<TResult> ToList()
    {
        _insert.ValidateFilters();
        var executor = RequireExecutor();

        if (_identityFunction)
            return [InsertBuilder<TEntity>.ConvertIdentity<TResult>(executor.ExecuteIdentityFunction(BuildIdentityFunctionCommand()))];

        if (_identityColumn is not null && !executor.SupportsGeneratedColumns)
            return [InsertBuilder<TEntity>.ConvertIdentity<TResult>(executor.ExecuteIdentity(BuildIdentityCommand()))];

        return executor.ExecuteReturning<TResult>(BuildCommand(), _selectList, _oneColumn);
    }

    /// <summary>
    /// Asynchronously executes the insert and returns every returned row (or key). A multi-row insert
    /// returns one entry per row where the provider supports <c>RETURNING</c>/<c>OUTPUT</c>; the scalar
    /// identity-function fallback yields a single entry.
    /// </summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the materialized rows or keys, in result-set order.</returns>
    /// <exception cref="NotSupportedException">The provider cannot return the requested value, or the context is read-only.</exception>
    public async Task<IReadOnlyList<TResult>> ToListAsync(CancellationToken cancellationToken = default)
    {
        await _insert.ValidateFiltersAsync(cancellationToken).ConfigureAwait(false);
        var executor = RequireExecutor();

        if (_identityFunction)
            return [InsertBuilder<TEntity>.ConvertIdentity<TResult>(await executor.ExecuteIdentityFunction(BuildIdentityFunctionCommand(), cancellationToken).ConfigureAwait(false))];

        if (_identityColumn is not null && !executor.SupportsGeneratedColumns)
            return [InsertBuilder<TEntity>.ConvertIdentity<TResult>(await executor.ExecuteIdentity(BuildIdentityCommand(), cancellationToken).ConfigureAwait(false))];

        return await executor.ExecuteReturning<TResult>(BuildCommand(), _selectList, _oneColumn, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes the inserted rows into <paramref name="targetTable"/> through SQL Server's
    /// <c>OUTPUT ... INTO</c> clause instead of returning them to the client. The target must already
    /// exist with columns whose names match the selected output columns. Providers without
    /// <c>OUTPUT INTO</c> reject the statement with <see cref="NotSupportedException"/> when it renders.
    /// </summary>
    /// <param name="targetTable">The raw (unquoted) target table name.</param>
    /// <returns>An output-into terminal whose <c>Execute</c> writes the rows and returns the affected-row count.</returns>
    /// <exception cref="ArgumentException"><paramref name="targetTable"/> is null or empty.</exception>
    /// <exception cref="NotSupportedException">The builder has no explicit output columns (the identity-function form).</exception>
    public OutputIntoBuilder OutputInto(string targetTable)
    {
        ArgumentException.ThrowIfNullOrEmpty(targetTable);
        EnsureOutputColumns();
        return new OutputIntoBuilder(this, new OutputIntoClause(targetTable, _returningColumns));
    }

    /// <summary>
    /// Writes the inserted rows into a table variable through SQL Server's <c>OUTPUT ... INTO</c> clause
    /// instead of returning them to the client. The batch declares the variable from
    /// <paramref name="columnDefinitions"/>, writes the selected output columns into it and reads them back:
    /// <c>DECLARE @t TABLE (&lt;definitions&gt;); INSERT ... OUTPUT ... INTO @t (...); SELECT ... FROM @t;</c>.
    /// Providers without <c>OUTPUT INTO</c> reject the statement with <see cref="NotSupportedException"/>
    /// when it renders.
    /// </summary>
    /// <param name="variableName">The table-variable name, including the leading <c>@</c>; never bracketed or quoted.</param>
    /// <param name="columnDefinitions">The trusted column-definition text of the <c>DECLARE @t TABLE (...)</c> declaration; embedded verbatim and never parameterised.</param>
    /// <returns>An output-into terminal whose <c>Execute</c> writes the rows and returns the affected-row count.</returns>
    /// <exception cref="ArgumentException"><paramref name="variableName"/> is not a bare table-variable name, or <paramref name="columnDefinitions"/> is null or empty.</exception>
    /// <exception cref="NotSupportedException">The builder has no explicit output columns (the identity-function form).</exception>
    public OutputIntoBuilder OutputIntoTableVariable(string variableName, string columnDefinitions)
    {
        EnsureOutputColumns();
        return new OutputIntoBuilder(this, new OutputIntoClause(variableName, columnDefinitions, _returningColumns));
    }

    /// <summary>
    /// Writes the inserted rows into <paramref name="targetTable"/> and also returns them to the client
    /// through a second <c>OUTPUT</c> clause (SQL Server). Chain a row terminal such as
    /// <see cref="ToList"/> on the returned builder.
    /// </summary>
    /// <param name="targetTable">The raw (unquoted) target table name.</param>
    /// <returns>A returning builder that writes into the target and returns the same rows to the client.</returns>
    /// <exception cref="ArgumentException"><paramref name="targetTable"/> is null or empty.</exception>
    /// <exception cref="NotSupportedException">The builder has no explicit output columns (the identity-function form).</exception>
    public InsertReturningBuilder<TEntity, TResult> OutputIntoThenOutput(string targetTable)
    {
        ArgumentException.ThrowIfNullOrEmpty(targetTable);
        EnsureOutputColumns();
        return new InsertReturningBuilder<TEntity, TResult>(_insert, _returningColumns, _selectList, _oneColumn, _identityColumn, _identityFunction, Projection, targetTable);
    }

    private void EnsureOutputColumns()
    {
        if (_conflictSelect is not null)
            throw new NotSupportedException("ON CONFLICT DO SELECT cannot be combined with OUTPUT INTO.");

        if (_returningColumns.Count == 0)
            throw new NotSupportedException(
                "OUTPUT ... INTO needs explicit output columns; use Returning()/ReturningKey()/Returning(projection) instead of the identity-function form.");
    }

    /// <summary>
    /// Renders the parameterised SQL this builder would execute, without executing it. Useful for
    /// diagnostics and for verifying SQL generation without a database.
    /// </summary>
    /// <returns>The rendered SQL text.</returns>
    public string ToSql()
    {
        if (_insert.DataContext is IMutationExecutor executor)
        {
            if (_identityFunction)
                return executor.RenderIdentityFunction(BuildIdentityFunctionCommand());

            if (_identityColumn is not null && !executor.SupportsGeneratedColumns)
                return executor.RenderIdentityFunction(BuildIdentityCommand());

            return executor.Render(BuildCommand());
        }

        throw new NotSupportedException($"{_insert.DataContext.GetType().Name} cannot render SQL: it is not a database-backed context.");
    }

    private TResult SingleCore()
    {
        _insert.ValidateFilters();
        var executor = RequireExecutor();

        if (_identityFunction)
            return InsertBuilder<TEntity>.ConvertIdentity<TResult>(executor.ExecuteIdentityFunction(BuildIdentityFunctionCommand()));

        if (_identityColumn is not null)
            return InsertBuilder<TEntity>.ConvertIdentity<TResult>(executor.ExecuteIdentity(BuildIdentityCommand()));

        return FirstOrThrow(executor.ExecuteReturning<TResult>(BuildCommand(), _selectList, _oneColumn));
    }

    private InsertCommand BuildCommand()
    {
        if (_conflictSelect is { } conflict)
            return _insert.BuildConflictSelectCommand(_returningColumns, conflict);

        var outputInto = _outputIntoTable is null ? null : new OutputIntoClause(_outputIntoTable, _returningColumns);
        return _insert.BuildReturningCommand(_returningColumns, outputInto);
    }

    MutationCommand IOutputIntoMutation.BuildOutputIntoCommand(OutputIntoClause outputInto)
        => _insert.BuildOutputIntoCommand(outputInto);

    void IOutputIntoMutation.ValidateFilters() => _insert.ValidateFilters();

    Task IOutputIntoMutation.ValidateFiltersAsync(CancellationToken cancellationToken) => _insert.ValidateFiltersAsync(cancellationToken);

    IDataContext IOutputIntoMutation.DataContext => _insert.DataContext;

    private InsertCommand BuildIdentityCommand() => _insert.BuildIdentityCommand(_identityColumn!);

    private InsertCommand BuildIdentityFunctionCommand() => _insert.BuildReturningCommand([]);

    private void EnsureSingleRow()
    {
        if (_insert.RowCount > 1)
            throw new InvalidOperationException("The insert writes more than one row; use ToList instead.");
    }

    private static TResult FirstOrThrow(IReadOnlyList<TResult> rows)
        => rows.Count switch
        {
            0 => throw new InvalidOperationException("The insert returned no row."),
            1 => rows[0],
            _ => throw new InvalidOperationException("The insert returned more than one row; use ToList instead."),
        };

    private IMutationExecutor RequireExecutor()
    {
        if (_insert.DataContext is IMutationExecutor executor)
            return executor;

        throw new NotSupportedException(
            $"{_insert.DataContext.GetType().Name} does not support data modification. Use a database-backed context (SQLite, PostgreSQL, SQL Server, MySQL, MariaDB or ClickHouse); the in-memory provider is read-only.");
    }

    internal static (IReadOnlyList<IPropertyMetadata> Columns, SelectExpression[] SelectList, bool OneColumn) ParseProjection(
        LambdaExpression projection,
        IReadOnlyList<IPropertyMetadata> allProperties,
        Func<PropertyInfo, IPropertyMetadata?> find)
        => ReturningProjection.Parse(projection, allProperties, find);

    internal static SelectExpression[] BuildSelectList(IReadOnlyList<IPropertyMetadata> columns, IReadOnlyList<PropertyInfo> targets)
        => ReturningProjection.BuildSelectList(columns, targets);
}
