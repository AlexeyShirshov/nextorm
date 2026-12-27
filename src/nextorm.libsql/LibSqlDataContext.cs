using System.Data;
using System.Data.Common;
using NextORM.Core;
using Turso;

namespace NextORM.LibSql;

/// <summary>Executes libSQL queries directly or against an explicitly synchronized local replica.</summary>
public sealed class LibSqlDataContext : DataContext
{
    private const string ReplicaRoutingUnsupportedMessage =
        "libSQL replica routing is not supported in routed or sharded contexts: replica options " +
        "(Replica Path) are supported only in an unrouted context created with UseLibSql(connectionString). " +
        "Use direct host connection strings for routed or sharded contexts, or use an unrouted replica context.";

    private readonly TursoSyncDatabaseOptions? _replica;
    private readonly bool _routed;

    internal LibSqlDataContext(string connectionString, DataContextBuilder builder)
        : this(connectionString, builder, ValidateConstructorRoute(connectionString, builder))
    {
    }

    internal LibSqlDataContext(DataContextBuilder builder)
        : this(null, builder, ValidateBuilderOnlyRoute(builder))
    {
        if (!_routed)
        {
            throw new InvalidOperationException(
                "A builder-only libSQL context requires routing or sharding with a default topology: " +
                "register a topology with UseDataRouting or UseSharding and select the default with " +
                "UseDefaultTopology, or use UseLibSql(connectionString) for a direct or replica context.");
        }
    }

    private LibSqlDataContext(string? connectionString, DataContextBuilder builder, bool routed)
        : base(connectionString, null, builder, logConnectionString: false)
    {
        _routed = routed;
        if (connectionString is null)
            return;

        var settings = new LibSqlConnectionSettings { ConnectionString = connectionString };
        if (!settings.TryGetValue("Data Source", out var source) || source is not string address
            || !Uri.TryCreate(address, UriKind.Absolute, out var endpoint)
            || string.IsNullOrEmpty(endpoint.Host)
            || endpoint.Scheme is not ("http" or "https" or "libsql" or "ws" or "wss" or "turso"))
            throw new ArgumentException("Data Source must be a remote libSQL or Turso endpoint.", nameof(connectionString));

        var isReplica = settings.TryGetValue("Replica Path", out var path);
        foreach (string key in settings.Keys)
        {
            switch (key.ToUpperInvariant())
            {
                case "DATA SOURCE":
                case "AUTH TOKEN":
                case "REPLICA PATH" when isReplica:
                case "SYNC INTERVAL" when isReplica && Equals(settings[key], "0"):
                case "READ YOUR WRITES" when !isReplica:
                case "TLS" when !isReplica:
                    break;
                default:
                    throw new ArgumentException($"Unsupported libSQL option: {key}.", nameof(connectionString));
            }
        }

        if (!isReplica)
            return;

        if (path is not string file || string.IsNullOrWhiteSpace(file) || file == ":memory:")
            throw new ArgumentException("Replica Path must name a local file.", nameof(connectionString));

        _replica = new TursoSyncDatabaseOptions(Path.GetFullPath(file), endpoint)
        {
            AuthToken = settings.TryGetValue("Auth Token", out var token) ? (string)token : null
        };
    }

    /// <inheritdoc />
    public override ISqlDialect Dialect => LibSqlDialect.Instance;

    /// <inheritdoc />
    protected override DbConnection CreateDbConnection(string? connectionString)
    {
        if (_routed)
        {
            // A routed host reaches this hook with its own connection string. Replica options on
            // that string would silently collapse every host (and every bucket shard) onto the
            // single constructor replica, so refuse them by name before any connection or SQL.
            // Direct host strings get the same validation the unrouted constructor applies.
            ValidateDirectHost(connectionString);
            return new DirectConnection(connectionString!);
        }

        return _replica is null ? new DirectConnection(connectionString!) : new ReplicaConnection(_replica);
    }

