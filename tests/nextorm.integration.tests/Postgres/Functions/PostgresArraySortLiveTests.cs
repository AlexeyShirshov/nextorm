using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresArraySortLiveTests
{
    [Fact]
    public void ArraySort_OnPg18_SortsIntegersAndPreservesDuplicates()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 18 endpoint.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Assert.SkipUnless(connection.PostgreSqlVersion.Major >= 18, "Requires PostgreSQL 18 or later.");
        using var context = new Pg18Context(connection);
        var values = new[] { 3, -1, 3, 0 };

        var result = context.FromSql("select 1 as id")
            .Select(_ => new { Value = SqlFunctions.Postgres.array_sort(values) })
            .First();

        result.Value.Should().Equal(-1, 0, 3, 3);
    }

    private sealed class Pg18Context(NpgsqlConnection connection)
        : PostgresDataContext(connection, new DataContextBuilder(), new Version(18, 0));
}
