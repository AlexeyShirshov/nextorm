using Microsoft.Extensions.Logging;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// Represents a query that produces values of type <typeparamref name="TResult"/> and provides methods
/// to prepare, execute, and compose that query.
/// </summary>
/// <typeparam name="TResult">The projected row, element or scalar type produced by the command.</typeparam>
public sealed partial class QueryCommand<TResult> : QueryCommand
{

    /// <summary>
    /// Initializes a command of type <typeparamref name="TResult"/> from a query shape.
    /// </summary>
    /// <param name="dataProvider">The context that executes the command, or <c>null</c> when the command is an unbound clone.</param>
    /// <param name="definition">The shape (projection, filtering, joins, grouping, sorting and provider clauses) to copy from.</param>
    public QueryCommand(IDataContext? dataProvider, QueryDefinition definition)
        : base(dataProvider, definition)
    {
        ResultType = typeof(TResult);
    }
    /// <summary>
    /// Initializes a command of type <typeparamref name="TResult"/>, optionally taking ownership of the
    /// shape's joins; see <see cref="QueryCommand"/>'s ownership-aware constructor.
    /// </summary>
    internal QueryCommand(IDataContext? dataProvider, QueryDefinition definition, bool ownJoins)
        : base(dataProvider, definition, ownJoins)
    {
        ResultType = typeof(TResult);
    }
    /// <summary>
    /// Initializes a command of type <typeparamref name="TResult"/> by transferring the shape of an
    /// existing command, without materialising a <see cref="QueryDefinition"/>; see
    /// <see cref="QueryCommand"/>'s copy constructor.
    /// </summary>
    internal QueryCommand(IDataContext? dataProvider, QueryCommand source, bool forCache)
        : base(dataProvider, source, forCache)
    {
        ResultType = typeof(TResult);
    }
    /// <summary>
    /// Initializes a command of type <typeparamref name="TResult"/> from a stack-only
    /// <see cref="QueryShape"/>; see <see cref="QueryCommand"/>'s shape constructor.
    /// </summary>
    internal QueryCommand(IDataContext? dataProvider, QueryShape shape, bool ownJoins)
        : base(dataProvider, shape, ownJoins)
    {
        ResultType = typeof(TResult);
    }
    /// <summary>
    /// Prepares the command and records <typeparamref name="TResult"/> in the result plan. The result
    /// type hash is folded into the plan key only when <paramref name="dontCalculateHash"/> is <c>false</c>.
    /// </summary>
    /// <param name="dontCalculateHash">When <c>true</c>, skips recomputing the plan hashes; the caller promises the shape is unchanged.</param>
    /// <param name="cancellationToken">A token to cancel preparation.</param>
    public override void PrepareCommand(bool dontCalculateHash, CancellationToken cancellationToken)
    {
        base.PrepareCommand(dontCalculateHash, cancellationToken);
        if (!dontCalculateHash)
        {
            // A type selection changes materialization (source rows converted to TResult) without
            // necessarily changing the SQL text, so its identity folds into the result hash.
            ResultPlanHash = TypeSelectionKind == TypeSelectionKind.None
                ? typeof(TResult).GetHashCode()
                : HashCode.Combine(typeof(TResult).GetHashCode(), TypeSelectionKind, TypeSelectionSourceType);
        }
        ResultType = typeof(TResult);
    }
    /// <summary>
    /// Prepares the command for repeated execution that materializes results.
    /// </summary>
    /// <param name="options">
    /// How the prepared command reuses its underlying command. The default is reuse per connection.
    /// </param>
    /// <param name="cancellationToken">A token to cancel preparation.</param>
    /// <returns>The prepared query command.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="options"/> carries a <see cref="PreparedCommandCache"/> value that is not defined.
    /// </exception>
    public IPreparedBufferedQueryCommand<TResult> PrepareBuffered(PrepareOptions options = default, CancellationToken cancellationToken = default)
        => new PreparedBufferedQueryCommand<TResult>(PrepareCore(options, streaming: false, cancellationToken));

    /// <summary>Prepares the command for repeated execution that streams result rows.</summary>
    /// <param name="options">How the prepared command reuses its underlying command. The default is reuse per connection.</param>
    /// <param name="cancellationToken">A token to cancel preparation.</param>
    /// <returns>The prepared streaming command.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="options"/> contains an undefined cache policy.</exception>
    public IPreparedStreamingQueryCommand<TResult> PrepareStreaming(PrepareOptions options = default, CancellationToken cancellationToken = default)
        => new PreparedStreamingQueryCommand<TResult>(PrepareCore(options, streaming: true, cancellationToken));

    private IPreparedQueryCommand<TResult> PrepareCore(PrepareOptions options, bool streaming, CancellationToken cancellationToken)
    {
        PrepareOptions.Validate(options);
        return _dataContext!.GetPreparedQueryCommand(this, streaming, false, options.Cache, cancellationToken);
    }
    /// <summary>
    /// Prepares the command and returns an async enumerator over its rows.
    /// </summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>An async enumerator over the result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerator<TResult> CreateAsyncEnumerator(params object[]? @params) => CreateAsyncEnumerator(CancellationToken.None, @params);
    /// <summary>
    /// Prepares the command and returns an async enumerator over its rows.
    /// </summary>
    /// <param name="cancellationToken">A token observed while preparing and while enumerating rows.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>An async enumerator over the result rows.</returns>
    public IAsyncEnumerator<TResult> CreateAsyncEnumerator(CancellationToken cancellationToken, params object[]? @params)
    {
        var preparedCommand = _dataContext!.GetPreparedQueryCommand(this, true, true, cancellationToken);

        return _dataContext.CreateAsyncEnumerator<TResult>(preparedCommand, @params, cancellationToken);
    }
    /// <summary>
    /// Prepares the command and returns a task producing a synchronous row enumerator.
    /// </summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing an enumerator over the result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IEnumerator<TResult>> CreateEnumeratorAsync(params object[]? @params) => CreateEnumeratorAsync(CancellationToken.None, @params);
    /// <summary>
    /// Prepares the command and returns a task producing a synchronous row enumerator.
    /// </summary>
    /// <param name="cancellationToken">A token observed while preparing and opening the reader.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing an enumerator over the result rows.</returns>
    public Task<IEnumerator<TResult>> CreateEnumeratorAsync(CancellationToken cancellationToken, params object[]? @params)
    {
        var preparedCommand = _dataContext!.GetPreparedQueryCommand(this, true, true, cancellationToken);

        return _dataContext.CreateEnumeratorAsync<TResult>(preparedCommand, @params, cancellationToken);
    }
    /// <summary>Streams the result set asynchronously using the default cancellation token.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>An async stream of the result rows.</returns>
    public IAsyncEnumerable<TResult> Pipeline(params object[] @params) => Pipeline(CancellationToken.None, @params);
    /// <summary>
    /// Streams the query results asynchronously. The query is prepared when enumeration begins.
    /// </summary>
    /// <param name="cancellationToken">A token observed while preparing and enumerating the results.</param>
    /// <param name="params">The positional SQL parameter values, in placeholder order.</param>
    /// <returns>An asynchronous stream of result rows.</returns>
    public async IAsyncEnumerable<TResult> Pipeline(
        [EnumeratorCancellation] CancellationToken cancellationToken,
        params object[] @params)
    {
        if (CollectionSlotCarrier is IAsyncCollectionSlotCarrier<TResult> carrier)
        {
            await foreach (var group in EnumerateBufferedGroupsAsync(carrier, @params, cancellationToken).ConfigureAwait(false))
                yield return group;

            yield break;
        }

        var preparedCommand = _dataContext!.GetPreparedQueryCommand(this, true, true, cancellationToken);

        await using var enumerator = _dataContext.CreateAsyncEnumerator<TResult>(preparedCommand, @params, cancellationToken);
        while (await enumerator.MoveNextAsync().ConfigureAwait(false))
            yield return enumerator.Current;
    }
    /// <summary>Returns the result set as an async stream using the default cancellation token.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>An async stream of the result rows.</returns>
    public IAsyncEnumerable<TResult> ToAsyncEnumerable(params object[] @params)
        => ToAsyncEnumerableCore(CancellationToken.None, @params);
    /// <summary>Returns the result set as an async stream, using the supplied cancellation token.</summary>
    /// <param name="cancellationToken">A token observed while preparing the query and enumerating rows.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>An async stream of the result rows.</returns>
    public IAsyncEnumerable<TResult> ToAsyncEnumerable(CancellationToken cancellationToken, params object[] @params)
        => ToAsyncEnumerableCore(cancellationToken, @params);

    // The command is prepared lazily, on the first MoveNextAsync of the returned sequence, so an
    // enumerable that is never enumerated never creates the transient streaming DbCommand. This
    // iterator is also the only terminal that promotes a projection with a live Stream/TextReader
    // member to sequential access (see DataContext.GetStreamingRowsQueryCommand).
    private async IAsyncEnumerable<TResult> ToAsyncEnumerableCore([EnumeratorCancellation] CancellationToken cancellationToken, object[] @params)
    {
        if (CollectionSlotCarrier is IAsyncCollectionSlotCarrier<TResult> carrier)
        {
            await foreach (var group in EnumerateBufferedGroupsAsync(carrier, @params, cancellationToken).ConfigureAwait(false))
                yield return group;

            yield break;
        }

        var dataContext = _dataContext!;
        var preparedCommand = dataContext is DataContext db
            ? db.GetStreamingRowsQueryCommand(this, cancellationToken)
            : dataContext.GetPreparedQueryCommand(this, true, true, cancellationToken);

        await foreach (var row in dataContext.GetAsyncEnumerable<TResult>(preparedCommand, cancellationToken, @params).ConfigureAwait(false))
            yield return row;
    }

    private static async IAsyncEnumerable<TResult> EnumerateBufferedGroupsAsync(
        IAsyncCollectionSlotCarrier<TResult> carrier, object[] args, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var groups = await carrier.ToListAsync(cancellationToken, args).ConfigureAwait(false);
        foreach (var group in groups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return group;
        }
    }

    /// <summary>
    /// Writes the query's projected rows directly to <paramref name="destination"/> as a JSON array,
    /// without materializing a <typeparamref name="TResult"/> per row. The destination is owned by the
    /// caller and is never closed. Supported on database providers only.
    /// </summary>
    /// <param name="destination">The caller-owned output stream; it remains open. If reading, serialization, writing, or cancellation fails, the original exception propagates. Already-written bytes remain; the writer does not roll them back or append a recovery tail. The writer does not call <c>Stream.Flush</c>.</param>
    /// <exception cref="NotSupportedException">The command is executed by the in-memory provider.</exception>
    public void WriteJson(Stream destination) => WriteJson(destination, new JsonStreamOptions());

    /// <summary>
    /// Writes the query's projected rows directly to <paramref name="destination"/> as JSON using
    /// <paramref name="options"/>, without materializing a <typeparamref name="TResult"/> per row. The
    /// destination is owned by the caller and is never closed. Supported on database providers only.
    /// </summary>
    /// <param name="destination">The caller-owned output stream; it remains open. If reading, serialization, writing, or cancellation fails, the original exception propagates. Already-written bytes remain; the writer does not roll them back or append a recovery tail. The writer does not call <c>Stream.Flush</c>.</param>
    /// <param name="options">The JSON container and shaping options.</param>
    /// <exception cref="NotSupportedException">The command is executed by the in-memory provider, the projection shape is not supported, or the option combination is invalid.</exception>
    public void WriteJson(Stream destination, JsonStreamOptions options)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(options);

