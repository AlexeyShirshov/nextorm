using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.MySql;
using Xunit;

namespace NextORM.Integration.Tests;

// #559 B-02 B02-LIVE-IDENTITY-mysql: LAST_INSERT_ID scalar entry on live MySQL through
// the canonical planner route (miss publish, hit lookup).
#pragma warning disable xUnit1051

public sealed class MySql559IdentityTests : IDisposable
{
    [Table("b559_my")]
    private sealed class Row
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public string? Name { get; set; }
    }

    private readonly MySqlDataContext _context;

    public MySql559IdentityTests()
    {
        var route = Environment.GetEnvironmentVariable("NEXTORM_MYSQL_CONNECTION");
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(route),
            "Requires the external NEXTORM_MYSQL_CONNECTION route.");
        _context = new MySqlDataContext(route, new DataContextBuilder());
        ExecuteSetup("drop table if exists b559_my");
        ExecuteSetup("create table b559_my (id int auto_increment primary key, value int, name text)");
        ExecuteSetup("insert into b559_my (value, name) values (10, 'a'), (20, 'b')");
        QueryPlanStore.Clear();
        _context.PurgeQueryCache();
        MapperCache.Clear();
    }

    public void Dispose()
    {
        ExecuteSetup("drop table if exists b559_my");
        _context.Dispose();
    }

    private void ExecuteSetup(string sql)
    {
        using var result = _context.ExecuteRaw(sql);
    }

    // MySQL mutation rendering inlines string literals (_utf8mb4 X'…'), so the rendered
    // identity statement text carries the Name value: a different Name is a different
    // canonical cell (miss+publish per distinct text), the same Name hits. Parameters
    // (Value) stay placeholders and bind current values on the hit.
    [Fact]
    public void IdentityFunctionInsert_MissPublishThenHitLookup()
    {
        var events = new List<QueryIrDiagnostics.Stage>();
        using var scope = QueryIrDiagnostics.Observe(e => events.Add(e.Stage));

        var key1 = _context.CreateInsertBuilder<Row>()
            .Value(x => x.Value, 60)
            .Value(x => x.Name, "generated-559-my")
            .ReturningIdentity<long>()
            .Single();
        var missStages = events.ToArray();
        events.Clear();

        var key2 = _context.CreateInsertBuilder<Row>()
            .Value(x => x.Value, 70)
            .Value(x => x.Name, "generated-559-my")
            .ReturningIdentity<long>()
            .Single();
        var hitStages = events.ToArray();

        key1.Should().BeGreaterThan(2);
        key2.Should().BeGreaterThan(key1, "each insert advances the auto-increment sequence");
        missStages.Count(s => s == QueryIrDiagnostics.Stage.PlanLookup).Should().Be(1,
            "the LAST_INSERT_ID read performs the canonical lookup");
        missStages.Count(s => s == QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1,
            "the first identity preparation publishes the canonical artifact");
        missStages.Count(s => s == QueryIrDiagnostics.Stage.ExecutionStarted).Should().BeGreaterThanOrEqualTo(1);
        hitStages.Count(s => s == QueryIrDiagnostics.Stage.PlanLookup).Should().Be(1,
            "the second same-shape identity read hits the canonical artifact");
        hitStages.Count(s => s == QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);

        _context.From<Row>().Where(x => x.Id == key1).Single().Name.Should().Be("generated-559-my");
    }
}
