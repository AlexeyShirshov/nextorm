using NextORM.Core;

namespace NextORM.Postgres.Tests;

/// <summary>
/// Builds a <see cref="PostgresDataSession"/> for the SQL generation tests. These tests never open a
/// connection, so a placeholder connection string is enough. Tests that talk to a real server live
/// in NextORM.Integration.Tests, which starts a PostgreSQL Testcontainers instance (or uses the
/// server named by NEXTORM_POSTGRES_CONNECTION).
/// </summary>
internal static class PostgresTestContext
{
    private const string PlaceholderConnectionString =
        "Host=localhost;Port=5432;Database=nextorm;Username=nextorm;Password=nextorm";

    public static IDataSession Create() =>
        new PostgresDataSession(PlaceholderConnectionString, new DataSessionBuilder());

    public static IDataSession CreateQuoted() =>
        new PostgresDataSession(PlaceholderConnectionString, new DataSessionBuilder().UseQuotedIdentifiers());

    public static IDataSession CreateUppercase() =>
        new PostgresDataSession(PlaceholderConnectionString, new DataSessionBuilder().UseKeywordCase());

    public static IDataSession CreateMultiline() =>
        new PostgresDataSession(PlaceholderConnectionString, new DataSessionBuilder().UseMultilineBatchSql());

    public static IDataSession CreateSnakeCaseQuoted() =>
        new PostgresDataSession(PlaceholderConnectionString, new DataSessionBuilder().UseNamingConvention(SnakeCaseNamingConvention.Instance).UseQuotedIdentifiers());

    public static PostgresDataSession CreatePostgres() =>
        new(PlaceholderConnectionString, new DataSessionBuilder());

    /// <summary>
    /// Creates a context that carries an entity-access interceptor, for the SQL-generation tests that
    /// must observe the authorization ordering without opening a connection (a denial is decided before
    /// any provider preparation or source enumeration).
    /// </summary>
    /// <param name="policy">The policy to register.</param>
    /// <returns>A context using the placeholder connection string.</returns>
    public static PostgresDataSession CreateWithInterceptor(IEntityAccessPolicy policy) =>
        new(PlaceholderConnectionString, new DataSessionBuilder().AddEntityAccessPolicy(policy));

    /// <summary>
    /// Creates a version-aware PostgreSQL context. <typeparamref name="TMarker"/> selects the concrete
    /// context type: the server version is immutable per concrete context type (the plan cache is keyed
    /// by the context type), so every distinct version needs a distinct marker type. Reusing one marker
    /// with two different versions throws <see cref="InvalidOperationException"/>, which is the
    /// production guard under test.
    /// </summary>
    /// <typeparam name="TMarker">A distinct marker type per versioned context.</typeparam>
    /// <param name="serverVersion">The PostgreSQL server version, or <see langword="null"/> for unset.</param>
    /// <returns>A version-aware PostgreSQL context.</returns>
    public static IDataSession CreateVersioned<TMarker>(Version? serverVersion) =>
        new VersionedPostgresContext<TMarker>(PlaceholderConnectionString, new DataSessionBuilder(), serverVersion);

    private sealed class VersionedPostgresContext<TMarker> : PostgresDataSession
    {
        public VersionedPostgresContext(string connectionString, DataSessionBuilder optionsBuilder, Version? serverVersion)
            : base(connectionString, optionsBuilder, serverVersion)
        {
        }
    }
}
