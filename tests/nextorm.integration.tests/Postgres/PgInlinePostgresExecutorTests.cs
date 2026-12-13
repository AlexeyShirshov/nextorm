using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

/// <summary>
/// Live proof of the first #461 slice: a parameterized Nextorm query planned neutrally against a
/// PostgreSQL context (whose placeholder connection string points at a server that does not
/// exist, so any ADO.NET/Npgsql execution would fail to connect) is executed by standalone
/// PgInline against an embedded PostgreSQL in this process and materialised into typed rows.
/// These cases open a real database, so they live in the integration lane, not in
/// `nextorm.postgres.tests` (which needs no database). PgInline allows one engine lifetime per
/// process (pginline#80), so every live case shares the single harness engine.
/// </summary>
public class PgInlinePostgresExecutorTests
{
    private const string PlannerPlaceholderConnectionString =
        "Host=localhost;Port=5432;Database=nextorm;Username=nextorm;Password=nextorm";

    private static IDataContext CreatePlannerContext()
        => new PostgresDataContext(PlannerPlaceholderConnectionString, new DataContextBuilder());

    [Fact]
    public void ToList_ParameterizedEntityQuery_ShouldReturnTypedRowDeterminedByTheParameter()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var id = 42;
        var name = "alpha";
        var query = ctx.From<PgInlineItem>().Where(x => x.Id == id && x.Name == name);

        var rows = harness.Executor.ToList<PgInlineItem>(ctx, query);

        rows.Should().ContainSingle().Which.Should().BeEquivalentTo(new PgInlineItem
        {
            Id = 42,
            Name = "alpha",
            Price = 12.5m,
            Active = true,
        });
    }

    [Fact]
    public void ToList_DifferentParameter_ShouldReturnTheOtherRowAndEmptyForNoMatch()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var beta = ctx.From<PgInlineItem>().Where(x => x.Id == 43);
        var missing = ctx.From<PgInlineItem>().Where(x => x.Id == 999);

        harness.Executor.ToList<PgInlineItem>(ctx, beta).Should().ContainSingle()
            .Which.Name.Should().Be("beta");
        harness.Executor.ToList<PgInlineItem>(ctx, missing).Should().BeEmpty();
    }

    [Fact]
    public void ToList_ScalarProjection_ShouldMaterialiseTheTypedScalar()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var query = ctx.From<PgInlineItem>().Where(x => x.Id == 43).Select(x => x.Price);

        var prices = harness.Executor.ToList(ctx, query);

        prices.Should().Equal(7.25m);
    }

    [Fact]
    public void Engine_ShouldRunInTheConsumerProcess()
    {
        var harness = PgInlineHarness.Shared;

        var backendPid = harness.Executor.Scalar<int>("select pg_backend_pid()");

        backendPid.Should().Be(Environment.ProcessId);
    }

    [Fact]
    public void ToList_WithNonPostgresContext_ShouldRefuseByName()
    {
        var harness = PgInlineHarness.Shared;
        using var sqlite = new SqliteDataContext("Data Source=:memory:;Pooling=False", new DataContextBuilder());
        var query = sqlite.From<PgInlineItem>().Where(x => x.Id == 42);

        var act = () => harness.Executor.ToList<PgInlineItem>(sqlite, query);

        act.Should().Throw<ArgumentException>()
            .WithMessage("*PostgreSQL*");
    }

    /// <summary>
    /// The one engine lifetime this test process is allowed (pginline#80): created once, seeded
    /// once, never disposed in-process. Every live case here is read-only, so sharing the seeded
    /// table between cases is sound; the temp data directory is reclaimed with the OS temp tree.
    /// </summary>
    private sealed class PgInlineHarness
    {
        private static readonly Lazy<PgInlineHarness> SharedLazy = new(
            () => new PgInlineHarness(),
            LazyThreadSafetyMode.ExecutionAndPublication);

        private PgInlineHarness()
        {
            DataDirectory = Path.Combine(Path.GetTempPath(), "nextorm-pginline-tests", Guid.NewGuid().ToString("N"));
            Executor = new PgInlinePostgresExecutor(DataDirectory);
            Executor.Execute(
                "create table pginline_items (id integer primary key, name text not null, price numeric not null, active boolean not null)");
            Executor.Execute(
                "insert into pginline_items (id, name, price, active) values " +
                "(42, 'alpha', 12.5, true), (43, 'beta', 7.25, false)");
        }

        public static PgInlineHarness Shared => SharedLazy.Value;

        public string DataDirectory { get; }

        public PgInlinePostgresExecutor Executor { get; }
    }

    [SqlTable("pginline_items")]
    private sealed class PgInlineItem
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string Name { get; set; } = string.Empty;

        [Column("price")]
        public decimal Price { get; set; }

        [Column("active")]
        public bool Active { get; set; }
    }
}
