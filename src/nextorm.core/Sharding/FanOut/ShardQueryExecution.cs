using System.Globalization;

namespace NextORM.Core;

/// <summary>Shared bucket grouping and execution policy for both shard-query facades.</summary>
internal static class ShardQueryExecution
{
    internal static (DataContext Context, EntityBuilderExtensions.PreparedEntityList<TEntity>[] Lists, EntityAccessRequirements.Grant Grant)?
        PrepareAuthorizedEntityLists<TEntity>(EntityBuilder<TEntity> source, IReadOnlyList<int> buckets,
            CancellationToken cancellationToken)
    {
        if (source.DataProvider is not DataContext { HasEntityAccessPolicy: true } context)
            return null;
        var requirements = new List<EntityAccessRequirements?>();
        var lists = new EntityBuilderExtensions.PreparedEntityList<TEntity>[buckets.Count];
        for (var i = 0; i < lists.Length; i++)
            lists[i] = EntityBuilderExtensions.PrepareEntityList(Scoped(source, buckets[i]), context, requirements, cancellationToken);
        return (context, lists, context.PreflightAccess(requirements));
    }

    internal static List<TEntity>[] MaterializeEntities<TEntity>(EntityBuilder<TEntity> source, IReadOnlyList<int> buckets,
        IReadOnlyDictionary<int, string> bucketOwners, int? parallelism)
    {
        if (PrepareAuthorizedEntityLists(source, buckets, CancellationToken.None) is not { } authorized)
            return Materialize(source, buckets, bucketOwners, parallelism, static query => query.ToParentCommand(),
                static query => query.ToList());

        var rows = new List<TEntity>[buckets.Count];
        var groups = BucketsByShard(buckets, bucketOwners);
        Parallel.ForEach(groups, new ParallelOptions { MaxDegreeOfParallelism = DegreeOfParallelism(parallelism, groups.Count) }, group =>
        {
            foreach (var (_, position) in group)
                rows[position] = authorized.Lists[position].Read(authorized.Context, authorized.Grant, []);
        });
        return rows;
    }

    internal static async Task<List<TEntity>[]> MaterializeEntitiesAsync<TEntity>(EntityBuilder<TEntity> source, IReadOnlyList<int> buckets,
        IReadOnlyDictionary<int, string> bucketOwners, int? parallelism, CancellationToken cancellationToken)
    {
        if (PrepareAuthorizedEntityLists(source, buckets, cancellationToken) is not { } authorized)
            return await MaterializeAsync(source, buckets, bucketOwners, parallelism, static query => query.ToParentCommand(),
                static (query, token) => query.ToListAsync(token), cancellationToken).ConfigureAwait(false);

        var rows = new List<TEntity>[buckets.Count];
        var groups = BucketsByShard(buckets, bucketOwners);
        await Parallel.ForEachAsync(groups, new ParallelOptions
        {
            MaxDegreeOfParallelism = DegreeOfParallelism(parallelism, groups.Count), CancellationToken = cancellationToken
        }, async (group, token) =>
        {
            foreach (var (_, position) in group)
                rows[position] = await authorized.Lists[position].ReadAsync(authorized.Context, authorized.Grant, [], token).ConfigureAwait(false);
        }).ConfigureAwait(false);
        return rows;
    }

    internal static TResult[] RunTerminal<TEntity, TResult>(EntityBuilder<TEntity> source, IReadOnlyList<int> buckets,
        IReadOnlyDictionary<int, string> bucketOwners, int? parallelism,
        Func<EntityBuilder<TEntity>, TResult> run,
        Func<DataContext, EntityBuilder<TEntity>, IPreparedQueryCommand<TResult>> prepare,
        Func<DataContext, IPreparedQueryCommand<TResult>, EntityAccessRequirements.Grant, TResult> execute)
    {
        if (source.DataProvider is not DataContext { HasEntityAccessPolicy: true } context)
            return RunEach(source, buckets, bucketOwners, parallelism, run);

        var plans = new IPreparedQueryCommand<TResult>[buckets.Count];
        for (var i = 0; i < plans.Length; i++)
            plans[i] = prepare(context, Scoped(source, buckets[i]));
        var grant = context.PreflightPrepared(plans);
        var results = new TResult[buckets.Count];
        var groups = BucketsByShard(buckets, bucketOwners);
        Parallel.ForEach(groups, new ParallelOptions
        {
            MaxDegreeOfParallelism = DegreeOfParallelism(parallelism, groups.Count)
        }, group =>
        {
            foreach (var (_, position) in group)
                results[position] = execute(context, plans[position], grant);
        });
        return results;
    }

