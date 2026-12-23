using System.Globalization;
using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// Runs one typed <c>UPDATE</c> definition separately for each bucket of a shard fan-out and
/// returns the affected-row count per bucket.
/// </summary>
/// <remarks>
/// The update is defined once (the <c>Set</c>, <c>Where</c> and <c>IgnoreFilters</c> calls mirror
/// <see cref="UpdateBuilder{TEntity}"/>); at execution every bucket runs its own copy of the
/// statement under that bucket's mapping variant, so the bucket table (or schema), its shard
/// connection and its applicable global query filters are preserved per bucket. Buckets that
/// share a physical shard execute sequentially on that shard; different shards execute in
/// parallel up to the fan-out's parallelism limit. The returned counts follow
/// <see cref="Buckets"/> order. There is no transaction or atomicity across shards: a failure
/// in one bucket aborts the call while other buckets may already have been updated.
/// </remarks>
/// <typeparam name="TEntity">The mapped entity type whose rows are updated.</typeparam>
public sealed class ShardUpdateBuilder<TEntity>
{
    private readonly UpdateBuilder<TEntity> _template;
    private readonly IReadOnlyList<int> _buckets;
    private readonly IReadOnlyDictionary<int, string> _bucketOwners;
    private readonly int? _parallelism;

    internal ShardUpdateBuilder(
        UpdateBuilder<TEntity> template,
        IReadOnlyList<int> buckets,
        IReadOnlyDictionary<int, string> bucketOwners,
        int? parallelism)
    {
        _template = template;
        _buckets = buckets;
        _bucketOwners = bucketOwners;
        _parallelism = parallelism;
    }

    /// <summary>The buckets this fan-out updates, in execution-result order.</summary>
    public IReadOnlyList<int> Buckets => _buckets;

    /// <summary>Assigns a constant value to a mapped column in every bucket. See <see cref="UpdateBuilder{TEntity}.Set{TValue}(Expression{Func{TEntity, TValue}}, TValue)"/>.</summary>
    /// <typeparam name="TValue">The column's CLR type.</typeparam>
    /// <param name="column">Selects the mapped column to write.</param>
    /// <param name="value">The value to write, or <see langword="null"/> for SQL <c>NULL</c>.</param>
    /// <returns>This builder, for chaining.</returns>
    public ShardUpdateBuilder<TEntity> Set<TValue>(Expression<Func<TEntity, TValue>> column, TValue value)
    {
        _template.Set(column, value);
        return this;
    }

    /// <summary>Assigns the result of an expression to a mapped column in every bucket. See <see cref="UpdateBuilder{TEntity}.Set{TValue}(Expression{Func{TEntity, TValue}}, Expression{Func{TEntity, TValue}})"/>.</summary>
    /// <typeparam name="TValue">The column's CLR type.</typeparam>
    /// <param name="column">Selects the mapped column to write.</param>
    /// <param name="value">The value expression to evaluate.</param>
    /// <returns>This builder, for chaining.</returns>
    public ShardUpdateBuilder<TEntity> Set<TValue>(Expression<Func<TEntity, TValue>> column, Expression<Func<TEntity, TValue>> value)
    {
        _template.Set(column, value);
        return this;
    }

    /// <summary>Writes every mapped, writable column of <paramref name="entity"/> in every bucket. See <see cref="UpdateBuilder{TEntity}.Set(TEntity)"/>.</summary>
    /// <param name="entity">The entity whose column values are written.</param>
    /// <returns>This builder, for chaining.</returns>
    public ShardUpdateBuilder<TEntity> Set(TEntity entity)
    {
        _template.Set(entity);
        return this;
    }

    /// <summary>Restricts the update in every bucket to the rows satisfying <paramref name="predicate"/>. See <see cref="UpdateBuilder{TEntity}.Where"/>.</summary>
    /// <param name="predicate">The condition each updated row must satisfy.</param>
    /// <returns>This builder, for chaining.</returns>
    public ShardUpdateBuilder<TEntity> Where(Expression<Func<TEntity, bool>> predicate)
    {
        _template.Where(predicate);
        return this;
    }

    /// <summary>Disables <b>all</b> global query filters in every bucket. See <see cref="UpdateBuilder{TEntity}.IgnoreFilters()"/>.</summary>
    /// <returns>This builder, for chaining.</returns>
    public ShardUpdateBuilder<TEntity> IgnoreFilters()
    {
        _template.IgnoreFilters();
        return this;
    }

