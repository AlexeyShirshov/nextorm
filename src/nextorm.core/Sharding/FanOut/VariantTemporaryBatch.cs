using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>Declares the ordered statements for one variant in a variant batch.</summary>
public sealed class VariantTemporaryBatch
{
    private readonly DataContext _context;
    private string? _physicalName;
    private string? _logicalName;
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
        ArgumentException.ThrowIfNullOrEmpty(logicalName);
        ArgumentNullException.ThrowIfNull(source);
        if (_logicalName is not null)
            throw new InvalidOperationException("The variant batch supports one managed temporary table.");

        _logicalName = logicalName;
        _physicalName = TempTableExtensions.NextTempTableName();
        Steps.Add(BatchStepSpec.ForCreateTableAs(
            new CreateTableAsCommand(typeof(TEntity), _physicalName, true, source, new CreateTableOptions())));
    }

    /// <summary>Adds verbatim SQL that does not return a result set.</summary>
    /// <param name="sql">The SQL to execute without rewriting or parameter binding.</param>
    public void Raw(string sql)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        Steps.Add(BatchStepSpec.ForRaw(sql));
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

    /// <summary>Adds a result set from this variant's managed temporary table.</summary>
    /// <typeparam name="TEntity">The table row type.</typeparam>
    /// <typeparam name="TResult">The result row type.</typeparam>
    /// <param name="logicalName">The managed table name.</param>
    /// <param name="projection">The columns to return.</param>
    public void Read<TEntity, TResult>(string logicalName, Expression<Func<TEntity, TResult>> projection)
        => AddQuery(Temporary<TEntity>(logicalName).Select(projection));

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

    /// <summary>Drops this variant's managed temporary table at this point in the batch.</summary>
    /// <param name="logicalName">The managed table name.</param>
    public void Drop(string logicalName)
    {
        RequireTable(logicalName);
        Steps.Add(BatchStepSpec.ForRaw(SqlMutationBuilder.MakeDropTableIfExists(
            _context.Dialect, true, _physicalName!)));
        _dropped = true;
    }

    internal void RequireComplete()
    {
        if (Results.Count == 0 || (_logicalName is not null && !_dropped))
            throw new InvalidOperationException("Each variant must return a result and drop any managed temporary table it creates.");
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
