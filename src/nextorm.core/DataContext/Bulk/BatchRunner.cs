using Microsoft.Extensions.Logging;
using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using static NextORM.Core.BatchExecutableCache;

namespace NextORM.Core;

/// <summary>
/// Execution primitive of a multi-statement batch. Kept out of <see cref="QueryExecutor"/> so that
/// class stays focused on single-command execution: a batch uses either the driver's
/// <see cref="DbBatch"/> (PostgreSQL, MySQL/MariaDB) or one <c>;</c>-joined <see cref="DbCommand"/>
/// (SQLite always, SQL Server because its <c>SqlBatch</c> scopes each command separately).
/// <para>
/// Batch execution is deliberately not routed through the query interceptors: their events carry a
/// <see cref="DbCommand"/>, and a <see cref="DbBatch"/> command is a <see cref="DbBatchCommand"/>.
/// </para>
/// </summary>
internal sealed class BatchRunner
{
    private readonly Func<DbCommand, string, object?, DbParameter> _createParamAware;
    private readonly Func<string, object?, DbParameter> _createParam;
    private readonly Func<DbCommand, ProcedureParameter, DbParameter> _createProcedureParamAware;
    private readonly Func<ProcedureParameter, DbParameter> _createProcedureParamSimple;
    private readonly Func<IConnectionManager, DbTransaction?> _currentTransaction;
    private readonly Func<bool> _isDisposed;
    private readonly ILogger? _logger;
    private readonly bool _logParams;
    private readonly bool _logSensitiveData;
    private readonly int? _commandTimeout;
    private readonly IBatchTimeoutSource? _timeoutSource;
    private readonly Func<ISqlDialect> _dialect;
    private readonly BatchExecutableCache _executables = new();
    private SqlStringLiteralPolicy? _stringLiteralPolicy;

    internal BatchRunner(
        Func<IConnectionManager, DbTransaction?> currentTransaction,
        Func<DbCommand, string, object?, DbParameter> createParamAware,
        Func<string, object?, DbParameter> createParam,
        Func<bool> isDisposed,
        LoggingOptions logging,
        int? commandTimeout,
        Func<ISqlDialect> dialect,
        IBatchTimeoutSource? timeoutSource,
        Func<DbCommand, ProcedureParameter, DbParameter>? createProcedureParamAware = null,
        Func<ProcedureParameter, DbParameter>? createProcedureParamSimple = null)
    {
        _createParamAware = createParamAware;
        _createParam = createParam;
        _createProcedureParamAware = createProcedureParamAware
            ?? ((_, parameter) => throw new NotSupportedException("Binding a parameterized raw batch step requires the provider procedure-parameter factory."));
        _createProcedureParamSimple = createProcedureParamSimple
            ?? (parameter => throw new NotSupportedException("Binding a parameterized raw batch step requires the provider procedure-parameter factory."));
        _currentTransaction = currentTransaction;
        _isDisposed = isDisposed;
        _logger = logging.Logger;
        _logParams = logging.LogParams;
        _logSensitiveData = logging.LogSensitiveData;
        _commandTimeout = commandTimeout;
        _timeoutSource = timeoutSource;
        _dialect = dialect;
    }

    /// <summary>
    /// PostgreSQL final-value guard for every statement of the batch, run before the batch command is
    /// handed to the driver. Mutation steps are already guarded while they render, but query steps and
    /// caller-supplied steps only meet their final values here (D5).
    /// </summary>
    private void GuardPostgresParameters(BatchPlan plan)
    {
        var policy = _stringLiteralPolicy ??= SqlStringLiteralPolicies.For(_dialect());
        if (!PostgresParameterGuard.IsPostgres(policy))
            return;

        for (var i = 0; i < plan.Statements.Count; i++)
            PostgresParameterGuard.Validate(policy, plan.Statements[i].Parameters);
    }

