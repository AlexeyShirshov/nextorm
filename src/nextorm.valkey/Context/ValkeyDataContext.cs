using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using NextORM.Core;
using Valkey.Glide;

namespace NextORM.Valkey;

/// <summary>Runs read-only queries against externally managed indexes on a standalone Valkey server.</summary>
public sealed partial class ValkeyDataContext : IDataContext, IEagerLoadingCapability, IContextEntityMetadata
{
    private readonly GlideClient? _client;
    private readonly IValkeyTransport _transport;
    private readonly bool _ownsClient;
    private readonly ConcurrentDictionary<Type, BoundValkeyMapping> _mappings = new();
    private int _disposed;

    /// <summary>Creates a query context over an existing standalone GLIDE client.</summary>
    /// <param name="client">The connected standalone client.</param>
    /// <param name="ownsClient">Whether disposing this context also disposes the client.</param>
    public ValkeyDataContext(GlideClient client, bool ownsClient)
    {
        ArgumentNullException.ThrowIfNull(client);
        _client = client;
        _ownsClient = ownsClient;
        _transport = new GlideTransport(client);
    }

    internal ValkeyDataContext(IValkeyTransport transport) => _transport = transport;

    IEntityMetadata? IContextEntityMetadata.FindMetadata(Type entityType) =>
        _mappings.TryGetValue(entityType, out var mapping) ? mapping.Metadata : null;

    IEntityMetadata IContextEntityMetadata.ConfigureMetadata<TEntity>(Action<EntityMetadataBuilder<TEntity>> configure)
    {
        ThrowIfDisposed();
        EntityMetadataStartup.NoteResolution(typeof(TEntity));
        // Startup configuration edits the actual candidate before this context-local first
        // publication; the per-entity local lock keeps competing configurations exactly-once.
        using var publicationLock = EntityMetadataStartup.AcquirePublicationLock(typeof(TEntity), "local", MappingVariant.Default);
        if (_mappings.TryGetValue(typeof(TEntity), out var existing))
            return existing.Metadata;

        var builder = new EntityMetadataBuilder<TEntity>();
        configure(builder);
        var mapping = new BoundValkeyMapping(EntityMetadataStartup.ApplyToCandidate(builder.Build(), typeof(TEntity)));
        return _mappings.GetOrAdd(typeof(TEntity), mapping).Metadata;
    }

    private BoundValkeyMapping GetMapping(Type entityType) =>
        _mappings.TryGetValue(entityType, out var mapping)
            ? mapping
            : throw new InvalidOperationException($"No Valkey mapping for '{entityType}'. Configure its index with HasValkeyIndex in From<T>(cfg).");

    /// <summary>Whether this context may retain prepared query shapes.</summary>
    public bool QueryCacheEnabled { get; set; } = true;

    /// <summary>Whether diagnostics may include sensitive values.</summary>
    public bool LogSensitiveData { get; set; }

    /// <inheritdoc/>
    public ILogger? Logger { get; init; }

    /// <inheritdoc/>
    public ILogger? CommandLogger { get; init; }

    /// <inheritdoc/>
    public Dictionary<string, object> Properties { get; } = new();

    bool IContextEnvironment.NeedMapping => true;

    bool IEagerLoadingCapability.SupportsEagerLoading => false;

    Lazy<QueryCommand<bool>>? IQueryCache.AnyCommand { get; set; }

    /// <inheritdoc/>
    public void PurgeQueryCache()
    {
        ((IQueryCache)this).AnyCommand = null;
        ClearValkeyPlans();
    }

    FromExpression? IQueryPlanner.GetFrom(Type srcType, QueryCommand? queryCommand) => new FromExpression(srcType);

    void IQueryPlanner.ResetPreparation(QueryCommand queryCommand) { }

    IPreparedQueryCommand<TResult> IQueryPlanner.GetPreparedQueryCommand<TResult>(
        QueryCommand<TResult> queryCommand, bool createEnumerator, bool storeInCache, CancellationToken cancellationToken)
        => PrepareChecked(queryCommand, storeInCache, cancellationToken);

    IPreparedQueryCommand<TResult> IDataContext.GetPreparedQueryCommand<TResult>(
        QueryCommand<TResult> queryCommand, bool createEnumerator, bool storeInCache,
        PreparedCommandCache cache, CancellationToken cancellationToken)
        => cache switch
        {
            PreparedCommandCache.Connection => PrepareChecked(queryCommand, storeInCache, cancellationToken),
            PreparedCommandCache.None => PrepareChecked(queryCommand, false, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(cache)),
        };

    private IPreparedQueryCommand<TResult> PrepareChecked<TResult>(
        QueryCommand<TResult> query, bool storeInCache, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        return Prepare(query, storeInCache && QueryCacheEnabled, cancellationToken);
    }

    private partial IPreparedQueryCommand<TResult> Prepare<TResult>(QueryCommand<TResult> query, bool storeInCache, CancellationToken cancellationToken);
    private partial IAsyncEnumerable<TResult> Read<TResult>(IPreparedQueryCommand<TResult> prepared, object?[]? args, CancellationToken cancellationToken);
    partial void ClearValkeyPlans();

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        PurgeQueryCache();
        if (_ownsClient)
            _client!.Dispose();
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        PurgeQueryCache();
        if (_ownsClient)
            await _client!.DisposeAsync().ConfigureAwait(false);
    }

    ProcedureResult IRawCommandExecutor.ExecuteRaw(string sql, params IReadOnlyList<ProcedureParameter> parameters)
        => throw RawSqlNotSupported();

    Task<ProcedureResult> IRawCommandExecutor.ExecuteRawAsync(
        string sql, IReadOnlyList<ProcedureParameter> parameters, CancellationToken cancellationToken)
        => Task.FromException<ProcedureResult>(RawSqlNotSupported());

    ProcedureResult IRawCommandExecutor.ExecuteProcedure(string name, params IReadOnlyList<ProcedureParameter> parameters)
        => throw ProcedureNotSupported();

    Task<ProcedureResult> IRawCommandExecutor.ExecuteProcedureAsync(
        string name, IReadOnlyList<ProcedureParameter> parameters, CancellationToken cancellationToken)
        => Task.FromException<ProcedureResult>(ProcedureNotSupported());

    private static NotSupportedException RawSqlNotSupported() =>
        new("The read-only Valkey query provider does not support raw SQL commands.");

    private static NotSupportedException ProcedureNotSupported() =>
        new("The read-only Valkey query provider does not support stored procedures.");
}
