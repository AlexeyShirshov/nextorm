using System.Globalization;

namespace NextORM.Core;

/// <summary>Shared bucket grouping and execution policy for both shard-query facades.</summary>
internal static class ShardQueryExecution
{
    internal static EntityBuilder<TEntity> Scoped<TEntity>(EntityBuilder<TEntity> source, int bucket)
        => source.CopyWithMappingVariant(new MappingVariant(bucket.ToString(CultureInfo.InvariantCulture)));

    internal static TResult[] RunEach<TEntity, TResult>(
        EntityBuilder<TEntity> source,
        IReadOnlyList<int> buckets,
        IReadOnlyDictionary<int, string> bucketOwners,
        int? parallelism,
        Func<EntityBuilder<TEntity>, TResult> run,
        Func<List<(int Bucket, int Position)>, TResult[], bool>? tryRunGroup = null)
    {
        var results = new TResult[buckets.Count];
        var groups = BucketsByShard(buckets, bucketOwners);
        var options = new ParallelOptions { MaxDegreeOfParallelism = DegreeOfParallelism(parallelism, groups.Count) };
        Parallel.ForEach(groups, options, group =>
        {
            if (tryRunGroup?.Invoke(group, results) == true)
                return;

            foreach (var (bucket, position) in group)
                results[position] = run(Scoped(source, bucket));
        });

        return results;
    }

    internal static async Task RunEachAsync<TEntity, TResult>(
        EntityBuilder<TEntity> source,
        IReadOnlyList<int> buckets,
        IReadOnlyDictionary<int, string> bucketOwners,
        int? parallelism,
        Func<EntityBuilder<TEntity>, CancellationToken, Task<TResult>> run,
        Action<int, TResult> store,
        CancellationToken cancellationToken,
        Func<List<(int Bucket, int Position)>, CancellationToken, Task<bool>>? tryRunGroup = null)
    {
        var groups = BucketsByShard(buckets, bucketOwners);
        using var gate = new SemaphoreSlim(DegreeOfParallelism(parallelism, groups.Count));
        var tasks = new List<Task>(groups.Count);
        foreach (var group in groups)
        {
            tasks.Add(Task.Run(async () =>
            {
                await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    if (tryRunGroup is not null && await tryRunGroup(group, cancellationToken).ConfigureAwait(false))
                        return;

                    foreach (var (bucket, position) in group)
                    {
                        var value = await run(Scoped(source, bucket), cancellationToken).ConfigureAwait(false);
                        store(position, value);
                    }
                }
                finally
                {
                    gate.Release();
                }
            }, cancellationToken));
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    internal static List<TResult>[] Materialize<TEntity, TResult>(
        EntityBuilder<TEntity> source, IReadOnlyList<int> buckets, IReadOnlyDictionary<int, string> bucketOwners,
        int? parallelism, Func<EntityBuilder<TEntity>, QueryCommand<TResult>> build,
        Func<EntityBuilder<TEntity>, List<TResult>> run)
        => RunEach(source, buckets, bucketOwners, parallelism, run, (group, results) =>
        {
            if (PrepareBatch(source, group, build, CancellationToken.None) is not { } batch)
                return false;

            var sets = batch.Executor.ExecuteBatchResults(batch.Plan, batch.Materializers);
            StoreResults(group, results, sets);
            return true;
        });

    internal static async Task<List<TResult>[]> MaterializeAsync<TEntity, TResult>(
        EntityBuilder<TEntity> source, IReadOnlyList<int> buckets, IReadOnlyDictionary<int, string> bucketOwners,
        int? parallelism, Func<EntityBuilder<TEntity>, QueryCommand<TResult>> build,
        Func<EntityBuilder<TEntity>, CancellationToken, Task<List<TResult>>> run, CancellationToken cancellationToken)
    {
        var results = new List<TResult>[buckets.Count];
        await RunEachAsync(source, buckets, bucketOwners, parallelism, run, (position, rows) => results[position] = rows,
            cancellationToken, async (group, token) =>
            {
                token.ThrowIfCancellationRequested();
                if (PrepareBatch(source, group, build, token) is not { } batch)
                    return false;

                var sets = await batch.Executor.ExecuteBatchResultsAsync(batch.Plan, batch.Materializers, token).ConfigureAwait(false);
                StoreResults(group, results, sets);
                return true;
            }).ConfigureAwait(false);
        return results;
    }

    private static (IBatchExecutor Executor, BatchPlan Plan, IBatchResultMaterializer[] Materializers)? PrepareBatch<TEntity, TResult>(
        EntityBuilder<TEntity> source, List<(int Bucket, int Position)> group,
        Func<EntityBuilder<TEntity>, QueryCommand<TResult>> build, CancellationToken cancellationToken)
    {
        if (group.Count < 2 || source.DataProvider is not DataContext { CanBatchShardReads: true } context ||
            source.JoinIntos is { Count: > 0 } || source.LoadSpecs is { Count: > 0 })
            return null;

        var steps = new BatchStepSpec[group.Count];
        for (var i = 0; i < steps.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            steps[i] = BatchStepSpec.ForResult(build(Scoped(source, group[i].Bucket)));
        }

        if (context.TryRenderShardReadBatch(steps, cancellationToken) is not { } plan)
            return null;

        var executor = (IBatchExecutor)context;
        var materializers = new IBatchResultMaterializer[steps.Length];
        for (var i = 0; i < materializers.Length; i++)
            materializers[i] = new BatchResultMaterializer<TResult>(executor.BuildBatchMapper<TResult>(plan, i));

        return (executor, plan, materializers);
    }

    private static void StoreResults<TResult>(List<(int Bucket, int Position)> group, List<TResult>[] results, BatchResult sets)
    {
        foreach (var (_, position) in group)
            results[position] = (List<TResult>)sets.Read<TResult>();
    }

    internal static int DegreeOfParallelism(int? parallelism, int shardCount)
        => Math.Clamp(parallelism ?? shardCount, 1, Math.Max(1, shardCount));

    private static List<List<(int Bucket, int Position)>> BucketsByShard(
        IReadOnlyList<int> buckets,
        IReadOnlyDictionary<int, string> bucketOwners)
    {
        var groups = new List<List<(int Bucket, int Position)>>();
        var shardIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var position = 0; position < buckets.Count; position++)
        {
            var bucket = buckets[position];
            var shardId = bucketOwners[bucket];
            if (!shardIndex.TryGetValue(shardId, out var groupIndex))
            {
                groupIndex = groups.Count;
                shardIndex.Add(shardId, groupIndex);
                groups.Add([]);
            }

            groups[groupIndex].Add((bucket, position));
        }

        return groups;
    }
}
