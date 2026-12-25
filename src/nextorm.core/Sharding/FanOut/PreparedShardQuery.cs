using System.Runtime.CompilerServices;
using System.Text;

namespace NextORM.Core;

/// <summary>
/// A prepared buffered fan-out over a fixed ordered bucket set: one query shape that can be
/// executed repeatedly through any compatible context with fresh positional values.
/// </summary>
/// <remarks>
/// <para>
/// Preparation freezes the bucket sequence and the query shape. It does not freeze the preparing
/// context, its connections, its transaction or any access grant: execution resolves the current
/// routing through the context handed to <see cref="ToList"/>/<see cref="ToListAsync"/>, groups
/// buckets by the shard connection that currently owns them, and keeps the ordinary buffered
/// batching (one send per participating connection on a batch-eligible shape).
/// </para>
/// <para>
/// Positional values refer to <c>SqlFunctions.Parameter(index)</c> placeholders in the query and
/// apply to every bucket of one invocation; a later invocation binds its own values anew.
/// Captured local values keep their ordinary prepared-command meaning. An execution context whose
/// provider/dialect or query-relevant entity mapping cannot be established as equivalent to the
/// preparing context is refused before any SQL reaches a shard.
/// </para>
/// <para>
/// The terminal is chosen at execution: <see cref="ToList"/>/<see cref="ToListAsync"/> (and their
/// <see cref="ToArray"/>/<see cref="ToArrayAsync"/> array form) materialize the rows,
/// <see cref="Count"/>/<see cref="CountAsync"/> return one server-side count per bucket, and
/// <see cref="Any"/>/<see cref="AnyAsync"/> return one server-side existence result per bucket.
/// <see cref="AsAsyncEnumerable"/> streams one vector per bucket, sequentially in bucket order,
/// like the ordinary streaming terminal. <see cref="First"/>/<see cref="Single"/> return the
/// first (or only) row of every bucket, mirroring the ordinary cardinality terminals: a bucket
/// with no matching row fails <see cref="First"/>, and a bucket with zero or more than one
/// matching row fails <see cref="Single"/>. The count, existence, first and single plans are
/// built at their first use through this handle and then reused while they stay compatible;
/// preparation does not build plans for terminals that are never called, and the stored
/// templates are detached from the preparing context.
/// </para>
/// </remarks>
/// <typeparam name="TEntity">The mapped entity selected from every bucket.</typeparam>
public sealed class PreparedShardQuery<TEntity>
{
    private readonly PreparedShardQueryCore<TEntity, TEntity> _core;

    internal PreparedShardQuery(PreparedShardQueryCore<TEntity, TEntity> core) => _core = core;

    /// <summary>The buckets this fan-out runs against, in the order fixed at preparation.</summary>
    public IReadOnlyList<int> Buckets => _core.Buckets;

    /// <summary>Executes the prepared fan-out through <paramref name="dataContext"/>.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One element per bucket, in <see cref="Buckets"/> order; each holds that bucket's rows or is empty.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public List<TEntity>[] ToList(IDataContext dataContext, params object?[] @params)
        => _core.ToList(dataContext, @params);

    /// <summary>Executes the prepared fan-out through <paramref name="dataContext"/>.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One element per bucket, in <see cref="Buckets"/> order; each holds that bucket's rows or is empty.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public Task<List<TEntity>[]> ToListAsync(IDataContext dataContext, CancellationToken cancellationToken = default, params object?[] @params)
        => _core.ToListAsync(dataContext, cancellationToken, @params);

    /// <summary>Executes the prepared fan-out through <paramref name="dataContext"/> and returns one array per bucket.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One element per bucket, in <see cref="Buckets"/> order; each holds that bucket's rows or is empty.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public TEntity[][] ToArray(IDataContext dataContext, params object?[] @params)
        => _core.ToArray(dataContext, @params);

    /// <summary>Executes the prepared fan-out through <paramref name="dataContext"/> and returns one array per bucket.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One element per bucket, in <see cref="Buckets"/> order; each holds that bucket's rows or is empty.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public Task<TEntity[][]> ToArrayAsync(IDataContext dataContext, CancellationToken cancellationToken = default, params object?[] @params)
        => _core.ToArrayAsync(dataContext, cancellationToken, @params);

