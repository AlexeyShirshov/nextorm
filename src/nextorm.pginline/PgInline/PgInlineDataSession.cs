using System.Data;
using System.Data.Common;
using System.Linq.Expressions;
using Microsoft.Extensions.Logging;
using NextORM.Core;

namespace NextORM.Postgres;

/// <summary>
/// Data context for embedded PostgreSQL through PgInline: the context executes the ordinary fluent
/// query and mutation API on the PgInline engine owned by its internal executor, with no
/// ADO.NET driver and no external server. Configure it with
/// <see cref="PgInlineDataSessionOptionsBuilderExtensions.UsePgInline(DataSessionBuilder, string)"/>,
/// exactly like <c>UseSqlite(filepath)</c> configures the SQLite context:
/// <code>
/// using IDataSession ctx = new DataSessionBuilder().UsePgInline(dataDirectory).CreateDataSession();
/// </code>
/// Several contexts for one data directory in a process share one embedded engine
/// (reference-counted): creating a second context reuses the live engine instead of opening
/// another one, and disposing a context releases its share — the engine is disposed when the
/// last sharing context is disposed, after which a later context can reopen the same directory
/// in the same process. All sharing contexts execute on the one engine session, so commands are
/// dispatched sequentially by the engine and at most one transaction is active on the shared
/// session at a time. The acquisition that creates the engine intercepts that one opening around
/// its construction — opening events and the debug log before the engine opens, opened events
/// after it succeeds — on a facade connection for the new engine; sharing acquisitions and
/// operations on the open engine open no connection and report no engine opening.
/// </summary>
public class PgInlineDataSession : DataSession
{
    private static readonly System.Reflection.MethodInfo GetValueMethod = typeof(IDataRecord).GetMethod(nameof(IDataRecord.GetValue))!;
    private static readonly System.Reflection.MethodInfo ReadMappedArrayMethod =
        typeof(PgInlineDbDataReader).GetMethod(nameof(PgInlineDbDataReader.ReadMappedArray),
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
    private static readonly System.Reflection.MethodInfo IsDBNullMethod = typeof(IDataRecord).GetMethod(nameof(IDataRecord.IsDBNull))!;
    private static readonly System.Reflection.MethodInfo GetInt32Method = typeof(IDataRecord).GetMethod(nameof(IDataRecord.GetInt32))!;
    private static readonly System.Reflection.MethodInfo GetInt64Method = typeof(IDataRecord).GetMethod(nameof(IDataRecord.GetInt64))!;
    private static readonly System.Reflection.MethodInfo ReadPgVectorMethod =
        typeof(PgInlineDataSession).GetMethod(nameof(ReadPgVector), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;

    private static readonly EngineRefCount<PgInlinePostgresExecutor> SharedExecutors = new(
        static dataDirectory => new PgInlinePostgresExecutor(dataDirectory),
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    private readonly string? _dataDirectory;
    private readonly PgInlinePostgresExecutor _executor;
    private bool _executorReleased;
    private PgInlineDbConnection? _firstEngineOpenConnection;

    /// <summary>
    /// Acquires the shared internal executor for <paramref name="dataDirectory"/> (its engine is
    /// created when missing) in the calling process, reusing the live executor when another context
    /// of this process already holds the same directory. The context releases its share on dispose.
    /// </summary>
    /// <param name="dataDirectory">The embedded server's data directory.</param>
    /// <param name="optionsBuilder">The options collected from <c>DataSessionBuilder</c>.</param>
    /// <exception cref="ArgumentException"><paramref name="dataDirectory"/> is null, empty or whitespace.</exception>
    public PgInlineDataSession(string dataDirectory, DataSessionBuilder optionsBuilder)
        : base(null, null, optionsBuilder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory, nameof(dataDirectory));
        _dataDirectory = Path.GetFullPath(dataDirectory);

        // E5-CONSTRUCT-FIRST: if this acquisition is the one that creates the executor, its
        // engine opening is intercepted around the construction itself — opening events and
        // the debug log run before the factory opens the engine, opened events run after the
        // construction succeeds, all on one ephemeral facade connection correlated with this
        // creating context. The facade is created unattached (Closed) before the acquisition
        // and attached to the freshly constructed executor inside the opened callback. A
        // sharing acquisition (engine already live) runs neither callback; operations on the
        // open engine likewise open no connection. If the open fails, opened events never run
        // and no share is registered (see EngineRefCount.Acquire).
        var firstEngineOpenConnection = new PgInlineDbConnection();
        _firstEngineOpenConnection = firstEngineOpenConnection;
        var firstOpenEventData = new ConnectionEventData(this, firstEngineOpenConnection);
        try
        {
            _executor = SharedExecutors.Acquire(
                _dataDirectory,
                out var createdEngine,
                onOpening: () => RaiseFirstEngineOpening(
                    firstOpenEventData,
                    optionsBuilder.ConnectionInterceptors,
                    Logger),
                onOpened: executor =>
                {
                    firstEngineOpenConnection.AttachExecutor(executor);
                    RaiseFirstEngineOpened(firstOpenEventData, optionsBuilder.ConnectionInterceptors);
                });
            if (!createdEngine)
            {
                // Reuse: the ephemeral facade was never attached or opened; drop it silently.
                firstEngineOpenConnection.Dispose();
                _firstEngineOpenConnection = null;
            }
        }
        catch
        {
            _firstEngineOpenConnection?.Dispose();
            _firstEngineOpenConnection = null;
            _executorReleased = true;
            SharedExecutors.Release(_dataDirectory);
            throw;
        }
    }

    /// <summary>
    /// Raises the opening half of the first-engine-open report on
    /// <paramref name="eventData"/>'s connection: connection-opening interceptors, then the
    /// debug <c>Opening connection</c> log. Runs before the engine-opening construction; the
    /// connection is still Closed and not yet attached to an executor. If it throws, the
    /// construction never runs and no opened events follow.
    /// </summary>
    internal static void RaiseFirstEngineOpening(ConnectionEventData eventData, IConnectionInterceptor[] interceptors, ILogger? logger)
    {
        ArgumentNullException.ThrowIfNull(interceptors);
        ArgumentNullException.ThrowIfNull(eventData.Connection);

        if (interceptors.Length != 0)
            InterceptorHooks.RaiseConnectionOpening(interceptors, eventData);

        if (logger?.IsEnabled(LogLevel.Debug) ?? false)
            logger.LogDebug("Opening connection");
    }

    /// <summary>
    /// Raises the opened half of the first-engine-open report: opens
    /// <paramref name="eventData"/>'s connection, then raises connection-opened interceptors.
    /// Runs only after the engine-opening construction succeeded and the connection was
    /// attached to the constructed executor, so opened handlers observe the live engine.
    /// </summary>
    internal static void RaiseFirstEngineOpened(ConnectionEventData eventData, IConnectionInterceptor[] interceptors)
    {
        ArgumentNullException.ThrowIfNull(interceptors);
        ArgumentNullException.ThrowIfNull(eventData.Connection);

        eventData.Connection.Open();

        if (interceptors.Length != 0)
            InterceptorHooks.RaiseConnectionOpened(interceptors, eventData);
    }

    /// <summary>
    /// Creates a context over an already-open executor without owning a share of it: disposing this
    /// context does not dispose the executor. Internal: tests that already hold a shared executor.
    /// </summary>
    /// <param name="executor">The executor that owns the engine session.</param>
    /// <param name="optionsBuilder">The options collected from <c>DataSessionBuilder</c>.</param>
    internal PgInlineDataSession(PgInlinePostgresExecutor executor, DataSessionBuilder optionsBuilder)
        : base(null, null, optionsBuilder)
    {
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        _dataDirectory = null;
    }

    /// <summary>The internal executor this context executes through.</summary>
    internal PgInlinePostgresExecutor Executor => _executor;

    /// <summary>The embedded engine of <see cref="Executor"/>. Internal: seeding and diagnostics for tests.</summary>
    internal global::PgInline.PgInline Engine => _executor.Engine;

    /// <inheritdoc/>
    public override ISqlDialect Dialect => PostgresDialect.Instance;

    // The field reader accepts a single LOB. CSV keeps its ordinary multi-column buffered reader.
    internal override bool UseSequentialCsvReader => false;

    /// <inheritdoc/>
    [ContextIndependentColumnMapping]
    public override Expression MapColumnExpression(SelectExpression column, Expression param)
    {
        var type = Nullable.GetUnderlyingType(column.PropertyType) ?? column.PropertyType;
        var element = type.IsArray ? type.GetElementType()! : type;
        if (column.Converter is null && type == typeof(int)
            && (IsTypedCountColumn(column) || IsRowNumberWindowColumn(column)))
        {
            // PostgreSQL reports count(*) and row_number() as bigint (OID 20), while the typed
            // CommonFunctions.count and row_number().Over projections destination an int. Read the
            // wide scalar and narrow it checked instead of asking PgInline to decode OID 20
            // directly as Int32.
            var countOrdinal = Expression.Constant(column.Index);
            Expression countGetter = Expression.ConvertChecked(
                Expression.Call(param, GetInt64Method, countOrdinal), typeof(int));
            if (type != column.PropertyType)
                countGetter = Expression.Convert(countGetter, column.PropertyType);

            if (column.Nullable || column.DefaultOnNull)
                return Expression.Condition(Expression.Call(param, IsDBNullMethod, countOrdinal),
                    Expression.Default(column.PropertyType), countGetter);
            return countGetter;
        }

        if (column.Converter is null && type == typeof(PgVector))
        {
            // The base accessor table has no PgVector getter. ReadPgVector reuses the reader's typed
            // value when it resolves the vector OID, and otherwise parses the engine text through
            // the shared PgVector.Parse (R5) — no second parser is introduced here.
            var vectorOrdinal = Expression.Constant(column.Index);
            Expression vectorGetter = Expression.Call(ReadPgVectorMethod, param, vectorOrdinal);
            if (type != column.PropertyType)
                vectorGetter = Expression.Convert(vectorGetter, column.PropertyType);

            if (column.Nullable || column.DefaultOnNull)
                return Expression.Condition(Expression.Call(param, IsDBNullMethod, vectorOrdinal),
                    Expression.Default(column.PropertyType), vectorGetter);
            return vectorGetter;
        }

        if (column.Converter is null && PgInlineArrays.SupportsProjection(type))
        {
            var arrayOrdinal = Expression.Constant(column.Index);
            var reader = Expression.Convert(param, typeof(PgInlineDbDataReader));
            var value = Expression.Convert(Expression.Call(reader, ReadMappedArrayMethod, arrayOrdinal,
                Expression.Constant(type)), column.PropertyType);
            return column.Nullable || column.DefaultOnNull
                ? Expression.Condition(Expression.Call(param, IsDBNullMethod, arrayOrdinal),
                    Expression.Default(column.PropertyType), value)
                : value;
        }

        if (column.Converter is not null || (type != typeof(ushort)
            && (!element.IsGenericType || element.GetGenericTypeDefinition() != typeof(Range<>))))
            return base.MapColumnExpression(column, param);

        var ordinal = Expression.Constant(column.Index);
        Expression getter;
        if (type == typeof(ushort))
        {
            getter = Expression.ConvertChecked(Expression.Call(param, GetInt32Method, ordinal), type);
            if (type != column.PropertyType)
                getter = Expression.Convert(getter, column.PropertyType);
        }
        else
        {
            getter = Expression.Convert(Expression.Call(param, GetValueMethod, ordinal), column.PropertyType);
        }

        if (column.Nullable || column.DefaultOnNull)
            return Expression.Condition(Expression.Call(param, IsDBNullMethod, ordinal),
                Expression.Default(column.PropertyType), getter);
        return getter;
    }

    private static bool IsTypedCountColumn(SelectExpression column)
    {
        return StripConversions(column.Expression) is MethodCallExpression call
            && call.Method.ReturnType == typeof(int)
            && call.Method.DeclaringType == typeof(CommonFunctions)
            && call.Method.Name == nameof(CommonFunctions.count)
            && call.Method.GetParameters() is [{ ParameterType: var parameterType }]
            && parameterType == typeof(object[]);
    }

    private static bool IsRowNumberWindowColumn(SelectExpression column)
    {
        if (StripConversions(column.Expression) is not MethodCallExpression over
            || over.Method.Name != nameof(WindowFunction<int>.Over)
            || over.Method.ReturnType != typeof(int)
            || over.Method.DeclaringType is not { IsGenericType: true } declaringType
            || declaringType.GetGenericTypeDefinition() != typeof(WindowFunction<>)
            || over.Object is null)
            return false;

        return StripConversions(over.Object) is MethodCallExpression call
            && call.Method.DeclaringType == typeof(CommonFunctions)
            && call.Method.Name == nameof(CommonFunctions.row_number)
            && call.Method.ReturnType == typeof(WindowFunction<int>)
            && call.Method.GetParameters().Length == 0;
    }

    private static PgVector ReadPgVector(IDataRecord record, int ordinal)
    {
        var value = record.GetValue(ordinal);
        return value is PgVector vector ? vector : PgVector.Parse((string)value);
    }

    private static Expression? StripConversions(Expression? expression)
    {
        while (expression is UnaryExpression
            { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unary)
            expression = unary.Operand;

        return expression;
    }

    /// <summary>Creates a new <c>PgInlineDbConnection</c> over this context's engine.</summary>
    /// <param name="connectionString">Ignored; the engine was opened by the constructor.</param>
    /// <returns>A new, unopened connection facade over the shared engine session.</returns>
    protected override DbConnection CreateDbConnection(string? connectionString)
        => new PgInlineDbConnection(_executor);

    /// <summary>
    /// Creates a <c>PgInlineDbParameter</c> carrying <paramref name="value"/>; the command binds it
    /// through the PgInline parameter conversion at execution time.
    /// </summary>
    /// <param name="name">The parameter name, without the provider prefix.</param>
    /// <param name="value">The parameter value, or <see langword="null"/>.</param>
    /// <returns>The new parameter.</returns>
    public override DbParameter CreateParam(string name, object? value)
        => new PgInlineDbParameter(name, value);

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_executorReleased)
        {
            _executorReleased = true;
            _firstEngineOpenConnection?.Dispose();
            _firstEngineOpenConnection = null;
            if (_dataDirectory is not null)
                SharedExecutors.Release(_dataDirectory);
        }

        base.Dispose(disposing);
    }
}

/// <summary>
/// Process-wide refcounted registry of engines keyed by identity (a data directory): the first
/// acquisition opens the engine, later acquisitions of the same key share it, and the engine is
/// disposed when the last reference is released. Disposal happens under the gate so a concurrent
/// acquisition can never open a second engine while the first one is still closing.
/// </summary>
internal sealed class EngineRefCount<T> where T : IDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries;
    private readonly Func<string, T> _factory;

