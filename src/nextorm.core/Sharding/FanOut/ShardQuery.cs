using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// Runs the same query separately for each bucket and returns one result vector per bucket.
/// </summary>
/// <remarks>
/// A shard (server) is a dynamic deployment detail and never appears here. Buckets are the stable unit:
/// the result is an array whose cardinality is the configured bucket count, and each element holds the
/// rows (or the scalar) produced for that bucket. Buffered row reads can batch the queries sharing
/// a shard connection; different shards run in parallel, up to the configured limit. The library never
/// merges, orders or aggregates across buckets — that is the caller's decision.
/// </remarks>
/// <typeparam name="TEntity">The mapped entity selected from every bucket.</typeparam>
public sealed class ShardQuery<TEntity>
{
    private readonly EntityBuilder<TEntity> _source;
    private readonly IReadOnlyList<int> _buckets;
    private readonly IReadOnlyDictionary<int, string> _bucketOwners;
    private readonly int? _parallelism;

    internal ShardQuery(
        EntityBuilder<TEntity> source,
        IReadOnlyList<int> buckets,
        IReadOnlyDictionary<int, string> bucketOwners,
        int? parallelism)
    {
        _source = source;
        _buckets = buckets;
        _bucketOwners = bucketOwners;
        _parallelism = parallelism;
    }

    /// <summary>The buckets this fan-out runs against, in ascending order.</summary>
    public IReadOnlyList<int> Buckets => _buckets;

    /// <summary>Restricts every per-bucket command with the same predicate.</summary>
    /// <param name="predicate">The condition each row must satisfy.</param>
    /// <returns>A fan-out query with the predicate applied per bucket.</returns>
    public ShardQuery<TEntity> Where(Expression<Func<TEntity, bool>> predicate)
        => new(_source.Where(predicate), _buckets, _bucketOwners, _parallelism);

    /// <summary>Projects every per-bucket command with the same selector.</summary>
    /// <typeparam name="TResult">The projected row type.</typeparam>
    /// <param name="selector">The projection applied on every bucket.</param>
    /// <returns>A fan-out query producing one projected vector per bucket.</returns>
    public ShardQuery<TEntity, TResult> Select<TResult>(Expression<Func<TEntity, TResult>> selector)
        => new(_source, selector, _buckets, _bucketOwners, _parallelism);

    /// <summary>Orders each bucket's vector.</summary>
    /// <param name="keySelector">The ordering applied per bucket.</param>
    /// <returns>A fan-out query that orders every bucket independently.</returns>
    public ShardQuery<TEntity> OrderBy(Expression<Func<TEntity, object?>> keySelector)
        => new(_source.OrderBy(keySelector), _buckets, _bucketOwners, _parallelism);

    /// <summary>Removes duplicates inside each bucket's vector.</summary>
    /// <returns>A fan-out query with distinct applied per bucket.</returns>
    public ShardQuery<TEntity> Distinct()
        => new(_source.Distinct(), _buckets, _bucketOwners, _parallelism);

    /// <summary>Runs the query once per bucket and returns one vector per bucket.</summary>
    /// <returns>
    /// One element per bucket, in <see cref="Buckets"/> order; each element holds that bucket's rows.
    /// </returns>
    public List<TEntity>[] ToList()
        => ShardQueryExecution.MaterializeEntities(_source, _buckets, _bucketOwners, _parallelism);

    /// <summary>Runs the query once per bucket and returns one vector per bucket.</summary>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <returns>
    /// One element per bucket, in <see cref="Buckets"/> order; each element holds that bucket's rows.
    /// </returns>
    public Task<List<TEntity>[]> ToListAsync(CancellationToken cancellationToken = default)
        => ShardQueryExecution.MaterializeEntitiesAsync(_source, _buckets, _bucketOwners, _parallelism, cancellationToken);

    /// <summary>Runs the query once per bucket and returns one vector per bucket.</summary>
    /// <returns>
    /// One element per bucket, in <see cref="Buckets"/> order; each holds that bucket's rows or is empty.
    /// </returns>
    public TEntity[][] ToArray() => [.. ToList().Select(static rows => rows.ToArray())];

    /// <summary>Runs the query once per bucket and returns one vector per bucket.</summary>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <returns>
    /// One element per bucket, in <see cref="Buckets"/> order; each holds that bucket's rows or is empty.
    /// </returns>
    public async Task<TEntity[][]> ToArrayAsync(CancellationToken cancellationToken = default)
        => [.. (await ToListAsync(cancellationToken).ConfigureAwait(false)).Select(static rows => rows.ToArray())];

