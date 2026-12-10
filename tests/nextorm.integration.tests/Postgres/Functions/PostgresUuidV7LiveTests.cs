using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresUuidV7LiveTests
{
    [Fact]
    public void UuidV7_OnPg18_ReturnsVersionSeven()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 18 endpoint.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Assert.SkipUnless(connection.PostgreSqlVersion.Major >= 18, "Requires PostgreSQL 18 or later.");
        using var context = new Pg18Context(connection);

        var result = context.FromSql("select 1 as id")
            .Select(_ => new { Value = SqlFunctions.Sql.uuidv7() })
            .First();

        result.Value.Should().NotBeNull();
        result.Value.GetValueOrDefault().Version.Should().Be(7);
    }

    private sealed class Pg18Context(NpgsqlConnection connection)
        : PostgresDataContext(connection, new DataContextBuilder(), new Version(18, 0));
}