    /// <summary>Counts the matching rows of every bucket through <paramref name="dataContext"/>.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One server-side count per bucket, in <see cref="Buckets"/> order.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public int[] Count(IDataContext dataContext, params object?[] @params)
        => _core.Count(dataContext, @params);

    /// <summary>Counts the matching rows of every bucket through <paramref name="dataContext"/>.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One server-side count per bucket, in <see cref="Buckets"/> order.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public Task<int[]> CountAsync(IDataContext dataContext, CancellationToken cancellationToken = default, params object?[] @params)
        => _core.CountAsync(dataContext, cancellationToken, @params);

    /// <summary>Reports, per bucket through <paramref name="dataContext"/>, whether any row matches.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One server-side existence result per bucket, in <see cref="Buckets"/> order; false for an empty bucket.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public bool[] Any(IDataContext dataContext, params object?[] @params)
        => _core.Any(dataContext, @params);

    /// <summary>Reports, per bucket through <paramref name="dataContext"/>, whether any row matches.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One server-side existence result per bucket, in <see cref="Buckets"/> order; false for an empty bucket.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public Task<bool[]> AnyAsync(IDataContext dataContext, CancellationToken cancellationToken = default, params object?[] @params)
        => _core.AnyAsync(dataContext, cancellationToken, @params);

    /// <summary>Returns the first matching row of every bucket through <paramref name="dataContext"/>.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One row per bucket, in <see cref="Buckets"/> order.</returns>
    /// <exception cref="AggregateException">
    /// A bucket has no matching row, mirroring the ordinary <see cref="ShardQuery{TEntity}.First"/> failure.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public TEntity[] First(IDataContext dataContext, params object?[] @params)
        => _core.First(dataContext, @params);

    /// <summary>Returns the only matching row of every bucket through <paramref name="dataContext"/>.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One row per bucket, in <see cref="Buckets"/> order.</returns>
    /// <exception cref="AggregateException">
    /// A bucket has zero or more than one matching row, mirroring the ordinary <see cref="ShardQuery{TEntity}.Single"/> failure.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public TEntity[] Single(IDataContext dataContext, params object?[] @params)
        => _core.Single(dataContext, @params);

    /// <summary>Streams the prepared fan-out through <paramref name="dataContext"/>, one vector per bucket.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>
    /// One asynchronous sequence of per-bucket vectors, in <see cref="Buckets"/> order; each vector
    /// holds that bucket's rows or is empty. Buckets run sequentially, like the ordinary streaming terminal.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public IAsyncEnumerable<TEntity[]> AsAsyncEnumerable(IDataContext dataContext, CancellationToken cancellationToken = default, params object?[] @params)
        => _core.AsAsyncEnumerable(dataContext, cancellationToken, @params);
}

/// <summary>
/// A prepared buffered fan-out over a fixed ordered bucket set: one projected query shape that can
/// be executed repeatedly through any compatible context with fresh positional values.
/// </summary>
/// <remarks>
/// Preparation freezes the bucket sequence and the query shape, not the preparing context, its
/// connections, its transaction or any access grant. Execution resolves the current routing
/// through the context handed to <see cref="ToList"/>/<see cref="ToListAsync"/>, groups buckets by
/// the shard connection that currently owns them, and keeps the ordinary buffered batching (one
/// send per participating connection on a batch-eligible shape). Positional values refer to
/// <c>SqlFunctions.Parameter(index)</c> placeholders and apply to every bucket of one invocation.
/// An execution context whose provider/dialect or query-relevant entity mapping cannot be
/// established as equivalent to the preparing context is refused before any SQL reaches a shard.
/// The terminal is chosen at execution: <see cref="ToList"/>/<see cref="ToListAsync"/> (and their
/// <see cref="ToArray"/>/<see cref="ToArrayAsync"/> array form) materialize the projected rows,
/// <see cref="Count"/>/<see cref="CountAsync"/> return one server-side count per bucket, and
/// <see cref="Any"/>/<see cref="AnyAsync"/> return one server-side existence result per bucket.
/// <see cref="AsAsyncEnumerable"/> streams one vector per bucket, sequentially in bucket order,
/// like the ordinary streaming terminal. The count and existence plans are built at their first
/// use through this handle and then reused while they stay compatible; preparation does not
/// build plans for terminals that are never called, and the stored templates are detached from
/// the preparing context.
/// </remarks>
/// <typeparam name="TEntity">The mapped entity selected from every bucket.</typeparam>
/// <typeparam name="TResult">The projected row type.</typeparam>
public sealed class PreparedShardQuery<TEntity, TResult>
{
    private readonly PreparedShardQueryCore<TEntity, TResult> _core;