    /// <summary>Streams the result one bucket at a time, sequentially.</summary>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <returns>One asynchronous sequence of per-bucket vectors, in bucket order.</returns>
    public async IAsyncEnumerable<TEntity[]> AsAsyncEnumerable([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (ShardQueryExecution.PrepareAuthorizedEntityLists(_source, _buckets, cancellationToken) is { } authorized)
        {
            foreach (var plan in authorized.Lists)
            {
                var rows = await plan.ReadAsync(authorized.Context, authorized.Grant, [], cancellationToken).ConfigureAwait(false);
                yield return [.. rows];
            }
            yield break;
        }

        for (var position = 0; position < _buckets.Count; position++)
        {
            var rows = await ShardQueryExecution.Scoped(_source, _buckets[position])
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            yield return [.. rows];
        }
    }

    /// <summary>Returns one row count per bucket.</summary>
    /// <returns>
    /// One value per bucket, in <see cref="Buckets"/> order. The caller decides how to combine them.
    /// </returns>
    public int[] Count() => ShardQueryExecution.RunTerminal(_source, _buckets, _bucketOwners, _parallelism,
        static query => query.Count(), ShardQueryExecution.PrepareCount,
        static (context, plan, grant) => context.ReadAuthorizedScalar(plan, grant));

    /// <summary>Returns one boolean per bucket: whether that bucket has any matching row.</summary>
    /// <returns>
    /// One value per bucket, in <see cref="Buckets"/> order. The caller decides how to combine them.
    /// </returns>
    public bool[] Any() => ShardQueryExecution.RunTerminal(_source, _buckets, _bucketOwners, _parallelism,
        static query => query.Any(), static (_, query) => EntityBuilderExtensions.PrepareAnyInvocation(query, [], CancellationToken.None),
        static (context, plan, grant) => context.ReadAuthorizedScalar(plan, grant));

    /// <summary>Returns the first row of every bucket.</summary>
    /// <returns>One row per bucket, in <see cref="Buckets"/> order.</returns>
    public TEntity[] First() => ShardQueryExecution.RunTerminal(_source, _buckets, _bucketOwners, _parallelism,
        static query => query.First(), static (context, query) =>
        {
            var command = query.ToParentCommand();
            command.SingleRow = true;
            return context.PrepareTerminal(command, CancellationToken.None, null);
        }, static (context, plan, grant) => context.ReadAuthorizedFirst(plan, grant));

    /// <summary>Returns the single row of every bucket, if the bucket has exactly one.</summary>
    /// <returns>One row per bucket, in <see cref="Buckets"/> order.</returns>
    public TEntity[] Single() => ShardQueryExecution.RunTerminal(_source, _buckets, _bucketOwners, _parallelism,
        static query => query.Single(), static (context, query) => context.PrepareTerminal(query.ToParentCommand(), CancellationToken.None, null),
        static (context, plan, grant) => context.ReadAuthorizedSingle(plan, grant));

    // Starts the typed-update fan-out over this query's buckets. The shard query's predicate (and
    // its selective filter scope) becomes the update definition's filter; read-only shaping
    // (ordering, distinct, eager loads) has no update counterpart and is not carried. A derived
    // source or joined shape selects rows through other tables, which a plain UPDATE cannot
    // express, so it is refused instead of being silently dropped.
    internal ShardUpdateBuilder<TEntity> CreateShardUpdateBuilder()
    {
        if (_source.Query is not null || _source.JoinIntos is { Count: > 0 } || _source.ArrayJoins is { Count: > 0 })
            throw new NotSupportedException(
                "A shard query with a derived source or joins cannot start an update fan-out. " +
                "Build the update with CreateUpdateBuilder<TEntity>().AcrossBuckets(...) instead.");

        var template = _source.DataProvider.CreateUpdateBuilder<TEntity>();
        if (_source.Condition is not null || !_source.FilterScope.IsEmpty)
        {
            var filter = _source.DataProvider.From<TEntity>();
            if (_source.Condition is { } condition)
                filter = filter.Where(condition);
            template.SeedFilter(filter.WithFilterScope(_source.FilterScope));
        }

        return new ShardUpdateBuilder<TEntity>(template, _buckets, _bucketOwners, _parallelism);
    }

    /// <summary>Prepares this fan-out for repeated buffered execution through compatible contexts.</summary>
    /// <returns>
    /// A prepared fan-out over the same fixed ordered bucket set. Preparation freezes the query shape
    /// and the bucket sequence, not the preparing context: each execution resolves current routing
    /// through the context it is handed, binds its own positional values
    /// (<c>SqlFunctions.Parameter(index)</c> placeholders) to every bucket, and chooses the terminal
    /// (list, array, count, existence, streaming, first or single) at execution; the count, existence,
    /// first and single plans are built at their first use through the handle; the stored templates are
    /// detached from the preparing context.
    /// </returns>
    public PreparedShardQuery<TEntity> PrepareBuffered()
    {
        var context = (DataContext)_source.DataProvider;
        var templates = new QueryCommand<TEntity>[_buckets.Count];
        var countTemplates = new QueryCommand<int>[_buckets.Count];
        var anyTemplates = new QueryCommand[_buckets.Count];
        var firstTemplates = new QueryCommand<TEntity>[_buckets.Count];
        var singleTemplates = new QueryCommand<TEntity>[_buckets.Count];
        for (var i = 0; i < templates.Length; i++)
        {
            var scoped = ShardQueryExecution.Scoped(_source, _buckets[i]);
            templates[i] = scoped.ToParentCommand();
            templates[i].DataContext = null;
            countTemplates[i] = ShardQueryExecution.DetachCountTemplate(scoped);
            anyTemplates[i] = ShardQueryExecution.DetachAnyTemplate(scoped);
            firstTemplates[i] = ShardQueryExecution.DetachFirstTemplate(scoped);
            singleTemplates[i] = ShardQueryExecution.DetachSingleTemplate(scoped);
        }

        return new PreparedShardQuery<TEntity>(new PreparedShardQueryCore<TEntity, TEntity>(
            templates,
            countTemplates,
            anyTemplates,
            [.. _buckets],
            _parallelism,
            PlanDialectIdentity.For(context),
            PreparedShardQueryCore<TEntity, TEntity>.MappingFingerprint(context),
            firstTemplates,
            singleTemplates));
    }
}

/// <summary>
/// Runs the projection separately for each bucket and returns one result vector per bucket.
/// </summary>
/// <typeparam name="TEntity">The mapped entity selected from every bucket.</typeparam>
/// <typeparam name="TResult">The projected row type.</typeparam>
public sealed class ShardQuery<TEntity, TResult>
{
    private readonly EntityBuilder<TEntity> _source;
    private readonly Expression<Func<TEntity, TResult>> _selector;
    private readonly IReadOnlyList<int> _buckets;
    private readonly IReadOnlyDictionary<int, string> _bucketOwners;
    private readonly int? _parallelism;

