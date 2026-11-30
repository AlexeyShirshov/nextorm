using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;
using Xunit;

namespace NextORM.Integration.Tests;

public sealed class PostgresPlanAdviceLiveTests(ITestOutputHelper output)
{
    [Fact]
    public void Pg19_PlanAdviceAppliesAtPlanningAndDoesNotInvalidatePreparedSql()
    {
        var route = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
        var module = Environment.GetEnvironmentVariable("NEXTORM_C05_PLAN_ADVICE_MODULE");
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(route) && !string.IsNullOrWhiteSpace(module),
            "Requires the explicitly authorized external PG19 advice-module route.");
        ArgumentNullException.ThrowIfNull(module);
        var options = new NpgsqlConnectionStringBuilder(route) { Pooling = false };
        using var connection = new NpgsqlConnection(options.ConnectionString);
        connection.Open();
        connection.PostgreSqlVersion.Major.Should().Be(19);
        using var context = new PostgresDataContext(connection, new DataContextBuilder());

        Execute($"LOAD '{module.Replace("'", "''", StringComparison.Ordinal)}'");
        Execute("CREATE TEMP TABLE c05_advice_probe (id integer PRIMARY KEY)");
        Execute("INSERT INTO c05_advice_probe SELECT generate_series(1, 10000)");
        Execute("ANALYZE c05_advice_probe");
        Execute("SET plan_cache_mode = force_generic_plan");
        Execute("SET pg_plan_advice.always_store_advice_details = on");

        const string prepare = "PREPARE c05_advice_stmt(integer) AS SELECT p.id FROM c05_advice_probe p WHERE p.id = $1";
        const string explain = "EXPLAIN (ANALYZE, COSTS OFF) EXECUTE c05_advice_stmt(42)";
        Execute(prepare);
        var before = Plan(explain);
        before.Should().Contain("Index Only Scan");

        Execute("SET pg_plan_advice.advice = 'SEQ_SCAN(p)'");
        var retained = Plan(explain);
        retained.Should().Contain("Index Only Scan");

        Execute("DEALLOCATE c05_advice_stmt");
        Execute(prepare);
        var replanned = Plan(explain);
        replanned.Should().Contain("Seq Scan").And.Contain("SEQ_SCAN(p)").And.Contain("matched");
        using var value = context.ExecuteRaw("EXECUTE c05_advice_stmt(42)");
        value.Read<int>().Should().Equal(42);

        void Execute(string sql)
        {
            using var result = context.ExecuteRaw(sql);
        }

        string Plan(string sql)
        {
            using var result = context.ExecuteRaw(sql);
            var plan = string.Join('\n', result.Read<string>());
            output.WriteLine(plan);
            return plan;
        }
    }
}