    internal PreparedShardQuery(PreparedShardQueryCore<TEntity, TResult> core) => _core = core;

    /// <summary>The buckets this fan-out runs against, in the order fixed at preparation.</summary>
    public IReadOnlyList<int> Buckets => _core.Buckets;

    /// <summary>Executes the prepared fan-out through <paramref name="dataContext"/>.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One element per bucket, in <see cref="Buckets"/> order; each holds that bucket's projected rows or is empty.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public List<TResult>[] ToList(IDataContext dataContext, params object?[] @params)
        => _core.ToList(dataContext, @params);

    /// <summary>Executes the prepared fan-out through <paramref name="dataContext"/>.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One element per bucket, in <see cref="Buckets"/> order; each holds that bucket's projected rows or is empty.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public Task<List<TResult>[]> ToListAsync(IDataContext dataContext, CancellationToken cancellationToken = default, params object?[] @params)
        => _core.ToListAsync(dataContext, cancellationToken, @params);

    /// <summary>Executes the prepared fan-out through <paramref name="dataContext"/> and returns one array per bucket.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One element per bucket, in <see cref="Buckets"/> order; each holds that bucket's projected rows or is empty.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public TResult[][] ToArray(IDataContext dataContext, params object?[] @params)
        => _core.ToArray(dataContext, @params);

    /// <summary>Executes the prepared fan-out through <paramref name="dataContext"/> and returns one array per bucket.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One element per bucket, in <see cref="Buckets"/> order; each holds that bucket's projected rows or is empty.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public Task<TResult[][]> ToArrayAsync(IDataContext dataContext, CancellationToken cancellationToken = default, params object?[] @params)
        => _core.ToArrayAsync(dataContext, cancellationToken, @params);

    /// <summary>Counts the matching rows of every bucket through <paramref name="dataContext"/>.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One server-side count per bucket, in <see cref="Buckets"/> order.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public int[] Count(IDataContext dataContext, params object?[] @params)
        => _core.Count(dataContext, @params);

    /// <summary>Counts the matching rows of every bucket through <paramref name="dataContext"/>.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One server-side count per bucket, in <see cref="Buckets"/> order.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public Task<int[]> CountAsync(IDataContext dataContext, CancellationToken cancellationToken = default, params object?[] @params)
        => _core.CountAsync(dataContext, cancellationToken, @params);

    /// <summary>Reports, per bucket through <paramref name="dataContext"/>, whether any row matches.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One server-side existence result per bucket, in <see cref="Buckets"/> order; false for an empty bucket.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public bool[] Any(IDataContext dataContext, params object?[] @params)
        => _core.Any(dataContext, @params);

    /// <summary>Reports, per bucket through <paramref name="dataContext"/>, whether any row matches.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>One server-side existence result per bucket, in <see cref="Buckets"/> order; false for an empty bucket.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public Task<bool[]> AnyAsync(IDataContext dataContext, CancellationToken cancellationToken = default, params object?[] @params)
        => _core.AnyAsync(dataContext, cancellationToken, @params);

    /// <summary>Streams the prepared fan-out through <paramref name="dataContext"/>, one vector per bucket.</summary>
    /// <param name="dataContext">The compatible context that supplies routing, connections and the current access checks.</param>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <param name="params">Positional values for the query's <c>SqlFunctions.Parameter</c> placeholders, applied to every bucket.</param>
    /// <returns>
    /// One asynchronous sequence of per-bucket vectors, in <see cref="Buckets"/> order; each vector
    /// holds that bucket's projected rows or is empty. Buckets run sequentially, like the ordinary streaming terminal.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="dataContext"/> is not a shard-capable database context, its provider/dialect
    /// differs from the preparing context, or its mapping for the entity cannot be established as equivalent.
    /// </exception>
    public IAsyncEnumerable<TResult[]> AsAsyncEnumerable(IDataContext dataContext, CancellationToken cancellationToken = default, params object?[] @params)
        => _core.AsAsyncEnumerable(dataContext, cancellationToken, @params);
}

