using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// Fluent builder for an <c>INSERT</c> statement over a mapped entity, started with
/// <see cref="DataContextExtensions.CreateInsertBuilder{TEntity}(IDataContext, MappingVariant)"/>. It collects the columns and values, renders
/// them as a parameterised statement through the active dialect and executes it on the context.
/// <para>
/// There is deliberately no change tracking: each execution terminal issues an explicit command, as with
/// linq2db or <c>ExecuteNonQuery</c>. <see cref="Returning()"/>, <see cref="ReturningIdentity{TKey}()"/> and
/// <see cref="ReturningKey{TKey}()"/> select a returning terminal but do not execute the insert. A terminal
/// does not consume or reset the builder's accumulated values, so calling one again submits the insert again.
/// </para>
/// </summary>
/// <typeparam name="TEntity">The mapped entity type inserted.</typeparam>
public sealed partial class InsertBuilder<TEntity>
{
    private readonly IDataContext _dataContext;
    private readonly IEntityMetadata _metadata;
    private MappingVariant _mappingVariant;
    private readonly List<ColumnAccumulator> _columns = [];
    private DynamicColumnSet? _dynamicColumns;
    private int _rowCount;
    private ValueMode _mode;
    private QueryCommand? _source;
    private IReadOnlyList<IPropertyMetadata>? _selectColumns;
    private bool _onConflictDoNothing;
    private QueryFilterScope _filterScope = QueryFilterScope.None;
    private Action<QueryFilterScope, IDataContext>? _validate;
    private Func<QueryFilterScope, IDataContext, CancellationToken, Task>? _validateAsync;
    private ColumnValidationSnapshot? _columnSnapshot;

    private enum ValueMode
    {
        None,
        Single,
        Entity,
        Mapped,
        Scalar,
        ColumnSequence,
        Select,
    }

    internal InsertBuilder(IDataContext dataContext, IEntityMetadata metadata, MappingVariant? variant = null)
    {
        _dataContext = dataContext;
        _metadata = metadata;
        _mappingVariant = DataContextExtensions.ResolveMutationVariant<TEntity>(dataContext, variant);
    }

    /// <summary>
    /// Routes the insert to the shard selected by the supplied shard-key values.
    /// </summary>
    /// <param name="shardKeyValues">The shard-key values in the order the entity declares them.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="InvalidOperationException">
    /// The context has no shard router or the entity type is not sharded.
    /// </exception>
    public InsertBuilder<TEntity> WithShardKey(params object?[] shardKeyValues)
    {
        if (_dataContext is not DataContext dataContext || dataContext.EntityVariantResolver is not IShardRouter router)
            throw new InvalidOperationException("WithShardKey requires a context configured with a shard router.");

        if (!router.IsSharded(typeof(TEntity)))
            throw new InvalidOperationException($"Entity '{typeof(TEntity)}' does not declare a shard key.");

        _mappingVariant = router.ResolveShard(typeof(TEntity), shardKeyValues);
        return this;
    }

    /// <summary>The context the insert executes on; used by <see cref="InsertReturningBuilder{TEntity, TResult}"/>.</summary>
    internal IDataContext DataContext => _dataContext;

    /// <summary>The number of rows this builder writes.</summary>
    internal int RowCount => _rowCount;

    /// <summary>
    /// Adds PostgreSQL <c>ON CONFLICT DO NOTHING</c> without a conflict target.
    /// The database skips conflicting rows. <see cref="Returning()"/> returns only rows inserted by this statement.
    /// </summary>
    /// <returns>This builder, for chaining.</returns>
    /// <remarks>Use a collection terminal when the insert can return no rows.</remarks>
    public InsertBuilder<TEntity> OnConflictDoNothing()
    {
        _onConflictDoNothing = true;
        return this;
    }

    /// <summary>
    /// Disables <b>all</b> global query filters declared for the target entity type, so the insert is
    /// not validated against them. Repeatable: a later call accumulates with the earlier scope.
    /// </summary>
    /// <returns>This builder, for chaining.</returns>
    public InsertBuilder<TEntity> IgnoreFilters()
    {
        _filterScope = _filterScope.Union(QueryFilterScope.AllFilters);
        return this;
    }

