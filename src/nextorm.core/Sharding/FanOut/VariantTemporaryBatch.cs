using System.Linq.Expressions;

namespace NextORM.Core;

// One logical temporary table per variant. The callback is replayed by the batch, never by callers.
// The generated physical identifier is shared by typed steps and is not exposed to Raw.
internal sealed class VariantTemporaryBatch(DataContext context, MappingVariant variant)
{
    private readonly string _physicalName = TempTableExtensions.NextTempTableName();
    private string? _logicalName;
    private bool _dropped;

    internal List<BatchStepSpec> Steps { get; } = new();
    internal List<Func<IBatchExecutor, BatchPlan, int, IBatchResultMaterializer>> Results { get; } = new();
    public MappingVariant Variant { get; } = variant;

    public EntityBuilder<TEntity> From<TEntity>() =>
        new EntityBuilder<TEntity>(context).CopyWithMappingVariant(Variant);

    public void Create<TEntity>(string logicalName, QueryCommand<TEntity> source)
    {
        ArgumentException.ThrowIfNullOrEmpty(logicalName);
        if (_logicalName is not null)
            throw new InvalidOperationException("The variant batch supports one managed temporary table.");

        _logicalName = logicalName;
        Steps.Add(BatchStepSpec.ForCreateTableAs(
            new CreateTableAsCommand(typeof(TEntity), _physicalName, true, source, new CreateTableOptions())));
    }

    public void Raw(string sql)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        Steps.Add(BatchStepSpec.ForRaw(sql));
    }

    public void Update<TEntity, TValue>(string logicalName, Expression<Func<TEntity, TValue>> column,
        TValue value, Expression<Func<TEntity, bool>> predicate)
    {
        var target = Temporary<TEntity>(logicalName);
        if (column.Body is not MemberExpression { Expression: ParameterExpression } member)
            throw new ArgumentException("Select a direct mapped column.", nameof(column));

        var metadata = context.EntityMetadataProvider.GetMetadata(typeof(TEntity), Variant);
        var property = metadata.Properties.Single(p => p.PropertyInfo == member.Member);
        var command = new UpdateCommand(typeof(TEntity), _physicalName, false,
            [UpdateAssignment.FromConstant(property, value)], target.Where(predicate).Select(row => row), null)
        {
            MappingVariant = Variant,
            HasManagedTemporaryTarget = true
        };
        Steps.Add(BatchStepSpec.ForMutation(command));
    }

    public void Read<TEntity, TResult>(string logicalName, Expression<Func<TEntity, TResult>> projection)
    {
        Steps.Add(BatchStepSpec.ForResult(Temporary<TEntity>(logicalName).Select(projection)));
        Results.Add(static (executor, plan, index) =>
            new BatchResultMaterializer<TResult>(executor.BuildBatchMapper<TResult>(plan, index)));
    }

    public void Drop(string logicalName)
    {
        RequireTable(logicalName);
        Steps.Add(BatchStepSpec.ForRaw(SqlMutationBuilder.MakeDropTableIfExists(
            context.Dialect, true, _physicalName)));
        _dropped = true;
    }

    internal void RequireComplete()
    {
        if (!_dropped || Results.Count == 0)
            throw new InvalidOperationException("Each variant must read and drop its managed temporary table.");
    }

    private EntityBuilder<TEntity> Temporary<TEntity>(string logicalName)
    {
        RequireTable(logicalName);
        return new EntityBuilder<TEntity>(context, _physicalName).CopyWithMappingVariant(Variant);
    }

    private void RequireTable(string logicalName)
    {
        if (_logicalName is null || _logicalName != logicalName || _dropped)
            throw new InvalidOperationException("The logical temporary table is not active in this variant.");
    }
}
