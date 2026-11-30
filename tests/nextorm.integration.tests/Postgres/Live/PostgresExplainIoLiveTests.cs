using System.Text.Json;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresExplainIoLiveTests
{
    [Fact]
    public void ExecuteRawReturnsAnAnalyzedPostgres19PlanWithIoEnabled()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 19 endpoint.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Assert.SkipUnless(connection.PostgreSqlVersion.Major == 19, "Requires PostgreSQL 19.");
        using var context = new PostgresDataContext(connection, new DataContextBuilder());
        using var result = context.ExecuteRaw("EXPLAIN (ANALYZE, IO, FORMAT JSON) SELECT 42");
        var rows = result.Read<string>();
        rows.Should().ContainSingle();

        using var json = JsonDocument.Parse(rows[0]);
        var plan = json.RootElement[0].GetProperty("Plan");
        plan.GetProperty("Actual Rows").GetDecimal().Should().Be(1m);
        plan.GetProperty("Actual Loops").GetDecimal().Should().Be(1m);
    }
}