    /// <summary>Executes a rendered batch in one round trip and materialises its result rows.</summary>
    public List<TResult> Run<TResult>(BatchPlan plan, Func<IDataRecord, TResult> mapper, IConnectionManager connectionManager)
        => RunReader(plan, connectionManager, mapper, static (reader, _, map) => Read(reader, map));

    /// <summary>Asynchronously executes a rendered batch in one round trip and materialises its result rows.</summary>
    public Task<List<TResult>> RunAsync<TResult>(BatchPlan plan, Func<IDataRecord, TResult> mapper, CancellationToken cancellationToken, IConnectionManager connectionManager)
        => RunReaderAsync(plan, connectionManager, mapper, static (reader, _, map, token) => ReadAsync(reader, map, token), cancellationToken);

    /// <summary>Executes a rendered batch in one round trip and eagerly materialises every result set.</summary>
    /// <param name="plan">The rendered batch.</param>
    /// <param name="materializers">One materialiser per result set, in result-set order.</param>
    /// <param name="connectionManager">The connection the batch was routed to.</param>
    /// <returns>The eagerly materialised result sets.</returns>
    public BatchResult RunBatchMultiple(BatchPlan plan, IReadOnlyList<IBatchResultMaterializer> materializers, IConnectionManager connectionManager)
        => RunReader(plan, connectionManager, materializers, ReadMultiple);

    /// <summary>Asynchronously executes a rendered batch in one round trip and eagerly materialises every result set.</summary>
    /// <param name="plan">The rendered batch.</param>
    /// <param name="materializers">One materialiser per result set, in result-set order.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <param name="connectionManager">The connection the batch was routed to.</param>
    /// <returns>A task producing the eagerly materialised result sets.</returns>
    public Task<BatchResult> RunBatchMultipleAsync(BatchPlan plan, IReadOnlyList<IBatchResultMaterializer> materializers, CancellationToken cancellationToken, IConnectionManager connectionManager)
        => RunReaderAsync(plan, connectionManager, materializers, ReadMultipleAsync, cancellationToken);

    /// <summary>Executes a rendered batch in one round trip and returns the first column of the result-bearing query's first row.</summary>
    /// <param name="plan">The rendered batch.</param>
    /// <param name="connectionManager">The connection the batch was routed to.</param>
    /// <returns>The scalar value, with <see cref="DBNull"/> normalized to <see langword="null"/>, or <see langword="null"/> when the query returns no rows.</returns>
    public object? RunScalar(BatchPlan plan, IConnectionManager connectionManager)
        => RunReader(plan, connectionManager, false, static (reader, _, _) => ReadScalar(reader));

    /// <summary>Asynchronously executes a rendered batch in one round trip and returns the first column of the result-bearing query's first row.</summary>
    /// <param name="plan">The rendered batch.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <param name="connectionManager">The connection the batch was routed to.</param>
    /// <returns>The scalar value, with <see cref="DBNull"/> normalized to <see langword="null"/>, or <see langword="null"/> when the query returns no rows.</returns>
    public Task<object?> RunScalarAsync(BatchPlan plan, CancellationToken cancellationToken, IConnectionManager connectionManager)
        => RunReaderAsync(plan, connectionManager, false, static (reader, _, _, token) => ReadScalarAsync(reader, token), cancellationToken);

    private TResult RunReader<TState, TResult>(BatchPlan plan, IConnectionManager manager, TState state, Func<DbDataReader, BatchPlan, TState, TResult> read)
    {
        using var ambient = new BatchActivityBoundary(Activity.Current);
        CheckDisposed();
        manager.EnsureConnectionOpen();
        var executable = Acquire(manager, plan, out var bucket);
        var completed = false;
        try
        {
            TResult result;
            using (var reader = executable.ExecuteReader())
                result = read(reader, plan, state);
            completed = true;
            return result;
        }
        finally
        {
            var recycled = TryRecycle(bucket, executable, plan, completed);
            if (!recycled)
                executable.Dispose();
            BatchExecutionDiagnostics.OnReleased(executable, recycled);
        }
    }

