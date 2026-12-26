namespace NextORM.Core;

internal sealed class VariantBatchGroup(IConnectionManager manager)
{
    public IConnectionManager Manager { get; } = manager;
    public List<BatchStepSpec> Steps { get; } = new();
    public List<Func<IBatchExecutor, BatchPlan, int, IBatchResultMaterializer>> Factories { get; } = new();
    public List<int> ResultPositions { get; } = new();
    public List<(int VariantIndex, int Offset, int Count)> VariantSlices { get; } = new();

    public void Add(IReadOnlyList<BatchStepSpec> steps,
        IReadOnlyList<Func<IBatchExecutor, BatchPlan, int, IBatchResultMaterializer>> factories, int resultOffset, int variantIndex)
    {
        Steps.AddRange(steps);
        VariantSlices.Add((variantIndex, Factories.Count, factories.Count));
        Factories.AddRange(factories);
        for (var i = 0; i < factories.Count; i++)
            ResultPositions.Add(resultOffset + i);
    }
}