/// <summary>
/// Execution core of a prepared shard fan-out. The stored per-bucket command templates are never
/// prepared or executed themselves: every invocation clones them onto the executing context, so
/// the preparing context (and its disposal) cannot leak into routing, dialect, mapping or values.
/// </summary>
internal sealed class PreparedShardQueryCore<TEntity, TResult>
{
    private readonly QueryCommand<TResult>[] _templates;
    private readonly Lazy<QueryCommand<int>[]> _countTemplates;
    private readonly Lazy<QueryCommand[]> _anyTemplates;
    private readonly Lazy<QueryCommand<TResult>[]> _firstTemplates;
    private readonly Lazy<QueryCommand<TResult>[]> _singleTemplates;
    private readonly int[] _buckets;
    private readonly int? _parallelism;
    private readonly object? _dialectToken;
    private readonly string _mappingFingerprint;

    internal PreparedShardQueryCore(
        QueryCommand<TResult>[] templates,
        QueryCommand<int>[] countTemplates,
        QueryCommand[] anyTemplates,
        int[] buckets,
        int? parallelism,
        object? dialectToken,
        string mappingFingerprint,
        QueryCommand<TResult>[]? firstTemplates = null,
        QueryCommand<TResult>[]? singleTemplates = null)
    {
        _templates = templates;
        // The count, existence, first and single templates arrive detached from the preparing
        // context (null DataContext; see the ShardQueryExecution.Detach* helpers) and are
        // published at the first count/existence/first/single use through this handle, then
        // reused by every later such call (null on the projected facade, which has no
        // cardinality terminals). Lazy's publication lock guards only that one-time publication
        // (no SQL runs inside it); execution stays lock-free per call. No retained field
        // references the preparing context or its transaction.
        _countTemplates = new Lazy<QueryCommand<int>[]>(() => countTemplates, LazyThreadSafetyMode.ExecutionAndPublication);
        _anyTemplates = new Lazy<QueryCommand[]>(() => anyTemplates, LazyThreadSafetyMode.ExecutionAndPublication);
        _firstTemplates = new Lazy<QueryCommand<TResult>[]>(() => firstTemplates ?? [], LazyThreadSafetyMode.ExecutionAndPublication);
        _singleTemplates = new Lazy<QueryCommand<TResult>[]>(() => singleTemplates ?? [], LazyThreadSafetyMode.ExecutionAndPublication);
        _buckets = buckets;
        _parallelism = parallelism;
        _dialectToken = dialectToken;
        _mappingFingerprint = mappingFingerprint;
    }

    internal IReadOnlyList<int> Buckets => _buckets;

    internal static string MappingFingerprint(DataContext context)
    {
        var metadata = context.EntityMetadataProvider.GetMetadata(typeof(TEntity), MappingVariant.Default);
        var fingerprint = new StringBuilder();
        fingerprint.Append(metadata.Schema).Append('|').Append(metadata.TableName);
        foreach (var property in metadata.Properties)
        {
            fingerprint
                .Append('|').Append(property.PropertyInfo.Name)
                .Append(':').Append(property.ColumnName)
                .Append(':').Append(property.PropertyInfo.PropertyType.FullName)
                .Append(':').Append(property.Converter?.GetType().FullName);
        }

        return fingerprint.ToString();
    }

    internal List<TResult>[] ToList(IDataContext dataContext, object?[] parameters)
    {
        var (context, groups) = ResolveExecution(dataContext);
        var results = new List<TResult>[_buckets.Length];
        Parallel.ForEach(groups, new ParallelOptions
        {
            MaxDegreeOfParallelism = ShardQueryExecution.DegreeOfParallelism(_parallelism, groups.Count)
        }, group => ExecuteGroup(context, group, parameters, results));
        return results;
    }

    internal async Task<List<TResult>[]> ToListAsync(IDataContext dataContext, CancellationToken cancellationToken, object?[] parameters)
    {
        var (context, groups) = ResolveExecution(dataContext);
        var results = new List<TResult>[_buckets.Length];
        await Parallel.ForEachAsync(groups, new ParallelOptions
        {
            MaxDegreeOfParallelism = ShardQueryExecution.DegreeOfParallelism(_parallelism, groups.Count),
            CancellationToken = cancellationToken
        }, async (group, token) =>
        {
            foreach (var rows in await ExecuteGroupAsync(context, group, parameters, token).ConfigureAwait(false))
                results[rows.Position] = rows.Rows;
        }).ConfigureAwait(false);
        return results;
    }

