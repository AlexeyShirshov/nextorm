namespace NextORM.Core;

public sealed partial class InsertBuilder<TEntity>
{
    private IReadOnlyList<BucketGroup<TEntity>>? _acrossBucketGroups;

    /// <summary>
    /// Supplies rows that may target different shard buckets, grouping them by bucket for
    /// <see cref="InsertAcrossBuckets(int?)"/> / <see cref="InsertAcrossBucketsAsync(int?, CancellationToken)"/>.
    /// Each row keeps the bucket its shard key selects; rows of one bucket are written by one INSERT.
    /// </summary>
    /// <param name="entities">The rows to insert, in any bucket order.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <remarks>
    /// Unlike <see cref="Values(IEnumerable{TEntity})"/>, mixing buckets is the point of this call and
    /// is not rejected. The builder options already set (<see cref="OnConflictDoNothing"/>,
    /// <see cref="IgnoreFilters()"/>) are carried into every per-bucket insert.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="entities"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="entities"/> is empty or contains a <see langword="null"/> row.</exception>
    /// <exception cref="InvalidOperationException">
    /// The context is not sharded, <typeparamref name="TEntity"/> declares no shard key, an explicit
    /// bucket was already set with <c>WithShardKey(...)</c>, or another values form was already used.
    /// </exception>
    public InsertBuilder<TEntity> ValuesAcrossBuckets(IEnumerable<TEntity> entities)
    {
        ArgumentNullException.ThrowIfNull(entities);
        EnterExclusiveMode(ValueMode.Entity);

        if (_mappingVariant != MappingVariant.Default)
            throw new InvalidOperationException(
                "ValuesAcrossBuckets cannot be combined with WithShardKey(...) or an explicit bucket variant: " +
                "each row's bucket is resolved from its own shard key.");

        var list = entities as IReadOnlyList<TEntity> ?? entities.ToList();
        if (list.Count == 0)
            throw new ArgumentException("At least one entity is required.", nameof(entities));

        _acrossBucketGroups = _dataContext.GroupByBucket(list);
        return this;
    }

    /// <summary>
    /// Executes one INSERT per bucket for the rows supplied by <see cref="ValuesAcrossBuckets(IEnumerable{TEntity})"/>
    /// and returns the total number of affected rows.
    /// </summary>
    /// <param name="parallelism">
    /// The maximum number of physical shards inserting at once; <see langword="null"/> uses the number
    /// of shards the rows touch. The value is clamped to <c>[1, shardCount]</c>. Buckets that share a
    /// shard always run sequentially on that shard, so they never count as parallel shards.
    /// </param>
    /// <returns>The number of rows inserted, summed over the per-bucket inserts.</returns>
    /// <remarks>
    /// Every shard group is attempted even when another shard fails; the remaining buckets of a failed
    /// shard are skipped and the first failure is then thrown. There is no cross-shard atomicity: rows
    /// already inserted stay inserted. Calling the terminal again submits the inserts again, like <see cref="Insert()"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><see cref="ValuesAcrossBuckets(IEnumerable{TEntity})"/> was not called first.</exception>
    public int InsertAcrossBuckets(int? parallelism = null)
    {
        var shardGroups = PrepareAcrossBucketBuilders();
        var results = new int[shardGroups.Count];
        var failures = new Exception?[shardGroups.Count];
        Parallel.For(0, shardGroups.Count, new ParallelOptions
        {
            MaxDegreeOfParallelism = ShardQueryExecution.DegreeOfParallelism(parallelism, shardGroups.Count)
        }, groupIndex =>
        {
            try
            {
                var inserted = 0;
                foreach (var builder in shardGroups[groupIndex])
                    inserted += builder.Insert();

                results[groupIndex] = inserted;
            }
            catch (Exception exception)
            {
                failures[groupIndex] = exception;
            }
        });

        ThrowFirstFailure(failures);
        return results.Sum();
    }

