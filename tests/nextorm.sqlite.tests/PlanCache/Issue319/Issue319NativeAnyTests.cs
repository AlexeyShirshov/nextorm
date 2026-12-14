using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

/// <summary>
/// Standard-preparation <c>Any</c> route: the terminal prepares the fresh command, analyses it
/// once (<c>Prep.Analysis</c> carries the IR shape, the capture slots and the closure handles),
/// resolves the plan key and reuses the stored holder, binding the current closure values from
/// the analysis handles. These tests run against a real SQLite database, so a stale binding
/// shows up as a wrong answer rather than as an allocation number.
/// </summary>
[Collection("DataContextCache clear")]
public sealed class Issue319NativeAnyTests : IDisposable
{
    [Table("native_any_row")]
    private sealed class NativeAnyRow
    {
        public int Id { get; set; }
    }

    private sealed class ValueSource
    {
        public int Id;
        public int Reads;

        public int IdValue
        {
            get
            {
                Reads++;
                return Id;
            }
        }
    }

    private readonly SqliteConnection _connection;
    private readonly SqliteDataContext _context;

    public Issue319NativeAnyTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText = "create table native_any_row (id integer primary key); " +
                                "insert into native_any_row (id) values (1), (2), (3);";
            setup.ExecuteNonQuery();
        }

        _context = new SqliteDataContext(_connection, new DataContextBuilder());
        QueryPlanStore.Clear();
        QueryPlanner.ResetCounters();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    // The same call site, so every invocation hoists a fresh display class: exactly the shape the
    // standard IR plan key serves by shape plus capture slots, bound per call.
    private Task<bool> AnyAsync(int id) => _context.From<NativeAnyRow>().Where(x => x.Id == id).AnyAsync();

    private QueryCommand<int> IdQuery(int id) => _context.From<NativeAnyRow>().Where(x => x.Id == id).Select(x => x.Id);

    private QueryCommand<int> GreaterQuery(int id) => _context.From<NativeAnyRow>().Where(x => x.Id > id).Select(x => x.Id);

    /// <summary>Prepares a command through the standard cached route and returns its stored holder.</summary>
    private DbPreparedQueryCommand<int> PlanOf(QueryCommand<int> command)
        => BoundQueryInvocation<int>.GetPlan(
            _context.GetPreparedQueryCommand(command, false, true, CancellationToken.None))!;

    [Fact]
    public async Task Any_FreshClosurePerCall_ShouldReuseThePreparedPlanAndBindTheCurrentValue()
    {
        (await AnyAsync(2)).Should().BeTrue();

        QueryPlanner.ResetCounters();
        (await AnyAsync(3)).Should().BeTrue();
        QueryPlanner.PreparedSlotBinds.Should().Be(1,
            "the hit binds the current closure value from the fresh analysis handles");
        QueryPlanner.PreparedSlotRejects.Should().Be(0);

        (await AnyAsync(999)).Should().BeFalse("the bound value is the current one, not the published one");
    }

    [Fact]
    public void Any_StandardPreparation_ShouldAnalyzeTheFreshTreeOnceAndReuseTheHolder()
    {
        var first = IdQuery(2);
        var firstPlan = PlanOf(first);

        var analysis = first.Prep!.Analysis;
        analysis.Should().NotBeNull("preparation analyses the fresh tree into shape, captures and handles");
        first.EnsureAnalysis().Should().BeSameAs(analysis, "the analysis is built once per prepared command");
        analysis!.Shape.Should().NotBeNull();
        analysis.Captures.Should().HaveCount(1, "one captured comparison value");
        analysis.Handles.Should().HaveCount(1);

        var second = IdQuery(3);
        QueryPlanner.ResetCounters();
        var secondPlan = PlanOf(second);
        QueryPlanner.PreparedSlotBinds.Should().Be(1, "the hit binds the second call's own closure");
        secondPlan.Should().BeSameAs(firstPlan, "an equivalent fresh shape resolves to the stored holder");
        second.Prep!.Analysis!.Shape!.Matches(analysis.Shape!).Should().BeTrue("both closures are one IR shape");
        second.Prep!.Analysis!.Handles[0].Should().NotBeSameAs(analysis.Handles[0],
            "each call carries its own closure handle, never the published one");

        firstPlan.CommandText.Should().Contain("native_any_row");
    }

    // The captured nullable value changes the bound value, not the shape.
    private bool AnyNullable(int? id) => _context.From<NativeAnyRow>().Where(x => x.Id == id).Any();

    [Fact]
    public void Any_ShouldBindNullValueAndThenRestoreANonNullOne()
    {
        AnyNullable(2).Should().BeTrue();

        QueryPlanner.ResetCounters();
        AnyNullable(null).Should().BeFalse("a null bound value matches no row through the equality predicate");
        QueryPlanner.PreparedSlotBinds.Should().Be(1, "null is a value, not a different shape");

        AnyNullable(3).Should().BeTrue("the next invocation binds its own value");
    }

    // Same call site for every invocation, so each call hoists a fresh display class over the source
    // object while the captured property itself is read only by binding.
    private bool Any(ValueSource source) => _context.From<NativeAnyRow>().Where(x => x.Id == source.IdValue).Any();

    [Fact]
    public void Any_ShouldReadTheCapturedValueOnceOnReuse()
    {
        var source = new ValueSource { Id = 2 };
        Any(source).Should().BeTrue("the first call misses, renders and publishes");
        source.Reads = 0;

        Any(source).Should().BeTrue();

        source.Reads.Should().Be(1, "the hit binds the analysed slot once and does not render SQL");
    }

    // Same site, so the two calls share one shape and differ only in the captured value.
    private bool Any(int id) => _context.From<NativeAnyRow>().Where(x => x.Id == id).Any();

    [Fact]
    public void Any_ShouldAlsoServeTheSynchronousTerminal()
    {
        Any(1).Should().BeTrue();

        QueryPlanner.ResetCounters();
        Any(999).Should().BeFalse("the bound value is the current one");
        QueryPlanner.PreparedSlotBinds.Should().Be(1);
    }

    [Fact]
    public async Task Any_ShouldCreateAndKeepTheSharedAnyCommand()
    {
        // The context-shared Any/Count/All command is observable state (`DataContext.AnyCommand`) and the
        // other terminals reuse it. A standard hit never replaces the wrapper, so the first call on a
        // context must create it and no later hit may replace it or touch its caching policy.
        _context.AnyCommand.Should().BeNull("a fresh context has not built the shared command");

        (await AnyAsync(2)).Should().BeTrue();
        _context.AnyCommand.Should().NotBeNull("the first Any creates the shared command");

        var shared = _context.AnyCommand!.Value;
        (await AnyAsync(3)).Should().BeTrue();

        _context.AnyCommand!.Value.Should().BeSameAs(shared, "a prepared-plan hit never replaces the shared command");
        shared.Cache.Should().BeTrue("the standard route must not touch the sticky cache flag");
    }

    [Fact]
    public async Task Any_DifferentPredicate_ShouldNotReuseThePlan()
    {
        (await AnyAsync(2)).Should().BeTrue();

        var greater = await _context.From<NativeAnyRow>().Where(x => x.Id > 5).AnyAsync();
        var less = await _context.From<NativeAnyRow>().Where(x => x.Id < 0).AnyAsync();

        greater.Should().BeFalse();
        less.Should().BeFalse();

        var equalPlan = PlanOf(IdQuery(2));
        PlanOf(GreaterQuery(5)).Should().NotBeSameAs(equalPlan, "a different predicate is a different plan");
    }

    [Fact]
    public async Task Any_Modifier_ShouldTakeItsOwnPlan()
    {
        (await AnyAsync(2)).Should().BeTrue();

        // A modifier the plain shape does not model (ORDER BY changes the statement) is part of the
        // prepared plan: it must not reuse the unmodified holder.
        var ordered = await _context.From<NativeAnyRow>()
            .Where(x => x.Id == 2)
            .OrderBy(x => x.Id)
            .AnyAsync();

        ordered.Should().BeTrue();

        var plainPlan = PlanOf(IdQuery(2));
        var orderedPlan = PlanOf(_context.From<NativeAnyRow>()
            .Where(x => x.Id == 2)
            .OrderBy(x => x.Id)
            .Select(x => x.Id));
        orderedPlan.Should().NotBeSameAs(plainPlan, "an ordered Any prepares its own plan");
    }
}
