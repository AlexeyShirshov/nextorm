using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Text.Json;
using NextORM.Core;

namespace NextORM.Postgres;

internal sealed partial class PgInlinePostgresExecutor
{
    private static readonly MethodInfo PgVectorParseMI = typeof(PgVector).GetMethod(nameof(PgVector.Parse), BindingFlags.Public | BindingFlags.Static)!;
    private static readonly MethodInfo PgHalfVectorParseMI = typeof(PgHalfVector).GetMethod(nameof(PgHalfVector.Parse), BindingFlags.Public | BindingFlags.Static)!;
    private static readonly MethodInfo PgSparseVectorParseMI = typeof(PgSparseVector).GetMethod(nameof(PgSparseVector.Parse), BindingFlags.Public | BindingFlags.Static)!;
    private static readonly MethodInfo PgBitParseMI = typeof(PgBit).GetMethod(nameof(PgBit.Parse), BindingFlags.Public | BindingFlags.Static)!;
    private static readonly MethodInfo VectorFromTextMI = typeof(PgInlinePostgresExecutor).GetMethod(nameof(ParseVector), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo ConvertFromProviderMI = typeof(IPropertyValueConverter).GetMethod(nameof(IPropertyValueConverter.ConvertFromProvider))!;

    private readonly Dictionary<string, global::PgInline.PgPreparedStatement> _preparedPlans = new(StringComparer.Ordinal);
    private readonly Dictionary<string, uint> _vectorTypeOids = new(StringComparer.Ordinal);

    private static Vector ParseVector(string text) => new(PgVector.Parse(text).ToArray());

    /// <summary>
    /// Executes <paramref name="query"/> through the owned PgInline engine and returns the
    /// materialised rows. With <paramref name="storeInCache"/> set to <see langword="false"/> this
    /// one call uses a transient prepared statement without reading or filling the executor prepared-plan cache; later calls still cache normally (the query object is never mutated).
    /// </summary>
    /// <typeparam name="TResult">The materialised row type.</typeparam>
    /// <param name="context">A PostgreSQL context supplying the dialect and planning.</param>
    /// <param name="query">The prepared-on-call fluent query command.</param>
    /// <param name="storeInCache">Whether this call may reuse and fill the prepared plan cache.</param>
    /// <returns>Every result row, materialised in result-set order.</returns>
    public List<TResult> ToList<TResult>(IDataSession context, QueryCommand<TResult> query, bool storeInCache)
        => ToListCore(context, query, storeInCache);

    internal List<TResult> ToListCore<TResult>(IDataSession context, QueryCommand<TResult> query, bool storeInCache)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(query);
        ThrowIfNativeTransactionActive("query");

        if (query.HasTemporarySource())
            return ExecuteTemporarySourceQuery(context, query);

        var (dialect, neutral) = PlanQueryForExecutor(context, query, CancellationToken.None);
        var (names, pgParameters) = ConvertParameters(neutral.Parameters);
        var sql = PgInlineSqlTranslator.Translate(neutral.Sql, names);
        var mapper = BuildMapper<TResult>(neutral.SelectList, neutral.OneColumn, dialect);
        var result = query.HasDataModifyingCte
            ? _engine.Query(sql, pgParameters)
            : QueryPrepared(sql, pgParameters, storeInCache);

        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    private static (DataSession Context, PostgresDialect Dialect) ValidateQueryContext(IDataSession context, QueryCommand query)
    {
        if (context is not DataSession dataSessionDialect || dataSessionDialect.Dialect is not PostgresDialect dialect)
            throw new ArgumentException(
                "The PgInline query path requires a database context whose dialect is PostgreSQL; the supplied context renders a different dialect or is not a database context.",
                nameof(context));

        if (query.MappingVariant != MappingVariant.Default)
            throw new NotSupportedException(
                "The PgInline query path does not route mapping variants yet; execute the query under the default variant.");

        if (context is ITransactionManager transactionManager && transactionManager.CurrentTransaction is not null)
            throw new NotSupportedException(
                "The PgInline query path does not join an open ADO.NET transaction; commit or roll it back first. " +
                "Transactional queries are outside this slice.");

        if (dataSessionDialect.HasEntityAccessPolicy || DataSession.StaticEntityAccessPolicies is { Length: > 0 })
            throw new NotSupportedException(
                "The PgInline query path does not evaluate entity-access policies yet and refuses to bypass them silently.");

        return (dataSessionDialect, dialect);
    }

    private static (PostgresDialect Dialect, NeutralPreparedQuery Neutral) PlanQueryForExecutor<TResult>(
        IDataSession context, QueryCommand<TResult> query, CancellationToken cancellationToken)
    {
        var (dataSessionDialect, dialect) = ValidateQueryContext(context, query);
        return (dialect, PrepareNeutralQueryExtended(dataSessionDialect, query, cancellationToken));
    }

    private static NeutralPreparedQuery PrepareNeutralQueryExtended(DataSession context, QueryCommand query, CancellationToken cancellationToken)
    {
        if (!query.HasDataModifyingCte)
            return context.PrepareNeutralQuery(query, cancellationToken);

        if (query.HasDeferredBulkCte)
            throw new NotSupportedException(
                "The neutral planning path does not execute deferred bulk-insert CTEs yet.");

        if (query.DocumentMode)
            throw new NotSupportedException(
                "The neutral planning path does not render JSON document mode yet.");

        if (query.CustomData is RawSqlOverride)
            throw new NotSupportedException(
                "The neutral planning path does not accept caller-owned raw SQL overrides; plan a fluent query instead.");

        if (!query.IsPrepared)
            query.PrepareCommand(dontCalculateHash: true, cancellationToken);
        else
            query.RefreshInValuesShape();

        var planner = CreateNeutralPlanner(context);
        var (withSql, sql, parameters, maxRecursionStmt) = planner.RenderSource(query);
        var fullSql = AppendMaxRecursionStmt(withSql is null ? sql : withSql + sql, maxRecursionStmt);
        return new NeutralPreparedQuery(
            fullSql,
            parameters,
            query.SelectList ?? throw new InvalidOperationException("The prepared query carries no projection to materialise."),
            query.OneColumn);
    }

    private static QueryPlanner CreateNeutralPlanner(DataSession context)
    {
        static Expression FailMap(SelectExpression _, Expression __) =>
            throw new NotSupportedException("The neutral PgInline renderer does not build ADO.NET column mappers.");
        static DbParameter FailParam(DbCommand _, string __, object? ___) =>
            throw new NotSupportedException("The neutral PgInline renderer does not create ADO.NET parameters.");
        static DbParameter FailSimpleParam(string _, object? __) =>
            throw new NotSupportedException("The neutral PgInline renderer does not create ADO.NET parameters.");

        return new QueryPlanner(
            context,
            () => context.Dialect,
            context.GetType(),
            new ProviderHooks(FailMap, FailParam, FailSimpleParam),
            new LoggingOptions(context.Logger),
            context.EntityMetadataProvider,
            context.EntityVariantResolver);
    }

    private static string AppendMaxRecursionStmt(string sql, string? maxRecursionStmt)
    {
        if (maxRecursionStmt is null)
            return sql;

        var trimmed = sql.TrimEnd();
        return trimmed.EndsWith(';')
            ? trimmed[..^1] + " " + maxRecursionStmt + ";"
            : trimmed + " " + maxRecursionStmt;
    }

    private List<TResult> ExecuteTemporarySourceQuery<TResult>(IDataSession context, QueryCommand<TResult> query)
    {
        var (commands, resultIndex, dialect, selectList, oneColumn) = PrepareTemporarySourceBatch(context, query);
        var executed = _engine.ExecuteBatch(
            commands, global::PgInline.PgBatchMode.Atomic, new global::PgInline.PgCommandOptions());
        var result = executed.Results[resultIndex];
        var mapper = BuildMapper<TResult>(selectList, oneColumn, dialect);
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    private async Task<List<TResult>> ExecuteTemporarySourceQueryAsync<TResult>(
        IDataSession context, QueryCommand<TResult> query, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (commands, resultIndex, dialect, selectList, oneColumn) = PrepareTemporarySourceBatch(context, query);
        var executed = await _engine
            .ExecuteBatchAsync(
                commands,
                global::PgInline.PgBatchMode.Atomic,
                new global::PgInline.PgCommandOptions(cancellationToken, null))
            .ConfigureAwait(false);
        var result = executed.Results[resultIndex];
        var mapper = BuildMapper<TResult>(selectList, oneColumn, dialect);
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    private (global::PgInline.PgBatchCommand[] Commands, int ResultIndex, PostgresDialect Dialect, SelectExpression[] SelectList, bool OneColumn)
        PrepareTemporarySourceBatch<TResult>(IDataSession context, QueryCommand<TResult> query)
    {
        var (dataSessionDialect, dialect) = ValidateQueryContext(context, query);
        var batch = ((IBatchExecutor)dataSessionDialect).RenderTemporarySourceBatch(query);
        if (batch.Results.Count == 0)
            throw new InvalidOperationException("The temporary-source batch rendered no result-bearing query.");

        var resultSql = batch.Results[0].Sql;
        var resultIndex = -1;
        var commands = new global::PgInline.PgBatchCommand[batch.Statements.Count];
        for (var i = 0; i < batch.Statements.Count; i++)
        {
            var statement = batch.Statements[i];
            if (resultIndex < 0 && string.Equals(statement.Sql, resultSql, StringComparison.Ordinal))
                resultIndex = i;
            var (names, values) = ConvertParameters(statement.Parameters);
            commands[i] = new global::PgInline.PgBatchCommand(PgInlineSqlTranslator.Translate(statement.Sql, names), values);
        }

        if (resultIndex < 0)
            throw new InvalidOperationException("The temporary-source batch has no statement matching its result query.");

        return (commands, resultIndex, dialect,
            query.SelectList ?? throw new InvalidOperationException("The prepared temporary-source query carries no projection to materialise."),
            query.OneColumn);
    }

    /// <summary>
    /// Asynchronously executes <paramref name="query"/> exactly as
    /// <see cref="ToList{TResult}(IDataSession, QueryCommand{TResult})"/> and returns the
    /// materialised rows. Uses the executor's prepared-plan cache unless
    /// <see cref="ToListAsync{TResult}(IDataSession, QueryCommand{TResult}, bool, CancellationToken)"/>
    /// is called with <c>storeInCache: false</c>.
    /// </summary>
    /// <typeparam name="TResult">The materialised row type.</typeparam>
    /// <param name="context">A PostgreSQL context supplying the dialect and planning.</param>
    /// <param name="query">The prepared-on-call fluent query command.</param>
    /// <returns>A task producing every result row, materialised in result-set order.</returns>
    public Task<List<TResult>> ToListAsync<TResult>(IDataSession context, QueryCommand<TResult> query)
        => ToListAsync(context, query, storeInCache: true, CancellationToken.None);

    /// <summary>
    /// Asynchronously executes <paramref name="query"/> exactly as
    /// <see cref="ToList{TResult}(IDataSession, QueryCommand{TResult})"/>, cancelling the wait
    /// with <paramref name="cancellationToken"/>.
    /// </summary>
    /// <typeparam name="TResult">The materialised row type.</typeparam>
    /// <param name="context">A PostgreSQL context supplying the dialect and planning.</param>
    /// <param name="query">The prepared-on-call fluent query command.</param>
    /// <param name="cancellationToken">Cancels preparation and execution.</param>
    /// <returns>A task producing every result row, materialised in result-set order.</returns>
    public Task<List<TResult>> ToListAsync<TResult>(IDataSession context, QueryCommand<TResult> query, CancellationToken cancellationToken)
        => ToListAsync(context, query, storeInCache: true, cancellationToken);

    /// <summary>
    /// Asynchronously executes <paramref name="query"/> exactly as
    /// <see cref="ToList{TResult}(IDataSession, QueryCommand{TResult})"/> and returns the
    /// materialised rows. With <paramref name="storeInCache"/> set to <see langword="false"/> the
    /// call uses a transient prepared statement and does not read or fill the executor's prepared
    /// plan cache; subsequent calls still use the cache normally (the query's shared
    /// <c>Cache</c> flag is never mutated).
    /// </summary>
    /// <typeparam name="TResult">The materialised row type.</typeparam>
    /// <param name="context">A PostgreSQL context supplying the dialect and planning.</param>
    /// <param name="query">The prepared-on-call fluent query command.</param>
    /// <param name="storeInCache">Whether this call may reuse and fill the executor's prepared plan cache.</param>
    /// <param name="cancellationToken">Cancels preparation and execution.</param>
    /// <returns>A task producing every result row, materialised in result-set order.</returns>
    public async Task<List<TResult>> ToListAsync<TResult>(
        IDataSession context, QueryCommand<TResult> query, bool storeInCache, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(query);
        ThrowIfNativeTransactionActive("query");
        cancellationToken.ThrowIfCancellationRequested();

        if (query.HasTemporarySource())
            return await ExecuteTemporarySourceQueryAsync(context, query, cancellationToken).ConfigureAwait(false);

        var (dialect, neutral) = PlanQueryForExecutor(context, query, cancellationToken);
        var (names, pgParameters) = ConvertParameters(neutral.Parameters);
        var sql = PgInlineSqlTranslator.Translate(neutral.Sql, names);
        var mapper = BuildMapper<TResult>(neutral.SelectList, neutral.OneColumn, dialect);
        var result = query.HasDataModifyingCte
            ? await _engine
                .QueryAsync(sql, new global::PgInline.PgCommandOptions(cancellationToken, null), pgParameters)
                .ConfigureAwait(false)
            : await QueryPreparedAsync(sql, pgParameters, storeInCache, cancellationToken).ConfigureAwait(false);

        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    private global::PgInline.PgResult QueryPrepared(string sql, global::PgInline.PgParameter[] parameters, bool storeInCache)
    {
        if (HasUnspecifiedParameterType(parameters))
            return _engine.Query(sql, parameters);

        var oids = BuildParameterOids(parameters);
        var key = BuildPreparedPlanKey(sql, oids);
        if (_preparedPlans.TryGetValue(key, out var cached))
            return cached.Query(parameters);

        if (!storeInCache)
        {
            using var transient = _engine.PrepareWithOids(sql, oids);
            return transient.Query(parameters);
        }

        var prepared = _engine.PrepareWithOids(sql, oids);
        _preparedPlans[key] = prepared;
        return prepared.Query(parameters);
    }

    private async Task<global::PgInline.PgResult> QueryPreparedAsync(
        string sql, global::PgInline.PgParameter[] parameters, bool storeInCache, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var options = new global::PgInline.PgCommandOptions(cancellationToken, null);
        if (HasUnspecifiedParameterType(parameters))
            return await _engine.QueryAsync(sql, options, parameters).ConfigureAwait(false);

        var oids = BuildParameterOids(parameters);
        var key = BuildPreparedPlanKey(sql, oids);
        if (_preparedPlans.TryGetValue(key, out var cached))
            return await cached.QueryAsync(options, parameters).ConfigureAwait(false);

        if (!storeInCache)
        {
            var transient = await _engine
                .PrepareWithOidsAsync(sql, cancellationToken, oids)
                .ConfigureAwait(false);
            try
            {
                return await transient.QueryAsync(options, parameters).ConfigureAwait(false);
            }
            finally
            {
                await transient.DisposeAsync().ConfigureAwait(false);
            }
        }

        var prepared = await _engine
            .PrepareWithOidsAsync(sql, cancellationToken, oids)
            .ConfigureAwait(false);
        _preparedPlans[key] = prepared;
        return await prepared.QueryAsync(options, parameters).ConfigureAwait(false);
    }

    private static bool HasUnspecifiedParameterType(global::PgInline.PgParameter[] parameters)
    {
        for (var i = 0; i < parameters.Length; i++)
        {
            var parameter = parameters[i];
            if (parameter.IsNull || parameter.TypeOid == 0 || parameter.TypeOid == (uint)global::PgInline.PgType.Unknown)
                return true;
        }

        return false;
    }

    private static uint[] BuildParameterOids(global::PgInline.PgParameter[] parameters)
    {
        var oids = new uint[parameters.Length];
        for (var i = 0; i < oids.Length; i++)
            oids[i] = parameters[i].TypeOid;
        return oids;
    }

    private static string BuildPreparedPlanKey(string sql, uint[] oids)
    {
        var builder = new StringBuilder(sql.Length + oids.Length * 8);
        builder.Append(sql).Append('\u001f');
        for (var i = 0; i < oids.Length; i++)
        {
            if (i > 0)
                builder.Append(',');
            builder.Append(oids[i]);
        }

        return builder.ToString();
    }

    private void DisposePreparedPlans()
    {
        foreach (var prepared in _preparedPlans.Values)
            prepared.Dispose();
        _preparedPlans.Clear();
    }

    private async ValueTask DisposePreparedPlansAsync()
    {
        foreach (var prepared in _preparedPlans.Values)
            await prepared.DisposeAsync().ConfigureAwait(false);
        _preparedPlans.Clear();
    }

    private (string[] Names, global::PgInline.PgParameter[] Values) ConvertParameters(IReadOnlyList<Parameter> parameters)
    {
        var names = new string[parameters.Count];
        var values = new global::PgInline.PgParameter[parameters.Count];
        for (var i = 0; i < parameters.Count; i++)
        {
            names[i] = parameters[i].Name;
            values[i] = ConvertParameterValue(parameters[i].Value);
        }

        return (names, values);
    }

    private global::PgInline.PgParameter ConvertParameterValue(object? value)
    {
        switch (value)
        {
            case null or DBNull:
                return global::PgInline.PgParameter.Null(global::PgInline.PgType.Unknown);
            case PgVector vector:
                return VectorParameter("vector", vector.ToString());
            case PgHalfVector halfVector:
                return VectorParameter("halfvec", halfVector.ToString());
            case PgSparseVector sparseVector:
                return VectorParameter("sparsevec", sparseVector.ToString());
            case Vector vector:
                return VectorParameter("vector", new PgVector(vector.ToArray()).ToString());
            case PgBit bit:
                return global::PgInline.PgParameter.FromText(global::PgInline.PgType.Unknown, bit.ToString());
            default:
                return BindParameter(value);
        }
    }

    internal global::PgInline.PgParameter BindParameter(object? value)
        => PgInlineSqlTranslator.ToPgParameter(value, _resolveParameterType);

    private global::PgInline.PgParameter VectorParameter(string typeName, string text)
    {
        if (!_vectorTypeOids.TryGetValue(typeName, out var oid))
        {
            oid = _engine.GetTypeInfo(typeName).Oid;
            _vectorTypeOids[typeName] = oid;
        }

        return global::PgInline.PgParameter.FromText(oid, text);
    }

    /// <summary>
    /// Begins the one consumer-owned local native transaction with the requested isolation level.
    /// </summary>
    /// <param name="isolationLevel">The requested isolation level (ReadUncommitted, ReadCommitted, RepeatableRead or Serializable).</param>
    /// <returns>The active native transaction handle.</returns>
    /// <exception cref="NotSupportedException"><paramref name="isolationLevel"/> is not a PostgreSQL isolation level.</exception>
    /// <exception cref="InvalidOperationException">A native transaction is already active on this executor.</exception>
    public PgInlinePostgresTransaction BeginNativeTransaction(IsolationLevel isolationLevel)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_activeNativeTransaction is { IsCompleted: false })
            throw new InvalidOperationException(
                "A native PgInline transaction is already active on this executor; nested or concurrent " +
                "transactions are not supported. Commit or roll it back before beginning another one.");

        var pgLevel = ToPgIsolationLevel(isolationLevel);
        var transaction = new PgInlinePostgresTransaction(
            this, _engine.BeginTransaction(pgLevel, false), begunAsync: false, isolationLevel);
        _activeNativeTransaction = transaction;
        return transaction;
    }

    /// <summary>
    /// Asynchronously begins the one consumer-owned local native transaction with the requested
    /// isolation level.
    /// </summary>
    /// <param name="isolationLevel">The requested isolation level (ReadUncommitted, ReadCommitted, RepeatableRead or Serializable).</param>
    /// <returns>A task yielding the active native transaction handle.</returns>
    /// <exception cref="NotSupportedException"><paramref name="isolationLevel"/> is not a PostgreSQL isolation level.</exception>
    /// <exception cref="InvalidOperationException">A native transaction is already active on this executor.</exception>
    public Task<PgInlinePostgresTransaction> BeginNativeTransactionAsync(IsolationLevel isolationLevel)
        => BeginNativeTransactionAsync(isolationLevel, CancellationToken.None);

    /// <summary>
    /// Asynchronously begins the one consumer-owned local native transaction with the requested
    /// isolation level and cancellation support.
    /// </summary>
    /// <param name="isolationLevel">The requested isolation level (ReadUncommitted, ReadCommitted, RepeatableRead or Serializable).</param>
    /// <param name="cancellationToken">Cancels the begin request.</param>
    /// <returns>A task yielding the active native transaction handle.</returns>
    public async Task<PgInlinePostgresTransaction> BeginNativeTransactionAsync(IsolationLevel isolationLevel, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_activeNativeTransaction is { IsCompleted: false })
            throw new InvalidOperationException(
                "A native PgInline transaction is already active on this executor; nested or concurrent " +
                "transactions are not supported. Commit or roll it back before beginning another one.");

        var pgLevel = ToPgIsolationLevel(isolationLevel);
        var inner = await _engine.BeginTransactionAsync(pgLevel, false, cancellationToken).ConfigureAwait(false);
        var transaction = new PgInlinePostgresTransaction(this, inner, begunAsync: true, isolationLevel);
        _activeNativeTransaction = transaction;
        return transaction;
    }

    private static global::PgInline.PgIsolationLevel ToPgIsolationLevel(IsolationLevel isolationLevel) => isolationLevel switch
    {
        IsolationLevel.ReadUncommitted => global::PgInline.PgIsolationLevel.ReadUncommitted,
        IsolationLevel.ReadCommitted => global::PgInline.PgIsolationLevel.ReadCommitted,
        IsolationLevel.RepeatableRead => global::PgInline.PgIsolationLevel.RepeatableRead,
        IsolationLevel.Serializable => global::PgInline.PgIsolationLevel.Serializable,
        _ => throw new NotSupportedException(
            $"The PgInline native transaction path supports ReadUncommitted, ReadCommitted, RepeatableRead and Serializable isolation; IsolationLevel.{isolationLevel} is not a PostgreSQL isolation level here."),
    };

    private PgInlinePostgresTransaction RequireActiveTransaction(
        PgInlinePostgresTransaction transaction, bool async, string operation, string asyncAlternative, string syncAlternative)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        if (!ReferenceEquals(transaction.Owner, this))
            throw new ArgumentException(
                $"The supplied native transaction belongs to a different PgInlinePostgresExecutor; begin the transaction on the executor that runs the {operation}.",
                nameof(transaction));

        if (transaction.IsCompleted)
            throw new InvalidOperationException(
                "The supplied native transaction is already completed (committed, rolled back or disposed); begin a new transaction for further work.");

        if (!ReferenceEquals(_activeNativeTransaction, transaction))
            throw new InvalidOperationException(
                $"The supplied native transaction is not this executor's active transaction; only a transaction returned by BeginNativeTransaction() on this executor runs the {operation}.");

        if (async)
            transaction.ThrowIfBegunSynchronously(operation, syncAlternative);
        else
            transaction.ThrowIfBegunAsync(operation, asyncAlternative);

        return transaction;
    }

