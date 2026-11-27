using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresWindowPlanReuseLiveTests
{
    [Fact]
    public void Pg19_WindowPlanReuse_PreservesEachNullTreatment()
    {
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        connection.PostgreSqlVersion.Major.Should().Be(19);
        using (var seed = connection.CreateCommand())
        {
            seed.CommandText = """
                create temp table windowreuserow (id int not null, value int null);
                insert into windowreuserow values (1, null), (2, 10), (3, null), (4, 30);
                """;
            seed.ExecuteNonQuery();
        }

        using var context = new Pg19Context(connection);
        var rows = context.From<WindowReuseRow>().OrderBy(x => x.Id);
        var legacy = Verify(rows.Select(x => SqlFunctions.Sql.lag(x.Value).Over(SqlFunctions.Sql.asc(() => x.Id))),
            @"(?i)\blag\s*\([^)]*\)\s+over\b", [null, null, 10, null]);
        var ignore = Verify(rows.Select(x => SqlFunctions.Sql.lag(x.Value).IgnoreNulls().Over(SqlFunctions.Sql.asc(() => x.Id))),
            @"(?i)\blag\s*\([^)]*\)\s+ignore\s+nulls\s+over\b", [null, null, 10, 10]);
        var respect = Verify(rows.Select(x => SqlFunctions.Sql.lag(x.Value).RespectNulls().Over(SqlFunctions.Sql.asc(() => x.Id))),
            @"(?i)\blag\s*\([^)]*\)\s+respect\s+nulls\s+over\b", [null, null, 10, null]);

        legacy.Should().NotBeSameAs(ignore).And.NotBeSameAs(respect);
        ignore.Should().NotBeSameAs(respect);

        DbPreparedQueryCommand<int?> Verify(QueryCommand<int?> query, string sqlPattern, int?[] expected)
        {
            var planner = (IQueryPlanner)context;
            var token = TestContext.Current.CancellationToken;
            var cold = (DbPreparedQueryCommand<int?>)planner.GetPreparedQueryCommand(query,
                createEnumerator: false, storeInCache: true, token);
            var coldSql = cold.CommandText;
            coldSql.Should().MatchRegex(sqlPattern);
            context.ToList(cold, []).Should().Equal(expected);

            var warm = (DbPreparedQueryCommand<int?>)planner.GetPreparedQueryCommand(query,
                createEnumerator: false, storeInCache: true, token);
            warm.Should().BeSameAs(cold);
            warm.CommandText.Should().Be(coldSql);
            context.ToList(warm, []).Should().Equal(expected);
            return warm;
        }
    }

    private sealed class Pg19Context(NpgsqlConnection connection) :
        PostgresDataContext(connection, new DataContextBuilder(), new Version(19, 0));

    private sealed class WindowReuseRow
    {
        public int Id { get; set; }
        public int? Value { get; set; }
    }
}
