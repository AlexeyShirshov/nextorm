using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

/// <summary>
/// Fluent builder for an <c>UPDATE</c> statement, started with
/// <see cref="DataSessionExtensions.CreateUpdateBuilder{TEntity}(IDataSession, Action{EntityMetadataBuilder{TEntity}}?)"/>.
/// The columns to write are supplied with <see cref="Set{TValue}(Expression{Func{TEntity, TValue}}, TValue)"/>,
/// <see cref="Set{TValue}(Expression{Func{TEntity, TValue}}, Expression{Func{TEntity, TValue}})"/> or
/// <see cref="Set(TEntity)"/>; the rows to change are selected with <see cref="Where"/>. Omitting
/// <see cref="Where"/> updates every row the target's global query filters allow (disable them with
/// <c>IgnoreFilters</c> to reach the rest).
/// <para>
/// There is deliberately no change tracking: the terminal issues exactly one explicit command and
/// updates only the columns named in the <c>SET</c> list, never "the changed properties".
/// </para>
/// </summary>
/// <typeparam name="TEntity">The mapped entity type whose rows are updated.</typeparam>
public sealed class UpdateBuilder<TEntity>
{
    private readonly IDataSession _dataSession;
    private readonly IEntityMetadata _metadata;
    private readonly IEntityMetadata _targetMetadata;
    private readonly MappingVariant _mappingVariant;
    private readonly List<UpdateAssignment> _assignments = [];
    private DynamicColumnSet? _dynamicColumns;
    private EntityBuilder<TEntity>? _filter;
    private QueryFilterScope _filterScope = QueryFilterScope.None;

    internal UpdateBuilder(IDataSession dataSession, IEntityMetadata metadata, MappingVariant mappingVariant = default, IEntityMetadata? targetMetadata = null)
    {
        _dataSession = dataSession;
        _metadata = metadata;
        _mappingVariant = mappingVariant;
        _targetMetadata = targetMetadata ?? metadata;
    }

    /// <summary>The context the update executes on.</summary>
    internal IDataSession DataSession => _dataSession;

    /// <summary>Whether the caller supplied an explicit <c>Where(...)</c> predicate; used by out-of-ADO.NET executors (for example PgInline) that refuse an unbounded update in their slice.</summary>
    internal bool HasExplicitPredicate => _filter is not null;

    /// <summary>
    /// Assigns a constant value to a mapped column. The value is always bound as a parameter, never
    /// inlined into the SQL. Repeating the call for the same column replaces the earlier assignment.
    /// </summary>
    /// <typeparam name="TValue">The column's CLR type.</typeparam>
    /// <param name="column">Selects the mapped column to write.</param>
    /// <param name="value">The value to write, or <see langword="null"/> for SQL <c>NULL</c>.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="NotSupportedException">The selected column is computed and cannot be written.</exception>
    public UpdateBuilder<TEntity> Set<TValue>(Expression<Func<TEntity, TValue>> column, TValue value)
    {
        ArgumentNullException.ThrowIfNull(column);
        var property = ResolveWritableProperty(column, nameof(column));
        SetAssignment(UpdateAssignment.FromConstant(property, value));
        return this;
    }

