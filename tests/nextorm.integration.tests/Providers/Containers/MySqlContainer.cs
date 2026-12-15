using MySqlConnector;
using Testcontainers.MySql;

namespace NextORM.Integration.Tests;

/// <summary>
/// Owns the MySQL instance the integration suite runs against. A connection string provided
/// through <see cref="ConnectionStringVariable"/> always wins (pointing the suite at an already
/// running server); otherwise a reusable <see cref="MySqlBuilder"/> instance is started once per
/// test process and kept between runs (Testcontainers reuse), so the database initialization cost
/// is paid only on the first run. The container runtime is discovered the standard Testcontainers
/// way (the
/// <c>DOCKER_HOST</c> environment variable or the default Docker socket). Resolution is lazy and
/// cached, so a container is only started when a MySQL test actually runs.
/// </summary>
internal static class MySqlContainer
{
    public const string ConnectionStringVariable = "NEXTORM_MYSQL_CONNECTION";

    private const string DefaultImage = "mysql:8.4";

    private const string ReuseLabel = "reuse-id";

    private static readonly object Gate = new();

    // Volatile and only ever set to true once resolution has completed, so the lock-free fast
    // path can never observe a half-initialized state (tests run on many threads in parallel).
    private static volatile bool _resolved;
    private static Testcontainers.MySql.MySqlContainer? _container;
    private static string? _connectionString;
    private static string? _failure;

    /// <summary>True when the suite was pointed at an existing server through the environment.</summary>
    public static bool IsExternallyConfigured =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionStringVariable));

    /// <summary>True when either the external server or a Testcontainers instance is usable.</summary>
    public static bool IsAvailable
    {
        get
        {
            Resolve();
            return _connectionString is not null;
        }
    }

    /// <summary>The reason MySQL is unavailable, or <c>null</c> when it is available.</summary>
    public static string? Failure
    {
        get
        {
            Resolve();
            return _failure;
        }
    }

    public static string ConnectionString
    {
        get
        {
            Resolve();
            return _connectionString
                ?? throw new InvalidOperationException(_failure ?? "MySQL is not available.");
        }
    }

    internal static Testcontainers.MySql.MySqlContainer CreateOwned() =>
        new MySqlBuilder(DefaultImage)
            .WithCommand("--local-infile=1")
            .WithReuse(false)
            .Build();

    private static void Resolve()
    {
        if (_resolved)
            return;

        lock (Gate)
        {
            if (_resolved)
                return;

            try
            {
                var external = Environment.GetEnvironmentVariable(ConnectionStringVariable);
                if (!string.IsNullOrWhiteSpace(external))
                {
                    _connectionString = external;
                    return;
                }

                var container = new MySqlBuilder(DefaultImage)
                    // The native MySqlBulkCopy path loads through LOAD DATA LOCAL INFILE, which MySQL 8.4
                    // disables by default. The server prerequisite is part of this fixture (nextorm still
                    // only reads it), so the T305 native cells run against a real LOAD instead of only
                    // certifying the refusal arm.
                    .WithCommand("--local-infile=1")
                    .WithReuse(true)
                    .WithLabel(ReuseLabel, "nextorm-mysql")
                    .Build();

                container.StartAsync().GetAwaiter().GetResult();

                _container = container;
                _connectionString = container.GetConnectionString();
                GrantAllPrivilegesToContainerUser(_connectionString);
            }
            catch (Exception exception)
            {
                _failure =
                    $"Could not start a MySQL test container ({exception.Message}). " +
                    $"Set {ConnectionStringVariable} to use an already running server.";
            }
            finally
            {
                // Publish only once the state above is fully initialized; readers use this as
                // their fast path, so it must not be set before _connectionString/_failure are.
                _resolved = true;
            }
        }
    }

    // The owned container's regular user ('mysql') holds privileges only on its default
    // database, so suite scenarios that create/drop whole databases (the sharded-migration
    // live tests) are denied. Grant it full privileges once as root (the builder's default
    // password is also the container root password). Best effort: the remaining suite does
    // not need the grant, so a failure here must not mark the container unavailable.
    private static void GrantAllPrivilegesToContainerUser(string connectionString)
    {
        try
        {
            var builder = new MySqlConnectionStringBuilder(connectionString)
            {
                Database = string.Empty,
                UserID = "root",
                Password = "mysql",
                Pooling = false,
            };
            using var connection = new MySqlConnection(builder.ConnectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText =
                "GRANT ALL PRIVILEGES ON *.* TO 'mysql'@'%' WITH GRANT OPTION; FLUSH PRIVILEGES;";
            command.ExecuteNonQuery();
        }
        catch
        {
            // Best effort only; see the comment above.
        }
    }

    /// <summary>
    /// Releases the container at the end of the test run. With reuse enabled this only stops the
    /// container; it is retained and started again on the next run. Disposal happens through
    /// <see cref="DatabaseContainers"/> rather than a ProcessExit handler: the container modules
    /// leave background threads behind, and blocking on them while the process exits makes the
    /// test host report leftover foreground threads (a non-zero exit code).
    /// </summary>
    internal static async ValueTask DisposeContainerAsync()
    {
        var container = Interlocked.Exchange(ref _container, null);
        if (container is null)
            return;

        try
        {
            await container.DisposeAsync().ConfigureAwait(false);
        }
        catch
        {
            // Best effort; Testcontainers' resource reaper remains the primary cleanup mechanism.
        }
    }
}
