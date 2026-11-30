using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresWindowNullTreatmentLiveTests
{
    [Fact]
    public void WindowNullTreatment_OnPg19_DistinguishesModesAndReusesQueries()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, "PostgreSQL is unavailable.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Assert.SkipUnless(connection.PostgreSqlVersion.Major == 19, "Requires PostgreSQL 19.");
        Seed(connection);
        using var ctx = new Pg19Context(connection);
        var e = ctx.From<D403WindowRow>();
        var inline = e.OrderBy(x => x.Id).Select(x => new
        {
            Legacy = SqlFunctions.Sql.lag(x.Value).Over(SqlFunctions.Sql.asc(() => x.Id)),
            Ignore = SqlFunctions.Sql.lag(x.Value).IgnoreNulls().Over(SqlFunctions.Sql.asc(() => x.Id)),
            Respect = SqlFunctions.Sql.lag(x.Value).RespectNulls().Over(SqlFunctions.Sql.asc(() => x.Id))
        });
        var named = e.Window("w", orderBy: [e.Asc(x => x.Id)]).OrderBy(x => x.Id).Select(x => new
        {
            First = SqlFunctions.Sql.first_value(x.Value).IgnoreNulls().Over("w"),
            Last = SqlFunctions.Sql.last_value(x.Value).IgnoreNulls().Over("w"),
            Nth = SqlFunctions.Sql.nth_value(x.Value, 2).IgnoreNulls().Over("w"),
            Lead = SqlFunctions.Sql.lead(x.Value).IgnoreNulls().Over("w")
        });
        var observed = inline.ToList();
        observed.Select(x => x.Legacy).Should().Equal(null, null, 10, null);
        observed.Select(x => x.Respect).Should().Equal(null, null, 10, null);
        observed.Select(x => x.Ignore).Should().Equal(null, null, 10, 10);
        var namedObserved = named.ToList();
        namedObserved.Select(x => x.First).Should().Equal(null, 10, 10, 10);
        namedObserved.Select(x => x.Last).Should().Equal(null, 10, 10, 30);
        namedObserved.Select(x => x.Nth).Should().Equal(null, null, null, 30);
        namedObserved.Select(x => x.Lead).Should().Equal(10, 30, 30, null);
        inline.ToList().Should().Equal(observed);
        named.ToList().Should().Equal(namedObserved);
    }

    [Fact]
    public void WindowNullTreatment_OnPg17_RefusesExplicitRequests()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, "PostgreSQL is unavailable.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Assert.SkipUnless(connection.PostgreSqlVersion.Major == 17, "Requires PostgreSQL 17.");
        Seed(connection);
        using var ctx = new Pg17Context(connection);
        var e = ctx.From<D403WindowRow>();
        var legacy = e.OrderBy(x => x.Id)
            .Select(x => SqlFunctions.Sql.lag(x.Value).Over(SqlFunctions.Sql.asc(() => x.Id)));
        legacy.ToList().Should().Equal(null, null, 10, null);
        var ignore = () => e.Select(x => SqlFunctions.Sql.lag(x.Value).IgnoreNulls()
            .Over(SqlFunctions.Sql.asc(() => x.Id))).ToList();
        var respect = () => e.Select(x => SqlFunctions.Sql.lag(x.Value).RespectNulls()
            .Over(SqlFunctions.Sql.asc(() => x.Id))).ToList();
        ignore.Should().Throw<NotSupportedException>().WithMessage("*PostgreSQL 19*");
        respect.Should().Throw<NotSupportedException>().WithMessage("*PostgreSQL 19*");
    }

    [Fact]
    public void WindowNullTreatment_OnPg19_InlineMatrix()
    {
        PostgresContainer.IsExternallyConfigured.Should().BeTrue("the PG19 test requires the private external endpoint");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        connection.PostgreSqlVersion.Should().Be(new Version(19, 0));
        Seed(connection);
        using var context = new Pg19Context(connection);
        var e = context.From<D403WindowRow>();
        var rows = e.OrderBy(x => x.Id).Select(x => new
        {
            LagDefault = SqlFunctions.Sql.lag(x.Value).Over(SqlFunctions.Sql.asc(() => x.Id)),
            LagIgnore = SqlFunctions.Sql.lag(x.Value).IgnoreNulls().Over(SqlFunctions.Sql.asc(() => x.Id)),
            LagRespect = SqlFunctions.Sql.lag(x.Value).RespectNulls().Over(SqlFunctions.Sql.asc(() => x.Id)),
            LeadDefault = SqlFunctions.Sql.lead(x.Value).Over(SqlFunctions.Sql.asc(() => x.Id)),
            LeadIgnore = SqlFunctions.Sql.lead(x.Value).IgnoreNulls().Over(SqlFunctions.Sql.asc(() => x.Id)),
            LeadRespect = SqlFunctions.Sql.lead(x.Value).RespectNulls().Over(SqlFunctions.Sql.asc(() => x.Id)),
            FirstDefault = SqlFunctions.Sql.first_value(x.Value).Over(SqlFunctions.Sql.asc(() => x.Id)),
            FirstIgnore = SqlFunctions.Sql.first_value(x.Value).IgnoreNulls().Over(SqlFunctions.Sql.asc(() => x.Id)),
            FirstRespect = SqlFunctions.Sql.first_value(x.Value).RespectNulls().Over(SqlFunctions.Sql.asc(() => x.Id)),
            LastDefault = SqlFunctions.Sql.last_value(x.Value).Over(SqlFunctions.Sql.asc(() => x.Id)),
            LastIgnore = SqlFunctions.Sql.last_value(x.Value).IgnoreNulls().Over(SqlFunctions.Sql.asc(() => x.Id)),
            LastRespect = SqlFunctions.Sql.last_value(x.Value).RespectNulls().Over(SqlFunctions.Sql.asc(() => x.Id)),
            NthDefault = SqlFunctions.Sql.nth_value(x.Value, 2).Over(SqlFunctions.Sql.asc(() => x.Id)),
            NthIgnore = SqlFunctions.Sql.nth_value(x.Value, 2).IgnoreNulls().Over(SqlFunctions.Sql.asc(() => x.Id)),
            NthRespect = SqlFunctions.Sql.nth_value(x.Value, 2).RespectNulls().Over(SqlFunctions.Sql.asc(() => x.Id)),
        }).ToList();

        rows.Select(x => x.LagDefault).Should().Equal(null, null, 10, null);
        rows.Select(x => x.LagIgnore).Should().Equal(null, null, 10, 10);
        rows.Select(x => x.LagRespect).Should().Equal(null, null, 10, null);
        rows.Select(x => x.LeadDefault).Should().Equal(10, null, 30, null);
        rows.Select(x => x.LeadIgnore).Should().Equal(10, 30, 30, null);
        rows.Select(x => x.LeadRespect).Should().Equal(10, null, 30, null);
        rows.Select(x => x.FirstDefault).Should().Equal(new int?[] { null, null, null, null });
        rows.Select(x => x.FirstIgnore).Should().Equal(null, 10, 10, 10);
        rows.Select(x => x.FirstRespect).Should().Equal(new int?[] { null, null, null, null });
        rows.Select(x => x.LastDefault).Should().Equal(null, 10, null, 30);
        rows.Select(x => x.LastIgnore).Should().Equal(null, 10, 10, 30);
        rows.Select(x => x.LastRespect).Should().Equal(null, 10, null, 30);
        rows.Select(x => x.NthDefault).Should().Equal(null, 10, 10, 10);
        rows.Select(x => x.NthIgnore).Should().Equal(null, null, null, 30);
        rows.Select(x => x.NthRespect).Should().Equal(null, 10, 10, 10);
    }

    [Fact]
    public void WindowNullTreatment_OnPg19_NamedMatrix()
    {
        PostgresContainer.IsExternallyConfigured.Should().BeTrue("the PG19 test requires the private external endpoint");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        connection.PostgreSqlVersion.Should().Be(new Version(19, 0));
        Seed(connection);
        using var context = new Pg19Context(connection);
        var e = context.From<D403WindowRow>();
        var rows = e.Window("w", orderBy: [e.Asc(x => x.Id)]).OrderBy(x => x.Id).Select(x => new
        {
            LagDefault = SqlFunctions.Sql.lag(x.Value).Over("w"),
            LagIgnore = SqlFunctions.Sql.lag(x.Value).IgnoreNulls().Over("w"),
            LagRespect = SqlFunctions.Sql.lag(x.Value).RespectNulls().Over("w"),
            LeadDefault = SqlFunctions.Sql.lead(x.Value).Over("w"),
            LeadIgnore = SqlFunctions.Sql.lead(x.Value).IgnoreNulls().Over("w"),
            LeadRespect = SqlFunctions.Sql.lead(x.Value).RespectNulls().Over("w"),
            FirstDefault = SqlFunctions.Sql.first_value(x.Value).Over("w"),
            FirstIgnore = SqlFunctions.Sql.first_value(x.Value).IgnoreNulls().Over("w"),
            FirstRespect = SqlFunctions.Sql.first_value(x.Value).RespectNulls().Over("w"),
            LastDefault = SqlFunctions.Sql.last_value(x.Value).Over("w"),
            LastIgnore = SqlFunctions.Sql.last_value(x.Value).IgnoreNulls().Over("w"),
            LastRespect = SqlFunctions.Sql.last_value(x.Value).RespectNulls().Over("w"),
            NthDefault = SqlFunctions.Sql.nth_value(x.Value, 2).Over("w"),
            NthIgnore = SqlFunctions.Sql.nth_value(x.Value, 2).IgnoreNulls().Over("w"),
            NthRespect = SqlFunctions.Sql.nth_value(x.Value, 2).RespectNulls().Over("w"),
        }).ToList();

        rows.Select(x => x.LagDefault).Should().Equal(null, null, 10, null);
        rows.Select(x => x.LagIgnore).Should().Equal(null, null, 10, 10);
        rows.Select(x => x.LagRespect).Should().Equal(null, null, 10, null);
        rows.Select(x => x.LeadDefault).Should().Equal(10, null, 30, null);
        rows.Select(x => x.LeadIgnore).Should().Equal(10, 30, 30, null);
        rows.Select(x => x.LeadRespect).Should().Equal(10, null, 30, null);
        rows.Select(x => x.FirstDefault).Should().Equal(new int?[] { null, null, null, null });
        rows.Select(x => x.FirstIgnore).Should().Equal(null, 10, 10, 10);
        rows.Select(x => x.FirstRespect).Should().Equal(new int?[] { null, null, null, null });
        rows.Select(x => x.LastDefault).Should().Equal(null, 10, null, 30);
        rows.Select(x => x.LastIgnore).Should().Equal(null, 10, 10, 30);
        rows.Select(x => x.LastRespect).Should().Equal(null, 10, null, 30);
        rows.Select(x => x.NthDefault).Should().Equal(null, 10, 10, 10);
        rows.Select(x => x.NthIgnore).Should().Equal(null, null, null, 30);
        rows.Select(x => x.NthRespect).Should().Equal(null, 10, 10, 10);
    }

    private static void Seed(NpgsqlConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            create temp table d403windowrow (id int not null, value int null);
            insert into d403windowrow values (1, null), (2, 10), (3, null), (4, 30);
            """;
        command.ExecuteNonQuery();
    }

    private sealed class Pg19Context(NpgsqlConnection connection) :
        PostgresDataContext(connection, new DataContextBuilder(), new Version(19, 0));

    private sealed class Pg17Context(NpgsqlConnection connection) :
        PostgresDataContext(connection, new DataContextBuilder(), new Version(17, 0));

    private sealed class D403WindowRow
    {
        public int Id { get; set; }
        public int? Value { get; set; }
    }
}
