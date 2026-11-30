using Npgsql;
using Testcontainers.PostgreSql;

namespace NextORM.Integration.Tests;

/// <summary>
/// Owns the PostgreSQL instance the integration suite runs against. A connection string provided
/// through <see cref="ConnectionStringVariable"/> always wins (pointing the suite at an already
/// running server); otherwise a reusable <see cref="PostgreSqlContainer"/> is started once per
/// test process and kept between runs (Testcontainers reuse), so the database initialization cost
/// is paid only on the first run. The container runtime is discovered the standard Testcontainers
/// way (the
/// <c>DOCKER_HOST</c> environment variable or the default Docker socket). Resolution is lazy and
/// cached, so a container is only started when a PostgreSQL test actually runs.
/// </summary>
internal static class PostgresContainer
{
    public const string ConnectionStringVariable = "NEXTORM_POSTGRES_CONNECTION";

    private const string DefaultImage = "pgvector/pgvector:pg17";

    private const string ReuseLabel = "nextorm-pgvector-reuse-id";

    private static readonly object Gate = new();

    // Volatile and only ever set to true once resolution has completed, so the lock-free fast
    // path can never observe a half-initialized state (tests run on many threads in parallel).
    private static volatile bool _resolved;
    private static PostgreSqlContainer? _container;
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

    /// <summary>The reason PostgreSQL is unavailable, or <c>null</c> when it is available.</summary>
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
                ?? throw new InvalidOperationException(_failure ?? "PostgreSQL is not available.");
        }
    }

    internal static NpgsqlConnection OpenExternalPostgres19()
    {
        const string reason = "Requires PostgreSQL 19.";
        // The default container is PostgreSQL 17. Never start it for an opt-in PG19 test.
        Assert.SkipUnless(IsExternallyConfigured, reason);
        var connection = new NpgsqlConnection(ConnectionString);
        try
        {
            connection.Open();
            Assert.SkipUnless(connection.PostgreSqlVersion.Major == 19, reason);
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    internal static PostgreSqlContainer CreateOwned() =>
        new PostgreSqlBuilder(DefaultImage)
            .WithReuse(false)
            .Build();

    internal static void InitializeVector(PostgreSqlContainer container)
    {
        using var connection = new NpgsqlConnection(container.GetConnectionString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "create extension if not exists vector;";
        command.ExecuteNonQuery();
    }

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

                var container = new PostgreSqlBuilder(DefaultImage)
                    .WithReuse(true)
                    .WithLabel(ReuseLabel, "nextorm-postgres")
                    .Build();

                container.StartAsync().GetAwaiter().GetResult();

                InitializeVector(container);

                _container = container;
                _connectionString = container.GetConnectionString();
            }
            catch (Exception exception)
            {
                _failure =
                    $"Could not start a PostgreSQL test container ({exception.Message}). " +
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