    // The array form is the ordinary ToArray semantics: the buffered list execution, materialized
    // per bucket as arrays (empty buckets stay empty arrays), so its send budget is the list budget.
    internal TResult[][] ToArray(IDataContext dataContext, object?[] parameters)
    {
        var lists = ToList(dataContext, parameters);
        var results = new TResult[lists.Length][];
        for (var i = 0; i < lists.Length; i++)
            results[i] = lists[i].ToArray();
        return results;
    }

    internal async Task<TResult[][]> ToArrayAsync(IDataContext dataContext, CancellationToken cancellationToken, object?[] parameters)
    {
        var lists = await ToListAsync(dataContext, cancellationToken, parameters).ConfigureAwait(false);
        var results = new TResult[lists.Length][];
        for (var i = 0; i < lists.Length; i++)
            results[i] = lists[i].ToArray();
        return results;
    }

    internal int[] Count(IDataContext dataContext, object?[] parameters)
    {
        var (context, groups) = ResolveExecution(dataContext);
        var plans = PrepareCountPlans(context, CancellationToken.None);
        if (context.HasEntityAccessPolicy)
            context.PreflightPrepared(plans);

        var results = new int[_buckets.Length];
        Parallel.ForEach(groups, new ParallelOptions
        {
            MaxDegreeOfParallelism = ShardQueryExecution.DegreeOfParallelism(_parallelism, groups.Count)
        }, group =>
        {
            foreach (var (_, position) in group)
                results[position] = ExecuteCount(context, plans[position], parameters);
        });
        return results;
    }

    internal async Task<int[]> CountAsync(IDataContext dataContext, CancellationToken cancellationToken, object?[] parameters)
    {
        var (context, groups) = ResolveExecution(dataContext);
        var plans = PrepareCountPlans(context, cancellationToken);
        if (context.HasEntityAccessPolicy)
            context.PreflightPrepared(plans);

        var results = new int[_buckets.Length];
        await Parallel.ForEachAsync(groups, new ParallelOptions
        {
            MaxDegreeOfParallelism = ShardQueryExecution.DegreeOfParallelism(_parallelism, groups.Count),
            CancellationToken = cancellationToken
        }, async (group, token) =>
        {
            foreach (var (_, position) in group)
                results[position] = await ExecuteCountAsync(context, plans[position], parameters, token).ConfigureAwait(false);
        }).ConfigureAwait(false);
        return results;
    }

    internal bool[] Any(IDataContext dataContext, object?[] parameters)
    {
        var (context, groups) = ResolveExecution(dataContext);
        var plans = PrepareAnyPlans(context, CancellationToken.None);
        if (context.HasEntityAccessPolicy)
            context.PreflightPrepared(plans);

        var results = new bool[_buckets.Length];
        Parallel.ForEach(groups, new ParallelOptions
        {
            MaxDegreeOfParallelism = ShardQueryExecution.DegreeOfParallelism(_parallelism, groups.Count)
        }, group =>
        {
            foreach (var (_, position) in group)
                results[position] = ExecuteAny(context, plans[position], parameters);
        });
        return results;
    }

    internal async Task<bool[]> AnyAsync(IDataContext dataContext, CancellationToken cancellationToken, object?[] parameters)
    {
        var (context, groups) = ResolveExecution(dataContext);
        var plans = PrepareAnyPlans(context, cancellationToken);
        if (context.HasEntityAccessPolicy)
            context.PreflightPrepared(plans);

        var results = new bool[_buckets.Length];
        await Parallel.ForEachAsync(groups, new ParallelOptions
        {
            MaxDegreeOfParallelism = ShardQueryExecution.DegreeOfParallelism(_parallelism, groups.Count),
            CancellationToken = cancellationToken
        }, async (group, token) =>
        {
            foreach (var (_, position) in group)
                results[position] = await ExecuteAnyAsync(context, plans[position], parameters, token).ConfigureAwait(false);
        }).ConfigureAwait(false);
        return results;
    }