    /// <summary>
    /// Asynchronously executes one INSERT per bucket for the rows supplied by
    /// <see cref="ValuesAcrossBuckets(IEnumerable{TEntity})"/> and returns the total number of affected rows.
    /// </summary>
    /// <param name="parallelism">
    /// The maximum number of physical shards inserting at once; <see langword="null"/> uses the number
    /// of shards the rows touch. The value is clamped to <c>[1, shardCount]</c>. Buckets that share a
    /// shard always run sequentially on that shard, so they never count as parallel shards.
    /// </param>
    /// <param name="cancellationToken">Cancels execution; shard groups still queued behind the parallelism limit do not start.</param>
    /// <returns>A task producing the number of rows inserted, summed over the per-bucket inserts.</returns>
    /// <remarks>
    /// Every shard group is attempted even when another shard fails; the remaining buckets of a failed
    /// shard are skipped and the first failure is then thrown. There is no cross-shard atomicity: rows
    /// already inserted stay inserted. Calling the terminal again submits the inserts again, like <see cref="InsertAsync(CancellationToken)"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><see cref="ValuesAcrossBuckets(IEnumerable{TEntity})"/> was not called first.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled before a shard group ran or during its inserts.</exception>
    public async Task<int> InsertAcrossBucketsAsync(int? parallelism = null, CancellationToken cancellationToken = default)
    {
        var shardGroups = PrepareAcrossBucketBuilders();
        var results = new int[shardGroups.Count];
        var failures = new Exception?[shardGroups.Count];
        using var gate = new SemaphoreSlim(
            ShardQueryExecution.DegreeOfParallelism(parallelism, shardGroups.Count));
        var tasks = new List<Task>(shardGroups.Count);
        for (var groupIndex = 0; groupIndex < shardGroups.Count; groupIndex++)
        {
            var index = groupIndex;
            var builders = shardGroups[index];
            tasks.Add(Task.Run(async () =>
            {
                try
                {
                    // WaitAsync can still grant the slot when Release races the cancellation, so a
                    // queued group must re-check the token before any work starts.
                    await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                    try
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var inserted = 0;
                        foreach (var builder in builders)
                            inserted += await builder.InsertAsync(cancellationToken).ConfigureAwait(false);

                        results[index] = inserted;
                    }
                    finally
                    {
                        gate.Release();
                    }
                }
                catch (Exception exception)
                {
                    failures[index] = exception;
                }
            }, CancellationToken.None));
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);
        ThrowFirstFailure(failures);
        return results.Sum();
    }

    private List<List<InsertBuilder<TEntity>>> PrepareAcrossBucketBuilders()
    {
        if (_acrossBucketGroups is null)
            throw new InvalidOperationException(
                "InsertAcrossBuckets requires ValuesAcrossBuckets(rows) first: the rows determine their own buckets.");

        var router = _dataContext.GetShardRouter();
        var shardIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        var shardGroups = new List<List<InsertBuilder<TEntity>>>();
        foreach (var group in _acrossBucketGroups)
        {
            var shardId = router.GetShard(group.Bucket);
            if (!shardIndex.TryGetValue(shardId, out var index))
            {
                index = shardGroups.Count;
                shardIndex.Add(shardId, index);
                shardGroups.Add([]);
            }

            shardGroups[index].Add(CreateBucketBuilder(group));
        }

        return shardGroups;
    }

    private InsertBuilder<TEntity> CreateBucketBuilder(BucketGroup<TEntity> group)
    {
        var builder = new InsertBuilder<TEntity>(_dataContext, _metadata, group.Variant)
        {
            _onConflictDoNothing = _onConflictDoNothing,
            _filterScope = _filterScope
        };
        builder.Values(group.Rows);
        return builder;
    }

    private static void ThrowFirstFailure(Exception?[] failures)
    {
        for (var i = 0; i < failures.Length; i++)
        {
            if (failures[i] is { } failure)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
