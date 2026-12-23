namespace NextORM.Core;

/// <summary>Starts fan-out queries and updates over explicitly selected shard buckets.</summary>
public static class ShardBucketExtensions
{
    /// <summary>Starts a fan-out over selected buckets in the supplied order.</summary>
    /// <typeparam name="TEntity">The mapped entity type.</typeparam>
    /// <param name="source">The query to run in each selected bucket.</param>
    /// <param name="buckets">Distinct bucket numbers in the topology.</param>
    /// <param name="parallelism">The shard concurrency limit; <see langword="null"/> uses the default.</param>
    /// <returns>A fan-out returning one vector or scalar per selected bucket.</returns>
    public static ShardQuery<TEntity> AcrossBuckets<TEntity>(this EntityBuilder<TEntity> source,
        IReadOnlyList<int> buckets, int? parallelism)
    {
        ArgumentNullException.ThrowIfNull(source);
        return source.AcrossSelectedBuckets(buckets, parallelism);
    }

    /// <summary>
    /// Starts a fan-out that executes this update over the selected buckets only, in the supplied
    /// order (see <see cref="ShardUpdateBuilder{TEntity}"/>).
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type to update.</typeparam>
    /// <param name="source">The update definition to execute per selected bucket.</param>
    /// <param name="buckets">Distinct bucket numbers in the topology, in the supplied order.</param>
    /// <param name="parallelism">
    /// The maximum number of shards updated at once; <see langword="null"/> uses the number of shards
    /// among the selected buckets. Buckets that share a shard always run sequentially on that shard.
    /// </param>
    /// <returns>An update fan-out over the selected buckets.</returns>
    /// <exception cref="InvalidOperationException">The context has no shard router or no shard is configured.</exception>
    /// <exception cref="ArgumentException">No bucket was selected, or a bucket is duplicated or outside the topology.</exception>
    public static ShardUpdateBuilder<TEntity> AcrossBuckets<TEntity>(this UpdateBuilder<TEntity> source,
        IReadOnlyList<int> buckets, int? parallelism)
    {
        ArgumentNullException.ThrowIfNull(source);
        var router = ShardQueryExecution.RequireShardRouter(source.DataContext);
        var (resolved, owners) = ShardQueryExecution.ResolveSelectedBuckets(router, buckets);
        return new ShardUpdateBuilder<TEntity>(source, resolved, owners, parallelism);
    }

    /// <summary>
    /// Starts a typed <c>UPDATE</c> fan-out over this query's buckets: define the assignments with
    /// <c>Set</c> and the row filter with <c>Where</c> on the returned builder, then execute it once
    /// per bucket. A predicate already applied to the shard query becomes part of the update filter.
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type to update.</typeparam>
    /// <param name="source">The fan-out whose buckets the update runs over.</param>
    /// <returns>An update fan-out returning one affected-row count per bucket.</returns>
    /// <exception cref="NotSupportedException">The shard query carries a derived source or joins.</exception>
    public static ShardUpdateBuilder<TEntity> CreateUpdateBuilder<TEntity>(this ShardQuery<TEntity> source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return source.CreateShardUpdateBuilder();
    }
}