    /// <summary>
    /// Disables every global query filter declared for the given entity types, so the insert is not
    /// validated against them. An empty or <see langword="null"/> <paramref name="entityTypes"/>
    /// disables nothing. Repeatable: a later call accumulates (union) with the earlier scope.
    /// </summary>
    /// <param name="entityTypes">The entity types whose filters are disabled.</param>
    /// <returns>This builder, for chaining.</returns>
    public InsertBuilder<TEntity> IgnoreFilters(params Type[] entityTypes)
    {
        var scope = QueryFilterScope.FromTypes(entityTypes);
        if (!scope.IsEmpty)
            _filterScope = _filterScope.Union(scope);

        return this;
    }

    /// <summary>
    /// Disables the named global query filters identified by <paramref name="filterKeys"/> on the target
    /// entity type, so the insert is not validated against them. An empty or <see langword="null"/>
    /// <paramref name="filterKeys"/> disables nothing. Repeatable: a later call accumulates (union) with
    /// the earlier scope.
    /// </summary>
    /// <param name="filterKeys">The filter keys to disable.</param>
    /// <returns>This builder, for chaining.</returns>
    public InsertBuilder<TEntity> IgnoreFilters(IEnumerable<string> filterKeys)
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
    public InsertBuilder<TEntity> IgnoreFilters(IEnumerable<string> filterKeys, params Type[] entityTypes)
    {
        var scope = QueryFilterScope.FromKeysAndTypes(filterKeys, entityTypes);
        if (!scope.IsEmpty)
            _filterScope = _filterScope.Union(scope);

        return this;
    }

    /// <summary>
    /// Validates the rows about to be written against the target entity type's active global query
    /// filters (minus the <c>IgnoreFilters</c> scope). Called by every execution terminal before the
    /// statement runs; a violation raises <see cref="QueryFilterException"/>.
    /// </summary>
    /// <exception cref="QueryFilterException">A written row violates an active filter, or an active filter reads a column the statement does not write.</exception>
    internal void ValidateFilters()
    {
        ReadPendingEntityValues();
        if (_validate is not null)
        {
            _validate(_filterScope, _dataContext);
            return;
        }

        // No values form installed a strategy: an all-defaults insert still writes one row, so validate
        // it fail-closed against the target filters (every column it references is omitted). A builder
        // that forgot its values is left for BuildCommand to reject with the clearer message.
        if (_source is null && _columns.Count == 0 && !HasWritableColumns())
            QueryFilterValidator.ValidateColumnRows(typeof(TEntity), [], [Array.Empty<object?>()], _filterScope, _dataContext, "INSERT");
    }

    internal void EnsureNoCteWriteFilters()
    {
        if (QueryFilterResolver.GetFilters(typeof(TEntity), _filterScope, _dataContext).Count != 0)
            throw new NotSupportedException("An INSERT CTE cannot pre-check active target query filters. Disable the applicable filters explicitly to compose this insert.");
    }

