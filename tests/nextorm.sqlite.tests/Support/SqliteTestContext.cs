using NextORM.Core;

namespace NextORM.Sqlite.Tests;

internal static class SqliteTestContext
{
    private const string PlaceholderConnectionString = "Data Source=:memory:";

    public static IDataSession Create() =>
        new SqliteDataSession(PlaceholderConnectionString, new DataSessionBuilder());

    public static IDataSession CreateQuoted() =>
        new SqliteDataSession(PlaceholderConnectionString, new DataSessionBuilder().UseQuotedIdentifiers());

    public static IDataSession CreateUppercase() =>
        new SqliteDataSession(PlaceholderConnectionString, new DataSessionBuilder().UseKeywordCase());

    public static IDataSession CreateUppercaseQuoted() =>
        new SqliteDataSession(PlaceholderConnectionString, new DataSessionBuilder().UseKeywordCase().UseQuotedIdentifiers());

    public static IDataSession CreateSnakeCase() =>
        new SqliteDataSession(PlaceholderConnectionString, new DataSessionBuilder().UseNamingConvention(SnakeCaseNamingConvention.Instance));

    public static IDataSession CreateSnakeCaseQuoted() =>
        new SqliteDataSession(PlaceholderConnectionString, new DataSessionBuilder().UseNamingConvention(SnakeCaseNamingConvention.Instance).UseQuotedIdentifiers());

    public static SqliteDataSession CreateSqlite() =>
        new(PlaceholderConnectionString, new DataSessionBuilder());
}