    internal EngineRefCount(Func<string, T> factory, IEqualityComparer<string>? comparer = null)
    {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        _entries = new Dictionary<string, Entry>(comparer ?? StringComparer.Ordinal);
    }

    /// <summary>Returns the live engine for <paramref name="key"/>, opening it on first acquisition.</summary>
    public T Acquire(string key) => Acquire(key, out _);

    /// <summary>
    /// Returns the live engine for <paramref name="key"/>, opening it on first acquisition.
    /// <paramref name="created"/> is <see langword="true"/> exactly when this call ran the factory
    /// and opened the engine; a sharing acquisition reports <see langword="false"/>.
    /// </summary>
    public T Acquire(string key, out bool created) => Acquire(key, out created, null, null);

    /// <summary>
    /// Returns the live engine for <paramref name="key"/>, opening it on first acquisition. On the
    /// creating acquisition only, <paramref name="onOpening"/> runs before the factory constructs
    /// (opens) the engine and <paramref name="onOpened"/> runs with the constructed engine after
    /// the factory succeeds; a sharing acquisition runs neither. If the factory throws, no entry
    /// is registered and <paramref name="onOpened"/> does not run. If <paramref name="onOpened"/>
    /// throws, the freshly constructed engine is disposed and no entry is registered.
    /// </summary>
    public T Acquire(string key, out bool created, Action? onOpening, Action<T>? onOpened)
    {
        ArgumentNullException.ThrowIfNull(key);
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out var entry))
            {
                entry.References++;
                created = false;
                return entry.Engine;
            }

            created = true;
            onOpening?.Invoke();
            var engine = _factory(key);
            try
            {
                onOpened?.Invoke(engine);
            }
            catch
            {
                engine.Dispose();
                throw;
            }

            _entries[key] = new Entry(engine, references: 1);
            return engine;
        }
    }

    /// <summary>Drops one reference to <paramref name="key"/>'s engine, disposing it at zero.</summary>
    public void Release(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        lock (_gate)
        {
            if (!_entries.TryGetValue(key, out var entry))
                return;

            if (--entry.References > 0)
                return;

            _entries.Remove(key);
            entry.Engine.Dispose();
        }
    }

    private sealed class Entry(T engine, int references)
    {
        public T Engine { get; } = engine;

        public int References { get; set; } = references;
    }
}