    /// <summary>
    /// Asynchronously validates the rows about to be written, preferring a genuinely asynchronous
    /// strategy when one is installed (the <c>INSERT ... SELECT</c> source pre-check). In-memory
    /// strategies are synchronous and complete immediately.
    /// </summary>
    /// <param name="cancellationToken">Cancels the source pre-check.</param>
    /// <returns>A task that completes when validation has passed.</returns>
    /// <exception cref="QueryFilterException">A written row violates an active filter, or an active filter reads a column the statement does not write.</exception>
    internal Task ValidateFiltersAsync(CancellationToken cancellationToken)
    {
        if (_validateAsync is not null)
            return _validateAsync(_filterScope, _dataContext, cancellationToken);

        ValidateFilters();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Installs the entity-row validation strategy for the materialised <paramref name="rows"/>.
    /// </summary>
    /// <param name="rows">The entity rows about to be written.</param>
    private void UseEntityValidation(IReadOnlyList<TEntity> rows)
        => _validate = (scope, context) => QueryFilterValidator.ValidateEntities(rows, scope, context, "INSERT");

    private IReadOnlyList<TEntity>? _pendingEntities;

    private void ReadPendingEntityValues()
    {
        if (_pendingEntities is not { } rows)
            return;

        var fill = QueryFilterValidator.CreateEntityFiller<TEntity>(_metadata.Properties, _filterScope, _dataContext);
        if (fill is not null)
        {
            for (var i = 0; i < rows.Count; i++)
                fill(rows[i]);
        }

        _columns.Clear();
        ReadEntityValues(rows);
        _pendingEntities = null;
    }

    /// <summary>
    /// Installs the column-value validation strategy over the accumulated columns. The snapshot (the
    /// written columns and the <c>object?[]</c> matrix) is deliberately <b>not</b> taken here: this runs
    /// after every <c>Value</c>/<c>Values(column, ...)</c> call, and re-snapshotting the whole matrix on
    /// each of the <c>rows × columns</c> calls is O(rows × cols²) allocations. It is built once, lazily,
    /// the first time a terminal validates the statement.
    /// </summary>
    private void UseColumnValidation()
    {
        _columnSnapshot = null;
        _validate = ValidateColumnValues;
    }

    private void ValidateColumnValues(QueryFilterScope scope, IDataContext context)
    {
        var snapshot = _columnSnapshot ??= BuildColumnSnapshot();
        QueryFilterValidator.ValidateColumnRows(typeof(TEntity), snapshot.Columns, snapshot.Rows, scope, context, "INSERT");
    }

    /// <summary>
    /// Projects the accumulated columns to the columns that carry a client value (a column whose values
    /// are all <c>DEFAULT</c>/column references is omitted) and the aligned value matrix.
    /// </summary>
    /// <returns>The snapshot, rebuilt only after a mutation invalidates it.</returns>
    private ColumnValidationSnapshot BuildColumnSnapshot()
    {
        if (_rowCount == 0 || _columns.Count == 0)
            return ColumnValidationSnapshot.Empty;

        var columns = new List<IPropertyMetadata>(_columns.Count);
        var usable = new List<ColumnAccumulator>(_columns.Count);
        for (var c = 0; c < _columns.Count; c++)
        {
            var accumulator = _columns[c];
            var allConstants = true;
            for (var r = 0; r < accumulator.Values.Count; r++)
            {
                if (accumulator.Values[r].IsDefault || accumulator.Values[r].IsColumn || accumulator.Values[r].IsExpression)
                {
                    allConstants = false;
                    break;
                }
            }

            if (allConstants)
            {
                columns.Add(accumulator.Property);
                usable.Add(accumulator);
            }
        }

        if (columns.Count == 0)
            return ColumnValidationSnapshot.Empty;

        var rows = new object?[_rowCount][];
        for (var r = 0; r < rows.Length; r++)
        {
            var row = new object?[columns.Count];
            for (var c = 0; c < columns.Count; c++)
                row[c] = usable[c].Values[r].Constant;

            rows[r] = row;
        }

        return new ColumnValidationSnapshot(columns, rows);
    }

    /// <summary>Executes the insert and returns the number of affected rows.</summary>
    /// <returns>The number of rows inserted, as reported by the provider.</returns>
    public int Insert()
    {
        ValidateFilters();
        var executor = RequireExecutor();
        return executor.Execute(BuildCommand(null));
    }

    /// <summary>Asynchronously executes the insert and returns the number of affected rows.</summary>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the number of rows inserted.</returns>
    public async Task<int> InsertAsync(CancellationToken cancellationToken = default)
    {
        await ValidateFiltersAsync(cancellationToken).ConfigureAwait(false);
        var executor = RequireExecutor();
        return await executor.Execute(BuildCommand(null), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Switches the builder to a row-returning terminal that materialises the generated identity of
    /// <paramref name="selector"/> through the provider's <c>RETURNING</c>, <c>OUTPUT</c> or
    /// <c>LAST_INSERT_ID</c> form.
    /// </summary>
    /// <typeparam name="TKey">The generated key's CLR type.</typeparam>
    /// <param name="selector">Selects the declared identity column.</param>
    /// <returns>A returning builder whose terminals produce the generated key.</returns>
    /// <exception cref="InvalidOperationException">The selected property is not declared as an identity.</exception>
    public InsertReturningBuilder<TEntity, TKey> ReturningIdentity<TKey>(Expression<Func<TEntity, TKey>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        var property = ResolveIdentityProperty(selector, nameof(selector));
        var (columns, selectList, oneColumn) = InsertReturningBuilder<TEntity, TKey>.ParseProjection(selector, _metadata.Properties, FindProperty);
        return new InsertReturningBuilder<TEntity, TKey>(this, columns, selectList, oneColumn, property, identityFunction: false, projection: selector);
    }

    /// <summary>
    /// Switches the builder to a row-returning terminal that materialises the last generated identity
    /// read through the provider's scalar identity function (<c>SCOPE_IDENTITY()</c>, <c>lastval()</c>,
    /// <c>LAST_INSERT_ID()</c>, <c>last_insert_rowid()</c>), without naming the column. Useful when the
    /// identity is not mapped or the provider has no <c>RETURNING</c>/<c>OUTPUT</c>.
    /// </summary>
    /// <typeparam name="TKey">The generated key's CLR type.</typeparam>
    /// <returns>A returning builder whose terminals produce the generated key.</returns>
    /// <exception cref="NotSupportedException">The provider has no identity function (ClickHouse).</exception>
    public InsertReturningBuilder<TEntity, TKey> ReturningIdentity<TKey>()
        => new(this, [], [], false, identityColumn: null, identityFunction: true);

    /// <summary>
    /// Switches the builder to a row-returning terminal that materialises the entity's key column,
    /// resolved from metadata (<c>[Key]</c>, the fluent <c>.Key()</c> or the <c>Id</c>/<c>&lt;Type&gt;Id</c>
    /// convention) through <c>RETURNING</c>, <c>OUTPUT</c> or the identity-function fallback, without a
    /// selector.
    /// </summary>
    /// <typeparam name="TKey">The key column's CLR type.</typeparam>
    /// <returns>A returning builder whose terminals produce the key value.</returns>
    /// <exception cref="InvalidOperationException">The entity has no key, or <typeparamref name="TKey"/> does not match it.</exception>
    public InsertReturningBuilder<TEntity, TKey> ReturningKey<TKey>()
    {
        var key = ResolveKeyProperty();
        EnsureKeyType<TKey>(key);
        var selectList = InsertReturningBuilder<TEntity, TKey>.BuildSelectList([key], [key.PropertyInfo]);
        return new InsertReturningBuilder<TEntity, TKey>(this, [key], selectList, true, key, identityFunction: false);
    }

    /// <summary>
    /// Switches the builder to a row-returning terminal that materialises the whole inserted entity
    /// through the provider's <c>RETURNING</c>/<c>OUTPUT</c> form (the equivalent of
    /// <c>RETURNING *</c> over the mapped columns).
    /// </summary>
    /// <returns>A returning builder whose terminals produce <typeparamref name="TEntity"/>.</returns>
    public InsertReturningBuilder<TEntity, TEntity> Returning()
    {
        var parameter = Expression.Parameter(typeof(TEntity), "x");
        var identity = Expression.Lambda<Func<TEntity, TEntity>>(parameter, parameter);
        var (columns, selectList, oneColumn) = InsertReturningBuilder<TEntity, TEntity>.ParseProjection(identity, _metadata.Properties, FindProperty);
        return new InsertReturningBuilder<TEntity, TEntity>(this, columns, selectList, oneColumn, projection: identity);
    }

    /// <summary>
    /// Switches the builder to a row-returning terminal that materialises a projection of the inserted
    /// row through the provider's <c>RETURNING</c>/<c>OUTPUT</c> form. The projection may be the
    /// identity, a single mapped property, an anonymous type, a positional constructor or a
    /// member-init; it may only reference mapped properties.
    /// </summary>
    /// <typeparam name="TResult">The projected row shape.</typeparam>
    /// <param name="projection">Selects the mapped columns to return.</param>
    /// <returns>A returning builder whose terminals produce <typeparamref name="TResult"/>.</returns>
    /// <exception cref="NotSupportedException">The projection references something other than mapped properties.</exception>
    public InsertReturningBuilder<TEntity, TResult> Returning<TResult>(Expression<Func<TEntity, TResult>> projection)
    {
        ArgumentNullException.ThrowIfNull(projection);
        var (columns, selectList, oneColumn) = InsertReturningBuilder<TEntity, TResult>.ParseProjection(projection, _metadata.Properties, FindProperty);
        return new InsertReturningBuilder<TEntity, TResult>(this, columns, selectList, oneColumn, projection: projection);
    }

    /// <summary>
    /// Renders the parameterised SQL this builder would execute for a plain insert, without executing
    /// it. Useful for diagnostics and for verifying SQL generation without a database.
    /// </summary>
    /// <returns>The rendered SQL text.</returns>
    public string ToSql()
    {
        if (_dataContext is IMutationExecutor executor)
            return executor.Render(BuildCommand(null));

        throw new NotSupportedException($"{_dataContext.GetType().Name} cannot render SQL: it is not a database-backed context.");
    }

    private void EnterSingleValueMode()
    {
        if (_mode is not (ValueMode.None or ValueMode.Single))
            throw new InvalidOperationException("Value cannot be combined with Values or another values form in the same insert.");

        _mode = ValueMode.Single;
    }

    private void EnterExclusiveMode(ValueMode mode)
    {
        if (_mode != ValueMode.None || _columns.Count > 0)
            throw new InvalidOperationException("Values cannot be combined with Value or another values form in the same insert.");

        _mode = mode;
    }

    private void EnterColumnSequenceMode()
    {
        if (_mode is not (ValueMode.None or ValueMode.ColumnSequence))
            throw new InvalidOperationException("Values cannot be combined with Value or another values form in the same insert.");

        _mode = ValueMode.ColumnSequence;
    }

    private (IPropertyMetadata Property, Func<TSource, object?>? GetValue)[] ParseMapping<TSource, TResult>(Expression<Func<TSource, TResult>> mapping)
    {
        var members = ExtractMappingMembers(mapping);
        var parameter = mapping.Parameters[0];

        var bindings = new (IPropertyMetadata Property, Func<TSource, object?>? GetValue)[members.Count];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < members.Count; i++)
        {
            var (name, valueExpression) = members[i];
            EnsureUniqueColumn(seen, name);
            var property = ResolveWritableTarget(name);

            if (TypeFacts.UnwrapConvert(valueExpression).Type == typeof(SqlDefault))
            {
                bindings[i] = (property, null);
                continue;
            }

            var getValue = Expression.Lambda<Func<TSource, object?>>(
                Expression.Convert(valueExpression, typeof(object)), parameter).Compile();
            bindings[i] = (property, getValue);
        }

        return bindings;
    }

    private IReadOnlyList<IPropertyMetadata> ParseSelectMapping<TSource, TResult>(Expression<Func<TSource, TResult>> mapping)
    {
        var members = ExtractMappingMembers(mapping);

        var columns = new IPropertyMetadata[members.Count];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < members.Count; i++)
        {
            var (name, valueExpression) = members[i];
            EnsureUniqueColumn(seen, name);

            if (TypeFacts.UnwrapConvert(valueExpression).Type == typeof(SqlDefault))
                throw new NotSupportedException("DEFAULT is not valid in an INSERT ... SELECT source; select a value instead.");

            columns[i] = ResolveWritableTarget(name);
        }

        return columns;
    }

    private static void EnsureUniqueColumn(HashSet<string> seen, string name)
    {
        if (!seen.Add(name))
            throw new InvalidOperationException($"Column {name} is mapped more than once.");
    }

    private IPropertyMetadata ResolveWritableTarget(string name)
    {
        var property = FindPropertyByName(name)
            ?? throw new BuildSqlCommandException($"Property {name} of {typeof(TEntity)} is not mapped.");

        if (property.IsComputed)
            throw new NotSupportedException($"Property {name} of {typeof(TEntity)} is computed and cannot be written.");

        if (property.RangeColumns is not null)
            throw RangeColumnPairs.NotWritableBySelector(property, "Values(entity)");

        return property;
    }

    private static List<(string Name, Expression Value)> ExtractMappingMembers(LambdaExpression mapping)
    {
        var body = TypeFacts.UnwrapConvert(mapping.Body);
        var members = new List<(string Name, Expression Value)>();

        if (body is NewExpression { Members: { } newMembers } newExpression)
        {
            for (var i = 0; i < newExpression.Arguments.Count; i++)
                members.Add((newMembers[i].Name, newExpression.Arguments[i]));
        }
        else if (body is MemberInitExpression { Bindings.Count: > 0 } memberInit)
        {
            foreach (var binding in memberInit.Bindings)
            {
                if (binding is not MemberAssignment assignment)
                    throw new NotSupportedException("A Values mapping may only assign mapped properties.");

                members.Add((assignment.Member.Name, assignment.Expression));
            }
        }
        else
        {
            throw new NotSupportedException(
                "A Values mapping must be an object initializer (new TEntity { ... }) or an anonymous type (new { ... }).");
        }

        if (members.Count == 0)
            throw new NotSupportedException("A Values mapping must select at least one column.");

        return members;
    }

    private IPropertyMetadata ResolveSingleWritableProperty()
    {
        IPropertyMetadata? writable = null;
        var count = 0;
        foreach (var property in _metadata.Properties)
        {
            if (property.IsIdentity || property.IsComputed)
                continue;

            writable = property;
            count++;
        }

        var resolved = count switch
        {
            0 => throw new InvalidOperationException(
                $"Entity {typeof(TEntity)} has no writable column; insert the all-defaults row with Insert() instead of a scalar value."),
            > 1 => throw new InvalidOperationException(
                $"Entity {typeof(TEntity)} has {count} writable columns; pass a mapping, e.g. Values(source, s => new {{ s.Column }}), or name the column, e.g. Values(x => x.Column, values)."),
            _ => writable!,
        };

        if (resolved.RangeColumns is not null)
            throw RangeColumnPairs.NotWritableBySelector(resolved, "Values(entity)");

        return resolved;
    }

    private IPropertyMetadata? FindPropertyByName(string name)
    {
        foreach (var property in _metadata.Properties)
        {
            if (string.Equals(property.PropertyInfo.Name, name, StringComparison.Ordinal))
                return property;
        }

        return null;
    }

    private IPropertyMetadata ResolveProperty(LambdaExpression column, string parameterName)
    {
        var body = TypeFacts.UnwrapConvert(column.Body);

        if (body is not MemberExpression { Member: PropertyInfo property })
            throw new ArgumentException("The column selector must select a mapped property.", parameterName);

        return FindProperty(property)
            ?? throw new BuildSqlCommandException($"Property {property.Name} of {typeof(TEntity)} is not mapped.");
    }

    private IPropertyMetadata ResolveWritableColumn(LambdaExpression column, string parameterName)
    {
        var property = ResolveProperty(column, parameterName);

        if (property.IsComputed)
            throw new NotSupportedException($"Property {property.PropertyInfo.Name} of {typeof(TEntity)} is computed and cannot be written.");

        if (property.RangeColumns is not null)
            throw RangeColumnPairs.NotWritableBySelector(property, "Values(entity)");

        return property;
    }

    // The generated key is read back either from the identity column itself (RETURNING/OUTPUT) or from
    // LAST_INSERT_ID() (MySQL/MariaDB, always the auto-increment column). The selector must therefore
    // name the declared identity column; otherwise the requested column and the returned value diverge.
    private IPropertyMetadata ResolveIdentityProperty(LambdaExpression keySelector, string parameterName)
    {
        var property = ResolveProperty(keySelector, parameterName);

        if (!property.IsIdentity)
            throw new InvalidOperationException(
                $"Property {property.PropertyInfo.Name} of {typeof(TEntity)} is not declared as database-generated. "
                + $"Mark it with [DatabaseGenerated(DatabaseGeneratedOption.Identity)] or .Identity() before using ReturningIdentity.");

        return property;
    }

    // The key column is resolved from metadata: an explicit [Key]/.Key() wins, otherwise the Id/<Type>Id
    // convention. A composite key cannot be addressed without a selector, so it is rejected.
    private IPropertyMetadata ResolveKeyProperty()
    {
        IPropertyMetadata? key = null;

        foreach (var property in _metadata.Properties)
        {
            if (!property.IsKey)
                continue;

            if (key is not null)
                throw new NotSupportedException(
                    $"Entity {typeof(TEntity)} declares more than one key; project the key column explicitly, e.g. Returning(x => x.Id).");

            key = property;
        }

        return key
            ?? throw new InvalidOperationException(
                $"Entity {typeof(TEntity)} has no key property. Mark one with [Key]/.Key() or use ReturningKey on a keyed entity.");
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
            // A base-declared member is reflected differently depending on the type it was read through:
            // the mapped metadata holds the PropertyInfo reflected on the concrete entity type, while a
            // selector typed as the entity yields the declaration reflected on the base type, so reference
            // equality misses it. The member's canonical identity is its declaring type plus metadata
            // token; ReflectedType is deliberately not part of it.
            if (SameMember(candidate.PropertyInfo, property))
                return candidate;
        }

        return null;
    }

