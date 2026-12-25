using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresErrorOnNullLiveTests
{
    [Fact]
    public void ScalarFunctionPreservesTypedValuesAndRejectsSqlNull()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 19 endpoint.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Assert.SkipUnless(connection.PostgreSqlVersion.Major == 19, "Requires PostgreSQL 19.");
        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = """
                CREATE TEMP TABLE pg19_error_on_null_probe (id integer, amount integer, label text);
                INSERT INTO pg19_error_on_null_probe VALUES (1, 42, 'retained'), (2, NULL, NULL);
                """;
            setup.ExecuteNonQuery();
        }

        using var context = new Pg19Context(connection);
        var result = context.From<ProbeRow>().Where(row => row.Id == 1).Select(row => new
        {
            Amount = SqlFunctions.Postgres.error_on_null(row.Amount),
            Label = SqlFunctions.Postgres.error_on_null(row.Label)
        }).First();
        result.Amount.Should().Be(42);
        result.Label.Should().Be("retained");

        var nullQuery = context.From<ProbeRow>().Where(row => row.Id == 2)
            .Select(row => SqlFunctions.Postgres.error_on_null(row.Amount));
        FluentActions.Invoking(() => nullQuery.First()).Should().Throw<PostgresException>()
            .Which.SqlState.Should().Be("22004");
    }

    [Fact]
    public void RefusesOnPre19Dialect()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL endpoint.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Assert.SkipUnless(connection.PostgreSqlVersion.Major == 17, "Requires PostgreSQL 17.");
        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = """
                CREATE TEMP TABLE pg17_error_on_null_probe (id integer, amount integer);
                INSERT INTO pg17_error_on_null_probe VALUES (1, 42);
                """;
            setup.ExecuteNonQuery();
        }

        using var context = new PostgresDataContext(connection, new DataContextBuilder());
        var act = () => context.From<ProbeRow>().Select(row => SqlFunctions.Postgres.error_on_null(row.Amount)).ToList();

        FluentActions.Invoking(act).Should().Throw<NotSupportedException>()
            .WithMessage("*error_on_null requires a PostgreSQL dialect configured for version 19*");
    }

    private sealed class Pg19Context(NpgsqlConnection connection)
        : PostgresDataContext(connection, new DataContextBuilder(), new Version(19, 0));

    [SqlTable("pg19_error_on_null_probe")]
    public sealed class ProbeRow
    {
        public int Id { get; set; }
        public int? Amount { get; set; }
        public string? Label { get; set; }
    }
}