    // First/Single mirror the ordinary cardinality terminals: one server-side bounded read per
    // bucket (at most one row for First, at most two for Single) executed through the executing
    // context's First/Single terminal dispatch, so zero-row and multi-row buckets fail with the
    // same executor exceptions the ordinary per-bucket terminals produce. Buckets run grouped by
    // current owner under the same parallelism policy as Count/Any.
    internal TResult[] First(IDataContext dataContext, object?[] parameters)
    {
        var (context, groups) = ResolveExecution(dataContext);
        var plans = PrepareCardinalityPlans(context, _firstTemplates.Value);
        if (context.HasEntityAccessPolicy)
            context.PreflightPrepared(plans);

        var results = new TResult[_buckets.Length];
        Parallel.ForEach(groups, new ParallelOptions
        {
            MaxDegreeOfParallelism = ShardQueryExecution.DegreeOfParallelism(_parallelism, groups.Count)
        }, group =>
        {
            foreach (var (_, position) in group)
                results[position] = context.First(plans[position], parameters);
        });
        return results;
    }

    internal TResult[] Single(IDataContext dataContext, object?[] parameters)
    {
        var (context, groups) = ResolveExecution(dataContext);
        var plans = PrepareCardinalityPlans(context, _singleTemplates.Value);
        if (context.HasEntityAccessPolicy)
            context.PreflightPrepared(plans);

        var results = new TResult[_buckets.Length];
        Parallel.ForEach(groups, new ParallelOptions
        {
            MaxDegreeOfParallelism = ShardQueryExecution.DegreeOfParallelism(_parallelism, groups.Count)
        }, group =>
        {
            foreach (var (_, position) in group)
                results[position] = context.Single(plans[position], parameters);
        });
        return results;
    }