    private async Task<TResult> RunReaderAsync<TState, TResult>(BatchPlan plan, IConnectionManager manager, TState state, Func<DbDataReader, BatchPlan, TState, CancellationToken, Task<TResult>> read, CancellationToken token)
    {
        using var ambient = new BatchActivityBoundary(Activity.Current);
        CheckDisposed();
        await manager.EnsureConnectionOpenAsync(token).ConfigureAwait(false);
        var executable = Acquire(manager, plan, out var bucket);
        var completed = false;
        try
        {
            TResult result;
            DbDataReader reader;
            using (QueryActivities.Source.StartActivity(QueryActivities.BatchExecute))
                reader = await executable.ExecuteReaderAsync(token).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
                result = await read(reader, plan, state, token).ConfigureAwait(false);
            completed = !token.IsCancellationRequested;
            return result;
        }
        finally
        {
            var recycled = TryRecycle(bucket, executable, plan, completed);
            if (!recycled)
                await executable.DisposeAsync().ConfigureAwait(false);
            BatchExecutionDiagnostics.OnReleased(executable, recycled);
        }
    }

    /// <summary>Streams a rendered batch's result rows; the reader stays open for the whole batch.</summary>
    /// <param name="plan">The rendered batch.</param>
    /// <param name="mapper">The compiled row mapper.</param>
    /// <param name="cancellationToken">Cancels enumeration.</param>
    /// <param name="connectionManager">The connection the batch was routed to.</param>
    /// <returns>The result rows.</returns>
    public async IAsyncEnumerable<TResult> RunStream<TResult>(BatchPlan plan, Func<IDataRecord, TResult> mapper, [EnumeratorCancellation] CancellationToken cancellationToken, IConnectionManager connectionManager)
    {
        using var ambient = new BatchActivityBoundary(Activity.Current);
        CheckDisposed();
        await connectionManager.EnsureConnectionOpenAsync(cancellationToken).ConfigureAwait(false);
        var executable = Acquire(connectionManager, plan, out var bucket);
        var completed = false;
        try
        {
            DbDataReader reader;
            using (QueryActivities.Source.StartActivity(QueryActivities.BatchExecute))
                reader = await executable.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                await ResultSetNavigator.AdvanceToResultSetAsync(reader, cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    yield return mapper(reader);
            }
            completed = !cancellationToken.IsCancellationRequested;
        }
        finally
        {
            var recycled = TryRecycle(bucket, executable, plan, completed);
            if (!recycled)
                await executable.DisposeAsync().ConfigureAwait(false);
            BatchExecutionDiagnostics.OnReleased(executable, recycled);
        }
    }

    internal void ClearCache(bool disposing) => _executables.Clear(disposing);

    // The driver's child may remain alive until the reader is disposed; stopping it later
    // can restore the already-stopped send span. Keep the send span's stop point at reader
    // return, and restore the caller's ambient activity after all provider resources unwind.
    private readonly struct BatchActivityBoundary(Activity? parent) : IDisposable
    {
        public void Dispose()
        {
            if (!ReferenceEquals(Activity.Current, parent))
                Activity.Current = parent;
        }
    }

    internal int ExecutableCacheHits => _executables.Hits;

    private Executable Acquire(IConnectionManager manager, BatchPlan plan, out Bucket? bucket)
    {
        GuardPostgresParameters(plan);

        var connection = manager.GetConnection();
        var native = !plan.UseJoinedCommand && connection.CanCreateBatch;
        GuardParameterCounts(connection, plan, joined: !native);
        bucket = null;
        var cached = plan.CacheExecutable ? _executables.Take(connection, plan, native, out bucket) : null;
        var executable = cached ?? CreateExecutable(connection, plan, native, bucket is not null);
        try
        {
            // A fresh executable already has the driver's defaults. Refresh any mutable default only
            // when reusing it, and leave the explicit context override in charge on either path.
            var timeout = _commandTimeout ?? (cached is not null ? _timeoutSource?.GetDefaultTimeout(connection) : null);
            Bind(executable, plan, _currentTransaction(manager), timeout);
            if (_logParams) LogBatch(plan);
            BatchExecutionDiagnostics.OnAcquired(executable);
            return executable;
        }
        catch
        {
            executable.Dispose();
            throw;
        }
    }

