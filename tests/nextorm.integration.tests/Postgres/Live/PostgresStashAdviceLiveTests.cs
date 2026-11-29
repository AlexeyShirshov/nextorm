using System.Globalization;
using System.Text.RegularExpressions;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;
using Xunit;

namespace NextORM.Integration.Tests;

public sealed class PostgresStashAdviceLiveTests(ITestOutputHelper output)
{
    [Fact]
    public void Pg19_StashedAdviceAppliesOnNewPreparation()
    {
        var route = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(route)
            && Environment.GetEnvironmentVariable("NEXTORM_C05_STASH_TEST_INSTANCE") == "1",
            "Requires the separately authorized test-only PG19 stash instance.");
        var options = new NpgsqlConnectionStringBuilder(route) { Pooling = false };
        using var connection = new NpgsqlConnection(options.ConnectionString);
        connection.Open();
        connection.PostgreSqlVersion.Major.Should().Be(19);
        using var context = new PostgresDataContext(connection, new DataContextBuilder());

        Execute("CREATE TEMP TABLE c05_stash_probe (id integer PRIMARY KEY)");
        Execute("INSERT INTO c05_stash_probe SELECT generate_series(1, 10000)");
        Execute("ANALYZE c05_stash_probe");
        Execute("SET plan_cache_mode = force_generic_plan");
        Execute("SET pg_plan_advice.always_store_advice_details = on");
        Execute("SET pg_stash_advice.stash_name = ''");

        const string prepare = "PREPARE c05_stash_stmt AS SELECT p.id FROM c05_stash_probe p WHERE p.id = 42";
        const string explain = "EXPLAIN (ANALYZE, VERBOSE, COSTS OFF) EXECUTE c05_stash_stmt";
        Execute(prepare);
        var before = Plan("before stash", explain);
        before.Should().Contain("Index Only Scan");
        var match = Regex.Match(before, @"(?m)^\s*Query Identifier:\s*(-?\d+)\s*$");
        match.Success.Should().BeTrue();
        var queryId = long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);

        Execute("SELECT pg_create_advice_stash('nextorm_c05_stash_probe')");
        try
        {
            Execute($"SELECT pg_set_stashed_advice('nextorm_c05_stash_probe', {queryId.ToString(CultureInfo.InvariantCulture)}, 'SEQ_SCAN(p)')");
            Execute("SET pg_stash_advice.stash_name = 'nextorm_c05_stash_probe'");
            var retained = Plan("after stash selection, same PREPARE", explain);
            retained.Should().Contain("Index Only Scan");

            Execute("DEALLOCATE c05_stash_stmt");
            Execute(prepare);
            var replanned = Plan("after DEALLOCATE and new PREPARE", explain);
            replanned.Should().Contain("Seq Scan").And.Contain("SEQ_SCAN(p) /* matched */");
            replanned.Should().NotContain("/* failed */");
            using var result = context.ExecuteRaw("EXECUTE c05_stash_stmt");
            var values = result.Read<int>().ToArray();
            values.Should().Equal(42);
            output.WriteLine($"Query identifier {queryId}; executed result {values[0]}");
        }
        finally
        {
            Execute("SET pg_stash_advice.stash_name = ''");
            Execute("SELECT pg_drop_advice_stash('nextorm_c05_stash_probe')");
        }

        void Execute(string sql)
        {
            using var result = context.ExecuteRaw(sql);
        }

        string Plan(string label, string sql)
        {
            using var result = context.ExecuteRaw(sql);
            var plan = string.Join('\n', result.Read<string>());
            output.WriteLine($"{label}:\n{plan}");
            return plan;
        }
    }
}