    // Streaming mirrors the ordinary AsAsyncEnumerable terminals: buckets run sequentially in the
    // fixed order, one buffered execution per bucket, and each vector is yielded before the next
    // bucket runs — so a partial enumeration never executes buckets it did not reach, and the
    // send budget is the ordinary streaming budget (one send per bucket on its current connection,
    // including the policy fallback). Compatibility and current routing are resolved once, at the
    // first MoveNext, before any SQL; nothing about the preparing context is retained or reused.
    internal async IAsyncEnumerable<TResult[]> AsAsyncEnumerable(
        IDataContext dataContext, [EnumeratorCancellation] CancellationToken cancellationToken, object?[] parameters)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (context, _) = ResolveExecution(dataContext);
        for (var position = 0; position < _buckets.Length; position++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rows = await ExecuteBucketAsync(context, position, parameters, cancellationToken).ConfigureAwait(false);
            yield return [.. rows];
        }
    }

    // One count plan per bucket position, prepared on the executing context exactly like the
    // ordinary authorized count prepares its terminal plans per invocation: the current
    // invocation's policies are demanded by PreflightPrepared (above) before any bucket runs,
    // and the context's plan cache reuses the rendered shape while it stays compatible.
    private IPreparedQueryCommand<int>[] PrepareCountPlans(DataContext context, CancellationToken cancellationToken)
    {
        var templates = _countTemplates.Value;
        var plans = new IPreparedQueryCommand<int>[templates.Length];
        for (var i = 0; i < plans.Length; i++)
        {
            var clone = new QueryCommand<int>(context, templates[i], forCache: false)
            {
                SingleRow = true
            };
            plans[i] = context.PrepareTerminal(clone, cancellationToken, null);
        }

        return plans;
    }

    private static int ExecuteCount(DataContext context, IPreparedQueryCommand<int> plan, object?[] parameters)
        => context.ExecuteScalar<int>(plan, parameters, throwIfNull: true);

    private static async Task<int> ExecuteCountAsync(
        DataContext context, IPreparedQueryCommand<int> plan, object?[] parameters, CancellationToken cancellationToken)
        => await context.ExecuteScalar<int>(
            plan, parameters.Select(static value => (object)value!).ToArray(), throwIfNull: true, cancellationToken).ConfigureAwait(false);

    // One EXISTS plan per bucket position, prepared on the executing context exactly like the
    // ordinary scoped Any builds its EXISTS command per invocation (PrepareScopedAny): a clone of
    // the detached inner subquery template is bound to the executing context and wrapped in a
    // fresh EXISTS outer command carrying the bucket variant and route entity. The current
    // invocation's policies are demanded by PreflightPrepared before any bucket runs.
    private IPreparedQueryCommand<bool>[] PrepareAnyPlans(DataContext context, CancellationToken cancellationToken)
    {
        var templates = _anyTemplates.Value;
        var plans = new IPreparedQueryCommand<bool>[templates.Length];
        for (var i = 0; i < plans.Length; i++)
        {
            var inner = new QueryCommand(context, templates[i], forCache: false)
            {
                IgnoreColumns = true
            };
            var outer = new QueryCommand<bool>(context, new QueryDefinition
            {
                Exp = (TableAlias _) => SqlFunctions.Sql.exists(inner),
                Logger = inner.Logger,
            })
            {
                SingleRow = true,
                MappingVariant = templates[i].MappingVariant,
                RouteEntityType = typeof(TEntity)
            };
            plans[i] = context.PrepareTerminal(outer, cancellationToken, null);
        }

        return plans;
    }

    // One cardinality plan per bucket position, prepared on the executing context exactly like the
    // ordinary authorized First/Single dispatch prepares its terminal plans per invocation: the
    // current invocation's policies are demanded by PreflightPrepared (above) before any bucket
    // runs, and the context's plan cache reuses the rendered shape while it stays compatible.
    private IPreparedQueryCommand<TResult>[] PrepareCardinalityPlans(DataContext context, QueryCommand<TResult>[] templates)
    {
        if (templates.Length != _buckets.Length)
            throw new InvalidOperationException("First/Single are only available on the prepared entity facade.");
        var plans = new IPreparedQueryCommand<TResult>[templates.Length];
        for (var i = 0; i < plans.Length; i++)
        {
            var clone = new QueryCommand<TResult>(context, templates[i], forCache: false);
            plans[i] = context.PrepareTerminal(clone, CancellationToken.None, null);
        }

        return plans;
    }

    private static bool ExecuteAny(DataContext context, IPreparedQueryCommand<bool> plan, object?[] parameters)
        => context.ExecuteScalar<bool>(plan, parameters, throwIfNull: true);

    private static async Task<bool> ExecuteAnyAsync(
        DataContext context, IPreparedQueryCommand<bool> plan, object?[] parameters, CancellationToken cancellationToken)
        => await context.ExecuteScalar<bool>(
            plan, parameters.Select(static value => (object)value!).ToArray(), throwIfNull: true, cancellationToken).ConfigureAwait(false);

    // Compatibility is established before any grouping or rendering, so a refusal can never
    // partially execute: nothing below this gate runs SQL on any shard.
    private (DataContext Context, List<List<(int Bucket, int Position)>> Groups) ResolveExecution(IDataContext dataContext)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        if (dataContext is not DataContext context)
            throw new InvalidOperationException(
                "Prepared shard fan-out execution requires a database-backed DataContext; the supplied context cannot run shard batches.");
        ObjectDisposedException.ThrowIf(context.IsDisposed, context);

        if (context.EntityVariantResolver is not IShardRouter router)
            throw new InvalidOperationException(
                "Prepared shard fan-out execution requires a context configured with a shard router (UseSharding).");
        if (!router.IsSharded(typeof(TEntity)))
            throw new InvalidOperationException(
                $"Entity '{typeof(TEntity)}' is not sharded in the executing context; it is incompatible with the prepared shard fan-out.");
        if (!Equals(PlanDialectIdentity.For(context), _dialectToken))
            throw new InvalidOperationException(
                "The executing context is incompatible with the prepared shard fan-out: its provider/dialect differs from the context that prepared it.");
        if (!string.Equals(MappingFingerprint(context), _mappingFingerprint, StringComparison.Ordinal))
            throw new InvalidOperationException(
                $"The executing context is incompatible with the prepared shard fan-out: the effective mapping for entity '{typeof(TEntity)}' differs from the context that prepared it.");

        var owners = new Dictionary<int, string>(_buckets.Length);
        foreach (var bucket in _buckets)
        {
            if ((uint)bucket >= (uint)router.BucketCount)
                throw new InvalidOperationException(
                    $"The executing context topology has {router.BucketCount} bucket(s); bucket {bucket} fixed at preparation is outside that range.");
            owners.Add(bucket, router.GetShard(bucket));
        }

        return (context, ShardQueryExecution.BucketsByShard(_buckets, owners));
    }

    private void ExecuteGroup(DataContext context, List<(int Bucket, int Position)> group, object?[] parameters, List<TResult>[] results)
    {
        if (TryExecuteBatch(context, group, parameters, results))
            return;

        foreach (var (_, position) in group)
            results[position] = ExecuteBucket(context, position, parameters);
    }

    private async Task<(int Position, List<TResult> Rows)[]> ExecuteGroupAsync(
        DataContext context, List<(int Bucket, int Position)> group, object?[] parameters, CancellationToken cancellationToken)
    {
        if (await TryExecuteBatchAsync(context, group, parameters, cancellationToken).ConfigureAwait(false) is { } batched)
            return batched;

        var rows = new (int Position, List<TResult> Rows)[group.Count];
        for (var i = 0; i < group.Count; i++)
            rows[i] = (group[i].Position, await ExecuteBucketAsync(context, group[i].Position, parameters, cancellationToken).ConfigureAwait(false));
        return rows;
    }

    private bool TryExecuteBatch(
        DataContext context, List<(int Bucket, int Position)> group, object?[] parameters, List<TResult>[] results)
    {
        // The ordinary path executes a policy-governed read per bucket (its authorized path), so
        // the prepared path must preserve that eligibility boundary instead of batching it.
        if (group.Count < 2 || context.HasEntityAccessPolicy || !context.CanBatchShardReads)
            return false;

        var steps = CloneSteps(context, group);
        if (context.TryRenderPreparedShardReadBatch(steps, CancellationToken.None) is not { } plan)
            return false;

        var bound = new PreparedBatchPlan(plan).Bind(parameters);
        var batch = context.BindVariantBatch(bound, static (executor, rendered, i) =>
            new BatchResultMaterializer<TResult>(executor.BuildBatchMapper<TResult>(rendered, i)));
        var sets = batch.Executor.ExecuteBatchResults(batch.Plan, batch.Materializers);
        foreach (var (_, position) in group)
            results[position] = (List<TResult>)sets.Read<TResult>();
        return true;
    }

    private async Task<(int Position, List<TResult> Rows)[]?> TryExecuteBatchAsync(
        DataContext context, List<(int Bucket, int Position)> group, object?[] parameters, CancellationToken cancellationToken)
    {
        // Same eligibility boundary as the synchronous path: never batch a policy-governed read
        // the ordinary path executes per bucket.
        if (group.Count < 2 || context.HasEntityAccessPolicy || !context.CanBatchShardReads)
            return null;

        var steps = CloneSteps(context, group);
        if (context.TryRenderPreparedShardReadBatch(steps, cancellationToken) is not { } plan)
            return null;

        var bound = new PreparedBatchPlan(plan).Bind(parameters);
        var batch = context.BindVariantBatch(bound, static (executor, rendered, i) =>
            new BatchResultMaterializer<TResult>(executor.BuildBatchMapper<TResult>(rendered, i)));
        var sets = await batch.Executor.ExecuteBatchResultsAsync(batch.Plan, batch.Materializers, cancellationToken).ConfigureAwait(false);
        var rows = new (int Position, List<TResult> Rows)[group.Count];
        for (var i = 0; i < group.Count; i++)
            rows[i] = (group[i].Position, (List<TResult>)sets.Read<TResult>());
        return rows;
    }

    private List<BatchStepSpec> CloneSteps(DataContext context, List<(int Bucket, int Position)> group)
    {
        var steps = new List<BatchStepSpec>(group.Count);
        foreach (var (_, position) in group)
            steps.Add(BatchStepSpec.ForResult(Clone(context, position)));
        return steps;
    }

    private QueryCommand<TResult> Clone(DataContext context, int position)
        => new(context, _templates[position], forCache: false);

    private List<TResult> ExecuteBucket(DataContext context, int position, object?[] parameters)
    {
        var prepared = Clone(context, position).PrepareBuffered(cancellationToken: CancellationToken.None);
        return prepared.ToList(context, parameters);
    }

    private async Task<List<TResult>> ExecuteBucketAsync(
        DataContext context, int position, object?[] parameters, CancellationToken cancellationToken)
    {
        var prepared = Clone(context, position).PrepareBuffered(cancellationToken: cancellationToken);
        return await prepared.ToListAsync(context, cancellationToken, parameters.Select(static value => (object)value!).ToArray()).ConfigureAwait(false);
    }
}
