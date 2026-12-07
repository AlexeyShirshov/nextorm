using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// Fluent terminal for a bulk insert that returns a projection (or the generated keys) of every written
/// row through the provider's <c>RETURNING</c>/<c>OUTPUT</c> form, started with
/// <see cref="BulkInsertBuilder{TEntity}.ReturningKey{TKey}"/> or
/// <see cref="BulkInsertBuilder{TEntity}.Returning{TResult}(System.Linq.Expressions.Expression{System.Func{TEntity, TResult}})"/>.
/// <para>
/// This is the portable, batch path: the native bulk API cannot return rows, so the set is written as a
/// sequence of returning <c>INSERT ... VALUES</c> statements. It requires a provider with
/// <c>RETURNING</c> or <c>OUTPUT</c> (PostgreSQL, SQLite 3.35+, MariaDB 10.5+, SQL Server); MySQL and
/// ClickHouse reject it with a clear <see cref="NotSupportedException"/>. The result order is not
/// guaranteed to match the source order.
/// </para>
/// </summary>
/// <typeparam name="TEntity">The mapped entity type written.</typeparam>
/// <typeparam name="TResult">The materialized row type.</typeparam>
public sealed class BulkInsertReturningBuilder<TEntity, TResult>
{
    private readonly BulkInsertBuilder<TEntity> _bulk;
    private readonly IReadOnlyList<IPropertyMetadata> _returningColumns;
    private readonly SelectExpression[] _selectList;
    private readonly bool _oneColumn;

    internal BulkInsertReturningBuilder(
        BulkInsertBuilder<TEntity> bulk,
        IReadOnlyList<IPropertyMetadata> returningColumns,
        SelectExpression[] selectList,
        bool oneColumn,
        Expression<Func<TEntity, TResult>>? projection = null)
    {
        _bulk = bulk;
        _returningColumns = returningColumns;
        _selectList = selectList;
        _oneColumn = oneColumn;
        Projection = projection;
    }

    internal Expression<Func<TEntity, TResult>>? Projection { get; }

    internal IReadOnlyList<IPropertyMetadata> ReturningColumns => _returningColumns;

    internal (InsertCommand Shape, Func<DataContext, object?, InsertCommand> Materialize, Func<object> CaptureSnapshot) BuildCteCommandShape(DataContext context)
    {
        var command = ValidateCteCommand(context);
        RejectOversizedCteSource(command, context);

        // The source is not enumerated at composition: a data-modifying CTE is only materialized after
        // the executing context has authorized the operation. Only non-user-getter representations
        // (array/List, or arbitrary collections when no access interceptor is registered) are checked
        // here; custom collections on a guarded context wait for MaterializeCteCommand after authorization.
        var shape = PortableBulkInsertExecutor.BuildBatch(command, [], _returningColumns, context.Dialect);
        return (shape, MaterializeCteCommand, CaptureCteSourceSnapshot);
    }

    private object CaptureCteSourceSnapshot() => _bulk.CaptureSyncSnapshot();

    private void RejectOversizedCteSource(BulkInsertCommand command, DataContext context)
    {
        if (command.Batch?.MaxBatchSize is not int maxBatchSize || maxBatchSize <= 0)
            return;

        var count = _bulk.SyncSource switch
        {
            TEntity[] array => array.Length,
            List<TEntity> list => list.Count,
            ICollection<TEntity> collection when !context.HasEntityAccessInterceptor => collection.Count,
            IReadOnlyCollection<TEntity> readOnly when !context.HasEntityAccessInterceptor => readOnly.Count,
            _ => -1,
        };
        if (count > maxBatchSize)
            throw new InvalidOperationException("The bulk insert source does not fit in a single CTE statement.");
    }

    internal InsertCommand MaterializeCteCommand(DataContext context, object? capturedSnapshot = null)
    {
        var command = ValidateCteCommand(context);
        var maxRows = CteMaxRows(command);
        IReadOnlyList<TEntity> rows;
        if (capturedSnapshot is IReadOnlyList<TEntity> snapshot)
        {
            _bulk.ValidateRows(snapshot, context);
            rows = snapshot;
        }
        else
        {
            rows = _bulk.ValidateAndMaterializeSync(context);
        }
        if (rows.Count == 0)
            throw new InvalidOperationException("A bulk insert CTE requires at least one row.");
        if (rows.Count > maxRows)
            throw new InvalidOperationException("The bulk insert source does not fit in a single CTE statement.");

        var batch = new List<object?[]>(_bulk.ProjectRows(rows));
        var insert = PortableBulkInsertExecutor.BuildBatch(command, batch, _returningColumns, context.Dialect);
        if (command.Batch?.MaxSqlLength is int maxLength && _bulk.RequireMutationExecutor().Render(insert).Length > maxLength)
            throw new InvalidOperationException("The bulk insert CTE body exceeds MaxSqlLength.");

        return insert;
    }

