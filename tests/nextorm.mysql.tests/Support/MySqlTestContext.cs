using NextORM.Core;

namespace NextORM.MySql.Tests;

/// <summary>
/// Builds a <see cref="MySqlDataSession"/> for the SQL generation tests. These tests never open a
/// connection, so a placeholder connection string is enough.
/// </summary>
internal static class MySqlTestContext
{
    private const string PlaceholderConnectionString =
        "Server=localhost;Port=3306;Database=nextorm;User ID=nextorm;Password=nextorm";

    public static IDataSession Create() =>
        new MySqlDataSession(PlaceholderConnectionString, new DataSessionBuilder());

    public static IDataSession CreateQuoted() =>
        new MySqlDataSession(PlaceholderConnectionString, new DataSessionBuilder().UseQuotedIdentifiers());

    public static IDataSession CreateUppercase() =>
        new MySqlDataSession(PlaceholderConnectionString, new DataSessionBuilder().UseUppercaseKeywords());

    public static MySqlDataSession CreateMySql() =>
        new(PlaceholderConnectionString, new DataSessionBuilder());
}