    /// <summary>Disables every global query filter declared for the given entity types in every bucket. See <see cref="UpdateBuilder{TEntity}.IgnoreFilters(Type[])"/>.</summary>
    /// <param name="entityTypes">The entity types whose filters are disabled.</param>
    /// <returns>This builder, for chaining.</returns>
    public ShardUpdateBuilder<TEntity> IgnoreFilters(params Type[] entityTypes)
    {
        _template.IgnoreFilters(entityTypes);
        return this;
    }

    /// <summary>Disables the named global query filters in every bucket. See <see cref="UpdateBuilder{TEntity}.IgnoreFilters(IEnumerable{string})"/>.</summary>
    /// <param name="filterKeys">The filter keys to disable.</param>
    /// <returns>This builder, for chaining.</returns>
    public ShardUpdateBuilder<TEntity> IgnoreFilters(IEnumerable<string> filterKeys)
    {
        _template.IgnoreFilters(filterKeys);
        return this;
    }

    /// <summary>Disables the named global query filters only on the given <paramref name="entityTypes"/> in every bucket. See <see cref="UpdateBuilder{TEntity}.IgnoreFilters(IEnumerable{string}, Type[])"/>.</summary>
    /// <param name="filterKeys">The filter keys to disable.</param>
    /// <param name="entityTypes">The entity types the disable is scoped to; empty means any entity type.</param>
    /// <returns>This builder, for chaining.</returns>
    public ShardUpdateBuilder<TEntity> IgnoreFilters(IEnumerable<string> filterKeys, params Type[] entityTypes)
    {
        _template.IgnoreFilters(filterKeys, entityTypes);
        return this;
    }

    /// <summary>Executes the update once per bucket.</summary>
    /// <returns>
    /// One affected-row count per bucket, in <see cref="Buckets"/> order. The caller decides how
    /// to combine them.
    /// </returns>
    /// <exception cref="InvalidOperationException">No assignment was specified.</exception>
    /// <exception cref="NotSupportedException">The context does not support data modification, or the provider cannot express <c>UPDATE</c>.</exception>
    public int[] Update()
    {
        _template.ThrowIfNoAssignments();
        var results = new int[_buckets.Count];
        var groups = ShardQueryExecution.BucketsByShard(_buckets, _bucketOwners);
        Parallel.ForEach(groups, new ParallelOptions
        {
            MaxDegreeOfParallelism = ShardQueryExecution.DegreeOfParallelism(_parallelism, groups.Count)
        }, group =>
        {
            foreach (var (bucket, position) in group)
                results[position] = ForBucket(bucket).Update();
        });
        return results;
    }

    /// <summary>Asynchronously executes the update once per bucket.</summary>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <returns>
    /// One affected-row count per bucket, in <see cref="Buckets"/> order. The caller decides how
    /// to combine them.
    /// </returns>
    /// <exception cref="InvalidOperationException">No assignment was specified.</exception>
    /// <exception cref="NotSupportedException">The context does not support data modification, or the provider cannot express <c>UPDATE</c>.</exception>
    public async Task<int[]> UpdateAsync(CancellationToken cancellationToken = default)
    {
        _template.ThrowIfNoAssignments();
        var results = new int[_buckets.Count];
        var groups = ShardQueryExecution.BucketsByShard(_buckets, _bucketOwners);
        using var gate = new SemaphoreSlim(ShardQueryExecution.DegreeOfParallelism(_parallelism, groups.Count));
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
                    foreach (var (bucket, position) in group)
                        results[position] = await ForBucket(bucket).UpdateAsync(cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    gate.Release();
                }
            }, cancellationToken));
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);
        return results;
    }

    /// <summary>Renders the parameterised SQL this fan-out would execute in each bucket, without executing it.</summary>
    /// <returns>One rendered statement per bucket, in <see cref="Buckets"/> order.</returns>
    /// <exception cref="InvalidOperationException">No assignment was specified.</exception>
    /// <exception cref="NotSupportedException">The context is not database-backed (for example the in-memory provider), or the provider cannot express <c>UPDATE</c>.</exception>
    public string[] ToSql()
    {
        var sql = new string[_buckets.Count];
        for (var i = 0; i < _buckets.Count; i++)
            sql[i] = ForBucket(_buckets[i]).ToSql();

        return sql;
    }

    private UpdateBuilder<TEntity> ForBucket(int bucket)
        => _template.ForBucket(new MappingVariant(bucket.ToString(CultureInfo.InvariantCulture)));
}