    private static bool SameMember(PropertyInfo left, PropertyInfo right)
        => MemberInfoExtensions.SameProperty(left, right);

    /// <summary>Builds the insert command for use as a side-effecting step of a batch.</summary>
    /// <returns>The insert command.</returns>
    internal MutationCommand BuildBatchCommand()
    {
        ValidateFilters();
        return BuildCommand(null);
    }

    /// <summary>Builds the command for a <see cref="Returning()"/> terminal. Internal so the returning builder can reach the parent's state.</summary>
    /// <param name="returningColumns">The mapped columns to return through <c>RETURNING</c>/<c>OUTPUT</c>.</param>
    /// <param name="outputInto">The <c>OUTPUT ... INTO</c> target, or <see langword="null"/>.</param>
    /// <returns>The insert command carrying the returned columns.</returns>
    internal InsertCommand BuildReturningCommand(IReadOnlyList<IPropertyMetadata> returningColumns, OutputIntoClause? outputInto = null)
        => BuildCommand(null, returningColumns, outputInto);

    internal InsertCommand BuildConflictSelectCommand(
        IReadOnlyList<IPropertyMetadata> returningColumns,
        InsertConflictSelect conflict)
    {
        // Insert validation covers incoming rows only; it cannot establish visibility of the
        // existing row returned by DO SELECT. Refuse the operation rather than leaking that row.
        if (QueryFilterResolver.GetFilters(typeof(TEntity), QueryFilterScope.None, _dataContext).Count != 0)
            throw new NotSupportedException("ON CONFLICT DO SELECT cannot return conflict rows for a target with global query filters.");

        return BuildCommand(null, returningColumns, conflict: conflict);
    }