    // Builds the per-bucket count command shape for a prepared handle and detaches it from the
    // preparing context before the handle retains it: the stored template must not reference the
    // origin context (the executing context is bound by the per-invocation clone).
    internal static QueryCommand<int> DetachCountTemplate<TEntity>(EntityBuilder<TEntity> scoped)
    {
        var command = scoped.SelectParent(static _ => SqlFunctions.Sql.count());
        command.SingleRow = true;
        command.DataContext = null;
        return command;
    }

    // Builds the per-bucket EXISTS subquery shape for a prepared handle and detaches it from the
    // preparing context before the handle retains it, mirroring DetachCountTemplate. Only the
    // inner subquery command is stored: the EXISTS outer command is built fresh on the executing
    // context per invocation (exactly like the ordinary scoped Any builds it per call), because
    // preparation of the inner subquery requires a bound context while the stored template must
    // not retain the preparing one.
    internal static QueryCommand DetachAnyTemplate<TEntity>(EntityBuilder<TEntity> scoped)
    {
        var cmd = scoped.ToParentCommand();
        cmd.IgnoreColumns = true;
        cmd.DataContext = null;
        return cmd;
    }

    // Builds the per-bucket First command shape for a prepared handle and detaches it from the
    // preparing context before the handle retains it, mirroring the ordinary cardinality
    // preparation of QueryCommand.First (at most one row requested).
    internal static QueryCommand<TEntity> DetachFirstTemplate<TEntity>(EntityBuilder<TEntity> scoped)
    {
        var command = scoped.ToParentCommand();
        command.Paging.Limit = command.Paging.Limit > 0 ? Math.Min(command.Paging.Limit, 1) : 1;
        command.SingleRow = true;
        command.DataContext = null;
        return command;
    }

    // Builds the per-bucket Single command shape for a prepared handle and detaches it from the
    // preparing context before the handle retains it, mirroring the ordinary cardinality
    // preparation of QueryCommand.Single (at most two rows requested, enough to tell zero, one
    // and more than one apart at execution time).
    internal static QueryCommand<TEntity> DetachSingleTemplate<TEntity>(EntityBuilder<TEntity> scoped)
    {
        var command = scoped.ToParentCommand();
        command.Paging.Limit = command.Paging.Limit > 0 ? Math.Min(command.Paging.Limit, 2) : 2;
        command.DataContext = null;
        return command;
    }

    internal static IPreparedQueryCommand<int> PrepareCount<TEntity>(DataContext context, EntityBuilder<TEntity> builder)
    {
        var command = builder.SelectParent(static _ => SqlFunctions.Sql.count());
        command.SingleRow = true;
        return context.PrepareTerminal(command, CancellationToken.None, null);
    }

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
                    // WaitAsync can still grant the slot when Release races the cancellation, so a
                    // queued group must re-check the token before any work starts.
                    cancellationToken.ThrowIfCancellationRequested();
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
    {
        if (PrepareAuthorized(source, buckets, build, CancellationToken.None) is { } authorized)
        {
            var results = new List<TResult>[buckets.Count];
            var groups = BucketsByShard(buckets, bucketOwners);
            Parallel.ForEach(groups, new ParallelOptions
            {
                MaxDegreeOfParallelism = DegreeOfParallelism(parallelism, groups.Count)
            }, group =>
            {
                foreach (var (_, position) in group)
                    results[position] = authorized.Context.ReadAuthorizedList(authorized.Plans[position], authorized.Grant);
            });
            return results;
        }

        return RunEach(source, buckets, bucketOwners, parallelism, run, (group, results) =>
        {
            if (PrepareBatch(source, group, build, CancellationToken.None) is not { } batch)
                return false;

            var sets = batch.Executor.ExecuteBatchResults(batch.Plan, batch.Materializers);
            StoreResults(group, results, sets);
            return true;
        });
    }