    private static Executable CreateExecutable(DbConnection connection, BatchPlan plan, bool native, bool cache)
    {
        if (native)
        {
            var batch = connection.CreateBatch();
            try
            {
                foreach (var statement in plan.Statements)
                {
                    var child = batch.CreateBatchCommand();
                    child.CommandText = statement.Sql;
                    batch.BatchCommands.Add(child);
                }
                return new Executable(batch, null, cache ? plan : null);
            }
            catch
            {
                batch.Dispose();
                throw;
            }
        }

        var command = connection.CreateCommand();
        try
        {
            command.CommandText = plan.ToSql();
            return new Executable(null, command, cache ? plan : null);
        }
        catch
        {
            command.Dispose();
            throw;
        }
    }

    private void Bind(Executable executable, BatchPlan plan, DbTransaction? transaction, int? commandTimeout)
    {
        // Prefix-preserving dialects (SQLite) bind a written prefix as part of the parameter
        // identity, while typed steps mint unprefixed names that render with the dialect prefix
        // (SQLite: $name). An unprefixed typed name cannot coexist with a prefixed raw name of
        // the same bare name in one physical command (Microsoft.Data.Sqlite refuses the
        // ambiguous binding), so a plan that mixes typed and parameterized raw steps binds its
        // typed parameters under their explicit rendered names; the collision guard has already
        // refused a raw name that equals a typed rendered name. Plans without raw parameters
        // keep the historical unprefixed binding names.
        var explicitTypedPrefix = ExplicitTypedPrefix(plan);

        string TypedBindName(string name) => explicitTypedPrefix is { } prefix
            && BatchStepSpec.SplitRawParameterName(name).Prefix is null
                ? prefix + name
                : name;

        // Use the provider factories even on a hit: driver-specific metadata can be value-dependent
        // (for example, a parameter can be a TVP). L2 reuses the commands, not their old bindings.
        if (executable.Batch is { } batch)
        {
            if (transaction is not null)
                batch.Transaction = transaction;
            if (commandTimeout is int timeout)
                batch.Timeout = timeout;

            for (var i = 0; i < plan.Statements.Count; i++)
            {
                var child = batch.BatchCommands[i];
                // A parameterized raw statement binds its caller descriptors through the provider
                // hook (the ExecuteRaw path), so DbType/Size/TypeName and table parameters behave
                // exactly as they do outside a batch. A DbBatchCommand is not a DbCommand, so the
                // native path uses the command-unaware hook; providers that need the executing
                // command (minting through it) see it on the joined-command path below.
                if (plan.Statements[i].RawParameters is { } descriptors)
                {
                    foreach (var descriptor in descriptors)
                        child.Parameters.Add(_createProcedureParamSimple(descriptor));
                    continue;
                }

                foreach (var parameter in plan.Statements[i].Parameters)
                    child.Parameters.Add(_createParam(TypedBindName(parameter.Name), parameter.Value));
            }
        }
        else if (executable.Command is { } command)
        {
            if (transaction is not null)
                command.Transaction = transaction;
            if (commandTimeout is int timeout)
                command.CommandTimeout = timeout;
            foreach (var statement in plan.Statements)
            {
                if (statement.RawParameters is { } descriptors)
                {
                    foreach (var descriptor in descriptors)
                        command.Parameters.Add(_createProcedureParamAware(command, descriptor));
                    continue;
                }

                foreach (var parameter in statement.Parameters)
                {
                    var boundName = TypedBindName(parameter.Name);
                    if (plan.JoinedParameterCount.HasValue && NormParam.IsName(parameter.Name)
                        && command.Parameters.Contains(boundName))
                        continue;

                    var bound = _createParamAware(command, boundName, parameter.Value);
                    if (parameter.IsBatchProcedureInput)
                    {
                        if (parameter.DbType is { } type)
                            bound.DbType = type;
                        if (parameter.Size is int size)
                            bound.Size = size;
                    }
                    command.Parameters.Add(bound);
                }
            }
        }
    }