    private (string Sql, global::PgInline.PgParameter[] Parameters) PrepareNativeCommand(
        string sql, IReadOnlyList<ProcedureParameter> parameters, bool procedure, string? procedureName = null)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var names = new string[parameters.Count];
        var values = new global::PgInline.PgParameter[parameters.Count];
        for (var i = 0; i < parameters.Count; i++)
        {
            var parameter = parameters[i];
            if (parameter.Direction != ParameterDirection.Input)
                throw new NotSupportedException(
                    $"The PgInline native raw/procedure path supports input parameters only; parameter '{parameter.Name}' has direction {parameter.Direction}. Read procedure results through the returned rows instead.");
            if (parameter.TypeName is not null)
                throw new NotSupportedException(
                    $"The PgInline native raw/procedure path does not bind table-valued parameters (parameter '{parameter.Name}' declares TypeName '{parameter.TypeName}').");
            if (string.IsNullOrWhiteSpace(parameter.Name))
                throw new ArgumentException("A raw/procedure parameter must have a non-empty name.", nameof(parameters));

            names[i] = parameter.Name.TrimStart('@', ':');
            values[i] = ConvertParameterValue(parameter.Value);
        }

        string text;
        if (procedure)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(procedureName);
            var builder = new StringBuilder("CALL ").Append(procedureName).Append('(');
            for (var i = 0; i < names.Length; i++)
            {
                if (i > 0)
                    builder.Append(", ");
                builder.Append('@').Append(names[i]);
            }

