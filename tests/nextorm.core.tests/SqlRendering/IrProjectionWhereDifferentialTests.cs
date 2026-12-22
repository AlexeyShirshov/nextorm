using System.Text.Json;
using FluentAssertions;
using NextORM.Sqlite;

namespace NextORM.Core.Tests;

/// <summary>
/// Phase 4b.2: the projection and the <c>WHERE</c> predicate are rendered from the same canonical IR
/// root view the identity writer serialises. The corpus proves byte-identical SQL and parameter layout
/// between the IR view and the command path, and the detached-view test proves the renderer reads the
/// view rather than the command fields. The direct compiler test distinguishes the live
/// slot receiver from the original expression's receiver.
/// </summary>
public sealed class IrProjectionWhereDifferentialTests
{
    private static SqliteDataContext CreateContext()
        => new("Data Source=:memory:", new DataContextBuilder());

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SqlCompiler_ShouldReadTheProgramSlotInsteadOfTheAuthoredClosure(bool cache)
    {
        using var ctx = CreateContext();
        QueryCommand<int> Build(CountingProbe probe) => ctx.From<EntityParent>()
            .Where(x => x.Id > probe.Threshold && x.Id < probe.Threshold)
            .Select(x => x.Id + 1);
        var original = new CountingProbe(10);
        var replacement = new CountingProbe(23);
        var command = Build(original);
        var other = Build(replacement);
        var token = TestContext.Current.CancellationToken;
        command.PrepareCommand(!cache, token);
        other.PrepareCommand(!cache, token);
        var analysis = command.Prep!.Analysis!;
        var replacementSlots = other.Prep!.Analysis!.Handles;
        // Deliberately make the two possible sources disagree. A visitor reading the
        // authored closure instead of the instruction's slot would return 10.
        replacementSlots.CopyTo(analysis.Handles, 0);
        var build = new SqlBuildContext
        {
            Dialect = SqliteDialect.Instance,
            Params = [],
            ColumnsProvider = new DefaultColumnsProvider(),
            QueryProvider = command,
            ParameterProvider = new DefaultParameterProvider(),
            AliasProvider = new DefaultAliasProvider(),
        };
        build.ColumnsProvider.Add(typeof(EntityParent), false);
        using (CapturedValueCache.Enter(new CapturedValueCache(analysis)))
        using (var where = build.CreateWhereVisitor(typeof(EntityParent), 0, true))
        using (var column = build.CreateColumnVisitor(typeof(EntityParent), 0, true))
        {
            CompilerTestEmit.TryEmit(where, analysis.Roots.Where!, predicate: true).Should().BeTrue();
            CompilerTestEmit.TryEmit(column, analysis.Roots.Projection![0].Expression!, predicate: false).Should().BeTrue();
            where.ToString().Should().ContainEquivalentOf(" and ");
            column.ToString().Should().Contain(" + 1");
            build.Params.Should().ContainSingle().Which.Value.Should().Be(23);
        }
        original.Reads.Should().Be(0);
        replacement.Reads.Should().Be(1);
        var prepared = ctx.GetPreparedQueryCommand(command, false, cache, token);
        var value = prepared is BoundQueryInvocation<int> bound
            ? bound.Values![0]
            : ((DbPreparedQueryCommand<int>)prepared).DbCommand.Parameters[0].Value;
        value.Should().Be(23);
        original.Reads.Should().Be(0);
        replacement.Reads.Should().Be(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SqlCompiler_ShouldEmitPositionalParametersInClauseOrder(bool cache)
    {
        using var ctx = CreateContext();
        var command = ctx.From<EntityParent>()
            .Where(x => SqlFunctions.Parameter<int>(2) < x.Id && x.Id < SqlFunctions.Parameter<int>(0))
            .Select(x => x.Id + SqlFunctions.Parameter<int>(1));
        command.PrepareCommand(!cache, TestContext.Current.CancellationToken);
        var build = new SqlBuildContext
        {
            Dialect = SqliteDialect.Instance,
            Params = [],
            ColumnsProvider = new DefaultColumnsProvider(),
            QueryProvider = command,
            ParameterProvider = new DefaultParameterProvider(),
            AliasProvider = new DefaultAliasProvider(),
        };
        build.ColumnsProvider.Add(typeof(EntityParent), false);

        var analysis = command.Prep!.Analysis!;
        var condition = analysis.Roots.Where!;
        var projection = analysis.Roots.Projection![0].Expression!;
        using var where = build.CreateWhereVisitor(typeof(EntityParent), 0, true);
        using var column = build.CreateColumnVisitor(typeof(EntityParent), 0, true);
        CompilerTestEmit.TryEmit(column, projection, predicate: false).Should().BeTrue();
        CompilerTestEmit.TryEmit(where, condition, predicate: true).Should().BeTrue();
        build.Params.Select(p => p.Name).Should().Equal(NormParam.GetName(1), NormParam.GetName(2), NormParam.GetName(0));
        column.NeedAliasForColumn.Should().BeTrue();

        var legacy = build with { Params = [] };
        using var legacyWhere = legacy.CreateWhereVisitor(typeof(EntityParent), 0, true);
        using var legacyColumn = legacy.CreateColumnVisitor(typeof(EntityParent), 0, true);
        legacyColumn.Visit(projection);
        legacyWhere.VisitCondition(condition);
        column.ToString().Should().Be(legacyColumn.ToString());
        where.ToString().Should().Be(legacyWhere.ToString());
        SerializeParameters(build.Params).Should().Be(SerializeParameters(legacy.Params));
    }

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
    public void ProjectionWhereCorpus_ShouldRenderByteIdenticallyFromIrAndCommand()
    {
        using var ctx = CreateContext();
        var min = 10;
        var max = 20;
        var prefix = "a";
        var name = "x";
        var ids = new[] { 1, 3, 10 };

        QueryCommand[] commands =
        [
            ctx.From<EntityParent>().Select(x => x.Id),
            ctx.From<EntityParent>().Where(x => x.Id > 10).Select(x => x.Name),
            ctx.From<EntityParent>().Where(x => x.Id > min && x.Id < max)
                .Select(x => new { x.Id, x.Name }),
            ctx.From<EntityParent>().Where(x => x.Id > min && x.Name == name)
                .Select(x => new { x.Id, Threshold = min }),
            ctx.From<EntityParent>().Where(x => x.Name != null)
                .Select(x => new { Value = x.Id + 1 }),
            ctx.From<EntityParent>().Where(x => x.Id > 0 ? x.Name != null : false)
                .Select(x => x.Id),
            ctx.From<EntityParent>().Where(x => x.Name!.StartsWith(prefix))
                .Select(x => x.Id),
            ctx.From<EntityParent>().Where(x => ids.Contains(x.Id))
                .Select(x => x.Id),
            ctx.From<EntityParent>().Where(x => x.Name == null)
                .Select(x => new ProjectionDto { Id = x.Id, Name = x.Name }),
            ctx.From<EntityParent>().Select(x => (int?)x.Id),
            ctx.From<EntityParent>().Where(x => x.Id == min)
                .Select(x => new { x.Id, Name = x.Name ?? string.Empty }),
            CapturedExistsShape(ctx, min),
        ];

        foreach (var command in commands)
            AssertByteIdentical(command);
    }

    [Fact]
    public void DetachedIr_ShouldDriveProjectionAndWhereAfterCommandMutation()
    {
        using var ctx = CreateContext();
        var min = 10;
        var command = ctx.From<EntityParent>()
            .Where(x => x.Id > min)
            .Select(x => new { x.Id, x.Name });
        command.PrepareCommand(false, TestContext.Current.CancellationToken);

        var ir = QueryIrCommand.Capture(command);
        ReferenceEquals(ir.Projection, command.SelectList).Should().BeTrue(
            "the view holds the same canonical projection nodes the identity writer serialises");
        ReferenceEquals(ir.Where, command.PreparedCondition).Should().BeTrue(
            "the view holds the same canonical WHERE node the identity writer serialises");

        var before = Render(command, ir);

        // Replace the command's own roots after the view was captured. The view must keep rendering
        // the original IR; a fresh capture must see the replacement.
        command.PreparedCondition = ctx.From<EntityParent>().Where(x => x.Id < 0).ToCommand().Condition;
        command.SetSelectList(null);

        var detached = Render(command, ir);
        detached.Sql.Should().Be(before.Sql);
        SerializeParameters(detached.Parameters).Should().Be(SerializeParameters(before.Parameters));

        var mutated = Render(command);
        mutated.Sql.Should().NotBe(before.Sql);
        mutated.Sql.Should().Contain("select *");
    }

    [Fact]
    public void RepeatedCapture_ShouldBeReadOnceThroughTheIrPath()
    {
        using var ctx = CreateContext();
        var probe = new CountingProbe(10);
        var command = ctx.From<EntityParent>()
            .Where(x => x.Id > probe.Threshold)
            .Select(x => new { x.Id, probe.Threshold });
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
    public void RenderingThroughTheIr_ShouldNotMutateThePackedShape()
    {
        using var ctx = CreateContext();
        var min = 10;
        var command = ctx.From<EntityParent>()
            .Where(x => x.Id > min)
            .Select(x => x.Id);
        command.PrepareCommand(false, TestContext.Current.CancellationToken);

        var before = QueryCommand.PreparedShape.Capture(command);
        var ir = QueryIrCommand.Capture(command);
        _ = Render(command, ir);

        var after = QueryCommand.PreparedShape.Capture(command);
        after!.Matches(before).Should().BeTrue(
            "rendering consumes the IR; it never rewrites the identity stream");
    }

    private static QueryCommand<int> CapturedExistsShape(IDataContext ctx, int threshold)
    {
        var subquery = ctx.From<EntityParent>().Where(x => x.Id > threshold).Select(x => x.Id);
        subquery.PrepareCommand(false, TestContext.Current.CancellationToken);

        return ctx.From<EntityParent>()
            .Where(x => SqlFunctions.Sql.exists(subquery))
            .Select(x => x.Id);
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

    private sealed class ProjectionDto
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }
}