    // The rendered typed-parameter prefix (SQLite: $) when this plan mixes typed steps with a
    // parameterized raw step on a prefix-preserving dialect; otherwise null (historical names).
    // MakeParam("") is the bare placeholder prefix of the dialect.
    private string? ExplicitTypedPrefix(BatchPlan plan)
    {
        if (_dialect() is not SqlDialectBase { BatchRawPreservesParameterPrefix: true } dialect)
            return null;
        foreach (var statement in plan.Statements)
        {
            if (statement.RawParameters is { Count: > 0 })
                return dialect.MakeParam(string.Empty);
        }

        return null;
    }

    private bool TryRecycle(Bucket? bucket, Executable executable, BatchPlan plan, bool completed)
    {
        if (!completed || bucket is null)
            return false;

        try
        {
            executable.ResetBindings(executable.Batch is not null
                && _dialect() is SqlDialectBase { RecreateParameterizedBatchCommandsOnReuse: true });
        }
        catch
        {
            // A provider that cannot reset this object can still use a fresh one on the next run.
            return false;
        }
        return _executables.TryReturn(bucket, executable, plan);
    }

    private void GuardParameterCounts(DbConnection connection, BatchPlan plan, bool joined)
    {
        var dialect = _dialect();
        if (joined && dialect is SqlDialectBase { HasPerStatementParameterLimit: false })
        {
            CommandParameterLimit.Validate(dialect, connection,
                plan.JoinedParameterCount ?? plan.Statements.Sum(statement => statement.Parameters.Count));
            return;
        }

        foreach (var statement in plan.Statements)
            CommandParameterLimit.Validate(dialect, connection, statement.Parameters.Count);
    }

    private void LogBatch(BatchPlan plan)
    {
        _logger!.LogDebug("Executing batch: {sql}", plan.ToSql());

        if (_logSensitiveData)
        {
            foreach (var statement in plan.Statements)
            {
                foreach (var parameter in statement.Parameters)
                    _logger!.LogDebug("param {name} is {value}", parameter.Name, parameter.Value);
            }
        }
        else if (plan.Statements.Count > 0 && plan.Statements[0].Parameters.Count > 0)
        {
            _logger!.LogDebug("Use {method} to see param values", nameof(_logSensitiveData));
        }
    }

    private static List<TResult> Read<TResult>(DbDataReader reader, Func<IDataRecord, TResult> mapper)
    {
        ResultSetNavigator.AdvanceToResultSet(reader);

        var list = new List<TResult>();
        while (reader.Read())
            list.Add(mapper(reader));

        return list;
    }

    private static async Task<List<TResult>> ReadAsync<TResult>(DbDataReader reader, Func<IDataRecord, TResult> mapper, CancellationToken cancellationToken)
    {
        await ResultSetNavigator.AdvanceToResultSetAsync(reader, cancellationToken).ConfigureAwait(false);

        var list = new List<TResult>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            list.Add(mapper(reader));

        return list;
    }

    private static BatchResult ReadMultiple(DbDataReader reader, BatchPlan plan, IReadOnlyList<IBatchResultMaterializer> materializers)
    {
        ValidateMaterializerCount(plan, materializers);

        ResultSetNavigator.AdvanceToResultSet(reader);

        var sets = new List<IList>(materializers.Count);
        var resultTypes = new List<Type>(materializers.Count);
        var columnNames = new List<string[]>(materializers.Count);
        for (var i = 0; i < materializers.Count; i++)
        {
            if (reader.FieldCount == 0)
                throw MissingResultSet(plan, i);

            columnNames.Add(SnapshotColumns(reader));
            sets.Add(materializers[i].Read(reader));
            resultTypes.Add(materializers[i].ResultType);

            if (i < materializers.Count - 1 && !ResultSetNavigator.MoveToNextResultSet(reader))
                throw MissingResultSet(plan, i + 1);
        }

        if (plan.DrainTrailingEffects && ResultSetNavigator.MoveToNextResultSet(reader))
            throw new InvalidOperationException("The variant batch produced an undeclared result set.");

        // The driver reports one affected-row total for the whole batch; the reader is still owned by
        // the caller's using, so this only reads metadata (no release, no ownership change).
        return new BatchResult(sets, resultTypes, columnNames, CommandReaderOwner.ReadRecordsAffected(reader));
    }