    internal IReadOnlyList<IPropertyMetadata> ResolveConflictColumns(LambdaExpression keys)
    {
        var (columns, _, _) = InsertReturningBuilder<TEntity, TEntity>.ParseProjection(keys, _metadata.Properties, FindProperty);
        return columns;
    }

    /// <summary>Builds the command for an <c>OUTPUT ... INTO</c>-only terminal: the rows are written into the target and nothing is returned to the client.</summary>
    /// <param name="outputInto">The output-into target (an existing table or a table variable) carrying the mapped output columns.</param>
    /// <returns>The insert command carrying the output-into target.</returns>
    internal InsertCommand BuildOutputIntoCommand(OutputIntoClause outputInto)
        => BuildCommand(null, null, outputInto);

    /// <summary>Builds the command carrying a single generated column for the identity/key terminals.</summary>
    /// <param name="identityColumn">The identity/key column to return.</param>
    /// <returns>The insert command carrying the column.</returns>
    internal InsertCommand BuildIdentityCommand(IPropertyMetadata identityColumn)
        => BuildCommand(identityColumn);

    private ColumnAccumulator GetOrAddColumn(IPropertyMetadata property)
    {
        foreach (var column in _columns)
        {
            if (column.Property.PropertyInfo == property.PropertyInfo)
                return column;
        }

        var accumulator = new ColumnAccumulator { Property = property };
        _columns.Add(accumulator);
        return accumulator;
    }

