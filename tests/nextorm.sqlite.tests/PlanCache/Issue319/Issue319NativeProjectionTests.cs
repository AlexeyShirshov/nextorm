using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

/// <summary>
/// Standard-preparation projection route: the terminal prepares the freshly built projection
/// command, analyses it once (<c>Prep.Analysis</c> carries the IR shape over the filter and
/// projection roots, the capture slots and the closure handles), resolves the plan key and
/// reuses the stored holder, binding the current closure values from the analysis handles.
/// These tests run against a real SQLite database, so a stale binding or a wrongly reused plan
/// shows up as a wrong answer rather than as an allocation number.
/// </summary>
[Collection("DataContextCache clear")]
public sealed class Issue319NativeProjectionTests : IDisposable
{
    [Table("native_proj_row")]
    private sealed class NativeProjRow
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public string? Name { get; set; }
    }

    // A type of its own: the filter test declares global metadata for it, and the metadata cache is
    // process-wide, so no other test may share the type.
    [Table("native_proj_filtered_row")]
    private sealed class NativeProjFilteredRow
    {
        public int Id { get; set; }
        public int Value { get; set; }
    }

    private sealed class RowProjection
    {
        public int Id { get; set; }
    }

    private sealed class BucketCount
    {
        public int Bucket { get; set; }
        public int Count { get; set; }
    }

    private readonly SqliteConnection _connection;
    private readonly SqliteDataContext _context;

    public Issue319NativeProjectionTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText = "create table native_proj_row (id integer primary key, value integer, name text); " +
                                "insert into native_proj_row (id, value, name) values (1, 10, 'Ab'), (2, 20, 'Cd'), (3, 30, 'Ef'), (4, 40, 'Gh'), (5, 50, 'Ij'); " +
                                "create table native_proj_filtered_row (id integer primary key, value integer); " +
                                "insert into native_proj_filtered_row (id, value) values (1, 10);";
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
    private Task<List<RowProjection>> ProjectAsync(int id) => _context.From<NativeProjRow>()
        .Where(x => x.Id == id)
        .Select(x => new RowProjection { Id = x.Id })
        .ToListAsync();

    private List<RowProjection> Project(int id) => _context.From<NativeProjRow>()
        .Where(x => x.Id == id)
        .Select(x => new RowProjection { Id = x.Id })
        .ToList();

    private QueryCommand<RowProjection> ProjectCommand(int id) => _context.From<NativeProjRow>()
        .Where(x => x.Id == id)
        .Select(x => new RowProjection { Id = x.Id });

    /// <summary>Prepares a command through the standard cached route and returns its stored holder.</summary>
    private DbPreparedQueryCommand<T> PlanOf<T>(QueryCommand<T> command)
        => BoundQueryInvocation<T>.GetPlan(
            _context.GetPreparedQueryCommand(command, false, true, CancellationToken.None))!;

    // Two call sites that differ only in the projected column: one shape if the member is not part of it.
    private QueryCommand<int> ProjectIdColumnCommand() => _context.From<NativeProjRow>()
        .Where(x => x.Id == 1)
        .Select(x => x.Id);

    private QueryCommand<int> ProjectValueColumnCommand() => _context.From<NativeProjRow>()
        .Where(x => x.Id == 1)
        .Select(x => x.Value);

    private List<int> ProjectIdColumn() => ProjectIdColumnCommand().ToList();

    private List<int> ProjectValueColumn() => ProjectValueColumnCommand().ToList();

    // Two call sites that differ only in the invoked function: one shape if the method is not part of it.
    private QueryCommand<string?> ProjectHexCommand() => _context.From<NativeProjRow>()
        .Select(x => SqlFunctions.Sqlite.hex(x.Name));

    private QueryCommand<string?> ProjectQuoteCommand() => _context.From<NativeProjRow>()
        .Select(x => SqlFunctions.Sqlite.quote(x.Name));

    private List<string?> ProjectHex() => ProjectHexCommand().ToList();

    private List<string?> ProjectQuote() => ProjectQuoteCommand().ToList();

    // One call site reading a *named* table: the name is rendered from the source, not from the graphs.
    private QueryCommand<long> ReadNamedCommand(string table) => _context.From(table)
        .Select(t => t.GetInt64("id"));

    private List<long> ReadNamed(string table) => ReadNamedCommand(table).ToList();

    private Task<List<BucketCount>> BucketsAsync(int threshold) => _context.From<NativeProjRow>()
        .Where(x => x.Id > threshold)
        .GroupBy(x => new { Bucket = x.Id % 2 })
        .Select(x => new BucketCount { Bucket = x.Id % 2, Count = SqlFunctions.Sql.count() })
        .ToListAsync();

    [Fact]
    public async Task Project_FreshClosurePerCall_ShouldReuseThePreparedPlanAndBindTheCurrentValue()
    {
        var first = await ProjectAsync(3);
        first.Should().ContainSingle().Which.Id.Should().Be(3);

        QueryPlanner.ResetCounters();
        var second = await ProjectAsync(5);
        second.Should().ContainSingle().Which.Id.Should().Be(5, "the bound value is the current one, not the published one");
        QueryPlanner.PreparedSlotBinds.Should().Be(1,
            "the hit binds the current closure value from the fresh analysis handles");
        QueryPlanner.PreparedSlotRejects.Should().Be(0);

        (await ProjectAsync(999)).Should().BeEmpty();
    }

    [Fact]
    public void Project_StandardPreparation_ShouldAnalyzeBothRootsOnceAndReuseTheHolder()
    {
        var first = ProjectCommand(3);
        var firstPlan = PlanOf(first);

        var analysis = first.Prep!.Analysis;
        analysis.Should().NotBeNull("preparation analyses the filter and projection roots into one shape");
        first.EnsureAnalysis().Should().BeSameAs(analysis, "the analysis is built once per prepared command");
        analysis!.Shape.Should().NotBeNull();
        analysis.Captures.Should().HaveCount(1, "one captured comparison value, from the filter root");
        analysis.Handles.Should().HaveCount(1);

        var second = ProjectCommand(4);
        QueryPlanner.ResetCounters();
        var secondPlan = PlanOf(second);
        QueryPlanner.PreparedSlotBinds.Should().Be(1, "the hit binds the second call's own closure");
        secondPlan.Should().BeSameAs(firstPlan, "an equivalent fresh shape resolves to the stored holder");
        second.Prep!.Analysis!.Shape!.Matches(analysis.Shape!).Should().BeTrue("both roots are one IR shape");
        second.Prep!.Analysis!.Handles[0].Should().NotBeSameAs(analysis.Handles[0],
            "each call carries its own closure handle, never the published one");

        firstPlan.CommandText.Should().Contain("native_proj_row");
    }

    [Fact]
    public void Project_SynchronousTerminal_ShouldAlsoReuse()
    {
        Project(1).Should().ContainSingle().Which.Id.Should().Be(1);

        QueryPlanner.ResetCounters();
        Project(4).Should().ContainSingle().Which.Id.Should().Be(4);
        QueryPlanner.PreparedSlotBinds.Should().Be(1);
    }

    [Fact]
    public void Project_DifferentColumn_ShouldNotReuseThePlan()
    {
        ProjectIdColumn().Should().ContainSingle().Which.Should().Be(1);
        ProjectValueColumn().Should().ContainSingle().Which.Should().Be(10,
            "the second call must execute its own column, not the first call's statement");

        var idCommand = ProjectIdColumnCommand();
        var idPlan = PlanOf(idCommand);
        var valueCommand = ProjectValueColumnCommand();
        var valuePlan = PlanOf(valueCommand);

        valuePlan.Should().NotBeSameAs(idPlan, "a different projected column is a different plan");
        idCommand.Prep!.Analysis!.Shape!.Matches(valueCommand.Prep!.Analysis!.Shape!).Should().BeFalse();
        idPlan.CommandText.Should().NotContainEquivalentOf("value");
        valuePlan.CommandText.Should().ContainEquivalentOf("value");
    }

    [Fact]
    public void Project_DifferentNamedSource_ShouldNotReuseThePlan()
    {
        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText = "create table native_proj_src_a (id integer); insert into native_proj_src_a (id) values (111); " +
                                "create table native_proj_src_b (id integer); insert into native_proj_src_b (id) values (222);";
            setup.ExecuteNonQuery();
        }

        ReadNamed("native_proj_src_a").Should().Equal(111L);
        ReadNamed("native_proj_src_b")
            .Should().ContainSingle("the source name is part of the statement")
            .Which.Should().Be(222L, "the second read must not reuse the first one's plan");

        var aCommand = ReadNamedCommand("native_proj_src_a");
        var aPlan = PlanOf(aCommand);
        aPlan.CommandText.Should().Contain("native_proj_src_a");

        var bCommand = ReadNamedCommand("native_proj_src_b");
        var bPlan = PlanOf(bCommand);
        bPlan.Should().NotBeSameAs(aPlan, "a different source name is a different plan");
        bPlan.CommandText.Should().Contain("native_proj_src_b");
        aCommand.Prep!.Analysis!.Shape!.Matches(bCommand.Prep!.Analysis!.Shape!).Should().BeFalse();
    }

    [Fact]
    public void Project_DifferentFunction_ShouldNotReuseThePlan()
    {
        // Aliasing here is silent wrong data: the second call would execute the first one's statement.
        var hex = ProjectHex()[0];
        var quote = ProjectQuote()[0];

        hex.Should().Be("4162", "hex('Ab') is the hexadecimal rendering");
        quote.Should().Be("'Ab'", "quote('Ab') is the SQL literal");
        ProjectHex()[0].Should().Be("4162", "the first shape still answers its own function");

        var hexCommand = ProjectHexCommand();
        var hexPlan = PlanOf(hexCommand);
        var quoteCommand = ProjectQuoteCommand();
        var quotePlan = PlanOf(quoteCommand);

        quotePlan.Should().NotBeSameAs(hexPlan, "a different invoked function is a different plan");
        hexCommand.Prep!.Analysis!.Shape!.Matches(quoteCommand.Prep!.Analysis!.Shape!).Should().BeFalse();
    }

    [Fact]
    public async Task Project_GroupedShape_ShouldReuseAndReturnEveryGroup()
    {
        var first = await BucketsAsync(0);
        first.Should().HaveCount(2);
        first.Sum(row => row.Count).Should().Be(5);

        QueryPlanner.ResetCounters();
        var second = await BucketsAsync(2);
        QueryPlanner.PreparedSlotBinds.Should().Be(1, "the grouped hit binds the current threshold");
        second.Should().HaveCount(2);
        second.Sum(row => row.Count).Should().Be(3);
    }

    [Fact]
    public async Task Project_DifferentPredicate_ShouldNotReuseThePlan()
    {
        await ProjectAsync(2);

        var greater = await _context.From<NativeProjRow>()
            .Where(x => x.Id > 3)
            .Select(x => new RowProjection { Id = x.Id })
            .ToListAsync();

        greater.Select(row => row.Id).Should().Equal(4, 5);

        var equalPlan = PlanOf(ProjectCommand(2));
        var greaterPlan = PlanOf(_context.From<NativeProjRow>()
            .Where(x => x.Id > 3)
            .Select(x => new RowProjection { Id = x.Id }));
        greaterPlan.Should().NotBeSameAs(equalPlan, "a different predicate is a different plan");
    }

    [Fact]
    public async Task Project_Modifier_ShouldTakeItsOwnPlan()
    {
        await ProjectAsync(2);

        // Paging and ordering change the statement without changing the filter/group/projection graphs,
        // so the prepared plan must be keyed by them as well.
        var paged = await _context.From<NativeProjRow>()
            .Where(x => x.Id > 1)
            .OrderBy(x => x.Id)
            .Limit(2)
            .Select(x => new RowProjection { Id = x.Id })
            .ToListAsync();

        paged.Select(row => row.Id).Should().Equal(2, 3);

        var plainPlan = PlanOf(ProjectCommand(1));
        var pagedPlan = PlanOf(_context.From<NativeProjRow>()
            .Where(x => x.Id > 1)
            .OrderBy(x => x.Id)
            .Limit(2)
            .Select(x => new RowProjection { Id = x.Id }));
        pagedPlan.Should().NotBeSameAs(plainPlan, "a paged ordered projection prepares its own plan");
    }

    [Fact]
    public async Task Project_FilteredEntity_ShouldKeepTheFilterInItsOwnPlan()
    {
        // A global/builder filter is injected only during preparation: it changes the statement, so a
        // filtered entity must never reuse the unfiltered plan. The metadata cache is process-wide,
        // so the declaration starts from a cold one.
        DataContextCache.Clear();
        QueryPlanner.ResetCounters();
        try
        {
            var rows = await _context.From<NativeProjFilteredRow>(builder => builder.HasQueryFilter(entity => entity.Value > 500))
                .Where(x => x.Id == 1)
                .Select(x => new RowProjection { Id = x.Id })
                .ToListAsync();

            rows.Should().BeEmpty("the declared filter must actually apply");

            var filteredCommand = _context.From<NativeProjFilteredRow>(builder => builder.HasQueryFilter(entity => entity.Value > 500))
                .Where(x => x.Id == 1)
                .Select(x => new RowProjection { Id = x.Id });
            var filteredPlan = PlanOf(filteredCommand);
            filteredPlan.CommandText.Should().ContainEquivalentOf("value",
                "the declared filter is rendered into the prepared statement");

            var unfilteredCommand = _context.From<NativeProjFilteredRow>().IgnoreFilters()
                .Where(x => x.Id == 1)
                .Select(x => new RowProjection { Id = x.Id });
            var unfilteredPlan = PlanOf(unfilteredCommand);
            unfilteredPlan.Should().NotBeSameAs(filteredPlan, "a filtered shape never reuses the unfiltered plan");
            filteredCommand.Prep!.Analysis!.Shape!.Matches(unfilteredCommand.Prep!.Analysis!.Shape!).Should().BeFalse();
        }
        finally
        {
            DataContextCache.Clear();
            QueryPlanner.ResetCounters();
        }
    }
}
