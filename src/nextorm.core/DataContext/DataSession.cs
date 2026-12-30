using Microsoft.Extensions.Logging;
using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Data;
using System.Data.Common;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace NextORM.Core;

/// <summary>
/// Base class for database-backed contexts. Owns the connection lifecycle, the shared query-plan
/// cache and the execution/planning collaborators, and exposes the terminal operators over prepared
/// commands. Providers derive from it and supply the SQL dialect, the connection factory and
/// parameter creation.
/// </summary>
public abstract class DataSession : IDataSession, IConnectionManager, ITransactionManager, IRoutedTransactionManager, IMutationExecutor, IGrantedMutationExecutor, IBulkInsertExecutor, IBatchExecutor
{
    private bool _disposed;
    private readonly ContextEnvironment _environment;
    internal IEntityMetadataProvider EntityMetadataProvider { get; }
    internal IEntityVariantResolver EntityVariantResolver { get; }
    private readonly Version? _serverVersion;
    private readonly NextORM.Core.EagerLoadMode _eagerLoadMode;
    private readonly QueryCache _queryCache;
    private readonly DbConnectionManager _connectionManager;
    private readonly ConnectionHooks _connectionHooks;
    private readonly LoggingOptions _connectionLogging;
    private readonly IReadOnlyDictionary<string, IHostTopology> _topologies;
    private readonly RouteTable _routes;
    // The topology that serves unrouted commands, raw SQL and the context transaction. Its host is
    // resolved once when the context is created: the context owns exactly one connection besides the
    // routed hosts, and that connection is the default topology's.
    private readonly string? _defaultTopologyName;
    private readonly ConcurrentDictionary<string, DbConnectionManager> _hostConnectionManagers = new(StringComparer.Ordinal);
    // Hosts the caller pinned by topology name, and the host a routed transaction is bound to. A routed
    // transaction pins lazily: the entry disappears once its transaction is over.
    private readonly ConcurrentDictionary<string, string> _pinnedHosts = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _transactionPins = new(StringComparer.Ordinal);
    private readonly QueryExecutor _executor;
    private readonly QueryPlanner _planner;
    private readonly InterceptorHooks _interceptors;
    // One bounded terminal-plan cache shared by every terminal kind (JSON row writers and CSV column
    // plans) of this context: a single LRU of capacity TerminalPlanCache.Capacity, tagged by kind. A
    // repeated warm export does not recompile the same plan. Entries are pure delegates (no reader,
    // destination or command) and are invalidated on PurgeQueryCache or by the process-wide
    // DataSessionCache.Clear generation.
    private readonly TerminalPlanCache _terminalPlans = new();
    private readonly JsonRowWriterCache _jsonRowWriters;

    internal IQueryPreparationInterceptor[] PreparationInterceptors { get; }

    internal PreparationMetrics? BeginPreparationMetrics()
        => PreparationInterceptors.Length == 0 ? null : new(PreparationInterceptors);

    // Four-argument interface dispatch is synchronous. Pass the outer scope to the base
    // implementation without changing the public signature or bypassing reimplementations.
    [ThreadStatic]
    private static (DataSession? Context, QueryCommand? Command, PreparationMetrics? Metrics) _terminalPreparation;

    /// <summary>
    /// Creates a context from builder options (logger factory, mapping mode, naming convention and
    /// identifier quoting). The connection is created lazily by the provider on first use.
    /// </summary>
    /// <param name="optionsBuilder">The options collected from <c>DataSessionBuilder</c>.</param>
    public DataSession(DataSessionBuilder optionsBuilder)
        : this(null, null, optionsBuilder)
    {
    }

    /// <summary>
    /// Creates a context with an optional connection string or a caller-supplied connection. A string
    /// produces a connection the context owns and disposes; a supplied connection is used as-is and
    /// is not disposed by the context (the caller keeps ownership).
    /// </summary>
    /// <param name="connectionString">Connection string used to create a context-owned connection, or <see langword="null"/>.</param>
    /// <param name="providedConnection">An already-created connection owned by the caller, or <see langword="null"/>.</param>
    /// <param name="optionsBuilder">The options collected from <c>DataSessionBuilder</c>.</param>
    protected DataSession(string? connectionString, DbConnection? providedConnection, DataSessionBuilder optionsBuilder)
        : this(connectionString, providedConnection, optionsBuilder, logConnectionString: true)
    {
    }