    private static async Task<BatchResult> ReadMultipleAsync(DbDataReader reader, BatchPlan plan, IReadOnlyList<IBatchResultMaterializer> materializers, CancellationToken cancellationToken)
    {
        ValidateMaterializerCount(plan, materializers);

        await ResultSetNavigator.AdvanceToResultSetAsync(reader, cancellationToken).ConfigureAwait(false);

        var sets = new List<IList>(materializers.Count);
        var resultTypes = new List<Type>(materializers.Count);
        var columnNames = new List<string[]>(materializers.Count);
        for (var i = 0; i < materializers.Count; i++)
        {
            if (reader.FieldCount == 0)
                throw MissingResultSet(plan, i);

            columnNames.Add(SnapshotColumns(reader));
            sets.Add(await materializers[i].ReadAsync(reader, cancellationToken).ConfigureAwait(false));
            resultTypes.Add(materializers[i].ResultType);

            if (i < materializers.Count - 1
                && !await ResultSetNavigator.MoveToNextResultSetAsync(reader, cancellationToken).ConfigureAwait(false))
            {
                throw MissingResultSet(plan, i + 1);
            }
        }

        // See ReadMultiple: one driver total for the whole batch, read as metadata only.
        return new BatchResult(sets, resultTypes, columnNames, CommandReaderOwner.ReadRecordsAffected(reader));
    }

    private static string[] SnapshotColumns(DbDataReader reader)
    {
        var names = new string[reader.FieldCount];
        for (var i = 0; i < names.Length; i++)
            names[i] = reader.GetName(i);

        return names;
    }

    /// <summary>
    /// Defensive internal-contract guard: the public API always supplies exactly one materialiser per
    /// declared result set, so a mismatch indicates an executor bug rather than caller input.
    /// </summary>
    private static void ValidateMaterializerCount(BatchPlan plan, IReadOnlyList<IBatchResultMaterializer> materializers)
    {
        if (materializers.Count != plan.Results.Count)
            throw new InvalidOperationException(
                $"The batch declares {plan.Results.Count} result set(s) but {materializers.Count} materialiser(s) were supplied; one materialiser per declared result set is required.");
    }

    /// <summary>
    /// Defensive internal-contract guard: SQL always returns every declared result set, so a provider
    /// returning fewer means a broken internal contract rather than caller input.
    /// </summary>
    private static InvalidOperationException MissingResultSet(BatchPlan plan, int returnedCount)
        => new($"The batch declares {plan.Results.Count} result set(s) but the provider returned only {returnedCount}; a declared result set is missing from the batch output.");

    private static object? ReadScalar(DbDataReader reader)
    {
        ResultSetNavigator.AdvanceToResultSet(reader);

        if (!reader.Read())
            return null;

        var value = reader.GetValue(0);
        return value is DBNull ? null : value;
    }

    private static async Task<object?> ReadScalarAsync(DbDataReader reader, CancellationToken cancellationToken)
    {
        await ResultSetNavigator.AdvanceToResultSetAsync(reader, cancellationToken).ConfigureAwait(false);

        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return null;

        var value = reader.GetValue(0);
        return value is DBNull ? null : value;
    }

    [System.Diagnostics.Conditional("DEBUG")]
    private void CheckDisposed() => ObjectDisposedException.ThrowIf(_isDisposed(), nameof(DataContext));
}
