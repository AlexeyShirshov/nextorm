using System.Text.Json;
using FluentAssertions;
using NextORM.Sqlite;

namespace NextORM.Core.Tests;

/// <summary>
/// Phase 4b.4: the sorting list, the named windows, the set-operation operand and the CTE declarations
/// are rendered from the same canonical IR root view the identity writer serialises. The corpus proves
/// byte-identical SQL and parameter layout between the IR view and the command path, and the
/// detached-view test proves the renderer reads the view rather than the command fields.
/// </summary>
public sealed class IrSortingWindowUnionCteDifferentialTests
{
    private static SqliteDataContext CreateContext()
        => new("Data Source=:memory:", new DataContextBuilder());

    private static (string Sql, List<Parameter> Parameters) Render(
        QueryCommand command,
        QueryIrCommand? ir = null)
    {
        if (!command.IsPrepared)
            command.PrepareCommand(false, TestContext.Current.CancellationToken);

        var build = new SqlBuildContext
        {
            Dialect = SqliteDialect.Instance,
            ParamMode = false,
            Params = [],
            ColumnsProvider = new DefaultColumnsProvider(),
            QueryProvider = command,
            ParameterProvider = new DefaultParameterProvider(),
            AliasProvider = new DefaultAliasProvider(),
            QuoteIdentifiers = command.ResolvedQuoteIdentifiers,
            NamingConvention = command.ResolvedNamingConvention,
            KeywordCase = command.ResolvedKeywordCase,
        };

        var builder = new SqlBuilder(in build);
        // The planner's cacheable-miss funnel enters the render-local captured-value cache; a direct
        // SqlBuilder render simulates the same scope so the IR path keeps the phase-4a read contract.
        using var capturedScope = CapturedValueCache.Enter(new CapturedValueCache());
        var sql = ir is { } view
            ? builder.MakeSelect(command, view)
            : builder.MakeSelect(command);

        return (sql!, build.Params);
    }

    private static string SerializeParameters(List<Parameter> parameters)
        => JsonSerializer.Serialize(parameters.Select(static p => new { p.Name, p.Value }));

    private static void AssertByteIdentical(QueryCommand command)
    {
        command.PrepareCommand(false, TestContext.Current.CancellationToken);

        var ir = QueryIrCommand.Capture(command);
        var fromIr = Render(command, ir);
        var fromCommand = Render(command);

        fromIr.Sql.Should().Be(fromCommand.Sql);
        SerializeParameters(fromIr.Parameters).Should().Be(SerializeParameters(fromCommand.Parameters));
    }

    [Fact]
    public void SortingWindowUnionCteCorpus_ShouldRenderByteIdenticallyFromIrAndCommand()
    {
        using var ctx = CreateContext();
        var min = 10;

        var windowBuilder = ctx.From<EntityParent>();
        var windowed = windowBuilder
            .Window("w", partitionBy: [x => x.Id], orderBy: [windowBuilder.Asc(x => x.Id)])
            .Select(x => x.Id);

        var union = ctx.From<EntityParent>()
            .Select(x => x.Id)
            .Union(ctx.From<EntityParent>().Where(x => x.Id > min).Select(x => x.Id));

        var cteBody = ctx.From<EntityParent>().Where(x => x.Id > min).Select(x => new { x.Id });
        var cte = ctx.With("recent", cteBody).From("recent").Select(x => x["id"].AsInt);

        QueryCommand[] commands =
        [
            ctx.From<EntityParent>().OrderBy(x => x.Name).ThenByDescending(x => x.Id).Select(x => x.Id),
            ctx.From<EntityParent>().OrderBy(x => x.Id, NullsPosition.First).Select(x => x.Id),
            windowed,
            union,
            cte,
        ];

        foreach (var command in commands)
            AssertByteIdentical(command);
    }