    /// <summary>
    /// Resolves the shard scope from the entity values: every row of one insert must target the same shard.
    /// </summary>
    private void ResolveShardScope(IReadOnlyList<TEntity> entities)
    {
        if (_mappingVariant != MappingVariant.Default)
            return;

        if (_dataContext is not DataContext dataContext || dataContext.EntityVariantResolver is not IShardRouter router)
            return;

        if (!router.IsSharded(typeof(TEntity)))
            return;

        MappingVariant? resolved = null;
        for (var index = 0; index < entities.Count; index++)
        {
            var entity = entities[index];
            if (entity is null)
                throw new ArgumentException($"Entity at index {index} is null.", nameof(entities));

            var scope = router.Resolve(typeof(TEntity), entity);
            if (resolved is null)
            {
                resolved = scope;
                continue;
            }

            if (resolved.Value != scope)
            {
                throw new InvalidOperationException(
                    $"Insert rows target different buckets ('{resolved.Value.Key}' and '{scope.Key}'). " +
                    "One INSERT writes one bucket's table; group the rows by bucket and insert each group separately, " +
                    "or use ValuesAcrossBuckets(...).InsertAcrossBuckets(...) to insert the mixed rows in one call.");
            }
        }

        _mappingVariant = resolved ?? MappingVariant.Default;
    }

