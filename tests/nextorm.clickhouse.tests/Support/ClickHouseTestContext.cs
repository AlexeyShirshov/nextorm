using NextORM.Core;

namespace NextORM.ClickHouse.Tests;

/// <summary>
/// Builds a <see cref="ClickHouseDataSession"/> for the SQL generation tests. These tests never open a
/// connection, so a placeholder connection string is enough.
/// </summary>
internal static class ClickHouseTestContext
{
    private const string PlaceholderConnectionString =
        "Host=localhost;Port=8123;Username=default;Password=nextorm;Database=nextorm";

    public static IDataSession Create() =>
        new ClickHouseDataSession(PlaceholderConnectionString, new DataSessionBuilder());

    public static IDataSession CreateQuoted() =>
        new ClickHouseDataSession(PlaceholderConnectionString, new DataSessionBuilder().UseQuotedIdentifiers());

    public static IDataSession CreateUppercase() =>
        new ClickHouseDataSession(PlaceholderConnectionString, new DataSessionBuilder().UseUppercaseKeywords());

    public static ClickHouseDataSession CreateClickHouse() =>
        new(PlaceholderConnectionString, new DataSessionBuilder());
}
