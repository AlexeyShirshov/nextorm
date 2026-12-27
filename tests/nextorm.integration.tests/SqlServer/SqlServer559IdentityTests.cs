using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.SqlServer;
using Xunit;

namespace NextORM.Integration.Tests;

// #559 B-02 B02-LIVE-IDENTITY-sqlserver: identity-function scalar entry on live SQL
// Server through the canonical planner route (miss publish, hit lookup).
#pragma warning disable xUnit1051

public sealed class SqlServer559IdentityTests : IDisposable
{
    [Table("b559_ms")]
    private sealed class Row
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public string? Name { get; set; }
    }

    private readonly SqlServerDataContext _context;

    public SqlServer559IdentityTests()
    {
        var route = Environment.GetEnvironmentVariable("NEXTORM_SQLSERVER_CONNECTION");
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(route),
            "Requires the external NEXTORM_SQLSERVER_CONNECTION route.");
        _context = new SqlServerDataContext(route, new DataContextBuilder());
        ExecuteSetup("if object_id('b559_ms') is not null drop table b559_ms");
        ExecuteSetup("create table b559_ms (id int identity(1,1) primary key, value int, name nvarchar(100))");
        ExecuteSetup("insert into b559_ms (value, name) values (10, 'a'), (20, 'b')");
        QueryPlanStore.Clear();
        _context.PurgeQueryCache();
        MapperCache.Clear();
    }

    public void Dispose()
    {
        ExecuteSetup("if object_id('b559_ms') is not null drop table b559_ms");
        _context.Dispose();
    }

    private void ExecuteSetup(string sql)
    {
        using var result = _context.ExecuteRaw(sql);
    }

    [Fact]
    public void IdentityFunctionInsert_MissPublishThenHitLookup()
    {
        var events = new List<QueryIrDiagnostics.Stage>();
        using var scope = QueryIrDiagnostics.Observe(e => events.Add(e.Stage));

        var key1 = _context.CreateInsertBuilder<Row>()
            .Value(x => x.Value, 60)
            .Value(x => x.Name, "generated-559-ms")
            .ReturningIdentity<long>()
            .Single();
        var missStages = events.ToArray();
        events.Clear();

        var key2 = _context.CreateInsertBuilder<Row>()
            .Value(x => x.Value, 70)
            .Value(x => x.Name, "generated-559-ms-2")
            .ReturningIdentity<long>()
            .Single();
        var hitStages = events.ToArray();

        key1.Should().BeGreaterThan(2);
        key2.Should().BeGreaterThan(key1, "each insert advances the identity sequence");
        missStages.Count(s => s == QueryIrDiagnostics.Stage.PlanLookup).Should().Be(1,
            "the first identity read performs the canonical lookup");
        missStages.Count(s => s == QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1,
            "the first identity preparation publishes the canonical artifact");
        missStages.Count(s => s == QueryIrDiagnostics.Stage.ExecutionStarted).Should().BeGreaterThanOrEqualTo(1);
        hitStages.Count(s => s == QueryIrDiagnostics.Stage.PlanLookup).Should().Be(1,
            "the second same-shape identity read hits the canonical artifact");
        hitStages.Count(s => s == QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);

        _context.From<Row>().Where(x => x.Id == key1).Single().Name.Should().Be("generated-559-ms");
    }
}