    /// <summary>
    /// Rejects a sharded insert whose scope was never resolved, for example a column-only insert.
    /// </summary>
    private void EnsureShardScopeResolved()
    {
        if (_mappingVariant != MappingVariant.Default)
            return;

        if (_dataContext is not DataContext dataContext || dataContext.EntityVariantResolver is not IShardRouter router)
            return;

        if (!router.IsSharded(typeof(TEntity)))
            return;

        throw new InvalidOperationException(
            $"Entity '{typeof(TEntity)}' is sharded. Insert entity values, call WithShardKey(...), or pass a variant to CreateInsertBuilder(...).");
    }

    private InsertCommand BuildCommand(IPropertyMetadata? identityColumn, IReadOnlyList<IPropertyMetadata>? returningColumns = null, OutputIntoClause? outputInto = null, InsertConflictSelect? conflict = null)
    {
        if (_acrossBucketGroups is not null)
            throw new InvalidOperationException(
                "This builder holds rows for several buckets (ValuesAcrossBuckets): one INSERT writes one bucket. " +
                "Use InsertAcrossBuckets or InsertAcrossBucketsAsync to execute it.");

        ReadPendingEntityValues();
        EnsureShardScopeResolved();

        if (_onConflictDoNothing)
        {
            if (conflict is not null)
                throw new NotSupportedException("ON CONFLICT DO NOTHING cannot be combined with ON CONFLICT DO SELECT.");

            // Only use the exact trailing clause. INSERT OR IGNORE / INSERT IGNORE
            // can suppress errors other than uniqueness conflicts.
            if (_dataContext is not DataContext { Dialect: { SupportsOnConflictDoNothing: true, SupportsInsertIgnore: false } })
                throw new NotSupportedException("ON CONFLICT DO NOTHING on InsertBuilder requires a dialect using the trailing conflict clause.");
        }

        if (_source is not null)
            return new InsertCommand(typeof(TEntity), _metadata.TableName!, _metadata.IsTableNameAuto, [], 1, identityColumn, returningColumns, _source, _selectColumns, ignoreConflicts: _onConflictDoNothing, outputInto: outputInto) { MappingVariant = _mappingVariant, ConflictSelect = conflict };

        if (_columns.Count == 0 && _dynamicColumns is null)
        {
            // No writable column means the row is defined entirely by column defaults, so an insert
            // with no values is an all-defaults row rather than a builder that forgot its values.
            if (HasWritableColumns())
                throw new InvalidOperationException("No values were specified for the insert.");

            return new InsertCommand(typeof(TEntity), _metadata.TableName!, _metadata.IsTableNameAuto, [], 1, identityColumn, returningColumns, ignoreConflicts: _onConflictDoNothing, outputInto: outputInto) { MappingVariant = _mappingVariant, ConflictSelect = conflict };
        }

        foreach (var column in _columns)
        {
            if (column.Values.Count != _rowCount)
                throw new BuildSqlCommandException($"Column {column.Property.PropertyInfo.Name} has {column.Values.Count} values but the insert writes {_rowCount} row(s).");
        }

        var columns = new InsertColumn[_columns.Count];
        for (var i = 0; i < columns.Length; i++)
            columns[i] = new InsertColumn(_columns[i].Property, _columns[i].Values);

        return new InsertCommand(typeof(TEntity), _metadata.TableName!, _metadata.IsTableNameAuto, columns, _rowCount, identityColumn, returningColumns, ignoreConflicts: _onConflictDoNothing, outputInto: outputInto, dynamicColumns: _dynamicColumns) { MappingVariant = _mappingVariant, ConflictSelect = conflict };
    }

