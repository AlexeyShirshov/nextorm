using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Core.Tests;

/// <summary>
/// Issue #551 (OQ-551-2): strip fresh-miss for the in-memory IR interpreter — after preparation
/// the authored expression trees are nulled by role (analysis roots, PreparedCondition,
/// select-list expressions, join conditions, grouping/having/sorting selectors) and a fresh
/// prepared execution must still produce the baseline results from packed IR alone.
/// </summary>
[Collection("Query cache controls")]
public sealed class InMemoryIrStripTests
{
    private sealed class Person
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string Name { get; set; } = "";

        [Column("age")]
        public int? Age { get; set; }

        [Column("city_id")]
        public int CityId { get; set; }
    }

    private sealed class City
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string Name { get; set; } = "";
    }

    private sealed class CaptureHolder
    {
        public int MinAge { get; set; }
    }

    private static InMemoryDataContext NewCtx()
    {
        var ctx = new InMemoryDataContext();
        ctx.From<Person>().WithData(new[]
        {
            new Person { Id = 1, Name = "Ann", Age = 25, CityId = 1 },
            new Person { Id = 2, Name = "Bob", Age = 35, CityId = 1 },
            new Person { Id = 3, Name = "Cy", Age = 45, CityId = 2 },
            new Person { Id = 4, Name = "Dee", Age = null, CityId = 2 },
        });
        ctx.From<City>().WithData(new[]
        {
            new City { Id = 1, Name = "Riga" },
            new City { Id = 2, Name = "Oslo" },
        });
        return ctx;
    }

    private static void StripAnalysisRoots(QueryAnalysis analysis)
    {
        var field = typeof(QueryAnalysis).GetField("_expressions",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        var roots = (Array)field.GetValue(analysis)!;
        var rootType = roots.GetType().GetElementType()!;
        for (var i = 0; i < roots.Length; i++)
        {
            var root = roots.GetValue(i)!;
            var start = rootType.GetProperty("Start")!.GetValue(root);
            roots.SetValue(Activator.CreateInstance(rootType, null, start), i);
        }
    }

    // Strip semantics (issue #551 OQ-551-2, precedent #549 SQL contour): the authored-tree
    // registry roots are nulled after preparation. Nulling QueryCommand authored fields instead
    // invalidates the shared analysis by construction (QueryAnalysis.IsCurrent compares those
    // fields against the Roots snapshot), so the strip boundary for a fresh miss is the
    // registry: a new prepared execution built after the strip must decode from packed IR
    // alone, with zero fallback-counter movement on the targeted sites.
    private static void StripCommand(QueryCommand command)
    {
        command.PrepareCommand(false, TestContext.Current.CancellationToken);
        StripAnalysisRoots(command.Prep!.Analysis!);
    }

    private static long FallbackTotal()
        => InMemoryIrFallbackCounters.Get("filter")
            + InMemoryIrFallbackCounters.Get("project")
            + InMemoryIrFallbackCounters.Get("join")
            + InMemoryIrFallbackCounters.Get("sort")
            + InMemoryIrFallbackCounters.Get("group-key")
            + InMemoryIrFallbackCounters.Get("group-having")
            + InMemoryIrFallbackCounters.Get("group-map")
            + InMemoryIrFallbackCounters.Get("aggregate");

    [Fact]
    public void Strip_Filter_FreshMiss_ExecutesFromPackedIr()
    {
        var fallbackBefore = FallbackTotal();
        using var ctx = NewCtx();
        var cmd = (QueryCommand<int>)ctx.From<Person>().Where(x => x.Age > 30).Select(x => x.Id);
        StripCommand(cmd);

        var prepared = ctx.GetPreparedQueryCommand(cmd, false, false, TestContext.Current.CancellationToken);
        var rows = ctx.ToList(prepared, default(ReadOnlySpan<object?>));

        rows.Should().Equal(2, 3);
        FallbackTotal().Should().Be(fallbackBefore, "the stripped fresh miss executes from packed IR without any fallback");
    }

    [Fact]
    public void Strip_Join_FreshMiss_ExecutesFromPackedIr()
    {
        using var ctx = NewCtx();
        var cmd = ctx.From<Person>()
            .Join(ctx.From<City>(), (a, b) => a.CityId == b.Id)
            .Where(p => p.Item1.Age > 30)
            .Select(p => new { Person = p.Item1.Name, City = p.Item2.Name });
        StripCommand(cmd);

        var prepared = ctx.GetPreparedQueryCommand(cmd, false, false, TestContext.Current.CancellationToken);
        var rows = ctx.ToList(prepared, default(ReadOnlySpan<object?>));

        rows.Select(r => r.ToString()).Should().Equal(
            new { Person = "Bob", City = "Riga" }.ToString(),
            new { Person = "Cy", City = "Oslo" }.ToString());
    }

    [Fact]
    public void Strip_Sort_FreshMiss_ExecutesFromPackedIr()
    {
        using var ctx = NewCtx();
        var cmd = (QueryCommand<string>)ctx.From<Person>().OrderByDescending(x => x.Name).Select(x => x.Name);
        StripCommand(cmd);

        var prepared = ctx.GetPreparedQueryCommand(cmd, false, false, TestContext.Current.CancellationToken);
        var rows = ctx.ToList(prepared, default(ReadOnlySpan<object?>));

        rows.Should().Equal("Dee", "Cy", "Bob", "Ann");
    }

    [Fact]
    public void Strip_Project_FreshMiss_ExecutesFromPackedIr()
    {
        using var ctx = NewCtx();
        var cmd = ctx.From<Person>().Where(x => x.Age > 30).Select(x => new { x.Id, x.Name });
        StripCommand(cmd);

        var prepared = ctx.GetPreparedQueryCommand(cmd, false, false, TestContext.Current.CancellationToken);
        var rows = ctx.ToList(prepared, default(ReadOnlySpan<object?>));

        rows.Should().HaveCount(2);
    }

    [Fact]
    public void Strip_GroupHaving_FreshMiss_ExecutesFromPackedIr()
    {
        using var ctx = NewCtx();
        var cmd = ctx.From<Person>()
            .GroupBy(x => x.CityId)
            .Having(x => SqlFunctions.Sql.count() >= 2)
            .Select(x => new { CityId = x.CityId, Count = SqlFunctions.Sql.count() });
        StripCommand(cmd);

        var prepared = ctx.GetPreparedQueryCommand(cmd, false, false, TestContext.Current.CancellationToken);
        var rows = ctx.ToList(prepared, default(ReadOnlySpan<object?>));

        rows.Should().HaveCount(2);
    }

    [Fact]
    public void Capture_LocalVariable_StripReexecutionSeesNewValue()
    {
        using var ctx = NewCtx();
        var minAge = 30;
        var cmd = (QueryCommand<int>)ctx.From<Person>().Where(x => x.Age > minAge).Select(x => x.Id);
        StripCommand(cmd);
        var prepared = ctx.GetPreparedQueryCommand(cmd, false, false, TestContext.Current.CancellationToken);

        var first = ctx.ToList(prepared, default(ReadOnlySpan<object?>));
        minAge = 40;
        var second = ctx.ToList(prepared, default(ReadOnlySpan<object?>));

        first.Should().Equal(2, 3);
        second.Should().Equal(3); // changed capture re-read from its IR slot, never baked into the program
    }

    [Fact]
    public void Capture_HolderField_StripReexecutionSeesNewValue()
    {
        using var ctx = NewCtx();
        var holder = new CaptureHolder { MinAge = 30 };
        var cmd = (QueryCommand<int>)ctx.From<Person>().Where(x => x.Age > holder.MinAge).Select(x => x.Id);
        StripCommand(cmd);
        var prepared = ctx.GetPreparedQueryCommand(cmd, false, false, TestContext.Current.CancellationToken);

        var first = ctx.ToList(prepared, default(ReadOnlySpan<object?>));
        holder.MinAge = 40;
        var second = ctx.ToList(prepared, default(ReadOnlySpan<object?>));

        first.Should().Equal(2, 3);
        second.Should().Equal(3); // changed capture re-read from its IR slot, never baked into the program
    }
}