    private BulkInsertCommand ValidateCteCommand(DataContext context)
    {
        // The bulk builder may be composed on one context and executed on another context of the same
        // provider (for example a prepared handle reused on the executing context). The source and the
        // row filters must be materialized against the executing context; a different provider would
        // make the rendered SQL and metadata incompatible.
        if (_bulk.DataContext is not DataContext compositionContext || compositionContext.GetType() != context.GetType())
            throw new ArgumentException("The bulk insert and its CTE must use the same provider context type.");

        _bulk.ValidateSyncSource();
        _bulk.ValidateTarget(portableRequired: true);
        var command = _bulk.BuildCommand(null, null);
        PortableBulkInsertExecutor.EnsurePortableOptionsSupported(command);
        if (command.Progress is not null)
            throw new NotSupportedException("A bulk insert CTE does not support bulk progress callbacks.");
        if (command.Timeout is not null)
            throw new NotSupportedException("A bulk insert CTE does not support the bulk Timeout option.");
        return command;
    }

    private static int CteMaxRows(BulkInsertCommand command)
    {
        // Keep the complete source in one statement; chunking would change which rows its consumers see.
        const int postgresParameterLimit = 65535;
        var maxParameters = Math.Min(postgresParameterLimit, command.Batch?.MaxParameters ?? postgresParameterLimit);
        return Math.Min(command.Batch?.MaxBatchSize ?? int.MaxValue, maxParameters / command.Columns.Count);
    }

    /// <summary>
    /// Renders the parameterised SQL this builder would execute for the first batch, without executing
    /// it. Useful for verifying the <c>RETURNING</c>/<c>OUTPUT</c> SQL without a database.
    /// </summary>
    /// <returns>The rendered SQL text.</returns>
    /// <exception cref="InvalidOperationException">No <c>Values</c> source was supplied, the source is empty, or it is async.</exception>
    /// <exception cref="NotSupportedException">The provider cannot express <c>RETURNING</c>/<c>OUTPUT</c>, or the context is read-only.</exception>
    public string ToSql()
    {
        _bulk.ValidateSyncSource();

        var mutation = _bulk.RequireMutationExecutor();
        var command = _bulk.BuildCommand(_bulk.ProjectSyncRows(), null);
        PortableBulkInsertExecutor.EnsurePortableOptionsSupported(command);

        var rowsPerBatch = PortableBulkInsertExecutor.RowsPerBatch(command);
        var batch = PortableBulkInsertExecutor.NewBatch(rowsPerBatch);

        foreach (var row in command.SyncRows!)
        {
            batch.Add(row);
            if (batch.Count == rowsPerBatch)
                break;
        }

        if (batch.Count == 0)
            throw new InvalidOperationException("Cannot render SQL for an empty bulk insert.");

        return mutation.Render(PortableBulkInsertExecutor.BuildBatch(command, batch, _returningColumns));
    }

    /// <summary>Writes every row and returns the materialized projection of each written row.</summary>
    /// <returns>The returned rows, in result-set order.</returns>
    /// <exception cref="InvalidOperationException">No <c>Values</c> source was supplied, or the source is async.</exception>
    /// <exception cref="NotSupportedException">The provider cannot express <c>RETURNING</c>/<c>OUTPUT</c>, or the context is read-only.</exception>
    public IReadOnlyList<TResult> ToList()
    {
        _bulk.ValidateSyncSource();
        _bulk.ValidateTarget(portableRequired: true);
        var accessGrant = DemandAccessBeforeSource();
        var rows = _bulk.ValidateAndMaterializeSync();

        var mutation = _bulk.RequireMutationExecutor();
        var command = _bulk.BuildCommand(_bulk.ProjectRows(rows), null);
        PortableBulkInsertExecutor.EnsurePortableOptionsSupported(command);

        var rowsPerBatch = PortableBulkInsertExecutor.RowsPerBatch(command);
        var result = new List<TResult>();
        var batch = PortableBulkInsertExecutor.NewBatch(rowsPerBatch);
        var written = 0;

        foreach (var row in command.SyncRows!)
        {
            batch.Add(row);
            if (batch.Count == rowsPerBatch)
            {
                written += Append(mutation, command, batch, result, accessGrant);
                command.Progress?.Invoke(written);
                batch = PortableBulkInsertExecutor.NewBatch(rowsPerBatch);
            }
        }

        if (batch.Count > 0)
        {
            written += Append(mutation, command, batch, result, accessGrant);
            command.Progress?.Invoke(written);
        }

        return result;
    }

    /// <summary>Asynchronously writes every row and returns the materialized projection of each written row.</summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the returned rows, in result-set order.</returns>
    /// <exception cref="InvalidOperationException">No <c>Values</c> source was supplied.</exception>
    /// <exception cref="NotSupportedException">The provider cannot express <c>RETURNING</c>/<c>OUTPUT</c>, or the context is read-only.</exception>
    public Task<IReadOnlyList<TResult>> ToListAsync(CancellationToken cancellationToken = default)
    {
        _bulk.ValidateSource();
        _bulk.ValidateTarget(portableRequired: true);
        var accessGrant = DemandAccessBeforeSource();

        return _bulk.AsyncSource is not null
            ? ToListAsyncRowsAsync(_bulk.ProjectAsyncRows(cancellationToken), cancellationToken, accessGrant)
            : ToListAsyncSyncAsync(_bulk.ProjectRows(_bulk.ValidateAndMaterializeSync()), cancellationToken, accessGrant);
    }