    [Fact]
    public void DetachedIr_ShouldDriveSortingWindowsUnionAndCteAfterCommandMutation()
    {
        using var ctx = CreateContext();
        var min = 10;

        // Sorting.
        var sorted = ctx.From<EntityParent>()
            .OrderBy(x => x.Name)
            .ThenByDescending(x => x.Id)
            .Select(x => x.Id);
        AssertDetachedDrives(sorted, static command => command.SetSorting(null), "order by");

        // Named windows.
        var windowBuilder = ctx.From<EntityParent>();
        var windowed = windowBuilder
            .Window("w", partitionBy: [x => x.Id])
            .Select(x => x.Id);
        AssertDetachedDrives(windowed, static command => command.SetWindows(null), "window w as");

        // Set operation.
        var union = ctx.From<EntityParent>()
            .Select(x => x.Id)
            .Union(ctx.From<EntityParent>().Where(x => x.Id > min).Select(x => x.Id));
        AssertDetachedDrives(union, static command => command.ClearUnion(), " union ");

        // Common table expressions: replace the declaration list with a same-name body.
        var cteA = ctx.With("recent", ctx.From<EntityParent>().Where(x => x.Id > min).Select(x => new { x.Id }));
        var cteBBody = ctx.From<EntityParent>().Where(x => x.Id > min + 1).Select(x => new { x.Id });
        cteBBody.PrepareCommand(false, TestContext.Current.CancellationToken);
        var cteB = ctx.With("recent", cteBBody);
        var cte = cteA.From("recent").Select(x => x["id"].AsInt);
        AssertDetachedDrives(cte, command => command.Ctes = cteB.Ctes, "with recent");
    }

    private static void AssertDetachedDrives(QueryCommand command, Action<QueryCommand> mutate, string fragment)
    {
        command.PrepareCommand(false, TestContext.Current.CancellationToken);
        var ir = QueryIrCommand.Capture(command);

        var before = Render(command, ir);
        before.Sql.Should().Contain(fragment);

        mutate(command);

        var detached = Render(command, ir);
        detached.Sql.Should().Be(before.Sql, "the captured view keeps rendering the original IR");
        SerializeParameters(detached.Parameters).Should().Be(SerializeParameters(before.Parameters));

        var mutated = Render(command);
        mutated.Sql.Should().NotBe(before.Sql, "a fresh capture must see the replacement");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OrderBy_ShouldReadThePreparedSlot(bool cache)
    {
        using var ctx = CreateContext();
        QueryCommand<int> Build(CountingProbe probe) => ctx.From<EntityParent>()
            .OrderBy(x => x.Id + probe.Threshold)
            .ThenBy(x => x.Id - probe.Threshold)
            .Select(x => x.Id);
        var original = new CountingProbe(10);
        var replacement = new CountingProbe(23);
        var command = Build(original);
        var other = Build(replacement);
        var token = TestContext.Current.CancellationToken;
        command.PrepareCommand(!cache, token);
        other.PrepareCommand(!cache, token);
        other.Prep!.Analysis!.Handles.CopyTo(command.Prep!.Analysis!.Handles, 0);

        var rendered = Render(command);
        rendered.Sql.Should().ContainEquivalentOf("order by");
        rendered.Parameters.Should().ContainSingle().Which.Value.Should().Be(23);
        original.Reads.Should().Be(0);
        replacement.Reads.Should().Be(1);
    }

    [Fact]
    public void RenderingThroughTheIr_ShouldNotMutateThePackedShape()
    {
        using var ctx = CreateContext();
        var min = 10;
        var command = ctx.From<EntityParent>()
            .Where(x => x.Id > min)
            .OrderBy(x => x.Name)
            .Select(x => x.Id)
            .Union(ctx.From<EntityParent>().Select(x => x.Id));
        command.PrepareCommand(false, TestContext.Current.CancellationToken);

        var before = QueryCommand.PreparedShape.Capture(command);
        var ir = QueryIrCommand.Capture(command);
        _ = Render(command, ir);

        var after = QueryCommand.PreparedShape.Capture(command);
        after!.Matches(before).Should().BeTrue(
            "rendering consumes the IR; it never rewrites the identity stream");
    }

    private sealed class CountingProbe(int threshold)
    {
        private int _reads;

        public int Threshold
        {
            get
            {
                _reads++;
                return threshold;
            }
        }

        internal int Reads => _reads;
    }
}