    /// <summary>Downloads remote changes without uploading local writes. Requires replica mode.</summary>
    public async Task Sync(CancellationToken cancellationToken = default)
    {
        var connection = RequireReplica();
        await EnsureConnectionOpenAsync(cancellationToken).ConfigureAwait(false);
        await connection.Owner.PullAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Uploads committed local changes without performing a pull. Requires an open replica.</summary>
    public async Task Push(CancellationToken cancellationToken = default)
    {
        var connection = RequireReplica();
        // Opening a new replica can download its initial snapshot. Do not do that from Push.
        if (connection.State != ConnectionState.Open)
            throw new InvalidOperationException("Open the local replica before calling Push.");

        await connection.Owner.PushAsync(cancellationToken).ConfigureAwait(false);
    }

    private ReplicaConnection RequireReplica()
    {
        if (_replica is null)
        {
            throw new InvalidOperationException(_routed
                ? "Sync and Push require a local replica, and libSQL replica routing is not supported in routed or sharded contexts: " + ReplicaRoutingUnsupportedMessage
                : "Sync and Push require a local replica.");
        }

        ObjectDisposedException.ThrowIf(IsDisposed, this);
        return (ReplicaConnection)GetConnection();
    }

    /// <inheritdoc />
    public override DbParameter CreateParam(string name, object? value)
        => new TursoParameter(name, value ?? DBNull.Value);

    /// <inheritdoc />
    protected internal override DbParameter CreateParam(DbCommand command, string name, object? value)
    {
        var parameter = command.CreateParameter();
        // Hrana matches bare names; the native replica driver requires the SQL token's prefix.
        parameter.ParameterName = _replica is not null && name.Length > 0 && name[0] is not ('$' or '@' or ':' or '?')
            ? Dialect.MakeParam(name)
            : name;
        parameter.Value = value ?? DBNull.Value;
        return parameter;
    }

    /// <inheritdoc />
    protected internal override DbParameter CreateProcedureParameter(DbCommand command, ProcedureParameter parameter)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(parameter.Name);
        if (parameter.Value is TableParameterValue || parameter.TypeName is not null)
            throw new NotSupportedException("libSQL does not support table-valued parameters.");

        return ApplyProcedureParameterMetadata(CreateParam(command, parameter.Name, parameter.Value), parameter);
    }

    // The string entry keeps its exact pre-routing behavior: with routing or sharding configured
    // the base constructor's builder-alone gate throws before any replica validation, whatever
    // options the string carries. Replica routing is refused by name only on the builder-only
    // entry (ValidateBuilderOnlyRoute), never by substituting this entry's diagnostic.
    private static bool ValidateConstructorRoute(string connectionString, DataContextBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.Topologies.Count > 0 || builder.ShardTopology is not null;
    }

    // Runs before the base constructor for the builder-only entry. Hosts of the built-in
    // topologies are enumerable and are refused here, at construction; a custom topology's
    // hosts are refused by name in CreateDbConnection, before its first command.
    private static bool ValidateBuilderOnlyRoute(DataContextBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var routed = builder.Topologies.Count > 0 || builder.ShardTopology is not null;
        if (!routed)
            return false;

        foreach (var topology in builder.Topologies.Values)
        {
            switch (topology)
            {
                case RoundRobinTopology roundRobin:
                    foreach (var host in roundRobin.Hosts)
                        ThrowIfReplicaHost(host.ConnectionString);
                    break;
                case IShardTopology shardTopology:
                    foreach (var shardId in shardTopology.ShardIds)
                        ThrowIfReplicaHost(shardTopology.GetConnectionString(shardId));
                    break;
            }
        }

        return true;
    }

    private static void ThrowIfReplicaHost(string connectionString)
    {
        if (HasReplicaOptions(connectionString))
            throw new InvalidOperationException(ReplicaRoutingUnsupportedMessage);
    }

    private static bool HasReplicaOptions(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            return false;

        var settings = new LibSqlConnectionSettings { ConnectionString = connectionString };
        foreach (string key in settings.Keys)
        {
            if (key.Equals("Replica Path", StringComparison.OrdinalIgnoreCase)
                || key.Equals("ReplicaPath", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static void ValidateDirectHost(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new ArgumentException("Data Source must be a remote libSQL or Turso endpoint.", nameof(connectionString));

        if (HasReplicaOptions(connectionString))
            throw new InvalidOperationException(ReplicaRoutingUnsupportedMessage);

        var settings = new LibSqlConnectionSettings { ConnectionString = connectionString };
        if (!settings.TryGetValue("Data Source", out var source) || source is not string address
            || !Uri.TryCreate(address, UriKind.Absolute, out var endpoint)
            || string.IsNullOrEmpty(endpoint.Host)
            || endpoint.Scheme is not ("http" or "https" or "libsql" or "ws" or "wss" or "turso"))
            throw new ArgumentException("Data Source must be a remote libSQL or Turso endpoint.", nameof(connectionString));

        foreach (string key in settings.Keys)
        {
            switch (key.ToUpperInvariant())
            {
                case "DATA SOURCE":
                case "AUTH TOKEN":
                case "READ YOUR WRITES":
                case "TLS":
                    break;
                default:
                    throw new ArgumentException($"Unsupported libSQL option: {key}.", nameof(connectionString));
            }
        }
    }
}