    private Task<IReadOnlyList<TResult>> ToListAsyncSyncAsync(IEnumerable<object?[]> rows, CancellationToken cancellationToken, EntityAccessRequirements.Grant? accessGrant)
    {
        return RunAsync(rows, cancellationToken, accessGrant);
    }

    private Task<IReadOnlyList<TResult>> ToListAsyncRowsAsync(IAsyncEnumerable<object?[]> rows, CancellationToken cancellationToken, EntityAccessRequirements.Grant? accessGrant)
    {
        return RunAsync(rows, cancellationToken, accessGrant);
    }

    private EntityAccessRequirements.Grant? DemandAccessBeforeSource()
    {
        if (_bulk.DataContext is not DataContext context)
            return null;

        var command = _bulk.BuildCommand(null, null);
        var statement = PortableBulkInsertExecutor.BuildBatch(command, [], _returningColumns);
        return context.DemandMutationAccessGrant(statement);
    }

    private async Task<IReadOnlyList<TResult>> RunAsync(IEnumerable<object?[]> rows, CancellationToken cancellationToken, EntityAccessRequirements.Grant? accessGrant)
    {
        var mutation = _bulk.RequireMutationExecutor();
        var command = _bulk.BuildCommand(rows, null);
        PortableBulkInsertExecutor.EnsurePortableOptionsSupported(command);

        var rowsPerBatch = PortableBulkInsertExecutor.RowsPerBatch(command);
        var result = new List<TResult>();
        var batch = PortableBulkInsertExecutor.NewBatch(rowsPerBatch);
        var written = 0;

        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            batch.Add(row);
            if (batch.Count == rowsPerBatch)
            {
                written += await AppendAsync(mutation, command, batch, result, accessGrant, cancellationToken).ConfigureAwait(false);
                command.Progress?.Invoke(written);
                batch = PortableBulkInsertExecutor.NewBatch(rowsPerBatch);
            }
        }

        if (batch.Count > 0)
        {
            written += await AppendAsync(mutation, command, batch, result, accessGrant, cancellationToken).ConfigureAwait(false);
            command.Progress?.Invoke(written);
        }

        return result;
    }

    private async Task<IReadOnlyList<TResult>> RunAsync(IAsyncEnumerable<object?[]> rows, CancellationToken cancellationToken, EntityAccessRequirements.Grant? accessGrant)
    {
        var mutation = _bulk.RequireMutationExecutor();
        var command = _bulk.BuildCommand(asyncRows: rows, syncRows: null);
        PortableBulkInsertExecutor.EnsurePortableOptionsSupported(command);

        var rowsPerBatch = PortableBulkInsertExecutor.RowsPerBatch(command);
        var result = new List<TResult>();
        var batch = PortableBulkInsertExecutor.NewBatch(rowsPerBatch);
        var written = 0;

        await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            batch.Add(row);
            if (batch.Count == rowsPerBatch)
            {
                written += await AppendAsync(mutation, command, batch, result, accessGrant, cancellationToken).ConfigureAwait(false);
                command.Progress?.Invoke(written);
                batch = PortableBulkInsertExecutor.NewBatch(rowsPerBatch);
            }
        }

        if (batch.Count > 0)
        {
            written += await AppendAsync(mutation, command, batch, result, accessGrant, cancellationToken).ConfigureAwait(false);
            command.Progress?.Invoke(written);
        }

        return result;
    }

    private int Append(IMutationExecutor mutation, BulkInsertCommand command, List<object?[]> batch, List<TResult> result, EntityAccessRequirements.Grant? accessGrant)
    {
        var insert = PortableBulkInsertExecutor.BuildBatch(command, batch, _returningColumns);
        var rows = accessGrant is not null && mutation is IGrantedMutationExecutor granted
            ? granted.ExecuteReturning<TResult>(insert, _selectList, _oneColumn, accessGrant)
            : mutation.ExecuteReturning<TResult>(insert, _selectList, _oneColumn);
        result.AddRange(rows);
        return batch.Count;
    }

    private async Task<int> AppendAsync(IMutationExecutor mutation, BulkInsertCommand command, List<object?[]> batch, List<TResult> result, EntityAccessRequirements.Grant? accessGrant, CancellationToken cancellationToken)
    {
        var insert = PortableBulkInsertExecutor.BuildBatch(command, batch, _returningColumns);
        var rows = accessGrant is not null && mutation is IGrantedMutationExecutor granted
            ? await granted.ExecuteReturningAsync<TResult>(insert, _selectList, _oneColumn, accessGrant, cancellationToken).ConfigureAwait(false)
            : await mutation.ExecuteReturning<TResult>(insert, _selectList, _oneColumn, cancellationToken).ConfigureAwait(false);
        result.AddRange(rows);
        return batch.Count;
    }
}