    internal static async Task<List<TResult>[]> MaterializeAsync<TEntity, TResult>(
        EntityBuilder<TEntity> source, IReadOnlyList<int> buckets, IReadOnlyDictionary<int, string> bucketOwners,
        int? parallelism, Func<EntityBuilder<TEntity>, QueryCommand<TResult>> build,
        Func<EntityBuilder<TEntity>, CancellationToken, Task<List<TResult>>> run, CancellationToken cancellationToken)
    {
        var results = new List<TResult>[buckets.Count];
        if (PrepareAuthorized(source, buckets, build, cancellationToken) is { } authorized)
        {
            var groups = BucketsByShard(buckets, bucketOwners);
            await Parallel.ForEachAsync(groups, new ParallelOptions
            {
                MaxDegreeOfParallelism = DegreeOfParallelism(parallelism, groups.Count),
                CancellationToken = cancellationToken
            }, async (group, token) =>
            {
                foreach (var (_, position) in group)
                    results[position] = await authorized.Context.ReadAuthorizedListAsync(
                        authorized.Plans[position], authorized.Grant, token).ConfigureAwait(false);
            }).ConfigureAwait(false);
            return results;
        }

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

    internal static (DataContext Context, IPreparedQueryCommand<TResult>[] Plans, EntityAccessRequirements.Grant Grant)?
        PrepareAuthorized<TEntity, TResult>(EntityBuilder<TEntity> source, IReadOnlyList<int> buckets,
            Func<EntityBuilder<TEntity>, QueryCommand<TResult>> build, CancellationToken cancellationToken)
    {
        if (source.DataProvider is not DataContext { HasEntityAccessPolicy: true } context)
            return null;

        var commands = new QueryCommand<TResult>[buckets.Count];
        for (var i = 0; i < commands.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            commands[i] = build(Scoped(source, buckets[i]));
        }
        var (plans, grant) = context.PrepareAuthorizedLists(commands, cancellationToken);
        return (context, plans, grant);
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

        return context.BindVariantBatch(plan, static (executor, rendered, i) =>
            new BatchResultMaterializer<TResult>(executor.BuildBatchMapper<TResult>(rendered, i)));
    }

    private static void StoreResults<TResult>(List<(int Bucket, int Position)> group, List<TResult>[] results, BatchResult sets)
    {
        foreach (var (_, position) in group)
            results[position] = (List<TResult>)sets.Read<TResult>();
    }

    // Resolves the shard router of a context for the update fan-out entry points, with the same
    // refusal the read fan-out raises from EntityBuilder.AcrossBuckets.
    internal static IShardRouter RequireShardRouter(IDataContext dataContext)
        => dataContext is DataContext context && context.EntityVariantResolver is IShardRouter router
            ? router
            : throw new InvalidOperationException("AcrossBuckets requires a context configured with a shard router.");

    internal static (int[] Buckets, Dictionary<int, string> Owners) ResolveAllBuckets(IShardRouter router)
    {
        if (router.ShardIds.Count == 0)
            throw new InvalidOperationException("The shard topology has no configured shards.");

        var buckets = new int[router.BucketCount];
        var owners = new Dictionary<int, string>(router.BucketCount);
        for (var bucket = 0; bucket < router.BucketCount; bucket++)
        {
            buckets[bucket] = bucket;
            owners.Add(bucket, router.GetShard(bucket));
        }

        return (buckets, owners);
    }

    internal static (int[] Buckets, Dictionary<int, string> Owners) ResolveSelectedBuckets(
        IShardRouter router, IReadOnlyList<int> buckets)
    {
        ArgumentNullException.ThrowIfNull(buckets);
        if (router.ShardIds.Count == 0)
            throw new InvalidOperationException("The shard topology has no configured shards.");
        if (buckets.Count == 0)
            throw new ArgumentException("Select at least one bucket.", nameof(buckets));

        var selected = new int[buckets.Count];
        var owners = new Dictionary<int, string>(buckets.Count);
        for (var i = 0; i < selected.Length; i++)
        {
            var bucket = buckets[i];
            if ((uint)bucket >= (uint)router.BucketCount || owners.ContainsKey(bucket))
                throw new ArgumentException("Select distinct buckets within the configured topology.", nameof(buckets));
            selected[i] = bucket;
            owners.Add(bucket, router.GetShard(bucket));
        }

        return (selected, owners);
    }

    internal static int DegreeOfParallelism(int? parallelism, int shardCount)
        => Math.Clamp(parallelism ?? shardCount, 1, Math.Max(1, shardCount));

    internal static List<List<(int Bucket, int Position)>> BucketsByShard(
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
