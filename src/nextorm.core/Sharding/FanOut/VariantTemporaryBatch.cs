using System.Data;
using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>Declares the ordered statements for one variant in a variant batch.</summary>
public sealed class VariantTemporaryBatch
{
    private readonly DataContext _context;
    private string? _physicalName;
    private string? _logicalName;
    private CreateTempViewCommand? _view;
    private CreateTableAsCommand? _table;
    private QueryCommand? _nestedTableRead;
    private bool _dropped;

    internal List<BatchStepSpec> Steps { get; } = new();
    internal List<Func<IBatchExecutor, BatchPlan, int, IBatchResultMaterializer>> Results { get; } = new();
    internal DataContext Context => _context;
    internal VariantTemporaryBatch(DataContext context, MappingVariant variant)
    {
        _context = context;
        Variant = variant;
    }

    /// <summary>Gets the mapping variant for this invocation of the batch declaration.</summary>
    public MappingVariant Variant { get; }

    /// <summary>Starts an entity query scoped to this variant.</summary>
    /// <typeparam name="TEntity">The mapped entity type.</typeparam>
    /// <returns>The scoped query builder.</returns>
    public EntityBuilder<TEntity> From<TEntity>() =>
        _context.From<TEntity>().CopyWithMappingVariant(Variant);

    /// <summary>Creates and fills a managed temporary table from a query.</summary>
    /// <typeparam name="TEntity">The table row type.</typeparam>
    /// <param name="logicalName">The name used by the typed table operations.</param>
    /// <param name="source">The population query from this variant.</param>
    public void Create<TEntity>(string logicalName, QueryCommand<TEntity> source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var physicalName = RegisterTemporary(logicalName);
        _table = new CreateTableAsCommand(typeof(TEntity), physicalName, true, source, new CreateTableOptions());
        Steps.Add(BatchStepSpec.ForCreateTableAs(_table));
    }

    /// <summary>Creates a managed temporary view scoped to this variant.</summary>
    /// <typeparam name="TEntity">The view row type.</typeparam>
    /// <param name="logicalName">The name to use with <see cref="Read{TEntity,TResult}"/> and <see cref="Drop"/>.</param>
    /// <param name="source">The defining query in this variant, without bound parameters.</param>
    public void CreateView<TEntity>(string logicalName, QueryCommand<TEntity> source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (_context.Dialect is not SqlDialectBase { SupportsTempViews: true })
            throw new NotSupportedException("The variant batch provider does not support temporary views.");

        var view = new CreateTempViewCommand(typeof(TEntity), RegisterTemporary(logicalName), source)
        {
            HasExplicitLifetime = true
        };
        _view = view;
        Steps.Add(BatchStepSpec.ForMutation(view));
    }

    private string RegisterTemporary(string logicalName)
    {
        ArgumentException.ThrowIfNullOrEmpty(logicalName);
        if (_logicalName is not null)
            throw new InvalidOperationException("The variant batch supports one managed temporary object.");
        _logicalName = logicalName;
        return _physicalName = TempTableExtensions.NextTempTableName();
    }

