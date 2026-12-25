using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresCasefoldLiveTests
{
    [Fact]
    public void Casefold_OnPg18_FoldsTextAndPreservesNull()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 18 endpoint.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Assert.SkipUnless(connection.PostgreSqlVersion.Major >= 18, "Requires PostgreSQL 18 or later.");
        using var context = new Pg18CasefoldContext(connection);
        var input = "NeXtORM 403";
        string? nullInput = null;
        var result = context.FromSql("select 1 as id")
            .Select(_ => new
            {
                Folded = SqlFunctions.Postgres.casefold(input),
                Null = SqlFunctions.Postgres.casefold(nullInput)
            }).First();

        result.Folded.Should().Be("nextorm 403");
        result.Null.Should().BeNull();
    }

    [Fact]
    public void Casefold_WithPg17Dialect_IsRefusedWithoutConnecting()
    {
        using var connection = new NpgsqlConnection();
        using var context = new Pg17CasefoldContext(connection);
        var act = () => context.FromSql("select 1 as id")
            .Select(_ => new { Value = SqlFunctions.Postgres.casefold("NeXtORM") }).First();

        act.Should().Throw<NotSupportedException>()
            .WithMessage("The casefold function is refused:*PostgreSQL 18*");
    }

    private sealed class Pg18CasefoldContext(NpgsqlConnection connection)
        : PostgresDataContext(connection, new DataContextBuilder(), new Version(18, 0));

    private sealed class Pg17CasefoldContext(NpgsqlConnection connection)
        : PostgresDataContext(connection, new DataContextBuilder(), new Version(17, 0));
}