    /// <summary>
    /// Assigns the result of an expression to a mapped column. The expression is rendered by the same
    /// translator as a <c>SELECT</c> projection, so it may reference other mapped columns
    /// (<c>Set(x =&gt; x.Counter, x =&gt; x.Counter + 1)</c>, <c>Set(x =&gt; x.UpdatedAt, x =&gt; x.CreatedAt)</c>)
    /// and captured variables (which become parameters). A parameter-free expression is folded into a
    /// parameter.
    /// </summary>
    /// <typeparam name="TValue">The column's CLR type.</typeparam>
    /// <param name="column">Selects the mapped column to write.</param>
    /// <param name="value">The value expression to evaluate.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="NotSupportedException">The selected column is computed, or the value expression cannot be translated.</exception>
    public UpdateBuilder<TEntity> Set<TValue>(Expression<Func<TEntity, TValue>> column, Expression<Func<TEntity, TValue>> value)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(value);
        var property = ResolveWritableProperty(column, nameof(column));
        SetAssignment(BuildAssignment(property, value));
        return this;
    }

    /// <summary>
    /// Writes every mapped, writable column of <paramref name="entity"/>. Key, identity and computed
    /// columns are excluded automatically. Combine with <see cref="Where"/> to select the row(s); this
    /// form does not build the filter from the entity's key (use
    /// <see cref="DataSessionExtensions.Update{TEntity}(IDataSession, TEntity)"/> for that).
    /// </summary>
    /// <param name="entity">The entity whose column values are written.</param>
    /// <returns>This builder, for chaining.</returns>
    public UpdateBuilder<TEntity> Set(TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);

        foreach (var property in _metadata.Properties)
        {
            if (property.IsKey || property.IsIdentity || property.IsComputed)
                continue;

            if (property.RangeColumns is not null)
            {
                var (lowerValue, upperValue) = RangeColumnPairs.Extract(property, property.PropertyInfo.GetValue(entity));
                SetAssignment(UpdateAssignment.FromConstant(RangeColumnPairs.Lower(property), lowerValue));
                SetAssignment(UpdateAssignment.FromConstant(RangeColumnPairs.Upper(property), upperValue));
                continue;
            }

            SetAssignment(UpdateAssignment.FromConstant(property, property.PropertyInfo.GetValue(entity)));
        }

        _dynamicColumns = DynamicColumnSet.FromEntity(_metadata, entity);

        return this;
    }

    /// <summary>
    /// Restricts the update to the rows satisfying <paramref name="predicate"/>. The predicate is
    /// translated by the same expression pipeline as a <c>SELECT</c> <c>WHERE</c>; captured variables
    /// become parameters, inline literals are emitted verbatim. Repeating the call combines the
    /// predicates with <c>and</c>.
    /// </summary>
    /// <param name="predicate">The condition each updated row must satisfy.</param>
    /// <returns>This builder, for chaining.</returns>
    public UpdateBuilder<TEntity> Where(Expression<Func<TEntity, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);

        _filter = (_filter ?? _dataSession.From<TEntity>()).Where(predicate);
        return this;
    }

    /// <summary>
    /// Disables <b>all</b> global query filters declared for the target entity type, so the update (in
    /// every form, including the key form) touches the unfiltered rows. Repeatable: a later call
    /// accumulates with the earlier scope.
    /// </summary>
    /// <returns>This builder, for chaining.</returns>
    public UpdateBuilder<TEntity> IgnoreFilters()
    {
        _filterScope = _filterScope.Union(QueryFilterScope.AllFilters);
        return this;
    }

    /// <summary>
    /// Disables every global query filter declared for the given entity types. An empty or
    /// <see langword="null"/> <paramref name="entityTypes"/> disables nothing. Repeatable: a later call
    /// accumulates (union) with the earlier scope.
    /// </summary>
    /// <param name="entityTypes">The entity types whose filters are disabled.</param>
    /// <returns>This builder, for chaining.</returns>
    public UpdateBuilder<TEntity> IgnoreFilters(params Type[] entityTypes)
    {
        var scope = QueryFilterScope.FromTypes(entityTypes);
        if (!scope.IsEmpty)
            _filterScope = _filterScope.Union(scope);

        return this;
    }

    /// <summary>
    /// Disables the named global query filters identified by <paramref name="filterKeys"/> on the target
    /// entity type. An empty or <see langword="null"/> <paramref name="filterKeys"/> disables nothing.
    /// Repeatable: a later call accumulates (union) with the earlier scope.
    /// </summary>
    /// <param name="filterKeys">The filter keys to disable.</param>
    /// <returns>This builder, for chaining.</returns>
    public UpdateBuilder<TEntity> IgnoreFilters(IEnumerable<string> filterKeys)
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
    public UpdateBuilder<TEntity> IgnoreFilters(IEnumerable<string> filterKeys, params Type[] entityTypes)
    {
        var scope = QueryFilterScope.FromKeysAndTypes(filterKeys, entityTypes);
        if (!scope.IsEmpty)
            _filterScope = _filterScope.Union(scope);

        return this;
    }

    /// <summary>
    /// Switches the builder to a row-returning terminal that materialises the whole updated row through
    /// the provider's <c>RETURNING</c>/<c>OUTPUT</c> form (the equivalent of <c>RETURNING *</c> over the
    /// mapped columns). The predicate form is required: the key form (<c>Update(entity)</c>) does not
    /// expose <c>Returning</c>.
    /// </summary>
    /// <returns>A returning builder whose terminals produce <typeparamref name="TEntity"/>.</returns>
    public UpdateReturningBuilder<TEntity, TEntity> Returning()
    {
        var parameter = Expression.Parameter(typeof(TEntity), "x");
        var identity = Expression.Lambda<Func<TEntity, TEntity>>(parameter, parameter);
        var (columns, selectList, oneColumn) = ReturningProjection.Parse(identity, _metadata.Properties, FindProperty);
        return new UpdateReturningBuilder<TEntity, TEntity>(this, columns, selectList, oneColumn, projection: identity);
    }

    /// <summary>
    /// Switches the builder to a row-returning terminal that materialises a projection of the updated row
    /// through the provider's <c>RETURNING</c>/<c>OUTPUT</c> form. The projection may be the identity, a
    /// single mapped property, an anonymous type, a positional constructor or a member-init; it may only
    /// reference mapped properties.
    /// </summary>
    /// <typeparam name="TResult">The projected row shape.</typeparam>
    /// <param name="projection">Selects the mapped columns to return.</param>
    /// <returns>A returning builder whose terminals produce <typeparamref name="TResult"/>.</returns>
    /// <exception cref="NotSupportedException">The projection references something other than mapped properties.</exception>
    public UpdateReturningBuilder<TEntity, TResult> Returning<TResult>(Expression<Func<TEntity, TResult>> projection)
    {
        ArgumentNullException.ThrowIfNull(projection);
        var (columns, selectList, oneColumn) = ReturningProjection.Parse(projection, _metadata.Properties, FindProperty);
        return new UpdateReturningBuilder<TEntity, TResult>(this, columns, selectList, oneColumn, projection: projection);
    }

    /// <summary>
    /// Renders the parameterised SQL this builder would execute, without executing it. Useful for
    /// diagnostics and for verifying SQL generation without a database.
    /// </summary>
    /// <returns>The rendered SQL text.</returns>
    /// <exception cref="InvalidOperationException">No assignment was specified.</exception>
    /// <exception cref="NotSupportedException">The context is not database-backed (for example the in-memory provider), or the provider cannot express <c>UPDATE</c>.</exception>
    public string ToSql()
    {
        if (_dataSession is IMutationExecutor executor)
            return executor.Render(BuildCommand());

        throw new NotSupportedException($"{_dataSession.GetType().Name} cannot render SQL: it is not a database-backed context.");
    }

    /// <summary>
    /// Starts a fan-out that executes this update once per bucket of the context's shard topology
    /// and returns the affected-row count per bucket (see <see cref="ShardUpdateBuilder{TEntity}"/>).
    /// The definition built so far (<c>Set</c>, <c>Where</c>, <c>IgnoreFilters</c>) is reused for
    /// every bucket; each bucket executes under its own mapping variant, so its table (or schema),
    /// shard connection and applicable global query filters are preserved.
    /// </summary>
    /// <param name="parallelism">
    /// The maximum number of shards updated at once; <see langword="null"/> uses the number of shards.
    /// Buckets that share a shard always run sequentially on that shard's connection.
    /// </param>
    /// <returns>A fan-out over every bucket in the topology.</returns>
    /// <exception cref="InvalidOperationException">The context has no shard router or no shard is configured.</exception>
    public ShardUpdateBuilder<TEntity> AcrossBuckets(int? parallelism = null)
    {
        var router = ShardQueryExecution.RequireShardRouter(_dataSession);
        var (buckets, owners) = ShardQueryExecution.ResolveAllBuckets(router);
        return new ShardUpdateBuilder<TEntity>(this, buckets, owners, parallelism);
    }

    /// <summary>Executes the update and returns the number of affected rows.</summary>
    /// <returns>The number of updated rows, as reported by the provider.</returns>
    /// <exception cref="InvalidOperationException">No assignment was specified.</exception>
    /// <exception cref="NotSupportedException">The context does not support data modification, or the provider cannot express <c>UPDATE</c>.</exception>
    public int Update()
        => RequireExecutor().Execute(BuildCommand());

    /// <summary>Asynchronously executes the update and returns the number of affected rows.</summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the number of updated rows.</returns>
    /// <exception cref="InvalidOperationException">No assignment was specified.</exception>
    /// <exception cref="NotSupportedException">The context does not support data modification, or the provider cannot express <c>UPDATE</c>.</exception>
    public Task<int> UpdateAsync(CancellationToken cancellationToken = default)
        => RequireExecutor().Execute(BuildCommand(), cancellationToken);

    // Seeds the retained filter builder (used by the shard-query entry point, which carries the
    // shard query's predicate into the update definition).
    internal void SeedFilter(EntityBuilder<TEntity> filter) => _filter = filter;

    /// <summary>Throws when the builder carries no assignment, with the same refusal the terminal builds raise.</summary>
    internal void ThrowIfNoAssignments()
    {
        if (_assignments.Count == 0 && _dynamicColumns is null)
            throw new InvalidOperationException("An update needs at least one assignment; call Set(...) or Set(entity).");
    }

    // Copies this definition for execution under one bucket variant: the assignments and filter
    // scope are carried over, the target metadata is resolved for the variant (the bucket table or
    // schema), and the retained filter builder is re-scoped by FilterSource at build time, so the
    // copies executing in parallel never share mutable builder state.
    internal UpdateBuilder<TEntity> ForBucket(MappingVariant variant)
    {
        var targetMetadata = variant != MappingVariant.Default && _dataSession is DataSession scopedDataSession
            ? scopedDataSession.EntityMetadataProvider.GetMetadata(typeof(TEntity), variant)
            : _metadata;
        var clone = new UpdateBuilder<TEntity>(_dataSession, _metadata, variant, targetMetadata);
        clone._assignments.AddRange(_assignments);
        clone._dynamicColumns = _dynamicColumns;
        clone._filter = _filter;
        clone._filterScope = _filterScope;
        return clone;
    }

    internal int UpdateEntity(TEntity entity)
    {
        var command = BuildEntityCommand(entity);
        return Execute(command);
    }

    internal Task<int> UpdateEntityAsync(TEntity entity, CancellationToken cancellationToken)
    {
        var command = BuildEntityCommand(entity);
        return ExecuteAsync(command, cancellationToken);
    }

    internal UpdateCommand BuildEntityCommand(TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        Set(entity);

        var keys = new List<KeyValue>();
        foreach (var property in _metadata.Properties)
        {
            if (property.IsKey)
                keys.Add(new KeyValue(property, property.PropertyInfo.GetValue(entity)));
        }

        if (keys.Count == 0)
            throw new InvalidOperationException(
                $"Entity {typeof(TEntity)} has no key property. Mark one with [Key]/.Key() before updating by entity, or use Update<T>().Set(...).Where(...).");

        return BuildCommand(keys);
    }

    private UpdateCommand BuildCommand(IReadOnlyList<KeyValue>? keys = null, bool forBatch = false)
    {
        if (_assignments.Count == 0 && _dynamicColumns is null)
            throw new InvalidOperationException("An update needs at least one assignment; call Set(...) or Set(entity).");

        var filter = FilterSource();
        var source = forBatch ? filter.ToBatchMutationSource() : filter.ToCommand();
        return CreateCommand(source, keys);
    }

    /// <summary>
    /// Builds the update command for <paramref name="source"/>, carrying the mapping variant the statement
    /// must execute under. The source command resolves a shard scope from its predicate when the builder
    /// carries no explicit scope, and the renderer reads the source's scope while the executor reads the
    /// command's own: both have to name the same bucket.
    /// </summary>
    /// <param name="source">The command that carries the <c>SET</c> target's <c>WHERE</c>.</param>
    /// <param name="keys">The key equalities of the key form, or <see langword="null"/>.</param>
    /// <param name="returningColumns">The mapped columns to return, or <see langword="null"/>.</param>
    /// <param name="outputInto">The <c>OUTPUT ... INTO</c> target, or <see langword="null"/>.</param>
    /// <returns>The update command.</returns>
    private UpdateCommand CreateCommand(
        QueryCommand source,
        IReadOnlyList<KeyValue>? keys,
        IReadOnlyList<IPropertyMetadata>? returningColumns = null,
        OutputIntoClause? outputInto = null)
        => new(typeof(TEntity), _targetMetadata.TableName!, _targetMetadata.IsTableNameAuto, _assignments, source, keys, returningColumns, outputInto, _dynamicColumns, _targetMetadata.Schema)
        {
            MappingVariant = _mappingVariant != MappingVariant.Default ? _mappingVariant : source.MappingVariant,
        };

    /// <summary>Builds the update command for use as a side-effecting step of a batch.</summary>
    /// <returns>The update command.</returns>
    internal MutationCommand BuildBatchCommand() => BuildCommand(forBatch: true);

    /// <summary>Builds the update command carrying the columns to return through <c>RETURNING</c>/<c>OUTPUT</c>.</summary>
    /// <param name="returningColumns">The mapped columns to return.</param>
    /// <param name="outputInto">The <c>OUTPUT ... INTO</c> target, or <see langword="null"/>.</param>
    /// <returns>The update command carrying the returned columns.</returns>
    internal UpdateCommand BuildReturningCommand(IReadOnlyList<IPropertyMetadata> returningColumns, OutputIntoClause? outputInto = null)
    {
        if (_assignments.Count == 0 && _dynamicColumns is null)
            throw new InvalidOperationException("An update needs at least one assignment; call Set(...) or Set(entity).");

        var source = FilterSource().ToCommand();
        return CreateCommand(source, null, returningColumns, outputInto);
    }

    /// <summary>Builds the update command for an <c>OUTPUT ... INTO</c>-only terminal: the updated rows are written into the target and nothing is returned to the client.</summary>
    /// <param name="outputInto">The output-into target (an existing table or a table variable) carrying the mapped output columns.</param>
    /// <returns>The update command carrying the output-into target.</returns>
    internal UpdateCommand BuildOutputIntoCommand(OutputIntoClause outputInto)
    {
        if (_assignments.Count == 0 && _dynamicColumns is null)
            throw new InvalidOperationException("An update needs at least one assignment; call Set(...) or Set(entity).");

        var source = FilterSource().ToCommand();
        return CreateCommand(source, null, outputInto: outputInto);
    }

    // The source command that carries the UPDATE's WHERE and drives the assignments. It always carries
    // the builder's selective filter scope (folded into a copy so the retained source builder is never
    // mutated), so both the predicate form (where the pre-join Where is the user's condition) and the
    // key form (where only the injected target filter remains) honor IgnoreFilters.
    private EntityBuilder<TEntity> FilterSource()
    {
        var source = _filter ?? _dataSession.From<TEntity>();
        if (_mappingVariant != MappingVariant.Default)
            source = source.CopyWithMappingVariant(_mappingVariant);

        return source.WithFilterScope(_filterScope);
    }

    private void SetAssignment(UpdateAssignment assignment)
    {
        for (var i = 0; i < _assignments.Count; i++)
        {
            if (_assignments[i].Property.PropertyInfo == assignment.Property.PropertyInfo)
            {
                _assignments[i] = assignment;
                return;
            }
        }

        _assignments.Add(assignment);
    }

    private UpdateAssignment BuildAssignment<TValue>(IPropertyMetadata property, Expression<Func<TEntity, TValue>> value)
    {
        var body = TypeFacts.UnwrapConvert(value.Body);

        // Only a member read off the lambda parameter is a column reference. A member read off a captured
        // object (x => holder.Name) or a static property (x => Config.Default) happens to be a
        // MemberExpression too, but it is a value, not the entity's column; it is constant-folded below.
        if (body is MemberExpression { Expression: ParameterExpression source, Member: PropertyInfo valueProperty }
            && source == value.Parameters[0])
        {
            var mapped = FindProperty(valueProperty)
                ?? throw new BuildSqlCommandException($"Property {valueProperty.Name} of {typeof(TEntity)} is not mapped.");
            if (mapped.RangeColumns is not null)
                throw RangeColumnPairs.NotSingleColumn(mapped);
            return UpdateAssignment.FromColumn(property, mapped);
        }

        if (!body.Has<ParameterExpression>())
        {
            var constant = Expression.Lambda<Func<object?>>(Expression.Convert(body, typeof(object))).Compile()();
            return UpdateAssignment.FromConstant(property, constant);
        }

        return UpdateAssignment.FromExpression(property, body);
    }

    private IPropertyMetadata ResolveWritableProperty(LambdaExpression column, string parameterName)
    {
        var body = TypeFacts.UnwrapConvert(column.Body);

        if (body is not MemberExpression { Member: PropertyInfo property })
            throw new ArgumentException("The column selector must select a mapped property.", parameterName);

        var mapped = FindProperty(property)
            ?? throw new BuildSqlCommandException($"Property {property.Name} of {typeof(TEntity)} is not mapped.");

        if (mapped.IsComputed)
            throw new NotSupportedException($"Property {property.Name} of {typeof(TEntity)} is computed and cannot be written.");

        if (mapped.RangeColumns is not null)
            throw RangeColumnPairs.NotWritableBySelector(mapped, "Set(entity)");

        return mapped;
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

    private int Execute(UpdateCommand command)
    {
        if (_dataSession is IMutationExecutor executor)
            return executor.Execute(command);

        throw Unsupported();
    }

    private Task<int> ExecuteAsync(UpdateCommand command, CancellationToken cancellationToken)
    {
        if (_dataSession is IMutationExecutor executor)
            return executor.Execute(command, cancellationToken);

        throw Unsupported();
    }

    private IMutationExecutor RequireExecutor()
    {
        if (_dataSession is IMutationExecutor executor)
            return executor;

        throw Unsupported();
    }

    private NotSupportedException Unsupported()
        => new(
            $"{_dataSession.GetType().Name} does not support data modification. Use a database-backed context (SQLite, PostgreSQL, SQL Server, MySQL or MariaDB).");
}
