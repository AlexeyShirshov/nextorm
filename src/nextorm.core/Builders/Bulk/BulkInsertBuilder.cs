using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// Builder for a bulk insert over a mapped entity, started with
/// <c>CreateBulkInsertBuilder&lt;TEntity&gt;</c> (passing a <see cref="BulkInsertOptions"/> or a
/// <see cref="BulkInsertOptionsBuilder"/> callback). Supply the rows with
/// <see cref="Values(IEnumerable{TEntity})"/> and finish with a terminal. It writes
/// through the provider's native bulk API where one exists, and through a chunked parameterised
/// <c>INSERT ... VALUES</c> otherwise; the write shape is configured through <see cref="BulkInsertOptions"/>.
/// <para>
/// There is deliberately no change tracking: each terminal submits one explicit bulk operation, as with
/// linq2db <c>BulkCopy</c>. The builder retains its source; calling a terminal again runs another operation
/// from that source. Unlike <see cref="InsertBuilder{TEntity}"/>, the native path does not return generated keys — request
/// <see cref="ReturningKey{TKey}"/> or <see cref="Returning{TResult}"/> for that (it forces the
/// portable, <c>RETURNING</c>/<c>OUTPUT</c>-capable path).
/// </para>
/// </summary>
/// <typeparam name="TEntity">The mapped entity type written.</typeparam>
public sealed class BulkInsertBuilder<TEntity>
{
    private readonly IDataContext _dataContext;
    private readonly IEntityMetadata _metadata;
    private readonly BulkInsertOptions _options;
    private readonly bool _keepIdentity;
    private readonly PropertyInfo? _dynamicStoreProperty;

    private QueryFilterScope _filterScope = QueryFilterScope.None;
    private IEnumerable<TEntity>? _syncSource;
    private IAsyncEnumerable<TEntity>? _asyncSource;

    internal BulkInsertBuilder(IDataContext dataContext, IEntityMetadata metadata, BulkInsertOptions options)
    {
        options.Validate();
        if (options.MappingVariant == MappingVariant.Default
            && dataContext is DataContext { EntityVariantResolver: IShardRouter router }
            && router.IsSharded(typeof(TEntity)))
        {
            throw new InvalidOperationException(
                $"Entity '{typeof(TEntity)}' is sharded. Pass a bucket mapping variant in BulkInsertOptions.");
        }

        _dataContext = dataContext;
        _metadata = metadata;
        _options = options;
        _keepIdentity = options.KeepIdentity && HasIdentityColumn(metadata);
        _dynamicStoreProperty = metadata.DynamicColumnsStore?.PropertyInfo;
    }

    /// <summary>The context the bulk insert executes on; used by <see cref="BulkInsertReturningBuilder{TEntity, TResult}"/>.</summary>
    internal IDataContext DataContext => _dataContext;

    /// <summary>
    /// Disables <b>all</b> global query filters declared for the target entity type, so the bulk write
    /// is not validated against them. Repeatable: a later call accumulates with the earlier scope.
    /// </summary>
    /// <returns>This builder, for chaining.</returns>
    public BulkInsertBuilder<TEntity> IgnoreFilters()
    {
        _filterScope = _filterScope.Union(QueryFilterScope.AllFilters);
        return this;
    }

    /// <summary>
    /// Disables every global query filter declared for the given entity types, so the bulk write is not
    /// validated against them. An empty or <see langword="null"/> <paramref name="entityTypes"/>
    /// disables nothing. Repeatable: a later call accumulates (union) with the earlier scope.
    /// </summary>
    /// <param name="entityTypes">The entity types whose filters are disabled.</param>
    /// <returns>This builder, for chaining.</returns>
    public BulkInsertBuilder<TEntity> IgnoreFilters(params Type[] entityTypes)
    {
        var scope = QueryFilterScope.FromTypes(entityTypes);
        if (!scope.IsEmpty)
            _filterScope = _filterScope.Union(scope);

        return this;
    }