        RequireJsonContext().WriteJson(this, destination, options, null, CancellationToken.None);
    }

    /// <summary>
    /// Asynchronously writes the query's projected rows directly to <paramref name="destination"/> as a
    /// JSON array, without materializing a <typeparamref name="TResult"/> per row. The destination is
    /// owned by the caller and is never closed. Supported on database providers only.
    /// </summary>
    /// <param name="destination">The caller-owned output stream; it remains open. If reading, serialization, writing, or cancellation fails, the original exception propagates. Already-written bytes remain; the writer does not roll them back or append a recovery tail. The writer does not call <c>Stream.Flush</c>.</param>
    /// <param name="cancellationToken">A token observed while reading rows and writing to the stream.</param>
    /// <returns>A task that completes when the whole document has been written.</returns>
    /// <exception cref="NotSupportedException">The command is executed by the in-memory provider.</exception>
    public Task WriteJsonAsync(Stream destination, CancellationToken cancellationToken = default)
        => WriteJsonAsync(destination, new JsonStreamOptions(), cancellationToken);

    /// <summary>
    /// Asynchronously writes the query's projected rows directly to <paramref name="destination"/> as
    /// JSON using <paramref name="options"/>, without materializing a <typeparamref name="TResult"/> per
    /// row. The destination is owned by the caller and is never closed. Supported on database providers only.
    /// </summary>
    /// <param name="destination">The caller-owned output stream; it remains open. If reading, serialization, writing, or cancellation fails, the original exception propagates. Already-written bytes remain; the writer does not roll them back or append a recovery tail. The writer does not call <c>Stream.Flush</c>.</param>
    /// <param name="options">The JSON container and shaping options.</param>
    /// <param name="cancellationToken">A token observed while reading rows and writing to the stream.</param>
    /// <returns>A task that completes when the whole document has been written.</returns>
    /// <exception cref="NotSupportedException">The command is executed by the in-memory provider, the projection shape is not supported, or the option combination is invalid.</exception>
    public Task WriteJsonAsync(Stream destination, JsonStreamOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(options);

        return RequireJsonContext().WriteJsonAsync(this, destination, options, null, cancellationToken);
    }

    /// <summary>
    /// Writes the query's projected rows directly to <paramref name="stream"/> as JSON using
    /// <paramref name="options"/> and binding the positional SQL parameter values in
    /// <paramref name="params"/>, without materializing a <typeparamref name="TResult"/> per row. The
    /// destination is owned by the caller and is never closed. Supported on database providers only.
    /// </summary>
    /// <param name="stream">The caller-owned output stream; it remains open. If reading, serialization, writing, or cancellation fails, the original exception propagates. Already-written bytes remain; the writer does not roll them back or append a recovery tail. The writer does not call <c>Stream.Flush</c>.</param>
    /// <param name="options">The JSON container and shaping options.</param>
    /// <param name="cancellationToken">A token observed while preparing, reading rows and writing to the stream.</param>
    /// <param name="params">
    /// The positional SQL parameter values, in the order their placeholders appear. An empty set binds
    /// nothing; a <see langword="null"/> element binds <see cref="System.DBNull"/>.
    /// </param>
    /// <exception cref="NotSupportedException">The command is executed by the in-memory provider, the projection shape is not supported, or the option combination is invalid.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    public void WriteJson(Stream stream, JsonStreamOptions options, CancellationToken cancellationToken, params ReadOnlySpan<object?> @params)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);

        var values = new object[@params.Length];
        for (var i = 0; i < @params.Length; i++)
            values[i] = @params[i]!;

        RequireJsonContext().WriteJson(this, stream, options, values, cancellationToken);
    }

    /// <summary>
    /// Asynchronously writes the query's projected rows directly to <paramref name="stream"/> as JSON
    /// using <paramref name="options"/> and binding the positional SQL parameter values in
    /// <paramref name="params"/>, without materializing a <typeparamref name="TResult"/> per row. The
    /// destination is owned by the caller and is never closed. Supported on database providers only.
    /// </summary>
    /// <param name="stream">The caller-owned output stream; it remains open. If reading, serialization, writing, or cancellation fails, the original exception propagates. Already-written bytes remain; the writer does not roll them back or append a recovery tail. The writer does not call <c>Stream.Flush</c>.</param>
    /// <param name="options">The JSON container and shaping options.</param>
    /// <param name="cancellationToken">A token observed while preparing, reading rows and writing to the stream.</param>
    /// <param name="params">
    /// The positional SQL parameter values, in the order their placeholders appear. An empty set binds
    /// nothing; a <see langword="null"/> element binds <see cref="System.DBNull"/>.
    /// </param>
    /// <returns>A task that completes when the whole document has been written.</returns>
    /// <exception cref="NotSupportedException">The command is executed by the in-memory provider, the projection shape is not supported, or the option combination is invalid.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    public Task WriteJsonAsync(Stream stream, JsonStreamOptions options, CancellationToken cancellationToken, params object?[] @params)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);

        var values = new object[@params.Length];
        for (var i = 0; i < @params.Length; i++)
            values[i] = @params[i]!;

        return RequireJsonContext().WriteJsonAsync(this, stream, options, values, cancellationToken);
    }

    // JSON streaming has no in-memory fallback: the in-memory provider has no DbDataReader and no
    // managed JsonSerializer path. Fail before the destination is touched, mirroring the LOB guard.
    private DataContext RequireJsonContext()
    {
        var disposed = _dataContext switch
        {
            DataContext db => db.IsDisposed,
            InMemoryDataContext memory => memory.IsDisposed,
            _ => false,
        };
        ObjectDisposedException.ThrowIf(disposed, nameof(DataContext));

        return _dataContext as DataContext
            ?? throw new NotSupportedException(
                "JSON streaming validation [in-memory]: WriteJson requires a database provider; the in-memory provider has no DbDataReader and does not support JSON streaming.");
    }
    /// <summary>Executes the command and returns the result set as a synchronous sequence.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A sequence over the result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerable<TResult> ToEnumerable(params object[] @params)
        => CollectionSlotCarrier is CollectionSlotCarrier<TResult> carrier and IBufferedGroupJoinCarrier
            ? EnumerateBufferedGroups(carrier, @params)
            : _dataContext!.GetEnumerable(_dataContext.GetPreparedQueryCommand(this, true, true, CancellationToken.None), @params);

    private static IEnumerable<TResult> EnumerateBufferedGroups(CollectionSlotCarrier<TResult> carrier, object[] args)
    {
        foreach (var group in carrier.ToList(args))
            yield return group;
    }

    /// <summary>
    /// Evaluates the entity access policies for this query without executing it, through the standard
    /// preparation flow: a cache hit reuses the stored plan's requirements, a cache miss builds and
    /// publishes the plan exactly like an execution would. This is the same decision execution makes,
    /// as a value instead of an exception — execution still re-checks on every run.
    /// </summary>
    /// <returns><see langword="true"/> when every policy allows the query; otherwise <see langword="false"/>. Queries without an SQL context or without any registered policy always return <see langword="true"/>.</returns>
    public bool IsAllowed()
    {
        if (DataContext is not DataContext context)
            return true;

        return context.IsAllowed(this);
    }

    /// <summary>Executes the command and materializes every row into a list, binding no parameters.</summary>
    /// <remarks>
    /// The parameterless form is the expression-tree-usable terminal: the <c>params ReadOnlySpan&lt;object?&gt;</c>
    /// overload is a ref struct and an expanded <c>params</c> collection, so a query expression tree that ends in
    /// <c>ToList()</c> cannot reference it (<c>CS8640</c>/<c>CS9226</c>). Both overloads execute the identical
    /// command; a zero-argument call simply takes this one.
    /// </remarks>
    /// <returns>A list containing all result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public List<TResult> ToList() => ToList(ReadOnlySpan<object?>.Empty);
    /// <summary>Executes the command and materializes every row into a list.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A list containing all result rows.</returns>
    public List<TResult> ToList(params ReadOnlySpan<object?> @params)
    {
        // #249 / T353: a collection-valued projection is materialized as an entity graph and projected in
        // memory, so the projected command itself never prepares or executes SQL.
        if (CollectionSlotCarrier is CollectionSlotCarrier<TResult> carrier)
            return carrier.ToList(@params);

        // I7/M3 native route: a value-agnostic shape derived from this command, the holder the miss
        // published and the current closure values bound into it. Nothing is fingerprinted, staged,
        // keyed or looked up on a hit; an ineligible command keeps the legacy path below.
        var preparedCommand = PrepareListInvocation(@params, CancellationToken.None);
        return _dataContext!.ToList<TResult>(preparedCommand, @params);
    }
    /// <summary>Executes the command asynchronously and materializes every row into a list, using the default cancellation token.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing a list of all result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<List<TResult>> ToListAsync(params object[] @params) => ToListAsyncCore(CancellationToken.None, @params);
    /// <summary>Executes the command asynchronously and materializes every row into a list.</summary>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing a list of all result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<List<TResult>> ToListAsync(CancellationToken cancellationToken, params object[] @params) => ToListAsyncCore(cancellationToken, @params);

    private Task<List<TResult>> ToListAsyncCore(CancellationToken cancellationToken, object[] @params)
    {
        if (CollectionSlotCarrier is IAsyncCollectionSlotCarrier<TResult> carrier)
            return carrier.ToListAsync(cancellationToken, @params);

        // I7/M3 native route; see ToList.
        var preparedCommand = PrepareListInvocation(@params, cancellationToken);
        return _dataContext!.ToListAsync(preparedCommand, @params, cancellationToken);
    }

    private IPreparedQueryCommand<TResult> PrepareListInvocation(ReadOnlySpan<object?> args, CancellationToken token)
    {
        if (_dataContext is not DataContext context || context is SourceDataContext)
            return _dataContext!.GetPreparedQueryCommand(this, false, true, token);

        using var activity = QueryActivities.Source.StartActivity(QueryActivities.QueryPrepare);
        using var metrics = context.BeginPreparationMetrics();
        if (NativeProjectionRoute.TryPrepare(this, args, metrics, out var probe) is { } native)
            return native;

        var prepared = context.PrepareTerminal(this, token, metrics);
        try
        {
            probe.Publish(this, prepared, metrics);
        }
        catch
        {
            metrics?.SuppressResult();
            throw;
        }
        return prepared;
    }

    /// <inheritdoc/>
    internal override List<object?> ToObjectList(ReadOnlySpan<object?> @params)
    {
        var rows = ToList(@params);
        var result = new List<object?>(rows.Count);
        foreach (var row in rows)
            result.Add(row);

        return result;
    }

    /// <inheritdoc/>
    internal override async Task<List<object?>> ToObjectListAsync(object[] @params, CancellationToken cancellationToken)
    {
        var rows = await ToListAsync(cancellationToken, @params).ConfigureAwait(false);
        var result = new List<object?>(rows.Count);
        foreach (var row in rows)
            result.Add(row);

        return result;
    }
    /// <summary>Executes the command and materializes every row into an array, binding no parameters.</summary>
    /// <remarks>
    /// The parameterless form is the expression-tree-usable terminal: the <c>params ReadOnlySpan&lt;object?&gt;</c>
    /// overload is a ref struct and an expanded <c>params</c> collection, so a query expression tree that ends in
    /// <c>ToArray()</c> cannot reference it (<c>CS8640</c>/<c>CS9226</c>). Both overloads execute the identical
    /// command; a zero-argument call simply takes this one.
    /// </remarks>
    /// <returns>An array containing all result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TResult[] ToArray() => ToArray(ReadOnlySpan<object?>.Empty);
    /// <summary>Executes the command and materializes every row into an array.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>An array containing all result rows.</returns>
    public TResult[] ToArray(params ReadOnlySpan<object?> @params) => ToList(@params).ToArray();
    /// <summary>Executes the command asynchronously and materializes every row into an array, using the default cancellation token.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing an array of all result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<TResult[]> ToArrayAsync(params object[] @params) => ToArrayAsync(CancellationToken.None, @params);
    /// <summary>Executes the command asynchronously and materializes every row into an array.</summary>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing an array of all result rows.</returns>
    public async Task<TResult[]> ToArrayAsync(CancellationToken cancellationToken, params object[] @params)
        => (await ToListAsync(cancellationToken, @params).ConfigureAwait(false)).ToArray();
    /// <summary>Executes the command and materializes the rows into a hash set.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A set containing all result rows.</returns>
    public HashSet<TResult> ToHashSet(params ReadOnlySpan<object?> @params) => new(ToList(@params));
    /// <summary>Executes the command and materializes the rows into a hash set that uses the supplied comparison.</summary>
    /// <param name="comparer">The equality comparer used to compare rows, or <c>null</c> to use the default comparer.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A set containing all result rows.</returns>
    public HashSet<TResult> ToHashSet(IEqualityComparer<TResult>? comparer, params ReadOnlySpan<object?> @params) => new(ToList(@params), comparer);
    /// <summary>Executes the command asynchronously and materializes the rows into a hash set, using the default cancellation token.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing a set of all result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<HashSet<TResult>> ToHashSetAsync(params object[] @params) => ToHashSetAsync(CancellationToken.None, @params);
    /// <summary>Executes the command asynchronously and materializes the rows into a hash set.</summary>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing a set of all result rows.</returns>
    public async Task<HashSet<TResult>> ToHashSetAsync(CancellationToken cancellationToken, params object[] @params)
        => new(await ToListAsync(cancellationToken, @params).ConfigureAwait(false));
    /// <summary>Executes the command asynchronously and materializes the rows into a hash set that uses the supplied comparison.</summary>
    /// <param name="comparer">The equality comparer used to compare rows, or <c>null</c> to use the default comparer.</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing a set of all result rows.</returns>
    public async Task<HashSet<TResult>> ToHashSetAsync(IEqualityComparer<TResult>? comparer, CancellationToken cancellationToken, params object[] @params)
        => new(await ToListAsync(cancellationToken, @params).ConfigureAwait(false), comparer);
    /// <summary>Executes the command and materializes the rows into a dictionary keyed by <paramref name="keySelector"/>.</summary>
    /// <typeparam name="TKey">The dictionary key type.</typeparam>
    /// <param name="keySelector">Maps a row to its dictionary key; keys must be unique.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A dictionary containing all result rows.</returns>
    public Dictionary<TKey, TResult> ToDictionary<TKey>(Func<TResult, TKey> keySelector, params ReadOnlySpan<object?> @params) where TKey : notnull
        => ToDictionary(keySelector, null, @params);
    /// <summary>Executes the command and materializes the rows into a dictionary keyed by <paramref name="keySelector"/>.</summary>
    /// <typeparam name="TKey">The dictionary key type.</typeparam>
    /// <param name="keySelector">Maps a row to its dictionary key; keys must be unique.</param>
    /// <param name="comparer">The equality comparer used to compare keys, or <c>null</c> to use the default comparer.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A dictionary containing all result rows.</returns>
    public Dictionary<TKey, TResult> ToDictionary<TKey>(Func<TResult, TKey> keySelector, IEqualityComparer<TKey>? comparer, params ReadOnlySpan<object?> @params) where TKey : notnull
    {
        var list = ToList(@params);
        var dict = new Dictionary<TKey, TResult>(list.Count, comparer);
        foreach (var item in list)
            dict.Add(keySelector(item), item);
        return dict;
    }
    /// <summary>Executes the command asynchronously and materializes the rows into a dictionary keyed by <paramref name="keySelector"/>, using the default cancellation token.</summary>
    /// <typeparam name="TKey">The dictionary key type.</typeparam>
    /// <param name="keySelector">Maps a row to its dictionary key; keys must be unique.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing a dictionary of all result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<Dictionary<TKey, TResult>> ToDictionaryAsync<TKey>(Func<TResult, TKey> keySelector, params object[] @params) where TKey : notnull
        => ToDictionaryAsync(keySelector, CancellationToken.None, @params);
    /// <summary>Executes the command asynchronously and materializes the rows into a dictionary keyed by <paramref name="keySelector"/>.</summary>
    /// <typeparam name="TKey">The dictionary key type.</typeparam>
    /// <param name="keySelector">Maps a row to its dictionary key; keys must be unique.</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing a dictionary of all result rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<Dictionary<TKey, TResult>> ToDictionaryAsync<TKey>(Func<TResult, TKey> keySelector, CancellationToken cancellationToken, params object[] @params) where TKey : notnull
        => ToDictionaryAsync(keySelector, null, cancellationToken, @params);
    /// <summary>Executes the command asynchronously and materializes the rows into a dictionary keyed by <paramref name="keySelector"/>.</summary>
    /// <typeparam name="TKey">The dictionary key type.</typeparam>
    /// <param name="keySelector">Maps a row to its dictionary key; keys must be unique.</param>
    /// <param name="comparer">The equality comparer used to compare keys, or <c>null</c> to use the default comparer.</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing a dictionary of all result rows.</returns>
    public async Task<Dictionary<TKey, TResult>> ToDictionaryAsync<TKey>(Func<TResult, TKey> keySelector, IEqualityComparer<TKey>? comparer, CancellationToken cancellationToken, params object[] @params) where TKey : notnull
    {
        var list = await ToListAsync(cancellationToken, @params).ConfigureAwait(false);
        var dict = new Dictionary<TKey, TResult>(list.Count, comparer);
        foreach (var item in list)
            dict.Add(keySelector(item), item);
        return dict;
    }
    /// <summary>Returns <c>true</c> when the query produces at least one row.</summary>
    /// <returns><c>true</c> if at least one row exists; otherwise <c>false</c>.</returns>
    public bool Any() => Any(ReadOnlySpan<object?>.Empty);
    /// <summary>Returns <c>true</c> when the query produces at least one row, binding the supplied parameters.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns><c>true</c> if at least one row exists; otherwise <c>false</c>.</returns>
    public bool Any(params ReadOnlySpan<object?> @params)
    {
        if (IncompatibleCastFailure() is { } failure)
            throw failure;

        if (_dataContext is SourceDataContext source)
            return source.ExecuteScalar(source.PrepareSource<bool>(this, false, CancellationToken.None, exists: true), @params, true);

        if (this is not QueryCommand<bool> queryCommand || !queryCommand.SingleRow)
        {
            // Keep IgnoreColumns set: restoring it would change ColumnsPlanHash and force a full
            // re-prepare on every call, even though the cached plan is already built.
            if (!_isPrepared || !IgnoreColumns)
            {
                IgnoreColumns = true;
                PrepareCommand(false, CancellationToken.None);
            }

            queryCommand = EntityBuilderExtensions.GetAnyCommand(_dataContext!, this);
        }

        var preparedCommand = _dataContext!.GetPreparedQueryCommand(queryCommand, false, true, CancellationToken.None);
        return _dataContext.ExecuteScalar<bool>(preparedCommand, @params, true);
    }
    /// <summary>Asynchronously returns <c>true</c> when the query produces at least one row, using the default cancellation token.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing <c>true</c> if at least one row exists; otherwise <c>false</c>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<bool> AnyAsync(params object[] @params) => AnyAsync(CancellationToken.None, @params);
    /// <summary>Asynchronously returns <c>true</c> when the query produces at least one row.</summary>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing <c>true</c> if at least one row exists; otherwise <c>false</c>.</returns>
    public async Task<bool> AnyAsync(CancellationToken cancellationToken, params object[] @params)
    {
        if (IncompatibleCastFailure() is { } failure)
            throw failure;

        if (_dataContext is SourceDataContext source)
            return await source.ExecuteScalar(source.PrepareSource<bool>(this, false, cancellationToken, exists: true),
                @params, true, cancellationToken).ConfigureAwait(false);

        if (this is not QueryCommand<bool> queryCommand || !queryCommand.SingleRow)
        {
            if (!_isPrepared || !IgnoreColumns)
            {
                IgnoreColumns = true;
                PrepareCommand(false, cancellationToken);
            }

            queryCommand = EntityBuilderExtensions.GetAnyCommand(_dataContext!, this);
        }

        var preparedCommand = _dataContext!.GetPreparedQueryCommand(queryCommand, false, true, cancellationToken);
        return await _dataContext.ExecuteScalar<bool>(preparedCommand, @params, true, cancellationToken).ConfigureAwait(false);
    }
    /// <summary>Executes the command and returns the first column of the first row as a scalar.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>The scalar value, or <c>null</c> when the query returns no rows.</returns>
    public TResult? ExecuteScalar(params ReadOnlySpan<object?> @params)
    {
        var preparedCommand = _dataContext!.GetPreparedQueryCommand(this, false, true, CancellationToken.None);
        return _dataContext.ExecuteScalar<TResult>(preparedCommand, @params, false);
    }
    /// <summary>Asynchronously executes the command and returns the first column of the first row as a scalar.</summary>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing the scalar value, or <c>null</c> when the query returns no rows.</returns>
    public Task<TResult?> ExecuteScalarAsync(CancellationToken cancellationToken, params object[] @params)
    {
        var preparedCommand = _dataContext!.GetPreparedQueryCommand(this, false, true, cancellationToken);
        return _dataContext.ExecuteScalar<TResult>(preparedCommand, @params, false, cancellationToken);
    }

    /// <summary>Returns the first row of the query and throws when it produces none.</summary>
    /// <returns>The first result row.</returns>
    public TResult First() => First(ReadOnlySpan<object?>.Empty);
    /// <summary>Returns the first row of the query, binding the supplied parameters, and throws when it produces none.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>The first result row.</returns>
    public TResult First(params ReadOnlySpan<object?> @params)
    {
        var preparedCommand = PrepareCardinalityCommand(1, CancellationToken.None);
        return _dataContext!.First(preparedCommand, @params);
    }
    /// <summary>Asynchronously returns the first row of the query, using the default cancellation token, and throws when it produces none.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing the first result row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<TResult> FirstAsync(params object[] @params) => FirstAsync(CancellationToken.None, @params);
    /// <summary>Asynchronously returns the first row of the query and throws when it produces none.</summary>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing the first result row.</returns>
    public Task<TResult> FirstAsync(CancellationToken cancellationToken, params object[] @params)
    {
        var preparedCommand = PrepareCardinalityCommand(1, cancellationToken);
        return _dataContext!.FirstAsync(preparedCommand, @params, cancellationToken);
    }
    /// <summary>Returns the first row of the query, or the default value when it produces none.</summary>
    /// <returns>The first result row, or the default value for the element type.</returns>
    public TResult? FirstOrDefault() => FirstOrDefault(ReadOnlySpan<object?>.Empty);
    /// <summary>Returns the first row of the query, binding the supplied parameters, or the default value when it produces none.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>The first result row, or the default value for the element type.</returns>
    public TResult? FirstOrDefault(params ReadOnlySpan<object?> @params)
    {
        var preparedCommand = PrepareCardinalityCommand(1, CancellationToken.None);
        return _dataContext!.FirstOrDefault(preparedCommand, @params);
    }
    /// <summary>Asynchronously returns the first row of the query using the default cancellation token, or the default value when it produces none.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing the first result row, or the default value for the element type.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<TResult?> FirstOrDefaultAsync(params object[] @params) => FirstOrDefaultAsync(CancellationToken.None, @params);
    /// <summary>Asynchronously returns the first row of the query, or the default value when it produces none.</summary>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing the first result row, or the default value for the element type.</returns>
    public Task<TResult?> FirstOrDefaultAsync(CancellationToken cancellationToken, params object[] @params)
    {
        var preparedCommand = PrepareCardinalityCommand(1, cancellationToken);
        return _dataContext!.FirstOrDefaultAsync(preparedCommand, @params, cancellationToken);
    }
    /// <summary>Returns the only row of the query and throws when it produces zero or more than one row.</summary>
    /// <returns>The single result row.</returns>
    public TResult Single() => Single(ReadOnlySpan<object?>.Empty);
    /// <summary>Returns the only row of the query, binding the supplied parameters, and throws when it produces zero or more than one row.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>The single result row.</returns>
    public TResult Single(params ReadOnlySpan<object?> @params)
    {
        var preparedCommand = PrepareCardinalityCommand(2, CancellationToken.None);
        return _dataContext!.Single(preparedCommand, @params);
    }
    /// <summary>Asynchronously returns the only row of the query using the default cancellation token, and throws when it produces zero or more than one row.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing the single result row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<TResult> SingleAsync(params object[] @params) => SingleAsync(CancellationToken.None, @params);
    /// <summary>Asynchronously returns the only row of the query and throws when it produces zero or more than one row.</summary>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing the single result row.</returns>
    public Task<TResult> SingleAsync(CancellationToken cancellationToken, params object[] @params)
    {
        var preparedCommand = PrepareCardinalityCommand(2, cancellationToken);
        return _dataContext!.SingleAsync(preparedCommand, @params, cancellationToken);
    }
    /// <summary>Returns the only row of the query, or the default value when it produces no rows; throws when it produces more than one.</summary>
    /// <returns>The single result row, or the default value for the element type when there is none.</returns>
    public TResult? SingleOrDefault() => SingleOrDefault(ReadOnlySpan<object?>.Empty);
    /// <summary>Returns the only row of the query, binding the supplied parameters, or the default value when it produces no rows; throws when it produces more than one.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>The single result row, or the default value for the element type when there is none.</returns>
    public TResult? SingleOrDefault(params ReadOnlySpan<object?> @params)
    {
        var preparedCommand = PrepareCardinalityCommand(2, CancellationToken.None);
        return _dataContext!.SingleOrDefault(preparedCommand, @params);
    }
    /// <summary>Asynchronously returns the only row of the query using the default cancellation token, or the default value when it produces no rows; throws when it produces more than one.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing the single result row, or the default value for the element type when there is none.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<TResult?> SingleOrDefaultAsync(params object[] @params) => SingleOrDefaultAsync(CancellationToken.None, @params);
    /// <summary>Asynchronously returns the only row of the query, or the default value when it produces no rows; throws when it produces more than one.</summary>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing the single result row, or the default value for the element type when there is none.</returns>
    public Task<TResult?> SingleOrDefaultAsync(CancellationToken cancellationToken, params object[] @params)
    {
        var preparedCommand = PrepareCardinalityCommand(2, cancellationToken);
        return _dataContext!.SingleOrDefaultAsync(preparedCommand, @params, cancellationToken);
    }

    private IPreparedQueryCommand<TResult> PrepareCardinalityCommand(int limit, CancellationToken token)
    {
        if (_dataContext is SourceDataContext source)
        {
            var command = Clone();
            command.Paging.Limit = Paging.Limit > 0 ? Math.Min(Paging.Limit, limit) : limit;
            return source.PrepareSource<TResult>(command, streaming: false, token);
        }

        // SQL terminals keep the bounded shape on the command so it can reuse its cached plan.
        if (Paging.Limit != limit || !_isPrepared)
        {
            if (limit == 1)
                SingleRow = true;
            Paging.Limit = limit;
            PrepareCommand(false, token);
        }
        return _dataContext!.GetPreparedQueryCommand(this, false, true, token);
    }
    /// <summary>Creates an empty command of the same concrete type, bound to this command's context.</summary>
    /// <returns>A new command used as the clone destination.</returns>
    protected override QueryCommand CreateSelf()
    {
        // Copy-constructor path: no QueryDefinition record per fluent step.
        return new QueryCommand<TResult>(_dataContext, this, forCache: false);
    }
    /// <summary>Creates an empty command of the same concrete type with the cache-safe parts of the shape, used to build a cached clone.</summary>
    /// <returns>A new command with projections, conditions and grouping stripped for the plan cache.</returns>
    protected override QueryCommand CreateSelfForClone()
    {
        // Cache clone: deep-clones the joins and clears the raw shape, without a QueryDefinition record.
        return new QueryCommand<TResult>(null, this, forCache: true);
    }
    /// <summary>
    /// Builds the command that returns the last row of the ordered query by reversing every
    /// <c>ORDER BY</c> direction and reusing the <c>First</c> path. A query without <c>ORDER BY</c>
    /// has no defined last row, so it is rejected rather than returning an arbitrary one.
    /// </summary>
    private QueryCommand<TResult> ForLast()
    {
        if (_sorting is null || _sorting.Length == 0)
            throw new InvalidOperationException("Last/LastOrDefault requires an ORDER BY; the source order is not defined without one.");

        var reversed = new Sorting[_sorting.Length];
        for (var i = 0; i < _sorting.Length; i++)
        {
            var sorting = _sorting[i];
            var flipped = sorting.ColumnIndex is int columnIndex
                ? new Sorting(columnIndex, sorting.NullsPosition, sorting.Comparison)
                : new Sorting(sorting.SortExpression!, sorting.NullsPosition, sorting.Comparison);
            flipped.Direction = sorting.Direction == OrderDirection.Asc ? OrderDirection.Desc : OrderDirection.Asc;
            // The reversed order must stay logically equivalent: flipping the direction flips which end
            // the NULL group occupies, so an explicit placement swaps too. Default stays Default (the
            // provider default is direction-aware on its own).
            flipped.NullsPosition = sorting.NullsPosition switch
            {
                NullsPosition.First => NullsPosition.Last,
                NullsPosition.Last => NullsPosition.First,
                _ => NullsPosition.Default,
            };
            flipped.PreparedExpression = sorting.PreparedExpression;
            reversed[i] = flipped;
        }

        var cmd = new QueryCommand<TResult>(_dataContext, this, forCache: false);
        cmd._sorting = reversed;
        CopyTo(cmd, true);
        cmd.ResetPreparationPreservingFrom();
        return cmd;
    }
    /// <summary>Returns the last row of the ordered query and throws when it produces none. Requires an <c>ORDER BY</c>.</summary>
    /// <returns>The last result row.</returns>
    public TResult Last() => Last(ReadOnlySpan<object?>.Empty);
    /// <summary>Returns the last row of the ordered query, binding the supplied parameters, and throws when it produces none. Requires an <c>ORDER BY</c>.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>The last result row.</returns>
    public TResult Last(params ReadOnlySpan<object?> @params) => ForLast().First(@params);
    /// <summary>Asynchronously returns the last row of the ordered query using the default cancellation token, and throws when it produces none. Requires an <c>ORDER BY</c>.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing the last result row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<TResult> LastAsync(params object[] @params) => LastAsync(CancellationToken.None, @params);
    /// <summary>Asynchronously returns the last row of the ordered query and throws when it produces none. Requires an <c>ORDER BY</c>.</summary>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing the last result row.</returns>
    public Task<TResult> LastAsync(CancellationToken cancellationToken, params object[] @params) => ForLast().FirstAsync(cancellationToken, @params);
    /// <summary>Returns the last row of the ordered query, or the default value when it produces none. Requires an <c>ORDER BY</c>.</summary>
    /// <returns>The last result row, or the default value for the element type.</returns>
    public TResult? LastOrDefault() => LastOrDefault(ReadOnlySpan<object?>.Empty);
    /// <summary>Returns the last row of the ordered query, binding the supplied parameters, or the default value when it produces none. Requires an <c>ORDER BY</c>.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>The last result row, or the default value for the element type.</returns>
    public TResult? LastOrDefault(params ReadOnlySpan<object?> @params) => ForLast().FirstOrDefault(@params);
    /// <summary>Asynchronously returns the last row of the ordered query using the default cancellation token, or the default value when it produces none. Requires an <c>ORDER BY</c>.</summary>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing the last result row, or the default value for the element type.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<TResult?> LastOrDefaultAsync(params object[] @params) => LastOrDefaultAsync(CancellationToken.None, @params);
    /// <summary>Asynchronously returns the last row of the ordered query, or the default value when it produces none. Requires an <c>ORDER BY</c>.</summary>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing the last result row, or the default value for the element type.</returns>
    public Task<TResult?> LastOrDefaultAsync(CancellationToken cancellationToken, params object[] @params) => ForLast().FirstOrDefaultAsync(cancellationToken, @params);
    /// <summary>Returns a clone of this command with a 1-based projected column added to its sort order.</summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <param name="direction">The sort direction.</param>
    /// <returns>A new command carrying the added sort.</returns>
    public QueryCommand<TResult> OrderBy(int columnIndex, OrderDirection direction)
    {
        if (columnIndex < 1) throw new ArgumentException("Column index must be greater than zero", nameof(columnIndex));

        var cmd = new QueryCommand<TResult>(_dataContext, this, forCache: false);
        cmd._sorting = _sorting is null
            ? [new Sorting(columnIndex) { Direction = direction }]
            : [.. _sorting, new Sorting(columnIndex) { Direction = direction }];
        CopyTo(cmd, true);
        cmd.ResetPreparationPreservingFrom();
        return cmd;
    }
    /// <summary>Returns a clone of this command with the 1-based column added to its sort order in ascending direction.</summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <returns>A new command carrying the added sort.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QueryCommand<TResult> OrderBy(int columnIndex) => OrderBy(columnIndex, OrderDirection.Asc);
    /// <summary>Returns a clone of this command with the 1-based column added to its sort order in descending direction.</summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <returns>A new command carrying the added sort.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QueryCommand<TResult> OrderByDescending(int columnIndex) => OrderBy(columnIndex, OrderDirection.Desc);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> added to its sort order. The
    /// expression is written over the projected result type (<typeparamref name="TResult"/>); each
    /// member is resolved to the projection expression that produced the corresponding output column.
    /// Repeated calls append keys, so the existing order is preserved.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <param name="direction">The sort direction.</param>
    /// <returns>A new command carrying the added sort.</returns>
    public QueryCommand<TResult> OrderBy(Expression<Func<TResult, object?>> orderExp, OrderDirection direction)
    {
        ArgumentNullException.ThrowIfNull(orderExp);

        var sorting = new Sorting(orderExp) { Direction = direction };
        var cmd = new QueryCommand<TResult>(_dataContext, this, forCache: false);
        cmd._sorting = _sorting is null ? [sorting] : [.. _sorting, sorting];
        CopyTo(cmd, true);
        cmd.ResetPreparationPreservingFrom();
        return cmd;
    }
    /// <summary>Returns a clone of this command with <paramref name="orderExp"/> added to its sort order in ascending direction.</summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <returns>A new command carrying the added sort.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QueryCommand<TResult> OrderBy(Expression<Func<TResult, object?>> orderExp) => OrderBy(orderExp, OrderDirection.Asc);
    /// <summary>Returns a clone of this command with <paramref name="orderExp"/> added to its sort order in descending direction.</summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <returns>A new command carrying the added sort.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QueryCommand<TResult> OrderByDescending(Expression<Func<TResult, object?>> orderExp) => OrderBy(orderExp, OrderDirection.Desc);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> appended to its sort order in the
    /// ascending direction and the requested NULL placement. Appending never replaces the existing keys.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public QueryCommand<TResult> OrderBy(Expression<Func<TResult, object?>> orderExp, NullsPosition nullsPosition)
        => OrderBy(orderExp, OrderDirection.Asc, nullsPosition);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> appended to its sort order in the
    /// given direction and the requested NULL placement. Appending never replaces the existing keys.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <param name="direction">The sort direction.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public QueryCommand<TResult> OrderBy(Expression<Func<TResult, object?>> orderExp, OrderDirection direction, NullsPosition nullsPosition)
        => AppendOrdering(orderExp ?? throw new ArgumentNullException(nameof(orderExp)), null, direction, nullsPosition, SortComparison.Default);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> appended to its sort order in the
    /// descending direction and the requested NULL placement.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QueryCommand<TResult> OrderByDescending(Expression<Func<TResult, object?>> orderExp, NullsPosition nullsPosition)
        => OrderBy(orderExp, OrderDirection.Desc, nullsPosition);
    /// <summary>
    /// Returns a clone of this command with the 1-based projected column appended to its sort order in the
    /// ascending direction and the requested NULL placement.
    /// </summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public QueryCommand<TResult> OrderBy(int columnIndex, NullsPosition nullsPosition)
        => OrderBy(columnIndex, OrderDirection.Asc, nullsPosition);
    /// <summary>
    /// Returns a clone of this command with the 1-based projected column appended to its sort order in the
    /// given direction and the requested NULL placement.
    /// </summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <param name="direction">The sort direction.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public QueryCommand<TResult> OrderBy(int columnIndex, OrderDirection direction, NullsPosition nullsPosition)
    {
        if (columnIndex < 1) throw new ArgumentException("Column index must be greater than zero", nameof(columnIndex));

        return AppendOrdering(expression: null, columnIndex, direction, nullsPosition, SortComparison.Default);
    }
    /// <summary>
    /// Returns a clone of this command with the 1-based projected column appended to its sort order in the
    /// descending direction and the requested NULL placement.
    /// </summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QueryCommand<TResult> OrderByDescending(int columnIndex, NullsPosition nullsPosition)
        => OrderBy(columnIndex, OrderDirection.Desc, nullsPosition);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> appended to its sort order in the
    /// ascending direction. Unlike a second <c>OrderBy</c>, this states explicitly that the key is a
    /// secondary one; both append to the same key list, so the resulting order is identical.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <returns>A new command carrying the added sort.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QueryCommand<TResult> ThenBy(Expression<Func<TResult, object?>> orderExp) => OrderBy(orderExp);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> appended to its sort order in the
    /// given direction. The key is appended after every existing key, never replaces one.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <param name="direction">The sort direction.</param>
    /// <returns>A new command carrying the added sort.</returns>
    public QueryCommand<TResult> ThenBy(Expression<Func<TResult, object?>> orderExp, OrderDirection direction)
        => OrderBy(orderExp, direction);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> appended to its sort order in the
    /// ascending direction and the requested NULL placement.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public QueryCommand<TResult> ThenBy(Expression<Func<TResult, object?>> orderExp, NullsPosition nullsPosition)
        => OrderBy(orderExp, nullsPosition);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> appended to its sort order in the
    /// given direction and the requested NULL placement.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <param name="direction">The sort direction.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public QueryCommand<TResult> ThenBy(Expression<Func<TResult, object?>> orderExp, OrderDirection direction, NullsPosition nullsPosition)
        => OrderBy(orderExp, direction, nullsPosition);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> appended to its sort order in the
    /// descending direction.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <returns>A new command carrying the added sort.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QueryCommand<TResult> ThenByDescending(Expression<Func<TResult, object?>> orderExp) => OrderByDescending(orderExp);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> appended to its sort order in the
    /// descending direction and the requested NULL placement.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QueryCommand<TResult> ThenByDescending(Expression<Func<TResult, object?>> orderExp, NullsPosition nullsPosition)
        => OrderByDescending(orderExp, nullsPosition);
    /// <summary>
    /// Returns a clone of this command with the 1-based projected column appended to its sort order in the
    /// ascending direction. The key is appended after every existing key.
    /// </summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <returns>A new command carrying the added sort.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QueryCommand<TResult> ThenBy(int columnIndex) => OrderBy(columnIndex);
    /// <summary>
    /// Returns a clone of this command with the 1-based projected column appended to its sort order in the
    /// given direction.
    /// </summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <param name="direction">The sort direction.</param>
    /// <returns>A new command carrying the added sort.</returns>
    public QueryCommand<TResult> ThenBy(int columnIndex, OrderDirection direction) => OrderBy(columnIndex, direction);
    /// <summary>
    /// Returns a clone of this command with the 1-based projected column appended to its sort order in the
    /// ascending direction and the requested NULL placement.
    /// </summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public QueryCommand<TResult> ThenBy(int columnIndex, NullsPosition nullsPosition) => OrderBy(columnIndex, nullsPosition);
    /// <summary>
    /// Returns a clone of this command with the 1-based projected column appended to its sort order in the
    /// given direction and the requested NULL placement.
    /// </summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <param name="direction">The sort direction.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public QueryCommand<TResult> ThenBy(int columnIndex, OrderDirection direction, NullsPosition nullsPosition)
        => OrderBy(columnIndex, direction, nullsPosition);
    /// <summary>
    /// Returns a clone of this command with the 1-based projected column appended to its sort order in the
    /// descending direction.
    /// </summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <returns>A new command carrying the added sort.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QueryCommand<TResult> ThenByDescending(int columnIndex) => OrderByDescending(columnIndex);
    /// <summary>
    /// Returns a clone of this command with the 1-based projected column appended to its sort order in the
    /// descending direction and the requested NULL placement.
    /// </summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QueryCommand<TResult> ThenByDescending(int columnIndex, NullsPosition nullsPosition)
        => OrderByDescending(columnIndex, nullsPosition);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> appended to its sort order in the
    /// ascending direction and the requested string comparison.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public QueryCommand<TResult> OrderBy(Expression<Func<TResult, object?>> orderExp, SortComparison comparison)
        => OrderBy(orderExp, OrderDirection.Asc, NullsPosition.Default, comparison);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> appended to its sort order in the
    /// given direction and the requested string comparison.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <param name="direction">The sort direction.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public QueryCommand<TResult> OrderBy(Expression<Func<TResult, object?>> orderExp, OrderDirection direction, SortComparison comparison)
        => AppendOrdering(orderExp ?? throw new ArgumentNullException(nameof(orderExp)), null, direction, NullsPosition.Default, comparison);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> appended to its sort order in the
    /// given direction, the requested NULL placement and the requested string comparison.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <param name="direction">The sort direction.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member, or <paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public QueryCommand<TResult> OrderBy(Expression<Func<TResult, object?>> orderExp, OrderDirection direction, NullsPosition nullsPosition, SortComparison comparison)
        => AppendOrdering(orderExp ?? throw new ArgumentNullException(nameof(orderExp)), null, direction, nullsPosition, comparison);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> appended to its sort order in the
    /// descending direction and the requested string comparison.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QueryCommand<TResult> OrderByDescending(Expression<Func<TResult, object?>> orderExp, SortComparison comparison)
        => OrderBy(orderExp, OrderDirection.Desc, NullsPosition.Default, comparison);
    /// <summary>
    /// Returns a clone of this command with the 1-based projected column appended to its sort order in the
    /// ascending direction and the requested string comparison.
    /// </summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public QueryCommand<TResult> OrderBy(int columnIndex, SortComparison comparison)
        => OrderBy(columnIndex, OrderDirection.Asc, NullsPosition.Default, comparison);
    /// <summary>
    /// Returns a clone of this command with the 1-based projected column appended to its sort order in the
    /// given direction and the requested string comparison.
    /// </summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <param name="direction">The sort direction.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public QueryCommand<TResult> OrderBy(int columnIndex, OrderDirection direction, SortComparison comparison)
    {
        if (columnIndex < 1) throw new ArgumentException("Column index must be greater than zero", nameof(columnIndex));

        return AppendOrdering(expression: null, columnIndex, direction, NullsPosition.Default, comparison);
    }
    /// <summary>
    /// Returns a clone of this command with the 1-based projected column appended to its sort order in the
    /// given direction, the requested NULL placement and the requested string comparison.
    /// </summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <param name="direction">The sort direction.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member, or <paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public QueryCommand<TResult> OrderBy(int columnIndex, OrderDirection direction, NullsPosition nullsPosition, SortComparison comparison)
    {
        if (columnIndex < 1) throw new ArgumentException("Column index must be greater than zero", nameof(columnIndex));

        return AppendOrdering(expression: null, columnIndex, direction, nullsPosition, comparison);
    }
    /// <summary>
    /// Returns a clone of this command with the 1-based projected column appended to its sort order in the
    /// descending direction and the requested string comparison.
    /// </summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QueryCommand<TResult> OrderByDescending(int columnIndex, SortComparison comparison)
        => OrderBy(columnIndex, OrderDirection.Desc, NullsPosition.Default, comparison);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> appended to its sort order in the
    /// ascending direction and the requested string comparison. The key is appended after every existing key.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public QueryCommand<TResult> ThenBy(Expression<Func<TResult, object?>> orderExp, SortComparison comparison)
        => OrderBy(orderExp, comparison);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> appended to its sort order in the
    /// given direction and the requested string comparison. The key is appended after every existing key.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <param name="direction">The sort direction.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public QueryCommand<TResult> ThenBy(Expression<Func<TResult, object?>> orderExp, OrderDirection direction, SortComparison comparison)
        => OrderBy(orderExp, direction, comparison);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> appended to its sort order in the
    /// given direction, the requested NULL placement and the requested string comparison. The key is appended after every existing key.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <param name="direction">The sort direction.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member, or <paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public QueryCommand<TResult> ThenBy(Expression<Func<TResult, object?>> orderExp, OrderDirection direction, NullsPosition nullsPosition, SortComparison comparison)
        => OrderBy(orderExp, direction, nullsPosition, comparison);
    /// <summary>
    /// Returns a clone of this command with <paramref name="orderExp"/> appended to its sort order in the
    /// descending direction and the requested string comparison. The key is appended after every existing key.
    /// </summary>
    /// <param name="orderExp">The key selector over the projected result.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QueryCommand<TResult> ThenByDescending(Expression<Func<TResult, object?>> orderExp, SortComparison comparison)
        => OrderByDescending(orderExp, comparison);
    /// <summary>
    /// Returns a clone of this command with the 1-based projected column appended to its sort order in the
    /// ascending direction and the requested string comparison. The key is appended after every existing key.
    /// </summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public QueryCommand<TResult> ThenBy(int columnIndex, SortComparison comparison) => OrderBy(columnIndex, comparison);
    /// <summary>
    /// Returns a clone of this command with the 1-based projected column appended to its sort order in the
    /// given direction and the requested string comparison. The key is appended after every existing key.
    /// </summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <param name="direction">The sort direction.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    public QueryCommand<TResult> ThenBy(int columnIndex, OrderDirection direction, SortComparison comparison) => OrderBy(columnIndex, direction, comparison);
    /// <summary>
    /// Returns a clone of this command with the 1-based projected column appended to its sort order in the
    /// given direction, the requested NULL placement and the requested string comparison. The key is appended after every existing key.
    /// </summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <param name="direction">The sort direction.</param>
    /// <param name="nullsPosition">Where SQL <c>NULL</c> values are placed for this key.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member, or <paramref name="nullsPosition"/> is not a defined <see cref="NullsPosition"/> member.</exception>
    public QueryCommand<TResult> ThenBy(int columnIndex, OrderDirection direction, NullsPosition nullsPosition, SortComparison comparison)
        => OrderBy(columnIndex, direction, nullsPosition, comparison);
    /// <summary>
    /// Returns a clone of this command with the 1-based projected column appended to its sort order in the
    /// descending direction and the requested string comparison. The key is appended after every existing key.
    /// </summary>
    /// <param name="columnIndex">The 1-based index of the projected column to sort by; must be greater than zero.</param>
    /// <param name="comparison">The string comparison this key sorts by; <see cref="SortComparison.Default"/> keeps the provider default.</param>
    /// <returns>A new command carrying the added sort.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="comparison"/> is not a defined <see cref="SortComparison"/> member.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public QueryCommand<TResult> ThenByDescending(int columnIndex, SortComparison comparison)
        => OrderByDescending(columnIndex, comparison);
    /// <summary>
    /// Returns a clone keeping only the row whose <paramref name="keySelector"/> value is greatest,
    /// as a single-row command (empty when this command produces no rows). Keys compare with
    /// <see cref="Comparer{TKey}.Default"/> semantics, so a <see langword="null"/> key is the
    /// smallest value and can win only when every key is <see langword="null"/>. Rows tied on the
    /// greatest key resolve deterministically: first by this command's existing ordering, then by
    /// the mapped key columns (or the remaining orderable mapped/output members when the result
    /// type has no key), so an unordered source still yields one pinned winner instead of a
    /// dialect-dependent row. The in-memory provider keeps the source enumeration order for ties.
    /// </summary>
    /// <typeparam name="TKey">The key type compared for the extremum; a tuple or anonymous key compares lexicographically component by component.</typeparam>
    /// <param name="keySelector">Selects the compared key from each row produced by this command.</param>
    /// <returns>A single-row clone carrying the extremum ordering.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">
    /// This command is already paged or is a set operation, a key component is not an orderable
    /// scalar, or no deterministic tie-break exists for the result type.
    /// </exception>
    public QueryCommand<TResult> MaxBy<TKey>(Expression<Func<TResult, TKey>> keySelector)
        => WithExtremeBy(keySelector, isMax: true);

    /// <summary>
    /// Returns a clone keeping only the row whose <paramref name="keySelector"/> value is smallest,
    /// as a single-row command (empty when this command produces no rows). Keys compare with
    /// <see cref="Comparer{TKey}.Default"/> semantics, so a <see langword="null"/> key is the
    /// smallest value and wins over every non-<see langword="null"/> key. Ties resolve exactly as
    /// documented for <see cref="MaxBy{TKey}"/>.
    /// </summary>
    /// <typeparam name="TKey">The key type compared for the extremum; a tuple or anonymous key compares lexicographically component by component.</typeparam>
    /// <param name="keySelector">Selects the compared key from each row produced by this command.</param>
    /// <returns>A single-row clone carrying the extremum ordering.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keySelector"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">
    /// This command is already paged or is a set operation, a key component is not an orderable
    /// scalar, or no deterministic tie-break exists for the result type.
    /// </exception>
    public QueryCommand<TResult> MinBy<TKey>(Expression<Func<TResult, TKey>> keySelector)
        => WithExtremeBy(keySelector, isMax: false);

    internal QueryCommand<TResult> WithExtremeBy(LambdaExpression keySelector, bool isMax)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        if (!Paging.IsEmpty || Paging.HasWithTies)
            throw new NotSupportedException(
                "MaxBy/MinBy cannot be applied to a paged command: the extremum must be taken over the composed source rows, " +
                "so page the extremal result instead, or wrap the paged command as a derived source before applying MaxBy/MinBy.");
        if (UnionQuery is not null)
            throw new NotSupportedException(
                "MaxBy/MinBy cannot be applied directly to a set-operation command: wrap the combined result as a derived source first.");
        if (DistinctOn is not null)
            throw new NotSupportedException(
                "MaxBy/MinBy cannot be applied directly to a DISTINCT ON command: its leading ordering already picks each row, so wrap the result as a derived source first.");

        var keys = ExtremeBySupport.BuildExtremeSortKeys(keySelector, isMax);
        var sourceOrdering = ExtremeBySupport.RemoveSortKeysAlreadyPresent(_sorting, keys);
        var fallback = ExtremeBySupport.BuildFallbackSortKeys<TResult>(_dataContext is InMemoryDataContext);
        fallback = ExtremeBySupport.RemoveFallbackSortKeysAlreadyPresent(fallback, keys, sourceOrdering);
        var cmd = new QueryCommand<TResult>(_dataContext, this, forCache: false);
        cmd._sorting = [.. keys, .. sourceOrdering, .. fallback];
        CopyTo(cmd, true);
        cmd.ResetPreparationPreservingFrom();
        var paging = cmd.Paging;
        paging.Limit = 1;
        paging.HasWithTies = false;
        cmd.Paging = paging;
        return cmd;
    }
    /// <summary>
    /// Appends one sort key to this command's ordering and returns the prepared clone. Shared by the
    /// additive placement overloads and the <c>ThenBy</c> family; the existing <c>OrderBy</c> overloads
    /// keep their own bodies so their behavior is unchanged.
    /// </summary>
    private QueryCommand<TResult> AppendOrdering(Expression? expression, int? columnIndex, OrderDirection direction, NullsPosition nullsPosition, SortComparison comparison)
    {
        var sorting = expression is not null
            ? new Sorting(expression, nullsPosition, comparison) { Direction = direction }
            : new Sorting(columnIndex!.Value, nullsPosition, comparison) { Direction = direction };
        var cmd = new QueryCommand<TResult>(_dataContext, this, forCache: false);
        cmd._sorting = _sorting is null ? [sorting] : [.. _sorting, sorting];
        CopyTo(cmd, true);
        cmd.ResetPreparationPreservingFrom();
        return cmd;
    }
    /// <summary>
    /// Returns a clone of this command with the maximum number of returned rows set. Unlike the
    /// builder-level limit this applies after the projection, so a grouped/aggregated query does not
    /// need the aggregate repeated in an outer query.
    /// </summary>
    /// <param name="limit">The maximum number of rows to return; zero means no limit.</param>
    /// <returns>A new command carrying the limit.</returns>
    public QueryCommand<TResult> Limit(int limit)
    {
        var paging = Paging;
        paging.Limit = limit;
        return WithPaging(paging);
    }
    /// <summary>Returns a clone of this command with the number of leading rows to skip set.</summary>
    /// <param name="offset">The number of leading rows to skip; zero starts from the first row.</param>
    /// <returns>A new command carrying the offset.</returns>
    public QueryCommand<TResult> Offset(int offset)
    {
        var paging = Paging;
        paging.Offset = offset;
        return WithPaging(paging);
    }
    /// <summary>Returns a clone of this command with both the page size and the start position set.</summary>
    /// <param name="limit">The maximum number of rows to return; zero means no limit.</param>
    /// <param name="offset">The number of leading rows to skip; zero starts from the first row.</param>
    /// <returns>A new command carrying the limit and offset.</returns>
    public QueryCommand<TResult> Page(int limit, int offset)
    {
        var paging = Paging;
        paging.Limit = limit;
        paging.Offset = offset;
        return WithPaging(paging);
    }
    private QueryCommand<TResult> WithPaging(Paging paging)
    {
        var cmd = new QueryCommand<TResult>(_dataContext, this, forCache: false);
        CopyTo(cmd, true);
        cmd.Paging = paging;
        cmd.ResetPreparationPreservingFrom();
        return cmd;
    }
    /// <summary>Returns a clone of this command that emits <c>DISTINCT</c>, removing duplicate rows from the result.</summary>
    /// <returns>A new command marked distinct.</returns>
    public QueryCommand<TResult> Distinct()
    {
        var cmd = (QueryCommand<TResult>)Clone();
        cmd.ResetPreparationPreservingFrom();
        cmd.IsDistinct = true;
        return cmd;
    }
    /// <summary>
    /// Returns a new command that keeps exactly the non-NULL elements assignable to
    /// <typeparamref name="TSelect"/> (<c>Enumerable.OfType</c> semantics), executing through this
    /// command's SQL shape. Statically decidable filtering is folded into the SQL: a scalar selection
    /// adds the element <c>IS NOT NULL</c> filter over a derived source, and a statically incompatible
    /// target selects no rows. A narrowing target (a derived type of this command's element type) is
    /// refused: the mapping carries no discriminator or subtype-union metadata identifying such rows.
    /// </summary>
    /// <typeparam name="TSelect">The type an element must be assignable to in order to be kept.</typeparam>
    /// <returns>A new command producing <typeparamref name="TSelect"/> rows.</returns>
    /// <exception cref="NotSupportedException">
    /// The target is a narrowing selection the current mapping cannot express, the command is not
    /// bound to a SQL provider, or this selection cannot be folded onto the selection the command
    /// already carries without hiding a cast failure.
    /// </exception>
    public QueryCommand<TSelect> OfType<TSelect>() => TypeSelect<TSelect>(TypeSelectionKind.OfType);
    /// <summary>
    /// Returns a new command that converts every element to <typeparamref name="TSelect"/>
    /// (<c>Enumerable.Cast</c> semantics), executing through this command's SQL shape. A compatible
    /// element is retained (a NULL element stays NULL when the target accepts it); an incompatible
    /// element, or a NULL the target cannot represent, fails the enumeration with the CLR cast failure
    /// instead of being dropped or coerced. A narrowing target (a derived type of this command's
    /// element type) is refused: the mapping carries no discriminator or subtype-union metadata
    /// identifying such rows.
    /// </summary>
    /// <typeparam name="TSelect">The type every element is converted to.</typeparam>
    /// <returns>A new command producing <typeparamref name="TSelect"/> rows.</returns>
    /// <exception cref="NotSupportedException">
    /// The target is a narrowing selection the current mapping cannot express, the command is not
    /// bound to a SQL provider, or this selection cannot be folded onto the selection the command
    /// already carries without hiding the first cast's failure.
    /// </exception>
    /// <exception cref="InvalidCastException">An element cannot be cast to <typeparamref name="TSelect"/>.</exception>
    public QueryCommand<TSelect> Cast<TSelect>() => TypeSelect<TSelect>(TypeSelectionKind.Cast);

    private QueryCommand<TSelect> TypeSelect<TSelect>(TypeSelectionKind kind)
    {
        var sourceType = typeof(TResult);
        var targetType = typeof(TSelect);
        var operation = kind == TypeSelectionKind.OfType ? "OfType" : "Cast";

        if (_dataContext is not global::NextORM.Core.DataContext)
        {
            throw new NotSupportedException(
                $"NextORM {operation} type selection from '{sourceType}' to '{targetType}' is backed by SQL providers only: " +
                "this command is not bound to a SQL data context, so no SQL translation of the selection exists.");
        }

        if (TypeSelectionKind != TypeSelectionKind.None)
            return TypeSelectChained<TSelect>(kind, operation);

        if (kind == TypeSelectionKind.OfType && sourceType == typeof(object))
        {
            // An object-typed element has no derived-source null test of its own (the `element != null`
            // predicate over an object parameter does not render), but a projection that boxes one
            // concrete element type — Select(p => (object)p.Name) — materializes rows of that concrete
            // type, so the selection runs over a command retyped to it. A projection whose element type
            // the shape cannot determine stays refused: an object-typed conditional/computed projection
            // does not translate to a derived-source column today (a plain object conditional projection
            // renders invalid SQL), so neither its element null test nor its per-row assignability can
            // be folded into the derived source.
            if (TryGetConcreteProjectionType() is { } concreteType)
            {
                var retyped = (QueryCommand)RetypeCommandAsMI.MakeGenericMethod(concreteType).Invoke(this, null)!;
                return (QueryCommand<TSelect>)OfTypeViaConcreteMI.MakeGenericMethod(concreteType, targetType)
                    .Invoke(this, [retyped])!;
            }

            throw new NotSupportedException(
                $"NextORM OfType type selection from '{sourceType}' to '{targetType}' is not backed over object-typed elements " +
                "whose concrete projected type the SQL shape does not determine: the shape carries no single concrete element " +
                "type, and an object-typed conditional projection does not translate to a derived-source column today, " +
                "so neither the element null test nor per-row assignability can be folded into the derived source. " +
                "Project the element in its concrete type first (for example Select(p => p.Name), or a homogeneous " +
                "conditional in its concrete type), then apply OfType.");
        }

        var wideningOrSame = targetType.IsAssignableFrom(sourceType);
        var narrowing = !wideningOrSame && sourceType.IsAssignableFrom(targetType);

        // A scalar Cast narrowing (int? -> int, object -> string) needs no mapping fact: the source
        // rows materialize in the source type and the per-element CLR conversion decides each row.
        // A narrowing that involves a mapped entity type stays refused below — the mapping cannot
        // identify derived rows. OfType narrowing stays refused for every pair: skipping elements
        // needs an SQL-side filter the shape cannot express for a narrowing target.
        var scalarCastNarrowing = kind == TypeSelectionKind.Cast && narrowing
            && !IsMappedEntityType(sourceType) && !IsMappedEntityType(targetType);

        if (narrowing && !scalarCastNarrowing)
        {
            throw new NotSupportedException(
                $"NextORM {operation} type selection from '{sourceType}' to '{targetType}' is not expressible over the current mapping: " +
                $"the mapping for '{sourceType}' carries no discriminator or subtype-union metadata identifying rows of type '{targetType}'. " +
                $"Query '{targetType}' through its own mapped source, or add discriminator metadata to the mapping.");
        }

        var incompatible = !wideningOrSame && !scalarCastNarrowing;
        var shapeSource = this;

        // OfType filtering that is decidable before materialization is folded into SQL over a derived
        // source: a scalar selection keeps only non-NULL elements, and a statically incompatible target
        // keeps none. Entity rows are never NULL elements of a mapped source, so a same/widening entity
        // selection needs no filter; the materializer conversion alone carries its semantics.
        if (kind == TypeSelectionKind.OfType && (incompatible || CanCarryNullElements(sourceType)))
        {
            var derived = _dataContext.From(this);
            shapeSource = incompatible
                ? derived.Where(static _ => false).ToCommand()
                : derived.Where(static (TResult element) => element != null).ToCommand();
        }

        var cmd = new QueryCommand<TSelect>(_dataContext, shapeSource, forCache: false);
        shapeSource.CopyTo(cmd, copyAll: true);
        cmd.ResetPreparationPreservingFrom();
        cmd.ResultType = targetType;
        cmd.TypeSelectionKind = kind;
        cmd.TypeSelectionSourceType = sourceType;

        // A derived wrap moves an upstream ORDER BY inside the subquery, where its order is not
        // guaranteed; reapply the source ordering on the selection result.
        if (!ReferenceEquals(shapeSource, this) && Sorting is { Length: > 0 } sorting)
            cmd.SetSorting(sorting);

        return cmd;
    }

    // A second type selection folds onto the first only where the folded single selection keeps the
    // sequential semantics exactly: the SQL filter (if any) was fixed by the first selection, and the
    // materializer converts source rows straight to the final target. Same-target selections are the
    // identity; OfType -> Cast keeps the OfType filter and converts each surviving element; OfType ->
    // OfType keeps the first filter (an incompatible final target selects no rows); Cast -> Cast folds
    // only when the first cast is widening, so no failure of the first cast can be hidden by the
    // direct conversion; Cast -> OfType folds likewise only when the first cast is widening (it
    // cannot fail, so there is no decided failure for the skip to hide), keeping the first filter
    // shape and selecting no rows for a target the source type is not assignable to. Everything else
    // is refused with the ordering limitation named, because a single-selection shape cannot express
    // a skip (or a second conversion) that must run after a cast failure has already been decided.
    private QueryCommand<TSelect> TypeSelectChained<TSelect>(TypeSelectionKind kind, string operation)
    {
        var targetType = typeof(TSelect);
        var currentType = typeof(TResult);
        var existingKind = TypeSelectionKind;
        var existingSource = TypeSelectionSourceType!;

        if (targetType == currentType)
            return FoldSelection<TSelect>(existingKind, existingSource, this);

        if (existingKind == TypeSelectionKind.OfType && kind == TypeSelectionKind.Cast)
        {
            EnsureSelectionExpressible(kind, currentType, targetType, operation);
            return FoldSelection<TSelect>(TypeSelectionKind.OfType, existingSource, this);
        }

        if (existingKind == TypeSelectionKind.OfType && kind == TypeSelectionKind.OfType)
        {
            EnsureSelectionExpressible(kind, existingSource, targetType, operation);
            var shapeSource = targetType.IsAssignableFrom(existingSource)
                ? this
                : _dataContext!.From(this).Where(static _ => false).ToCommand();
            return FoldSelection<TSelect>(TypeSelectionKind.OfType, existingSource, shapeSource);
        }

        if (existingKind == TypeSelectionKind.Cast && kind == TypeSelectionKind.Cast
            && currentType.IsAssignableFrom(existingSource))
        {
            EnsureSelectionExpressible(kind, currentType, targetType, operation);
            return FoldSelection<TSelect>(TypeSelectionKind.Cast, existingSource, this);
        }

        if (existingKind == TypeSelectionKind.Cast && kind == TypeSelectionKind.OfType
            && currentType.IsAssignableFrom(existingSource))
        {
            // The first cast is widening, so it cannot fail: there is no decided cast failure for
            // the OfType skip to hide, and the elements keep their source runtime types. The fold
            // is therefore an OfType from the original source type (no rows for a target the source
            // type is not assignable to; a mapped narrowing target keeps its discriminator refusal).
            EnsureSelectionExpressible(kind, existingSource, targetType, operation);
            // Run the selection over the original source type (the widening cast is the identity
            // on runtime values), so the normal OfType shape decides the rows: the SQL NULL filter
            // for a null-carrying source, and no rows for an incompatible target.
            var retyped = (QueryCommand)RetypeCommandAsMI.MakeGenericMethod(existingSource).Invoke(this, null)!;
            return (QueryCommand<TSelect>)OfTypeViaConcreteMI.MakeGenericMethod(existingSource, targetType)
                .Invoke(this, [retyped])!;
        }

        if (existingKind == TypeSelectionKind.Cast && kind == TypeSelectionKind.OfType)
        {
            throw new NotSupportedException(
                $"NextORM OfType type selection from '{currentType}' to '{targetType}' cannot be chained onto a Cast selection " +
                $"('Cast' from '{existingSource}'): an OfType after Cast would have to skip elements the cast already failed on, " +
                "which the SQL shape cannot express without hiding the cast failure. Apply OfType to the source command, or a single type selection.");
        }

        throw new NotSupportedException(
            $"NextORM Cast type selection from '{currentType}' to '{targetType}' cannot be chained onto a narrowing Cast selection " +
            $"('Cast' from '{existingSource}'): the first cast's failure, including a NULL the target cannot represent, must surface " +
            "before any second conversion, which a single-selection shape cannot order. Apply a single Cast to the source command.");
    }

    private void EnsureSelectionExpressible(TypeSelectionKind kind, Type fromType, Type toType, string operation)
    {
        var wideningOrSame = toType.IsAssignableFrom(fromType);
        var narrowing = !wideningOrSame && fromType.IsAssignableFrom(toType);
        var scalarCastNarrowing = kind == TypeSelectionKind.Cast && narrowing
            && !IsMappedEntityType(fromType) && !IsMappedEntityType(toType);

        if (narrowing && !scalarCastNarrowing)
        {
            throw new NotSupportedException(
                $"NextORM {operation} type selection from '{fromType}' to '{toType}' is not expressible over the current mapping: " +
                $"the mapping for '{fromType}' carries no discriminator or subtype-union metadata identifying rows of type '{toType}'. " +
                $"Query '{toType}' through its own mapped source, or add discriminator metadata to the mapping.");
        }
    }

    private QueryCommand<TSelect> FoldSelection<TSelect>(
        TypeSelectionKind foldedKind, Type foldedSource, QueryCommand<TResult> shapeSource)
    {
        var cmd = new QueryCommand<TSelect>(_dataContext, shapeSource, forCache: false);
        shapeSource.CopyTo(cmd, copyAll: true);
        cmd.ResetPreparationPreservingFrom();
        cmd.ResultType = typeof(TSelect);
        cmd.TypeSelectionKind = foldedKind;
        cmd.TypeSelectionSourceType = foldedSource;

        if (!ReferenceEquals(shapeSource, this) && Sorting is { Length: > 0 } sorting)
            cmd.SetSorting(sorting);

        return cmd;
    }

    /// <summary>
    /// The concrete element type an object-typed projection boxes, from the projection expression with
    /// boxing conversions stripped, or <see langword="null"/> when the shape determines no single
    /// concrete element type.
    /// </summary>
    private Type? TryGetConcreteProjectionType()
    {
        Expression? body = ProjectionExpression?.Body;
        while (body is UnaryExpression { NodeType: ExpressionType.Convert } convert)
            body = convert.Operand;

        return body is not null && body.Type != typeof(object) ? body.Type : null;
    }

    private QueryCommand<TConcrete> RetypeCommandAs<TConcrete>()
    {
        var cmd = new QueryCommand<TConcrete>(_dataContext, this, forCache: false);
        CopyTo(cmd, copyAll: true);
        cmd.ResetPreparationPreservingFrom();
        cmd.ResultType = typeof(TConcrete);
        cmd.TypeSelectionKind = TypeSelectionKind.None;
        cmd.TypeSelectionSourceType = null;
        return cmd;
    }

    private QueryCommand<TSelect> OfTypeViaConcrete<TConcrete, TSelect>(QueryCommand<TConcrete> source)
        => source.OfType<TSelect>();

    // Looked up on the closed QueryCommand<object> instantiation: the open-generic MetadataHandle
    // methods carry generic parameters and cannot be invoked late-bound.
    private static readonly MethodInfo RetypeCommandAsMI = typeof(QueryCommand<object>)
        .GetMethod(nameof(RetypeCommandAs), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static readonly MethodInfo OfTypeViaConcreteMI = typeof(QueryCommand<object>)
        .GetMethod(nameof(OfTypeViaConcrete), BindingFlags.NonPublic | BindingFlags.Instance)!;

    // Cache presence alone is not entity-ness: scalar types (int, string, ...) also land in the
    // process-wide metadata cache when some earlier test read them as a scalar source, and
    // treating them as mapped entities would refuse every scalar narrowing Cast depending on
    // test order. A mapped entity is a non-scalar type with registered mapped properties.
    private static bool IsMappedEntityType(Type type)
        => !RawMapperFactory.IsScalarType(type)
           && DataContextCache.Metadata.TryGetValue(type, out var metadata)
           && metadata.Properties.Count > 0;

    private static bool CanCarryNullElements(Type elementType)
    {
        if (Nullable.GetUnderlyingType(elementType) is not null)
            return true;

        return !elementType.IsValueType && RawMapperFactory.IsScalarType(elementType);
    }
    /// <summary>
    /// Returns a new command carrying statement-level query hints, for example SQL Server
    /// <c>"recompile"</c> (rendered as <c>OPTION (recompile)</c>). Repeated calls accumulate hints.
    /// A dialect that does not support query hints rejects a command that carries them when its SQL
    /// is built.
    /// </summary>
    public QueryCommand<TResult> Hint(params string[] hints)
    {
        var cmd = (QueryCommand<TResult>)Clone();
        var source = cmd._from;
        cmd.ResetPreparation();
        cmd._from = source;
        cmd.AddHints(hints);
        return cmd;
    }
    /// <summary>
    /// Returns a new command carrying a query tag, rendered as a block comment (<c>/* tag */</c>)
    /// immediately after the <c>SELECT</c> keyword so the statement is identifiable in logs, profilers
    /// and server-side query stores. The tag is independent of <see cref="Hint(System.String[])"/>: it is
    /// a plain comment, not an optimizer hint, and it is rendered on every SQL provider. Line breaks and
    /// the comment delimiters <c>*/</c> and <c>/*</c> are neutralised, so the tag cannot break out of the
    /// comment. The tag is part of the plan key; passing <c>null</c> or an empty string clears it.
    /// </summary>
    /// <param name="tag">The tag text to render, or <c>null</c> to clear the tag.</param>
    /// <returns>A new command carrying the tag.</returns>
    public QueryCommand<TResult> WithTag(string? tag)
    {
        var cmd = (QueryCommand<TResult>)Clone();
        var source = cmd._from;
        cmd.ResetPreparation();
        cmd._from = source;
        cmd.Tag = string.IsNullOrEmpty(tag) ? null : tag;
        return cmd;
    }
    /// <summary>
    /// Overrides identifier quoting for this command: when <paramref name="value"/> is <c>true</c>,
    /// physical table and column names are quoted with the provider's delimiter (<c>"id"</c> on
    /// PostgreSQL/SQLite, <c>[id]</c> on SQL Server, `` `id` `` on MySQL/MariaDB/ClickHouse); when
    /// <c>false</c>, names are emitted verbatim. Without a call the command inherits the context
    /// default set with <c>DataContextBuilder.UseQuotedIdentifiers</c>.
    /// </summary>
    public QueryCommand<TResult> WithQuotedIdentifiers(bool value = true)
    {
        var cmd = (QueryCommand<TResult>)Clone();
        var source = cmd._from;
        cmd.ResetPreparation();
        cmd._from = source;
        cmd.QuoteIdentifiers = value;
        return cmd;
    }
    /// <summary>
    /// Overrides the naming convention for this command: auto-derived table and column names are
    /// translated through <paramref name="convention"/> (for example
    /// <see cref="SnakeCaseNamingConvention.Instance"/>), while names declared with
    /// <c>[SqlTable]</c>/<c>[Column]</c> or a fluent mapping stay verbatim. Without a call the command
    /// inherits the context default set with <c>DataContextBuilder.UseNamingConvention</c>.
    /// </summary>
    public QueryCommand<TResult> WithNamingConvention(INamingConvention? convention)
    {
        var cmd = (QueryCommand<TResult>)Clone();
        var source = cmd._from;
        cmd.ResetPreparation();
        cmd._from = source;
        cmd.NamingConvention = convention;
        return cmd;
    }
    /// <summary>
    /// Overrides the letter case in which this command's SQL keywords are emitted: <c>Upper</c> renders
    /// <c>SELECT ... FROM ...</c>, <c>Lower</c> renders <c>select ... from ...</c>. Without a call the
    /// command inherits the context default set with <c>DataContextBuilder.UseKeywordCase</c>.
    /// Identifiers, string literals, function names, type names and raw SQL are never affected.
    /// </summary>
    public QueryCommand<TResult> WithKeywordCase(KeywordCase keywordCase = global::NextORM.Core.KeywordCase.Upper)
    {
        var cmd = (QueryCommand<TResult>)Clone();
        var source = cmd._from;
        cmd.ResetPreparation();
        cmd._from = source;
        cmd.KeywordCase = keywordCase;
        return cmd;
    }
    /// <summary>
    /// Overrides the command timeout in seconds for this command: the value is applied to the
    /// underlying database command and takes precedence over the context default set with
    /// <c>DataContextBuilder.UseCommandTimeout</c>. A value of zero or less means the provider default.
    /// The override participates in the plan-cache key, so two otherwise identical commands with
    /// different timeouts do not share a cached command and the value never leaks to another command.
    /// </summary>
    /// <param name="seconds">The command timeout in seconds; zero or less uses the provider default.</param>
    /// <returns>A new command carrying the timeout override.</returns>
    public QueryCommand<TResult> WithCommandTimeout(int seconds)
    {
        var cmd = (QueryCommand<TResult>)Clone();
        var source = cmd._from;
        cmd.ResetPreparation();
        cmd._from = source;
        cmd.CommandTimeout = seconds > 0 ? seconds : null;
        return cmd;
    }
    /// <summary>
    /// Attaches a SQL Server <c>FOR JSON</c> clause so the whole result set is returned as one JSON
    /// document (<c>FOR JSON PATH</c> by default), and returns the command for further composition or
    /// SQL inspection. Prefer <see cref="ForJson(ForJsonMode, string, bool, object[])"/> to execute
    /// the query and read the document. A dialect that does not support the clause rejects the command
    /// when its SQL is built.
    /// </summary>
    /// <param name="mode">Whether the output is shaped by the projection aliases (<see cref="ForJsonMode.Path"/>) or the table structure (<see cref="ForJsonMode.Auto"/>).</param>
    /// <param name="root">An optional <c>ROOT('name')</c> wrapper around the document, or <c>null</c> for none.</param>
    /// <param name="includeNullValues">Whether null-valued properties are emitted (<c>INCLUDE_NULL_VALUES</c>).</param>
    /// <returns>A new command carrying the <c>FOR JSON</c> clause.</returns>
    public QueryCommand<TResult> WithForJson(ForJsonMode mode = ForJsonMode.Path, string? root = null, bool includeNullValues = false)
    {
        var cmd = (QueryCommand<TResult>)Clone();
        cmd.ResetPreparationPreservingFrom();
        cmd.ForJsonClause = new ForJsonClause(mode, root, includeNullValues);
        return cmd;
    }
    /// <summary>
    /// Attaches a SQL Server <c>FOR XML</c> clause so the whole result set is returned as one XML
    /// document (<c>FOR XML PATH</c> by default), and returns the command for further composition or
    /// SQL inspection. Prefer <see cref="ForXml(ForXmlMode, string, string, bool, object[])"/> to
    /// execute the query and read the document. A dialect that does not support the clause rejects the
    /// command when its SQL is built, and combining it with <see cref="WithForJson"/> throws.
    /// </summary>
    /// <param name="mode">The <c>FOR XML</c> shaping mode (<c>RAW</c>, <c>AUTO</c>, <c>EXPLICIT</c> or <c>PATH</c>).</param>
    /// <param name="elementName">The row element name for <c>RAW</c>/<c>PATH</c>, or <c>null</c> for the default.</param>
    /// <param name="root">An optional <c>ROOT('name')</c> wrapper around the document, or <c>null</c> for none.</param>
    /// <param name="elements">Whether columns are emitted as child elements (<c>ELEMENTS</c>).</param>
    /// <returns>A new command carrying the <c>FOR XML</c> clause.</returns>
    public QueryCommand<TResult> WithForXml(ForXmlMode mode = ForXmlMode.Path, string? elementName = null, string? root = null, bool elements = false)
    {
        var cmd = (QueryCommand<TResult>)Clone();
        cmd.ResetPreparationPreservingFrom();
        cmd.ForXmlClause = new ForXmlClause(mode, elementName, root, elements);
        return cmd;
    }
    /// <summary>
    /// Executes the query and returns the whole result set as one JSON document (SQL Server
    /// <c>FOR JSON</c>). The projection drives the document shape in <see cref="ForJsonMode.Path"/> and
    /// the table structure drives it in <see cref="ForJsonMode.Auto"/>; the query's own element type is
    /// irrelevant because the database returns a single document column. This is a terminal operator,
    /// so it does not apply an implicit <c>TOP 1</c>: the document covers the entire result set.
    /// </summary>
    /// <param name="mode">Whether the output is shaped by the projection aliases (<see cref="ForJsonMode.Path"/>) or the table structure (<see cref="ForJsonMode.Auto"/>).</param>
    /// <param name="root">An optional <c>ROOT('name')</c> wrapper around the document, or <c>null</c> for none.</param>
    /// <param name="includeNullValues">Whether null-valued properties are emitted (<c>INCLUDE_NULL_VALUES</c>).</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>The JSON document, or <c>null</c> when the query produced no rows (SQL Server <c>FOR JSON</c> yields SQL NULL for an empty result set).</returns>
    public string? ForJson(ForJsonMode mode = ForJsonMode.Path, string? root = null, bool includeNullValues = false, params object[]? @params)
        => ExecuteDocument(WithForJson(mode, root, includeNullValues), @params);
    /// <summary>
    /// Asynchronously executes the query and returns the entire result set as one JSON document (SQL Server
    /// <c>FOR JSON</c>). Projection aliases shape <see cref="ForJsonMode.Path"/> output; the table structure
    /// shapes <see cref="ForJsonMode.Auto"/> output. The query's <typeparamref name="TResult"/> is not the
    /// document type, and this terminal does not apply an implicit <c>TOP 1</c>.
    /// </summary>
    /// <param name="mode">Whether the output is shaped by the projection aliases (<see cref="ForJsonMode.Path"/>) or the table structure (<see cref="ForJsonMode.Auto"/>).</param>
    /// <param name="root">An optional <c>ROOT('name')</c> wrapper around the document, or <c>null</c> for none.</param>
    /// <param name="includeNullValues">Whether null-valued properties are emitted (<c>INCLUDE_NULL_VALUES</c>).</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing the JSON document, or <c>null</c> when the query produced no rows.</returns>
    public Task<string?> ForJsonAsync(ForJsonMode mode = ForJsonMode.Path, string? root = null, bool includeNullValues = false, CancellationToken cancellationToken = default, params object[]? @params)
        => ExecuteDocumentAsync(WithForJson(mode, root, includeNullValues), @params, cancellationToken);
    /// <summary>
    /// Executes the query and returns the whole result set as one XML document (SQL Server
    /// <c>FOR XML</c>). This is a terminal operator, so it does not apply an implicit <c>TOP 1</c>: the
    /// document covers the entire result set.
    /// </summary>
    /// <param name="mode">The <c>FOR XML</c> shaping mode (<c>RAW</c>, <c>AUTO</c>, <c>EXPLICIT</c> or <c>PATH</c>).</param>
    /// <param name="elementName">The row element name for <c>RAW</c>/<c>PATH</c>, or <c>null</c> for the default.</param>
    /// <param name="root">An optional <c>ROOT('name')</c> wrapper around the document, or <c>null</c> for none.</param>
    /// <param name="elements">Whether columns are emitted as child elements (<c>ELEMENTS</c>).</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>The XML document, or <c>null</c> when the query produced no rows.</returns>
    public string? ForXml(ForXmlMode mode = ForXmlMode.Path, string? elementName = null, string? root = null, bool elements = false, params object[]? @params)
        => ExecuteDocument(WithForXml(mode, elementName, root, elements), @params);
    /// <summary>
    /// Asynchronously executes the query and returns the entire result set as one XML document (SQL Server
    /// <c>FOR XML</c>). This terminal does not apply an implicit <c>TOP 1</c>.
    /// </summary>
    /// <param name="mode">The <c>FOR XML</c> shaping mode (<c>RAW</c>, <c>AUTO</c>, <c>EXPLICIT</c> or <c>PATH</c>).</param>
    /// <param name="elementName">The row element name for <c>RAW</c>/<c>PATH</c>, or <c>null</c> for the default.</param>
    /// <param name="root">An optional <c>ROOT('name')</c> wrapper around the document, or <c>null</c> for none.</param>
    /// <param name="elements">Whether columns are emitted as child elements (<c>ELEMENTS</c>).</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <param name="params">Positional parameter values, bound in the order they appear in the SQL.</param>
    /// <returns>A task producing the XML document, or <c>null</c> when the query produced no rows.</returns>
    public Task<string?> ForXmlAsync(ForXmlMode mode = ForXmlMode.Path, string? elementName = null, string? root = null, bool elements = false, CancellationToken cancellationToken = default, params object[]? @params)
        => ExecuteDocumentAsync(WithForXml(mode, elementName, root, elements), @params, cancellationToken);

    private string? ExecuteDocument(QueryCommand<TResult> documentCommand, object[]? @params)
    {
        object[] boundParams = @params ?? [];
        return CreateDocumentCommand(documentCommand).ExecuteScalar(boundParams);
    }

    private async Task<string?> ExecuteDocumentAsync(QueryCommand<TResult> documentCommand, object[]? @params, CancellationToken cancellationToken)
    {
        object[] boundParams = @params ?? [];
        return await CreateDocumentCommand(documentCommand).ExecuteScalarAsync(cancellationToken, boundParams).ConfigureAwait(false);
    }

    private QueryCommand<string> CreateDocumentCommand(QueryCommand<TResult> configured)
    {
        if (_dataContext is not NextORM.Core.DataContext)
            throw new NotSupportedException("FOR JSON / FOR XML requires a relational database provider.");

        var cmd = new QueryCommand<string>(_dataContext, configured, forCache: false);
        configured.CopyTo(cmd, true);
        cmd.ForJsonClause = configured.ForJsonClause;
        cmd.ForXmlClause = configured.ForXmlClause;
        cmd.DocumentMode = true;
        cmd.ResetPreparationPreservingFrom();
        return cmd;
    }
    /// <summary>Returns a clone of this command combined with <paramref name="queryCommand"/> through <c>UNION</c> (duplicates removed).</summary>
    /// <typeparam name="T">The project type of the second operand.</typeparam>
    /// <param name="queryCommand">The second operand of the set operation.</param>
    /// <returns>A new command carrying the set operation.</returns>
    public QueryCommand<TResult> Union<T>(QueryCommand<T> queryCommand)
    {
        var cmd = (QueryCommand<TResult>)Clone();
        // Clone drops the execution-only IgnoreColumns flag (see CopyTo); the operand's
        // wildcard shape is preparation state for this operation, so preserve it (#494).
        cmd.IgnoreColumns = IgnoreColumns;
        // ResetPreparation clears _from; a typed-CTE source stores its ColumnShape there, so preserve
        // it (as Hint/WithTag do) or the set operation's first operand would lose its source and fail
        // to prepare when that source is not a mapped entity.
        var source = cmd._from;
        cmd.ResetPreparation();
        cmd._from = source;
        cmd.SetOperation(queryCommand, UnionType.Distinct);
        return cmd;
    }
    /// <summary>Returns a clone of this command combined with <paramref name="queryCommand"/> through <c>UNION ALL</c> (duplicates preserved).</summary>
    /// <typeparam name="T">The project type of the second operand.</typeparam>
    /// <param name="queryCommand">The second operand of the set operation.</param>
    /// <returns>A new command carrying the set operation.</returns>
    public QueryCommand<TResult> UnionAll<T>(QueryCommand<T> queryCommand)
    {
        var cmd = (QueryCommand<TResult>)Clone();
        // Clone drops the execution-only IgnoreColumns flag (see CopyTo); the operand's
        // wildcard shape is preparation state for this operation, so preserve it (#494).
        cmd.IgnoreColumns = IgnoreColumns;
        // ResetPreparation clears _from; a typed-CTE source stores its ColumnShape there, so preserve
        // it (as Hint/WithTag do) or the set operation's first operand would lose its source and fail
        // to prepare when that source is not a mapped entity.
        var source = cmd._from;
        cmd.ResetPreparation();
        cmd._from = source;
        cmd.SetOperation(queryCommand, UnionType.All);
        return cmd;
    }
    /// <summary>Returns a clone of this command combined with <paramref name="queryCommand"/> through <c>INTERSECT</c> (distinct rows present in both operands).</summary>
    /// <typeparam name="T">The project type of the second operand.</typeparam>
    /// <param name="queryCommand">The second operand of the set operation.</param>
    /// <returns>A new command carrying the set operation.</returns>
    public QueryCommand<TResult> Intersect<T>(QueryCommand<T> queryCommand)
    {
        var cmd = (QueryCommand<TResult>)Clone();
        // Clone drops the execution-only IgnoreColumns flag (see CopyTo); the operand's
        // wildcard shape is preparation state for this operation, so preserve it (#494).
        cmd.IgnoreColumns = IgnoreColumns;
        // ResetPreparation clears _from; a typed-CTE source stores its ColumnShape there, so preserve
        // it (as Hint/WithTag do) or the set operation's first operand would lose its source and fail
        // to prepare when that source is not a mapped entity.
        var source = cmd._from;
        cmd.ResetPreparation();
        cmd._from = source;
        cmd.SetOperation(queryCommand, UnionType.Intersect);
        return cmd;
    }
    /// <summary>Returns a clone of this command combined with <paramref name="queryCommand"/> through <c>INTERSECT ALL</c> (duplicates preserved).</summary>
    /// <typeparam name="T">The project type of the second operand.</typeparam>
    /// <param name="queryCommand">The second operand of the set operation.</param>
    /// <returns>A new command carrying the set operation.</returns>
    public QueryCommand<TResult> IntersectAll<T>(QueryCommand<T> queryCommand)
    {
        var cmd = (QueryCommand<TResult>)Clone();
        // Clone drops the execution-only IgnoreColumns flag (see CopyTo); the operand's
        // wildcard shape is preparation state for this operation, so preserve it (#494).
        cmd.IgnoreColumns = IgnoreColumns;
        // ResetPreparation clears _from; a typed-CTE source stores its ColumnShape there, so preserve
        // it (as Hint/WithTag do) or the set operation's first operand would lose its source and fail
        // to prepare when that source is not a mapped entity.
        var source = cmd._from;
        cmd.ResetPreparation();
        cmd._from = source;
        cmd.SetOperation(queryCommand, UnionType.IntersectAll);
        return cmd;
    }
    /// <summary>Returns a clone of this command combined with <paramref name="queryCommand"/> through <c>EXCEPT</c> (distinct rows of this command not present in the other).</summary>
    /// <typeparam name="T">The project type of the second operand.</typeparam>
    /// <param name="queryCommand">The second operand of the set operation.</param>
    /// <returns>A new command carrying the set operation.</returns>
    public QueryCommand<TResult> Except<T>(QueryCommand<T> queryCommand)
    {
        var cmd = (QueryCommand<TResult>)Clone();
        // Clone drops the execution-only IgnoreColumns flag (see CopyTo); the operand's
        // wildcard shape is preparation state for this operation, so preserve it (#494).
        cmd.IgnoreColumns = IgnoreColumns;
        // ResetPreparation clears _from; a typed-CTE source stores its ColumnShape there, so preserve
        // it (as Hint/WithTag do) or the set operation's first operand would lose its source and fail
        // to prepare when that source is not a mapped entity.
        var source = cmd._from;
        cmd.ResetPreparation();
        cmd._from = source;
        cmd.SetOperation(queryCommand, UnionType.Except);
        return cmd;
    }
    /// <summary>Returns a clone of this command combined with <paramref name="queryCommand"/> through <c>EXCEPT ALL</c> (duplicates preserved).</summary>
    /// <typeparam name="T">The project type of the second operand.</typeparam>
    /// <param name="queryCommand">The second operand of the set operation.</param>
    /// <returns>A new command carrying the set operation.</returns>
    public QueryCommand<TResult> ExceptAll<T>(QueryCommand<T> queryCommand)
    {
        var cmd = (QueryCommand<TResult>)Clone();
        // Clone drops the execution-only IgnoreColumns flag (see CopyTo); the operand's
        // wildcard shape is preparation state for this operation, so preserve it (#494).
        cmd.IgnoreColumns = IgnoreColumns;
        // ResetPreparation clears _from; a typed-CTE source stores its ColumnShape there, so preserve
        // it (as Hint/WithTag do) or the set operation's first operand would lose its source and fail
        // to prepare when that source is not a mapped entity.
        var source = cmd._from;
        cmd.ResetPreparation();
        cmd._from = source;
        cmd.SetOperation(queryCommand, UnionType.ExceptAll);
        return cmd;
    }

    /// <summary>Returns a clone of this command combined with the rows projected from <typeparamref name="TEntity"/> by <paramref name="selector"/> through <c>UNION</c> (duplicates removed).</summary>
    /// <typeparam name="TEntity">The entity type of the second operand's source.</typeparam>
    /// <param name="selector">Projection from <typeparamref name="TEntity"/> to <typeparamref name="TResult"/>; must not be <see langword="null"/>.</param>
    /// <returns>A new command carrying the set operation.</returns>
    /// <remarks>
    /// This overload builds the second operand from <typeparamref name="TEntity"/>, projects it with
    /// <paramref name="selector"/>, and combines it with this command using <c>UNION</c>. If a
    /// <see langword="null"/> literal is ambiguous, cast it to
    /// <c>Expression&lt;Func&lt;TEntity, TResult&gt;&gt;</c> to select this overload; it then throws
    /// <see cref="ArgumentNullException"/>. Cast to <see cref="QueryCommand{TResult}"/> to select the
    /// command overload.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="selector"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">This command is not bound to a data context.</exception>
    public QueryCommand<TResult> Union<TEntity>(Expression<Func<TEntity, TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        if (_dataContext is null)
            throw new InvalidOperationException("This query command is not bound to a data context.");
        return Union(_dataContext.From<TEntity>().Select(selector));
    }

    /// <summary>Returns a clone of this command combined with the rows projected from <typeparamref name="TEntity"/> by <paramref name="selector"/> through <c>UNION ALL</c> (duplicates preserved).</summary>
    /// <typeparam name="TEntity">The entity type of the second operand's source.</typeparam>
    /// <param name="selector">Projection from <typeparamref name="TEntity"/> to <typeparamref name="TResult"/>; must not be <see langword="null"/>.</param>
    /// <returns>A new command carrying the set operation.</returns>
    /// <remarks>
    /// This overload builds the second operand from <typeparamref name="TEntity"/>, projects it with
    /// <paramref name="selector"/>, and combines it with this command using <c>UNION ALL</c>. If a
    /// <see langword="null"/> literal is ambiguous, cast it to
    /// <c>Expression&lt;Func&lt;TEntity, TResult&gt;&gt;</c> to select this overload; it then throws
    /// <see cref="ArgumentNullException"/>. Cast to <see cref="QueryCommand{TResult}"/> to select the
    /// command overload.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="selector"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">This command is not bound to a data context.</exception>
    public QueryCommand<TResult> UnionAll<TEntity>(Expression<Func<TEntity, TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        if (_dataContext is null)
            throw new InvalidOperationException("This query command is not bound to a data context.");
        return UnionAll(_dataContext.From<TEntity>().Select(selector));
    }

    /// <summary>Returns a clone of this command combined with the rows projected from <typeparamref name="TEntity"/> by <paramref name="selector"/> through <c>INTERSECT</c> (distinct rows present in both operands).</summary>
    /// <typeparam name="TEntity">The entity type of the second operand's source.</typeparam>
    /// <param name="selector">Projection from <typeparamref name="TEntity"/> to <typeparamref name="TResult"/>; must not be <see langword="null"/>.</param>
    /// <returns>A new command carrying the set operation.</returns>
    /// <remarks>
    /// This overload builds the second operand from <typeparamref name="TEntity"/>, projects it with
    /// <paramref name="selector"/>, and combines it with this command using <c>INTERSECT</c>. If a
    /// <see langword="null"/> literal is ambiguous, cast it to
    /// <c>Expression&lt;Func&lt;TEntity, TResult&gt;&gt;</c> to select this overload; it then throws
    /// <see cref="ArgumentNullException"/>. Cast to <see cref="QueryCommand{TResult}"/> to select the
    /// command overload.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="selector"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">This command is not bound to a data context.</exception>
    public QueryCommand<TResult> Intersect<TEntity>(Expression<Func<TEntity, TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        if (_dataContext is null)
            throw new InvalidOperationException("This query command is not bound to a data context.");
        return Intersect(_dataContext.From<TEntity>().Select(selector));
    }

    /// <summary>Returns a clone of this command combined with the rows projected from <typeparamref name="TEntity"/> by <paramref name="selector"/> through <c>INTERSECT ALL</c> (duplicates preserved).</summary>
    /// <typeparam name="TEntity">The entity type of the second operand's source.</typeparam>
    /// <param name="selector">Projection from <typeparamref name="TEntity"/> to <typeparamref name="TResult"/>; must not be <see langword="null"/>.</param>
    /// <returns>A new command carrying the set operation.</returns>
    /// <remarks>
    /// This overload builds the second operand from <typeparamref name="TEntity"/>, projects it with
    /// <paramref name="selector"/>, and combines it with this command using <c>INTERSECT ALL</c>. If a
    /// <see langword="null"/> literal is ambiguous, cast it to
    /// <c>Expression&lt;Func&lt;TEntity, TResult&gt;&gt;</c> to select this overload; it then throws
    /// <see cref="ArgumentNullException"/>. Cast to <see cref="QueryCommand{TResult}"/> to select the
    /// command overload.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="selector"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">This command is not bound to a data context.</exception>
    public QueryCommand<TResult> IntersectAll<TEntity>(Expression<Func<TEntity, TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        if (_dataContext is null)
            throw new InvalidOperationException("This query command is not bound to a data context.");
        return IntersectAll(_dataContext.From<TEntity>().Select(selector));
    }

    /// <summary>Returns a clone of this command combined with the rows projected from <typeparamref name="TEntity"/> by <paramref name="selector"/> through <c>EXCEPT</c> (distinct rows of this command not present in the other).</summary>
    /// <typeparam name="TEntity">The entity type of the second operand's source.</typeparam>
    /// <param name="selector">Projection from <typeparamref name="TEntity"/> to <typeparamref name="TResult"/>; must not be <see langword="null"/>.</param>
    /// <returns>A new command carrying the set operation.</returns>
    /// <remarks>
    /// This overload builds the second operand from <typeparamref name="TEntity"/>, projects it with
    /// <paramref name="selector"/>, and combines it with this command using <c>EXCEPT</c>. If a
    /// <see langword="null"/> literal is ambiguous, cast it to
    /// <c>Expression&lt;Func&lt;TEntity, TResult&gt;&gt;</c> to select this overload; it then throws
    /// <see cref="ArgumentNullException"/>. Cast to <see cref="QueryCommand{TResult}"/> to select the
    /// command overload.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="selector"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">This command is not bound to a data context.</exception>
    public QueryCommand<TResult> Except<TEntity>(Expression<Func<TEntity, TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        if (_dataContext is null)
            throw new InvalidOperationException("This query command is not bound to a data context.");
        return Except(_dataContext.From<TEntity>().Select(selector));
    }

    /// <summary>Returns a clone of this command combined with the rows projected from <typeparamref name="TEntity"/> by <paramref name="selector"/> through <c>EXCEPT ALL</c> (duplicates preserved).</summary>
    /// <typeparam name="TEntity">The entity type of the second operand's source.</typeparam>
    /// <param name="selector">Projection from <typeparamref name="TEntity"/> to <typeparamref name="TResult"/>; must not be <see langword="null"/>.</param>
    /// <returns>A new command carrying the set operation.</returns>
    /// <remarks>
    /// This overload builds the second operand from <typeparamref name="TEntity"/>, projects it with
    /// <paramref name="selector"/>, and combines it with this command using <c>EXCEPT ALL</c>. If a
    /// <see langword="null"/> literal is ambiguous, cast it to
    /// <c>Expression&lt;Func&lt;TEntity, TResult&gt;&gt;</c> to select this overload; it then throws
    /// <see cref="ArgumentNullException"/>. Cast to <see cref="QueryCommand{TResult}"/> to select the
    /// command overload.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="selector"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">This command is not bound to a data context.</exception>
    public QueryCommand<TResult> ExceptAll<TEntity>(Expression<Func<TEntity, TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        if (_dataContext is null)
            throw new InvalidOperationException("This query command is not bound to a data context.");
        return ExceptAll(_dataContext.From<TEntity>().Select(selector));
    }

    /// <summary>
    /// Returns a clone of this command prepared to carry a set operation: the clone drops the
    /// execution-only <c>IgnoreColumns</c> loss and the prepared state, while keeping a typed-CTE
    /// source stored in <c>_from</c> (resetting preparation would lose it).
    /// </summary>
    private QueryCommand<TResult> CloneForSetOperation()
    {
        // A keyed operation applied to an already-combined command wraps that command as a derived
        // source first, so composition stays left-associative: in `(a.Except(b)).UnionBy(c)` the
        // keyed union combines the rows of `a.Except(b)` with `c`, instead of binding `b` and `c`
        // as the keyed operands of a flat branch.
        var operand = UnionQuery is null ? this : WrapCombinedForKeyedOperation();
        var cmd = (QueryCommand<TResult>)operand.Clone();
        cmd.IgnoreColumns = operand.IgnoreColumns;
        var source = cmd._from;
        cmd.ResetPreparation();
        cmd._from = source;
        return cmd;
    }

    private QueryCommand<TResult> WrapCombinedForKeyedOperation()
    {
        if (_dataContext is null)
            throw new InvalidOperationException(
                "A keyed set operation applied to a combined command requires a data context to wrap it; wrap the combined command with From(...) first.");
        return _dataContext.From(this).ToCommand();
    }

    /// <summary>
    /// Returns a clone of this command combined with <paramref name="other"/> through a keyed union:
    /// rows are deduplicated by the key that <paramref name="keySelector"/> computes for each element,
    /// and the first occurrence of each key wins (left side first, then the right side in encounter
    /// order). Two rows whose keys are both <see langword="null"/> share one key.
    /// </summary>
    /// <typeparam name="TKey">The key type computed by <paramref name="keySelector"/>.</typeparam>
    /// <param name="other">The second operand; must project the same element type as this command.</param>
    /// <param name="keySelector">The key selector applied to elements of both sides; must not be <see langword="null"/>.</param>
    /// <returns>A new command carrying the keyed union.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> or <paramref name="keySelector"/> is <see langword="null"/>.</exception>
    public QueryCommand<TResult> UnionBy<TKey>(QueryCommand<TResult> other, Expression<Func<TResult, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(other);
        ArgumentNullException.ThrowIfNull(keySelector);
        var cmd = CloneForSetOperation();
        cmd.SetOperation(other, UnionType.UnionBy, keySelector, keySelector);
        return cmd;
    }

    /// <summary>
    /// Returns a clone of this command combined with the keys of <paramref name="otherKeys"/> through
    /// a keyed intersect: first-occurrence rows of this command whose key (computed by
    /// <paramref name="keySelector"/>) appears among <paramref name="otherKeys"/>. Two <see langword="null"/>
    /// keys match each other.
    /// </summary>
    /// <typeparam name="TKey">The key type computed by <paramref name="keySelector"/> and projected by <paramref name="otherKeys"/>.</typeparam>
    /// <param name="otherKeys">A command projecting the keys to intersect with; must not be <see langword="null"/>.</param>
    /// <param name="keySelector">The key selector applied to this command's elements; must not be <see langword="null"/>.</param>
    /// <returns>A new command carrying the keyed intersect.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="otherKeys"/> or <paramref name="keySelector"/> is <see langword="null"/>.</exception>
    public QueryCommand<TResult> IntersectBy<TKey>(QueryCommand<TKey> otherKeys, Expression<Func<TResult, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(otherKeys);
        ArgumentNullException.ThrowIfNull(keySelector);
        var cmd = CloneForSetOperation();
        cmd.SetOperation(otherKeys, UnionType.IntersectBy, keySelector, null);
        return cmd;
    }

    /// <summary>
    /// Returns a clone of this command combined with the keys of <paramref name="otherKeys"/> through
    /// a keyed except: first-occurrence rows of this command whose key (computed by
    /// <paramref name="keySelector"/>) does not appear among <paramref name="otherKeys"/>. Two
    /// <see langword="null"/> keys match each other, so a <see langword="null"/> key on the right
    /// excludes the <see langword="null"/>-keyed rows on the left.
    /// </summary>
    /// <typeparam name="TKey">The key type computed by <paramref name="keySelector"/> and projected by <paramref name="otherKeys"/>.</typeparam>
    /// <param name="otherKeys">A command projecting the keys to exclude; must not be <see langword="null"/>.</param>
    /// <param name="keySelector">The key selector applied to this command's elements; must not be <see langword="null"/>.</param>
    /// <returns>A new command carrying the keyed except.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="otherKeys"/> or <paramref name="keySelector"/> is <see langword="null"/>.</exception>
    public QueryCommand<TResult> ExceptBy<TKey>(QueryCommand<TKey> otherKeys, Expression<Func<TResult, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(otherKeys);
        ArgumentNullException.ThrowIfNull(keySelector);
        var cmd = CloneForSetOperation();
        cmd.SetOperation(otherKeys, UnionType.ExceptBy, keySelector, null);
        return cmd;
    }

    /// <summary>
    /// Clone of this command with the set operation removed, so the first operand of a
    /// <c>UNION</c>/<c>INTERSECT</c>/<c>EXCEPT</c> can be executed independently.
    /// </summary>
    internal QueryCommand<TResult> CloneWithoutUnion()
    {
        var cmd = (QueryCommand<TResult>)Clone();
        cmd.ClearUnion();
        cmd.ResetPreparationPreservingFrom();
        return cmd;
    }

    /// <summary>
    /// Wraps this command as an ordinary (non-recursive) common table expression declared under
    /// <paramref name="name"/>. The returned descriptor is read with
    /// <see cref="DataContextExtensions.From{T}(IDataContext, Cte{T})"/>; the CTE keeps this command as
    /// its body and the projection shape <typeparamref name="TResult"/> as its readable columns, so
    /// member access on the typed source resolves to this command's output columns. The descriptor is a
    /// typed projection source, not a mapped entity. Recursion is not part of this API: use the legacy
    /// <c>WithRecursive</c> string API for recursive CTEs.
    /// </summary>
    /// <param name="name">The name the CTE is declared under and referenced by in <c>from</c>.</param>
    /// <returns>An immutable descriptor of the declared CTE.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <c>null</c> or empty.</exception>
    public Cte<TResult> AsCte(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        return new Cte<TResult>(this, name);
    }

    /// <summary>
    /// Wraps this command as the anchor of a recursive common table expression declared under
    /// <paramref name="name"/>. <paramref name="step"/> is invoked <b>exactly once</b>, during this
    /// call, with a typed self-reference bound to the anchor's shape; the returned step query is
    /// combined with the anchor as <c>anchor UNION ALL step</c>. The descriptor is read with
    /// <see cref="DataContextExtensions.From{T}(IDataContext, Cte{T})"/>. No recursion-depth hint is
    /// emitted by this overload. Legacy <c>WithRecursive</c> behavior is unchanged.
    /// </summary>
    /// <param name="name">The name the CTE is declared under and referenced by in <c>from</c>.</param>
    /// <param name="step">Builds the recursive step from the typed self-reference; invoked once.</param>
    /// <returns>An immutable descriptor of the recursive CTE.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <c>null</c> or empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="step"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="step"/> returned <see langword="null"/>.</exception>
    public Cte<TResult> AsRecursiveCte(string name, Func<CteReference<TResult>, QueryCommand<TResult>> step)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(step);

        return Cte<TResult>.CreateRecursive(this, name, step, null);
    }

    /// <summary>
    /// Wraps this command as the anchor of a recursive common table expression with an explicit
    /// recursion-depth limit. See the two-argument <c>AsRecursiveCte</c> overload for the callback
    /// contract. <paramref name="maxRecursion"/> is required (no default): it is
    /// rendered only by dialects that expose a depth option (SQL Server
    /// <c>option (maxrecursion n)</c>) and ignored by the others, matching legacy <c>WithRecursive</c>
    /// semantics; omitting the hint is expressed by the two-argument overload.
    /// </summary>
    /// <param name="name">The name the CTE is declared under and referenced by in <c>from</c>.</param>
    /// <param name="step">Builds the recursive step from the typed self-reference; invoked once.</param>
    /// <param name="maxRecursion">The recursion-depth limit (SQL Server <c>maxrecursion n</c>); required.</param>
    /// <returns>An immutable descriptor of the recursive CTE.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <c>null</c> or empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="step"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="step"/> returned <see langword="null"/>.</exception>
    public Cte<TResult> AsRecursiveCte(string name, Func<CteReference<TResult>, QueryCommand<TResult>> step, int maxRecursion)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(step);

        return Cte<TResult>.CreateRecursive(this, name, step, maxRecursion);
    }

    /// <summary>
    /// Resets the prepared state while preserving the from-expression. <see cref="QueryCommand.ResetPreparation"/>
    /// clears <c>_from</c>, but a typed-CTE (or equivalent projection-source) read stores its
    /// <c>ColumnShape</c> marker there; an operator that resets after cloning must restore it, exactly
    /// like the set-operation methods, or preparation re-derives a mapped source from entity metadata
    /// and fails for a non-mapped projection type.
    /// </summary>
    private void ResetPreparationPreservingFrom()
    {
        var source = _from;
        ResetPreparation();
        _from = source;
    }

}
