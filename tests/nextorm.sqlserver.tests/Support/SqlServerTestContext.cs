using System.Linq.Expressions;
using NextORM.Core;

namespace NextORM.SqlServer.Tests;

/// <summary>
/// Builds a <see cref="SqlServerDataSession"/> for the SQL generation tests. These tests never open a
/// connection, so a placeholder connection string is enough. Tests that talk to a real server live
/// in NextORM.Integration.Tests, which starts a SQL Server Testcontainers instance (or uses the
/// server named by NEXTORM_SQLSERVER_CONNECTION).
/// </summary>
internal static class SqlServerTestContext
{
    private const string PlaceholderConnectionString =
        "Server=localhost,1433;Database=nextorm;User Id=sa;Password=nextorm!Passw0rd;TrustServerCertificate=True";

    public static IDataSession Create() =>
        new SqlServerDataSession(PlaceholderConnectionString, new DataSessionBuilder());

    public static IDataSession CreateQuoted() =>
        new SqlServerDataSession(PlaceholderConnectionString, new DataSessionBuilder().UseQuotedIdentifiers());

    public static IDataSession CreateUppercase() =>
        new SqlServerDataSession(PlaceholderConnectionString, new DataSessionBuilder().UseKeywordCase());

    public static SqlServerDataSession CreateSqlServer() =>
        new(PlaceholderConnectionString, new DataSessionBuilder());

    /// <summary>
    /// Creates a SQL Server context that exposes the <c>protected</c> CSV typed-column hook
    /// (<see cref="SqlServerDataSession.MapTypedColumnExpression"/>) so tests can inspect the mapped
    /// expression directly. The tests never open a connection.
    /// </summary>
    public static CsvHookSqlServerDataSession CreateCsvHook() =>
        new(PlaceholderConnectionString, new DataSessionBuilder());
}

/// <summary>
/// A <see cref="SqlServerDataSession"/> for tests that need the otherwise-<c>protected</c> CSV
/// typed-column hook; it re-exposes the hook publicly without widening the production surface.
/// </summary>
internal sealed class CsvHookSqlServerDataSession(string connectionString, DataSessionBuilder builder)
    : SqlServerDataSession(connectionString, builder)
{
    /// <summary>Re-exposes <see cref="SqlServerDataSession.MapTypedColumnExpression"/> to this test assembly.</summary>
    public new Expression MapTypedColumnExpression(SelectExpression column, Expression record, Type storageType)
        => base.MapTypedColumnExpression(column, record, storageType);
}
