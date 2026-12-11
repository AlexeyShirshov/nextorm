using System.Text.Json;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Sqlite;

namespace NextORM.Core.Tests;

/// <summary>
/// Phase 4b.3: the source/join tree, the grouping list and the <c>HAVING</c> resolution roots are
/// rendered from the same canonical IR root view the identity writer serialises. The corpus proves
/// byte-identical SQL and parameter layout between the IR view and the command path, and the
/// detached-view tests prove the renderer reads the view rather than the command fields.
/// </summary>
public sealed class IrJoinGroupHavingDifferentialTests
{
    private static SqliteDataContext CreateContext()
        => new("Data Source=:memory:", new DataContextBuilder());

    private static (string Sql, List<Parameter> Parameters) Render(
        QueryCommand command,
        QueryIrCommand? ir = null,
        ISqlDialect? dialect = null)
    {
        if (!command.IsPrepared)
            command.PrepareCommand(false, TestContext.Current.CancellationToken);

        var build = new SqlBuildContext
        {
            Dialect = dialect ?? SqliteDialect.Instance,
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
    public void JoinGroupHavingCorpus_ShouldRenderByteIdenticallyFromIrAndCommand()
    {
        using var ctx = CreateContext();
        var min = 10;
        var name = "a";

        QueryCommand[] commands =
        [
            // inner join over the same mapped source, projected from both aliases
            ctx.From<EntityParent>()
                .Join<EntityParent>((a, b) => a.Id == b.Id)
                .Select(p => new { A = p.Item1.Id, B = p.Item2.Name }),
            // left join with a captured threshold in the ON predicate
            ctx.From<EntityParent>()
                .LeftJoin<EntityParent>((a, b) => a.Id == b.Id && b.Id > min)
                .Select(p => new { A = p.Item1.Id, B = p.Item2.Name }),
            // join whose right side is a derived filtered subquery
            JoinDerived(ctx, min),
            // grouping with a captured threshold in HAVING
            ctx.From<EntityParent>()
                .GroupBy(x => x.Name)
                .Having(x => SqlFunctions.Sql.count() > min)
                .Select(x => new { x.Name, Cnt = SqlFunctions.Sql.count() }),
            // multi-key grouping with a captured predicate in HAVING
            ctx.From<EntityParent>()
                .GroupBy(x => new { x.Id, x.Name })
                .Having(x => x.Id > min && x.Name != name)
                .Select(x => new { x.Id, x.Name, Cnt = SqlFunctions.Sql.count() }),
            // grouping over a joined source
            ctx.From<EntityParent>()
                .Join<EntityParent>((a, b) => a.Id == b.Id)
                .GroupBy(p => p.Item1.Name)
                .Having(p => SqlFunctions.Sql.count() > min)
                .Select(p => new { p.Item1.Name, Cnt = SqlFunctions.Sql.count() }),
        ];

        foreach (var command in commands)
            AssertByteIdentical(command);
    }

    [Fact]
    public void DetachedIr_ShouldDriveSourceJoinsGroupingAndHavingAfterCommandMutation()
    {
        using var ctx = CreateContext();
        var min = 10;
        var command = ctx.From<EntityParent>()
            .Join<EntityParent>((a, b) => a.Id == b.Id)
            .GroupBy(p => p.Item1.Name)
            .Having(p => SqlFunctions.Sql.count() > min)
            .Select(p => new { p.Item1.Name, Cnt = SqlFunctions.Sql.count() });
        command.PrepareCommand(false, TestContext.Current.CancellationToken);

        var ir = QueryIrCommand.Capture(command);
        ReferenceEquals(ir.From, command.From).Should().BeTrue(
            "the view holds the same canonical FROM node the identity writer serialises");
        ReferenceEquals(ir.Joins, command.Joins).Should().BeTrue(
            "the view holds the same canonical join tree the identity writer serialises");
        ReferenceEquals(ir.GroupingList, command.GroupingList).Should().BeTrue(
            "the view holds the same canonical grouping list the identity writer serialises");
        ReferenceEquals(ir.PreparedHaving, command.PreparedHaving).Should().BeTrue(
            "the view holds the same prepared HAVING node the renderer used to prefer from the command");

        var before = Render(command, ir);

        // Replace the command's own roots after the view was captured. The view must keep rendering
        // the original IR; a fresh capture must see the replacement.
        var replacement = ctx.From<EntityParent>().Select(x => x.Id);
        replacement.PrepareCommand(false, TestContext.Current.CancellationToken);
        command.SetJoins(null);
        command.SetSelectList(replacement.SelectList);
        command.SetGroupingList(null);
        command.PreparedHaving = null;

        var detached = Render(command, ir);
        detached.Sql.Should().Be(before.Sql);
        SerializeParameters(detached.Parameters).Should().Be(SerializeParameters(before.Parameters));

        var mutated = Render(command);
        mutated.Sql.Should().NotBe(before.Sql);
        mutated.Sql.Should().NotContain("join");
        mutated.Sql.Should().NotContain("group by");
    }

    [Fact]
    public void RepeatedCapture_ShouldBeReadOnceThroughTheJoinIrPath()
    {
        using var ctx = CreateContext();
        var probe = new CountingProbe(10);
        var command = ctx.From<EntityParent>()
            .Join<EntityParent>((a, b) => b.Id > probe.Threshold)
            .Select(p => new { p.Item1.Id, p.Item2.Name });
        command.PrepareCommand(false, TestContext.Current.CancellationToken);

        var ir = QueryIrCommand.Capture(command);

        probe.Reads = 0;
        var fromIr = Render(command, ir);
        probe.Reads.Should().Be(1, "one render evaluates the captured member once, as phase 4a specifies");

        probe.Reads = 0;
        var fromCommand = Render(command);
        probe.Reads.Should().Be(1);

        fromIr.Sql.Should().Be(fromCommand.Sql);
    }

    [Fact]
    public void PreWhere_ShouldRenderByteIdenticallyFromIrAndCommand()
    {
        using var ctx = CreateContext();
        var min = 10;
        var command = ctx.From<EntityParent>()
            .PreWhere(x => x.Id > min)
            .Where(x => x.Name != null)
            .Select(x => x.Id);
        command.PrepareCommand(false, TestContext.Current.CancellationToken);

        var ir = QueryIrCommand.Capture(command);
        ReferenceEquals(ir.PreWhere, command.PreparedPreWhere).Should().BeTrue(
            "the view holds the same canonical PREWHERE node the identity writer serialises");

        var fromIr = Render(command, ir, ClickHouseDialect.Instance);
        var fromCommand = Render(command, null, ClickHouseDialect.Instance);

        fromIr.Sql.Should().Be(fromCommand.Sql);
        fromIr.Sql.Should().Contain(" prewhere ");
        SerializeParameters(fromIr.Parameters).Should().Be(SerializeParameters(fromCommand.Parameters));

        // Replace the prepared PREWHERE after the view was captured: the view keeps rendering it, a
        // fresh capture renders the mutated command without the clause.
        command.PreparedPreWhere = null;
        Render(command, ir, ClickHouseDialect.Instance).Sql.Should().Be(fromIr.Sql);
        Render(command, null, ClickHouseDialect.Instance).Sql.Should().NotContain(" prewhere ");
    }

    [Fact]
    public void RenderingThroughTheIr_ShouldNotMutateThePackedShape()
    {
        using var ctx = CreateContext();
        var min = 10;
        var command = ctx.From<EntityParent>()
            .Join<EntityParent>((a, b) => a.Id == b.Id)
            .GroupBy(p => p.Item1.Name)
            .Having(p => SqlFunctions.Sql.count() > min)
            .Select(p => new { p.Item1.Name, Cnt = SqlFunctions.Sql.count() });
        command.PrepareCommand(false, TestContext.Current.CancellationToken);

        var before = QueryCommand.PreparedShape.Capture(command);
        var ir = QueryIrCommand.Capture(command);
        _ = Render(command, ir);

        var after = QueryCommand.PreparedShape.Capture(command);
        after!.Matches(before).Should().BeTrue(
            "rendering consumes the IR; it never rewrites the identity stream");
    }

    private static QueryCommand JoinDerived(IDataContext ctx, int threshold)
    {
        var derived = ctx.From<EntityParent>().Where(x => x.Id > threshold).ToCommand();
        derived.PrepareCommand(false, TestContext.Current.CancellationToken);

        return ctx.From(derived)
            .Join(ctx.From<EntityParent>(), (d, c) => d.Id == c.Id)
            .Select(p => new { A = p.Item1.Id, B = p.Item2.Name });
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

        internal int Reads
        {
            get => _reads;
            set => _reads = value;
        }
    }
}