    /// <summary>
    /// Disables the named global query filters identified by <paramref name="filterKeys"/> on the target
    /// entity type, so the bulk write is not validated against them. An empty or <see langword="null"/>
    /// <paramref name="filterKeys"/> disables nothing. Repeatable: a later call accumulates (union) with
    /// the earlier scope.
    /// </summary>
    /// <param name="filterKeys">The filter keys to disable.</param>
    /// <returns>This builder, for chaining.</returns>
    public BulkInsertBuilder<TEntity> IgnoreFilters(IEnumerable<string> filterKeys)
    {
        var scope = QueryFilterScope.FromKeys(filterKeys);
        if (!scope.IsEmpty)
            _filterScope = _filterScope.Union(scope);

        return this;
    }

    /// <summary>
    /// Disables the named global query filters identified by <paramref name="filterKeys"/> only on the
    /// given <paramref name="entityTypes"/> (the intersection of keys and types); an empty
    /// <paramref name="entityTypes"/> means any entity type. The key list is the gate: an empty or
    /// <see langword="null"/> <paramref name="filterKeys"/> disables nothing even when entity types are
    /// supplied. Repeatable: a later call accumulates (union) with the earlier scope.
    /// </summary>
    /// <param name="filterKeys">The filter keys to disable.</param>
    /// <param name="entityTypes">The entity types the disable is scoped to; empty means any entity type.</param>
    /// <returns>This builder, for chaining.</returns>
    public BulkInsertBuilder<TEntity> IgnoreFilters(IEnumerable<string> filterKeys, params Type[] entityTypes)
    {
        var scope = QueryFilterScope.FromKeysAndTypes(filterKeys, entityTypes);
        if (!scope.IsEmpty)
            _filterScope = _filterScope.Union(scope);

        return this;
    }

    /// <summary>
    /// Validates the rows about to be written against the target entity type's active global query
    /// filters (minus the <c>IgnoreFilters</c> scope). A violation raises
    /// <see cref="QueryFilterException"/> before that row is handed to the provider; because a bulk
    /// write streams in batches, rows already written are not rolled back (the write is not atomic).
    /// </summary>
    /// <param name="rows">The rows about to be written.</param>
    /// <exception cref="QueryFilterException">A written row violates an active filter.</exception>
    internal void ValidateRows(IReadOnlyList<TEntity> rows) => ValidateRows(rows, null);

