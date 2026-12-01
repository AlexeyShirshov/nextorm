namespace NextORM.Core;

internal sealed class VariantBatchGroup(IConnectionManager manager)
{
    public IConnectionManager Manager { get; } = manager;
    public List<BatchStepSpec> Steps { get; } = new();
    public List<Func<IBatchExecutor, BatchPlan, int, IBatchResultMaterializer>> Factories { get; } = new();
    public List<int> ResultPositions { get; } = new();

    public void Add(VariantTemporaryBatch fragment, int resultOffset)
    {
        Steps.AddRange(fragment.Steps);
        Factories.AddRange(fragment.Results);
        for (var i = 0; i < fragment.Results.Count; i++)
            ResultPositions.Add(resultOffset + i);
    }
}
