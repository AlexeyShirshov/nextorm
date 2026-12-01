namespace NextORM.Core;

/// <summary>Starts fan-out queries over explicitly selected shard buckets.</summary>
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
}