    internal void ValidateRows(IReadOnlyList<TEntity> rows, IDataContext? validationContext)
    {
        if (rows.Count == 0)
            return;

        var dataContext = validationContext ?? _dataContext;
        var fill = QueryFilterValidator.CreateEntityFiller<TEntity>(_metadata.Properties, _filterScope, dataContext, _keepIdentity);
        if (fill is null)
        {
            QueryFilterValidator.ValidateEntities(rows, _filterScope, dataContext, "BULK INSERT");
            return;
        }

        var check = QueryFilterValidator.CreateEntityCheck<TEntity>(_filterScope, dataContext, "BULK INSERT");
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            fill(row);
            check?.Invoke(row);
        }
    }

    /// <summary>The mapped entity metadata; used by the returning builder.</summary>
    internal IEntityMetadata Metadata => _metadata;

    /// <summary>The synchronous source, or <see langword="null"/> when only an async source was supplied.</summary>
    internal IEnumerable<TEntity>? SyncSource => _syncSource;

    /// <summary>The asynchronous source, or <see langword="null"/> when only a sync source was supplied.</summary>
    internal IAsyncEnumerable<TEntity>? AsyncSource => _asyncSource;

    /// <summary>
    /// Sets the entities to write from a synchronous sequence. Each terminal iterates the sequence once;
    /// an empty sequence writes nothing and returns 0.
    /// </summary>
    /// <param name="entities">The entities to write.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entities"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A value source was already assigned.</exception>
    public BulkInsertBuilder<TEntity> Values(IEnumerable<TEntity> entities)
    {
        ArgumentNullException.ThrowIfNull(entities);
        EnsureSourceUnset();

        _syncSource = entities;
        return this;
    }

    /// <summary>
    /// Sets the entities to write from an asynchronous sequence. Each terminal streams the sequence once.
    /// </summary>
    /// <param name="entities">The entities to write.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entities"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A value source was already assigned.</exception>
    public BulkInsertBuilder<TEntity> Values(IAsyncEnumerable<TEntity> entities)
    {
        ArgumentNullException.ThrowIfNull(entities);
        EnsureSourceUnset();

        _asyncSource = entities;
        return this;
    }

    /// <summary>Writes every row and returns the number written.</summary>
    /// <returns>The number of rows written (0 for an empty source).</returns>
    /// <exception cref="InvalidOperationException">No <c>Values</c> source was supplied, or the source is async.</exception>
    /// <exception cref="NotSupportedException">The context is read-only, or the provider cannot express a requested form.</exception>
    public int BulkInsert()
    {
        EnsureSyncSource();
        ValidateTarget();

        // One monotonic budget from execution entry (A06): the whole-set validation of a synchronous source
        // runs inside it, so a slow source cannot buy the write a fresh budget.
        using var budget = BulkInsertDeadline.Start(_options.Timeout, CancellationToken.None);
        var rows = ValidateAndMaterializeSync();
        var command = BuildCommand(ProjectSync(rows), null);
        command.EffectiveTimeout = RemainingBudget(budget);
        return Execute(command);
    }

    /// <summary>Asynchronously writes every row and returns the number written.</summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the number of rows written (0 for an empty source).</returns>
    /// <exception cref="InvalidOperationException">No <c>Values</c> source was supplied.</exception>
    /// <exception cref="NotSupportedException">The context is read-only, or the provider cannot express a requested form.</exception>
    public Task<int> BulkInsertAsync(CancellationToken cancellationToken = default)
    {
        EnsureSourceSet();
        ValidateTarget();

        if (_asyncSource is not null)
        {
            // The source is streamed once: each row is validated before it is handed to the provider, so
            // an earlier batch may already be written when a later row violates a filter.
            var streamed = BuildCommand(null, ProjectAsync(_asyncSource, cancellationToken));
            return ExecuteAsync(streamed, cancellationToken);
        }

        // Mirror of the synchronous terminal: the buffering of the supplied enumeration is charged to the
        // same budget the executor receives the remainder of.
        BulkInsertCommand command;
        var budget = BulkInsertDeadline.Start(_options.Timeout, cancellationToken);
        try
        {
            var rows = ValidateAndMaterializeSync();
            command = BuildCommand(ProjectSync(rows), null);
            command.EffectiveTimeout = RemainingBudget(budget);
        }
        finally
        {
            budget.Dispose();
        }

        return ExecuteAsync(command, cancellationToken);
    }

    // The budget the executor may still spend: what is left of the deadline started at terminal entry. An
    // exhausted budget is a timeout before the first write, never a partial run with a fresh allowance.
    private static TimeSpan? RemainingBudget(BulkInsertDeadline budget)
    {
        if (budget.Remaining is not { } remaining)
            return null;

        return remaining <= TimeSpan.Zero ? throw budget.TimedOut() : remaining;
    }

    // The synchronous source is buffered so the whole set can be validated before any SQL is sent. An
    // already-materialised collection is used as is.
    private IReadOnlyList<TEntity> MaterializeSync()
        => _syncSource as IReadOnlyList<TEntity> ?? _syncSource!.ToList();

    /// <summary>
    /// Validates the whole synchronous source and returns it materialised, so every row is checked
    /// before the first batch is written.
    /// </summary>
    /// <returns>The validated rows.</returns>
    /// <exception cref="InvalidOperationException">No synchronous source was supplied.</exception>
    /// <exception cref="QueryFilterException">A row violates an active filter.</exception>
    internal IReadOnlyList<TEntity> ValidateAndMaterializeSync() => ValidateAndMaterializeSync(null);

    internal IReadOnlyList<TEntity> ValidateAndMaterializeSync(IDataContext? validationContext)
    {
        EnsureSyncSource();
        var rows = MaterializeSync();
        ValidateRows(rows, validationContext);
        return rows;
    }

    internal IReadOnlyList<TEntity> CaptureSyncSnapshot()
    {
        EnsureSyncSource();
        return _syncSource!.ToArray();
    }

    /// <summary>
    /// Renders the parameterised SQL this builder would execute for the first batch on the portable path,
    /// without executing it. Useful for diagnostics and for verifying SQL generation without a database;
    /// the native path has no SQL and is still rendered as the portable <c>INSERT ... VALUES</c> form.
    /// </summary>
    /// <returns>The rendered SQL text.</returns>
    /// <exception cref="InvalidOperationException">No <c>Values</c> source was supplied, the source is empty, or it is async.</exception>
    /// <exception cref="NotSupportedException">The context is not database-backed.</exception>
    public string ToSql()
    {
        EnsureSyncSource();

        if (_dataContext is not IMutationExecutor executor)
            throw new NotSupportedException($"{_dataContext.GetType().Name} cannot render SQL: it is not a database-backed context.");

        var command = BuildCommand(ProjectSync(_syncSource!), null);
        var rowsPerBatch = PortableBulkInsertExecutor.RowsPerBatch(command);
        var batch = new List<object?[]>(rowsPerBatch == int.MaxValue ? 4 : rowsPerBatch);

        foreach (var row in command.SyncRows!)
        {
            batch.Add(row);
            if (batch.Count == rowsPerBatch)
                break;
        }

        if (batch.Count == 0)
            throw new InvalidOperationException("Cannot render SQL for an empty bulk insert.");

        return executor.Render(PortableBulkInsertExecutor.BuildBatch(command, batch));
    }

    /// <summary>
    /// Switches the builder to a row-returning terminal that materialises the entity's key column from
    /// metadata through the provider's <c>RETURNING</c>/<c>OUTPUT</c> form. Forces the portable path and
    /// requires the provider to support <c>RETURNING</c>/<c>OUTPUT</c>.
    /// </summary>
    /// <typeparam name="TKey">The key column's CLR type.</typeparam>
    /// <returns>A returning builder whose terminals produce the generated keys.</returns>
    /// <exception cref="InvalidOperationException">The entity has no key, or <typeparamref name="TKey"/> does not match it.</exception>
    public BulkInsertReturningBuilder<TEntity, TKey> ReturningKey<TKey>()
    {
        var key = ResolveKeyProperty();
        EnsureKeyType<TKey>(key);
        var selectList = InsertReturningBuilder<TEntity, TKey>.BuildSelectList([key], [key.PropertyInfo]);
        return new BulkInsertReturningBuilder<TEntity, TKey>(this, [key], selectList, oneColumn: true);
    }

    /// <summary>
    /// Switches the builder to a row-returning terminal that materialises a projection of every written
    /// row through the provider's <c>RETURNING</c>/<c>OUTPUT</c> form. Forces the portable path and
    /// requires the provider to support <c>RETURNING</c>/<c>OUTPUT</c>.
    /// </summary>
    /// <typeparam name="TResult">The projected row shape.</typeparam>
    /// <param name="projection">Selects the mapped columns to return.</param>
    /// <returns>A returning builder whose terminals produce the projected rows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="projection"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The projection references something other than mapped properties.</exception>
    public BulkInsertReturningBuilder<TEntity, TResult> Returning<TResult>(Expression<Func<TEntity, TResult>> projection)
    {
        ArgumentNullException.ThrowIfNull(projection);
        var (columns, selectList, oneColumn) = InsertReturningBuilder<TEntity, TResult>.ParseProjection(projection, _metadata.Properties, FindProperty);
        return new BulkInsertReturningBuilder<TEntity, TResult>(this, columns, selectList, oneColumn, projection);
    }

    /// <summary>The mapped columns written by default: every property except computed ones and, unless identity values are kept, identity ones.</summary>
    /// <returns>The written columns, in declaration order.</returns>
    internal IReadOnlyList<IPropertyMetadata> WritableColumns()
    {
        var columns = new List<IPropertyMetadata>(_metadata.Properties.Count);

        foreach (var property in _metadata.Properties)
        {
            if (property.IsComputed)
                continue;

            if (property.IsIdentity && !_keepIdentity)
                continue;

            columns.Add(property);
        }

        return columns;
    }

    /// <summary>Projects one entity to the ordinal value array written for a row.</summary>
    /// <param name="entity">The entity to project.</param>
    /// <param name="columns">The written columns, in order.</param>
    /// <param name="dialect">The active dialect; used to convert a duration to its stored integer form.</param>
    /// <returns>The values, one per written column.</returns>
    /// <exception cref="NotSupportedException">The entity carries a non-empty dynamic-columns store.</exception>
    internal object?[] ToRow(TEntity entity, IReadOnlyList<IPropertyMetadata> columns, ISqlDialect dialect)
    {
        // The bulk path writes only mapped columns and has no dynamic-column support yet, so a populated
        // store would be silently dropped. Fail closed instead of writing a truncated row. The store's
        // declared type is IReadOnlyDictionary<string, object?>, so non-emptiness must be decided through
        // that interface (or enumeration), not only through the non-generic ICollection shape.
        if (_dynamicStoreProperty is not null
            && HasAnyDynamicColumn(_dynamicStoreProperty.GetValue(entity)))
        {
            throw new NotSupportedException(
                $"Bulk insert of dynamic columns is not supported: entity {typeof(TEntity)} has a non-empty dynamic-columns store. Clear the store or use CreateInsertBuilder<{typeof(TEntity).Name}>().Values(...) instead.");
        }

        var row = new object?[columns.Count];
        for (var i = 0; i < columns.Count; i++)
            row[i] = DurationStorage.ToParameterValue(columns[i].PropertyInfo.GetValue(entity), columns[i], dialect);

        return row;
    }

    /// <summary>
    /// Whether a dynamic-columns store holds at least one key. Decided through the store's declared
    /// string-keyed dictionary interface (or, failing a count, by enumerating it) so an implementation
    /// that is not a non-generic <see cref="System.Collections.ICollection"/> is not mistaken for empty.
    /// </summary>
    /// <param name="store">The store value read from the entity, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the store exposes at least one key.</returns>
    private static bool HasAnyDynamicColumn(object? store)
    {
        switch (store)
        {
            case null:
                return false;
            case System.Collections.ICollection collection:
                return collection.Count > 0;
            case IReadOnlyDictionary<string, object?> readOnly:
                return readOnly.Count > 0;
            case IDictionary<string, object?> dictionary:
                return dictionary.Count > 0;
            case IReadOnlyCollection<KeyValuePair<string, object?>> collection:
                return collection.Count > 0;
            case IEnumerable<KeyValuePair<string, object?>> enumerable:
                // The declared store type guarantees a string-keyed dictionary; the enumeration is the
                // last-resort probe for a shape that exposes no count, stopping at the first element.
                foreach (var _ in enumerable)
                    return true;

                return false;
            default:
                return false;
        }
    }

    /// <summary>Projects the synchronous source to ordinal value arrays; only valid when a sync source was supplied.</summary>
    /// <returns>The projected rows.</returns>
    internal IEnumerable<object?[]> ProjectSyncRows() => ProjectSync(_syncSource!);

    /// <summary>Projects a materialised, already-validated synchronous row set to ordinal value arrays.</summary>
    /// <param name="rows">The validated entity rows.</param>
    /// <returns>The projected rows.</returns>
    internal IEnumerable<object?[]> ProjectRows(IReadOnlyList<TEntity> rows) => ProjectSync(rows);

    /// <summary>Projects the asynchronous source to ordinal value arrays; only valid when an async source was supplied.</summary>
    /// <param name="cancellationToken">Cancels enumeration.</param>
    /// <returns>The projected rows.</returns>
    internal IAsyncEnumerable<object?[]> ProjectAsyncRows(CancellationToken cancellationToken) => ProjectAsync(_asyncSource!, cancellationToken);

    /// <summary>Builds the bulk-insert command from the accumulated options and the projected rows.</summary>
    /// <param name="syncRows">The synchronous projected rows, or <see langword="null"/>.</param>
    /// <param name="asyncRows">The asynchronous projected rows, or <see langword="null"/>.</param>
    /// <returns>The bulk-insert command.</returns>
    internal BulkInsertCommand BuildCommand(IEnumerable<object?[]>? syncRows, IAsyncEnumerable<object?[]>? asyncRows)
    {
        var columns = WritableColumns();
        if (columns.Count == 0)
            throw new InvalidOperationException($"Entity {typeof(TEntity)} has no writable column to insert.");

        var batch = _options.MaxBatchSize is null && _options.MaxParameters is null && _options.MaxSqlLength is null
            ? null
            : new BulkBatchOptions(_options.MaxBatchSize, _options.MaxParameters, _options.MaxSqlLength);

        var tableName = _options.TableName ?? _metadata.TableName!;
        var isTableNameAuto = _options.TableName is null && _metadata.IsTableNameAuto;

        var bulkCopy = new BulkCopyFlags(
            _options.CheckConstraints is true,
            _options.TableLock is true,
            _options.KeepNulls is true,
            _options.FireTriggers is true);

        return new BulkInsertCommand(
            typeof(TEntity),
            tableName,
            isTableNameAuto,
            columns,
            syncRows,
            asyncRows,
            _keepIdentity,
            _options.IgnoreDuplicates,
            batch,
            CreateProgressCallback(),
            _options.NotifyEvery,
            _options,
            _options.TableSchema,
            bulkCopy);
    }

    /// <summary>Resolves the executor that can satisfy a returning terminal (the mutation executor).</summary>
    /// <returns>The context's mutation executor.</returns>
    /// <exception cref="NotSupportedException">The context is read-only.</exception>
    internal IMutationExecutor RequireMutationExecutor()
    {
        if (_dataContext is IMutationExecutor executor)
            return executor;

        throw new NotSupportedException(
            $"{_dataContext.GetType().Name} does not support data modification. Use a database-backed context (SQLite, PostgreSQL, SQL Server, MySQL, MariaDB or ClickHouse); the in-memory provider is read-only.");
    }

    /// <summary>Validates that a synchronous <c>Values</c> source was supplied; used by the returning terminal.</summary>
    /// <exception cref="InvalidOperationException">No source was supplied, or the source is async.</exception>
    internal void ValidateSyncSource() => EnsureSyncSource();

    /// <summary>Validates that a <c>Values</c> source was supplied; used by the returning terminal.</summary>
    /// <exception cref="InvalidOperationException">No source was supplied.</exception>
    internal void ValidateSource() => EnsureSourceSet();

    private int Execute(BulkInsertCommand command)
    {
        var db = _dataContext as DataContext;
        if (UseNative(db))
            return ((IBulkInsertExecutor)db!).BulkInsert(command);

        return new PortableBulkInsertExecutor(RequireMutationExecutor()).BulkInsert(command);
    }

    private Task<int> ExecuteAsync(BulkInsertCommand command, CancellationToken cancellationToken)
    {
        var db = _dataContext as DataContext;
        if (UseNative(db))
            return ((IBulkInsertExecutor)db!).BulkInsertAsync(command, cancellationToken);

        return new PortableBulkInsertExecutor(RequireMutationExecutor()).BulkInsertAsync(command, cancellationToken);
    }

    /// <summary>
    /// Resolves the target provider and the execution path and validates the whole request before any
    /// source row is read: provider-scoped option groups, the destination, the target kind, native-only
    /// options and the bulk-copy flags. Every refusal is a <see cref="NotSupportedException"/> raised before
    /// the source is enumerated, so an unsupported combination never writes a partial batch.
    /// </summary>
    /// <param name="portableRequired">Whether the terminal always writes through the portable path (a returning terminal).</param>
    /// <exception cref="NotSupportedException">The request cannot be honoured by the resolved provider/path.</exception>
    internal void ValidateTarget(bool portableRequired = false)
    {
        var db = _dataContext as DataContext;
        var provider = BulkInsertProviders.From(db?.Dialect);

        _options.ValidateForProvider(provider);
        _ = BulkInsertDestination.From(_options);

        if (portableRequired && _options.Mode == BulkInsertMode.Native)
            throw new NotSupportedException(
                "Bulk insert Mode.Native was requested, but a RETURNING/OUTPUT terminal always writes through the portable INSERT ... VALUES path. Use Mode.Auto or Mode.Portable.");

        var useNative = !portableRequired && UseNative(db);
        _options.ValidateTargetKind(provider);
        _options.ValidateNativeOnlyOptions(useNative);
        _options.ValidateBulkCopyFlags(provider, useNative);
    }

    private bool UseNative(DataContext? db)
    {
        // Capability plus option compatibility, decided once here for every provider: a provider supplies
        // only its capability flags (SupportsBulkCopy on the dialect, IBulkInsertNativeOptions on the
        // context), so the selection logic is never duplicated per provider. A request is native-eligible
        // when the provider's native path can honour every supplied option; any other request takes the
        // portable path in Auto and is refused by name in Native.
        var provider = BulkInsertProviders.From(db?.Dialect);
        var capable = db is not null && db.Dialect.SupportsBulkCopy;
        var incompatible = NativeIncompatibleOptions(db);

        if (_options.Mode == BulkInsertMode.Native)
        {
            if (!capable)
                throw new NotSupportedException(
                    $"Bulk insert Mode.Native was requested, but {BulkInsertProviders.Describe(provider)} has no native bulk path. "
                    + "Use Mode.Auto to let nextorm pick a compatible path, or Mode.Portable to request the parameterised INSERT path.");

            if (incompatible.Count > 0)
                throw new NotSupportedException(
                    $"Bulk insert Mode.Native was requested, but the native bulk path on {BulkInsertProviders.Describe(provider)} cannot express the option(s) "
                    + string.Join(", ", incompatible)
                    + ". Use Mode.Auto to let nextorm select the portable INSERT ... VALUES path, or Mode.Portable to request it explicitly.");

            return true;
        }

        if (_options.Mode == BulkInsertMode.Portable)
            return false;

        // Auto: prefer the native path only when it can honour every supplied option, otherwise the
        // portable path (which either honours the option or refuses it by name before any row is read).
        return capable && incompatible.Count == 0;
    }

    /// <summary>
    /// Lists the supplied options the resolved provider's native path cannot honour. The capability comes
    /// from the provider context (<see cref="IBulkInsertNativeOptions"/>), never from this builder's
    /// knowledge of a specific provider.
    /// </summary>
    /// <param name="db">The database context the write runs on, or <see langword="null"/> for a non-SQL context.</param>
    /// <returns>The option names, empty when the native path can honour the whole request.</returns>
    private List<string> NativeIncompatibleOptions(DataContext? db)
    {
        var native = db as IBulkInsertNativeOptions;
        var incompatible = new List<string>(2);

        if (_options.MappingVariant != MappingVariant.Default)
            incompatible.Add("MappingVariant");

        if (_keepIdentity && native?.SupportsNativeKeepIdentity != true)
            incompatible.Add("KeepIdentity=true");

        if (_options.IgnoreDuplicates && native?.SupportsNativeIgnoreDuplicates != true)
            incompatible.Add("IgnoreDuplicates=true");

        return incompatible;
    }

    private static bool HasIdentityColumn(IEntityMetadata metadata)
    {
        foreach (var property in metadata.Properties)
        {
            if (property.IsIdentity && !property.IsComputed)
                return true;
        }

        return false;
    }

    private IEnumerable<object?[]> ProjectSync(IEnumerable<TEntity> source)
    {
        var columns = WritableColumns();
        var dialect = ((DataContext)_dataContext).Dialect;
        foreach (var entity in source)
            yield return ToRow(entity, columns, dialect);
    }

    private async IAsyncEnumerable<object?[]> ProjectAsync(IAsyncEnumerable<TEntity> source, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var columns = WritableColumns();
        var dialect = ((DataContext)_dataContext).Dialect;
        var check = QueryFilterValidator.CreateEntityCheck<TEntity>(_filterScope, _dataContext, "BULK INSERT");
        var fill = QueryFilterValidator.CreateEntityFiller<TEntity>(_metadata.Properties, _filterScope, _dataContext, _keepIdentity);
        if (fill is not null)
            check = fill + check;
        await foreach (var entity in source.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            check?.Invoke(entity);
            yield return ToRow(entity, columns, dialect);
        }
    }

    private Action<int>? CreateProgressCallback()
    {
        var onProgress = _options.Progress;
        if (onProgress is null)
            return null;

        var every = _options.NotifyEvery;
        var token = _options.ProgressCancellationTokenSource?.Token ?? CancellationToken.None;
        var next = every;

        return total =>
        {
            if (total < next)
                return;

            if (token.IsCancellationRequested)
                throw new OperationCanceledException(token);

            onProgress(total, token);

            if (token.IsCancellationRequested)
                throw new OperationCanceledException(token);

            next = total + every;
        };
    }

    private IPropertyMetadata ResolveKeyProperty()
    {
        IPropertyMetadata? key = null;

        foreach (var property in _metadata.Properties)
        {
            if (!property.IsKey)
                continue;

            if (key is not null)
                throw new InvalidOperationException(
                    $"Entity {typeof(TEntity)} declares more than one key; project the key column explicitly, e.g. Returning(x => x.Id).");

            key = property;
        }

        return key
            ?? throw new InvalidOperationException(
                $"Entity {typeof(TEntity)} has no key property. Mark one with [Key]/.Key() or use Returning on a keyed entity.");
    }

    private static void EnsureKeyType<TKey>(IPropertyMetadata key)
    {
        var requested = Nullable.GetUnderlyingType(typeof(TKey)) ?? typeof(TKey);
        var actual = Nullable.GetUnderlyingType(key.PropertyInfo.PropertyType) ?? key.PropertyInfo.PropertyType;

        if (requested != actual)
            throw new InvalidOperationException(
                $"The key property {key.PropertyInfo.Name} of {typeof(TEntity)} is {key.PropertyInfo.PropertyType}, which does not match ReturningKey<{typeof(TKey).Name}>.");
    }

    private IPropertyMetadata? FindProperty(PropertyInfo property)
    {
        foreach (var candidate in _metadata.Properties)
        {
            if (candidate.PropertyInfo == property)
                return candidate;
        }

        return null;
    }

    private void EnsureSourceSet()
    {
        if (_syncSource is null && _asyncSource is null)
            throw new InvalidOperationException("No values were specified for the bulk insert; call Values first.");
    }

    private void EnsureSourceUnset()
    {
        if (_syncSource is not null || _asyncSource is not null)
            throw new InvalidOperationException("Values was already called on this bulk insert builder.");
    }

    private void EnsureSyncSource()
    {
        EnsureSourceSet();

        if (_asyncSource is not null)
            throw new InvalidOperationException("BulkInsert is synchronous but the source is async; use BulkInsertAsync instead.");
    }
}