            text = builder.Append(')').ToString();
        }
        else
        {
            text = sql;
        }

        return (PgInlineSqlTranslator.Translate(text, names), values);
    }

    /// <summary>
    /// Executes a parameterised provider-native raw SQL command through the PgInline engine and
    /// returns its buffered result. Named <c>@name</c> placeholders bind to the supplied input
    /// parameters; use <see cref="ExecuteBatch(IReadOnlyList{PgInlineBatchStatement}, PgInlineBatchMode)"/> for several statements in one call.
    /// </summary>
    /// <param name="sql">The SQL command text.</param>
    /// <param name="parameters">The input parameter descriptors referenced by <paramref name="sql"/>.</param>
    /// <returns>The buffered raw result.</returns>
    public PgInlineRawResult ExecuteRaw(string sql, params IReadOnlyList<ProcedureParameter> parameters)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ThrowIfNativeTransactionActive("raw command");
        var (translated, pgParameters) = PrepareNativeCommand(sql, parameters, procedure: false);
        return new PgInlineRawResult(_engine.Query(translated, pgParameters));
    }

    /// <summary>Asynchronously executes a parameterised provider-native raw SQL command through PgInline.</summary>
    /// <param name="sql">The SQL command text.</param>
    /// <param name="parameters">The input parameter descriptors referenced by <paramref name="sql"/>.</param>
    /// <param name="cancellationToken">Cancels preparation and execution.</param>
    /// <returns>A task producing the buffered raw result.</returns>
    public async Task<PgInlineRawResult> ExecuteRawAsync(string sql, IReadOnlyList<ProcedureParameter> parameters, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ThrowIfNativeTransactionActive("raw command");
        cancellationToken.ThrowIfCancellationRequested();
        var (translated, pgParameters) = PrepareNativeCommand(sql, parameters, procedure: false);
        var result = await _engine
            .QueryAsync(translated, new global::PgInline.PgCommandOptions(cancellationToken, null), pgParameters)
            .ConfigureAwait(false);
        return new PgInlineRawResult(result);
    }

    /// <summary>Asynchronously executes a parameterised raw SQL command without cancellation.</summary>
    /// <param name="sql">The SQL command text.</param>
    /// <param name="parameters">The input parameter descriptors referenced by <paramref name="sql"/>.</param>
    /// <returns>A task producing the buffered raw result.</returns>
    public Task<PgInlineRawResult> ExecuteRawAsync(string sql, params IReadOnlyList<ProcedureParameter> parameters)
        => ExecuteRawAsync(sql, parameters, CancellationToken.None);

    /// <summary>Executes a parameterised provider-native raw SQL command inside the active native transaction.</summary>
    /// <param name="sql">The SQL command text.</param>
    /// <param name="parameters">The input parameter descriptors referenced by <paramref name="sql"/>.</param>
    /// <param name="transaction">The active synchronous native transaction.</param>
    /// <returns>The buffered raw result.</returns>
    public PgInlineRawResult ExecuteRaw(string sql, IReadOnlyList<ProcedureParameter> parameters, PgInlinePostgresTransaction transaction)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        RequireActiveTransaction(transaction, async: false, "raw command", "use ExecuteRawAsync instead", "use ExecuteRaw instead");
        var (translated, pgParameters) = PrepareNativeCommand(sql, parameters, procedure: false);
        return new PgInlineRawResult(transaction.Inner.Query(translated, pgParameters));
    }

    /// <summary>Asynchronously executes a parameterised raw SQL command inside the active asynchronous native transaction.</summary>
    /// <param name="sql">The SQL command text.</param>
    /// <param name="parameters">The input parameter descriptors referenced by <paramref name="sql"/>.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <param name="cancellationToken">Cancels preparation and execution.</param>
    /// <returns>A task producing the buffered raw result.</returns>
    public async Task<PgInlineRawResult> ExecuteRawAsync(
        string sql, IReadOnlyList<ProcedureParameter> parameters, PgInlinePostgresTransaction transaction, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        RequireActiveTransaction(transaction, async: true, "raw command", "use ExecuteRaw instead", "use ExecuteRawAsync instead");
        cancellationToken.ThrowIfCancellationRequested();
        var (translated, pgParameters) = PrepareNativeCommand(sql, parameters, procedure: false);
        var result = await transaction.Inner
            .QueryAsync(translated, new global::PgInline.PgCommandOptions(cancellationToken, null), pgParameters)
            .ConfigureAwait(false);
        return new PgInlineRawResult(result);
    }

    /// <summary>Executes a parameterised stored procedure through PgInline's <c>CALL</c> form.</summary>
    /// <param name="name">The procedure name passed to PostgreSQL (<c>CALL name(...)</c>).</param>
    /// <param name="parameters">The input parameter descriptors passed positionally.</param>
    /// <returns>The buffered procedure result.</returns>
    public PgInlineRawResult ExecuteProcedure(string name, params IReadOnlyList<ProcedureParameter> parameters)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ThrowIfNativeTransactionActive("stored procedure");
        var (translated, pgParameters) = PrepareNativeCommand(string.Empty, parameters, procedure: true, procedureName: name);
        return new PgInlineRawResult(_engine.Query(translated, pgParameters));
    }

    /// <summary>Asynchronously executes a parameterised stored procedure through PgInline's <c>CALL</c> form.</summary>
    /// <param name="name">The procedure name passed to PostgreSQL.</param>
    /// <param name="parameters">The input parameter descriptors passed positionally.</param>
    /// <param name="cancellationToken">Cancels preparation and execution.</param>
    /// <returns>A task producing the buffered procedure result.</returns>
    public async Task<PgInlineRawResult> ExecuteProcedureAsync(
        string name, IReadOnlyList<ProcedureParameter> parameters, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ThrowIfNativeTransactionActive("stored procedure");
        cancellationToken.ThrowIfCancellationRequested();
        var (translated, pgParameters) = PrepareNativeCommand(string.Empty, parameters, procedure: true, procedureName: name);
        var result = await _engine
            .QueryAsync(translated, new global::PgInline.PgCommandOptions(cancellationToken, null), pgParameters)
            .ConfigureAwait(false);
        return new PgInlineRawResult(result);
    }

    /// <summary>Asynchronously executes a parameterised stored procedure without cancellation.</summary>
    /// <param name="name">The procedure name passed to PostgreSQL.</param>
    /// <param name="parameters">The input parameter descriptors passed positionally.</param>
    /// <returns>A task producing the buffered procedure result.</returns>
    public Task<PgInlineRawResult> ExecuteProcedureAsync(string name, params IReadOnlyList<ProcedureParameter> parameters)
        => ExecuteProcedureAsync(name, parameters, CancellationToken.None);

    /// <summary>Executes a parameterised stored procedure inside the active native transaction.</summary>
    /// <param name="name">The procedure name passed to PostgreSQL.</param>
    /// <param name="parameters">The input parameter descriptors passed positionally.</param>
    /// <param name="transaction">The active synchronous native transaction.</param>
    /// <returns>The buffered procedure result.</returns>
    public PgInlineRawResult ExecuteProcedure(string name, IReadOnlyList<ProcedureParameter> parameters, PgInlinePostgresTransaction transaction)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        RequireActiveTransaction(transaction, async: false, "stored procedure", "use ExecuteProcedureAsync instead", "use ExecuteProcedure instead");
        var (translated, pgParameters) = PrepareNativeCommand(string.Empty, parameters, procedure: true, procedureName: name);
        return new PgInlineRawResult(transaction.Inner.Query(translated, pgParameters));
    }

    /// <summary>Asynchronously executes a parameterised stored procedure inside the active asynchronous native transaction.</summary>
    /// <param name="name">The procedure name passed to PostgreSQL.</param>
    /// <param name="parameters">The input parameter descriptors passed positionally.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <param name="cancellationToken">Cancels preparation and execution.</param>
    /// <returns>A task producing the buffered procedure result.</returns>
    public async Task<PgInlineRawResult> ExecuteProcedureAsync(
        string name, IReadOnlyList<ProcedureParameter> parameters, PgInlinePostgresTransaction transaction, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        RequireActiveTransaction(transaction, async: true, "stored procedure", "use ExecuteProcedure instead", "use ExecuteProcedureAsync instead");
        cancellationToken.ThrowIfCancellationRequested();
        var (translated, pgParameters) = PrepareNativeCommand(string.Empty, parameters, procedure: true, procedureName: name);
        var result = await transaction.Inner
            .QueryAsync(translated, new global::PgInline.PgCommandOptions(cancellationToken, null), pgParameters)
            .ConfigureAwait(false);
        return new PgInlineRawResult(result);
    }

    /// <summary>Executes several parameterised statements in one provider-native PgInline batch.</summary>
    /// <param name="statements">The statements in execution order.</param>
    /// <param name="mode">Atomic (one transaction) or Sequential execution; see <see cref="PgInlineBatchMode"/>.</param>
    /// <returns>The per-statement results in order.</returns>
    /// <exception cref="PgInlineBatchException">A statement failed; carry the failed index, completed results and rollback outcome.</exception>
    public PgInlineBatchResult ExecuteBatch(IReadOnlyList<PgInlineBatchStatement> statements, PgInlineBatchMode mode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfNativeTransactionActive("batch");
        var commands = PrepareBatchCommands(statements);
        try
        {
            return new PgInlineBatchResult(_engine.ExecuteBatch(commands, ToPgBatchMode(mode), new global::PgInline.PgCommandOptions()).Results);
        }
        catch (global::PgInline.PgBatchException ex)
        {
            throw new PgInlineBatchException(ex);
        }
    }

    /// <summary>Asynchronously executes several parameterised statements in one provider-native PgInline batch.</summary>
    /// <param name="statements">The statements in execution order.</param>
    /// <param name="mode">Atomic (one transaction) or Sequential execution.</param>
    /// <param name="cancellationToken">Cancels the batch.</param>
    /// <returns>A task producing the per-statement results in order.</returns>
    public async Task<PgInlineBatchResult> ExecuteBatchAsync(
        IReadOnlyList<PgInlineBatchStatement> statements, PgInlineBatchMode mode, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfNativeTransactionActive("batch");
        cancellationToken.ThrowIfCancellationRequested();
        var commands = PrepareBatchCommands(statements);
        try
        {
            var result = await _engine
                .ExecuteBatchAsync(commands, ToPgBatchMode(mode), new global::PgInline.PgCommandOptions(cancellationToken, null))
                .ConfigureAwait(false);
            return new PgInlineBatchResult(result.Results);
        }
        catch (global::PgInline.PgBatchException ex)
        {
            throw new PgInlineBatchException(ex);
        }
    }

    /// <summary>Asynchronously executes a provider-native batch without cancellation.</summary>
    /// <param name="statements">The statements in execution order.</param>
    /// <param name="mode">Atomic (one transaction) or Sequential execution.</param>
    /// <returns>A task producing the per-statement results in order.</returns>
    public Task<PgInlineBatchResult> ExecuteBatchAsync(IReadOnlyList<PgInlineBatchStatement> statements, PgInlineBatchMode mode)
        => ExecuteBatchAsync(statements, mode, CancellationToken.None);

    /// <summary>Executes a provider-native batch inside the active native transaction.</summary>
    /// <param name="statements">The statements in execution order.</param>
    /// <param name="mode">Atomic or Sequential execution.</param>
    /// <param name="transaction">The active synchronous native transaction.</param>
    /// <returns>The per-statement results in order.</returns>
    public PgInlineBatchResult ExecuteBatch(
        IReadOnlyList<PgInlineBatchStatement> statements, PgInlineBatchMode mode, PgInlinePostgresTransaction transaction)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        RequireActiveTransaction(transaction, async: false, "batch", "use ExecuteBatchAsync instead", "use ExecuteBatch instead");
        var commands = PrepareBatchCommands(statements);
        try
        {
            return new PgInlineBatchResult(transaction.Inner.ExecuteBatch(commands, ToPgBatchMode(mode), new global::PgInline.PgCommandOptions()).Results);
        }
        catch (global::PgInline.PgBatchException ex)
        {
            throw new PgInlineBatchException(ex);
        }
    }

    /// <summary>Asynchronously executes a provider-native batch inside the active asynchronous native transaction.</summary>
    /// <param name="statements">The statements in execution order.</param>
    /// <param name="mode">Atomic or Sequential execution.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <param name="cancellationToken">Cancels the batch.</param>
    /// <returns>A task producing the per-statement results in order.</returns>
    public async Task<PgInlineBatchResult> ExecuteBatchAsync(
        IReadOnlyList<PgInlineBatchStatement> statements, PgInlineBatchMode mode, PgInlinePostgresTransaction transaction, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        RequireActiveTransaction(transaction, async: true, "batch", "use ExecuteBatch instead", "use ExecuteBatchAsync instead");
        cancellationToken.ThrowIfCancellationRequested();
        var commands = PrepareBatchCommands(statements);
        try
        {
            var result = await transaction.Inner
                .ExecuteBatchAsync(commands, ToPgBatchMode(mode), new global::PgInline.PgCommandOptions(cancellationToken, null))
                .ConfigureAwait(false);
            return new PgInlineBatchResult(result.Results);
        }
        catch (global::PgInline.PgBatchException ex)
        {
            throw new PgInlineBatchException(ex);
        }
    }

    private global::PgInline.PgBatchCommand[] PrepareBatchCommands(IReadOnlyList<PgInlineBatchStatement> statements)
    {
        ArgumentNullException.ThrowIfNull(statements);
        if (statements.Count == 0)
            throw new ArgumentException("A PgInline batch needs at least one statement.", nameof(statements));

        var commands = new global::PgInline.PgBatchCommand[statements.Count];
        for (var i = 0; i < commands.Length; i++)
        {
            var statement = statements[i]
                ?? throw new ArgumentException($"Batch statement at index {i} is null.", nameof(statements));
            var (sql, parameters) = PrepareNativeCommand(statement.Sql, statement.Parameters, procedure: false);
            commands[i] = new global::PgInline.PgBatchCommand(sql, parameters);
        }

        return commands;
    }

    private static global::PgInline.PgBatchMode ToPgBatchMode(PgInlineBatchMode mode) => mode switch
    {
        PgInlineBatchMode.Atomic => global::PgInline.PgBatchMode.Atomic,
        PgInlineBatchMode.Sequential => global::PgInline.PgBatchMode.Sequential,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown PgInline batch mode."),
    };

    /// <summary>
    /// Streams a PostgreSQL <c>COPY ... FROM STDIN</c> payload from <paramref name="source"/> through
    /// the PgInline engine. The caller owns the stream and keeps it open.
    /// </summary>
    /// <param name="sql">The COPY FROM STDIN statement text.</param>
    /// <param name="source">The stream providing the COPY payload.</param>
    /// <returns>The transfer outcome.</returns>
    public PgInlineCopyResult CopyFrom(string sql, Stream source)
        => CopyFrom(sql, source, progress: null);

    /// <summary>
    /// Streams a PostgreSQL <c>COPY ... FROM STDIN</c> payload from <paramref name="source"/> with
    /// progress reporting through the PgInline engine.
    /// </summary>
    /// <param name="sql">The COPY FROM STDIN statement text.</param>
    /// <param name="source">The stream providing the COPY payload.</param>
    /// <param name="progress">Optional progress callback receiving the transferred byte count.</param>
    /// <returns>The transfer outcome.</returns>
    public PgInlineCopyResult CopyFrom(string sql, Stream source, IProgress<long>? progress)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(source);
        ThrowIfNativeTransactionActive("COPY");
        PgInlineSqlTranslator.EnsureNoDirectDollarPlaceholders(sql);
        return new PgInlineCopyResult(_engine.CopyFrom(sql, source, new global::PgInline.PgCommandOptions(), progress));
    }

    /// <summary>Asynchronously streams a PostgreSQL <c>COPY ... FROM STDIN</c> payload through PgInline.</summary>
    /// <param name="sql">The COPY FROM STDIN statement text.</param>
    /// <param name="source">The stream providing the COPY payload.</param>
    /// <param name="cancellationToken">Cancels the transfer.</param>
    /// <returns>A task producing the transfer outcome.</returns>
    public Task<PgInlineCopyResult> CopyFromAsync(string sql, Stream source, CancellationToken cancellationToken)
        => CopyFromAsync(sql, source, progress: null, cancellationToken);

    /// <summary>Asynchronously streams a PostgreSQL <c>COPY ... FROM STDIN</c> payload with progress reporting.</summary>
    /// <param name="sql">The COPY FROM STDIN statement text.</param>
    /// <param name="source">The stream providing the COPY payload.</param>
    /// <param name="progress">Optional progress callback receiving the transferred byte count.</param>
    /// <param name="cancellationToken">Cancels the transfer.</param>
    /// <returns>A task producing the transfer outcome.</returns>
    public async Task<PgInlineCopyResult> CopyFromAsync(string sql, Stream source, IProgress<long>? progress, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(source);
        ThrowIfNativeTransactionActive("COPY");
        cancellationToken.ThrowIfCancellationRequested();
        PgInlineSqlTranslator.EnsureNoDirectDollarPlaceholders(sql);
        var result = await _engine
            .CopyFromAsync(sql, source, new global::PgInline.PgCommandOptions(cancellationToken, null), progress)
            .ConfigureAwait(false);
        return new PgInlineCopyResult(result);
    }

    /// <summary>Streams a PostgreSQL <c>COPY ... TO STDOUT</c> payload into <paramref name="destination"/> through PgInline.</summary>
    /// <param name="sql">The COPY TO STDOUT statement text.</param>
    /// <param name="destination">The caller-owned destination stream.</param>
    /// <returns>The transfer outcome.</returns>
    public PgInlineCopyResult CopyTo(string sql, Stream destination)
        => CopyTo(sql, destination, progress: null);

    /// <summary>Streams a PostgreSQL <c>COPY ... TO STDOUT</c> payload with progress reporting through PgInline.</summary>
    /// <param name="sql">The COPY TO STDOUT statement text.</param>
    /// <param name="destination">The caller-owned destination stream.</param>
    /// <param name="progress">Optional progress callback receiving the transferred byte count.</param>
    /// <returns>The transfer outcome.</returns>
    public PgInlineCopyResult CopyTo(string sql, Stream destination, IProgress<long>? progress)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(destination);
        ThrowIfNativeTransactionActive("COPY");
        PgInlineSqlTranslator.EnsureNoDirectDollarPlaceholders(sql);
        return new PgInlineCopyResult(_engine.CopyTo(sql, destination, new global::PgInline.PgCommandOptions(), progress));
    }

    /// <summary>Asynchronously streams a PostgreSQL <c>COPY ... TO STDOUT</c> payload into <paramref name="destination"/>.</summary>
    /// <param name="sql">The COPY TO STDOUT statement text.</param>
    /// <param name="destination">The caller-owned destination stream.</param>
    /// <param name="cancellationToken">Cancels the transfer.</param>
    /// <returns>A task producing the transfer outcome.</returns>
    public Task<PgInlineCopyResult> CopyToAsync(string sql, Stream destination, CancellationToken cancellationToken)
        => CopyToAsync(sql, destination, progress: null, cancellationToken);

    /// <summary>Asynchronously streams a PostgreSQL <c>COPY ... TO STDOUT</c> payload with progress reporting.</summary>
    /// <param name="sql">The COPY TO STDOUT statement text.</param>
    /// <param name="destination">The caller-owned destination stream.</param>
    /// <param name="progress">Optional progress callback receiving the transferred byte count.</param>
    /// <param name="cancellationToken">Cancels the transfer.</param>
    /// <returns>A task producing the transfer outcome.</returns>
    public async Task<PgInlineCopyResult> CopyToAsync(string sql, Stream destination, IProgress<long>? progress, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(destination);
        ThrowIfNativeTransactionActive("COPY");
        cancellationToken.ThrowIfCancellationRequested();
        PgInlineSqlTranslator.EnsureNoDirectDollarPlaceholders(sql);
        var result = await _engine
            .CopyToAsync(sql, destination, new global::PgInline.PgCommandOptions(cancellationToken, null), progress)
            .ConfigureAwait(false);
        return new PgInlineCopyResult(result);
    }

    /// <summary>
    /// Streams a PostgreSQL <c>COPY ... FROM STDIN</c> payload from <paramref name="source"/> through
    /// the PgInline engine inside the active synchronous native transaction.
    /// </summary>
    /// <param name="sql">The COPY FROM STDIN statement text.</param>
    /// <param name="source">The stream providing the COPY payload.</param>
    /// <param name="transaction">The active synchronous native transaction.</param>
    /// <returns>The transfer outcome.</returns>
    public PgInlineCopyResult CopyFrom(string sql, Stream source, PgInlinePostgresTransaction transaction)
        => CopyFrom(sql, source, progress: null, transaction);

    /// <summary>
    /// Streams a PostgreSQL <c>COPY ... FROM STDIN</c> payload through the PgInline engine inside the
    /// active synchronous native transaction with progress reporting.
    /// </summary>
    /// <param name="sql">The COPY FROM STDIN statement text.</param>
    /// <param name="source">The stream providing the COPY payload.</param>
    /// <param name="progress">Optional progress callback receiving the transferred byte count.</param>
    /// <param name="transaction">The active synchronous native transaction.</param>
    /// <returns>The transfer outcome.</returns>
    public PgInlineCopyResult CopyFrom(string sql, Stream source, IProgress<long>? progress, PgInlinePostgresTransaction transaction)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(source);
        RequireActiveTransaction(transaction, async: false, "COPY", "use CopyFromAsync instead", "use CopyFrom instead");
        PgInlineSqlTranslator.EnsureNoDirectDollarPlaceholders(sql);
        return new PgInlineCopyResult(transaction.Inner.CopyFrom(sql, source, new global::PgInline.PgCommandOptions(), progress));
    }

    /// <summary>Asynchronously streams a PostgreSQL <c>COPY ... FROM STDIN</c> payload through PgInline inside the active asynchronous native transaction.</summary>
    /// <param name="sql">The COPY FROM STDIN statement text.</param>
    /// <param name="source">The stream providing the COPY payload.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <param name="cancellationToken">Cancels the transfer.</param>
    /// <returns>A task producing the transfer outcome.</returns>
    public Task<PgInlineCopyResult> CopyFromAsync(
        string sql, Stream source, PgInlinePostgresTransaction transaction, CancellationToken cancellationToken)
        => CopyFromAsync(sql, source, progress: null, transaction, cancellationToken);

    /// <summary>Asynchronously streams a PostgreSQL <c>COPY ... FROM STDIN</c> payload through PgInline inside the active asynchronous native transaction with progress reporting.</summary>
    /// <param name="sql">The COPY FROM STDIN statement text.</param>
    /// <param name="source">The stream providing the COPY payload.</param>
    /// <param name="progress">Optional progress callback receiving the transferred byte count.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <param name="cancellationToken">Cancels the transfer.</param>
    /// <returns>A task producing the transfer outcome.</returns>
    public async Task<PgInlineCopyResult> CopyFromAsync(
        string sql, Stream source, IProgress<long>? progress, PgInlinePostgresTransaction transaction, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(source);
        RequireActiveTransaction(transaction, async: true, "COPY", "use CopyFrom instead", "use CopyFromAsync instead");
        cancellationToken.ThrowIfCancellationRequested();
        PgInlineSqlTranslator.EnsureNoDirectDollarPlaceholders(sql);
        var result = await transaction.Inner
            .CopyFromAsync(sql, source, new global::PgInline.PgCommandOptions(cancellationToken, null), progress)
            .ConfigureAwait(false);
        return new PgInlineCopyResult(result);
    }

    /// <summary>
    /// Streams a PostgreSQL <c>COPY ... TO STDOUT</c> payload into <paramref name="destination"/>
    /// through the PgInline engine inside the active synchronous native transaction.
    /// </summary>
    /// <param name="sql">The COPY TO STDOUT statement text.</param>
    /// <param name="destination">The caller-owned destination stream.</param>
    /// <param name="transaction">The active synchronous native transaction.</param>
    /// <returns>The transfer outcome.</returns>
    public PgInlineCopyResult CopyTo(string sql, Stream destination, PgInlinePostgresTransaction transaction)
        => CopyTo(sql, destination, progress: null, transaction);

    /// <summary>
    /// Streams a PostgreSQL <c>COPY ... TO STDOUT</c> payload into <paramref name="destination"/>
    /// through PgInline inside the active synchronous native transaction with progress reporting.
    /// </summary>
    /// <param name="sql">The COPY TO STDOUT statement text.</param>
    /// <param name="destination">The caller-owned destination stream.</param>
    /// <param name="progress">Optional progress callback receiving the transferred byte count.</param>
    /// <param name="transaction">The active synchronous native transaction.</param>
    /// <returns>The transfer outcome.</returns>
    public PgInlineCopyResult CopyTo(string sql, Stream destination, IProgress<long>? progress, PgInlinePostgresTransaction transaction)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(destination);
        RequireActiveTransaction(transaction, async: false, "COPY", "use CopyToAsync instead", "use CopyTo instead");
        PgInlineSqlTranslator.EnsureNoDirectDollarPlaceholders(sql);
        return new PgInlineCopyResult(transaction.Inner.CopyTo(sql, destination, new global::PgInline.PgCommandOptions(), progress));
    }

    /// <summary>Asynchronously streams a PostgreSQL <c>COPY ... TO STDOUT</c> payload into <paramref name="destination"/> through PgInline inside the active asynchronous native transaction.</summary>
    /// <param name="sql">The COPY TO STDOUT statement text.</param>
    /// <param name="destination">The caller-owned destination stream.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <param name="cancellationToken">Cancels the transfer.</param>
    /// <returns>A task producing the transfer outcome.</returns>
    public Task<PgInlineCopyResult> CopyToAsync(
        string sql, Stream destination, PgInlinePostgresTransaction transaction, CancellationToken cancellationToken)
        => CopyToAsync(sql, destination, progress: null, transaction, cancellationToken);

    /// <summary>Asynchronously streams a PostgreSQL <c>COPY ... TO STDOUT</c> payload into <paramref name="destination"/> through PgInline inside the active asynchronous native transaction with progress reporting.</summary>
    /// <param name="sql">The COPY TO STDOUT statement text.</param>
    /// <param name="destination">The caller-owned destination stream.</param>
    /// <param name="progress">Optional progress callback receiving the transferred byte count.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <param name="cancellationToken">Cancels the transfer.</param>
    /// <returns>A task producing the transfer outcome.</returns>
    public async Task<PgInlineCopyResult> CopyToAsync(
        string sql, Stream destination, IProgress<long>? progress, PgInlinePostgresTransaction transaction, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(destination);
        RequireActiveTransaction(transaction, async: true, "COPY", "use CopyTo instead", "use CopyToAsync instead");
        cancellationToken.ThrowIfCancellationRequested();
        PgInlineSqlTranslator.EnsureNoDirectDollarPlaceholders(sql);
        var result = await transaction.Inner
            .CopyToAsync(sql, destination, new global::PgInline.PgCommandOptions(cancellationToken, null), progress)
            .ConfigureAwait(false);
        return new PgInlineCopyResult(result);
    }

    /// <summary>Streams a parameterized Nextorm query row by row without buffering the whole result set.</summary>
    /// <typeparam name="TResult">The materialised row type.</typeparam>
    /// <param name="context">A PostgreSQL context supplying the dialect and planning.</param>
    /// <param name="query">The prepared-on-call fluent query command.</param>
    /// <returns>A forward-only streaming reader over the matched rows.</returns>
    public PgInlinePostgresReader<TResult> Stream<TResult>(IDataSession context, QueryCommand<TResult> query)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(query);
        ThrowIfNativeTransactionActive("streaming query");
        if (query.HasTemporarySource())
            throw new NotSupportedException(
                "The PgInline streaming query path cannot execute the deferred temporary-source batch (drop/create/read) as a forward-only reader; materialise the query with ToList or ToListAsync and stream the buffered rows.");

        var (dialect, neutral) = PlanQueryForExecutor(context, query, CancellationToken.None);
        var (names, pgParameters) = ConvertParameters(neutral.Parameters);
        var sql = PgInlineSqlTranslator.Translate(neutral.Sql, names);
        var mapper = BuildMapper<TResult>(neutral.SelectList, neutral.OneColumn, dialect, streaming: true);
        var field = FindSequentialField(neutral);
        var traceId = StartFieldTrace(field);
        var reader = _engine.OpenReader(sql, new global::PgInline.PgCommandOptions(), pgParameters);
        return CreateStreamingReader(reader, mapper, field, traceId);
    }

    /// <summary>Asynchronously opens a row-by-row streaming reader for a parameterized Nextorm query.</summary>
    /// <typeparam name="TResult">The materialised row type.</typeparam>
    /// <param name="context">A PostgreSQL context supplying the dialect and planning.</param>
    /// <param name="query">The prepared-on-call fluent query command.</param>
    /// <param name="cancellationToken">Cancels opening the reader.</param>
    /// <returns>A task producing the forward-only streaming reader.</returns>
    public async Task<PgInlinePostgresReader<TResult>> StreamAsync<TResult>(
        IDataSession context, QueryCommand<TResult> query, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(query);
        ThrowIfNativeTransactionActive("streaming query");
        cancellationToken.ThrowIfCancellationRequested();
        if (query.HasTemporarySource())
            throw new NotSupportedException(
                "The PgInline streaming query path cannot execute the deferred temporary-source batch (drop/create/read) as a forward-only reader; materialise the query with ToList or ToListAsync and stream the buffered rows.");

        var (dialect, neutral) = PlanQueryForExecutor(context, query, cancellationToken);
        var (names, pgParameters) = ConvertParameters(neutral.Parameters);
        var sql = PgInlineSqlTranslator.Translate(neutral.Sql, names);
        var mapper = BuildMapper<TResult>(neutral.SelectList, neutral.OneColumn, dialect, streaming: true);
        var field = FindSequentialField(neutral);
        var traceId = StartFieldTrace(field);
        var reader = await _engine
            .OpenReaderAsync(sql, new global::PgInline.PgCommandOptions(cancellationToken, null), pgParameters)
            .ConfigureAwait(false);
        return CreateStreamingReader(reader, mapper, field, traceId);
    }

    /// <summary>Asynchronously opens a row-by-row streaming reader without cancellation.</summary>
    /// <typeparam name="TResult">The materialised row type.</typeparam>
    /// <param name="context">A PostgreSQL context supplying the dialect and planning.</param>
    /// <param name="query">The prepared-on-call fluent query command.</param>
    /// <returns>A task producing the forward-only streaming reader.</returns>
    public Task<PgInlinePostgresReader<TResult>> StreamAsync<TResult>(IDataSession context, QueryCommand<TResult> query)
        => StreamAsync(context, query, CancellationToken.None);

    /// <summary>Streams a parameterized Nextorm query row by row inside the active synchronous native transaction.</summary>
    /// <typeparam name="TResult">The materialised row type.</typeparam>
    /// <param name="context">A PostgreSQL context supplying the dialect and planning.</param>
    /// <param name="query">The prepared-on-call fluent query command.</param>
    /// <param name="transaction">The active synchronous native transaction.</param>
    /// <returns>A forward-only streaming reader over the matched rows.</returns>
    public PgInlinePostgresReader<TResult> Stream<TResult>(
        IDataSession context, QueryCommand<TResult> query, PgInlinePostgresTransaction transaction)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(query);
        RequireActiveTransaction(transaction, async: false, "streaming query", "use StreamAsync instead", "use Stream instead");

        var (dialect, neutral) = PlanQueryForExecutor(context, query, CancellationToken.None);
        var (names, pgParameters) = ConvertParameters(neutral.Parameters);
        var sql = PgInlineSqlTranslator.Translate(neutral.Sql, names);
        var mapper = BuildMapper<TResult>(neutral.SelectList, neutral.OneColumn, dialect, streaming: true);
        var field = FindSequentialField(neutral);
        var traceId = StartFieldTrace(field);
        var reader = transaction.Inner.OpenReader(sql, new global::PgInline.PgCommandOptions(), pgParameters);
        return CreateStreamingReader(reader, mapper, field, traceId);
    }

    /// <summary>Asynchronously opens a row-by-row streaming reader inside the active asynchronous native transaction.</summary>
    /// <typeparam name="TResult">The materialised row type.</typeparam>
    /// <param name="context">A PostgreSQL context supplying the dialect and planning.</param>
    /// <param name="query">The prepared-on-call fluent query command.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <param name="cancellationToken">Cancels opening the reader.</param>
    /// <returns>A task producing the forward-only streaming reader.</returns>
    public async Task<PgInlinePostgresReader<TResult>> StreamAsync<TResult>(
        IDataSession context, QueryCommand<TResult> query, PgInlinePostgresTransaction transaction, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(query);
        RequireActiveTransaction(transaction, async: true, "streaming query", "use Stream instead", "use StreamAsync instead");
        cancellationToken.ThrowIfCancellationRequested();

        var (dialect, neutral) = PlanQueryForExecutor(context, query, cancellationToken);
        var (names, pgParameters) = ConvertParameters(neutral.Parameters);
        var sql = PgInlineSqlTranslator.Translate(neutral.Sql, names);
        var mapper = BuildMapper<TResult>(neutral.SelectList, neutral.OneColumn, dialect, streaming: true);
        var field = FindSequentialField(neutral);
        var traceId = StartFieldTrace(field);
        var reader = await transaction.Inner
            .OpenReaderAsync(sql, new global::PgInline.PgCommandOptions(cancellationToken, null), pgParameters)
            .ConfigureAwait(false);
        return CreateStreamingReader(reader, mapper, field, traceId);
    }

    private static SelectExpression? FindSequentialField(NeutralPreparedQuery query)
    {
        foreach (var column in query.SelectList)
        {
            if (!column.IsLobStreaming)
                continue;
            if (column.Index != query.SelectList.Length - 1)
                throw new NotSupportedException("PgInline Stream and StreamAsync can stream one LOB, which must be the last projected column.");
            return column;
        }
        return null;
    }

    private static int StartFieldTrace(SelectExpression? column)
    {
        if (column is null)
            return 0;
        var id = PgInlineFieldEvents.NextId();
        if (id != 0)
            PgInlineFieldEvents.Log.Start(id);
        return id;
    }

    private static PgInlinePostgresReader<TResult> CreateStreamingReader<TResult>(
        global::PgInline.PgRowReader reader, Func<IPgInlineRow, TResult> mapper, SelectExpression? field, int traceId)
    {
        try
        {
            return new PgInlinePostgresReader<TResult>(reader, mapper, field, traceId);
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    /// <summary>Asynchronously opens a row-by-row streaming reader inside the active asynchronous native transaction without cancellation.</summary>
    /// <typeparam name="TResult">The materialised row type.</typeparam>
    /// <param name="context">A PostgreSQL context supplying the dialect and planning.</param>
    /// <param name="query">The prepared-on-call fluent query command.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <returns>A task producing the forward-only streaming reader.</returns>
    public Task<PgInlinePostgresReader<TResult>> StreamAsync<TResult>(
        IDataSession context, QueryCommand<TResult> query, PgInlinePostgresTransaction transaction)
        => StreamAsync(context, query, transaction, CancellationToken.None);

    private static (DataSession Context, PostgresDialect Dialect) ValidateMutationBuilderContext(IDataSession context, string operation)
    {
        if (context is not DataSession dataSessionDialect || dataSessionDialect.Dialect is not PostgresDialect dialect)
            throw new ArgumentException(
                $"The PgInline {operation} path requires a database context whose dialect is PostgreSQL; the builder's context renders a different dialect or is not a database context.",
                nameof(context));

        if (context is ITransactionManager transactionManager && transactionManager.CurrentTransaction is not null)
            throw new NotSupportedException(
                $"The PgInline {operation} path does not join an open ADO.NET transaction; commit or roll it back first. " +
                "The native-transaction overload does not accept an open ADO.NET transaction either.");

        if (dataSessionDialect.HasEntityAccessPolicy || DataSession.StaticEntityAccessPolicies is { Length: > 0 })
            throw new NotSupportedException(
                $"The PgInline {operation} path does not evaluate entity-access policies yet and refuses to bypass them silently.");

        return (dataSessionDialect, dialect);
    }

    private static SelectExpression[] BuildMergeReturningSelectList(
        LambdaExpression? projection, IReadOnlyList<IPropertyMetadata> columns, out bool oneColumn)
    {
        if (projection is null)
            throw new NotSupportedException(
                "The PgInline MERGE … RETURNING path requires a RETURNING projection captured by Returning(...); the merge returned no projection.");

        if (columns.Count == 0)
            throw new NotSupportedException(
                "The PgInline MERGE … RETURNING path requires a RETURNING projection; the merge returns no columns.");

        var body = TypeFacts.UnwrapConvert(projection.Body);
        PropertyInfo[] targets;
        switch (body)
        {
            case ParameterExpression:
                oneColumn = false;
                targets = new PropertyInfo[columns.Count];
                for (var i = 0; i < targets.Length; i++)
                    targets[i] = columns[i].PropertyInfo;
                break;

            case MemberExpression { Member: PropertyInfo single }:
                oneColumn = true;
                targets = [single];
                break;

            case NewExpression { Arguments.Count: > 0 } create:
                oneColumn = false;
                targets = new PropertyInfo[create.Arguments.Count];
                for (var i = 0; i < targets.Length; i++)
                {
                    if (create.Arguments[i] is not MemberExpression { Member: PropertyInfo member })
                        throw new NotSupportedException("A MERGE RETURNING projection may only reference mapped properties.");
                    targets[i] = member;
                }

                break;

            case MemberInitExpression { Bindings.Count: > 0 } init:
                oneColumn = false;
                targets = new PropertyInfo[init.Bindings.Count];
                for (var i = 0; i < targets.Length; i++)
                {
                    if (init.Bindings[i] is not MemberAssignment { Member: PropertyInfo member })
                        throw new NotSupportedException("A MERGE RETURNING projection may only reference mapped properties.");
                    targets[i] = member;
                }

                break;

            default:
                throw new NotSupportedException(
                    "A MERGE RETURNING projection must be the identity, a mapped property, an anonymous type or a member-init.");
        }

        if (targets.Length != columns.Count)
            throw new NotSupportedException(
                "The MERGE RETURNING projection shape does not match the mapped columns the command returns.");

        return ReturningProjection.BuildSelectList(columns, targets);
    }

    private (string Sql, global::PgInline.PgParameter[] Parameters, Func<IPgInlineRow, TResult> Mapper)
        PrepareMergeReturning<TEntity, TResult>(MergeReturningBuilder<TEntity, TResult> merge)
    {
        var (dataSessionDialect, dialect) = ValidateMutationBuilderContext(merge.DataSession, "MERGE … RETURNING");
        var command = merge.BuildMutationCommand();

        if (command.MappingVariant != MappingVariant.Default)
            throw new NotSupportedException(
                "The PgInline MERGE … RETURNING path does not route mapping variants yet; execute the merge under the default variant.");

        if (command.StandaloneOutputInto is not null)
            throw new NotSupportedException(
                "The PgInline MERGE … RETURNING path does not execute OUTPUT … INTO; return the rows to the caller instead.");

        if (command.ReturningColumns is not { Count: > 0 })
            throw new NotSupportedException(
                "The PgInline MERGE … RETURNING path requires a RETURNING projection; the merge returns no columns.");

        if (QueryFilterResolver.GetFilters(command.EntityType, command.FilterScope, dataSessionDialect).Count > 0)
            throw new NotSupportedException(
                "The PgInline MERGE … RETURNING path does not evaluate active query filters on the merge target and refuses to bypass them silently; disable the filters with IgnoreFilters() on the merge builder before using this path.");

        var selectList = BuildMergeReturningSelectList(merge.Projection, merge.ReturningColumns, out var oneColumn);
        var neutral = dataSessionDialect.PrepareNeutralMutation(command);
        var (names, pgParameters) = ConvertParameters(neutral.Parameters);
        var sql = PgInlineSqlTranslator.Translate(neutral.Sql, names);
        var mapper = BuildMapper<TResult>(selectList, oneColumn, dialect);
        return (sql, pgParameters, mapper);
    }

    private List<TResult> ExecuteMergeReturningCore<TEntity, TResult>(
        MergeReturningBuilder<TEntity, TResult> merge,
        PgInlinePostgresTransaction? nativeTransaction)
    {
        var (sql, pgParameters, mapper) = PrepareMergeReturning(merge);
        var result = nativeTransaction is null
            ? QueryPrepared(sql, pgParameters, storeInCache: true)
            : nativeTransaction.Inner.Query(sql, pgParameters);
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    private async Task<List<TResult>> ExecuteMergeReturningAsyncCore<TEntity, TResult>(
        MergeReturningBuilder<TEntity, TResult> merge,
        PgInlinePostgresTransaction transaction,
        CancellationToken cancellationToken)
    {
        var (sql, pgParameters, mapper) = PrepareMergeReturning(merge);
        var result = await transaction.Inner
            .QueryAsync(sql, new global::PgInline.PgCommandOptions(cancellationToken, null), pgParameters)
            .ConfigureAwait(false);
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    /// <summary>
    /// Executes a Nextorm <c>MERGE</c>/key-upsert builder (<c>WhenMatchedUpdate</c>/<c>WhenNotMatchedInsert</c>
    /// or the full <c>MERGE</c> branch form) on the owned PgInline engine and materialises the rows its
    /// <c>RETURNING</c> clause returns.
    /// </summary>
    /// <typeparam name="TEntity">The merged entity type.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="merge">The merge returning builder; its context supplies the dialect and planning and is never connected on this path.</param>
    /// <returns>The rows returned by the merge's <c>RETURNING</c> clause, materialised in result-set order.</returns>
    /// <exception cref="ArgumentException">The builder's context does not use a PostgreSQL dialect.</exception>
    /// <exception cref="NotSupportedException">The merge needs a facility outside this native path; the refusal happens before any data is changed.</exception>
    public List<TResult> ExecuteMergeReturning<TEntity, TResult>(MergeReturningBuilder<TEntity, TResult> merge)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(merge);
        ThrowIfNativeTransactionActive("MERGE … RETURNING");

        return ExecuteMergeReturningCore(merge, nativeTransaction: null);
    }

    /// <summary>
    /// Executes the same merge as <see cref="ExecuteMergeReturning{TEntity, TResult}(MergeReturningBuilder{TEntity, TResult})"/>
    /// inside the active synchronous native transaction; committing persists the merged rows and rolling back undoes them.
    /// </summary>
    /// <typeparam name="TEntity">The merged entity type.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="merge">The merge returning builder.</param>
    /// <param name="transaction">The active synchronous native transaction.</param>
    /// <returns>The rows returned by the merge's <c>RETURNING</c> clause, materialised in result-set order.</returns>
    public List<TResult> ExecuteMergeReturning<TEntity, TResult>(
        MergeReturningBuilder<TEntity, TResult> merge,
        PgInlinePostgresTransaction transaction)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(merge);
        ArgumentNullException.ThrowIfNull(transaction);

        if (!ReferenceEquals(transaction.Owner, this))
            throw new ArgumentException(
                "The supplied native transaction belongs to a different PgInlinePostgresExecutor; begin the " +
                "transaction on the executor that runs the merge.", nameof(transaction));

        if (transaction.IsCompleted)
            throw new InvalidOperationException(
                "The supplied native transaction is already completed (committed, rolled back or disposed); " +
                "begin a new transaction for further work.");

        if (!ReferenceEquals(_activeNativeTransaction, transaction))
            throw new InvalidOperationException(
                "The supplied native transaction is not this executor's active transaction; only the " +
                "transaction returned by BeginNativeTransaction() on this executor runs the merge.");

        transaction.ThrowIfBegunAsync("execute the merge", "use ExecuteMergeReturningAsync instead");

        return ExecuteMergeReturningCore(merge, transaction);
    }

    /// <summary>Asynchronously executes the merge inside the active asynchronous native transaction.</summary>
    /// <typeparam name="TEntity">The merged entity type.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="merge">The merge returning builder.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <returns>A task producing the returned rows.</returns>
    public Task<List<TResult>> ExecuteMergeReturningAsync<TEntity, TResult>(
        MergeReturningBuilder<TEntity, TResult> merge,
        PgInlinePostgresTransaction transaction)
        => ExecuteMergeReturningAsync(merge, transaction, CancellationToken.None);

    /// <summary>Asynchronously executes the merge inside the active asynchronous native transaction with cancellation support.</summary>
    /// <typeparam name="TEntity">The merged entity type.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="merge">The merge returning builder.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <param name="cancellationToken">Cancels preparation and execution.</param>
    /// <returns>A task producing the returned rows.</returns>
    public async Task<List<TResult>> ExecuteMergeReturningAsync<TEntity, TResult>(
        MergeReturningBuilder<TEntity, TResult> merge,
        PgInlinePostgresTransaction transaction,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(merge);
        ArgumentNullException.ThrowIfNull(transaction);

        if (!ReferenceEquals(transaction.Owner, this))
            throw new ArgumentException(
                "The supplied native transaction belongs to a different PgInlinePostgresExecutor; begin the " +
                "transaction on the executor that runs the merge.", nameof(transaction));

        if (transaction.IsCompleted)
            throw new InvalidOperationException(
                "The supplied native transaction is already completed (committed, rolled back or disposed); " +
                "begin a new transaction for further work.");

        if (!ReferenceEquals(_activeNativeTransaction, transaction))
            throw new InvalidOperationException(
                "The supplied native transaction is not this executor's active transaction; only the " +
                "transaction returned by BeginNativeTransactionAsync() on this executor runs the merge.");

        transaction.ThrowIfBegunSynchronously("execute the merge", "use ExecuteMergeReturning synchronously instead");
        cancellationToken.ThrowIfCancellationRequested();

        return await ExecuteMergeReturningAsyncCore(merge, transaction, cancellationToken).ConfigureAwait(false);
    }

    private (string Sql, global::PgInline.PgParameter[] Parameters, Func<IPgInlineRow, TResult> Mapper)
        PrepareUpdateJoinReturning<TProjection, TResult>(UpdateJoinReturningBuilder<TProjection, TResult> update)
    {
        var (dataSessionDialect, dialect) = ValidateMutationBuilderContext(update.DataSession, "multi-table UPDATE … RETURNING");
        var command = update.BuildMutationCommand();

        if (command.MappingVariant != MappingVariant.Default)
            throw new NotSupportedException(
                "The PgInline multi-table UPDATE … RETURNING path does not route mapping variants yet; execute the update under the default variant.");

        if (command.ReturningColumns is not { Count: > 0 })
            throw new NotSupportedException(
                "The PgInline multi-table UPDATE … RETURNING path requires a RETURNING projection; the update returns no columns.");

        var (columns, selectList, oneColumn) = JoinedReturningProjection.Parse(update.Projection);
        if (columns.Count == 0 || columns.Count != command.ReturningColumns.Count)
            throw new NotSupportedException(
                "The PgInline multi-table UPDATE … RETURNING path received a RETURNING projection that does not match the command columns.");

        var neutral = dataSessionDialect.PrepareNeutralMutation(command);
        var (names, pgParameters) = ConvertParameters(neutral.Parameters);
        var sql = PgInlineSqlTranslator.Translate(neutral.Sql, names);
        var mapper = BuildMapper<TResult>(selectList, oneColumn, dialect);
        return (sql, pgParameters, mapper);
    }

    private (string Sql, global::PgInline.PgParameter[] Parameters, Func<IPgInlineRow, TResult> Mapper)
        PrepareDeleteJoinReturning<TProjection, TResult>(DeleteJoinReturningBuilder<TProjection, TResult> delete)
    {
        var (dataSessionDialect, dialect) = ValidateMutationBuilderContext(delete.DataSession, "multi-table DELETE … RETURNING");
        var command = delete.BuildMutationCommand();

        if (command.MappingVariant != MappingVariant.Default)
            throw new NotSupportedException(
                "The PgInline multi-table DELETE … RETURNING path does not route mapping variants yet; execute the delete under the default variant.");

        if (command.ReturningColumns is not { Count: > 0 })
            throw new NotSupportedException(
                "The PgInline multi-table DELETE … RETURNING path requires a RETURNING projection; the delete returns no columns.");

        var (columns, selectList, oneColumn) = JoinedReturningProjection.Parse(delete.Projection);
        if (columns.Count == 0 || columns.Count != command.ReturningColumns.Count)
            throw new NotSupportedException(
                "The PgInline multi-table DELETE … RETURNING path received a RETURNING projection that does not match the command columns.");

        var neutral = dataSessionDialect.PrepareNeutralMutation(command);
        var (names, pgParameters) = ConvertParameters(neutral.Parameters);
        var sql = PgInlineSqlTranslator.Translate(neutral.Sql, names);
        var mapper = BuildMapper<TResult>(selectList, oneColumn, dialect);
        return (sql, pgParameters, mapper);
    }

    private List<TResult> ExecuteUpdateJoinReturningCore<TProjection, TResult>(
        UpdateJoinReturningBuilder<TProjection, TResult> update,
        PgInlinePostgresTransaction? nativeTransaction)
    {
        var (sql, pgParameters, mapper) = PrepareUpdateJoinReturning(update);
        var result = nativeTransaction is null
            ? QueryPrepared(sql, pgParameters, storeInCache: true)
            : nativeTransaction.Inner.Query(sql, pgParameters);
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    private async Task<List<TResult>> ExecuteUpdateJoinReturningAsyncCore<TProjection, TResult>(
        UpdateJoinReturningBuilder<TProjection, TResult> update,
        PgInlinePostgresTransaction transaction,
        CancellationToken cancellationToken)
    {
        var (sql, pgParameters, mapper) = PrepareUpdateJoinReturning(update);
        var result = await transaction.Inner
            .QueryAsync(sql, new global::PgInline.PgCommandOptions(cancellationToken, null), pgParameters)
            .ConfigureAwait(false);
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    private List<TResult> ExecuteDeleteJoinReturningCore<TProjection, TResult>(
        DeleteJoinReturningBuilder<TProjection, TResult> delete,
        PgInlinePostgresTransaction? nativeTransaction)
    {
        var (sql, pgParameters, mapper) = PrepareDeleteJoinReturning(delete);
        var result = nativeTransaction is null
            ? QueryPrepared(sql, pgParameters, storeInCache: true)
            : nativeTransaction.Inner.Query(sql, pgParameters);
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    private async Task<List<TResult>> ExecuteDeleteJoinReturningAsyncCore<TProjection, TResult>(
        DeleteJoinReturningBuilder<TProjection, TResult> delete,
        PgInlinePostgresTransaction transaction,
        CancellationToken cancellationToken)
    {
        var (sql, pgParameters, mapper) = PrepareDeleteJoinReturning(delete);
        var result = await transaction.Inner
            .QueryAsync(sql, new global::PgInline.PgCommandOptions(cancellationToken, null), pgParameters)
            .ConfigureAwait(false);
        var rows = new List<TResult>(result.Rows.Count);
        for (var rowIndex = 0; rowIndex < result.Rows.Count; rowIndex++)
            rows.Add(mapper(new PgInlineBufferedRow(result, rowIndex)));

        return rows;
    }

    /// <summary>
    /// Executes a PostgreSQL multi-table <c>UPDATE … FROM … RETURNING</c> built through Nextorm's
    /// joined update builder on the owned PgInline engine and materialises its returned rows.
    /// </summary>
    /// <typeparam name="TProjection">The positional join projection.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="update">The returning joined-update builder.</param>
    /// <returns>The rows returned by the update's <c>RETURNING</c> clause, materialised in result-set order.</returns>
    /// <exception cref="ArgumentException">The builder's context does not use a PostgreSQL dialect.</exception>
    /// <exception cref="NotSupportedException">The update needs a facility outside this native path; the refusal happens before any data is changed.</exception>
    public List<TResult> ExecuteUpdateJoinReturning<TProjection, TResult>(UpdateJoinReturningBuilder<TProjection, TResult> update)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(update);
        ThrowIfNativeTransactionActive("multi-table UPDATE … RETURNING");

        return ExecuteUpdateJoinReturningCore(update, nativeTransaction: null);
    }

    /// <summary>
    /// Executes the same multi-table <c>UPDATE … RETURNING</c> inside the active synchronous native transaction.
    /// </summary>
    /// <typeparam name="TProjection">The positional join projection.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="update">The returning joined-update builder.</param>
    /// <param name="transaction">The active synchronous native transaction.</param>
    /// <returns>The rows returned by the update's <c>RETURNING</c> clause, materialised in result-set order.</returns>
    public List<TResult> ExecuteUpdateJoinReturning<TProjection, TResult>(
        UpdateJoinReturningBuilder<TProjection, TResult> update,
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

        transaction.ThrowIfBegunAsync("execute the update", "use ExecuteUpdateJoinReturningAsync instead");

        return ExecuteUpdateJoinReturningCore(update, transaction);
    }

    /// <summary>Asynchronously executes the multi-table <c>UPDATE … RETURNING</c> inside the active asynchronous native transaction.</summary>
    /// <typeparam name="TProjection">The positional join projection.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="update">The returning joined-update builder.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <returns>A task producing the returned rows.</returns>
    public Task<List<TResult>> ExecuteUpdateJoinReturningAsync<TProjection, TResult>(
        UpdateJoinReturningBuilder<TProjection, TResult> update,
        PgInlinePostgresTransaction transaction)
        => ExecuteUpdateJoinReturningAsync(update, transaction, CancellationToken.None);

    /// <summary>Asynchronously executes the multi-table <c>UPDATE … RETURNING</c> inside the active asynchronous native transaction with cancellation support.</summary>
    /// <typeparam name="TProjection">The positional join projection.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="update">The returning joined-update builder.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <param name="cancellationToken">Cancels preparation and execution.</param>
    /// <returns>A task producing the returned rows.</returns>
    public async Task<List<TResult>> ExecuteUpdateJoinReturningAsync<TProjection, TResult>(
        UpdateJoinReturningBuilder<TProjection, TResult> update,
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

        transaction.ThrowIfBegunSynchronously("execute the update", "use ExecuteUpdateJoinReturning synchronously instead");
        cancellationToken.ThrowIfCancellationRequested();

        return await ExecuteUpdateJoinReturningAsyncCore(update, transaction, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes a PostgreSQL multi-table <c>DELETE … USING … RETURNING</c> built through Nextorm's
    /// joined delete builder on the owned PgInline engine and materialises its returned rows.
    /// </summary>
    /// <typeparam name="TProjection">The positional join projection.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="delete">The returning joined-delete builder.</param>
    /// <returns>The rows returned by the delete's <c>RETURNING</c> clause, materialised in result-set order.</returns>
    /// <exception cref="ArgumentException">The builder's context does not use a PostgreSQL dialect.</exception>
    /// <exception cref="NotSupportedException">The delete needs a facility outside this native path; the refusal happens before any data is changed.</exception>
    public List<TResult> ExecuteDeleteJoinReturning<TProjection, TResult>(DeleteJoinReturningBuilder<TProjection, TResult> delete)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(delete);
        ThrowIfNativeTransactionActive("multi-table DELETE … RETURNING");

        return ExecuteDeleteJoinReturningCore(delete, nativeTransaction: null);
    }

    /// <summary>
    /// Executes the same multi-table <c>DELETE … RETURNING</c> inside the active synchronous native transaction.
    /// </summary>
    /// <typeparam name="TProjection">The positional join projection.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="delete">The returning joined-delete builder.</param>
    /// <param name="transaction">The active synchronous native transaction.</param>
    /// <returns>The rows returned by the delete's <c>RETURNING</c> clause, materialised in result-set order.</returns>
    public List<TResult> ExecuteDeleteJoinReturning<TProjection, TResult>(
        DeleteJoinReturningBuilder<TProjection, TResult> delete,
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

        transaction.ThrowIfBegunAsync("execute the delete", "use ExecuteDeleteJoinReturningAsync instead");

        return ExecuteDeleteJoinReturningCore(delete, transaction);
    }

    /// <summary>Asynchronously executes the multi-table <c>DELETE … RETURNING</c> inside the active asynchronous native transaction.</summary>
    /// <typeparam name="TProjection">The positional join projection.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="delete">The returning joined-delete builder.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <returns>A task producing the returned rows.</returns>
    public Task<List<TResult>> ExecuteDeleteJoinReturningAsync<TProjection, TResult>(
        DeleteJoinReturningBuilder<TProjection, TResult> delete,
        PgInlinePostgresTransaction transaction)
        => ExecuteDeleteJoinReturningAsync(delete, transaction, CancellationToken.None);

    /// <summary>Asynchronously executes the multi-table <c>DELETE … RETURNING</c> inside the active asynchronous native transaction with cancellation support.</summary>
    /// <typeparam name="TProjection">The positional join projection.</typeparam>
    /// <typeparam name="TResult">The materialised returned-row type.</typeparam>
    /// <param name="delete">The returning joined-delete builder.</param>
    /// <param name="transaction">The active asynchronous native transaction.</param>
    /// <param name="cancellationToken">Cancels preparation and execution.</param>
    /// <returns>A task producing the returned rows.</returns>
    public async Task<List<TResult>> ExecuteDeleteJoinReturningAsync<TProjection, TResult>(
        DeleteJoinReturningBuilder<TProjection, TResult> delete,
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

        transaction.ThrowIfBegunSynchronously("execute the delete", "use ExecuteDeleteJoinReturning synchronously instead");
        cancellationToken.ThrowIfCancellationRequested();

        return await ExecuteDeleteJoinReturningAsyncCore(delete, transaction, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Starts a fluent provider-native batch that collects Nextorm mutations and one result-bearing
    /// query and runs them through the PgInline engine.
    /// </summary>
    /// <returns>A fluent batch builder in <see cref="PgInlineBatchMode.Atomic"/> mode.</returns>
    public PgInlineBatchBuilder Batch() => Batch(PgInlineBatchMode.Atomic);

    /// <summary>
    /// Starts a fluent provider-native batch with the specified execution mode.
    /// </summary>
    /// <param name="mode">Atomic (one transaction; a failure rolls back earlier statements) or Sequential (a failure stops and keeps earlier statements).</param>
    /// <returns>A fluent batch builder in the requested mode.</returns>
    public PgInlineBatchBuilder Batch(PgInlineBatchMode mode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return new PgInlineBatchBuilder(this, mode);
    }

    internal (string Sql, global::PgInline.PgParameter[] Parameters) PrepareFluentBatchRaw(
        string sql, IReadOnlyList<ProcedureParameter> parameters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(parameters);
        return PrepareNativeCommand(sql, parameters, procedure: false);
    }

    internal (string Sql, global::PgInline.PgParameter[] Parameters) PrepareFluentBatchMutation(
        IDataSession context, MutationCommand command, string operation)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(command);
        var (dataSessionDialect, _) = ValidateMutationBuilderContext(context, operation);
        var neutral = dataSessionDialect.PrepareNeutralMutation(command);
        var (names, pgParameters) = ConvertParameters(neutral.Parameters);
        return (PgInlineSqlTranslator.Translate(neutral.Sql, names), pgParameters);
    }

    internal (string Sql, global::PgInline.PgParameter[] Parameters, Func<IPgInlineRow, TResult> Mapper)
        PrepareFluentBatchQuery<TResult>(IDataSession context, QueryCommand<TResult> query)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(query);
        if (query.HasTemporarySource())
            throw new NotSupportedException(
                "A fluent PgInline batch does not expand deferred temporary-source batches; read the temporary source with ToList or ToListAsync, or add the explicit statements to the batch.");
        var (dialect, neutral) = PlanQueryForExecutor(context, query, CancellationToken.None);
        var (names, pgParameters) = ConvertParameters(neutral.Parameters);
        var sql = PgInlineSqlTranslator.Translate(neutral.Sql, names);
        var mapper = BuildMapper<TResult>(neutral.SelectList, neutral.OneColumn, dialect);
        return (sql, pgParameters, mapper);
    }

    internal global::PgInline.PgBatchResult ExecuteFluentBatch(
        IReadOnlyList<global::PgInline.PgBatchCommand> commands, PgInlineBatchMode mode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfNativeTransactionActive("batch");
        try
        {
            return _engine.ExecuteBatch(commands, ToPgBatchMode(mode), new global::PgInline.PgCommandOptions());
        }
        catch (global::PgInline.PgBatchException ex)
        {
            throw new PgInlineBatchException(ex);
        }
    }

    internal async Task<global::PgInline.PgBatchResult> ExecuteFluentBatchAsync(
        IReadOnlyList<global::PgInline.PgBatchCommand> commands, PgInlineBatchMode mode, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfNativeTransactionActive("batch");
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await _engine
                .ExecuteBatchAsync(commands, ToPgBatchMode(mode), new global::PgInline.PgCommandOptions(cancellationToken, null))
                .ConfigureAwait(false);
        }
        catch (global::PgInline.PgBatchException ex)
        {
            throw new PgInlineBatchException(ex);
        }
    }
}
