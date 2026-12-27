using NextORM.Core;

namespace NextORM.MariaDb.Tests;

/// <summary>
/// Builds a <see cref="MariaDbDataSession"/> for the SQL generation tests. These tests never open a
/// connection, so a placeholder connection string is enough.
/// </summary>
internal static class MariaDbTestContext
{
    private const string PlaceholderConnectionString =
        "Server=localhost;Port=3306;Database=nextorm;User ID=nextorm;Password=nextorm";

    public static IDataSession Create() =>
        new MariaDbDataSession(PlaceholderConnectionString, new DataSessionBuilder());

    /// <summary>
    /// Creates a context that records command executions, for the refusal tests: the capability gate must
    /// throw while the command is prepared, before any SQL reaches a connection.
    /// </summary>
    /// <param name="interceptor">The interceptor that counts executions.</param>
    /// <returns>A recording MariaDB context over the placeholder connection string.</returns>
    public static IDataSession Create(IQueryInterceptor interceptor) =>
        new MariaDbDataSession(PlaceholderConnectionString, new DataSessionBuilder().AddInterceptor(interceptor));

    public static IDataSession CreateQuoted() =>
        new MariaDbDataSession(PlaceholderConnectionString, new DataSessionBuilder().UseQuotedIdentifiers());

    public static IDataSession CreateUppercase() =>
        new MariaDbDataSession(PlaceholderConnectionString, new DataSessionBuilder().UseUppercaseKeywords());

    public static MariaDbDataSession CreateMariaDb() =>
        new(PlaceholderConnectionString, new DataSessionBuilder());

    /// <summary>
    /// Creates a version-aware MariaDB context. MariaDB has no per-context-type version guard, so the
    /// same concrete <see cref="MariaDbDataSession"/> type may be used with any version.
    /// </summary>
    /// <param name="serverVersion">The MariaDB server version, or <see langword="null"/> for unset.</param>
    /// <returns>A version-aware MariaDB context.</returns>
    public static IDataSession Create(Version? serverVersion) =>
        new MariaDbDataSession(PlaceholderConnectionString, new DataSessionBuilder(), serverVersion);

    /// <summary>Creates a version-aware <see cref="MariaDbDataSession"/> (no type guard applies).</summary>
    /// <param name="serverVersion">The MariaDB server version, or <see langword="null"/> for unset.</param>
    /// <returns>A version-aware MariaDB context.</returns>
    public static MariaDbDataSession CreateMariaDb(Version? serverVersion) =>
        new(PlaceholderConnectionString, new DataSessionBuilder(), serverVersion);
}