    /// <summary>Adds verbatim SQL that does not return a result set.</summary>
    /// <param name="sql">The SQL to execute without rewriting or parameter binding.</param>
    public void Raw(string sql)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        Steps.Add(BatchStepSpec.ForRaw(sql));
    }

    /// <summary>
    /// Adds verbatim SQL that does not return a result set and binds <paramref name="parameters"/>
    /// by name, exactly as <c>ExecuteRaw</c> does for the provider: the caller writes the named
    /// placeholders in <paramref name="sql"/> and passes each value separately. The SQL text is not
    /// rewritten, parsed or substituted. Only <see cref="ParameterDirection.Input"/> parameters are
    /// accepted. Names must be unique within the one physical batch a connection group executes
    /// under the provider's binding rules (SQL Server and PostgreSQL compare case-insensitively
    /// after stripping one prefix character; SQLite keeps a written prefix and compares
    /// case-sensitively): variants sharing a connection must use disjoint parameter names, while
    /// the same name in a different physical batch is fine. Each <c>configure</c> call captures its
    /// own variant's values.
    /// </summary>
    /// <param name="sql">The SQL to execute verbatim, with the caller's named placeholders.</param>
    /// <param name="parameters">The input parameters referenced by name in <paramref name="sql"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="sql"/> is <see langword="null"/>, empty or whitespace; a parameter name is empty, reserved or duplicated in the list; or a non-input direction is supplied.</exception>
    public void Raw(string sql, params IReadOnlyList<ProcedureParameter> parameters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(parameters);
        Steps.Add(BatchStepSpec.ForRaw(sql, parameters, _context.Dialect));
    }

    /// <summary>Updates a column in this variant's managed temporary table.</summary>
    /// <typeparam name="TEntity">The table row type.</typeparam>
    /// <typeparam name="TValue">The column type.</typeparam>
    /// <param name="logicalName">The managed table name.</param>
    /// <param name="column">A direct mapped column.</param>
    /// <param name="value">The replacement value.</param>
    /// <param name="predicate">The rows to update.</param>
    public void Update<TEntity, TValue>(string logicalName, Expression<Func<TEntity, TValue>> column,
        TValue value, Expression<Func<TEntity, bool>> predicate)
    {
        var target = Temporary<TEntity>(logicalName);
        if (_view is not null)
            throw new NotSupportedException("Managed temporary views are read-only.");
        if (column.Body is not MemberExpression { Expression: ParameterExpression } member)
            throw new ArgumentException("Select a direct mapped column.", nameof(column));

        var metadata = _context.EntityMetadataProvider.GetMetadata(typeof(TEntity), Variant);
        var property = metadata.Properties.Single(p => p.PropertyInfo == member.Member);
        var command = new UpdateCommand(typeof(TEntity), _physicalName!, false,
            [UpdateAssignment.FromConstant(property, value)], target.Where(predicate).Select(row => row), null)
        {
            MappingVariant = Variant,
            HasManagedTemporaryTarget = true
        };
        Steps.Add(BatchStepSpec.ForMutation(command));
    }

    /// <summary>Adds a result set from this variant's managed temporary table or view.</summary>
    /// <typeparam name="TEntity">The row type.</typeparam>
    /// <typeparam name="TResult">The result row type.</typeparam>
    /// <param name="logicalName">The managed table name.</param>
    /// <param name="projection">The columns to return.</param>
    public void Read<TEntity, TResult>(string logicalName, Expression<Func<TEntity, TResult>> projection)
        => AddQuery(Temporary<TEntity>(logicalName).Select(projection));

    /// <summary>Adds a result set from a derived SELECT over this variant's managed temporary table.</summary>
    /// <typeparam name="TEntity">The row type of the query passed to <see cref="Create{TEntity}"/>.</typeparam>
    /// <typeparam name="TIntermediate">The derived SELECT's row type.</typeparam>
    /// <typeparam name="TResult">The result row type.</typeparam>
    /// <param name="logicalName">The active managed table name.</param>
    /// <param name="innerProjection">The columns to select from the temporary table.</param>
    /// <param name="outerProjection">The columns to select from the derived query.</param>
    /// <remarks>In a PostgreSQL variant batch, declare this read after the result of an
    /// UPDATE FROM RETURNING CTE, between the table's creation and its drop.</remarks>
    public void ReadNested<TEntity, TIntermediate, TResult>(string logicalName,
        Expression<Func<TEntity, TIntermediate>> innerProjection,
        Expression<Func<TIntermediate, TResult>> outerProjection)
    {
        ArgumentNullException.ThrowIfNull(innerProjection);
        ArgumentNullException.ThrowIfNull(outerProjection);
        var table = Temporary<TEntity>(logicalName);
        if (_table?.EntityType != typeof(TEntity))
            throw new InvalidOperationException("Use the row type of the active managed temporary table.");
        if (_nestedTableRead is not null)
            throw new InvalidOperationException("A variant can declare only one managed nested table read.");

        var nested = table.Select(innerProjection);
        var read = _context.From(nested).CopyWithMappingVariant(Variant).Select(outerProjection);
        AddQuery(read);
        _nestedTableRead = read;
    }

    internal bool IsManagedNestedRead(QueryCommand? query)
        => query is not null && ReferenceEquals(query, _nestedTableRead);

    internal bool IsManagedCteAndNestedRead(int cteIndex)
        => cteIndex == 1 && Steps.Count == 4 && _dropped && _table is not null &&
            ReferenceEquals(Steps[0].CreateTableAs, _table) && IsManagedNestedRead(Steps[2].Query);

    /// <summary>Adds a result set from a query scoped to this variant.</summary>
    /// <typeparam name="TResult">The result row type.</typeparam>
    /// <param name="query">The query to execute.</param>
    public void AddQuery<TResult>(QueryCommand<TResult> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        Steps.Add(BatchStepSpec.ForResult(query));
        Results.Add(static (executor, plan, index) =>
            new BatchResultMaterializer<TResult>(executor.BuildBatchMapper<TResult>(plan, index)));
    }

    /// <summary>Drops this variant's managed temporary table or view at this point in the batch.</summary>
    /// <param name="logicalName">The managed object name.</param>
    public void Drop(string logicalName)
    {
        RequireTable(logicalName);
        var sql = _view is { } view ? _context.BuildDropTempViewSql(view)
            : SqlMutationBuilder.MakeDropTableIfExists(_context.Dialect, true, _physicalName!);
        Steps.Add(BatchStepSpec.ForRaw(sql));
        _dropped = true;
    }

    internal void RequireComplete()
    {
        if (Results.Count == 0 || (_logicalName is not null && !_dropped))
            throw new InvalidOperationException("Each variant must return a result and drop any managed temporary object it creates.");
        if (_nestedTableRead is not null && (!IsManagedCteAndNestedRead(1) || Steps[1].Query is null))
            throw new NotSupportedException("Declare Create, an UPDATE RETURNING CTE result, ReadNested, and Drop in that order.");
    }

    private EntityBuilder<TEntity> Temporary<TEntity>(string logicalName)
    {
        RequireTable(logicalName);
        return new EntityBuilder<TEntity>(_context, _physicalName!).CopyWithMappingVariant(Variant);
    }

    private void RequireTable(string logicalName)
    {
        if (_logicalName is null || _logicalName != logicalName || _dropped)
            throw new InvalidOperationException("The logical temporary table is not active in this variant.");
    }
}