    internal ShardQuery(
        EntityBuilder<TEntity> source,
        Expression<Func<TEntity, TResult>> selector,
        IReadOnlyList<int> buckets,
        IReadOnlyDictionary<int, string> bucketOwners,
        int? parallelism)
    {
        _source = source;
        _selector = selector;
        _buckets = buckets;
        _bucketOwners = bucketOwners;
        _parallelism = parallelism;
    }

    /// <summary>Restricts every per-bucket command with the same predicate.</summary>
    /// <param name="predicate">The condition each row must satisfy.</param>
    /// <returns>A projected fan-out query with the predicate applied per bucket.</returns>
    public ShardQuery<TEntity, TResult> Where(Expression<Func<TEntity, bool>> predicate)
        => new(_source.Where(predicate), _selector, _buckets, _bucketOwners, _parallelism);

    /// <summary>Runs the projection once per bucket and returns one vector per bucket.</summary>
    /// <returns>
    /// One element per bucket, in <see cref="ShardQuery{TEntity}.Buckets"/> order; each holds that
    /// bucket's projected rows.
    /// </returns>
    public List<TResult>[] ToList()
        => ShardQueryExecution.Materialize(_source, _buckets, _bucketOwners, _parallelism,
            query => query.Select(_selector), query => query.Select(_selector).ToList());

    /// <summary>Runs the projection once per bucket and returns one vector per bucket.</summary>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <returns>
    /// One element per bucket, in <see cref="ShardQuery{TEntity}.Buckets"/> order; each holds that
    /// bucket's projected rows.
    /// </returns>
    public Task<List<TResult>[]> ToListAsync(CancellationToken cancellationToken = default)
        => ShardQueryExecution.MaterializeAsync(_source, _buckets, _bucketOwners, _parallelism,
            query => query.Select(_selector), (query, token) => query.Select(_selector).ToListAsync(token), cancellationToken);

