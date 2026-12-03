using System.Data;
using System.Data.Common;
using NextORM.Core;
using Turso;

namespace NextORM.LibSql;

/// <summary>Executes libSQL queries directly or against an explicitly synchronized local replica.</summary>
public sealed class LibSqlDataContext : DataContext
{
    private readonly TursoSyncDatabaseOptions? _replica;

    internal LibSqlDataContext(string connectionString, DataContextBuilder builder)
        : base(connectionString, null, builder, logConnectionString: false)
    {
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
        => _replica is null ? new DirectConnection(connectionString!) : new ReplicaConnection(_replica);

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
            throw new InvalidOperationException("Sync and Push require a local replica.");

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
}