    private bool HasWritableColumns()
    {
        foreach (var property in _metadata.Properties)
        {
            if (!property.IsIdentity && !property.IsComputed)
                return true;
        }

        return false;
    }

    private IMutationExecutor RequireExecutor()
    {
        if (_dataContext is IMutationExecutor executor)
            return executor;

        throw new NotSupportedException(
            $"{_dataContext.GetType().Name} does not support data modification. Use a database-backed context (SQLite, PostgreSQL, SQL Server, MySQL, MariaDB or ClickHouse); the in-memory provider is read-only.");
    }

    /// <summary>Converts a boxed identity value to <typeparamref name="TKey"/>, tolerating <see langword="null"/>.</summary>
    /// <typeparam name="TKey">The target CLR type.</typeparam>
    /// <param name="value">The boxed provider value.</param>
    /// <returns>The converted value.</returns>
    internal static TKey ConvertIdentity<TKey>(object? value)
    {
        if (value is TKey key)
            return key;

        if (value is null or DBNull)
            return default!;

        // #559 B-02: the identity result converts through the same canonical scalar
        // converter as plan-program scalar reads, not an ad-hoc ChangeType site.
        return (TKey)RawValueConverter.ConvertTo(value, typeof(TKey))!;
    }

    private sealed class ColumnAccumulator
    {
        public required IPropertyMetadata Property { get; init; }
        public List<InsertValue> Values { get; } = [];
    }

    // The written columns and the row-value matrix validated against the target filters. Built lazily
    // so a chain of Value/Values(column, ...) calls does not rebuild it on every call.
    private sealed class ColumnValidationSnapshot(IReadOnlyList<IPropertyMetadata> columns, IReadOnlyList<object?[]> rows)
    {
        public static readonly ColumnValidationSnapshot Empty = new([], []);

        public IReadOnlyList<IPropertyMetadata> Columns { get; } = columns;

        public IReadOnlyList<object?[]> Rows { get; } = rows;
    }
}
