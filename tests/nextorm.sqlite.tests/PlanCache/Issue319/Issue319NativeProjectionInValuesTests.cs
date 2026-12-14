using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

/// <summary>
/// Standard-preparation projection route and value-list membership (<c>in</c>/<c>Contains</c>):
/// the rendered statement follows the collection — its length and its content layout — so the
/// value-list shape is part of the prepared plan key. These tests pin that equal layouts reuse
/// one stored holder, different layouts (length, content replacement, inline versus captured)
/// prepare distinct plans, the ordinary path still answers the current collection, and a
/// value-free shape keeps its standard reuse.
/// </summary>
[Collection("DataContextCache clear")]
public sealed class Issue319NativeProjectionInValuesTests : IDisposable
{
    [Table("native_proj_row")]
    private sealed class NativeProjRow
    {
        public int Id { get; set; }
        public int Value { get; set; }
    }

    private readonly SqliteConnection _connection;
    private readonly SqliteDataContext _context;

    // Two entries, so a replacement has the same length and a different content.
    private readonly int[] _replaced = { 2, 4 };

    public Issue319NativeProjectionInValuesTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText = "create table native_proj_row (id integer primary key, value integer); " +
                                "insert into native_proj_row (id, value) values (1, 10), (2, 20), (3, 30), (4, 40), (5, 50);";
            setup.ExecuteNonQuery();
        }

        _context = new SqliteDataContext(_connection, new DataContextBuilder());
        DataContextCache.Clear();
        QueryPlanner.ResetCounters();
        QueryPlanStore.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    // Same call site per helper: every invocation hoists a fresh closure, which the standard IR
    // plan key serves by shape plus capture slots — for a value-free predicate.
    private List<int> Publishable(int id) => _context.From<NativeProjRow>()
        .Where(x => x.Id == id)
        .Select(x => x.Id)
        .ToList();

    private QueryCommand<int> PublishableCommand(int id) => _context.From<NativeProjRow>()
        .Where(x => x.Id == id)
        .Select(x => x.Id);

    // A captured collection: the expression shape carries the closure access, never the values.
    private List<int> InCaptured(int[] ids) => _context.From<NativeProjRow>()
        .Where(x => SqlFunctions.Sql.@in(x.Id, ids))
        .Select(x => x.Id)
        .ToList();

    private QueryCommand<int> InCommand(int[] ids) => _context.From<NativeProjRow>()
        .Where(x => SqlFunctions.Sql.@in(x.Id, ids))
        .Select(x => x.Id);

    private Task<List<int>> InCapturedAsync(int[] ids) => _context.From<NativeProjRow>()
        .Where(x => SqlFunctions.Sql.@in(x.Id, ids))
        .Select(x => x.Id)
        .ToListAsync();

    private List<int> ContainsCaptured(int[] ids) => _context.From<NativeProjRow>()
        .Where(x => ids.Contains(x.Id))
        .Select(x => x.Id)
        .ToList();

    private Task<List<int>> ContainsCapturedAsync(int[] ids) => _context.From<NativeProjRow>()
        .Where(x => ids.Contains(x.Id))
        .Select(x => x.Id)
        .ToListAsync();

    // Inline lists are part of the expression shape, but the rendered statement still follows the list.
    private List<int> InInline() => _context.From<NativeProjRow>()
        .Where(x => SqlFunctions.Sql.@in(x.Id, new[] { 1, 3 }))
        .Select(x => x.Id)
        .ToList();

    private Task<List<int>> InInlineAsync() => _context.From<NativeProjRow>()
        .Where(x => SqlFunctions.Sql.@in(x.Id, new[] { 1, 3 }))
        .Select(x => x.Id)
        .ToListAsync();

    private List<int> ContainsInline() => _context.From<NativeProjRow>()
        .Where(x => new[] { 2, 4 }.Contains(x.Id))
        .Select(x => x.Id)
        .ToList();

    // A value list nested inside a composed predicate keeps the C# semantics of both operands.
    private List<int> ComposedCaptured(int[] ids) => _context.From<NativeProjRow>()
        .Where(x => ids.Contains(x.Id) && x.Value > 20)
        .Select(x => x.Id)
        .ToList();

    /// <summary>Prepares a command through the standard cached route and returns its stored holder.</summary>
    private DbPreparedQueryCommand<T> PlanOf<T>(QueryCommand<T> command)
        => BoundQueryInvocation<T>.GetPlan(
            _context.GetPreparedQueryCommand(command, false, true, CancellationToken.None))!;

    // Independent oracle: the same predicate evaluated directly by the provider.
    private List<int> Oracle(params int[] ids)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "select id from native_proj_row where id in (" +
                              string.Join(", ", ids) + ") order by id";
        using var reader = command.ExecuteReader();
        var rows = new List<int>();
        while (reader.Read())
            rows.Add(reader.GetInt32(0));

        return rows;
    }

    [Fact]
    public void ValueListShapes_ShouldReuseOnlyEqualLayouts()
    {
        Publishable(2).Should().Equal(2);

        InInline().OrderBy(x => x).Should().Equal(1, 3);
        InCaptured(new[] { 2, 4 }).OrderBy(x => x).Should().Equal(2, 4);
        ContainsInline().OrderBy(x => x).Should().Equal(2, 4);
        ContainsCaptured(new[] { 1, 5 }).OrderBy(x => x).Should().Equal(1, 5);

        // Only the layout, not the current parameter values, identifies a plan.
        var first = InCommand(new[] { 2, 4 });
        var firstPlan = PlanOf(first);
        first.Prep!.WhereValueListShape.Should().NotBeNull("the value-list layout is folded into the plan key");

        PlanOf(InCommand(new[] { 2, 4 })).Should().BeSameAs(firstPlan,
            "the same length and content is the same plan");
        PlanOf(InCommand(new[] { 1, 5 })).Should().BeSameAs(firstPlan,
            "the same non-null layout accepts fresh element values");
        PlanOf(InCommand(new[] { 1, 2, 5 })).Should().NotBeSameAs(firstPlan,
            "a longer collection is a different plan");
    }

    [Fact]
    public async Task ValueListTerminals_ShouldAnswerTheCurrentCollectionAndMatchTheOrdinarySql()
    {
        InInline().OrderBy(x => x).Should().Equal(Oracle(1, 3));
        (await InInlineAsync()).OrderBy(x => x).Should().Equal(Oracle(1, 3));

        InCaptured(new[] { 1, 3 }).OrderBy(x => x).Should().Equal(Oracle(1, 3));
        InCaptured(_replaced).OrderBy(x => x).Should().Equal(Oracle(2, 4),
            "a replaced collection must supply its own values");
        InCaptured(new[] { 1, 2, 5 }).OrderBy(x => x).Should().Equal(Oracle(1, 2, 5),
            "a longer collection must re-key the plan");
        InCaptured([]).Should().BeEmpty("an empty list is an always-false predicate");

        (await InCapturedAsync(new[] { 3 })).OrderBy(x => x).Should().Equal(Oracle(3));
        (await InCapturedAsync(_replaced)).OrderBy(x => x).Should().Equal(Oracle(2, 4));

        ContainsInline().OrderBy(x => x).Should().Equal(Oracle(2, 4));
        ContainsCaptured(new[] { 2, 5 }).OrderBy(x => x).Should().Equal(Oracle(2, 5));
        (await ContainsCapturedAsync(new[] { 1, 3 })).OrderBy(x => x).Should().Equal(Oracle(1, 3));

        ComposedCaptured(new[] { 1, 3, 4 }).OrderBy(x => x).Should().Equal(Oracle(3, 4),
            "a composed value-list predicate keeps C# semantics");

        var oneThree = PlanOf(InCommand(new[] { 1, 3 }));
        PlanOf(InCommand(_replaced)).Should().BeSameAs(oneThree,
            "the replacement has the same layout");
        PlanOf(InCommand(new[] { 1, 2, 5 })).Should().NotBeSameAs(oneThree,
            "a longer collection re-keys the plan");
        PlanOf(InCommand(new[] { 1, 3 })).Should().BeSameAs(oneThree,
            "the same layout still resolves to the same holder");
    }

    [Fact]
    public void PublishableProjection_ShouldReuseTheStandardPreparedPlan()
    {
        Publishable(2).Should().Equal(2);

        QueryPlanner.ResetCounters();
        Publishable(5).Should().Equal(new[] { 5 }, "the bound value is the current one");
        QueryPlanner.PreparedSlotBinds.Should().Be(1,
            "the value-agnostic shape is served from the stored plan, bound per call");
        QueryPlanner.PreparedSlotRejects.Should().Be(0);

        var plan = PlanOf(PublishableCommand(2));
        PlanOf(PublishableCommand(5)).Should().BeSameAs(plan,
            "two fresh closures of one shape share the stored holder");
    }

    [Fact]
    public void PreparedValueListCommand_ShouldReuseOnlyForEqualLayout()
    {
        var command = _context.From<NativeProjRow>()
            .Where(x => SqlFunctions.Sql.@in(x.Id, new[] { 2, 5 }))
            .Select(x => x.Id);

        var plan = PlanOf(command);
        command.ToList().OrderBy(x => x).Should().Equal(2, 5);

        command.Prep!.Analysis.Should().NotBeNull("standard preparation analyses the command");
        command.Prep!.WhereValueListShape.Should().NotBeNull("the inline layout is folded into the plan key");

        PlanOf(_context.From<NativeProjRow>()
            .Where(x => SqlFunctions.Sql.@in(x.Id, new[] { 2, 5 }))
            .Select(x => x.Id)).Should().BeSameAs(plan, "an equal inline layout reuses the holder");
        PlanOf(InCommand(new[] { 2, 4 })).Should().NotBeSameAs(plan,
            "a different layout prepares its own plan");
    }

    // An EMPTY inline scalar list in the projection renders no parameters and carries no captures,
    // so the standard route reuses it like any value-free shape. The value-list queries run first
    // so a sticky layout mode would surface here.
    private List<bool> InlineProjectionList() => _context.From<NativeProjRow>()
        .Select(x => new int[] { }.Contains(x.Id))
        .ToList();

    [Fact]
    public void PublishableInlineProjectionList_ShouldReuseTheStandardPreparedPlan()
    {
        InCaptured(new[] { 1, 3 }).OrderBy(x => x).Should().Equal(1, 3);
        InInline().OrderBy(x => x).Should().Equal(1, 3);

        InlineProjectionList().Should().HaveCount(5).And.OnlyContain(isMatch => !isMatch);
        InlineProjectionList().Should().HaveCount(5).And.OnlyContain(isMatch => !isMatch);

        var command = _context.From<NativeProjRow>()
            .Select(x => new int[] { }.Contains(x.Id));
        var plan = PlanOf(command);
        command.Prep!.Analysis!.Captures.Should().BeEmpty(
            "an inline projection list carries no captures, so the shape stays reuseable");

        var second = _context.From<NativeProjRow>()
            .Select(x => new int[] { }.Contains(x.Id));
        PlanOf(second).Should().BeSameAs(plan, "the second preparation reuses the stored holder");
    }
}