    /// <summary>Runs the projection once per bucket and returns one vector per bucket.</summary>
    /// <returns>
    /// One element per bucket, in <see cref="ShardQuery{TEntity}.Buckets"/> order; each holds that
    /// bucket's projected rows.
    /// </returns>
    public TResult[][] ToArray() => [.. ToList().Select(static rows => rows.ToArray())];

    /// <summary>Runs the projection once per bucket and returns one vector per bucket.</summary>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <returns>
    /// One element per bucket, in <see cref="ShardQuery{TEntity}.Buckets"/> order; each holds that
    /// bucket's projected rows.
    /// </returns>
    public async Task<TResult[][]> ToArrayAsync(CancellationToken cancellationToken = default)
        => [.. (await ToListAsync(cancellationToken).ConfigureAwait(false)).Select(static rows => rows.ToArray())];

    /// <summary>Streams the projected result one bucket at a time, sequentially.</summary>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <returns>One asynchronous sequence of per-bucket vectors, in bucket order.</returns>
    public async IAsyncEnumerable<TResult[]> AsAsyncEnumerable([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (ShardQueryExecution.PrepareAuthorized(_source, _buckets, query => query.Select(_selector), cancellationToken) is { } authorized)
        {
            foreach (var plan in authorized.Plans)
            {
                var rows = await authorized.Context.ReadAuthorizedListAsync(plan, authorized.Grant, cancellationToken).ConfigureAwait(false);
                yield return [.. rows];
            }
            yield break;
        }

        for (var position = 0; position < _buckets.Count; position++)
        {
            var rows = await ShardQueryExecution.Scoped(_source, _buckets[position])
                .Select(_selector).ToListAsync(cancellationToken).ConfigureAwait(false);
            yield return [.. rows];
        }
    }

    /// <summary>Returns one row count per bucket.</summary>
    /// <returns>
    /// One value per bucket, in <see cref="ShardQuery{TEntity}.Buckets"/> order. The caller decides
    /// how to combine them.
    /// </returns>
    public int[] Count() => ShardQueryExecution.RunTerminal(_source, _buckets, _bucketOwners, _parallelism,
        static query => query.Count(), ShardQueryExecution.PrepareCount,
        static (context, plan, grant) => context.ReadAuthorizedScalar(plan, grant));

    /// <summary>Returns one boolean per bucket: whether that bucket has any matching row.</summary>
    /// <returns>
    /// One value per bucket, in <see cref="ShardQuery{TEntity}.Buckets"/> order. The caller decides
    /// how to combine them.
    /// </returns>
    public bool[] Any() => ShardQueryExecution.RunTerminal(_source, _buckets, _bucketOwners, _parallelism,
        static query => query.Any(), static (_, query) => EntityBuilderExtensions.PrepareAnyInvocation(query, [], CancellationToken.None),
        static (context, plan, grant) => context.ReadAuthorizedScalar(plan, grant));

    /// <summary>Prepares this fan-out for repeated buffered execution through compatible contexts.</summary>
    /// <returns>
    /// A prepared fan-out over the same fixed ordered bucket set. Preparation freezes the query shape
    /// and the bucket sequence, not the preparing context: each execution resolves current routing
    /// through the context it is handed, binds its own positional values
    /// (<c>SqlFunctions.Parameter(index)</c> placeholders) to every bucket, and chooses the terminal
    /// (list, array, count, existence or streaming) at execution; the count and existence plans are built at
    /// their first use through the handle; the stored templates are detached from the preparing context.
    /// </returns>
    public PreparedShardQuery<TEntity, TResult> PrepareBuffered()
    {
        var context = (DataContext)_source.DataProvider;
        var templates = new QueryCommand<TResult>[_buckets.Count];
        var countTemplates = new QueryCommand<int>[_buckets.Count];
        var anyTemplates = new QueryCommand[_buckets.Count];
        for (var i = 0; i < templates.Length; i++)
        {
            var scoped = ShardQueryExecution.Scoped(_source, _buckets[i]);
            templates[i] = scoped.Select(_selector);
            templates[i].DataContext = null;
            countTemplates[i] = ShardQueryExecution.DetachCountTemplate(scoped);
            anyTemplates[i] = ShardQueryExecution.DetachAnyTemplate(scoped);
        }

        return new PreparedShardQuery<TEntity, TResult>(new PreparedShardQueryCore<TEntity, TResult>(
            templates,
            countTemplates,
            anyTemplates,
            [.. _buckets],
            _parallelism,
            PlanDialectIdentity.For(context),
            PreparedShardQueryCore<TEntity, TResult>.MappingFingerprint(context)));
    }
}