    internal DataSession(string? connectionString, DbConnection? providedConnection, DataSessionBuilder optionsBuilder, bool logConnectionString)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);

        // Ambient state (loggers, mapping mode, property bag) lives in its own collaborator, shared
        // with the in-memory context; the context keeps only its lifecycle and provider hooks.
        _environment = new ContextEnvironment(
            optionsBuilder.LoggerFactory,
            GetType(),
            needMapping: true,
            optionsBuilder.ShouldLogSensitiveData,
            optionsBuilder.QuoteIdentifiers,
            optionsBuilder.NamingConvention,
            optionsBuilder.KeywordCase,
            optionsBuilder.MultilineBatchSql,
            optionsBuilder.CommandTimeout);
        EntityMetadataProvider = optionsBuilder.EntityMetadataProvider;
        EntityVariantResolver = optionsBuilder.EntityVariantResolver;

        QueryCacheEnabled = optionsBuilder.QueryCacheEnabled;
        if (this is not SourceDataSession)
        {
            Interlocked.CompareExchange(ref _rawSqlPolicy, RawSqlAllowed, RawSqlUnconfigured);
            FreezeEntityAccessPolicies();
        }

        // The context-wide default eager-load strategy is snapshotted here; it never mutates a
        // static/global value, so two contexts can carry different defaults concurrently.
        _eagerLoadMode = optionsBuilder.EagerLoadMode;

        _queryCache = new QueryCache(QueryPlanStore.Clear);

        // The JSON adapter shares the one combined terminal-plan cache of this context.
        _jsonRowWriters = new JsonRowWriterCache(_terminalPlans);

        // Interceptors are created once and shared with every axis, so a per-instance
        // AddInterceptor is visible to the connection, planning and execution paths alike.
        _interceptors = new InterceptorHooks(optionsBuilder.QueryInterceptors, optionsBuilder.ConnectionInterceptors, optionsBuilder.EntityAccessPolicies);
        PreparationInterceptors = optionsBuilder.PreparationInterceptors;

        // The connection axis owns the connection state machine; the provider keeps its two hooks on
        // the context and they are passed in as delegates (bound here, never invoked during
        // construction). `connectionString`/`providedConnection` differ in ownership: the context
        // disposes only the connection it creates from the string.
        _connectionHooks = new ConnectionHooks(CreateDbConnection, OnConnectionCreated);
        _connectionLogging = new LoggingOptions(_environment.Logger, LogSensitiveData: logConnectionString && _environment.LogSensitiveData);
        _topologies = optionsBuilder.Topologies;
        _routes = optionsBuilder.Routes;

        // A structural rule naming an unregistered topology is a configuration error: report it before
        // the first command instead of on the first routed one.
        foreach (var declaredTopology in optionsBuilder.Routes.DeclaredTopologies)
        {
            if (!_topologies.ContainsKey(declaredTopology))
            {
                throw new InvalidOperationException(
                    $"A routing rule points at topology '{declaredTopology}', which is not registered. " +
                    "Register it with AddTopology (or UseDataRouting) before creating the context.");
            }
        }
        // The context's own connection is the default topology's host. A routed context therefore gets
        // its connection from the builder, never from the constructor: passing both a connection string
        // and a routing configuration would leave two answers to "where do unrouted commands run".
        if (_topologies.Count > 0)
        {
            if (connectionString is not null || providedConnection is not null)
            {
                throw new InvalidOperationException(
                    "This builder configures routing, so the context is created from the builder alone: its " +
                    "connection comes from the default topology. Do not pass a connection string or a connection " +
                    "to the context constructor; register the fallback with UseDefaultTopology instead.");
            }

            _defaultTopologyName = optionsBuilder.DefaultTopologyName
                ?? throw new InvalidOperationException(
                    "Routing is configured but no default topology is set. Commands that no rule routes, raw SQL " +
                    "and the context transaction run on the default topology; set it with UseDefaultTopology.");

            if (!_topologies.TryGetValue(_defaultTopologyName, out var defaultTopology))
            {
                throw new InvalidOperationException(
                    $"The default topology '{_defaultTopologyName}' is not registered. Register it with AddTopology " +
                    "(or UseDataRouting) before creating the context.");
            }

            var defaultRoute = new TopologyContext(MappingVariant.Default, CommandKind.Read);
            if (!defaultTopology.TryGetHost(in defaultRoute, out var defaultHost)
                || string.IsNullOrWhiteSpace(defaultHost.ConnectionString))
            {
                throw new InvalidOperationException(
                    $"Topology '{_defaultTopologyName}' is the default topology but did not return a host with a " +
                    "connection string. The default topology must serve one connection; a single connection " +
                    "string is the simplest one.");
            }

            connectionString = defaultHost.ConnectionString;
        }
        else if (optionsBuilder.DefaultTopologyName is not null)
        {
            throw new InvalidOperationException(
                $"The default topology '{optionsBuilder.DefaultTopologyName}' is not registered. Register it with " +
                "AddTopology (or UseDataRouting) before creating the context.");
        }

        _connectionManager = new DbConnectionManager(
            this,
            _connectionHooks,
            connectionString,
            providedConnection,
            _connectionLogging,
            () => Dialect.SupportsTransactions,
            () => Dialect.SupportsSavepoints,
            _interceptors);

        // Bound once: parameter creation is handed to the execution/planning layers as a delegate
        // instead of passing the context itself, so they no longer depend on the concrete DataSession
        // (F6). Binding the abstract method keeps the provider override on the dispatch path, and a
        // field avoids allocating a delegate per command.
        _createParam = CreateParam;
        _createParamSimple = CreateParam;
        _createProcedureParam = CreateProcedureParameter;
        _createProcedureParamSimple = CreateProcedureParameter;

        // The execution axis receives everything through its constructor (connection role, parameter
        // factory, logging config, disposal state) so it never sees the concrete context.
        _executor = new QueryExecutor(
            this,
            _connectionManager,
            ManagerFor,
            _createParam,
            _createParamSimple,
            _createProcedureParam,
            _createProcedureParamSimple,
            new LoggingOptions(_environment.Logger, LogSensitiveData: _environment.LogSensitiveData, LogParams: _environment.LogParams),
            () => _disposed,
            manager => manager is DbConnectionManager dbConnectionManager ? dbConnectionManager.CurrentTransaction : _connectionManager.CurrentTransaction,
            _interceptors,
            GetDialect);

        // The planning axis gets the provider hooks as delegates and invokes them lazily: calling the
        // abstract/virtual members here would run derived code before the derived constructor.
        Func<SelectExpression, Expression, Expression> mapColumn = MapColumnExpression;
        var mapperMethod = mapColumn.Method;
        UsesContextBoundColumnMapping = mapperMethod.DeclaringType != typeof(DataSession)
            && !mapperMethod.IsDefined(typeof(ContextIndependentColumnMappingAttribute), inherit: false);
        _planner = new QueryPlanner(
            this,
            GetDialect,
            GetType(),
            new ProviderHooks(mapColumn, _createParam, _createParamSimple),
            new LoggingOptions(_environment.Logger, _environment.ResultSetEnumeratorLogger, _environment.LogSensitiveData, QueryFilterLogger: _environment.QueryFilterLogger),
            EntityMetadataProvider,
            EntityVariantResolver);
    }

    /// <summary>
    /// Creates a context as <see cref="DataSession(string?, DbConnection?, DataSessionBuilder)"/> and
    /// snapshots the provider server <paramref name="serverVersion"/> once. A version-aware provider
    /// passes it here and builds its dialect from <see cref="ServerVersion"/>.
    /// </summary>
    /// <param name="connectionString">Connection string used to create a context-owned connection, or <see langword="null"/>.</param>
    /// <param name="providedConnection">An already-created connection owned by the caller, or <see langword="null"/>.</param>
    /// <param name="optionsBuilder">The options collected from <c>DataSessionBuilder</c>.</param>
    /// <param name="serverVersion">The provider server version to snapshot, or <see langword="null"/> for unset.</param>
    protected DataSession(string? connectionString, DbConnection? providedConnection, DataSessionBuilder optionsBuilder, Version? serverVersion)
        : this(connectionString, providedConnection, optionsBuilder)
        => _serverVersion = serverVersion;

    private readonly Func<DbCommand, string, object?, DbParameter> _createParam;
    private readonly Func<string, object?, DbParameter> _createParamSimple;
    private readonly Func<DbCommand, ProcedureParameter, DbParameter> _createProcedureParam;
    private readonly Func<ProcedureParameter, DbParameter> _createProcedureParamSimple;

    /// <summary>
    /// Whether prepared plans may be stored in and reused from the plan cache. Initialized from
    /// <c>DataSessionBuilder.UseQueryCache</c> (default <see langword="true"/>); setting it to
    /// <see langword="false"/> makes every preparation pass <c>storeInCache: false</c> without touching
    /// the sticky <see cref="QueryCommand.Cache"/> flag on a shared command.
    /// </summary>
    public bool QueryCacheEnabled { get; set; } = true;

    /// <summary>
    /// Fills default-valued writable properties of reference-type entities from active equality
    /// query filters before INSERT and bulk INSERT. Defaults to <see langword="false"/>.
    /// With this option enabled, preparing a write can modify the supplied entities, even if
    /// validation or execution later fails. Non-default values still undergo normal validation.
    /// </summary>
    public bool FillInsertValuesFromQueryFilters { get; set; }

    // Late-bound provider hooks: only the delegates are created in the constructor, never the values.
    private ISqlDialect GetDialect() => Dialect;

    internal bool UsesContextBoundColumnMapping { get; }

    /// <summary>
    /// SQL dialect used to render queries. Supplied by the provider; SQL generation depends on this
    /// interface rather than on the context itself.
    /// </summary>
    public abstract ISqlDialect Dialect { get; }

    /// <summary>
    /// The provider server version this context was configured for, or <see langword="null"/> when the
    /// provider is version-agnostic (the default). Snapshotted once at construction and immutable for
    /// the context's lifetime; a version-aware provider builds its dialect from it.
    /// </summary>
    protected Version? ServerVersion => _serverVersion;

    /// <summary>Logger for the context's own diagnostic messages, or <see langword="null"/> when no logger factory was configured.</summary>
    public ILogger? Logger => _environment.Logger;
    /// <summary>Logger category used to trace executed commands and their parameters.</summary>
    public ILogger? CommandLogger => _environment.CommandLogger;
    /// <summary>Whether projected rows must be materialised into CLR objects.</summary>
    public bool NeedMapping => _environment.NeedMapping;
    /// <summary>
    /// Whether this context quotes physical identifiers by default (set with
    /// <c>DataSessionBuilder.UseQuotedIdentifiers</c>). A command can override it with
    /// <c>WithQuotedIdentifiers</c>.
    /// </summary>
    public bool QuoteIdentifiers => _environment.QuoteIdentifiers;
    /// <summary>
    /// Convention applied to auto-derived table and column names by default (set with
    /// <c>DataSessionBuilder.UseNamingConvention</c>), or <see langword="null"/> to emit CLR names
    /// verbatim. A command can override it with <c>WithNamingConvention</c>.
    /// </summary>
    public INamingConvention? NamingConvention => _environment.NamingConvention;
    /// <summary>
    /// The letter case in which this context emits SQL keywords by default (set with
    /// <c>DataSessionBuilder.UseKeywordCase</c>). A command can override it with
    /// <c>WithKeywordCase</c>.
    /// </summary>
    public KeywordCase KeywordCase => _environment.KeywordCase;
    /// <summary>
    /// Whether rendered batch SQL places each statement on its own line (set with
    /// <c>DataSessionBuilder.UseMultilineBatchSql</c>). Defaults to <see langword="false"/>
    /// (statements joined on one line with <c>"; "</c>).
    /// </summary>
    public bool MultilineBatchSql => _environment.MultilineBatchSql;
    /// <summary>
    /// The context-wide default command timeout in seconds (set with
    /// <c>DataSessionBuilder.UseCommandTimeout</c>), or <see langword="null"/> when no timeout is
    /// configured and the provider default applies. A command can override it with
    /// <c>WithCommandTimeout</c>.
    /// </summary>
    public int? CommandTimeout => _environment.CommandTimeout;
    /// <summary>
    /// The context-wide default eager-load strategy applied to <c>LoadWith</c> collections when a query
    /// declares no explicit mode (set with <c>DataSessionBuilder.UseEagerLoadMode</c>). Defaults to
    /// <see cref="EagerLoadMode.SplitQuery"/>. A query-level <c>LoadWith(..., mode)</c> overrides it.
    /// </summary>
    public EagerLoadMode EagerLoadMode => _eagerLoadMode;
    /// <summary>User-owned bag of arbitrary state attached to this context.</summary>
    public Dictionary<string, object> Properties => _environment.Properties;
    /// <summary>
    /// Lazily created, cached <c>Any</c> query for this context, or <see langword="null"/> until it is
    /// first needed. Caching it lets repeated existence checks reuse one prepared command.
    /// </summary>
    public Lazy<QueryCommand<bool>>? AnyCommand
    {
        get => _queryCache.AnyCommand;
        set => _queryCache.AnyCommand = value;
    }

    /// <summary>Whether sensitive parameter values may be logged. Kept for provider subclasses.</summary>
    protected internal bool LogSensitiveData => _environment.LogSensitiveData;

    /// <summary>Starts a query over the raw physical table named <paramref name="table"/>.</summary>
    /// <param name="table">The physical table name to select from.</param>
    /// <returns>A builder over the table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="table"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="table"/> is empty or consists only of white-space characters.</exception>
    public EntityBuilder From(string table)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(table);
        return new(this, table) { Logger = CommandLogger };
    }

    /// <summary>Raised after the context has released its connection during disposal.</summary>
    public event EventHandler? Disposed;

    /// <summary>
    /// Registers a query interceptor on this context instance, after the ones configured on the
    /// builder. See <see cref="IQueryInterceptor"/> for the lifecycle it observes.
    /// </summary>
    /// <param name="interceptor">The interceptor to register; must not be <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="interceptor"/> is <see langword="null"/>.</exception>
    public void AddInterceptor(IQueryInterceptor interceptor)
    {
        ArgumentNullException.ThrowIfNull(interceptor);
        _interceptors.Add(interceptor);
    }

    /// <summary>
    /// Registers a connection interceptor on this context instance, after the ones configured on the
    /// builder. See <see cref="IConnectionInterceptor"/> for the lifecycle it observes.
    /// </summary>
    /// <param name="interceptor">The interceptor to register; must not be <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="interceptor"/> is <see langword="null"/>.</exception>
    public void AddInterceptor(IConnectionInterceptor interceptor)
    {
        ArgumentNullException.ThrowIfNull(interceptor);
        _interceptors.Add(interceptor);
    }

    /// <summary>Opens the connection if it is not already open.</summary>
    public void EnsureConnectionOpen() => _connectionManager.EnsureConnectionOpen();

    /// <summary>Opens the connection if it is not already open, honouring <paramref name="cancellationToken"/> while opening.</summary>
    /// <param name="cancellationToken">Token used to cancel a slow connection open.</param>
    /// <returns>A task that completes once the connection is open.</returns>
    public Task EnsureConnectionOpenAsync(CancellationToken cancellationToken = default)
        => _connectionManager.EnsureConnectionOpenAsync(cancellationToken);

    /// <summary>Returns the connection in use, creating it on first access (which may throw if the connection string is missing).</summary>
    /// <returns>The underlying database connection.</returns>
    public DbConnection GetConnection() => _connectionManager.GetConnection();

    /// <summary>
    /// Resolves the physical schema and table an entity uses under <paramref name="variant"/>, using the
    /// context's metadata provider (shard-aware when sharding is configured). This is the same answer the
    /// planner bakes into a statement, exposed for raw SQL assembled outside the query builder.
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type.</typeparam>
    /// <param name="variant">The mapping variant, for example a bucket scope; the default scope keeps the mapping.</param>
    /// <returns>The physical schema and table for that scope.</returns>
    /// <exception cref="InvalidOperationException">The provider returned no table name for the type.</exception>
    public PhysicalTableName GetPhysicalTableName<TEntity>(MappingVariant variant = default)
        => GetPhysicalTableName(typeof(TEntity), variant);

    private PhysicalTableName GetPhysicalTableName(Type entityType, MappingVariant variant)
    {
        ArgumentNullException.ThrowIfNull(entityType);

        var metadata = EntityMetadataProvider.GetMetadata(entityType, in variant);
        if (string.IsNullOrEmpty(metadata.TableName))
        {
            throw new InvalidOperationException(
                $"Entity '{entityType}' has no mapped table name under variant '{variant.Key}'. Materialize the entity " +
                "first (for example with From<TEntity>()) so its mapping is registered.");
        }

        return new PhysicalTableName(
            string.IsNullOrEmpty(metadata.Schema) ? null : metadata.Schema,
            metadata.TableName);
    }

    /// <summary>
    /// Resolves the topology every source of a command belongs to. A statement is one server-side
    /// operation, so its sources must agree: two different topologies are rejected instead of silently
    /// running one side of the statement on a host it does not belong to.
    /// </summary>
    /// <param name="sources">The entity types the statement reads or writes, or <see langword="null"/> when it has none.</param>
    /// <param name="variant">The mapping variant the command runs under.</param>
    /// <returns>The topology the statement runs on, or <see cref="RoutePlan.None"/> for the context connection.</returns>
    /// <exception cref="NotSupportedException">The sources resolve to different topologies.</exception>
    /// <exception cref="InvalidOperationException">A rule names a topology that is not registered.</exception>
    internal RoutePlan RouteFor(IReadOnlyList<Type>? sources, MappingVariant variant)
    {
        RouteTarget? resolved = null;
        Type? resolvedType = null;

        if (sources is { Count: > 0 } list)
        {
            for (var i = 0; i < list.Count; i++)
            {
                var entityType = list[i];
                var target = _routes.Resolve(entityType, in variant);
                if (target is not { } candidate)
                    continue;

                if (resolved is null)
                {
                    resolved = candidate;
                    resolvedType = entityType;
                    continue;
                }

                if (resolved.Value != candidate)
                {
                    throw new NotSupportedException(
                        $"The statement reads '{resolvedType}' routed to topology '{resolved.Value.Topology}' and " +
                        $"'{entityType}' routed to topology '{candidate.Topology}'. One SQL statement runs on one host, " +
                        "so its sources must belong to a single topology; split it into one command per topology.");
                }
            }
        }

        if (resolved is not { } route)
            return RoutePlan.None;

        if (!_topologies.ContainsKey(route.Topology))
        {
            throw new InvalidOperationException(
                $"Entity '{resolvedType}' is routed to topology '{route.Topology}', which is not registered. " +
                "Register it with AddTopology (or UseDataRouting).");
        }

        return new RoutePlan(route.Topology);
    }

    /// <inheritdoc cref="RouteFor(IReadOnlyList{Type}?, MappingVariant)"/>
    internal RoutePlan RouteFor(Type? entityType, MappingVariant variant)
        => entityType is null ? RouteFor((IReadOnlyList<Type>?)null, variant) : RouteFor([entityType], variant);

    /// <summary>
    /// Pins every command routed to <paramref name="topology"/> to one host: the topology is still the
    /// one the rules select, but its own picker no longer chooses, which is how a caller keeps a session
    /// on one server (a replica it warmed up, a shard it is about to transact on). The pin lasts until
    /// the returned handle is disposed, <see cref="UnpinHost"/> is called, or the context is disposed.
    /// </summary>
    /// <param name="topology">The registered topology name.</param>
    /// <param name="hostId">The identifier of one of its hosts.</param>
    /// <returns>A handle that releases the pin when disposed.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="topology"/> or <paramref name="hostId"/> is null, empty, or whitespace, or the
    /// topology does not have <paramref name="hostId"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="topology"/> is not registered or is the default topology, its picker returns a
    /// different host for <paramref name="hostId"/>, or a routed transaction is open on another host.
    /// </exception>
    public HostPin PinHost(string topology, string hostId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topology);
        ArgumentException.ThrowIfNullOrWhiteSpace(hostId);

        if (string.Equals(topology, _defaultTopologyName, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Topology '{topology}' is the default topology: its host is fixed when the context is created, " +
                "because unrouted commands, raw SQL and the context transaction run there. Pin a non-default " +
                "topology instead.");
        }

        var resolved = GetTopology(topology);
        var probe = new TopologyContext(MappingVariant.Default, CommandKind.Read, hostId);
        if (!resolved.TryGetHost(in probe, out var host))
        {
            throw new ArgumentException(
                $"Topology '{topology}' has no host '{hostId}'.", nameof(hostId));
        }

        if (!string.Equals(host.Id, hostId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Topology '{topology}' returned host '{host.Id}' for the pinned id '{hostId}': " +
                "a topology that is pinned to a host must return that host from TryGetHost.");
        }

        EnsurePinDoesNotLeaveRoutedTransaction(topology, hostId);

        _pinnedHosts[topology] = hostId;
        return new HostPin(this, topology, hostId);
    }

    /// <summary>
    /// Removes the pin set by <see cref="PinHost"/> without a handle, so the topology's own picker
    /// chooses again. A pin is normally released by disposing its <see cref="HostPin"/>.
    /// </summary>
    /// <param name="topology">The registered topology name.</param>
    /// <returns>This context, to allow chaining.</returns>
    public DataSession UnpinHost(string topology)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topology);
        _pinnedHosts.TryRemove(topology, out _);
        return this;
    }

    /// <summary>Releases a pin created by <see cref="PinHost"/>, unless the topology was re-pinned since.</summary>
    /// <param name="topology">The topology the handle was created for.</param>
    /// <param name="hostId">The host the handle pinned.</param>
    internal void ReleaseHostPin(string topology, string hostId)
    {
        // Atomic compare-and-remove: a handle whose pin was replaced by a newer one must not remove it.
        ((ICollection<KeyValuePair<string, string>>)_pinnedHosts)
            .Remove(new KeyValuePair<string, string>(topology, hostId));
    }

    private IHostTopology GetTopology(string topology)
        => _topologies.TryGetValue(topology, out var resolved)
            ? resolved
            : throw new InvalidOperationException(
                $"Topology '{topology}' is not registered. Register it with AddTopology (or UseDataRouting).");

    /// <summary>
    /// Resolves the connection manager that executes a command: the routed topology's host for a routed
    /// command, the context connection otherwise. Every host keeps its own lazy connection, cached by
    /// <c>topology/host</c> for the lifetime of the context.
    /// </summary>
    internal IConnectionManager ManagerFor(MappingVariant variant, IReadOnlyList<Type>? sources, CommandKind kind)
    {
        var route = RouteFor(sources, variant);
        if (!route.HasTopology)
        {
            EnsureNoRoutedTransaction(route);
            return _connectionManager;
        }

        if (_connectionManager.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                $"Topology '{route.TopologyName}' routes this command to another host, but a transaction is open " +
                "on the context connection. A transaction covers one connection: commit or roll back first.");
        }

        EnsureNoRoutedTransaction(route);
        EnsurePinDoesNotLeaveRoutedTransaction(route.TopologyName!, explicitHostId: null);

        var topology = GetTopology(route.TopologyName!);
        var pinnedHost = PinnedHostFor(route.TopologyName!);
        var context = new TopologyContext(variant, kind, pinnedHost);

        if (!topology.TryGetHost(in context, out var host))
        {
            if (pinnedHost is not null)
            {
                throw new InvalidOperationException(
                    $"Topology '{route.TopologyName}' is pinned to host '{pinnedHost}', but the topology could not " +
                    "serve it for this command.");
            }

            return _connectionManager;
        }

        if (pinnedHost is not null && !string.Equals(host.Id, pinnedHost, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Topology '{route.TopologyName}' returned host '{host.Id}' for the pinned id '{pinnedHost}': " +
                "a topology that is pinned to a host must return that host from TryGetHost.");
        }

        return HostManager(route.TopologyName!, host);
    }

    /// <summary>
    /// Rejects a command that would leave the connection a routed transaction is bound to: like a
    /// transaction on the context connection, a routed transaction covers exactly one host.
    /// </summary>
    private void EnsureNoRoutedTransaction(RoutePlan route)
    {
        if (_transactionPins.IsEmpty)
            return;

        foreach (var (topology, hostId) in _transactionPins)
        {
            if (!TransactionPinIsActive(topology, hostId))
                continue;

            if (route.HasTopology && string.Equals(topology, route.TopologyName, StringComparison.Ordinal))
                continue;

            throw new InvalidOperationException(
                $"A transaction is open on topology '{topology}', host '{hostId}', and this command does not run " +
                "there. A transaction covers one connection: commit or roll back first.");
        }
    }

    /// <summary>
    /// Rejects a pin that would move a topology away from the host a routed transaction is open on: an
    /// explicit pin silently winning over the transaction would execute commands outside it.
    /// </summary>
    /// <param name="topology">The topology being pinned or routed.</param>
    /// <param name="explicitHostId">The host being pinned, or <see langword="null"/> to use the current pin.</param>
    private void EnsurePinDoesNotLeaveRoutedTransaction(string topology, string? explicitHostId)
    {
        if (!_transactionPins.TryGetValue(topology, out var transactionHostId))
            return;

        if (!TransactionPinIsActive(topology, transactionHostId))
        {
            _transactionPins.TryRemove(topology, out _);
            return;
        }

        var pinnedHostId = explicitHostId
            ?? (_pinnedHosts.TryGetValue(topology, out var pinned) ? pinned : transactionHostId);

        if (!string.Equals(pinnedHostId, transactionHostId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"A transaction is open on topology '{topology}', host '{transactionHostId}', but the topology is " +
                $"pinned to host '{pinnedHostId}'. Commit or roll back the transaction before moving the pin.");
        }
    }

    private string? PinnedHostFor(string topology)
    {
        if (_pinnedHosts.TryGetValue(topology, out var pinned))
            return pinned;

        if (!_transactionPins.TryGetValue(topology, out var hostId))
            return null;

        if (TransactionPinIsActive(topology, hostId))
            return hostId;

        _transactionPins.TryRemove(topology, out _);
        return null;
    }

    private bool TransactionPinIsActive(string topology, string hostId)
        => _hostConnectionManagers.TryGetValue(HostKey(topology, hostId), out var manager)
            && manager.CurrentTransaction is not null;

    private static string HostKey(string topology, string hostId) => string.Concat(topology, "/", hostId);

    private DbConnectionManager HostManager(string topology, HostTarget host)
        => _hostConnectionManagers.GetOrAdd(
            HostKey(topology, host.Id),
            _ => CreateHostConnectionManager(host.ConnectionString));

    private DbConnectionManager CreateHostConnectionManager(string connectionString)
        => new(
            this,
            _connectionHooks,
            connectionString,
            providedConnection: null,
            _connectionLogging,
            () => Dialect.SupportsTransactions,
            () => Dialect.SupportsSavepoints,
            _interceptors);

    // Transaction axis (ITransactionManager). Implemented explicitly so the concrete context does not
    // grow twelve public members; callers reach them through the ITransactionManager role, as documented.
    DbTransaction? ITransactionManager.CurrentTransaction => _connectionManager.CurrentTransaction;

    DbTransaction ITransactionManager.BeginTransaction() => _connectionManager.BeginTransaction();

    DbTransaction ITransactionManager.BeginTransaction(IsolationLevel isolationLevel) => _connectionManager.BeginTransaction(isolationLevel);

    Task<DbTransaction> ITransactionManager.BeginTransactionAsync(CancellationToken cancellationToken) => _connectionManager.BeginTransactionAsync(cancellationToken);

    Task<DbTransaction> ITransactionManager.BeginTransactionAsync(IsolationLevel isolationLevel, CancellationToken cancellationToken) => _connectionManager.BeginTransactionAsync(isolationLevel, cancellationToken);

    void ITransactionManager.UseTransaction(DbTransaction? transaction) => _connectionManager.UseTransaction(transaction);

    void ITransactionManager.CreateSavepoint(string name) => _connectionManager.CreateSavepoint(name);

    Task ITransactionManager.CreateSavepointAsync(string name, CancellationToken cancellationToken) => _connectionManager.CreateSavepointAsync(name, cancellationToken);

    void ITransactionManager.RollbackToSavepoint(string name) => _connectionManager.RollbackToSavepoint(name);

    Task ITransactionManager.RollbackToSavepointAsync(string name, CancellationToken cancellationToken) => _connectionManager.RollbackToSavepointAsync(name, cancellationToken);

    void ITransactionManager.ReleaseSavepoint(string name) => _connectionManager.ReleaseSavepoint(name);

    Task ITransactionManager.ReleaseSavepointAsync(string name, CancellationToken cancellationToken) => _connectionManager.ReleaseSavepointAsync(name, cancellationToken);

    // Routed transactions: a transaction on a host other than the context connection. Starting one pins
    // the topology to that host, so later commands routed there join the transaction instead of picking
    // another host and writing outside it.
    DbTransaction IRoutedTransactionManager.BeginTransaction(RouteTarget target, MappingVariant variant, IsolationLevel isolationLevel)
        => BeginRoutedTransaction(target, variant, isolationLevel);

    Task<DbTransaction> IRoutedTransactionManager.BeginTransactionAsync(RouteTarget target, MappingVariant variant, IsolationLevel isolationLevel, CancellationToken cancellationToken)
        => BeginRoutedTransactionAsync(target, variant, isolationLevel, cancellationToken);

    DbTransaction? IRoutedTransactionManager.CurrentTransaction(RouteTarget target)
        => _transactionPins.TryGetValue(target.Topology, out var hostId)
            && _hostConnectionManagers.TryGetValue(HostKey(target.Topology, hostId), out var manager)
                ? manager.CurrentTransaction
                : null;

    private DbTransaction BeginRoutedTransaction(RouteTarget target, MappingVariant variant, IsolationLevel isolationLevel)
    {
        var (manager, hostId) = RoutedTransactionHost(target, variant);
        var transaction = manager.BeginTransaction(isolationLevel);
        _transactionPins[target.Topology] = hostId;
        return transaction;
    }

    private async Task<DbTransaction> BeginRoutedTransactionAsync(RouteTarget target, MappingVariant variant, IsolationLevel isolationLevel, CancellationToken cancellationToken)
    {
        var (manager, hostId) = RoutedTransactionHost(target, variant);
        var transaction = await manager.BeginTransactionAsync(isolationLevel, cancellationToken).ConfigureAwait(false);
        _transactionPins[target.Topology] = hostId;
        return transaction;
    }

    /// <summary>
    /// Picks the host a routed transaction will own: the explicit pin, or the topology's own choice for
    /// <paramref name="variant"/>. Refuses when another transaction already holds a connection of this
    /// context, because one context carries one transaction at a time.
    /// </summary>
    private (DbConnectionManager Manager, string HostId) RoutedTransactionHost(RouteTarget target, MappingVariant variant)
    {
        if (string.Equals(target.Topology, _defaultTopologyName, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Topology '{target.Topology}' is the default topology. Use ITransactionManager.BeginTransaction " +
                "for the context connection; a routed transaction targets a non-default topology.");
        }

        if (_connectionManager.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                "A transaction is already open on the context connection. A context carries one transaction at a " +
                "time: commit or roll it back before starting one on a routed host.");
        }

        EnsureNoRoutedTransaction(new RoutePlan(target.Topology));

        var topology = GetTopology(target.Topology);
        var pinnedHost = PinnedHostFor(target.Topology);
        var context = new TopologyContext(variant, CommandKind.Write, pinnedHost);

        if (!topology.TryGetHost(in context, out var host))
        {
            throw new InvalidOperationException(
                $"Topology '{target.Topology}' did not select a host for this variant, so a transaction cannot be " +
                "started on it.");
        }

        if (pinnedHost is not null && !string.Equals(host.Id, pinnedHost, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Topology '{target.Topology}' returned host '{host.Id}' for the pinned id '{pinnedHost}': " +
                "a topology that is pinned to a host must return that host from TryGetHost.");
        }

        return (HostManager(target.Topology, host), host.Id);
    }

    /// <summary>Creates the provider-specific connection. Called only when no connection was supplied.</summary>
    protected abstract DbConnection CreateDbConnection(string? connectionString);

    /// <summary>
    /// Called for every connection the context starts using (created or supplied) so a provider can
    /// run provider-specific setup, e.g. registering custom functions.
    /// </summary>
    protected virtual void OnConnectionCreated(DbConnection connection)
    {
    }

    /// <summary>The connection string of the supplied connection, or the one the context was built with.</summary>
    public string ConnectionString => _connectionManager.ConnectionString;

    /// <summary>Creates a command bound to the current connection with <paramref name="sql"/> as its text. The caller owns the returned command.</summary>
    /// <param name="sql">The SQL text to execute.</param>
    /// <returns>A new command on the current connection, bound to the active transaction when one is enlisted.</returns>
    public DbCommand CreateCommand(string sql)
    {
        var cmd = _connectionManager.GetConnection().CreateCommand();
        cmd.CommandText = sql;
        if (_connectionManager.CurrentTransaction is { } transaction)
            cmd.Transaction = transaction;
        return cmd;
    }

    // ExtractParams / IsRuntimeParam / MakeSelect live in QueryPlanner (the planning axis).
    // LogParams and the three GetDbCommand overloads live in QueryExecutor (the execution axis).

    /// <summary>
    /// Plans <paramref name="queryCommand"/> into the neutral (ADO-free) representation —
    /// SQL text plus parameter descriptors — without creating any ADO.NET command object.
    /// Internal seam for providers that execute outside ADO.NET; see
    /// <see cref="QueryPlanner.PrepareNeutralQuery"/>.
    /// </summary>
    /// <param name="queryCommand">The command to plan.</param>
    /// <param name="cancellationToken">Token used to cancel preparation.</param>
    /// <returns>The neutral planning result.</returns>
    internal NeutralPreparedQuery PrepareNeutralQuery(QueryCommand queryCommand, CancellationToken cancellationToken)
        => _planner.PrepareNeutralQuery(queryCommand, cancellationToken);

    /// <summary>
    /// Plans <paramref name="queryCommand"/> into its SQL text and parameter descriptors without
    /// creating any ADO.NET command object and without connecting: the statement is rendered per
    /// call through the context's dialect, no plan-cache entry is read or written, and shapes the
    /// neutral planner cannot represent (caller-owned raw SQL, temporary sources, data-modifying
    /// or deferred-bulk CTEs, JSON document mode) are refused with
    /// <see cref="NotSupportedException"/> instead of being approximated.
    /// </summary>
    /// <param name="queryCommand">The command to plan.</param>
    /// <param name="cancellationToken">Token used to cancel preparation.</param>
    /// <returns>The rendered SQL text and parameter descriptors.</returns>
    /// <exception cref="NotSupportedException">The command shape is outside the neutral planning surface.</exception>
    public PreparedSqlQuery PrepareSqlQuery(QueryCommand queryCommand, CancellationToken cancellationToken)
    {
        var neutral = PrepareNeutralQuery(queryCommand, cancellationToken);
        return new PreparedSqlQuery(neutral.Sql, neutral.Parameters);
    }

    /// <summary>
    /// Renders <paramref name="command"/> into the neutral (ADO-free) representation — SQL text
    /// plus parameter descriptors — without creating any ADO.NET command object. Internal seam
    /// for providers that execute mutations outside ADO.NET; the render is the same
    /// <c>BuildMutationSql</c> funnel the ordinary mutation path uses, per call.
    /// </summary>
    /// <param name="command">The mutation command to render.</param>
    /// <returns>The neutral planning result.</returns>
    internal NeutralPreparedMutation PrepareNeutralMutation(MutationCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var (sql, parameters) = BuildMutationSql(command);
        return new NeutralPreparedMutation(sql, parameters);
    }

    /// <summary>
    /// Prepares <paramref name="queryCommand"/> against the current dialect, optionally building a
    /// streaming enumerator and storing the plan in the cache. When <paramref name="storeInCache"/> is
    /// set, later calls can reuse the cached plan with separate parameter values for each invocation.
    /// </summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="queryCommand">The command to prepare.</param>
    /// <param name="createEnumerator">When <see langword="true"/>, compiles a streaming row enumerator as part of preparation.</param>
    /// <param name="storeInCache">When <see langword="true"/> (and <see cref="QueryCacheEnabled"/> is set), stores the prepared command in the plan cache.</param>
    /// <param name="cancellationToken">Token used to cancel preparation.</param>
    /// <returns>The prepared command, ready to execute.</returns>
    public IPreparedQueryCommand<TResult> GetPreparedQueryCommand<TResult>(QueryCommand<TResult> queryCommand, bool createEnumerator, bool storeInCache, CancellationToken cancellationToken)
    {
        if (this is SourceDataSession source)
            return source.PrepareSource<TResult>(queryCommand, createEnumerator, cancellationToken);

        var scope = _terminalPreparation;
        if (!ReferenceEquals(scope.Context, this) || !ReferenceEquals(scope.Command, queryCommand))
            return GetPreparedQueryCommand(queryCommand, createEnumerator, storeInCache, PreparedCommandCache.Connection, streamingRows: false, cancellationToken);

        // Claim once. A nested preparation must not inherit the outer queue or its span ownership.
        _terminalPreparation = default;
        RequireNoBatchOutputSource(queryCommand);
        if (!queryCommand.HasTemporarySource())
            return _planner.PrepareTerminal(queryCommand, storeInCache && QueryCacheEnabled, cancellationToken, scope.Metrics, createEnumerator);

        var sources = new List<ITemporarySource>();
        queryCommand.CollectTemporarySources(sources);
        return GetPreparedTemporaryTableCommand(queryCommand, sources, createEnumerator, PreparedCommandCache.Connection,
            cancellationToken, terminalOwnsPreparation: true, terminalMetrics: scope.Metrics);
    }

    /// <summary>
    /// Prepares a non-generic command through the boxed row path. The runtime
    /// <see cref="QueryCommand.ResultType"/> drives materialization and each row is boxed; the overload
    /// exists so a runtime-typed command can be prepared without inferring a generic argument.
    /// </summary>
    /// <param name="queryCommand">The command to prepare; it must carry a result type.</param>
    /// <param name="createEnumerator">When <see langword="true"/>, compiles a streaming row enumerator as part of preparation.</param>
    /// <param name="storeInCache">When <see langword="true"/> (and <see cref="QueryCacheEnabled"/> is set), stores the prepared command in the plan cache.</param>
    /// <param name="cancellationToken">Token used to cancel preparation.</param>
    /// <returns>The prepared command, ready to execute.</returns>
    internal IPreparedQueryCommand<object?> GetPreparedQueryCommand(QueryCommand queryCommand, bool createEnumerator, bool storeInCache, CancellationToken cancellationToken)
        => GetObjectPreparedQueryCommand(queryCommand, createEnumerator, storeInCache, PreparedCommandCache.Connection, cancellationToken);

    /// <summary>
    /// Prepares <paramref name="queryCommand"/> against the current dialect with an explicit command-reuse
    /// policy, optionally building a streaming enumerator and storing the plan in the cache.
    /// </summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="queryCommand">The command to prepare.</param>
    /// <param name="createEnumerator">When <see langword="true"/>, compiles a streaming row enumerator as part of preparation.</param>
    /// <param name="storeInCache">When <see langword="true"/> (and <see cref="QueryCacheEnabled"/> is set), stores the prepared command in the plan cache.</param>
    /// <param name="cache">The command-reuse policy the prepared command is built with.</param>
    /// <param name="cancellationToken">Token used to cancel preparation.</param>
    /// <returns>The prepared command, ready to execute.</returns>
    public IPreparedQueryCommand<TResult> GetPreparedQueryCommand<TResult>(QueryCommand<TResult> queryCommand, bool createEnumerator, bool storeInCache, PreparedCommandCache cache, CancellationToken cancellationToken)
        => GetPreparedQueryCommand(queryCommand, createEnumerator, storeInCache, cache, streamingRows: false, cancellationToken);

    /// <summary>
    /// Prepares the command for the <c>ToAsyncEnumerable</c> terminal. This is the only preparation
    /// entry point allowed to promote a row projection containing a live <c>Stream</c>/<c>TextReader</c>
    /// member to sequential access; every other terminal keeps the buffered path and rejects the shape.
    /// </summary>
    internal IPreparedQueryCommand<TResult> GetStreamingRowsQueryCommand<TResult>(QueryCommand<TResult> queryCommand, CancellationToken cancellationToken)
        => GetPreparedQueryCommand(queryCommand, createEnumerator: true, storeInCache: true, cache: PreparedCommandCache.Connection, streamingRows: true, cancellationToken);

    private IPreparedQueryCommand<TResult> GetPreparedQueryCommand<TResult>(QueryCommand<TResult> queryCommand, bool createEnumerator, bool storeInCache, PreparedCommandCache cache, bool streamingRows, CancellationToken cancellationToken)
    {
        if (this is SourceDataSession source)
            return source.PrepareSource<TResult>(queryCommand, createEnumerator, cancellationToken);

        RequireNoBatchOutputSource(queryCommand);

        // A deferred bulk-insert CTE cannot bake in a composition-time grant or executing-context row
        // filters: always return a deferred handle so the executing context authorizes and binds filters
        // before any DB effect. When prepared on a context without an entity access interceptor, capture
        // a preparation-time source snapshot to preserve INT-C6 without re-enumerating at execution.
        if (queryCommand.HasDeferredBulkCte)
        {
            var snapshots = HasEntityAccessPolicy ? null : queryCommand.CaptureDeferredBulkCteSnapshots();
            return new DeferredBulkCteQueryCommand<TResult>(queryCommand, createEnumerator, streamingRows, snapshots);
        }

        // The check is allocation-free and false for every ordinary query, so the common preparation
        // path only pays a few branches.
        if (queryCommand.HasTemporarySource())
        {
            var tempTables = new List<ITemporarySource>();
            queryCommand.CollectTemporarySources(tempTables);
            return GetPreparedTemporaryTableCommand(queryCommand, tempTables, createEnumerator, cache, cancellationToken);
        }

        // A policy of None must never read or write the plan cache: the call-local storeInCache is cleared
        // here (never on QueryCommand, whose Cache flag is shared and sticky).
        return _planner.GetPreparedQueryCommand(queryCommand, createEnumerator, (storeInCache && cache != PreparedCommandCache.None) && QueryCacheEnabled, cache, false, streamingRows, cancellationToken);
    }

    internal IPreparedQueryCommand<TResult> PrepareTerminal<TResult>(QueryCommand<TResult> command, CancellationToken token, PreparationMetrics? metrics)
    {
        // A terminal prepares and executes in the same call, so the planner can demand the complete
        // access decision before it materializes a deferred bulk-insert source, and this execution
        // consumes that execution-local grant. The public and explicit prepared-plan entries return a
        // deferred handle instead, which re-prepares and re-demands on every actual execution.
        if (command.HasDeferredBulkCte)
        {
            if (command.HasTemporarySource())
            {
                var tempTables = new List<ITemporarySource>();
                command.CollectTemporarySources(tempTables);
                return GetPreparedTemporaryTableCommand(command, tempTables, createEnumerator: false,
                    PreparedCommandCache.None, token, terminalOwnsPreparation: true, terminalMetrics: metrics);
            }
            return _planner.PrepareTerminal(command, storeInCache: false, token, metrics, createEnumerator: false);
        }

        var previous = _terminalPreparation;
        _terminalPreparation = (this, command, metrics);
        try
        {
            return ((IQueryPlanner)this).GetPreparedQueryCommand(command, false, true, token);
        }
        finally
        {
            _terminalPreparation = previous;
        }
    }

    /// <summary>
    /// Builds one execution-local, uncached plan for a deferred bulk-insert CTE on this context. The
    /// planner demands the complete access requirements before it renders the CTE body, so the caller's
    /// source is materialized only after the decision for this execution and every later execution of
    /// the same composed query prepares a fresh plan and asks again.
    /// </summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="command">The composed query carrying the deferred CTE.</param>
    /// <param name="createEnumerator">Whether the execution needs a streaming enumerator.</param>
    /// <param name="streamingRows">Whether the row projection needs the streaming mapper.</param>
    /// <param name="bulkCteSnapshots">Optional preparation-time snapshots captured on an unguarded context.</param>
    /// <returns>The execution-local prepared plan.</returns>
    internal IPreparedQueryCommand<TResult> PrepareDeferredBulkCteExecution<TResult>(QueryCommand<TResult> command,
        bool createEnumerator, bool streamingRows, IReadOnlyDictionary<CteMutation, object>? bulkCteSnapshots = null)
    {
        var prepared = (DbPreparedQueryCommand<TResult>)_planner.GetPreparedQueryCommand(command, createEnumerator,
            storeInCache: false, PreparedCommandCache.None, sequentialAccess: false,
            streamingRowsRequested: streamingRows, suppressLobLocator: false, CancellationToken.None,
            deferBulkBodyMaterialization: command.HasTemporarySource(), bulkCteSnapshots: bulkCteSnapshots);
        AttachTemporarySourceBatch(command, prepared, bulkCteSnapshots);
        return prepared;
    }

    /// <summary>Boxed counterpart of <see cref="PrepareDeferredBulkCteExecution{TResult}"/>.</summary>
    /// <param name="command">The composed runtime-typed query carrying the deferred CTE.</param>
    /// <param name="createEnumerator">Whether the execution needs a streaming enumerator.</param>
    /// <param name="bulkCteSnapshots">Optional preparation-time snapshots captured on an unguarded context.</param>
    /// <returns>The execution-local boxed prepared plan.</returns>
    internal IPreparedQueryCommand<object?> PrepareDeferredBulkCteExecution(QueryCommand command, bool createEnumerator,
        IReadOnlyDictionary<CteMutation, object>? bulkCteSnapshots = null)
    {
        var prepared = (DbPreparedQueryCommand<object?>)_planner.GetObjectPreparedQueryCommand(command, createEnumerator,
            storeInCache: false, PreparedCommandCache.None, CancellationToken.None,
            deferBulkBodyMaterialization: command.HasTemporarySource(), bulkCteSnapshots: bulkCteSnapshots);
        AttachTemporarySourceBatch(command, prepared, bulkCteSnapshots);
        return prepared;
    }

    /// <summary>
    /// Attaches the lazy temporary-source create/read batch to a deferred bulk-insert execution plan.
    /// A temporary source only exists inside the executing session, so the deferred branch must mirror
    /// the ordinary temporary-source preparation instead of returning the read plan alone.
    /// </summary>
    private void AttachTemporarySourceBatch<TResult>(QueryCommand command, DbPreparedQueryCommand<TResult> prepared,
        IReadOnlyDictionary<CteMutation, object>? bulkCteSnapshots = null)
    {
        if (!command.HasTemporarySource())
            return;

        var tempTables = new List<ITemporarySource>();
        command.CollectTemporarySources(tempTables);
        prepared.PendingBatch = BuildTemporaryTableBatch(command, tempTables, prepared.InvocationGrant, bulkCteSnapshots);
    }

    /// <summary>
    /// A batch capture source is a table variable that only exists inside the batch that declared and
    /// populated it (<c>DECLARE @t TABLE (...); DML OUTPUT ... INTO @t</c>). Rendering or executing a
    /// command that reads it on its own would emit a <c>select ... from @t</c> with no declaration, so
    /// the standalone path refuses it before any SQL is produced. The same command is legal when it is
    /// composed into its owning batch through <see cref="BatchBuilder.Query{TResult}(QueryCommand{TResult})"/> or
    /// <see cref="BatchBuilder.AddQuery{TResult}"/>, which render it with the declaring statements.
    /// </summary>
    /// <param name="queryCommand">The command about to be prepared on its own.</param>
    /// <exception cref="NotSupportedException">The command reads a batch output source.</exception>
    private static void RequireNoBatchOutputSource(QueryCommand queryCommand)
    {
        if (queryCommand.HasForeignBatchTableVariable(null))
            throw new NotSupportedException("A batch table variable cannot be read outside its owning batch.");

        if (ReadsBatchOutputSource(queryCommand.From))
            ThrowStandaloneBatchOutputSource();

        if (queryCommand.Joins is { Length: > 0 } joins)
        {
            for (var i = 0; i < joins.Length; i++)
            {
                if (ReadsBatchOutputSource(joins[i].From))
                    ThrowStandaloneBatchOutputSource();
            }
        }
    }

    private static bool ReadsBatchOutputSource(FromExpression? from) => from is { IsTableVariableSource: true };

    private static void ThrowStandaloneBatchOutputSource()
        => throw new NotSupportedException(
            "A batch output source is a table variable captured by OUTPUT ... INTO inside its owning batch; it cannot be read by a standalone query. Compose it into the same batch with BatchBuilder.Query(...) or AddQuery(...) (batch output source).");

    /// <summary>
    /// Streams a query's projected rows as JSON to a caller-owned stream, without a row mapper. The
    /// command is prepared once with the no-mapper flag (a live <c>DocumentMode</c> clone); the shape
    /// plan is built per call and the compiled row writer is served from the context-owned bounded
    /// writer cache, so a repeated warm export does not recompile the same shape.
    /// </summary>
    /// <typeparam name="TResult">The projected result type; it is never materialized on this path.</typeparam>
    /// <param name="queryCommand">The command whose projection drives the JSON shape.</param>
    /// <param name="output">The caller-owned destination stream; it is never closed.</param>
    /// <param name="options">The requested JSON container and shaping options.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token observed while reading rows and writing to the stream.</param>
    internal void WriteJson<TResult>(QueryCommand<TResult> queryCommand, Stream output, JsonStreamOptions options, object[]? @params, CancellationToken cancellationToken)
    {
        var (prepared, rowWriter, plan, native) = PrepareJsonStream(queryCommand, options, cancellationToken);
        _executor.WriteJson(prepared, rowWriter, plan, output, options, @params is null ? ReadOnlySpan<object?>.Empty : @params, native);
    }

    /// <summary>Asynchronously streams a query's projected rows as JSON to a caller-owned stream; see <see cref="WriteJson{TResult}"/>.</summary>
    /// <typeparam name="TResult">The projected result type; it is never materialized on this path.</typeparam>
    /// <param name="queryCommand">The command whose projection drives the JSON shape.</param>
    /// <param name="output">The caller-owned destination stream; it is never closed.</param>
    /// <param name="options">The requested JSON container and shaping options.</param>
    /// <param name="params">The positional parameter values bound to the query, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token observed while reading rows and writing to the stream.</param>
    /// <returns>A task that completes when the whole document has been written.</returns>
    internal Task WriteJsonAsync<TResult>(QueryCommand<TResult> queryCommand, Stream output, JsonStreamOptions options, object[]? @params, CancellationToken cancellationToken)
    {
        var (prepared, rowWriter, plan, native) = PrepareJsonStream(queryCommand, options, cancellationToken);
        return _executor.WriteJsonAsync(prepared, rowWriter, plan, output, options, @params, cancellationToken, native);
    }

    internal Task CopyQuery<TResult>(QueryCommand<TResult> query, object?[]? parameters,
        Func<DbCommand, SqlParameterTemplate?, CancellationToken, Task> copy, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, nameof(DataSession));
        cancellationToken.ThrowIfCancellationRequested();

        var temporarySource = query.From?.TemporarySource is not null ? query.From : null;
        var command = CloneForJsonStream(query, temporarySource, jsonShapeMode: false);
        var prepared = PrepareJsonOrCopyCommand(command, PreparedCommandCache.None, cancellationToken);
        return _executor.CopyQuery(prepared, parameters, copy, cancellationToken);
    }

    // A JSON stream needs the SQL rendered and the command attached, but no Func<IDataRecord,TResult>:
    // DocumentMode is the planner's existing no-mapper flag. It is set on a live clone so the caller's
    // command is never mutated (DocumentMode is part of the plan key and the sticky-state hazard is the
    // same as Cache). The clone's populated SelectList/OneColumn feed the shape plan.
    //
    // When the dialect can serve the document natively (SQL Server FOR JSON) and the request is
    // eligible, the returned command carries the trailing FOR JSON clause and RowWriter is null; the
    // executor then copies the single native document column. The native clone is prepared first so the
    // eligible fast path pays one preparation; an ineligible request falls back to the managed
    // row-streaming clone before execution and is never retried through the managed path later.
    private (DbPreparedQueryCommand<TResult> Prepared, JsonRowWriter? RowWriter, JsonShapePlan Plan, bool Native) PrepareJsonStream<TResult>(QueryCommand<TResult> queryCommand, JsonStreamOptions options, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, nameof(DataSession));
        ArgumentNullException.ThrowIfNull(options);

        // Fail fast on an already-cancelled token (mirroring OpenLobReader/OpenLobReaderAsync). During
        // preparation PrepareColumns bails out of a construction projection on cancellation without
        // throwing, yielding an empty select list that would otherwise surface as an unrelated
        // "no selected columns" NotSupportedException instead of the cancellation.
        cancellationToken.ThrowIfCancellationRequested();

        // ResetPreparation clears the prepared pieces, including the source. A temporary-table source
        // cannot be reconstructed from the entity metadata (there is none for TableAlias), so preserve
        // it explicitly; otherwise the temp marker is lost and the batch guard never fires.
        var tempSource = queryCommand.From?.TemporarySource is not null ? queryCommand.From : null;

        // A native document is only attempted for a dialect that renders FOR JSON and when the caller did
        // not already attach a document clause (which the managed stream does not consume). Eligibility is
        // decided from the validated shape plan below, before any execution.
        var tryNative = Dialect.SupportsForJson
            && queryCommand.ForJsonClause is null
            && queryCommand.ForXmlClause is null;

        if (tryNative)
        {
            var nativeCmd = CloneForJsonStream(queryCommand, tempSource);
            // include_null_values is the inverse of IgnoreNull: FOR JSON omits null members by default,
            // matching the managed IgnoreNull=true; INCLUDE_NULL_VALUES matches IgnoreNull=false.
            nativeCmd.ForJsonClause = new ForJsonClause(ForJsonMode.Path, null, IncludeNullValues: !options.IgnoreNull);

            var nativePrepared = PrepareJsonOrCopyCommand(nativeCmd, PreparedCommandCache.Connection, cancellationToken);

            var nativePlan = JsonShapePlan.Build(nativeCmd.SelectList, nativeCmd.OneColumn, options, nativeCmd.JsonShape);
            if (JsonNativeStream.IsEligible(nativePlan, options))
                return (nativePrepared, null, nativePlan, true);
        }

        var cmd = CloneForJsonStream(queryCommand, tempSource);
        var prepared = PrepareJsonOrCopyCommand(cmd, PreparedCommandCache.Connection, cancellationToken);

        var plan = JsonShapePlan.Build(cmd.SelectList, cmd.OneColumn, options, cmd.JsonShape);
        return (prepared, _jsonRowWriters.GetOrBuild(plan), plan, false);
    }

    /// <summary>
    /// Prepares a JSON/COPY read plan, resolving a deferred bulk-insert CTE handle into its
    /// execution-local plan (with the lazy temporary-source batch attached when needed). The async
    /// document and CSV terminals need a database plan, not the public deferred handle.
    /// </summary>
    private DbPreparedQueryCommand<TResult> PrepareJsonOrCopyCommand<TResult>(QueryCommand<TResult> command,
        PreparedCommandCache cache, CancellationToken cancellationToken)
    {
        var prepared = GetPreparedQueryCommand(command, createEnumerator: false, storeInCache: false,
            cache, streamingRows: false, cancellationToken);
        if (prepared is IDeferredBulkCtePreparedQueryCommand<TResult> deferred)
        {
            // The execution-local path defers the CTE body for a temporary source (the batch render
            // owns the single real read) and attaches that batch; duplicating the planner call here
            // would read the source once for the read plan and again for the batch.
            return (DbPreparedQueryCommand<TResult>)deferred.PrepareExecution(this);
        }
        return (DbPreparedQueryCommand<TResult>)prepared;
    }

    // Clones the caller's command into a JSON-stream preparation. DocumentMode is the planner's existing
    // no-mapper flag; JsonShapeMode captures the recursive projection shape while preparing the clone
    // only, so the caller's command and its shared select list/result shape are never mutated. A
    // temporary-table source is preserved so the executor's batch guard still fires.
    private static QueryCommand<TResult> CloneForJsonStream<TResult>(QueryCommand<TResult> queryCommand, FromExpression? tempSource,
        bool jsonShapeMode = true)
    {
        var cmd = (QueryCommand<TResult>)queryCommand.Clone();
        // ResetPreparation clears the source. Restore it exactly like ResetPreparationPreservingFrom:
        // a typed-CTE read keeps its ColumnShape marker there, and re-deriving a mapped source from a
        // scalar projection type (for example int) fails with "Table name is not registered". A
        // temporary-table source is the same expression the caller supplied, so the batch guard still
        // sees it.
        var source = queryCommand.From;
        cmd.DocumentMode = true;
        cmd.ResetPreparation();
        cmd.From = tempSource ?? source;

        cmd.JsonShapeMode = jsonShapeMode;
        cmd.JsonShape = null;
        return cmd;
    }

    // A query that reads a lazy temporary table is not a single statement: the table must be created on
    // the same session as the read. The command is prepared normally (for its mapper and result shape)
    // and a batch plan is attached, so the execution terminals run DROP + CREATE TEMPORARY TABLE + read
    // in one round trip. The plan is rebuilt on every preparation because the source query's captured
    // parameters may differ between executions; the read command is therefore never cached.
    private IPreparedQueryCommand<TResult> GetPreparedTemporaryTableCommand<TResult>(
        QueryCommand<TResult> queryCommand,
        List<ITemporarySource> tempTables,
        bool createEnumerator,
        PreparedCommandCache cache,
        CancellationToken cancellationToken,
        bool terminalOwnsPreparation = false,
        PreparationMetrics? terminalMetrics = null)
    {
        // storeInCache: false is what keeps the read plan out of the plan cache (the source query's
        // captured parameters must be re-rendered on every execution). Setting Cache = false here
        // would leak: for `Any` the command is the context-shared AnyCommand, so it would disable
        // plan caching for every later query on that context.
        using var activity = terminalOwnsPreparation ? null : QueryActivities.Source.StartActivity(QueryActivities.QueryPrepare);
        using var ownedMetrics = terminalOwnsPreparation ? null : BeginPreparationMetrics();
        var metrics = terminalMetrics ?? ownedMetrics;
        var deferBulkBodyMaterialization = queryCommand.HasDeferredBulkCte;
        var prepared = (DbPreparedQueryCommand<TResult>)_planner.PrepareTerminal(queryCommand, false, cancellationToken, metrics, createEnumerator, cache,
            deferBulkBodyMaterialization);
        try
        {
            prepared.PendingBatch = BuildTemporaryTableBatch(queryCommand, tempTables, prepared.InvocationGrant);
            return prepared;
        }
        catch
        {
            metrics?.SuppressResult();
            throw;
        }
    }

    internal CommandReaderOwner OpenLobReader<TResult>(QueryCommand<TResult> queryCommand, ReadOnlySpan<object?> @params, CancellationToken cancellationToken, string? terminalName = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var prepared = PrepareLobCommand(queryCommand, cancellationToken, terminalName);
        return _executor.OpenLobReader(prepared, @params);
    }

    internal async Task<CommandReaderOwner> OpenLobReaderAsync<TResult>(QueryCommand<TResult> queryCommand, object[]? @params, CancellationToken cancellationToken, string? terminalName = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var prepared = PrepareLobCommand(queryCommand, cancellationToken, terminalName);
        return await _executor.OpenLobReaderAsync(prepared, @params, cancellationToken).ConfigureAwait(false);
    }

    private DbPreparedQueryCommand<TResult> PrepareLobCommand<TResult>(QueryCommand<TResult> queryCommand, CancellationToken cancellationToken, string? terminalName = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, nameof(DataSession));

        if (!Dialect.SupportsSequentialAccess)
            throw new NotSupportedException(
                $"Streaming LOB terminals (ToStream/ToTextReader) are not supported by the {Dialect.GetType().Name} provider; they require sequential-access support (PostgreSQL, SQL Server or SQLite).");

        // The streaming LOB path cannot run a lazy temporary-table source for the same reason as the
        // result seam: the source is a batch (DROP + CREATE TEMPORARY TABLE AS + read) that must share one
        // session, not a lone SELECT. Only the multi-column reader (ToDataReader) opts into this guard by
        // naming its terminal; the ToStream/ToTextReader callers keep their previous behavior.
        if (terminalName is not null && queryCommand.HasTemporarySource())
            throw new NotSupportedException(LazyTemporaryTableMessage(terminalName));

        // Execution-local, not connection-cached: this plan is prepared with storeInCache: false, so no
        // cached plan publishes it and nothing would ever call IDbCommandHolder.ResetConnection for it. A
        // Connection-policy command would therefore be retained by the per-connection state and never be
        // disposed. The streaming terminal owns exactly one execution, so the command is minted per
        // execution and disposed exactly once when the reader's CommandReaderOwner releases its lease
        // (PreparedCommandCache.None, AC03).
        return (DbPreparedQueryCommand<TResult>)_planner.GetPreparedQueryCommand(queryCommand, false, false, PreparedCommandCache.None, true, cancellationToken);
    }

    // The plain (non-LOB) multi-column reader seam: unlike PrepareLobCommand it demands neither
    // sequential access nor a locator column, so it runs on every relational provider (including
    // SQLite, whose rowid locator would otherwise be appended). The plan is prepared per call with
    // storeInCache: false and without touching QueryCommand.Cache, so a shared command (for example
    // the context-cached AnyCommand) is never mutated and no plan is promoted into the plan cache.
    internal CommandReaderOwner OpenResultReader<TResult>(QueryCommand<TResult> queryCommand, ReadOnlySpan<object?> @params, CancellationToken cancellationToken, string terminalName = CsvTerminalName)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var prepared = PrepareResultCommand(queryCommand, cancellationToken, terminalName);
        return _executor.OpenResultReader(prepared, @params);
    }

    internal async Task<CommandReaderOwner> OpenResultReaderAsync<TResult>(QueryCommand<TResult> queryCommand, object[]? @params, CancellationToken cancellationToken, string terminalName = CsvTerminalName)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var prepared = PrepareResultCommand(queryCommand, cancellationToken, terminalName);
        return await _executor.OpenResultReaderAsync(prepared, @params, cancellationToken).ConfigureAwait(false);
    }

    private const string CsvTerminalName = "WriteCsv/WriteCsvAsync";
    internal virtual bool UseSequentialCsvReader => Dialect.SupportsSequentialAccess;

    // The CSV-local result reader seam. Unlike the general OpenResultReader it asks the planner for
    // sequential access when the provider supports it (so a direct binary column can be read with
    // IDataRecord.GetBytes in bounded chunks instead of materialising the whole array) and always
    // suppresses the dialect's LOB locator column (SQLite's rowid), which only the single-column LOB
    // terminals need and which would otherwise change the CSV SELECT. Both flags are local to this
    // preparation: the plan is still storeInCache: false and the shared QueryCommand is never mutated.
    // The actually applied mode travels back with the owner and is never re-derived by the writer.
    internal CsvResultReader OpenCsvReader<TResult>(QueryCommand<TResult> queryCommand, ReadOnlySpan<object?> @params, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var prepared = PrepareResultCommand(
            queryCommand,
            cancellationToken,
            CsvTerminalName,
            sequentialAccess: UseSequentialCsvReader,
            suppressLobLocator: true);
        var owner = _executor.OpenResultReader(prepared, @params);
        return new CsvResultReader(owner, IsSequential(prepared));
    }

    internal async Task<CsvResultReader> OpenCsvReaderAsync<TResult>(QueryCommand<TResult> queryCommand, object[]? @params, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var prepared = PrepareResultCommand(
            queryCommand,
            cancellationToken,
            CsvTerminalName,
            sequentialAccess: UseSequentialCsvReader,
            suppressLobLocator: true);
        var owner = await _executor.OpenResultReaderAsync(prepared, @params, cancellationToken).ConfigureAwait(false);
        return new CsvResultReader(owner, IsSequential(prepared));
    }

    private static bool IsSequential<TResult>(DbPreparedQueryCommand<TResult> command)
        => (command.Behavior & CommandBehavior.SequentialAccess) != 0;

    private DbPreparedQueryCommand<TResult> PrepareResultCommand<TResult>(
        QueryCommand<TResult> queryCommand,
        CancellationToken cancellationToken,
        string terminalName,
        bool sequentialAccess = false,
        bool suppressLobLocator = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, nameof(DataSession));

        // The plain multi-column reader cannot run a lazy temporary-table source: the source is not a
        // single statement but a batch (DROP + CREATE TEMPORARY TABLE AS + read) that must share one
        // session, and it is consumed through the batch-aware enumerable/scalar terminals. Preparing the
        // read here would strip the batch and execute a lone SELECT against a table that was never
        // created, surfacing the provider's raw "table does not exist" error. Fail closed instead, before
        // the calling terminal writes its header.
        if (queryCommand.HasTemporarySource())
            throw new NotSupportedException(LazyTemporaryTableMessage(terminalName));

        // Execution-local, not connection-cached: the plan is prepared with storeInCache: false, so no
        // cached plan publishes this prepared command and nothing would ever call
        // IDbCommandHolder.ResetConnection for it — a Connection-policy command would be retained by the
        // per-connection state and never disposed. The reader terminal owns exactly one execution, so the
        // command is minted per execution and disposed exactly once when the reader's CommandReaderOwner
        // releases its lease (PreparedCommandCache.None, AC03).
        return (DbPreparedQueryCommand<TResult>)_planner.GetPreparedQueryCommand(
            queryCommand,
            createEnumerator: false,
            storeInCache: false,
            cache: PreparedCommandCache.None,
            sequentialAccess: sequentialAccess,
            streamingRowsRequested: false,
            suppressLobLocator: suppressLobLocator,
            cancellationToken);
    }

    // The message names the calling terminal so ToDataReader does not surface CSV wording, while the CSV
    // terminal keeps its exact text.
    private static string LazyTemporaryTableMessage(string terminalName) => terminalName == CsvTerminalName
        ? "The CSV terminal (WriteCsv/WriteCsvAsync) does not support a query that reads a lazy temporary table (AsTempTable): the DROP + CREATE TABLE + read batch it requires cannot be streamed as CSV. Materialise the query first (for example ToList) and write the rows yourself."
        : $"The {terminalName} terminal does not support a query that reads a lazy temporary table (AsTempTable): the DROP + CREATE TABLE + read batch it requires cannot be executed through a single forward-only reader. Materialise the query first (for example ToList) and read the rows from there.";

    internal bool IsDisposed => _disposed;

    BatchPlan IBatchExecutor.RenderTemporarySourceBatch(QueryCommand command)
    {
        var tempTables = new List<ITemporarySource>();
        command.CollectTemporarySources(tempTables);

        if (tempTables.Count == 0)
            throw new InvalidOperationException("The command does not read a temporary table or view; the batch form requires AsTempTable or AsTempView.");

        return BuildTemporaryTableBatch(command, tempTables);
    }

    private BatchPlan BuildTemporaryTableBatch(QueryCommand command, List<ITemporarySource> sources,
        EntityAccessRequirements.Grant? accessGrant = null,
        IReadOnlyDictionary<CteMutation, object>? bulkCteSnapshots = null)
    {
        // The command's resolved quoting/case flags are set during preparation; ToBatchSql may be the
        // first to look at them, so prepare the command before rendering the DROP.
        if (!command.IsPrepared)
            command.PrepareCommand(false, CancellationToken.None);

        return RenderBatch([BatchStepSpec.ForResult(command)], sources, accessGrant: accessGrant, bulkCteSnapshots: bulkCteSnapshots);
    }

    private IReadOnlyList<BatchStepSpec> PrependTemporarySourceSteps(
        IReadOnlyList<BatchStepSpec> steps, int firstResult, List<ITemporarySource> sources)
    {
        var expanded = new List<BatchStepSpec>(steps.Count + sources.Count * 2);
        for (var i = 0; i < firstResult; i++)
            expanded.Add(steps[i]);

        var read = steps[firstResult].Query!;
        foreach (var source in sources)
        {
            var resultType = source.Source.ResultType ?? typeof(object);
            if (source is ITempTableSource table)
            {
                var create = new CreateTableAsCommand(resultType, table.Name, temporary: true, table.Source, table.Options);
                expanded.Add(BatchStepSpec.ForDeferredTableDrop(create, RenderDropTemporaryTable(read, table.Name)));
                expanded.Add(BatchStepSpec.ForCreateTableAs(create));
            }
            else
            {
                expanded.Add(BatchStepSpec.ForMutation(new CreateTempViewCommand(resultType, source.Name, source.Source)));
            }
        }

        for (var i = firstResult; i < steps.Count; i++)
            expanded.Add(steps[i]);

        return expanded;
    }

    private string RenderDropTemporaryTable(QueryCommand command, string name)
    {
        var quoted = command.ResolvedQuoteIdentifiers ? Dialect.QuoteIdentifier(name) : name;
        return SqlKeywords.Of(command.ResolvedKeywordCase, "drop table if exists ") + quoted;
    }

    /// <summary>Creates a provider-specific parameter with the given name and value.</summary>
    /// <param name="name">The parameter name, without the provider's prefix.</param>
    /// <param name="value">The parameter value, or <see langword="null"/>.</param>
    /// <returns>A new database parameter.</returns>
    public abstract DbParameter CreateParam(string name, object? value);

    /// <summary>
    /// Creates a provider-specific parameter from the <paramref name="command"/> the parameter is
    /// bound to. The default delegates to <see cref="CreateParam(string, object?)"/>, preserving every
    /// provider's current behaviour; a provider whose ADO driver rejects parameters minted by another
    /// driver (for example MySQL with <c>MySql.Data</c> vs <c>MySqlConnector</c>) overrides this to
    /// call <c>command.CreateParameter()</c>.
    /// </summary>
    /// <param name="command">The executing command the parameter will be added to.</param>
    /// <param name="name">The parameter name, without the provider's prefix.</param>
    /// <param name="value">The parameter value, or <see langword="null"/>.</param>
    /// <returns>A new database parameter.</returns>
    protected internal virtual DbParameter CreateParam(DbCommand command, string name, object? value)
        => CreateParam(name, value);

    /// <summary>
    /// Creates a provider-specific parameter from a <see cref="ProcedureParameter"/> descriptor: it
    /// delegates name/value to <see cref="CreateParam(string, object?)"/> and then applies the
    /// descriptor's <see cref="ParameterDirection"/>, <see cref="System.Data.DbType"/> and size.
    /// Providers with extra parameter options (for example SQL Server structured parameters) override
    /// this.
    /// </summary>
    /// <param name="parameter">The parameter descriptor.</param>
    /// <returns>A new database parameter configured from <paramref name="parameter"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="parameter"/>.<see cref="ProcedureParameter.Name"/> is <see langword="null"/>, empty or whitespace.</exception>
    /// <exception cref="NotSupportedException">The descriptor requests a structured parameter type the provider does not support.</exception>
    protected internal virtual DbParameter CreateProcedureParameter(ProcedureParameter parameter)
    {
        // Validate the descriptor before any provider work, so a malformed parameter fails with a
        // clear message and a fresh per-call command is disposed by the existing leak-safe path.
        ArgumentException.ThrowIfNullOrWhiteSpace(parameter.Name);

        // Reject an unsupported structured/table parameter before touching the provider, so no parameter
        // is allocated (and no provider-specific side effect runs) for a descriptor we cannot honour.
        if (parameter.Value is TableParameterValue || parameter.TypeName is not null)
        {
            if (!Dialect.SupportsTableValuedParameters)
                throw new NotSupportedException(
                    $"{GetType().Name} does not support table-valued parameters. "
                    + "Use SQL Server (native user-defined table type), or PostgreSQL, MySQL/MariaDB, SQLite or ClickHouse (array/JSON emulation).");

            // A provider that advertises the capability must override CreateProcedureParameter; reaching
            // the base means its override is missing the table-parameter branch.
            throw new NotSupportedException(
                $"{GetType().Name} advertises table-valued parameters but does not implement their binding.");
        }

        var dbParameter = CreateParam(parameter.Name, parameter.Value);

        return ApplyProcedureParameterMetadata(dbParameter, parameter);
    }

    /// <summary>
    /// Applies a descriptor's non-default <see cref="ParameterDirection"/>, <see cref="System.Data.DbType"/>
    /// and size to an already-minted provider parameter. Shared by the command-unaware
    /// <see cref="CreateProcedureParameter(ProcedureParameter)"/> and the provider command-aware override
    /// (<c>MySqlDataSession</c>) so both procedure paths apply the same metadata rule.
    /// </summary>
    /// <param name="dbParameter">The provider parameter to configure.</param>
    /// <param name="parameter">The descriptor carrying the metadata.</param>
    /// <returns><paramref name="dbParameter"/>, configured from <paramref name="parameter"/>.</returns>
    protected static DbParameter ApplyProcedureParameterMetadata(DbParameter dbParameter, ProcedureParameter parameter)
    {
        if (parameter.Direction != ParameterDirection.Input)
            dbParameter.Direction = parameter.Direction;

        if (parameter.DbType is { } dbType)
            dbParameter.DbType = dbType;

        if (parameter.Size is { } size)
            dbParameter.Size = size;

        return dbParameter;
    }

    /// <summary>
    /// Command-aware variant of <see cref="CreateProcedureParameter(ProcedureParameter)"/> used by the
    /// raw/procedure execution paths: it receives the command the parameter will be added to, so a
    /// provider whose ADO driver rejects a parameter minted by another driver can mint it through
    /// <c>command.CreateParameter()</c>. The default delegates to the command-unaware overload,
    /// preserving every provider's existing behavior; <c>MySqlDataSession</c> overrides it.
    /// </summary>
    /// <param name="command">The executing command the parameter will be added to.</param>
    /// <param name="parameter">The parameter descriptor.</param>
    /// <returns>A new database parameter configured from <paramref name="parameter"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="parameter"/>.<see cref="ProcedureParameter.Name"/> is <see langword="null"/>, empty or whitespace.</exception>
    /// <exception cref="NotSupportedException">The descriptor requests a structured parameter type the provider does not support.</exception>
    protected internal virtual DbParameter CreateProcedureParameter(DbCommand command, ProcedureParameter parameter)
        => CreateProcedureParameter(parameter);

    /// <summary>
    /// The refusal a <see cref="TimeOnly"/> projection raises for this provider, or <see langword="null"/>
    /// when the provider has a verified native time-of-day reader.
    /// <para>
    /// A context that does not override this refuses the projection: an unverified reader arm is never
    /// assumed to work, and the refusal is raised while the row mapper is composed and again in the scalar
    /// terminal, so a provider cannot end up "supported" because a driver happened to hand back a
    /// <see cref="TimeOnly"/>.
    /// </para>
    /// </summary>
    protected virtual string? TimeOnlyProjectionRefusal => TimeOnlyProjectionReader.GenericRefusal;

    // QueryExecutor lives outside the context type hierarchy, so it reaches the protected policy through
    // this internal seam, which still virtual-dispatches to the provider override.
    internal string? TimeOnlyProjectionRefusalValue => TimeOnlyProjectionRefusal;

    /// <summary>
    /// Maps a projected column to a reader accessor. Providers whose reader does not widen CLR
    /// types (SqlClient throws when a typed getter does not match the field type, for example an
    /// int column projected as long) can override this to read the value and convert it.
    /// </summary>
    public virtual Expression MapColumnExpression(SelectExpression column, Expression param) => RowMapperFactory.MapColumn(column, param, Dialect.SupportsNativeDuration, Dialect, TimeOnlyProjectionRefusal);

    /// <summary>
    /// Maps a projected column when the reader's actual field (storage) type is known. The CSV terminal
    /// calls this after the reader is open, passing <c>reader.GetFieldType(column.Index)</c>, so a
    /// provider can pick a typed getter for the storage type and convert to the projected type without
    /// going through <see cref="IDataRecord.GetValue"/>. It is a provider extension point: <c>protected</c>
    /// so it does not widen the context's public surface, and overridden by providers (for example
    /// <c>SqlServerDataSession</c>) whose reader does not widen numerics. The default ignores
    /// <paramref name="storageType"/> and delegates to <see cref="MapColumnExpression"/> so buffered
    /// materialization is unchanged.
    /// </summary>
    /// <param name="column">The projected column being read.</param>
    /// <param name="record">The data-reader expression the accessor is built from.</param>
    /// <param name="storageType">The reader's CLR field type for the column's ordinal.</param>
    /// <returns>An expression that reads (and, when needed, converts) the column value.</returns>
    protected virtual Expression MapTypedColumnExpression(SelectExpression column, Expression record, Type storageType)
        => MapColumnExpression(column, record);

    /// <summary>
    /// True when <see cref="MapTypedColumnExpression"/> will read <paramref name="column"/> through a
    /// typed getter even though <see cref="MapColumnExpression"/> (which has no storage type to work
    /// with) would box through <see cref="IDataRecord.GetValue"/>/<c>Convert.ChangeType(object)</c>. The
    /// CSV terminal calls this before the query is executed, when only the static projection is known,
    /// so it can reject a column that will box on every row without falsely rejecting a provider whose
    /// typed hook is storage-driven (SQL Server numeric widening). The default is <see langword="false"/>.
    /// </summary>
    /// <param name="column">The projected column about to be validated.</param>
    /// <returns><see langword="true"/> when the typed hook can bind the column box-free.</returns>
    protected virtual bool SupportsTypedColumnMapping(SelectExpression column) => false;

    // The CSV terminal lives outside the context type hierarchy, so it reaches the protected hook through
    // this internal seam, which still virtual-dispatches to the provider override.
    internal bool SupportsTypedColumn(SelectExpression column) => SupportsTypedColumnMapping(column);

    /// <summary>
    /// True when the provider can surface a PostgreSQL-style anonymous record or a caller-registered
    /// named composite as a single raw result-set column (see <c>RawMapperFactory.GetOrBuild</c>). The
    /// default is <see langword="false"/> so the PostgreSQL raw-row detection and its diagnostics stay
    /// confined to the provider that produces such columns; every other provider keeps its existing
    /// scalar/entity raw path.
    /// </summary>
    protected virtual bool SupportsRawRowColumns => false;

    // RawMapperFactory lives outside the context type hierarchy, so it reaches the protected hook through
    // this internal seam, which still virtual-dispatches to the provider override.
    internal bool RawRowColumnsSupported => SupportsRawRowColumns;

    /// <summary>
    /// Reports whether the provider authoritatively identifies the reader column at
    /// <paramref name="ordinal"/> as a genuine composite (a PostgreSQL named or struct composite) rather
    /// than a scalar or a provider struct. The default is <see langword="false"/>: without authoritative
    /// metadata no column is classified as a composite, so a dotted data type name or a metadata-probe
    /// exception never produces a composite verdict. The raw-row mapper consults this as its sole
    /// composite-identification source.
    /// </summary>
    /// <param name="reader">The reader whose current result set is being classified.</param>
    /// <param name="ordinal">The zero-based column ordinal.</param>
    /// <returns><see langword="true"/> when the provider identifies the column as a genuine composite.</returns>
    protected virtual bool IsGenuineCompositeColumn(DbDataReader reader, int ordinal) => false;

    // RawMapperFactory lives outside the context type hierarchy, so it reaches the protected hook through
    // this internal seam, which still virtual-dispatches to the provider override.
    internal bool IsGenuineCompositeRawRowColumn(DbDataReader reader, int ordinal)
        => IsGenuineCompositeColumn(reader, ordinal);

    // The CSV terminal lives outside the context type hierarchy, so it reaches the protected hook through
    // this internal seam, which still virtual-dispatches to the provider override.
    internal Expression MapTypedColumn(SelectExpression column, Expression record, Type storageType)
        => MapTypedColumnExpression(column, record, storageType);

    /// <summary>Resets the cached execution plan of <paramref name="queryCommand"/> so it is rebuilt on next use.</summary>
    /// <param name="queryCommand">The command whose plan should be discarded.</param>
    public void ResetPreparation(QueryCommand queryCommand)
        => _planner.ResetPreparation(queryCommand);

    /// <summary>Resolves the FROM source for <paramref name="srcType"/>, reusing the source carried by <paramref name="queryCommand"/> when present.</summary>
    /// <param name="srcType">The entity or source type to resolve.</param>
    /// <param name="queryCommand">The derived command whose source should be used, or <see langword="null"/>.</param>
    /// <returns>The resolved FROM expression, or <see langword="null"/> when the type is not mapped.</returns>
    public FromExpression? GetFrom(Type srcType, QueryCommand? queryCommand)
        => _planner.GetFrom(srcType, queryCommand);

    // DML execution (IMutationExecutor). Kept as explicit implementations so the mutation axis does
    // not widen the context's public surface; the public entry points live on the InsertBuilder.
    string IMutationExecutor.Render(MutationCommand command)
    {
        return BuildMutationSql(command).Sql;
    }

    bool IMutationExecutor.SupportsGeneratedColumns => Dialect.SupportsReturning || Dialect.SupportsOutput;

    string IMutationExecutor.RenderIdentityFunction(MutationCommand command)
    {
        EnsureIdentityFunctionSupported();
        // Mirror execution: a non-identity key cannot be read through the identity function.
        if (command is InsertCommand { IdentityColumn: not null })
            EnsureIdentityColumn(command);

        var (sql, _) = BuildInsertSql((InsertCommand)command);
        return sql + "; " + Dialect.MakeIdentityFunction(KeywordCase);
    }

    object? IMutationExecutor.ExecuteIdentityFunction(MutationCommand command)
    {
        EnsureIdentityFunctionSupported();
        DemandMutationAccess(command);
        var (sql, parameters) = BuildInsertSql((InsertCommand)command);
        // The identity function runs in the same batch as the insert: SCOPE_IDENTITY() is scoped to the
        // batch, so issuing it as a separate command would return NULL on SQL Server.
        return _executor.ExecuteScalar(sql + "; " + Dialect.MakeIdentityFunction(KeywordCase), parameters, command.MappingVariant, command.EntityType, command.RouteSources);
    }

    async Task<object?> IMutationExecutor.ExecuteIdentityFunction(MutationCommand command, CancellationToken cancellationToken)
    {
        EnsureIdentityFunctionSupported();
        DemandMutationAccess(command);
        var (sql, parameters) = BuildInsertSql((InsertCommand)command);
        return await _executor.ExecuteScalarAsync(sql + "; " + Dialect.MakeIdentityFunction(KeywordCase), parameters, cancellationToken, command.MappingVariant, command.EntityType, command.RouteSources).ConfigureAwait(false);
    }

    int IMutationExecutor.Execute(MutationCommand command)
    {
        DemandMutationAccess(command);
        var (sql, parameters) = BuildMutationSql(command);
        return _executor.ExecuteNonQuery(sql, parameters, command.MappingVariant, command.EntityType, command.RouteSources);
    }

    async Task<int> IMutationExecutor.Execute(MutationCommand command, CancellationToken cancellationToken)
    {
        DemandMutationAccess(command);
        var (sql, parameters) = BuildMutationSql(command);
        return await _executor.ExecuteNonQueryAsync(sql, parameters, cancellationToken, command.MappingVariant, command.EntityType, command.RouteSources).ConfigureAwait(false);
    }

    int IGrantedMutationExecutor.Execute(MutationCommand command, EntityAccessRequirements.Grant grant)
    {
        grant.Require(this, EntityAccessRequirements.ForMutation(command));
        var (sql, parameters) = BuildMutationSql(command);
        return _executor.ExecuteNonQuery(sql, parameters, command.MappingVariant, command.EntityType, command.RouteSources);
    }

    async Task<int> IGrantedMutationExecutor.ExecuteAsync(MutationCommand command, EntityAccessRequirements.Grant grant, CancellationToken cancellationToken)
    {
        grant.Require(this, EntityAccessRequirements.ForMutation(command));
        var (sql, parameters) = BuildMutationSql(command);
        return await _executor.ExecuteNonQueryAsync(sql, parameters, cancellationToken, command.MappingVariant, command.EntityType, command.RouteSources).ConfigureAwait(false);
    }

    object? IMutationExecutor.ExecuteIdentity(MutationCommand command)
    {
        if (Dialect.SupportsReturning || Dialect.SupportsOutput)
        {
            DemandMutationAccess(command);
            var (sql, parameters) = BuildInsertSql((InsertCommand)command);
            return _executor.ExecuteScalar(sql, parameters, command.MappingVariant, command.EntityType, command.RouteSources);
        }

        if (Dialect.SupportsLastInsertId)
        {
            EnsureIdentityColumn(command);
            DemandMutationAccess(command);
            var (sql, parameters) = BuildInsertSql((InsertCommand)command);
            _executor.ExecuteNonQuery(sql, parameters, command.MappingVariant, command.EntityType, command.RouteSources);
            return _executor.ExecuteScalar(Dialect.MakeLastInsertId(KeywordCase), [], command.MappingVariant, command.EntityType, command.RouteSources);
        }

        throw new NotSupportedException(
            $"{GetType().Name} cannot return a generated identity: the provider has no RETURNING, OUTPUT or LAST_INSERT_ID form. Use Insert() instead.");
    }

    async Task<object?> IMutationExecutor.ExecuteIdentity(MutationCommand command, CancellationToken cancellationToken)
    {
        if (Dialect.SupportsReturning || Dialect.SupportsOutput)
        {
            DemandMutationAccess(command);
            var (sql, parameters) = BuildInsertSql((InsertCommand)command);
            return await _executor.ExecuteScalarAsync(sql, parameters, cancellationToken, command.MappingVariant, command.EntityType, command.RouteSources).ConfigureAwait(false);
        }

        if (Dialect.SupportsLastInsertId)
        {
            EnsureIdentityColumn(command);
            DemandMutationAccess(command);
            var (sql, parameters) = BuildInsertSql((InsertCommand)command);
            await _executor.ExecuteNonQueryAsync(sql, parameters, cancellationToken, command.MappingVariant, command.EntityType, command.RouteSources).ConfigureAwait(false);
            return await _executor.ExecuteScalarAsync(Dialect.MakeLastInsertId(KeywordCase), [], cancellationToken, command.MappingVariant, command.EntityType, command.RouteSources).ConfigureAwait(false);
        }

        throw new NotSupportedException(
            $"{GetType().Name} cannot return a generated identity: the provider has no RETURNING, OUTPUT or LAST_INSERT_ID form. Use Insert() instead.");
    }

    IReadOnlyList<TResult> IMutationExecutor.ExecuteReturning<TResult>(MutationCommand command, SelectExpression[] selectList, bool oneColumn)
        => ExecuteReturningCore<TResult>(command, selectList, oneColumn, grant: null);

    async Task<IReadOnlyList<TResult>> IMutationExecutor.ExecuteReturning<TResult>(MutationCommand command, SelectExpression[] selectList, bool oneColumn, CancellationToken cancellationToken)
        => await ExecuteReturningCoreAsync<TResult>(command, selectList, oneColumn, grant: null, cancellationToken).ConfigureAwait(false);

    IReadOnlyList<TResult> IGrantedMutationExecutor.ExecuteReturning<TResult>(MutationCommand command, SelectExpression[] selectList, bool oneColumn, EntityAccessRequirements.Grant grant)
        => ExecuteReturningCore<TResult>(command, selectList, oneColumn, grant);

    async Task<IReadOnlyList<TResult>> IGrantedMutationExecutor.ExecuteReturningAsync<TResult>(MutationCommand command, SelectExpression[] selectList, bool oneColumn, EntityAccessRequirements.Grant grant, CancellationToken cancellationToken)
        => await ExecuteReturningCoreAsync<TResult>(command, selectList, oneColumn, grant, cancellationToken).ConfigureAwait(false);

    private IReadOnlyList<TResult> ExecuteReturningCore<TResult>(MutationCommand command, SelectExpression[] selectList, bool oneColumn, EntityAccessRequirements.Grant? grant)
    {
        EnsureReturningSupported(command);
        EnsureReturningMaterializable<TResult>(oneColumn);
        if (grant is null)
            DemandMutationAccess(command);
        else
            grant.Require(this, EntityAccessRequirements.ForMutation(command));
        var (sql, parameters) = BuildReturningSql(command);
        var mapper = RowMapperFactory.GetOrBuild<TResult>(sql, GetType(), selectList, oneColumn, MapColumnExpression);
        return _executor.ExecuteReader(sql, parameters, mapper, command.MappingVariant, command.EntityType, command.RouteSources);
    }

    private async Task<IReadOnlyList<TResult>> ExecuteReturningCoreAsync<TResult>(MutationCommand command, SelectExpression[] selectList, bool oneColumn, EntityAccessRequirements.Grant? grant, CancellationToken cancellationToken)
    {
        EnsureReturningSupported(command);
        EnsureReturningMaterializable<TResult>(oneColumn);
        if (grant is null)
            DemandMutationAccess(command);
        else
            grant.Require(this, EntityAccessRequirements.ForMutation(command));
        var (sql, parameters) = BuildReturningSql(command);
        var mapper = RowMapperFactory.GetOrBuild<TResult>(sql, GetType(), selectList, oneColumn, MapColumnExpression);
        return await _executor.ExecuteReaderAsync(sql, parameters, mapper, cancellationToken, command.MappingVariant, command.EntityType, command.RouteSources).ConfigureAwait(false);
    }

    private void DemandMutationAccess(MutationCommand command)
    {
        var interceptors = _interceptors.EntityAccessPolicies;
        if (interceptors.Length != 0)
            EntityAccessRequirements.Demand(this, interceptors, EntityAccessRequirements.ForMutation(command));
    }

    internal EntityAccessRequirements.Grant? DemandMutationAccessGrant(MutationCommand command)
    {
        var interceptors = _interceptors.EntityAccessPolicies;
        if (interceptors.Length == 0)
            return null;
        return EntityAccessRequirements.DemandAndGrant(this, interceptors, EntityAccessRequirements.ForMutation(command));
    }

    internal void DemandOpaqueEntityAccess()
        => EntityAccessRequirements.Demand(this, _interceptors.EntityAccessPolicies, null);

    internal bool HasEntityAccessPolicy => _interceptors.EntityAccessPolicies.Length != 0;

    internal IEntityAccessPolicy[] EntityAccessPolicies => _interceptors.EntityAccessPolicies;

    /// <summary>
    /// Determines whether an operation on an entity is allowed here: no static policy and no
    /// dynamic policy of this context denies the `(entityType, operation)` pair. This is the
    /// per-pair decision the query-level <see cref="IsAllowed{TResult}(QueryCommand{TResult})"/>
    /// composes.
    /// </summary>
    /// <param name="entityType">The mapped CLR entity type.</param>
    /// <param name="operation">The operation requiring access.</param>
    /// <returns><see langword="true"/> when every policy allows the pair; otherwise <see langword="false"/>.</returns>
    public bool IsAllowed(Type entityType, EntityOperation operation)
    {
        ArgumentNullException.ThrowIfNull(entityType);
        if (StaticEntityAccessPolicies is { Length: > 0 } staticPolicies)
        {
            foreach (var policy in staticPolicies)
                if (policy.IsDenied(entityType, operation, this))
                    return false;
        }

        foreach (var policy in EntityAccessPolicies)
            if (policy.IsDenied(entityType, operation, this))
                return false;

        return true;
    }

    /// <summary>
    /// Evaluates the static and dynamic access policies for a query through the standard preparation
    /// flow: a cache hit reuses the stored plan's requirements, a miss builds and publishes the plan
    /// exactly like an execution would. The command only contributes its required
    /// `(entityType, operation)` pairs; each pair is decided by
    /// <see cref="IsAllowed(Type, EntityOperation)"/>. No SQL is executed.
    /// </summary>
    /// <param name="query">The query to evaluate.</param>
    /// <returns><see langword="true"/> when every policy allows every required pair; otherwise <see langword="false"/>.</returns>
    public bool IsAllowed<TResult>(QueryCommand<TResult> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!HasEntityAccessPolicy && StaticEntityAccessPolicies is not { Length: > 0 })
            return true;

        try
        {
            var prepared = GetPreparedQueryCommand(query, createEnumerator: false, storeInCache: true, CancellationToken.None);
            var plan = UnwrapPlan(prepared);
            if (plan is null)
                return true;

            plan.StaticAccess.Demand(this, plan.AccessRequirements);
            if (plan.AccessRequirements is null)
                return false;

            foreach (var (entity, operation) in plan.AccessRequirements.Pairs)
                if (!IsAllowed(entity, operation))
                    return false;

            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private DbPreparedQueryCommand<TResult>? UnwrapPlan<TResult>(IPreparedQueryCommand<TResult> prepared)
    {
        if (prepared is IDeferredBulkCtePreparedQueryCommand<TResult> deferred)
            return BoundQueryInvocation<TResult>.GetPlan(deferred.PrepareExecution(this));
        return BoundQueryInvocation<TResult>.GetPlan(prepared);
    }

    internal (IPreparedQueryCommand<TResult>[] Plans, EntityAccessRequirements.Grant Grant)
        PrepareAuthorizedLists<TResult>(IReadOnlyList<QueryCommand<TResult>> commands, CancellationToken cancellationToken)
    {
        var plans = new IPreparedQueryCommand<TResult>[commands.Count];
        for (var i = 0; i < plans.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            plans[i] = _planner.PrepareTerminal(commands[i], true, cancellationToken, null);
        }
        return (plans, PreflightPrepared(plans));
    }

    internal EntityAccessRequirements.Grant PreflightPrepared<TResult>(IEnumerable<IPreparedQueryCommand<TResult>> plans)
        => PreflightAccess(plans.Select(DescribePreparedAccess));

    internal EntityAccessRequirements.Grant PreflightAccess(IEnumerable<EntityAccessRequirements?> requirements)
        => EntityAccessRequirements.Preflight(this, _interceptors.EntityAccessPolicies, requirements);

    internal static EntityAccessRequirements? DescribePreparedAccess<TResult>(IPreparedQueryCommand<TResult> plan)
    {
        // A deferred handle has not rendered yet; its requirements come from the value-free command
        // shape (the deferred source is not read).
        if (plan is IDeferredBulkCtePreparedQueryCommand<TResult> deferred)
            return deferred.DescribeAccess();

        var dbPlan = BoundQueryInvocation<TResult>.GetPlan(plan);
        return dbPlan?.PendingBatch is { } batch ? batch.AccessRequirements : dbPlan?.AccessRequirements;
    }

    internal TResult ReadAuthorizedScalar<TResult>(IPreparedQueryCommand<TResult> plan, EntityAccessRequirements.Grant grant)
        => _executor.ExecuteScalar(plan, [], throwIfNull: true, allowDatabaseNull: false, grant)!;

    internal TResult ReadAuthorizedFirst<TResult>(IPreparedQueryCommand<TResult> plan, EntityAccessRequirements.Grant grant)
        => _executor.First(plan, [], grant);

    internal TResult ReadAuthorizedSingle<TResult>(IPreparedQueryCommand<TResult> plan, EntityAccessRequirements.Grant grant)
        => _executor.Single(plan, [], grant);

    internal List<TResult> ReadAuthorizedList<TResult>(IPreparedQueryCommand<TResult> plan,
        EntityAccessRequirements.Grant grant)
        => _executor.ToList(plan, [], grant);

    internal List<TResult> ReadAuthorizedList<TResult>(IPreparedQueryCommand<TResult> plan, ReadOnlySpan<object?> args,
        EntityAccessRequirements.Grant grant)
        => _executor.ToList(plan, args, grant);

    internal Task<List<TResult>> ReadAuthorizedListAsync<TResult>(IPreparedQueryCommand<TResult> plan,
        EntityAccessRequirements.Grant grant, CancellationToken cancellationToken)
        => _executor.ToListAsync(plan, null, grant, cancellationToken);

    internal Task<List<TResult>> ReadAuthorizedListAsync<TResult>(IPreparedQueryCommand<TResult> plan, object[] args,
        EntityAccessRequirements.Grant grant, CancellationToken cancellationToken)
        => _executor.ToListAsync(plan, args, grant, cancellationToken);

    // Raw command execution (IRawCommandExecutor). Public so a concrete context exposes the entry
    // point directly; the role interface carries a throwing default for providers without raw support.
    // The returned ProcedureResult owns the per-call command and reader; the connection stays owned by
    // the context.
    /// <summary>
    /// Executes <paramref name="sql"/> with <paramref name="parameters"/> and returns a
    /// <see cref="ProcedureResult"/> owning the reader and command.
    /// </summary>
    /// <param name="sql">The command text to execute.</param>
    /// <param name="parameters">The parameters referenced by <paramref name="sql"/>.</param>
    /// <returns>The result, which must be disposed to release the reader and command.</returns>
    /// <remarks>
    /// <para>
    /// <b>SQL injection.</b> <paramref name="sql"/> is sent to the provider verbatim and never
    /// parameterised by the planner. Never concatenate untrusted input into it; pass values through
    /// <see cref="ProcedureParameter"/> so the provider binds them.
    /// </para>
    /// <para>
    /// <b>Open reader.</b> The returned <see cref="ProcedureResult"/> holds the command and its reader
    /// open until disposed. On SQL Server without MARS, an open reader blocks every other command on the
    /// same connection — dispose the result (and read/close it) before issuing another command on the
    /// context. On providers that support multiple active result sets this is provider-dependent.
    /// </para>
    /// <para>
    /// <b>Return values.</b> A <see cref="ParameterDirection.ReturnValue"/> parameter is populated only
    /// for a stored-procedure command type issued through
    /// <see cref="ExecuteProcedure(string, IReadOnlyList{ProcedureParameter})"/>, and only where the
    /// provider has a return status (SQL Server). Text commands like <c>EXEC</c> are provider-dependent
    /// and typically leave it unset; capture a value with an
    /// <see cref="ParameterDirection.Output"/> parameter instead.
    /// </para>
    /// <para>
    /// <b>Mapping.</b> <c>Read&lt;T&gt;()</c> accepts a scalar or a mapped entity. A mapped entity's
    /// metadata is resolved from <see cref="DataSessionCache.Metadata"/> or, when absent, registered on
    /// demand with the default mapping (attributes and auto-derived names, the context's naming
    /// convention applied). A scalar read of SQL <c>NULL</c> returns <c>default</c>; use a nullable
    /// <c>T</c> (for example <c>int?</c>) to observe a <c>NULL</c>.
    /// </para>
    /// </remarks>
    public ProcedureResult ExecuteRaw(string sql, params IReadOnlyList<ProcedureParameter> parameters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(parameters);

        var owner = _executor.OpenReader(sql, parameters, CommandType.Text);
        return new ProcedureResult(this, owner);
    }

    /// <summary>
    /// The process-wide raw SQL policy: set once by <see cref="ConfigureRawSqlPolicy"/> at startup or locked in
    /// as allowed by the first SQL context. Read-only afterwards.
    /// </summary>
    internal static bool DisallowRawSql => Volatile.Read(ref _rawSqlPolicy) == RawSqlDisallowed;

    private const int RawSqlUnconfigured = 0;
    private const int RawSqlAllowed = 1;
    private const int RawSqlDisallowed = 2;
    private static int _rawSqlPolicy;

    private const int EntityAccessEditable = 0;
    private const int EntityAccessFrozen = 1;
    private static readonly object _entityAccessPolicyGate = new();
    private static readonly List<IEntityAccessPolicy> _entityAccessPolicies = [];
    private static IEntityAccessPolicy[]? _entityAccessPoliciesSnapshot;
    private static int _entityAccessPolicyState;

    /// <summary>
    /// The process-wide static entity access policies frozen by the first SQL context, or
    /// <see langword="null"/> before that. Every policy must allow; the set never changes afterwards.
    /// </summary>
    internal static IEntityAccessPolicy[]? StaticEntityAccessPolicies => Volatile.Read(ref _entityAccessPoliciesSnapshot);

    /// <summary>
    /// Adds a process-wide static entity access policy. Call it during startup, before creating any
    /// SQL context; modules may register from static constructors. Several policies compose — every
    /// one must allow. The registration set is editable until the first SQL context freezes it.
    /// </summary>
    /// <param name="policy">The policy to add; must not be <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="policy"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The policies are already locked in by the first SQL context.</exception>
    public static void ConfigureEntityAccessPolicy(IEntityAccessPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        lock (_entityAccessPolicyGate)
        {
            ThrowIfEntityAccessFrozen();
            foreach (var existing in _entityAccessPolicies)
            {
                if (existing.GetType() == policy.GetType())
                    return;
            }

            _entityAccessPolicies.Add(policy);
        }
    }

    /// <summary>
    /// Removes every static registration of <typeparamref name="T"/>, like `RemoveAll` on a DI service
    /// collection. Call it during startup, before the first SQL context freezes the set.
    /// </summary>
    /// <typeparam name="T">The policy implementation type to remove.</typeparam>
    /// <exception cref="InvalidOperationException">The policies are already locked in by the first SQL context.</exception>
    public static void RemoveEntityAccessPolicies<T>() where T : class, IEntityAccessPolicy
    {
        lock (_entityAccessPolicyGate)
        {
            ThrowIfEntityAccessFrozen();
            _entityAccessPolicies.RemoveAll(policy => policy.GetType() == typeof(T));
        }
    }

    /// <summary>
    /// Removes every static entity access policy registration. Call it during startup, before the
    /// first SQL context freezes the set.
    /// </summary>
    /// <exception cref="InvalidOperationException">The policies are already locked in by the first SQL context.</exception>
    public static void ClearEntityAccessPolicies()
    {
        lock (_entityAccessPolicyGate)
        {
            ThrowIfEntityAccessFrozen();
            _entityAccessPolicies.Clear();
        }
    }

    private static void ThrowIfEntityAccessFrozen()
    {
        if (Volatile.Read(ref _entityAccessPolicyState) == EntityAccessFrozen)
            throw new InvalidOperationException("The process-wide entity access policies are already locked in by the first SQL context; configure them before creating any SQL context.");
    }

    private static void FreezeEntityAccessPolicies()
    {
        lock (_entityAccessPolicyGate)
        {
            if (_entityAccessPolicyState == EntityAccessFrozen)
                return;
            Volatile.Write(ref _entityAccessPoliciesSnapshot, [.. _entityAccessPolicies]);
            Volatile.Write(ref _entityAccessPolicyState, EntityAccessFrozen);
        }
    }

    /// <summary>Restores the editable state so a test can exercise the startup registration.</summary>
    internal static void ResetEntityAccessPolicyForTests()
    {
        lock (_entityAccessPolicyGate)
        {
            _entityAccessPolicies.Clear();
            Volatile.Write(ref _entityAccessPoliciesSnapshot, null);
            Volatile.Write(ref _entityAccessPolicyState, EntityAccessEditable);
        }
    }

    /// <summary>
    /// Sets the process-wide raw SQL policy once at startup, before creating any SQL context.
    /// Without an explicit setting, the first SQL context locks in <see langword="false"/>.
    /// </summary>
    /// <param name="disallowRawSql">Whether to prohibit raw SQL execution.</param>
    /// <exception cref="InvalidOperationException">The process-wide policy has already been set.</exception>
    public static void ConfigureRawSqlPolicy(bool disallowRawSql)
    {
        var policy = disallowRawSql ? RawSqlDisallowed : RawSqlAllowed;
        if (Interlocked.CompareExchange(ref _rawSqlPolicy, policy, RawSqlUnconfigured) != RawSqlUnconfigured)
            throw new InvalidOperationException("The process-wide raw SQL policy is already set.");
    }

    internal void CheckRawSqlAllowed()
    {
        if (DisallowRawSql)
            throw new InvalidOperationException("Raw SQL execution is disabled for this data context.");
    }

    /// <summary>
    /// Asynchronously executes <paramref name="sql"/> with <paramref name="parameters"/> and returns a
    /// <see cref="ProcedureResult"/> owning the reader and command. See
    /// <see cref="ExecuteRaw(string, IReadOnlyList{ProcedureParameter})"/> for the SQL-injection, open
    /// reader (MARS) and return-value notes.
    /// </summary>
    /// <param name="sql">The command text to execute.</param>
    /// <param name="parameters">The parameters referenced by <paramref name="sql"/>.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the result, which must be disposed to release the reader and command.</returns>
    public async Task<ProcedureResult> ExecuteRawAsync(string sql, IReadOnlyList<ProcedureParameter> parameters, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        ArgumentNullException.ThrowIfNull(parameters);

        var owner = await _executor.OpenReaderAsync(sql, parameters, CommandType.Text, cancellationToken).ConfigureAwait(false);
        return new ProcedureResult(this, owner);
    }

    /// <summary>
    /// Asynchronously executes <paramref name="sql"/> with <paramref name="parameters"/>, using
    /// <see cref="CancellationToken.None"/>. Convenience overload of
    /// <see cref="ExecuteRawAsync(string, IReadOnlyList{ProcedureParameter}, CancellationToken)"/> for
    /// callers whose static type is the concrete context.
    /// </summary>
    /// <param name="sql">The command text to execute.</param>
    /// <param name="parameters">The parameters referenced by <paramref name="sql"/>.</param>
    /// <returns>A task producing the result, which must be disposed to release the reader and command.</returns>
    public Task<ProcedureResult> ExecuteRawAsync(string sql, params IReadOnlyList<ProcedureParameter> parameters)
        => ExecuteRawAsync(sql, parameters, CancellationToken.None);

    /// <summary>
    /// Executes the stored procedure <paramref name="name"/> with <paramref name="parameters"/> and
    /// returns a <see cref="ProcedureResult"/> owning the reader and command. The command is sent with
    /// <see cref="CommandType.StoredProcedure"/>.
    /// </summary>
    /// <param name="name">The procedure name, passed to the provider as-is.</param>
    /// <param name="parameters">The procedure parameters (input, output, input/output and return value).</param>
    /// <returns>The result, which must be disposed to release the reader and command.</returns>
    /// <remarks>
    /// <para>
    /// <b>Name.</b> <paramref name="name"/> is not escaped, quoted or parameterised — it is set as the
    /// command's text. Never pass untrusted input as the procedure name. Parameter names are supplied
    /// without the provider's prefix (for example <c>@</c> for SQL Server).
    /// </para>
    /// <para>
    /// <b>PostgreSQL.</b> Npgsql maps <see cref="CommandType.StoredProcedure"/> to <c>CALL name(...)</c>,
    /// which invokes a <em>procedure</em> (PostgreSQL 11+), not a function. Call a function through
    /// <see cref="ExecuteRaw(string, IReadOnlyList{ProcedureParameter})"/> instead (for example
    /// <c>select * from f(@a)</c>). An <c>OUT</c>/<c>INOUT</c> parameter's value is read through
    /// <see cref="ProcedureResult.OutputParameters"/>.
    /// </para>
    /// <para>
    /// <b>Return values.</b> <see cref="ProcedureResult.ReturnValue"/> is populated only where the
    /// provider supports a procedure return status (SQL Server, through a
    /// <see cref="ParameterDirection.ReturnValue"/> parameter). MySQL and PostgreSQL have no such
    /// return value.
    /// </para>
    /// <para>
    /// <b>Capability.</b> SQL Server, PostgreSQL and MySQL/MariaDB support this call; SQLite,
    /// ClickHouse and the in-memory context throw <see cref="NotSupportedException"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The provider has no stored procedures (<c>ISqlDialect.SupportsStoredProcedures</c> is <c>false</c>).</exception>
    public ProcedureResult ExecuteProcedure(string name, params IReadOnlyList<ProcedureParameter> parameters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(parameters);
        ThrowIfStoredProceduresUnsupported();

        var owner = _executor.OpenReader(name, parameters, CommandType.StoredProcedure);
        return new ProcedureResult(this, owner);
    }

    /// <summary>
    /// Asynchronously executes the stored procedure <paramref name="name"/> with
    /// <paramref name="parameters"/> and returns a <see cref="ProcedureResult"/> owning the reader and
    /// command. See <see cref="ExecuteProcedure(string, IReadOnlyList{ProcedureParameter})"/> for the
    /// name, PostgreSQL and return-value notes.
    /// </summary>
    /// <param name="name">The procedure name, passed to the provider as-is.</param>
    /// <param name="parameters">The procedure parameters (input, output, input/output and return value).</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the result, which must be disposed to release the reader and command.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The provider has no stored procedures (<c>ISqlDialect.SupportsStoredProcedures</c> is <c>false</c>).</exception>
    public async Task<ProcedureResult> ExecuteProcedureAsync(string name, IReadOnlyList<ProcedureParameter> parameters, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(parameters);
        ThrowIfStoredProceduresUnsupported();

        var owner = await _executor.OpenReaderAsync(name, parameters, CommandType.StoredProcedure, cancellationToken).ConfigureAwait(false);
        return new ProcedureResult(this, owner);
    }

    /// <summary>
    /// Asynchronously executes the stored procedure <paramref name="name"/> with
    /// <paramref name="parameters"/>, using <see cref="CancellationToken.None"/>. Convenience overload
    /// of <see cref="ExecuteProcedureAsync(string, IReadOnlyList{ProcedureParameter}, CancellationToken)"/>
    /// for callers whose static type is the concrete context.
    /// </summary>
    /// <param name="name">The procedure name, passed to the provider as-is.</param>
    /// <param name="parameters">The procedure parameters (input, output, input/output and return value).</param>
    /// <returns>A task producing the result, which must be disposed to release the reader and command.</returns>
    public Task<ProcedureResult> ExecuteProcedureAsync(string name, params IReadOnlyList<ProcedureParameter> parameters)
        => ExecuteProcedureAsync(name, parameters, CancellationToken.None);

    private void ThrowIfStoredProceduresUnsupported()
    {
        if (!Dialect.SupportsStoredProcedures)
            throw new NotSupportedException(
                $"{GetType().Name} does not support stored procedures. "
                + "Use SQL Server, PostgreSQL or MySQL/MariaDB, or run the source as a text command with ExecuteRaw.");
    }

    // Bulk insert (IBulkInsertExecutor). The native path is provider-supplied through the
    // BulkInsertRows hooks; the portable path is the shared INSERT ... VALUES loop and is chosen by the
    // builder when the request needs RETURNING/OUTPUT, conflict handling or an identity-insert form, or
    // when the provider has no native bulk API.
    int IBulkInsertExecutor.BulkInsert(BulkInsertCommand command)
    {
        DemandBulkInsertAccess(command);
        var rows = command.SyncRows
            ?? throw new InvalidOperationException("BulkInsert is synchronous but the source is async; use BulkInsertAsync instead.");

        return BulkInsertRows(
            SqlMutationBuilder.RenderBulkTarget(Dialect, QuoteIdentifiers, command, NamingConvention),
            ResolveBulkColumnNames(command.Columns),
            command.Columns,
            rows,
            command.TimeoutSeconds,
            command.Batch?.MaxBatchSize,
            command.Progress,
            command.NotifyEvery,
            command.BulkCopy);
    }

    async Task<int> IBulkInsertExecutor.BulkInsertAsync(BulkInsertCommand command, CancellationToken cancellationToken)
    {
        DemandBulkInsertAccess(command);
        var rows = command.AsyncRows ?? new SyncToAsyncEnumerable<object?[]>(command.SyncRows!);

        return await BulkInsertRowsAsync(
            SqlMutationBuilder.RenderBulkTarget(Dialect, QuoteIdentifiers, command, NamingConvention),
            ResolveBulkColumnNames(command.Columns),
            command.Columns,
            rows,
            command.TimeoutSeconds,
            command.Batch?.MaxBatchSize,
            command.Progress,
            command.NotifyEvery,
            command.BulkCopy,
            cancellationToken).ConfigureAwait(false);
    }

    internal EntityAccessRequirements.Grant? DemandBulkInsertAccess(BulkInsertCommand command)
        => DemandBulkInsertAccess(EntityAccessRequirements.ForBulkInsert(command));

    internal EntityAccessRequirements.Grant? DemandBulkInsertAccess(EntityAccessRequirements requirements)
    {
        var interceptors = _interceptors.EntityAccessPolicies;
        if (interceptors.Length == 0)
            return null;
        return EntityAccessRequirements.DemandAndGrant(this, interceptors, requirements);
    }

    private string[] ResolveBulkColumnNames(IReadOnlyList<IPropertyMetadata> columns)
    {
        var names = new string[columns.Count];
        for (var i = 0; i < names.Length; i++)
            names[i] = SqlMutationBuilder.ResolveColumnName(columns[i], NamingConvention);

        return names;
    }

    /// <summary>
    /// Writes <paramref name="rows"/> through the provider's native bulk API. The default throws: a
    /// provider opts in by setting <c>ISqlDialect.SupportsBulkCopy</c> and overriding this method (and
    /// <see cref="BulkInsertRowsAsync"/>). The column names are already convention-resolved (unquoted); the
    /// table reference is already convention-resolved, schema-qualified and quoted when configured.
    /// </summary>
    /// <param name="tableName">The rendered target table reference (schema-qualified, quoted when configured).</param>
    /// <param name="columnNames">The convention-resolved (unquoted) written column names, in row order.</param>
    /// <param name="columns">The mapped columns, in row order (for CLR types and identity flags).</param>
    /// <param name="rows">The rows to write; each array matches <paramref name="columnNames"/> by ordinal.</param>
    /// <param name="commandTimeoutSeconds">The command timeout in seconds, or <see langword="null"/> for the provider default.</param>
    /// <param name="maxBatchSize">The maximum rows per batch, or <see langword="null"/> for the provider default.</param>
    /// <param name="progress">The progress callback, called with the cumulative written-row count, or <see langword="null"/>.</param>
    /// <param name="notifyEvery">The progress reporting interval in rows; the provider drives its cadence from it.</param>
    /// <param name="bulkCopy">The bulk-copy flags requested by the caller; only the provider's native path can express them.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="NotSupportedException">The provider has no native bulk implementation.</exception>
    protected virtual int BulkInsertRows(string tableName, IReadOnlyList<string> columnNames, IReadOnlyList<IPropertyMetadata> columns, IEnumerable<object?[]> rows, int? commandTimeoutSeconds, int? maxBatchSize, Action<int>? progress, int notifyEvery, BulkCopyFlags bulkCopy)
        => throw new NotSupportedException($"{GetType().Name} declares ISqlDialect.SupportsBulkCopy but does not implement the native bulk path.");

    /// <summary>Asynchronously writes <paramref name="rows"/> through the provider's native bulk API.</summary>
    /// <param name="tableName">The rendered target table reference (schema-qualified, quoted when configured).</param>
    /// <param name="columnNames">The convention-resolved (unquoted) written column names, in row order.</param>
    /// <param name="columns">The mapped columns, in row order (for CLR types and identity flags).</param>
    /// <param name="rows">The rows to write; each array matches <paramref name="columnNames"/> by ordinal.</param>
    /// <param name="commandTimeoutSeconds">The command timeout in seconds, or <see langword="null"/> for the provider default.</param>
    /// <param name="maxBatchSize">The maximum rows per batch, or <see langword="null"/> for the provider default.</param>
    /// <param name="progress">The progress callback, called with the cumulative written-row count, or <see langword="null"/>.</param>
    /// <param name="notifyEvery">The progress reporting interval in rows; the provider drives its cadence from it.</param>
    /// <param name="bulkCopy">The bulk-copy flags requested by the caller; only the provider's native path can express them.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the number of rows written.</returns>
    /// <exception cref="NotSupportedException">The provider has no native bulk implementation.</exception>
    protected virtual Task<int> BulkInsertRowsAsync(string tableName, IReadOnlyList<string> columnNames, IReadOnlyList<IPropertyMetadata> columns, IAsyncEnumerable<object?[]> rows, int? commandTimeoutSeconds, int? maxBatchSize, Action<int>? progress, int notifyEvery, BulkCopyFlags bulkCopy, CancellationToken cancellationToken)
        => throw new NotSupportedException($"{GetType().Name} declares ISqlDialect.SupportsBulkCopy but does not implement the native bulk path.");

    private (string Sql, List<Parameter> Parameters) BuildReturningSql(MutationCommand command)
        => command switch
        {
            InsertCommand insert => BuildInsertSql(insert),
            UpdateCommand update => BuildUpdateSql(update),
            DeleteCommand delete => BuildDeleteSql(delete),
            UpdateJoinCommand updateJoin => BuildUpdateJoinSql(updateJoin),
            DeleteJoinCommand deleteJoin => BuildDeleteJoinSql(deleteJoin),
            MergeCommand merge => BuildMergeSql(merge),
            _ => throw new NotSupportedException($"Unsupported returning mutation command {command.GetType().Name}."),
        };

    private (string Sql, List<Parameter> Parameters) BuildInsertSql(InsertCommand command)
        => BuildInsertSql(command, new DefaultParameterProvider(), string.Empty);

    private (string Sql, List<Parameter> Parameters) BuildInsertSql(InsertCommand command, IParameterProvider parameterProvider, string parameterNamePrefix, MutationRenderKind renderKind = MutationRenderKind.AdHoc, OutputIntoClause? captureInto = null)
    {
        // Server-expression values (#653) are rendered by the planner before the mutation builder
        // runs, through the same effective provider (variant prefix included) the builder will use,
        // so their captured parameters continue the statement's naming and lowering. The refusal
        // preflight inside the planner runs before any fragment — or the statement — is rendered.
        IReadOnlyDictionary<(int Column, int Row), string>? expressionSql = null;
        List<Parameter>? expressionParameters = null;
        MutationParameterLowering? lowering = null;
        IParameterProvider effectiveProvider = parameterProvider;
        if (command.Source is null && command.HasExpressionValues)
        {
            lowering = MutationParameterLowering.For(Dialect, renderKind);
            if (command.MappingVariant != MappingVariant.Default && parameterProvider is not PrefixedParameterProvider)
                effectiveProvider = new PrefixedParameterProvider(parameterProvider, command.MappingVariant.ParameterPrefix);
            expressionParameters = [];
            var source = this.CreateCommand(command.EntityType, new QueryDefinition { SrcType = command.EntityType });
            source.MappingVariant = command.MappingVariant;
            expressionSql = _planner.RenderInsertValueExpressions(command, source, effectiveProvider, expressionParameters, parameterNamePrefix, lowering);
        }

        if (command.ConflictSelect is { Predicate: { } condition })
        {
            if (command.Source is not null || renderKind != MutationRenderKind.AdHoc)
                throw new NotSupportedException("A conflict-select condition requires a standalone VALUES insert.");

            var predicate = this.CreateCommand(command.EntityType, new QueryDefinition
            {
                SrcType = command.EntityType,
                Condition = condition
            });
            predicate.MappingVariant = command.MappingVariant;
            var (predicateSql, predicateParameters) = _planner.RenderPredicate(predicate, parameterProvider, null, qualifyTarget: true);
            return SqlMutationBuilder.MakeInsert(Dialect, QuoteIdentifiers, NamingConvention, command, KeywordCase,
                parameterProvider: effectiveProvider, renderKind: renderKind, metadataProvider: EntityMetadataProvider,
                conflictPredicateSql: predicateSql, conflictParameters: predicateParameters,
                expressionSql: expressionSql, expressionParameters: expressionParameters, sharedLowering: lowering);
        }

        if (command.Source is null)
            return SqlMutationBuilder.MakeInsert(Dialect, QuoteIdentifiers, NamingConvention, command, KeywordCase, parameterProvider: effectiveProvider, renderKind: renderKind, captureInto: captureInto, metadataProvider: EntityMetadataProvider,
                expressionSql: expressionSql, expressionParameters: expressionParameters, sharedLowering: lowering);

        var (withSql, sourceSql, sourceParameters, maxRecursionStmt) = _planner.RenderSource(command.Source, parameterProvider, null, null, parameterNamePrefix);
        var (insertSql, parameters) = SqlMutationBuilder.MakeInsert(Dialect, QuoteIdentifiers, NamingConvention, command, KeywordCase, sourceSql, sourceParameters, parameterProvider, renderKind, captureInto, EntityMetadataProvider);

        // A data-modifying CTE (or a hoisted read CTE) must precede INSERT, not sit inside the SELECT; the
        // recursion limit is a statement tail, so it is appended after the whole INSERT ... SELECT.
        return (AppendMaxRecursionStmt(withSql is null ? insertSql : withSql + insertSql, maxRecursionStmt), parameters);
    }

    private (string Sql, List<Parameter> Parameters) BuildUpdateSql(UpdateCommand command)
        => BuildUpdateSql(command, new DefaultParameterProvider(), new List<Parameter>(), string.Empty);

    private (string Sql, List<Parameter> Parameters) BuildUpdateSql(UpdateCommand command, IParameterProvider provider, List<Parameter> parameters, string parameterNamePrefix, MutationRenderKind renderKind = MutationRenderKind.AdHoc, OutputIntoClause? captureInto = null)
    {
        if (!Dialect.SupportsUpdate)
            throw new NotSupportedException(
                $"{GetType().Name} does not support UPDATE: the provider has no synchronous single-statement UPDATE form.");

        // One parameter provider for the whole statement: the SET list, the predicate and the key
        // values must not restart parameter numbering, or their names would collide. One lowering too:
        // the fragments and the statement must accumulate their lowered occurrences on the same instance,
        // so the statement-level projection sees the whole statement (D4g).
        var lowering = MutationParameterLowering.For(Dialect, renderKind);
        var (setSql, _) = _planner.RenderAssignments(command, provider, parameters, parameterNamePrefix, lowering);

        // The source's prepared condition carries the target entity's global filter (injected during
        // preparation) and, for the predicate form, the user's WHERE. It is rendered in both forms: the
        // key form ANDs it to the key equalities so the row must match the key and the filter.
        var (whereSql, _) = _planner.RenderPredicate(command.Source, provider, parameters, parameterNamePrefix, lowering);

        return SqlMutationBuilder.MakeUpdate(Dialect, QuoteIdentifiers, NamingConvention, command, setSql, parameters, whereSql, provider, KeywordCase, renderKind, lowering, captureInto, EntityMetadataProvider);
    }

    private (string Sql, List<Parameter> Parameters) BuildMutationSql(MutationCommand command)
    {
        EnsureReturningSupportedIfNeeded(command);
        return command switch
        {
            InsertCommand insert => BuildInsertSql(insert),
            UpdateCommand update => BuildUpdateSql(update),
            UpdateJoinCommand updateJoin => BuildUpdateJoinSql(updateJoin),
            MergeCommand merge => BuildMergeSql(merge),
            DeleteCommand delete => BuildDeleteSql(delete),
            DeleteJoinCommand deleteJoin => BuildDeleteJoinSql(deleteJoin),
            TruncateCommand truncate => BuildTruncateSql(truncate),
            SqliteFts5Command sqliteFts5 => BuildSqliteFts5Sql(sqliteFts5),
            CreateTableAsCommand createTableAs => BuildCreateTableAsSql(createTableAs),
            CreateTempViewCommand createTempView => BuildCreateTempViewSql(createTempView),
            DropTableCommand dropTable => BuildDropTableSql(dropTable),
            _ => throw new NotSupportedException($"Unsupported mutation command {command.GetType().Name}."),
        };
    }

    private (string Sql, List<Parameter> Parameters) BuildMergeSql(MergeCommand command, MutationRenderKind renderKind = MutationRenderKind.AdHoc, OutputIntoClause? captureInto = null, IParameterProvider? parameterProvider = null)
    {
        if (command.Branches is null)
        {
            // A filtered SQL Server key upsert (SupportsMerge) is routed through the same filtered MERGE
            // renderer as the full-MERGE form: the target predicate is rendered into its ON. Every other
            // dialect has already refused in the builder's capability guard, so there is no filter here.
            var hasAssignments = command.KeyUpdateAssignments is not null || command.KeyInsertAssignments is not null;
            IParameterProvider? keyProvider = null;
            List<Parameter>? keyAccumulator = null;
            string? keyFilterSql = null;
            if (parameterProvider is not null
                || hasAssignments
                || (Dialect.SupportsMerge && command.Registry is not null))
            {
                // A batch step continues the batch-wide parameter sequence; a standalone render still
                // starts a fresh one, so its SQL and names are unchanged.
                keyProvider = parameterProvider ?? new DefaultParameterProvider();
                keyAccumulator = [];
            }

            if (Dialect.SupportsMerge && command.Registry is { } keyRegistry)
                keyFilterSql = _planner.RenderMergeTargetFilter(command.EntityType, command.FilterScope, keyRegistry, keyProvider!, keyAccumulator!, QuoteIdentifiers, NamingConvention, KeywordCase);

            MergeAssignmentFragment? keyUpdateFragment = null;
            MergeAssignmentFragment? keyInsertFragment = null;
            if (hasAssignments)
            {
                if (keyProvider is null || keyAccumulator is null || command.Registry is null)
                    throw new BuildSqlCommandException("A key-upsert expression requires an assignment render context.");

                // The native upsert reads the target table and (on a provider that has one) the proposed row;
                // SQL Server renders the key upsert as a general MERGE, so its source is a real relation and
                // its target is the MERGE alias. The original input row is always bound as parameters.
                var native = !Dialect.SupportsMerge;
                var renderInfo = new MergeAssignmentRenderInfo
                {
                    Form = native ? MergeAssignmentForm.NativeUpsert : MergeAssignmentForm.FullMerge,
                    ProviderName = Dialect.GetType().Name,
                    FormName = "key-upsert",
                    TargetReference = native ? QuotedMergeTableReference(command) : "target",
                    QualifyTarget = !native && Dialect.SupportsMergeTargetQualification,
                    // A native upsert exposes the proposed row under both provider spellings: ON CONFLICT's
                    // excluded.<column> and ON DUPLICATE KEY UPDATE's VALUES(<column>) (the dialect's own
                    // MakeUpsertValueReference decides which). A provider with neither has no proposed row.
                    SupportsExcluded = native && (Dialect.SupportsOnConflict || Dialect.SupportsOnDuplicateKey),
                    SourceRow = command.SourceRow,
                    Metadata = ResolveMergeMetadata(command.EntityType),
                    Dialect = Dialect,
                    QuoteIdentifiers = QuoteIdentifiers,
                    NamingConvention = NamingConvention,
                };

                if (command.KeyUpdateAssignments is { } updateAssignments)
                {
                    keyUpdateFragment = _planner.RenderMergeAssignments(updateAssignments, renderInfo.WithKind(MergeAssignmentFragmentKind.UpdateSet), command.EntityType, command.Registry, keyProvider, keyAccumulator, QuoteIdentifiers, NamingConvention, KeywordCase);
                }

                if (command.KeyInsertAssignments is { } insertAssignments)
                {
                    keyInsertFragment = _planner.RenderMergeAssignments(insertAssignments, renderInfo.WithKind(MergeAssignmentFragmentKind.Insert), command.EntityType, command.Registry, keyProvider, keyAccumulator, QuoteIdentifiers, NamingConvention, KeywordCase);
                }
            }

            if (command.Source is null)
                return SqlMutationBuilder.MakeMerge(Dialect, QuoteIdentifiers, NamingConvention, command, KeywordCase, keyProvider, null, null, keyAccumulator, null, null, keyFilterSql, this, renderKind, keyUpdateFragment: keyUpdateFragment, keyInsertFragment: keyInsertFragment, captureInto: captureInto, metadataProvider: EntityMetadataProvider);

            var (withInsert, sourceInsert, sourceInsertParameters, keyMaxRecursionStmt) = _planner.RenderSource(command.Source);
            var (insertSql, insertParameters) = SqlMutationBuilder.MakeMerge(Dialect, QuoteIdentifiers, NamingConvention, command, KeywordCase, keyProvider, sourceInsert, sourceInsertParameters, keyAccumulator, null, null, keyFilterSql, this, renderKind, keyUpdateFragment: keyUpdateFragment, keyInsertFragment: keyInsertFragment, captureInto: captureInto, metadataProvider: EntityMetadataProvider);
            return (AppendMaxRecursionStmt(withInsert is null ? insertSql : withInsert + insertSql, keyMaxRecursionStmt), insertParameters);
        }

        // Full MERGE: render the search conditions into the same accumulator the VALUES rows use, so their
        // autogenerated @pN names do not collide. Conditions are rendered first; the rows continue the sequence.
        // A batch step passes its shared provider, so the names continue the batch-wide sequence instead of
        // restarting at @p0 and colliding with the earlier steps' values.
        var provider = parameterProvider ?? new DefaultParameterProvider();
        var accumulator = new List<Parameter>();
        var quoteIdentifiers = command.Source?.ResolvedQuoteIdentifiers ?? QuoteIdentifiers;
        var namingConvention = command.Source?.ResolvedNamingConvention ?? NamingConvention;
        var keywordCase = command.Source?.ResolvedKeywordCase ?? KeywordCase;
        var registry = command.Registry!;

        string? matchConditionSql = null;
        if (command.MatchCondition is not null)
            matchConditionSql = _planner.RenderMergeCondition(command.MatchCondition, command.EntityType, registry, provider, accumulator, quoteIdentifiers, namingConvention, keywordCase);

        // The active target filter joins the ON predicate and every WHEN NOT MATCHED BY SOURCE arm. The
        // capability guard already refused forms that cannot carry it, and RenderMergeTargetFilter returns
        // null when the effective scope leaves no filter active (IgnoreFilters / no filter configured).
        var targetFilterSql = _planner.RenderMergeTargetFilter(command.EntityType, command.FilterScope, registry, provider, accumulator, quoteIdentifiers, namingConvention, keywordCase);

        string?[]? branchConditions = null;
        for (var i = 0; i < command.Branches.Count; i++)
        {
            if (command.Branches[i].Condition is not { } condition)
                continue;

            branchConditions ??= new string?[command.Branches.Count];
            branchConditions[i] = _planner.RenderMergeCondition(condition, command.EntityType, registry, provider, accumulator, quoteIdentifiers, namingConvention, keywordCase);
        }

        // Explicit branch assignments are rendered after the conditions and before the VALUES rows, so the
        // statement keeps one parameter sequence. A full MERGE reads the target alias and the source
        // relation; it has no proposed-row (excluded) reference.
        MergeAssignmentFragment?[]? branchAssignments = null;
        for (var i = 0; i < command.Branches.Count; i++)
        {
            if (command.Branches[i].Assignments is not { } assignments)
                continue;

            branchAssignments ??= new MergeAssignmentFragment?[command.Branches.Count];
            branchAssignments[i] = _planner.RenderMergeAssignments(
                assignments,
                MergeBranchAssignmentInfo(command.EntityType, command.Branches[i]),
                command.EntityType,
                registry,
                provider,
                accumulator,
                quoteIdentifiers,
                namingConvention,
                keywordCase);
        }

        if (command.Source is null)
        {
            var (sql, parameters) = SqlMutationBuilder.MakeMerge(Dialect, QuoteIdentifiers, NamingConvention, command, KeywordCase, provider, null, null, accumulator, matchConditionSql, branchConditions, targetFilterSql, this, renderKind, branchAssignments, captureInto: captureInto, metadataProvider: EntityMetadataProvider);
            return (sql, parameters);
        }

        var (withSql, sourceSql, _, maxRecursionStmt) = _planner.RenderSource(command.Source, provider, accumulator);
        // The source parameters already sit in the shared accumulator, so MakeMerge must not re-add them;
        // passing them again would duplicate every @pN.
        var (fullSql, fullParameters) = SqlMutationBuilder.MakeMerge(Dialect, QuoteIdentifiers, NamingConvention, command, KeywordCase, provider, sourceSql, null, accumulator, matchConditionSql, branchConditions, targetFilterSql, this, renderKind, branchAssignments, captureInto: captureInto, metadataProvider: EntityMetadataProvider);
        // MERGE is terminated with ';' (SQL Server): OPTION goes before that terminator, not after it.
        return (AppendMaxRecursionStmt(withSql is null ? fullSql : withSql + fullSql, maxRecursionStmt), fullParameters);
    }

    // The SQL that names the merge target table of a native upsert, quoted exactly like the statement's own
    // table reference so a target-role read and the INSERT target cannot diverge.
    private string QuotedMergeTableReference(MergeCommand command)
    {
        var table = SqlMutationBuilder.ResolveTableName(command.TableName, command.IsTableNameAuto, command.EntityType, NamingConvention);
        return QuoteIdentifiers ? Dialect.QuoteIdentifier(table) : table;
    }

    // The target entity metadata used to resolve an assignment right-hand-side member to its mapped column.
    private static IEntityMetadata? ResolveMergeMetadata(Type entityType)
        => DataSessionCache.Metadata.TryGetValue(entityType, out var metadata) ? metadata : null;

    // The render info of one full-MERGE branch assignment set.
    private MergeAssignmentRenderInfo MergeBranchAssignmentInfo(Type entityType, MergeBranch branch)
        => new()
        {
            Form = MergeAssignmentForm.FullMerge,
            Kind = branch.Action == MergeActionKind.Insert ? MergeAssignmentFragmentKind.Insert : MergeAssignmentFragmentKind.UpdateSet,
            ProviderName = Dialect.GetType().Name,
            FormName = "MERGE",
            TargetReference = "target",
            QualifyTarget = Dialect.SupportsMergeTargetQualification,
            SupportsExcluded = false,
            SourceRow = null,
            Metadata = ResolveMergeMetadata(entityType),
            Dialect = Dialect,
            QuoteIdentifiers = QuoteIdentifiers,
            NamingConvention = NamingConvention,
        };

    private (string Sql, List<Parameter> Parameters) BuildTruncateSql(TruncateCommand command)
    {
        if (!Dialect.SupportsTruncate)
            throw new NotSupportedException(
                $"{GetType().Name} does not support TRUNCATE; remove every row with CreateDeleteBuilder<T>().All() instead.");

        return (SqlMutationBuilder.MakeTruncate(Dialect, QuoteIdentifiers, NamingConvention, command, KeywordCase, EntityMetadataProvider), []);
    }

    private (string Sql, List<Parameter> Parameters) BuildSqliteFts5Sql(SqliteFts5Command command)
        => SqlMutationBuilder.MakeSqliteFts5(Dialect, command, KeywordCase);

    private (string Sql, List<Parameter> Parameters) BuildCreateTableAsSql(CreateTableAsCommand command)
    {
        // A SELECT ... INTO dialect (SQL Server) injects the target into the top-level select list; the
        // other dialects wrap the body (WITH kept inside the query, after AS) in CREATE TABLE ... AS SELECT.
        // Identifier quoting and keyword casing follow the source command (its override, else the context
        // default) so a per-command override applies to the target exactly as it does to the body.
        var quoteIdentifiers = command.Source.QuoteIdentifiers ?? QuoteIdentifiers;
        var keywordCase = command.Source.KeywordCase ?? KeywordCase;
        var selectInto = SqlMutationBuilder.ResolveCreateTableAsInto(Dialect, quoteIdentifiers, command, keywordCase);
        var (withSql, sourceSql, sourceParameters, maxRecursionStmt) = _planner.RenderSource(command.Source, selectInto);
        var (sql, parameters) = SqlMutationBuilder.MakeCreateTableAsSelect(Dialect, quoteIdentifiers, withSql, sourceSql, sourceParameters, command, keywordCase);
        return (AppendMaxRecursionStmt(sql, maxRecursionStmt), parameters);
    }

    /// <summary>Creates an empty session-local table with explicit CLR column types and a primary key.</summary>
    /// <param name="name">The unqualified table name.</param>
    /// <param name="columns">The column names and supported CLR storage types.</param>
    /// <param name="primaryKey">The exact name of the primary-key column.</param>
    /// <param name="withoutRowId">Whether to omit SQLite's hidden rowid; unsupported on PostgreSQL.</param>
    public Task CreateEmptyTempTable(string name, IReadOnlyList<(string Name, Type Type)> columns, string primaryKey, bool withoutRowId)
        => CreateEmptyTempTable(name, columns, primaryKey, withoutRowId, CancellationToken.None);

    /// <summary>Creates an empty session-local table with explicit CLR column types and a primary key.</summary>
    /// <param name="name">The unqualified table name.</param>
    /// <param name="columns">The column names and supported CLR storage types.</param>
    /// <param name="primaryKey">The exact name of the primary-key column.</param>
    /// <param name="withoutRowId">Whether to omit SQLite's hidden rowid; unsupported on PostgreSQL.</param>
    /// <param name="cancellationToken">Cancels the database operation.</param>
    public Task CreateEmptyTempTable(string name, IReadOnlyList<(string Name, Type Type)> columns, string primaryKey,
        bool withoutRowId, CancellationToken cancellationToken)
    {
        DemandOpaqueEntityAccess();
        return _executor.ExecuteNonQueryAsync(EmptyTempTableSql.Build(Dialect, KeywordCase, name, columns, primaryKey, withoutRowId), [], cancellationToken);
    }

    private (string Sql, List<Parameter> Parameters) BuildCreateTempViewSql(
        CreateTempViewCommand command, bool forceProjectionAliases = false)
    {
        if (Dialect is not SqlDialectBase { SupportsTempViews: true })
            throw new NotSupportedException("Temporary views are supported only by SQLite and PostgreSQL.");

        const string parameterError = "A temporary view cannot use bound SQL parameters in its defining query.";
        var (withSql, body, parameters, _) = _planner.RenderSource(command.Source, null, null,
            runtimeParameterError: parameterError, forceProjectionAliases: forceProjectionAliases);
        if (parameters.Count != 0)
            throw new NotSupportedException(parameterError);

        var keywordCase = command.Source.KeywordCase ?? KeywordCase;
        var create = SqlKeywords.Of(keywordCase, "create temp view ");
        var asClause = SqlKeywords.Of(keywordCase, " as ");
        return ($"{create}{Dialect.QuoteIdentifier(command.Name)}{asClause}{withSql}{body}", parameters);
    }

    internal string BuildDropTempViewSql(CreateTempViewCommand command)
    {
        // Qualify the DROP so it cannot target a persistent object on the connection's search path.
        var schema = ((SqlDialectBase)Dialect).TemporaryViewSchema!;
        var keywordCase = command.Source.KeywordCase ?? KeywordCase;
        return SqlKeywords.Of(keywordCase, "drop view if exists ")
            + Dialect.QuoteIdentifier(schema) + "." + Dialect.QuoteIdentifier(command.Name);
    }

    private (string Sql, List<Parameter> Parameters) BuildDropTableSql(DropTableCommand command)
        => (SqlMutationBuilder.MakeDropTableIfExists(Dialect, command.QuoteIdentifiers ?? QuoteIdentifiers, command.TargetName, command.KeywordCase ?? KeywordCase), []);

    // The recursion limit returned by MakeWithClause is a statement tail, not a WITH fragment: it must follow
    // the whole statement body and precede an optional terminal ';' (T-SQL requires OPTION before the MERGE
    // terminator). A null value leaves the statement byte-identical to the pre-#275 output.
    private static string AppendMaxRecursionStmt(string sql, string? maxRecursionStmt)
    {
        if (maxRecursionStmt is null)
            return sql;

        var trimmed = sql.TrimEnd();
        return trimmed.EndsWith(';')
            ? trimmed[..^1] + " " + maxRecursionStmt + ";"
            : trimmed + " " + maxRecursionStmt;
    }

    // A per-statement placeholder prefix for captured members: the shared parameter provider already
    // keeps inline values unique, but a member (closure variable) is named after the member, so two
    // statements capturing the same variable would otherwise collide in the ;-joined fallback.
    private static string BatchParameterPrefix(int index)
        => "b" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + "_";

    // Batch execution (IBatchExecutor). Rendering shares one parameter provider across every step so
    // placeholder names never collide, which is what makes both the ;-joined SQLite fallback and the
    // per-command DbBatch parameters correct. The execution primitive lives on QueryExecutor.
    BatchPlan IBatchExecutor.RenderBatch(IReadOnlyList<BatchStepSpec> steps)
        => RenderBatch(steps, null, explicitBatch: true);

    BatchPlan IBatchExecutor.RenderPreparedBatch(IReadOnlyList<BatchStepSpec> steps)
    {
        // A prepared batch normally renders once. A deferred bulk-insert CTE cannot: its SQL shape and
        // source rows are execution-local, and a registered handler requires a fresh decision for every
        // execution. Build a value-free shape now (no source read, no decision) and re-render on each
        // execution; the shape supplies validation, mappers and the captured values frozen at Prepare().
        // Without a handler the baseline prepared-batch behavior is preserved unchanged.
        if (_interceptors.EntityAccessPolicies.Length != 0
            && steps.Any(static step => StepHasDeferredBulkCte(step)))
        {
            var shape = RenderBatch(steps, null, explicitBatch: true, prepare: true,
                skipDeferredAccess: true, deferBulkBodyMaterialization: true);
            shape.PreparedDeferred = true;
            return shape;
        }
        return RenderBatch(steps, null, explicitBatch: true, prepare: true);
    }

    BatchPlan IBatchExecutor.RenderPreparedBatchExecution(IReadOnlyList<BatchStepSpec> steps)
    {
        // Demand the complete batch decision once, on the executing context, before RenderBatch
        // materializes the deferred source. Passing the grant through means the execution primitive
        // does not ask a second time; the plan is fresh, so no prior decision or source row is reused.
        var accessGrant = EntityAccessRequirements.DemandAndGrant(this, _interceptors.EntityAccessPolicies,
            EntityAccessRequirements.ForBatch(steps));
        return RenderBatch(steps, null, explicitBatch: true, prepare: true,
            accessGrant: accessGrant, keepExecutionGrant: true);
    }

    private static bool StepHasDeferredBulkCte(BatchStepSpec step)
        => step.Query?.HasDeferredBulkCte == true
        || step.TableVariableQuery?.HasDeferredBulkCte == true
        || step.CreateTableAs?.Source.HasDeferredBulkCte == true
        || ((step.Capture?.Mutation ?? step.Mutation) is { } mutation && MutationHasDeferredBulkCte(mutation));

    private static bool MutationHasDeferredBulkCte(MutationCommand mutation)
        => mutation switch
        {
            InsertCommand insert => insert.Source?.HasDeferredBulkCte == true,
            UpdateCommand update => update.Source.HasDeferredBulkCte,
            UpdateJoinCommand update => update.Source.HasDeferredBulkCte,
            DeleteJoinCommand delete => delete.Source.HasDeferredBulkCte,
            MergeCommand merge => merge.Source?.HasDeferredBulkCte == true || merge.Registry?.HasDeferredBulkCte == true,
            CreateTableAsCommand create => create.Source.HasDeferredBulkCte,
            CreateTempViewCommand view => view.Source.HasDeferredBulkCte,
            _ => false,
        };

    internal virtual bool SupportsOrderedVariantBatch => false;
    internal virtual bool VariantBatchUsesJoinedCommand => false;

    internal virtual string? OrderedDeferredTableSchema => null;

    internal BatchResult ExecuteBatchAcrossVariants(IReadOnlyList<BatchStepSpec> steps,
        IReadOnlyList<Func<IBatchExecutor, BatchPlan, int, IBatchResultMaterializer>> factories,
        IReadOnlyList<MappingVariant> variants)
    {
        var (renders, grant, total) = PrepareVariantGroups(steps, factories, variants);
        return ExecuteVariantGroups(renders, grant, total);
    }

    private BatchResult ExecuteVariantGroups(VariantBatchRender[] renders, EntityAccessRequirements.Grant? grant, int total)
    {
        if (renders.Length == 1)
        {
            var batch = renders[0].Batch;
            return grant is null
                ? batch.Executor.ExecuteBatchResults(batch.Plan, batch.Materializers)
                : _executor.RunPreflightedBatchMultiple(batch.Plan, batch.Materializers, grant);
        }

        var results = new (BatchResult Result, IReadOnlyList<int> Positions)[renders.Length];
        Parallel.For(0, renders.Length, i =>
        {
            var batch = renders[i].Batch;
            var result = grant is null
                ? batch.Executor.ExecuteBatchResults(batch.Plan, batch.Materializers)
                : _executor.RunPreflightedBatchMultiple(batch.Plan, batch.Materializers, grant);
            results[i] = (result, renders[i].ResultPositions);
        });
        return BatchResult.MergeVariantGroups(results, total);
    }

    internal async Task<BatchResult> ExecuteBatchAcrossVariantsAsync(IReadOnlyList<BatchStepSpec> steps,
        IReadOnlyList<Func<IBatchExecutor, BatchPlan, int, IBatchResultMaterializer>> factories,
        IReadOnlyList<MappingVariant> variants, CancellationToken cancellationToken)
    {
        var (renders, grant, total) = PrepareVariantGroups(steps, factories, variants);
        return await ExecuteVariantGroupsAsync(renders, grant, total, cancellationToken).ConfigureAwait(false);
    }

    private async Task<BatchResult> ExecuteVariantGroupsAsync(VariantBatchRender[] renders,
        EntityAccessRequirements.Grant? grant, int total, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (renders.Length == 1)
            return await RunVariantGroupAsync(renders[0], grant, cancellationToken).ConfigureAwait(false);

        var results = new (BatchResult Result, IReadOnlyList<int> Positions)[renders.Length];
        await Task.WhenAll(renders.Select((render, i) => Task.Run(async () =>
        {
            results[i] = (await RunVariantGroupAsync(render, grant, cancellationToken).ConfigureAwait(false), render.ResultPositions);
        }, cancellationToken))).ConfigureAwait(false);
        return BatchResult.MergeVariantGroups(results, total);
    }

    internal async IAsyncEnumerable<BatchResult> StreamBatchAcrossVariants(IReadOnlyList<BatchStepSpec> steps,
        IReadOnlyList<Func<IBatchExecutor, BatchPlan, int, IBatchResultMaterializer>> factories,
        IReadOnlyList<MappingVariant> variants, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var (renders, grant, _) = PrepareVariantGroups(steps, factories, variants);
        cancellationToken.ThrowIfCancellationRequested();
        var tasks = renders.Select(render => Task.Run(() => RunVariantGroupAsync(render, grant, cancellationToken), cancellationToken)).ToArray();
        foreach (var task in tasks)
        {
            // A consumer that stops early must not surface later group faults as unobserved.
            _ = task.ContinueWith(static t => _ = t.Exception, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        // Await the owning group at each input position, not in group or completion order.
        var positions = new (int Group, int Offset, int Count)[variants.Count];
        for (var g = 0; g < renders.Length; g++)
            foreach (var (variantIndex, offset, count) in renders[g].VariantSlices)
                positions[variantIndex] = (g, offset, count);

        foreach (var (group, offset, count) in positions)
        {
            var groupResult = await tasks[group].ConfigureAwait(false);
            yield return groupResult.Slice(offset, count);
        }
    }

    private Task<BatchResult> RunVariantGroupAsync(VariantBatchRender render,
        EntityAccessRequirements.Grant? accessGrant, CancellationToken cancellationToken)
    {
        var batch = render.Batch;
        return accessGrant is null
            ? batch.Executor.ExecuteBatchResultsAsync(batch.Plan, batch.Materializers, cancellationToken)
            : _executor.RunPreflightedBatchMultipleAsync(batch.Plan, batch.Materializers, accessGrant, cancellationToken);
    }

    internal sealed class VariantBatchRender
    {
        public required (IBatchExecutor Executor, BatchPlan Plan, IBatchResultMaterializer[] Materializers) Batch { get; init; }
        public required IReadOnlyList<int> ResultPositions { get; init; }
        public required IReadOnlyList<(int VariantIndex, int Offset, int Count)> VariantSlices { get; init; }
    }

    internal PreparedVariantBatch PrepareVariantBatch(IReadOnlyList<BatchStepSpec> steps,
        IReadOnlyList<Func<IBatchExecutor, BatchPlan, int, IBatchResultMaterializer>> factories,
        IReadOnlyList<MappingVariant> variants)
    {
        var (renders, _, total) = PrepareVariantGroups(steps, factories, variants, prepare: true);
        return new PreparedVariantBatch(this, renders, total);
    }

    internal sealed class PreparedVariantBatch
    {
        private readonly DataSession _session;
        private readonly VariantBatchRender[] _templates;
        private readonly PreparedBatchPlan[] _plans;
        private readonly long _parameterCount;
        private readonly int _total;

        internal PreparedVariantBatch(DataSession session, VariantBatchRender[] templates, int total)
        {
            _session = session;
            _templates = templates;
            _plans = templates.Select(static template => new PreparedBatchPlan(template.Batch.Plan)).ToArray();
            _parameterCount = _plans.Max(static plan => plan.ParameterCount);
            _total = total;
        }

        internal BatchResult Execute(object?[] parameters)
        {
            var (renders, grant) = Bind(parameters);
            return _session.ExecuteVariantGroups(renders, grant, _total);
        }

        internal Task<BatchResult> ExecuteAsync(object?[] parameters, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (renders, grant) = Bind(parameters);
            return _session.ExecuteVariantGroupsAsync(renders, grant, _total, cancellationToken);
        }

        private (VariantBatchRender[], EntityAccessRequirements.Grant?) Bind(object?[] parameters)
        {
            ArgumentNullException.ThrowIfNull(parameters);
            if (parameters.Length != _parameterCount)
                throw new ArgumentException($"The prepared batch requires {_parameterCount} runtime values, but received {parameters.Length}.", nameof(parameters));

            var grant = _session.HasEntityAccessPolicy
                ? _session.PreflightAccess(_templates.Select(static template => template.Batch.Plan.AccessRequirements))
                : null;
            var renders = new VariantBatchRender[_templates.Length];
            for (var i = 0; i < renders.Length; i++)
            {
                var template = _templates[i];
                renders[i] = new VariantBatchRender
                {
                    Batch = (template.Batch.Executor, _plans[i].BindValidated(parameters), template.Batch.Materializers),
                    ResultPositions = template.ResultPositions,
                    VariantSlices = template.VariantSlices,
                };
            }

            return (renders, grant);
        }
    }

    private sealed class VariantFragment
    {
        public required MappingVariant Variant { get; init; }
        public List<BatchStepSpec> Steps { get; } = new();
        public List<Func<IBatchExecutor, BatchPlan, int, IBatchResultMaterializer>> Results { get; } = new();
        public HashSet<QueryCommand> NestedReads { get; } = new(ReferenceEqualityComparer.Instance);

        public bool IsManagedNestedRead(QueryCommand? query)
            => query is not null && NestedReads.Contains(query);

        public bool IsManagedCteAndNestedRead(int cteIndex)
        {
            if (cteIndex < 1 || cteIndex + 1 >= Steps.Count)
                return false;
            var hasTempCreate = false;
            for (var i = 0; i < cteIndex; i++)
            {
                if (Steps[i].CreateTableAs is { Temporary: true })
                    hasTempCreate = true;
            }

            return hasTempCreate && IsManagedNestedRead(Steps[cteIndex + 1].Query);
        }
    }

    private (VariantBatchRender[] Renders, EntityAccessRequirements.Grant? Grant, int TotalResults) PrepareVariantGroups(
        IReadOnlyList<BatchStepSpec> steps,
        IReadOnlyList<Func<IBatchExecutor, BatchPlan, int, IBatchResultMaterializer>> factories,
        IReadOnlyList<MappingVariant> variants, bool prepare = false)
    {
        ArgumentNullException.ThrowIfNull(variants);
        if (!SupportsOrderedVariantBatch)
            throw new NotSupportedException("This provider does not support ordered variant batches.");
        if (variants.Count == 0 || variants.Distinct().Count() != variants.Count)
            throw new ArgumentException("Specify one or more distinct variants.", nameof(variants));

        foreach (var step in steps)
        {
            if (step.Capture is not null)
                throw new NotSupportedException("A batch scoped with AcrossBuckets(...) does not support OUTPUT INTO table-variable captures; run the capture unscoped or execute one batch per variant.");
            if (step.TableVariableStatement is not null)
                throw new NotSupportedException("A batch scoped with AcrossBuckets(...) does not support typed batch table variables or temporary tables; run them unscoped or execute one batch per variant.");
        }

        var fragments = new List<VariantFragment>(variants.Count);
        for (var i = 0; i < variants.Count; i++)
            fragments.Add(CloneDeclarationForVariant(steps, factories, variants[i], i));

        var interceptors = _interceptors.EntityAccessPolicies;
        var owners = new IConnectionManager[fragments.Count];
        for (var f = 0; f < fragments.Count; f++)
        {
            var fragment = fragments[f];
            var variant = fragment.Variant;
            if (fragment.Results.Count == 0)
                throw new InvalidOperationException("A batch needs at least one result-bearing query before it can be executed; add one with AddQuery().");
            if (fragment.NestedReads.Count > 0 && !HasManagedCteShape(fragment))
                throw new NotSupportedException("Declare a temporary-table creation, an UPDATE RETURNING CTE result, a nested read over the temporary table, and a drop in that order.");

            CheckBatchRawSql(fragment.Steps, CancellationToken.None);
            IConnectionManager? manager = null;
            var kind = BatchKind(fragment.Steps);
            var followsReturningUpdate = false;
            var followsManagedReturningUpdate = false;
            for (var i = 0; i < fragment.Steps.Count; i++)
            {
                var step = fragment.Steps[i];
                var source = step.Query ?? step.CreateTableAs?.Source ?? (step.Mutation as CreateTempViewCommand)?.Source;
                if (source is not null)
                {
                    if (!ReferenceEquals(source.DataSession, this))
                        throw new ArgumentException("Use queries from the batch's context.", nameof(variants));
                    if (!source.IsPrepared)
                        source.PrepareCommand(false, CancellationToken.None);
                    if (followsReturningUpdate &&
                        (!ReferenceEquals(step.Query, source) || source.MappingVariant != variant ||
                         !IsSimpleOrderedReadShape(source, variant) || source.Ctes is { Count: > 0 } ||
                         source.HasTemporarySource() ||
                         (followsManagedReturningUpdate
                             ? !fragment.IsManagedNestedRead(source)
                             : source.RouteEntityType is null ||
                               source.From is { TemporarySource: not null } or { SubQuery: not null })))
                        throw new NotSupportedException("An ordered UPDATE RETURNING read can only be followed by a scoped table read.");

                    if (source.HasDataModifyingCte)
                    {
                        var managed = fragment.IsManagedCteAndNestedRead(i);
                        var ordinary = i == 0 && (fragment.Steps.Count == 1 ||
                            (fragment.Steps.Count == 2 && fragment.Steps[1].Query is not null));
                        if ((!managed && !ordinary) ||
                            !ReferenceEquals(step.Query, source) ||
                            !IsOrderedReturningUpdateRead(source, variant))
                            throw new NotSupportedException("Use typed table steps instead of deferred temporary sources or modifying CTEs.");

                        kind = CommandKind.Write;
                        var updateManager = ManagerFor(variant, CommandRouteSources.Collect(source), kind);
                        if (manager is not null && !ReferenceEquals(manager, updateManager))
                            throw new NotSupportedException("Each variant must stay on one connection in its declared scope.");
                        manager = updateManager;
                        followsReturningUpdate = true;
                        followsManagedReturningUpdate = managed;
                        continue;
                    }
                    if (fragment.IsManagedNestedRead(source))
                    {
                        if (!followsManagedReturningUpdate || source.From?.SubQuery is not { } nested ||
                            !IsSimpleOrderedReadShape(nested, variant) || nested.Ctes is { Count: > 0 })
                            throw new NotSupportedException("The nested read requires a simple derived read after a managed UPDATE RETURNING CTE result.");

                        continue;
                    }
                    if (source.HasTemporarySource())
                    {
                        var routeSources = InsertOrderedDeferredSourceSteps(fragment.Steps, i, step.Query, variant);
                        var deferredManager = ManagerFor(variant, routeSources, CommandKind.Write);
                        if (manager is not null && !ReferenceEquals(manager, deferredManager))
                            throw new NotSupportedException("Each variant must stay on one connection in its declared scope.");
                        manager = deferredManager;
                        i += 2;
                        continue;
                    }
                }
                if (BatchStepRoute(step) is not { } route)
                    continue;
                if (route.Scope != variant)
                    throw new NotSupportedException("Each variant must stay on one connection in its declared scope.");
                // A step with no routing rule (for example a read of a raw temporary table name)
                // rides along on the host the routed steps selected, exactly as in an ordinary
                // batch; only routed steps decide the variant's connection.
                if (!RouteFor(route.Sources, route.Scope).HasTopology)
                    continue;
                var current = ManagerFor(route.Scope, route.Sources, kind);
                if (manager is not null && !ReferenceEquals(manager, current))
                    throw new NotSupportedException("Each variant must stay on one connection in its declared scope.");
                manager = current;
            }
            owners[f] = manager ?? _connectionManager;
        }

        EntityAccessRequirements.Grant? accessGrant = null;
        if (!prepare && interceptors.Length != 0)
        {
            var allSteps = fragments.SelectMany(static fragment => fragment.Steps).ToArray();
            accessGrant = EntityAccessRequirements.Preflight(this, interceptors, [EntityAccessRequirements.ForBatch(allSteps)]);
        }

        var groups = new Dictionary<DbConnection, VariantBatchGroup>(ReferenceEqualityComparer.Instance);
        var groupOrder = new List<VariantBatchGroup>();
        var resultOffset = 0;
        for (var f = 0; f < fragments.Count; f++)
        {
            var owner = owners[f];
            var connection = owner.GetConnection();
            if (!groups.TryGetValue(connection, out var group))
            {
                group = new VariantBatchGroup(owner);
                groups.Add(connection, group);
                groupOrder.Add(group);
            }
            else if (!ReferenceEquals(group.Manager, owner))
                throw new NotSupportedException("A variant batch cannot use one connection through different owners.");

            group.Add(fragments[f].Steps, fragments[f].Results, resultOffset, f);
            resultOffset += fragments[f].Results.Count;
        }

        // Rendering and mapper construction use context-owned planning state. Only already
        // prepared batches run concurrently, and each worker owns a distinct connection.
        var renders = new VariantBatchRender[groupOrder.Count];
        var runtimeVariants = prepare
            ? variants.Select(static (variant, index) => (variant, index)).ToDictionary(static entry => entry.variant, static entry => entry.index)
            : null;
        for (var g = 0; g < groupOrder.Count; g++)
        {
            var group = groupOrder[g];
            renders[g] = new VariantBatchRender
            {
                Batch = BindVariantBatch(RenderVariantBatch(group.Steps, group.Manager,
                        deferredSourcesExpanded: true, prepare: prepare, runtimeVariants: runtimeVariants),
                    (executor, plan, index) => group.Factories[index](executor, plan, index)),
                ResultPositions = group.ResultPositions,
                VariantSlices = group.VariantSlices,
            };
        }

        if (accessGrant is not null)
            foreach (var render in renders)
                accessGrant.Require(this, render.Batch.Plan.AccessRequirements);

        return (renders, accessGrant, resultOffset);
    }

    private static bool HasManagedCteShape(VariantFragment fragment)
    {
        for (var i = 0; i < fragment.Steps.Count; i++)
        {
            if (fragment.Steps[i].Query is { HasDataModifyingCte: true } && fragment.IsManagedCteAndNestedRead(i))
                return true;
        }

        return false;
    }

    private VariantFragment CloneDeclarationForVariant(IReadOnlyList<BatchStepSpec> steps,
        IReadOnlyList<Func<IBatchExecutor, BatchPlan, int, IBatchResultMaterializer>> factories,
        MappingVariant variant, int variantIndex)
    {
        var state = new VariantCloneState(this, variant, variantIndex);
        var fragment = new VariantFragment { Variant = variant };
        fragment.Results.AddRange(factories);
        foreach (var step in steps)
        {
            if (step.CreateTableAs is { Temporary: true, Options: { DropExisting: false } } tempCreate)
            {
                // Drop any leftover from a previous variant on this session first. When the
                // provider names its temporary schema, qualify the drop so it can never resolve
                // a persistent table carrying the same name.
                var dropSql = OrderedDeferredTableSchema is { } tempSchema
                    ? SqlKeywords.Of(KeywordCase.Lower, "drop table if exists ")
                        + Dialect.QuoteIdentifier(tempSchema) + "." + Dialect.QuoteIdentifier(tempCreate.TargetName)
                    : SqlMutationBuilder.MakeDropTableIfExists(Dialect, true, tempCreate.TargetName);
                fragment.Steps.Add(BatchStepSpec.ForRaw(dropSql));
            }
            fragment.Steps.Add(state.CloneStep(step));
        }

        string? tempName = null;
        foreach (var step in steps)
        {
            if (step.CreateTableAs is { Temporary: true } create)
            {
                tempName = create.TargetName;
                break;
            }
        }

        if (tempName is not null)
        {
            foreach (var step in fragment.Steps)
            {
                if (step.Query?.From?.SubQuery?.From?.Table == tempName)
                    fragment.NestedReads.Add(step.Query);
            }
        }

        return fragment;
    }

    private static readonly Regex VariantSqlTokenPattern = new(@"[@$#:]?[A-Za-z_][A-Za-z0-9_]*", RegexOptions.Compiled);

    private sealed class VariantCloneState
    {
        private readonly DataSession _context;
        private readonly MappingVariant _variant;
        private readonly string _suffix;
        private readonly Dictionary<QueryCommand, QueryCommand> _cloned = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<QueryCommand> _stamped = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<Type, string?> _tableNames = new();
        private static readonly Regex VariantManagedVariablePattern = new(@"@__nv_[A-Za-z0-9_]+", RegexOptions.Compiled);

        public VariantCloneState(DataSession context, MappingVariant variant, int variantIndex)
        {
            _context = context;
            _variant = variant;
            _suffix = "__v" + variantIndex.ToString(CultureInfo.InvariantCulture);
        }

        public BatchStepSpec CloneStep(BatchStepSpec step)
        {
            if (step.Query is { } query)
                return BatchStepSpec.ForResult(CloneQuery(query));
            if (step.CreateTableAs is { } create)
                return BatchStepSpec.ForCreateTableAs(new CreateTableAsCommand(
                    create.EntityType, create.TargetName, create.Temporary, CloneQuery(create.Source), create.Options));
            if (step.ManagedSql is { } managed)
                return BatchStepSpec.ForManagedSql(RewriteStatement(managed));
            if (step.RawSql is { } raw)
            {
                if (step.RawParameters is { Count: > 0 } parameters)
                {
                    var renamed = new ProcedureParameter[parameters.Count];
                    var replacements = new Dictionary<string, string>(StringComparer.Ordinal);
                    for (var i = 0; i < parameters.Count; i++)
                    {
                        var descriptor = parameters[i];
                        renamed[i] = descriptor with { Name = descriptor.Name + _suffix };
                        var bare = BatchStepSpec.NormalizeRawParameterName(descriptor.Name);
                        replacements["@" + bare] = "@" + bare + _suffix;
                        replacements["$" + bare] = "$" + bare + _suffix;
                        replacements[":" + bare] = ":" + bare + _suffix;
                    }

                    return BatchStepSpec.ForRaw(RewriteTokens(raw, replacements, rewriteAllAtTokens: false), renamed, _context.Dialect);
                }

                return step;
            }
            if (step.Mutation is { } mutation)
                return step.ValidateTypedMutationScope
                    ? BatchStepSpec.ForTypedMutation(CloneMutation(mutation))
                    : BatchStepSpec.ForMutation(CloneMutation(mutation));
            if (step.DeferredTableDrop is { } deferred)
                return BatchStepSpec.ForDeferredTableDrop(new CreateTableAsCommand(
                    deferred.Create.EntityType, deferred.Create.TargetName, deferred.Create.Temporary,
                    CloneQuery(deferred.Create.Source), deferred.Create.Options), deferred.Sql);
            return step;
        }

        private BatchStatement RewriteStatement(BatchStatement statement)
        {
            var replacements = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var parameter in statement.Parameters)
                replacements["@" + parameter.Name] = "@" + parameter.Name + _suffix;
            var sql = RewriteTokens(statement.Sql, replacements, rewriteAllAtTokens: true);
            var parameters = new Parameter[statement.Parameters.Count];
            for (var i = 0; i < parameters.Length; i++)
            {
                var source = statement.Parameters[i];
                parameters[i] = new Parameter(source.Name + _suffix, source.Value)
                {
                    DbType = source.DbType,
                    Size = source.Size,
                    Precision = source.Precision,
                    Scale = source.Scale,
                    Stable = source.Stable,
                    HasConversion = source.HasConversion,
                    IsBatchProcedureInput = source.IsBatchProcedureInput,
                    IsBatchRawParameter = source.IsBatchRawParameter,
                };
            }

            return new BatchStatement(sql, parameters, statement.RawParameters);
        }

        private string RewriteTokens(string sql, Dictionary<string, string> replacements, bool rewriteAllAtTokens)
            => VariantSqlTokenPattern.Replace(sql, match =>
            {
                var token = match.Value;
                if (replacements.TryGetValue(token, out var renamed))
                    return renamed;
                return rewriteAllAtTokens && token.StartsWith('@') ? token + _suffix : token;
            });

        private QueryCommand CloneQuery(QueryCommand source)
        {
            if (_cloned.TryGetValue(source, out var existing))
                return existing;
            var clone = source.Clone();
            _cloned.Add(source, clone);
            Stamp(clone);
            if (clone.IsPrepared)
                clone.ResetPreparationPreservingFromForClone();
            return clone;
        }

        private void Stamp(QueryCommand clone)
        {
            if (!_stamped.Add(clone))
                return;
            clone.DataSession = _context;
            // The AcrossBuckets scope is authoritative for the copy: a variant baked into a
            // declaration command at build time (shard-key resolution or an explicit placeholder
            // scope used to build a sharded query) is replaced by the variant being cloned.
            clone.MappingVariant = _variant;

            if (clone.From is { } from)
                clone.From = RewriteEntityTable(RewriteFrom(from), clone.EntityType);
            if (clone.Joins is { } joins)
            {
                var rewrittenJoins = new JoinExpression[joins.Length];
                for (var i = 0; i < joins.Length; i++)
                {
                    var joinClone = joins[i].ShallowCloneForVariant();
                    if (RewriteFrom(joinClone.From) is { } rewrittenFrom)
                        joinClone.SetFrom(RewriteEntityTable(rewrittenFrom, joinClone.EntityType) ?? rewrittenFrom);
                    rewrittenJoins[i] = joinClone;
                }
                clone.ReplaceJoinsForVariantClone(rewrittenJoins);
            }
            if (clone.UnionQuery is { } union)
                clone.ReplaceUnionForVariantClone(CloneQuery(union));
            if (clone.ReferencedQueries is { Count: > 0 } authoredReferences)
                clone.ReplaceReferencedQueriesForVariantClone(authoredReferences.Select(CloneQuery).ToList());
            if (clone.Prep?.ReferencedQueries is { } references)
                clone.Prepared.ReferencedQueries = references.Select(CloneQuery).ToList();
            if (clone.Ctes is { Count: > 0 } ctes)
            {
                var rewritten = new List<CteDefinition>(ctes.Count);
                foreach (var definition in ctes)
                    rewritten.Add(RewriteCte(definition));
                clone.Ctes = rewritten;
            }
        }

        private FromExpression? RewriteFrom(FromExpression? from)
        {
            if (from is null)
                return null;
            var result = from.CloneForVariantExecution(CloneQuery);
            if (result.TemporarySource is { } temporary)
            {
                var clonedSource = CloneQuery(temporary.Source);
                return result.WithTemporarySource(CreateTemporarySource(temporary, clonedSource));
            }
            if (result.RawSqlSource is { Parameters: null } rawSql)
            {
                // Provider-managed session variables (SqlServerVariantVariables reads) are
                // declared by ManagedSql steps that the clone uniquifies per variant; a
                // parameterless FromSql read must reference the same uniquified names.
                var rewrittenSql = VariantManagedVariablePattern.Replace(rawSql.Sql, match => match.Value + _suffix);
                if (!ReferenceEquals(rewrittenSql, rawSql.Sql))
                    result = result.WithRawSqlSource(new RawSqlSourceExpression(rewrittenSql, null));
            }
            return result;
        }

        private FromExpression? RewriteEntityTable(FromExpression? from, Type? entityType)
        {
            if (from is null || entityType is null || entityType == typeof(TableAlias) ||
                from.Table is null || from.TableNameOverride is not null ||
                from.IsTableVariableSource || from.TemporarySource is not null || from.SubQuery is not null ||
                from.Pivot is not null || from.TableFunction is not null || from.RawSqlSource is not null ||
                from.DerivedFragment is not null || from.LinqSource is not null || from.XmlNodes is not null)
                return from;

            // An entity source's physical table name is baked in when its builder was created
            // (under the placeholder scope used to build a sharded declaration query); resolve
            // it again for the variant this copy runs under. Only a registered entity type has a
            // physical table to resolve (a joined projection source keeps its target's name).
            if (!DataSessionCache.Metadata.TryGetValue(entityType, out var registered) ||
                string.IsNullOrEmpty(registered.TableName))
                return from;
            if (!_tableNames.TryGetValue(entityType, out var physicalName))
            {
                physicalName = _context.EntityMetadataProvider.GetMetadata(entityType, _variant).TableName;
                _tableNames.Add(entityType, physicalName);
            }

            return physicalName is not null && physicalName != from.Table
                ? from.WithPhysicalTable(physicalName)
                : from;
        }

        private static ITemporarySource CreateTemporarySource(ITemporarySource source, QueryCommand clonedSource)
        {
            var type = source.GetType();
            object[] args = source is ITempTableSource table
                ? [clonedSource, table.Name, table.Options]
                : [clonedSource];
            foreach (var ctor in type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                var parameters = ctor.GetParameters();
                if (parameters.Length != args.Length)
                    continue;
                var matches = true;
                for (var i = 0; i < args.Length; i++)
                {
                    if (!parameters[i].ParameterType.IsInstanceOfType(args[i]))
                    {
                        matches = false;
                        break;
                    }
                }
                if (matches)
                    return (ITemporarySource)ctor.Invoke(args);
            }

            throw new MissingMethodException(type.FullName, ".ctor");
        }

        private CteDefinition RewriteCte(CteDefinition definition)
        {
            if (definition.Mutation is { } mutation)
            {
                if (mutation.IsDeferred)
                    throw new NotSupportedException("A batch scoped with AcrossBuckets(...) does not support deferred bulk-insert CTE bodies.");
                return definition.WithMutation(CloneMutation(mutation.Command));
            }

            return definition.WithQuery(CloneQuery(definition.Query));
        }

        private MutationCommand CloneMutation(MutationCommand source)
        {
            var clone = source.ShallowCloneForVariant();
            for (var type = clone.GetType(); type is not null; type = type.BaseType)
            {
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (!typeof(QueryCommand).IsAssignableFrom(field.FieldType))
                        continue;
                    if (field.GetValue(clone) is QueryCommand query)
                        field.SetValue(clone, CloneQuery(query));
                }
            }

            clone.MappingVariant = _variant;
            if (clone is UpdateJoinCommand updateJoin)
                updateJoin.Source.From = RewriteEntityTable(updateJoin.Source.From, clone.EntityType) ?? updateJoin.Source.From;
            else if (clone is DeleteJoinCommand deleteJoin)
                deleteJoin.Source.From = RewriteEntityTable(deleteJoin.Source.From, clone.EntityType) ?? deleteJoin.Source.From;
            return clone;
        }
    }

    internal (IBatchExecutor Executor, BatchPlan Plan, IBatchResultMaterializer[] Materializers) BindVariantBatch(
        BatchPlan plan, Func<IBatchExecutor, BatchPlan, int, IBatchResultMaterializer> factory)
    {
        IBatchExecutor executor = this;
        var materializers = new IBatchResultMaterializer[plan.Results.Count];
        for (var i = 0; i < materializers.Length; i++)
            materializers[i] = factory(executor, plan, i);
        return (executor, plan, materializers);
    }

    private bool IsOrderedReturningUpdateRead(QueryCommand read, MappingVariant variant)
    {
        if (!Dialect.SupportsUpdateJoinReturning || read.Ctes is not { Count: 1 } ctes ||
            !IsSimpleOrderedReadShape(read, variant) || read.HasTemporarySource() ||
            read.From is not { ColumnShape: { } shape } from)
            return false;

        var declaration = ctes[0];
        // A deferred bulk-insert CTE has not materialized its source yet: asking for its Command here
        // would enumerate the application's source before the execution's authorization demand.
        if (declaration.Mutation is not { IsDeferred: false } mutation)
            return false;

        return mutation.Command is UpdateJoinCommand
            {
                ReturningProjection: not null, ReturningColumns.Count: > 0
            } update &&
            ReferenceEquals(shape, declaration.Query) && from.Table == declaration.Name &&
            ReferenceEquals(update.Source.DataSession, this) && update.Source.MappingVariant == variant &&
            update.Source.Ctes is not { Count: > 0 } && !update.Source.HasTemporarySource();
    }

    // The scoped-batch entry lowers deferred temporary sources through the same variant plan: each
    // variant's copy inserts its own drop/create pair immediately before the read that consumes it.
    private IReadOnlyList<Type> InsertOrderedDeferredSourceSteps(List<BatchStepSpec> steps, int index,
        QueryCommand? read, MappingVariant variant)
    {
        if (read is null || !IsSimpleOrderedReadShape(read, variant) ||
            FindOrderedDeferredSource(read, variant) is not { } deferred ||
            !ReferenceEquals(deferred.Source.DataSession, this) || deferred.Source.MappingVariant != variant)
            throw new NotSupportedException("Use typed table steps instead of deferred temporary sources or modifying CTEs.");

        if (!deferred.Source.IsPrepared)
            deferred.Source.PrepareCommand(false, CancellationToken.None);
        if (deferred.Source.HasTemporarySource() || deferred.Source.HasDataModifyingCte)
            throw new NotSupportedException("Use typed table steps instead of deferred temporary sources or modifying CTEs.");

        var sources = new List<ITemporarySource>();
        read.CollectTemporarySources(sources);
        if (sources.Count != 1 || !ReferenceEquals(sources[0], deferred))
            throw new NotSupportedException("Use typed table steps instead of deferred temporary sources or modifying CTEs.");

        if (deferred is ITempTableSource table)
        {
            if (OrderedDeferredTableSchema is not { } schema || table.Options.DropExisting)
                throw new NotSupportedException("Use typed table steps instead of deferred temporary sources or modifying CTEs.");

            var create = new CreateTableAsCommand(table.Source.ResultType ?? typeof(object), table.Name,
                temporary: true, table.Source, table.Options);
            // Qualify the DROP so it cannot resolve a persistent table with the same name.
            var drop = SqlKeywords.Of(read.ResolvedKeywordCase, "drop table if exists ")
                + Dialect.QuoteIdentifier(schema) + "." + Dialect.QuoteIdentifier(table.Name);
            steps.Insert(index, BatchStepSpec.ForDeferredTableDrop(create, drop));
            steps.Insert(index + 1, BatchStepSpec.ForCreateTableAs(create));
        }
        else
        {
            var view = new CreateTempViewCommand(deferred.Source.ResultType ?? typeof(object), deferred.Name, deferred.Source)
            {
                HasExplicitLifetime = true
            };
            steps.Insert(index, BatchStepSpec.ForMutation(view));
            steps.Insert(index + 2, BatchStepSpec.ForRaw(BuildDropTempViewSql(view)));
        }

        return CommandRouteSources.Collect(read);
    }

    private ITemporarySource? FindOrderedDeferredSource(QueryCommand read, MappingVariant variant)
    {
        if (read.From?.TemporarySource is { } direct)
            return direct;

        // A single derived SELECT can project the same deferred object without
        // introducing another resource or another route.
        return read.From?.SubQuery is { } nested &&
            ReferenceEquals(nested.DataSession, this) &&
            IsSimpleOrderedReadShape(nested, variant) && nested.Ctes is not { Count: > 0 }
                ? nested.From?.TemporarySource
                : null;
    }

    private static bool IsSimpleOrderedReadShape(QueryCommand read, MappingVariant variant)
        => (read.MappingVariant == MappingVariant.Default || read.MappingVariant == variant) &&
            read.Joins is not { Length: > 0 } && read.UnionQuery is null &&
            read.ReferencedQueries is not { Count: > 0 };

    private BatchPlan RenderVariantBatch(IReadOnlyList<BatchStepSpec> steps, IConnectionManager manager,
        bool deferredSourcesExpanded = false, bool prepare = false, IReadOnlyDictionary<MappingVariant, int>? runtimeVariants = null)
        => RenderBatch(steps, null, manager, prepare: prepare, orderedEffects: SupportsOrderedVariantBatch,
            forceJoinedCommand: VariantBatchUsesJoinedCommand, deferredSourcesExpanded: deferredSourcesExpanded,
            runtimeVariants: runtimeVariants);

    private BatchPlan RenderBatch(IReadOnlyList<BatchStepSpec> steps, List<ITemporarySource>? sources,
        IConnectionManager? resolvedManager = null, bool explicitBatch = false, bool prepare = false,
        bool orderedEffects = false, bool forceJoinedCommand = false, bool deferredSourcesExpanded = false,
        EntityAccessRequirements.Grant? accessGrant = null, bool skipDeferredAccess = false,
        bool keepExecutionGrant = false, bool deferBulkBodyMaterialization = false,
        IReadOnlyDictionary<CteMutation, object>? bulkCteSnapshots = null,
        IReadOnlyDictionary<MappingVariant, int>? runtimeVariants = null)
    {
        if (!Dialect.SupportsBatch)
            throw new NotSupportedException(
                $"{GetType().Name} cannot execute a batch: the provider has no single-round-trip batch form. "
                + "Run the statements separately, or use a provider whose dialect sets ISqlDialect.SupportsBatch.");

        if (steps.Count == 0)
            throw new InvalidOperationException("A batch must contain at least one statement.");

        if (EntityVariantResolver is IShardRouter router)
        {
            foreach (var step in steps)
            {
                if (step.ValidateTypedMutationScope && step.Mutation is { } mutation &&
                    mutation.MappingVariant == MappingVariant.Default && router.IsSharded(mutation.EntityType))
                    throw new InvalidOperationException(
                        $"Entity '{mutation.EntityType}' is sharded. Resolve the bucket on the mutation builder or scope the batch with AcrossBuckets(...).");
            }
        }

        CheckBatchRawSql(steps, CancellationToken.None);

        // A deferred bulk-insert CTE materializes its source while the batch SQL is rendered. Demand
        // the complete decision first and carry the execution-local grant into the plan, so the source
        // is never read before authorization and the later execution does not ask a second time. A
        // caller that already demanded the same execution (a read plan prepared just before this batch)
        // passes its grant so the pairs are asked exactly once per execution.
        var deferredBulkGrant = accessGrant;
        if (!skipDeferredAccess && deferredBulkGrant is null
            && steps.Any(static step => StepHasDeferredBulkCte(step)))
            deferredBulkGrant = EntityAccessRequirements.DemandAndGrant(this, _interceptors.EntityAccessPolicies,
                EntityAccessRequirements.ForBatch(steps));

        var firstResult = -1;
        var resultCount = 0;
        for (var i = 0; i < steps.Count; i++)
        {
            if (steps[i].Query is null)
            {
                // Verbatim Raw steps (and provider managed SQL) may appear anywhere in the step
                // sequence, including between or after result-bearing queries; every other
                // side-effecting step must still precede the first result outside ordered effects.
                if (firstResult >= 0 && !orderedEffects && steps[i].RawSql is null && steps[i].ManagedSql is null)
                    throw new InvalidOperationException(
                        "A batch's result-bearing queries must be the trailing statements; a side-effecting statement cannot follow a result-bearing query.");
            }
            else
            {
                if (firstResult < 0)
                    firstResult = i;
                resultCount++;
            }
        }

        if (firstResult < 0)
            throw new InvalidOperationException("A batch must contain at least one result-bearing query.");

        if (sources is null && !deferredSourcesExpanded)
        {
            for (var i = firstResult; i < steps.Count; i++)
            {
                var query = steps[i].Query;
                if (query?.HasTemporarySource() == true)
                    query.CollectTemporarySources(sources ??= new List<ITemporarySource>());
            }
        }

        if (sources is { Count: > 0 })
            steps = PrependTemporarySourceSteps(steps, firstResult, sources);

        var kind = BatchKind(steps);
        var hasRawParameters = steps.Any(static step => step.RawParameters is { Count: > 0 });
        var route = resolvedManager is null ? ResolveBatchRoute(steps, kind) : BatchRoute.OnContext(kind);

        var provider = new DefaultParameterProvider();
        var accumulator = new List<Parameter>();
        var statements = new List<BatchStatement>(steps.Count);
        var results = new List<BatchResultSpec>(resultCount);
        List<BatchStatement>? cleanup = null;
        var cacheExecutable = explicitBatch && QueryCacheEnabled;
        var cacheIndependentSteps = cacheExecutable && CanCacheIndependentBatchSteps(steps);
        var batchProducers = cacheExecutable && !cacheIndependentSteps ? DescribeBatchTempProducers(steps) : null;
        var tableVariablesOnly = batchProducers?.Values.All(static producer => producer.TableVariable) == true;
        BatchReadScope? readScope = null;
        HashSet<string>? comparableTempNames = null;
        var scopeStart = -1;
        var hasDeferredTableDrop = false;
        HashSet<string>? tableVariableDeclarations = null;

        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (cacheExecutable && !CanCacheBatchExecutable(step))
                cacheExecutable = false;
            var start = accumulator.Count;
            IReadOnlyList<ProcedureParameter>? statementRawParameters = null;
            string sql;

            if (step.DeferredTableDrop is { } deferredTableDrop)
            {
                hasDeferredTableDrop = true;
                sql = deferredTableDrop.Sql;
            }
            else if (step.ManagedSql is { } managed)
            {
                sql = managed.Sql;
                accumulator.AddRange(managed.Parameters);
            }
            else if (step.RawSql is { } rawSql)
            {
                // Verbatim: the caller's text (and its placeholder names) is emitted unchanged. The
                // descriptors ride along on the statement and bind through the provider's
                // procedure-parameter hook at execution (the ExecuteRaw path), while their converted
                // Parameter entries keep parameter counting and the final-value guards fed.
                sql = rawSql;
                if (step.RawParameters is { } rawParameters)
                {
                    statementRawParameters = rawParameters;
                    for (var p = 0; p < rawParameters.Count; p++)
                    {
                        var descriptor = rawParameters[p];
                        if (descriptor.Direction != ParameterDirection.Input)
                            throw new ArgumentException(
                                $"Raw parameter '{descriptor.Name}' has direction {descriptor.Direction}; parameterized batch Raw steps accept Input parameters only.",
                                nameof(steps));
                        accumulator.Add(new Parameter(descriptor.Name, descriptor.Value)
                        {
                            DbType = descriptor.DbType,
                            Size = descriptor.Size,
                            IsBatchProcedureInput = true,
                            IsBatchRawParameter = true,
                        });
                    }
                }
            }
            else if (step.TableVariableStatement is { } tableVariable)
            {
                if (step.TableVariableDeclaration is { } declaration)
                    (tableVariableDeclarations ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Add(declaration);
                sql = tableVariable.Sql;
                accumulator.AddRange(tableVariable.Parameters);
                if (step.TableVariableQuery is { } source)
                {
                    if (step.TableVariablePredicate)
                    {
                        var (where, _) = _planner.RenderPredicate(source, provider, accumulator, BatchParameterPrefix(i));
                        if (string.IsNullOrWhiteSpace(where))
                            throw new InvalidOperationException("A batch table variable update/delete requires a rendered predicate.");
                        sql += SqlKeywords.Of(KeywordCase, " where ") + where;
                    }
                    else
                    {
                        var (with, select, _, maxRecursion) = _planner.RenderSource(source, provider, accumulator,
                            parameterNamePrefix: BatchParameterPrefix(i), allowRuntimeParameters: prepare,
                            deferBulkBodyMaterialization: deferBulkBodyMaterialization, bulkCteSnapshots: bulkCteSnapshots);
                        sql = AppendMaxRecursionStmt(with + sql + " " + select, maxRecursion);
                    }
                }
            }
            else if (step.CreateTableAs is { } createTableAs)
            {
                using var render = QueryActivities.Source.StartActivity(QueryActivities.SqlRender);
                var quoteIdentifiers = createTableAs.Source.QuoteIdentifiers ?? QuoteIdentifiers;
                var keywordCase = createTableAs.Source.KeywordCase ?? KeywordCase;
                if (createTableAs.Options.DropExisting)
                    statements.Add(new BatchStatement(
                        SqlMutationBuilder.MakeDropTableIfExists(Dialect, quoteIdentifiers, createTableAs.TargetName, keywordCase),
                        Array.Empty<Parameter>()));

                var selectInto = SqlMutationBuilder.ResolveCreateTableAsInto(Dialect, quoteIdentifiers, createTableAs, keywordCase);
                var (withSql, sourceSql, _, maxRecursionStmt) = _planner.RenderSource(createTableAs.Source, provider, accumulator, selectInto, BatchParameterPrefix(i),
                    deferBulkBodyMaterialization: deferBulkBodyMaterialization, bulkCteSnapshots: bulkCteSnapshots);
                var (ctasSql, _) = SqlMutationBuilder.MakeCreateTableAsSelect(Dialect, quoteIdentifiers, withSql, sourceSql, accumulator, createTableAs, keywordCase);
                // Statement-local: the option must stay inside this step's string, before the batch joins steps.
                sql = AppendMaxRecursionStmt(ctasSql, maxRecursionStmt);
            }
            else if (step.Capture is { } capture)
            {
                using var render = QueryActivities.Source.StartActivity(QueryActivities.SqlRender);
                var captureInto = new OutputIntoClause(
                    capture.VariableName,
                    capture.ColumnDefinitions,
                    capture.Mutation.ReturningColumns ?? Array.Empty<IPropertyMetadata>());
                (sql, var captureParameters) = BuildBatchMutationSql(capture.Mutation, provider, BatchParameterPrefix(i), captureInto);
                accumulator.AddRange(captureParameters);
                // One statement string: the declaration and the DML (with its OUTPUT ... INTO) run
                // together, and the follow-up query of the batch reads the variable. No automatic
                // read-back is appended here — the composed query replaces it.
                sql = SqlKeywords.Of(KeywordCase, "declare ") + capture.VariableName
                    + SqlKeywords.Of(KeywordCase, " table (") + capture.ColumnDefinitions + "); " + sql;
            }
            else if (step.Mutation is CreateTempViewCommand view)
            {
                using var render = QueryActivities.Source.StartActivity(QueryActivities.SqlRender);
                // Deferred views expose projection aliases to TableAlias. Managed views are read
                // through the mapped row type, which needs the provider column names instead.
                (sql, _) = BuildCreateTempViewSql(view, forceProjectionAliases: !view.HasExplicitLifetime);
                if (!view.HasExplicitLifetime)
                {
                    var drop = new BatchStatement(BuildDropTempViewSql(view), Array.Empty<Parameter>());
                    statements.Add(drop);
                    (cleanup ??= new List<BatchStatement>()).Add(drop);
                }
            }
            else if (step.Mutation is { } mutation)
            {
                if (cacheIndependentSteps && mutation is InsertCommand insert
                    && BatchInsertTemplate.TryRender(insert, Dialect, NamingConvention, QuoteIdentifiers, KeywordCase, provider, out var insertHit) is { } inserted)
                {
                    sql = inserted.Sql;
                    accumulator.AddRange(inserted.Parameters);
                    if (insertHit)
                    {
                        Interlocked.Increment(ref _batchInsertTemplateHits);
                    }
                }
                else if (cacheIndependentSteps && mutation is DeleteCommand delete
                    && _planner.TryRenderBatchDelete(delete, provider, BatchParameterPrefix(i), NamingConvention, QuoteIdentifiers, KeywordCase,
                        out var deleteHit) is { } deleted)
                {
                    sql = deleted.Sql;
                    accumulator.AddRange(deleted.Parameters);
                    if (deleteHit)
                    {
                        Interlocked.Increment(ref _batchDeleteTemplateHits);
                    }
                }
                else if (cacheIndependentSteps && mutation is UpdateCommand update
                    && _planner.TryRenderBatchUpdate(update, provider, BatchParameterPrefix(i), NamingConvention, QuoteIdentifiers, KeywordCase,
                        out var updateHit) is { } updated)
                {
                    sql = updated.Sql;
                    accumulator.AddRange(updated.Parameters);
                    if (updateHit)
                    {
                        Interlocked.Increment(ref _batchUpdateTemplateHits);
                    }
                }
                else
                {
                    using var render = QueryActivities.Source.StartActivity(QueryActivities.SqlRender);
                    (sql, var mutationParameters) = BuildBatchMutationSql(mutation, provider, BatchParameterPrefix(i));
                    accumulator.AddRange(mutationParameters);
                }
            }
            else
            {
                var query = step.Query!;
                if (batchProducers is not null && scopeStart < 0)
                {
                    scopeStart = i;
                    readScope = DescribeBatchReadScope(steps, scopeStart, batchProducers, route, statements, cleanup);
                    if (readScope is not null && !tableVariablesOnly
                        && Dialect is SqlDialectBase { BatchTemporaryNameComparer: { } comparer })
                    {
                        comparableTempNames = DescribeComparableBatchTempNames(batchProducers, comparer);
                    }
                }

                BatchTemplateCache.EntryKey? readKey = readScope?.Entry(i - scopeStart);
                if (cacheIndependentSteps && _planner.DescribeBatchRead(query, null) is { } independent)
                    readKey = new BatchTemplateCache.EntryKey(independent, null, 0);
                // Keep the mapped read's shape in the ordered scope for dependent siblings, but
                // give the read itself a standalone entry when no producer can shadow its table.
                else if (readKey is { } scoped && scoped.Step.IsIndependentOfBatchProducers(tableVariablesOnly, Dialect, comparableTempNames))
                    readKey = new BatchTemplateCache.EntryKey(scoped.Step, null, 0);

                if (!prepare && readKey is { } key && _planner.TryRenderBatchRead(
                    query, provider, BatchParameterPrefix(i), key, out var hit) is { } statement)
                {
                    if (hit)
                    {
                        if (key.Scope is null)
                            Interlocked.Increment(ref _batchReadTemplateHits);
                        else
                            Interlocked.Increment(ref _batchScopedReadTemplateHits);
                    }
                    accumulator.AddRange(statement.Parameters);
                    statements.Add(statement);
                    results.Add(new BatchResultSpec(query, statement.Sql));
                    continue;
                }

                var memberPrefix = BatchParameterPrefix(i);
                string? generatedPrefix = null;
                IParameterProvider statementProvider = provider;
                if (resolvedManager is not null)
                {
                    var variantPrefix = query.MappingVariant.ParameterPrefix;
                    memberPrefix += variantPrefix;
                    // Keep generated names separate from captured members, including a member named p0.
                    generatedPrefix = "v" + variantPrefix;
                    statementProvider = runtimeVariants is null
                        ? new PrefixedParameterProvider(provider, generatedPrefix)
                        : new PrefixedParameterProvider(provider, generatedPrefix)
                        {
                            RuntimeVariantCount = runtimeVariants.Count,
                            RuntimeVariantIndex = runtimeVariants[query.MappingVariant],
                        };
                }

                var (withSql, sourceSql, _, maxRecursionStmt) = _planner.RenderSource(query, statementProvider, accumulator,
                    parameterNamePrefix: memberPrefix, allowRuntimeParameters: prepare,
                    deferBulkBodyMaterialization: deferBulkBodyMaterialization, bulkCteSnapshots: bulkCteSnapshots);
                if (generatedPrefix is not null)
                {
                    for (var p = start; p < accumulator.Count; p++)
                    {
                        var name = accumulator[p].Name;
                        if (!name.StartsWith(memberPrefix, StringComparison.Ordinal) &&
                            !name.StartsWith(generatedPrefix, StringComparison.Ordinal) &&
                            !NormParam.IsName(name))
                            throw new NotSupportedException("A shard read batch cannot rename caller-supplied SQL parameters.");
                    }
                }

                sql = AppendMaxRecursionStmt(withSql is null ? sourceSql : withSql + sourceSql, maxRecursionStmt);
                results.Add(new BatchResultSpec(query, sql));
            }

            var count = accumulator.Count - start;
            statements.Add(new BatchStatement(sql, SliceStatementParameters(accumulator, start, count), statementRawParameters));
        }

        if (tableVariableDeclarations is not null)
            foreach (var parameter in accumulator)
            {
                var name = Dialect.MakeParam(parameter.Name);
                if (tableVariableDeclarations.Contains(name))
                    throw new InvalidOperationException($"The batch table variable '{name}' conflicts with a bound batch parameter.");
            }

        // One physical batch, one effective name per binding — but only a parameterized Raw binding
        // makes a reuse a caller-visible conflict. Typed-only repeats (a prepared batch's shared
        // runtime placeholders) keep their existing meaning.
        if (hasRawParameters)
            ValidateRawParameterNameCollisions(statements);

        // Drop dependants first, after all reads and before releasing the session to a pooler.
        if (cleanup is not null)
        {
            for (var i = cleanup.Count - 1; i >= 0; i--)
                statements.Add(cleanup[i]);
        }

        var lastResultIndex = -1;
        for (var i = 0; i < steps.Count; i++)
        {
            if (steps[i].Query is not null)
                lastResultIndex = i;
        }

        var drainTrailingEffects = orderedEffects ||
            (lastResultIndex >= 0 && steps.Skip(lastResultIndex + 1).Any(static step => step.Query is null));

        // A generated deferred-table DROP used to opt out as raw SQL. Enable L2 for this path
        // only when both the drop/create pair and the complete set of reads were proven.
        return new BatchPlan(statements, results, route, forceJoinedCommand || Dialect.BatchUsesJoinedCommand, MultilineBatchSql,
            cacheExecutable: cacheExecutable && (!hasDeferredTableDrop || readScope is not null),
            resolvedManager: resolvedManager, drainTrailingEffects: drainTrailingEffects)
        {
            AccessRequirements = EntityAccessRequirements.ForBatch(steps),
            // A prepared-for-reuse plan never carries a decision: its executions are separate
            // invocations and must demand their own grant. The no-handler shape has no decision to
            // carry, so this is false only for the baseline prepared-batch path.
            ExecutionGrant = prepare && !keepExecutionGrant ? null : deferredBulkGrant
        };
    }

    // The public batch can share session state across its steps. Only the independent SELECTs
    // of shard fan-out can bypass its common-variant rule, after checking the actual connections.
    internal bool CanBatchShardReads => Dialect.SupportsBatch && _interceptors.QueryInterceptors.Length == 0;

    internal BatchPlan? TryRenderShardReadBatch(IReadOnlyList<BatchStepSpec> steps, CancellationToken cancellationToken)
        => TryRenderShardReadBatchCore(steps, cancellationToken, prepare: false);

    // The prepared variant keeps runtime placeholders (SqlFunctions.Parameter) in the rendered
    // statements so the caller can bind one positional value set per execution; the ordinary
    // entry point rejects them above, exactly as before.
    internal BatchPlan? TryRenderPreparedShardReadBatch(IReadOnlyList<BatchStepSpec> steps, CancellationToken cancellationToken)
        => TryRenderShardReadBatchCore(steps, cancellationToken, prepare: true);

    private BatchPlan? TryRenderShardReadBatchCore(IReadOnlyList<BatchStepSpec> steps, CancellationToken cancellationToken, bool prepare)
    {
        CheckBatchRawSql(steps, cancellationToken);
        IConnectionManager? manager = null;
        foreach (var step in steps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (step.Query is not { CommandTimeout: null, Tag: null } query)
                return null;

            // Preparation discovers referenced subqueries. Resolve the full source graph, as the
            // standalone execution path does, before deciding which connection can run the batch.
            if (!query.IsPrepared)
                query.PrepareCommand(false, cancellationToken);

            if (query.HasTemporarySource() || query.HasDataModifyingCte)
                return null;

            var current = ManagerFor(query.MappingVariant, CommandRouteSources.Collect(query), CommandKind.Read);
            if (manager is not null && !ReferenceEquals(manager, current))
                return null;

            manager = current;
        }

        if (manager is null)
            return null;

        BatchPlan plan;
        try
        {
            plan = RenderVariantBatch(steps, manager, prepare: prepare);
        }
        catch (NotSupportedException)
        {
            // The batch renderer has stricter rules than the standalone query renderer.
            // Nothing has run yet, so let the usual path handle the unsupported shape.
            return null;
        }

        if (Dialect is SqlDialectBase { HasPerStatementParameterLimit: false } dialect)
        {
            var connection = manager.GetConnection();
            if ((plan.UseJoinedCommand || !connection.CanCreateBatch) &&
                plan.Statements.Sum(static statement => (long)statement.Parameters.Count) > dialect.GetParameterLimit(connection))
                return null;
        }

        return plan;
    }

    private void CheckBatchRawSql(IReadOnlyList<BatchStepSpec> steps, CancellationToken cancellationToken)
    {
        if (!DisallowRawSql)
            return;

        foreach (var step in steps)
            if (step.RawSql is not null)
                CheckRawSqlAllowed();

        foreach (var step in steps)
        {
            CheckSource(step.Query);
            CheckSource(step.TableVariableQuery);
            CheckSource(step.CreateTableAs?.Source);
            CheckSource((step.Capture?.Mutation ?? step.Mutation) switch
            {
                CreateTempViewCommand view => view.Source,
                InsertCommand insert => insert.Source,
                MergeCommand merge => merge.Source,
                UpdateJoinCommand update => update.Source,
                DeleteJoinCommand delete => delete.Source,
                _ => null,
            });
        }

        void CheckSource(QueryCommand? source)
        {
            if (source is null)
                return;
            if (!source.IsPrepared)
                source.PrepareCommand(false, cancellationToken);
            if (source.ContainsRawSql(includeUnmappedSqlSources: true))
                CheckRawSqlAllowed();
        }
    }

    private int _batchReadTemplateHits;
    private int _batchScopedReadTemplateHits;
    private int _batchInsertTemplateHits;
    private int _batchDeleteTemplateHits;
    private int _batchUpdateTemplateHits;

    internal int BatchReadTemplateHits => Volatile.Read(ref _batchReadTemplateHits);

    internal int BatchScopedReadTemplateHits => Volatile.Read(ref _batchScopedReadTemplateHits);

    internal int BatchInsertTemplateHits => Volatile.Read(ref _batchInsertTemplateHits);

    internal int BatchDeleteTemplateHits => Volatile.Read(ref _batchDeleteTemplateHits);

    internal int BatchUpdateTemplateHits => Volatile.Read(ref _batchUpdateTemplateHits);

    private Dictionary<string, (QueryCommand? Definition, bool TableVariable)>? DescribeBatchTempProducers(IReadOnlyList<BatchStepSpec> steps)
    {
        Dictionary<string, (QueryCommand? Definition, bool TableVariable)>? producers = null;
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (!CanCacheBatchExecutable(step))
                return null;
            if (step.Query is not null)
                continue;
            // Admit typed definitions over proven plain sources. A deferred view must match the
            // definition that was expanded into this batch, not just its generated name.
            if (step.DeferredTableDrop is { } drop)
            {
                if (++i >= steps.Count || !ReferenceEquals(steps[i].CreateTableAs, drop.Create)
                    || drop.Create is not { Temporary: true, Options.IfNotExists: false }
                    || _planner.DescribeBatchRead(drop.Create.Source, null) is null)
                {
                    return null;
                }

                producers ??= new(StringComparer.Ordinal);
                if (!producers.TryAdd(drop.Create.TargetName, (drop.Create.Source, false)))
                    return null;
                continue;
            }

            if (step.Capture is { } capture)
            {
                if (Dialect is not { SupportsOutputInto: true, BatchUsesJoinedCommand: true }
                    || !IsPlainBatchCapture(capture))
                {
                    return null;
                }

                producers ??= new(StringComparer.Ordinal);
                if (!producers.TryAdd(capture.VariableName, (null, true)))
                    return null;
                continue;
            }

            var (name, definition, deferred) = step switch
            {
                { CreateTableAs: { Temporary: true, Options.IfNotExists: false } table } => (table.TargetName, table.Source, false),
                { Mutation: CreateTempViewCommand view } => (view.Name, view.Source, true),
                _ => (null, null, false),
            };
            // An outer view can read an already-proven deferred view. The dictionary contains
            // only earlier steps, and the planner checks both the dependency's name and definition.
            // Do not infer a dependency from a name-only source in a producer.
            if (name is null || definition is null
                || _planner.DescribeBatchRead(definition, deferred && definition.From?.TemporarySource is not null ? producers : null) is null)
                return null;
            producers ??= new(StringComparer.Ordinal);
            if (!producers.TryAdd(name, (deferred ? definition : null, false)))
                return null;
        }
        return producers;
    }

    private bool IsPlainBatchCapture(BatchCaptureStep capture)
    {
        if (capture.Mutation.ReturningColumns is not { Count: > 0 } returning)
        {
            return false;
        }

        foreach (var column in returning)
        {
            var type = column.PropertyInfo.PropertyType;
            if (column.Converter is not null || (type != typeof(decimal) && !BatchReadExpression.IsScalar(type)))
            {
                return false;
            }
        }

        if (capture.Mutation is not InsertCommand insert)
        {
            return _planner.IsPlainBatchUpdateOrDelete(capture.Mutation, NamingConvention, QuoteIdentifiers, KeywordCase);
        }

        if (insert is not
            {
                RowCount: > 0, Columns.Count: > 0, Source: null, IdentityColumn: null,
                OutputInto: null, DynamicColumns: null, IgnoreConflicts: false, KeepIdentity: false, IsBulkReturning: false,
            } || insert.MappingVariant != MappingVariant.Default
            || insert.RowCount > BatchInsertTemplate.MaxCachedBindings / insert.Columns.Count)
        {
            return false;
        }

        foreach (var column in insert.Columns)
        {
            if (column.Property.Converter is not null || column.Values.Count != insert.RowCount)
            {
                return false;
            }

            foreach (var value in column.Values)
            {
                if (value is not { IsDefault: false, IsColumn: false, Constant: int or long or short or byte or bool or decimal })
                {
                    return false;
                }
            }
        }

        return true;
    }

    private BatchReadScope? DescribeBatchReadScope(IReadOnlyList<BatchStepSpec> steps, int first,
        Dictionary<string, (QueryCommand? Definition, bool TableVariable)> batchProducers, BatchRoute route,
        List<BatchStatement> statements, List<BatchStatement>? cleanup)
    {
        var reads = new BatchTemplateCache.Key[steps.Count - first];
        for (var i = 0; i < reads.Length; i++)
        {
            if (_planner.DescribeBatchRead(steps[first + i].Query!, batchProducers) is not { } key)
                return null;
            reads[i] = key;
        }
        return new BatchReadScope(route, Dialect.BatchUsesJoinedCommand, statements, reads, cleanup);
    }

    private static HashSet<string>? DescribeComparableBatchTempNames(
        Dictionary<string, (QueryCommand? Definition, bool TableVariable)> producers, StringComparer comparer)
    {
        var names = new HashSet<string>(producers.Count, comparer);
        foreach (var (name, producer) in producers)
        {
            if (producer.TableVariable)
                continue;
            if (!BatchReadExpression.IsPlainIdentifier(name))
                return null;
            names.Add(name);
        }

        return names;
    }

    private static bool CanCacheIndependentBatchSteps(IReadOnlyList<BatchStepSpec> steps)
    {
        foreach (var step in steps)
        {
            // Reject the whole standalone probe when a preceding step can create names or
            // session state. Same-batch templates use a different key, not this store.
            if (!CanCacheBatchExecutable(step) || step.CreateTableAs is not null || step.Capture is not null
                || step.DeferredTableDrop is not null
                || step.Mutation is not (null or InsertCommand or UpdateCommand or DeleteCommand)
                || step.Mutation?.OutputInto is not null || step.Query?.HasDataModifyingCte == true)
            {
                return false;
            }
        }
        return true;
    }

    private static bool CanCacheBatchExecutable(BatchStepSpec step)
    {
        // Verbatim SQL can change session settings or command semantics outside this renderer.
        if (step.RawSql is not null || step.RawParameters is { Count: > 0 } || step.TableVariableStatement is not null || step.Capture is { HasPlainColumnDefinitions: false }
            || step.Query is { Cache: false } || step.CreateTableAs?.Source is { Cache: false })
            return false;

        return (step.Capture?.Mutation ?? step.Mutation) switch
        {
            null => true,
            InsertCommand insert => insert.Source is not { Cache: false },
            UpdateCommand update => update.Source.Cache,
            DeleteCommand delete => delete.Condition is not { Cache: false },
            CreateTempViewCommand view => view.Source.Cache,
            _ => false, // Keep unclassified mutation sources on the fresh-executable path.
        };
    }

    /// <summary>
    /// Whether a batch must be served by a writer: any statement other than a result-bearing query may
    /// change data, a schema or a session (a DML step, a materialisation, a capture or a raw step).
    /// </summary>
    /// <param name="steps">The batch steps in execution order.</param>
    /// <returns><see cref="CommandKind.Write"/> when the batch has a side-effecting step.</returns>
    private static CommandKind BatchKind(IReadOnlyList<BatchStepSpec> steps)
    {
        for (var i = 0; i < steps.Count; i++)
        {
            if (steps[i].Query is null)
                return CommandKind.Write;
        }

        return CommandKind.Read;
    }

    /// <summary>
    /// Resolves the one host a batch runs on. A batch is a single session and a single round trip, so its
    /// statements cannot span topologies or mapping variants any more than the sources of one statement can:
    /// the first routed step decides, and a step that disagrees is rejected instead of silently running on
    /// a host its names were not rendered for.
    /// </summary>
    /// <param name="steps">The batch steps in execution order.</param>
    /// <param name="kind">Whether the batch must be served by a writer.</param>
    /// <returns>The route the context resolves into a connection when the batch executes.</returns>
    /// <exception cref="NotSupportedException">The steps resolve to different topologies or scopes.</exception>
    private BatchRoute ResolveBatchRoute(IReadOnlyList<BatchStepSpec> steps, CommandKind kind)
    {
        var route = BatchRoute.OnContext(kind);

        for (var i = 0; i < steps.Count; i++)
        {
            if (BatchStepRoute(steps[i]) is not var (scope, sources))
                continue;

            var plan = RouteFor(sources, scope);
            if (!plan.HasTopology)
                continue;

            if (!route.Plan.HasTopology)
            {
                route = new BatchRoute(plan, scope, sources, kind);
                continue;
            }

            if (route.Plan != plan)
            {
                throw new NotSupportedException(
                    $"A batch runs on one host, but its statements span topologies '{route.Plan.TopologyName}' and " +
                    $"'{plan.TopologyName}'. A batch is one SQL session (one round trip), so every statement of it " +
                    "must belong to a single topology; split it into one batch per topology.");
            }

            if (route.Scope != scope)
            {
                throw new NotSupportedException(
                    $"A batch runs on one host, but its statements span the mapping variants " +
                    $"'{ScopeName(route.Scope)}' and '{ScopeName(scope)}'. A batch is one SQL session, so every " +
                    "statement of it must run under one scope; scope the statements the same way (a lazy " +
                    "temporary table also takes the scope of its source query, not only of the read).");
            }
        }

        return route;
    }

    /// <summary>
    /// The scope and entity types one batch step executes with, or <see langword="null"/> for a raw step
    /// (which carries no entity and rides along on the host the other steps choose).
    /// </summary>
    /// <param name="step">The step being rendered.</param>
    /// <returns>The step's mapping variant and entities, or <see langword="null"/>.</returns>
    private static (MappingVariant Scope, IReadOnlyList<Type> Sources)? BatchStepRoute(BatchStepSpec step)
    {
        if ((step.Query ?? step.TableVariableQuery) is { } query)
            return (query.MappingVariant, CommandRouteSources.Collect(query));

        if (step.CreateTableAs is { } createTableAs)
            return (createTableAs.MappingVariant, createTableAs.RouteSources ?? CommandRouteSources.Collect(createTableAs.Source));

        if (step.Mutation is CreateTempViewCommand view)
            return (view.MappingVariant, view.RouteSources ?? CommandRouteSources.Collect(view.Source));

        if (step.Mutation is { } mutation)
            return (mutation.MappingVariant, [mutation.EntityType]);

        if (step.Capture is { } capture)
            return (capture.Mutation.MappingVariant, [capture.Mutation.EntityType]);

        return null;
    }

    private static string ScopeName(in MappingVariant variant)
        => string.IsNullOrEmpty(variant.Key) ? "default" : variant.Key;

    // Rejects one physical batch in which two separate bindings share one effective parameter name
    // and at least one of them comes from a parameterized Raw step. For prefix-normalizing
    // dialects, effective names strip one prefix character (the batch binding normalization)
    // and compare under the dialect's comparer
    // (SqlDialectBase.BatchParameterNameComparer: case-insensitive). For prefix-preserving
    // dialects (SQLite), written prefixes and case are part of the binding identity, judged
    // pairwise by BatchStepSpec.SqliteRawNamesAlias plus the typed-binding rule below. The check
    // runs over the rendered statements of this one batch only, so the same name in a different
    // physical batch is allowed, and reusing one placeholder with one binding (a single
    // parameter entry) is not a collision.
    private void ValidateRawParameterNameCollisions(IReadOnlyList<BatchStatement> statements)
    {
        if (Dialect is SqlDialectBase { BatchRawPreservesParameterPrefix: true } preservingDialect)
        {
            // MakeParam("") is the dialect's bare rendered placeholder prefix ($ on SQLite).
            ValidateSqliteRawParameterNameCollisions(statements, preservingDialect.MakeParam(string.Empty)[0]);
            return;
        }

        var comparer = Dialect is SqlDialectBase baseDialect ? baseDialect.BatchParameterNameComparer : StringComparer.OrdinalIgnoreCase;
        var seen = new Dictionary<string, bool>(comparer);
        foreach (var statement in statements)
        {
            foreach (var parameter in statement.Parameters)
            {
                var key = BatchStepSpec.NormalizeRawParameterName(parameter.Name);
                if (seen.TryGetValue(key, out var seenRaw))
                {
                    if (seenRaw || parameter.IsBatchRawParameter)
                        throw new InvalidOperationException(
                            $"The batch parameter '{key}' conflicts with another binding of the same effective name in this physical batch; " +
                            "parameter names must be unique within one physical batch when at least one binding comes from a parameterized Raw step.");
                    continue;
                }

                seen[key] = parameter.IsBatchRawParameter;
            }
        }
    }

    // SQLite aliasing (probed): prefixed descriptors bind only their own prefix form and are
    // case-sensitive; an unprefixed raw descriptor matches any one prefix form of its bare name
    // (driver-ambiguous across forms), so raw-vs-raw follows SqliteRawNamesAlias. Typed
    // generated parameters are stored unprefixed but render — and, in a batch that mixes typed
    // and parameterized raw steps, bind — under the dialect's rendered prefix ($ on SQLite), so
    // a raw binding aliases a typed one when it is unprefixed or carries exactly that rendered
    // prefix (the same full name); a raw binding with any other explicit prefix (@, :) is a
    // distinct binding and binds its own placeholder.
    private static void ValidateSqliteRawParameterNameCollisions(IReadOnlyList<BatchStatement> statements, char renderedPrefix)
    {
        char? EffectivePrefix(Parameter parameter)
            => parameter.IsBatchRawParameter
                ? BatchStepSpec.SplitRawParameterName(parameter.Name).Prefix
                : renderedPrefix;

        List<Parameter>? seen = null;
        foreach (var statement in statements)
        {
            foreach (var parameter in statement.Parameters)
            {
                seen ??= [];
                var bare = BatchStepSpec.SplitRawParameterName(parameter.Name).Bare;
                var effectivePrefix = EffectivePrefix(parameter);
                foreach (var prior in seen)
                {
                    if (!prior.IsBatchRawParameter && !parameter.IsBatchRawParameter)
                        continue;
                    if (!string.Equals(bare, BatchStepSpec.SplitRawParameterName(prior.Name).Bare, StringComparison.Ordinal))
                        continue;
                    var priorEffectivePrefix = EffectivePrefix(prior);
                    var alias = prior.IsBatchRawParameter && parameter.IsBatchRawParameter
                        ? BatchStepSpec.SqliteRawNamesAlias(prior.Name, parameter.Name)
                        : (parameter.IsBatchRawParameter ? effectivePrefix : priorEffectivePrefix) is null
                            || effectivePrefix == priorEffectivePrefix;
                    if (alias)
                        throw new InvalidOperationException(
                            $"The batch parameter '{parameter.Name}' conflicts with another binding of the same effective name in this physical batch; " +
                            "parameter names must be unique within one physical batch when at least one binding comes from a parameterized Raw step.");
                }

                seen.Add(parameter);
            }
        }
    }

    // A statement's parameters are the accumulator slice it produced. A captured member referenced more
    // than once in the same statement is visited once per reference, so its (member-named) parameter is
    // added repeatedly with the same name; keeping the first is enough for the SQL, which references the
    // one name, and providers such as SQLite/MySQL reject a duplicate parameter name.
    private static IReadOnlyList<Parameter> SliceStatementParameters(List<Parameter> accumulator, int start, int count)
    {
        if (count == 0)
            return Array.Empty<Parameter>();

        if (count == 1)
            return new[] { accumulator[start] };

        var parameters = new List<Parameter>(count);
        for (var i = start; i < start + count; i++)
        {
            var candidate = accumulator[i];
            var duplicate = false;
            for (var j = 0; j < parameters.Count; j++)
            {
                if (parameters[j].Name == candidate.Name)
                {
                    duplicate = true;
                    break;
                }
            }

            if (!duplicate)
                parameters.Add(candidate);
        }

        return parameters;
    }

    Func<IDataRecord, TResult> IBatchExecutor.BuildBatchMapper<TResult>(BatchPlan plan)
        => ((IBatchExecutor)this).BuildBatchMapper<TResult>(plan, 0);

    Func<IDataRecord, TResult> IBatchExecutor.BuildBatchMapper<TResult>(BatchPlan plan, int resultIndex)
    {
        var spec = plan.Results[resultIndex];
        if (spec.Query is not QueryCommand<TResult> query)
            throw new InvalidOperationException(
                $"The result set at index {resultIndex} projects '{spec.Query.ResultType?.Name ?? "unknown"}', not '{typeof(TResult).Name}'.");

        return RowMapperFactory.GetOrBuild<TResult>(query, spec.Sql, GetType(), Logger, MapColumnExpression);
    }

    List<TResult> IBatchExecutor.ExecuteBatch<TResult>(BatchPlan plan, Func<IDataRecord, TResult> mapper)
        => _executor.RunBatch(plan, mapper);

    Task<List<TResult>> IBatchExecutor.ExecuteBatchAsync<TResult>(BatchPlan plan, Func<IDataRecord, TResult> mapper, CancellationToken cancellationToken)
        => _executor.RunBatchAsync(plan, mapper, cancellationToken);

    IAsyncEnumerable<TResult> IBatchExecutor.StreamBatch<TResult>(BatchPlan plan, Func<IDataRecord, TResult> mapper, CancellationToken cancellationToken)
        => _executor.RunBatchStream(plan, mapper, cancellationToken);

    BatchResult IBatchExecutor.ExecuteBatchResults(BatchPlan plan, IReadOnlyList<IBatchResultMaterializer> resultMaterializers)
        => _executor.RunBatchMultiple(plan, resultMaterializers);

    Task<BatchResult> IBatchExecutor.ExecuteBatchResultsAsync(BatchPlan plan, IReadOnlyList<IBatchResultMaterializer> resultMaterializers, CancellationToken cancellationToken)
        => _executor.RunBatchMultipleAsync(plan, resultMaterializers, cancellationToken);

    private (string Sql, List<Parameter> Parameters) BuildDeleteSql(DeleteCommand command)
        => BuildDeleteSql(command, new DefaultParameterProvider(), string.Empty);

    private (string Sql, List<Parameter> Parameters) BuildDeleteSql(DeleteCommand command, IParameterProvider provider, string parameterNamePrefix, MutationRenderKind renderKind = MutationRenderKind.AdHoc, OutputIntoClause? captureInto = null)
    {
        if (!Dialect.SupportsDelete)
            throw new NotSupportedException(
                $"{GetType().Name} does not support DELETE: the provider has no synchronous single-statement DELETE form (use its ALTER TABLE ... DELETE mutation directly).");

        // One lowering for the WHERE fragment and the key values, so the statement-level projection sees
        // every lowered occurrence of the statement (D4g).
        var lowering = MutationParameterLowering.For(Dialect, renderKind);

        if (command.Condition is null)
            return SqlMutationBuilder.MakeDelete(Dialect, QuoteIdentifiers, NamingConvention, command, null, [], KeywordCase, provider, renderKind, lowering, captureInto, EntityMetadataProvider);

        var parameters = new List<Parameter>();
        if (command.BoundedKeys is not null)
        {
            if (Dialect is not SqlDialectBase { SupportsBoundedDelete: true })
                throw new NotSupportedException($"{GetType().Name} does not support bounded DELETE.");

            if (renderKind != MutationRenderKind.AdHoc || captureInto is not null)
                throw new NotSupportedException("Bounded DELETE is supported only as a standalone mutation.");

            string RenderKeys(string projection)
            {
                var source = _planner.RenderSource(command.Condition, provider, parameters,
                    parameterNamePrefix: parameterNamePrefix, keyProjection: projection);
                if (source.WithSql is not null || source.MaxRecursionStmt is not null)
                    throw new NotSupportedException("Bounded DELETE cannot use a common table expression.");
                return source.Sql;
            }

            return SqlMutationBuilder.MakeDelete(Dialect, QuoteIdentifiers, NamingConvention, command, null,
                parameters, KeywordCase, provider, renderKind, lowering, captureInto, EntityMetadataProvider, RenderKeys);
        }

        var (whereSql, _) = _planner.RenderPredicate(command.Condition, provider, parameters, parameterNamePrefix, lowering);
        return SqlMutationBuilder.MakeDelete(Dialect, QuoteIdentifiers, NamingConvention, command, whereSql, parameters, KeywordCase, provider, renderKind, lowering, captureInto, EntityMetadataProvider);
    }

    // Renders a side-effecting DML step of a batch with the batch's shared parameter provider, so its
    // placeholder names continue the batch-wide sequence and cannot collide with the other steps'. The
    // captured-member prefix keeps two DML steps that capture the same variable from colliding.
    private (string Sql, List<Parameter> Parameters) BuildBatchMutationSql(MutationCommand command, IParameterProvider provider, string parameterNamePrefix, OutputIntoClause? captureInto = null)
        => command switch
        {
            InsertCommand insert => BuildInsertSql(insert, provider, parameterNamePrefix, MutationRenderKind.Batch, captureInto),
            UpdateCommand update => BuildUpdateSql(update, provider, new List<Parameter>(), parameterNamePrefix, MutationRenderKind.Batch, captureInto),
            MergeCommand merge => BuildMergeSql(merge, MutationRenderKind.Batch, captureInto, provider),
            DeleteCommand delete => BuildDeleteSql(delete, provider, parameterNamePrefix, MutationRenderKind.Batch, captureInto),
            UpdateJoinCommand updateJoin when captureInto is not null => _planner.RenderUpdateJoin(updateJoin, provider, captureInto, parameterNamePrefix),
            DeleteJoinCommand deleteJoin when captureInto is not null => _planner.RenderDeleteJoin(deleteJoin, provider, captureInto, parameterNamePrefix),
            TruncateCommand truncate => BuildTruncateSql(truncate),
            _ => throw new NotSupportedException($"The mutation {command.GetType().Name} cannot be added to a batch."),
        };

    private (string Sql, List<Parameter> Parameters) BuildDeleteJoinSql(DeleteJoinCommand command)
    {
        if (!Dialect.SupportsDeleteJoin)
            throw new NotSupportedException(
                $"{GetType().Name} does not support deleting from a joined table: the provider has no native multi-table DELETE.");

        return _planner.RenderDeleteJoin(command);
    }

    private (string Sql, List<Parameter> Parameters) BuildUpdateJoinSql(UpdateJoinCommand command)
    {
        if (!Dialect.SupportsUpdateJoin)
            throw new NotSupportedException(
                $"{GetType().Name} does not support updating from a joined table: the provider has no native multi-table UPDATE.");

        return _planner.RenderUpdateJoin(command);
    }

    private void EnsureReturningSupported(MutationCommand command)
    {
        // A single-table UPDATE may have its own RETURNING gate (MariaDB 13.0+) distinct from the
        // INSERT/DELETE form, so the command shape participates in the capability check. The portable bulk
        // INSERT carries its own gate too: MariaDB honours bulk RETURNING at 13.0+ while its single-row
        // insert/delete form stays refused at every version.
        var supported = Dialect.SupportsReturning || Dialect.SupportsOutput
            || (command is UpdateCommand && Dialect.SupportsUpdateReturning)
            || (command is InsertCommand { IsBulkReturning: true } && SqlDialectBase.BulkInsertReturningSupported(Dialect));
        if (!supported)
            throw new NotSupportedException(
                $"{GetType().Name} cannot return written rows: the provider has no RETURNING or OUTPUT form for a Returning() request.");
    }

    // Refuse an unconstructible result before executing the mutation. An interface with a generated
    // implementation can use the same row mapper as a concrete result.
    private static void EnsureReturningMaterializable<TResult>(bool oneColumn)
    {
        var resultType = typeof(TResult);

        if (!oneColumn && (resultType.IsInterface
                ? GeneratedInterfaceEntity.Find(resultType) is null
                : resultType.IsAbstract))
            throw new NotSupportedException(
                $"Cannot materialize the returned rows into {resultType.Name}: it is an interface or abstract. Project the mapped columns instead, e.g. Returning(x => new {{ x.Id, x.Name }}).");
    }

    private void EnsureReturningSupportedIfNeeded(MutationCommand command)
    {
        if (command.OutputInto is not null)
            EnsureOutputIntoSupported();
        if (command.ReturningColumns is { Count: > 0 })
            EnsureReturningSupported(command);
    }

    private void EnsureOutputIntoSupported()
    {
        if (!Dialect.SupportsOutputInto)
            throw new NotSupportedException(
                $"{GetType().Name} cannot write modified rows into a table through OUTPUT ... INTO: the provider has no OUTPUT INTO form (SQL Server only).");
    }

    private void EnsureIdentityFunctionSupported()
    {
        if (!Dialect.SupportsIdentityFunction)
            throw new NotSupportedException(
                $"{GetType().Name} cannot return a generated identity without naming the column: the provider has no identity function (SCOPE_IDENTITY, lastval, LAST_INSERT_ID or last_insert_rowid). Project the key column instead, e.g. ReturningIdentity(x => x.Id).");
    }

    // LAST_INSERT_ID()/last_insert_rowid() return the auto-increment value regardless of the requested
    // column, so the fallback is only sound when the resolved column is the declared identity.
    private static void EnsureIdentityColumn(MutationCommand command)
    {
        if (command is not InsertCommand { IdentityColumn: { IsIdentity: true } })
            throw new NotSupportedException(
                "The provider returns the auto-increment value through LAST_INSERT_ID()/last_insert_rowid(), but the selected column is not declared as an identity. Use a provider with RETURNING/OUTPUT or select the identity column.");
    }

    /// <summary>
    /// Releases the connection owned by the context and raises <see cref="Disposed"/>. Called from
    /// <see cref="Dispose()"/>; <paramref name="disposing"/> is <see langword="true"/> for managed
    /// cleanup.
    /// </summary>
    /// <param name="disposing"><see langword="true"/> when invoked from <see cref="Dispose()"/>.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            if (disposing)
            {
                DisposeStaff();
            }

            _disposed = true;
        }
    }

    /// <summary>Closes the context-owned connection and raises <see cref="Disposed"/>. Safe to call more than once.</summary>
    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Asynchronously releases the context. Delegates to <see cref="Dispose()"/> so cleanup runs exactly once.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        // Route through Dispose() so the _disposed guard is honored and cleanup runs
        // exactly once, matching the synchronous disposal path (CA1816).
        Dispose();

        return ValueTask.CompletedTask;
    }

    private void DisposeStaff()
    {
        // The disposable context also drops its owned scalar artifacts: they retain plan-cache keys, and
        // a disposed context must not keep anything alive through the fast path.
        _queryCache.ClearScalarArtifacts();
        _executor.ClearBatchExecutableCache(disposing: true);
        _connectionManager.DisposeConnection();
        foreach (var hostManager in _hostConnectionManagers.Values)
            hostManager.DisposeConnection();
        _hostConnectionManagers.Clear();
        _pinnedHosts.Clear();
        _transactionPins.Clear();
        Disposed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Creates an async enumerator that streams the prepared command's rows.</summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="preparedQueryCommand">The prepared command to enumerate.</param>
    /// <param name="params">Positional parameters bound to the command, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Token used to cancel enumeration.</param>
    /// <returns>An async enumerator over the result rows.</returns>
    public IAsyncEnumerator<TResult> CreateAsyncEnumerator<TResult>(IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params, CancellationToken cancellationToken)
        => _executor.CreateAsyncEnumerator(preparedQueryCommand, @params, cancellationToken);

    /// <summary>Executes the command and buffers all rows into a list.</summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="preparedQueryCommand">The prepared command to execute.</param>
    /// <param name="params">Positional parameters bound to the command, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Token used to cancel execution.</param>
    /// <returns>The materialised rows; empty when the query yields none.</returns>
    // Returns the executor's task directly. An async/await wrapper here added a second
    // Task<List<TResult>> allocation per call on the buffered terminal path, with no semantic change.
    public Task<List<TResult>> ToListAsync<TResult>(IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params, CancellationToken cancellationToken)
        => _executor.ToListAsync(preparedQueryCommand, @params, cancellationToken);

    /// <summary>Executes the command and buffers all rows into a list.</summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="preparedQueryCommand">The prepared command to execute.</param>
    /// <param name="params">Positional parameters bound to the command.</param>
    /// <returns>The materialised rows; empty when the query yields none.</returns>
    public List<TResult> ToList<TResult>(IPreparedQueryCommand<TResult> preparedQueryCommand, ReadOnlySpan<object?> @params)
        => _executor.ToList(preparedQueryCommand, @params);

    /// <summary>
    /// Prepares a non-generic command for boxed row materialization: the statement is planned exactly
    /// as the typed path plans it, and each row is materialized as its runtime
    /// <see cref="QueryCommand.ResultType"/> and boxed to <see cref="object"/>.
    /// </summary>
    /// <param name="queryCommand">The command to prepare; it must carry a result type.</param>
    /// <param name="createEnumerator">When <see langword="true"/>, compiles a streaming row enumerator.</param>
    /// <param name="storeInCache">When <see langword="true"/> (and the cache is enabled), stores the plan.</param>
    /// <param name="cache">The command-reuse policy.</param>
    /// <param name="cancellationToken">Token used to cancel preparation.</param>
    /// <returns>The prepared boxed command.</returns>
    internal IPreparedQueryCommand<object?> GetObjectPreparedQueryCommand(QueryCommand queryCommand, bool createEnumerator, bool storeInCache, PreparedCommandCache cache, CancellationToken cancellationToken)
    {
        if (this is SourceDataSession source)
            return source.PrepareSource<object?>(queryCommand, createEnumerator, cancellationToken);

        RequireNoBatchOutputSource(queryCommand);

        // A deferred bulk-insert CTE is prepared again by the context that executes it, so a public
        // preparation cannot materialize the source or freeze a decision. Boxed execution is used by
        // the internal immediate terminals, which consume the handle inside the same call. This holds
        // with or without a registered handler.
        if (queryCommand.HasDeferredBulkCte)
        {
            var snapshots = HasEntityAccessPolicy ? null : queryCommand.CaptureDeferredBulkCteSnapshots();
            return new DeferredBulkCteObjectQueryCommand(queryCommand, createEnumerator, snapshots);
        }

        // A lazy temporary-table source is a batch (DROP + CREATE TEMPORARY TABLE + read) that must run on
        // one session; the boxed path mirrors the typed one: prepare the read plan uncached and attach the
        // pending batch, so behaviour is identical for a runtime-typed command.
        if (queryCommand.HasTemporarySource())
        {
            var tempTables = new List<ITemporarySource>();
            queryCommand.CollectTemporarySources(tempTables);
            var prepared = (DbPreparedQueryCommand<object?>)_planner.GetObjectPreparedQueryCommand(queryCommand, createEnumerator, storeInCache: false, cache, cancellationToken);
            prepared.PendingBatch = BuildTemporaryTableBatch(queryCommand, tempTables);
            return prepared;
        }

        return _planner.GetObjectPreparedQueryCommand(queryCommand, createEnumerator, (storeInCache && cache != PreparedCommandCache.None) && QueryCacheEnabled, cache, cancellationToken);
    }

    /// <summary>Executes a non-generic command and returns its rows boxed to <see cref="object"/>.</summary>
    /// <param name="queryCommand">The command to execute; it must carry a result type.</param>
    /// <param name="params">Positional parameter values.</param>
    /// <returns>The materialized rows, boxed.</returns>
    internal List<object?> ToObjectList(QueryCommand queryCommand, ReadOnlySpan<object?> @params)
    {
        var prepared = GetObjectPreparedQueryCommand(queryCommand, createEnumerator: false, storeInCache: true, PreparedCommandCache.Connection, CancellationToken.None);
        return _executor.ToList<object?>(prepared, @params);
    }

    /// <summary>Asynchronous counterpart of <see cref="ToObjectList(QueryCommand, ReadOnlySpan{object?})"/>.</summary>
    /// <param name="queryCommand">The command to execute; it must carry a result type.</param>
    /// <param name="params">Positional parameter values.</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <returns>A task producing the materialized rows, boxed.</returns>
    internal async Task<List<object?>> ToObjectListAsync(QueryCommand queryCommand, object[] @params, CancellationToken cancellationToken)
    {
        var prepared = GetObjectPreparedQueryCommand(queryCommand, createEnumerator: false, storeInCache: true, PreparedCommandCache.Connection, cancellationToken);
        return await _executor.ToListAsync<object?>(prepared, @params, cancellationToken).ConfigureAwait(false);
    }

    // ConvertScalar lives in QueryExecutor together with the scalar terminal (the execution axis).
    /// <summary>Executes the command and converts the first column of the first row to <typeparamref name="TResult"/>.</summary>
    /// <typeparam name="TResult">The scalar type to convert the value to.</typeparam>
    /// <param name="preparedQueryCommand">The prepared command to execute.</param>
    /// <param name="params">Positional parameters bound to the command.</param>
    /// <param name="throwIfNull">When <see langword="true"/>, throws <see cref="InvalidOperationException"/> when the result is null or <c>DBNull</c>; otherwise returns <see langword="default"/>.</param>
    /// <returns>The scalar value, or <see langword="default"/> when the result is null and <paramref name="throwIfNull"/> is <see langword="false"/>.</returns>
    public TResult? ExecuteScalar<TResult>(IPreparedQueryCommand<TResult> preparedQueryCommand, ReadOnlySpan<object?> @params, bool throwIfNull)
        => _executor.ExecuteScalar(preparedQueryCommand, @params, throwIfNull);

    /// <summary>Executes the command and converts the first column of the first row to <typeparamref name="TResult"/>.</summary>
    /// <typeparam name="TResult">The scalar type to convert the value to.</typeparam>
    /// <param name="preparedQueryCommand">The prepared command to execute.</param>
    /// <param name="params">Positional parameters bound to the command, or <see langword="null"/>.</param>
    /// <param name="throwIfNull">When <see langword="true"/>, throws <see cref="InvalidOperationException"/> when the result is null or <c>DBNull</c>; otherwise returns <see langword="default"/>.</param>
    /// <param name="cancellationToken">Token used to cancel execution.</param>
    /// <returns>The scalar value, or <see langword="default"/> when the result is null and <paramref name="throwIfNull"/> is <see langword="false"/>.</returns>
    public async Task<TResult?> ExecuteScalar<TResult>(IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params, bool throwIfNull, CancellationToken cancellationToken)
        => await _executor.ExecuteScalar(preparedQueryCommand, @params, throwIfNull, cancellationToken).ConfigureAwait(false);

    /// <summary>Creates a synchronous enumerator over the prepared command's rows.</summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="preparedQueryCommand">The prepared command to enumerate.</param>
    /// <param name="params">Positional parameters bound to the command, or <see langword="null"/>.</param>
    /// <returns>A synchronous enumerator over the result rows.</returns>
    public IEnumerator<TResult> CreateEnumerator<TResult>(IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params)
        => _executor.CreateEnumerator(preparedQueryCommand, @params);

    Task<IEnumerator<TResult>> IRowReaderFactory.CreateEnumeratorAsync<TResult>(
        IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params, CancellationToken cancellationToken)
        => ((IRowReaderFactory)_executor).CreateEnumeratorAsync(preparedQueryCommand, @params, cancellationToken);

    /// <summary>Returns the first row of the result.</summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="preparedQueryCommand">The prepared command to execute.</param>
    /// <param name="params">Positional parameters bound to the command.</param>
    /// <returns>The first projected row.</returns>
    /// <exception cref="InvalidOperationException">The result set is empty.</exception>
    public TResult First<TResult>(IPreparedQueryCommand<TResult> preparedQueryCommand, ReadOnlySpan<object?> @params)
        => _executor.First(preparedQueryCommand, @params);

    /// <summary>Asynchronously returns the first row of the result.</summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="preparedQueryCommand">The prepared command to execute.</param>
    /// <param name="params">Positional parameters bound to the command, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Token used to cancel execution.</param>
    /// <returns>The first projected row.</returns>
    /// <exception cref="InvalidOperationException">The result set is empty.</exception>
    public async Task<TResult> FirstAsync<TResult>(IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params, CancellationToken cancellationToken)
        => await _executor.FirstAsync(preparedQueryCommand, @params, cancellationToken).ConfigureAwait(false);

    /// <summary>Returns the first row of the result, or <see langword="default"/> when the result set is empty.</summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="preparedQueryCommand">The prepared command to execute.</param>
    /// <param name="params">Positional parameters bound to the command.</param>
    /// <returns>The first projected row, or <see langword="default"/> when there is none.</returns>
    public TResult? FirstOrDefault<TResult>(IPreparedQueryCommand<TResult> preparedQueryCommand, ReadOnlySpan<object?> @params)
        => _executor.FirstOrDefault(preparedQueryCommand, @params);

    /// <summary>Asynchronously returns the first row of the result, or <see langword="default"/> when the result set is empty.</summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="preparedQueryCommand">The prepared command to execute.</param>
    /// <param name="params">Positional parameters bound to the command, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Token used to cancel execution.</param>
    /// <returns>The first projected row, or <see langword="default"/> when there is none.</returns>
    public async Task<TResult?> FirstOrDefaultAsync<TResult>(IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params, CancellationToken cancellationToken)
        => await _executor.FirstOrDefaultAsync(preparedQueryCommand, @params, cancellationToken).ConfigureAwait(false);

    /// <summary>Returns the only row of the result.</summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="preparedQueryCommand">The prepared command to execute.</param>
    /// <param name="params">Positional parameters bound to the command.</param>
    /// <returns>The single projected row.</returns>
    /// <exception cref="InvalidOperationException">The result set is empty or contains more than one row.</exception>
    public TResult Single<TResult>(IPreparedQueryCommand<TResult> preparedQueryCommand, ReadOnlySpan<object?> @params)
        => _executor.Single(preparedQueryCommand, @params);

    /// <summary>Asynchronously returns the only row of the result.</summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="preparedQueryCommand">The prepared command to execute.</param>
    /// <param name="params">Positional parameters bound to the command, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Token used to cancel execution.</param>
    /// <returns>The single projected row.</returns>
    /// <exception cref="InvalidOperationException">The result set is empty or contains more than one row.</exception>
    public async Task<TResult> SingleAsync<TResult>(IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params, CancellationToken cancellationToken)
        => await _executor.SingleAsync(preparedQueryCommand, @params, cancellationToken).ConfigureAwait(false);

    /// <summary>Returns the only row of the result, or <see langword="default"/> when the result set is empty.</summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="preparedQueryCommand">The prepared command to execute.</param>
    /// <param name="params">Positional parameters bound to the command.</param>
    /// <returns>The single projected row, or <see langword="default"/> when there is none.</returns>
    /// <exception cref="InvalidOperationException">The result set contains more than one row.</exception>
    public TResult? SingleOrDefault<TResult>(IPreparedQueryCommand<TResult> preparedQueryCommand, ReadOnlySpan<object?> @params)
        => _executor.SingleOrDefault(preparedQueryCommand, @params);

    /// <summary>Asynchronously returns the only row of the result, or <see langword="default"/> when the result set is empty.</summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="preparedQueryCommand">The prepared command to execute.</param>
    /// <param name="params">Positional parameters bound to the command, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Token used to cancel execution.</param>
    /// <returns>The single projected row, or <see langword="default"/> when there is none.</returns>
    /// <exception cref="InvalidOperationException">The result set contains more than one row.</exception>
    public async Task<TResult?> SingleOrDefaultAsync<TResult>(IPreparedQueryCommand<TResult> preparedQueryCommand, object[]? @params, CancellationToken cancellationToken)
        => await _executor.SingleOrDefaultAsync(preparedQueryCommand, @params, cancellationToken).ConfigureAwait(false);

    /// <summary>Clears the process-wide implicit SQL plan cache and this context's local query artifacts.</summary>
    /// <remarks>Call when no affected queries are active.</remarks>
    public void PurgeQueryCache()
    {
        // The retained JSON writers reference no plan, but they belong to the same per-context cache
        // lifetime: a purge drops them so a disposed/purged context releases everything it compiled.
        _jsonRowWriters.Clear();
        _executor.ClearBatchExecutableCache(disposing: false);
        _queryCache.PurgeQueryCache();
    }

    internal int BatchExecutableCacheHits => _executor.BatchExecutableCacheHits;

    /// <summary>
    /// The context-owned compiled JSON row-writer cache. Test/evidence observability only: the cache is
    /// an engine detail and is not part of the public context surface. It shares the one combined
    /// terminal-plan cache, so its counts aggregate every terminal kind.
    /// </summary>
    internal JsonRowWriterCache JsonRowWriterCacheForTesting => _jsonRowWriters;

    /// <summary>
    /// The one combined terminal-plan cache owned by this context (JSON + CSV). Test/evidence
    /// observability and the seam the terminal operators use to reuse compiled plans.
    /// </summary>
    internal TerminalPlanCache TerminalPlanCacheForTesting => _terminalPlans;

    /// <summary>Internal seam to the combined terminal-plan cache for the terminal operators.</summary>
    internal TerminalPlanCache TerminalPlans => _terminalPlans;

    /// <summary>
    /// Executes a supported scalar terminal (T243/D243 fast path) from the context-owned immutable
    /// artifact, when the normalized plan is still owned by the plan store. The current invocation's
    /// arguments are bound to the cached plan here; the artifact itself is never mutated and neither the
    /// command nor the plan key is prepared or executed on its behalf.
    /// </summary>
    /// <typeparam name="TResult">The terminal's result type.</typeparam>
    /// <param name="key">The normalized terminal key of the current invocation.</param>
    /// <param name="params">The current invocation's positional arguments (empty on the fast path).</param>
    /// <param name="result">The executed scalar value when the fast path ran.</param>
    /// <returns><see langword="true"/> when a warm plan was found and executed.</returns>
    internal bool TryExecuteScalarArtifact<TResult>(in ScalarArtifactKey key, ReadOnlySpan<object?> @params, out TResult? result)
    {
        IPreparedQueryCommand<TResult>? prepared;
        using (QueryActivities.Source.StartActivity(QueryActivities.QueryPrepare))
        using (var metrics = BeginPreparationMetrics())
            prepared = ProbeScalarArtifact<TResult>(key, metrics);

        if (prepared is not null)
        {
            result = ExecuteScalar(prepared, @params, false);
            return true;
        }
        result = default;
        return false;
    }

    internal IPreparedQueryCommand<TResult>? ProbeScalarArtifact<TResult>(in ScalarArtifactKey key, PreparationMetrics? metrics)
    {
        var started = metrics?.Start(QueryPreparationEvents.CacheProbe);
        using var probe = QueryActivities.Source.StartActivity(QueryActivities.CacheProbe);
        var artifact = _queryCache.FindScalarArtifact(key);
        metrics?.Record(QueryPreparationEvents.CacheProbe,
            artifact is null ? QueryPreparationOutcome.Miss : QueryPreparationOutcome.Hit, started);
        if (artifact?.PlanKey is not { } planKey)
            return null;

        started = metrics?.Start(QueryPreparationEvents.CacheProbe);
        var found = QueryPlanStore.TryGet(GetType(), planKey, out var holder, out _);
        metrics?.Record(QueryPreparationEvents.CacheProbe,
            found ? QueryPreparationOutcome.Hit : QueryPreparationOutcome.Miss, started);
        var prepared = holder as IPreparedQueryCommand<TResult>;
        if (prepared is not null)
            metrics?.Complete(prepared, QueryPreparationOutcome.Hit);
        return prepared;
    }

    /// <summary>
    /// Records the plan key a supported scalar terminal prepared under, so a later equivalent invocation
    /// can execute the plan without rebuilding the command, the raw descriptor or the normalized key.
    /// The artifact is published only when the plan store really owns that key; an uncacheable
    /// preparation leaves the artifact inert and every call keeps the ordinary path.
    /// </summary>
    /// <typeparam name="TResult">The terminal's result type.</typeparam>
    /// <param name="key">The normalized terminal key of the invocation.</param>
    /// <param name="command">The command the ordinary path just executed (not retained).</param>
    internal void PublishScalarArtifact<TResult>(in ScalarArtifactKey key, QueryCommand<TResult> command)
    {
        var planKey = command.GetOrCreatePlanKey(null);
        if (QueryPlanStore.TryGetForArtifactPublication(GetType(), planKey))
            _queryCache.GetOrAddScalarArtifact(key).PlanKey = planKey;
    }
}

/// <summary>
/// The CSV terminal's open result reader together with the sequential-access mode the planner actually
/// applied to it. Returning the real mode (rather than re-deriving it from the reader type or from
/// <c>GetBytes</c> support) is what lets the CSV writer admit its bounded binary path only on a
/// confirmed sequential reader.
/// </summary>
internal readonly struct CsvResultReader
{
    internal CsvResultReader(CommandReaderOwner owner, bool sequentialAccess)
    {
        Owner = owner;
        SequentialAccess = sequentialAccess;
    }

    /// <summary>The open reader and its per-call command; the caller owns and disposes it.</summary>
    internal CommandReaderOwner Owner { get; }

    /// <summary>Whether the reader was opened with <see cref="CommandBehavior.SequentialAccess"/>.</summary>
    internal bool SequentialAccess { get; }
}
