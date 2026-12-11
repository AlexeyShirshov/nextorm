using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using System.Text.Json;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Postgres;
using NextORM.Sqlite;

namespace NextORM.Core.Tests;

/// <summary>
/// Phase 4b.5: the paging request, the per-parent paging roots and the provider-specific expression
/// roots (<c>LIMIT BY</c>, <c>DISTINCT ON</c>, <c>ARRAY JOIN</c>) are rendered from the same canonical
/// IR root view the identity writer serialises. The corpus proves byte-identical SQL and parameter
/// layout between the IR view and the command path, and the detached-view test proves the renderer
/// reads the view rather than the command fields.
/// </summary>
public sealed class IrPagingAdvancedDifferentialTests
{
    private static SqliteDataContext CreateSqliteContext()
        => new("Data Source=:memory:", new DataContextBuilder());

    private static ClickHouseDataContext CreateClickHouseContext()
        => new("Host=localhost;Port=8123;Username=default;Password=nextorm;Database=nextorm", new DataContextBuilder());

    private static PostgresDataContext CreatePostgresContext()
        => new("Host=localhost;Database=nextorm;Username=nextorm;Password=nextorm", new DataContextBuilder());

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

    private static void AssertByteIdentical(QueryCommand command, ISqlDialect dialect)
    {
        command.PrepareCommand(false, TestContext.Current.CancellationToken);

        var ir = QueryIrCommand.Capture(command);
        var fromIr = Render(command, ir, dialect);
        var fromCommand = Render(command, null, dialect);

        fromIr.Sql.Should().Be(fromCommand.Sql);
        SerializeParameters(fromIr.Parameters).Should().Be(SerializeParameters(fromCommand.Parameters));
    }

    [Fact]
    public void PagingAdvancedCorpus_ShouldRenderByteIdenticallyFromIrAndCommand()
    {
        using var sqlite = CreateSqliteContext();
        using var clickHouse = CreateClickHouseContext();
        using var postgres = CreatePostgresContext();

        var paged = sqlite.From<EntityParent>()
            .OrderBy(x => x.Id)
            .Offset(2)
            .Limit(5)
            .Select(x => x.Id);

        var limitBy = clickHouse.From<IrArrayEntity>()
            .LimitBy(2, x => x.Id)
            .Select(x => new { x.Id });

        var arrayJoin = clickHouse.From<IrArrayEntity>()
            .ArrayJoin(x => x.Tags)
            .Select(x => new { x.Id });

        var distinctOn = postgres.From<EntityParent>()
            .DistinctOn(x => x.Id)
            .Select(x => new { x.Id, x.Name });

        var perParent = CreatePerParentCommand(sqlite);

        AssertByteIdentical(paged, SqliteDialect.Instance);
        AssertByteIdentical(limitBy, ClickHouseDialect.Instance);
        AssertByteIdentical(arrayJoin, ClickHouseDialect.Instance);
        AssertByteIdentical(distinctOn, PostgresDialect.Instance);
        AssertByteIdentical(perParent, SqliteDialect.Instance);
    }

    [Fact]
    public void DetachedIr_ShouldDrivePagingAndProviderRootsAfterCommandMutation()
    {
        using var sqlite = CreateSqliteContext();
        using var clickHouse = CreateClickHouseContext();
        using var postgres = CreatePostgresContext();

        var limitBy = clickHouse.From<IrArrayEntity>().LimitBy(2, x => x.Id).Select(x => new { x.Id });
        AssertDetachedDrives(
            limitBy,
            ClickHouseDialect.Instance,
            static command => command.LimitBy = null,
            "limit 2 by");

        var arrayJoin = clickHouse.From<IrArrayEntity>().ArrayJoin(x => x.Tags).Select(x => new { x.Id });
        AssertDetachedDrives(
            arrayJoin,
            ClickHouseDialect.Instance,
            static command => command.SetArrayJoinExpressions(null),
            "array join");

        var distinctOn = postgres.From<EntityParent>().DistinctOn(x => x.Id).Select(x => new { x.Id, x.Name });
        AssertDetachedDrives(
            distinctOn,
            PostgresDialect.Instance,
            static command => command.DistinctOn = null,
            "distinct on");

        var perParent = CreatePerParentCommand(sqlite);
        AssertDetachedDrives(
            perParent,
            SqliteDialect.Instance,
            static command => command.PerParentPaging = false,
            "row_number()");
    }

    private static void AssertDetachedDrives(
        QueryCommand command,
        ISqlDialect dialect,
        Action<QueryCommand> mutate,
        string fragment)
    {
        command.PrepareCommand(false, TestContext.Current.CancellationToken);
        var ir = QueryIrCommand.Capture(command);

        var before = Render(command, ir, dialect);
        before.Sql.Should().Contain(fragment);

        mutate(command);

        var detached = Render(command, ir, dialect);
        detached.Sql.Should().Be(before.Sql, "the captured view keeps rendering the original IR");
        SerializeParameters(detached.Parameters).Should().Be(SerializeParameters(before.Parameters));

        var mutated = Render(command, null, dialect);
        mutated.Sql.Should().NotBe(before.Sql, "a fresh capture must see the replacement");
    }

    [Fact]
    public void RenderingThroughTheIr_ShouldNotMutateThePackedShape()
    {
        using var clickHouse = CreateClickHouseContext();
        var command = clickHouse.From<IrArrayEntity>()
            .ArrayJoin(x => x.Tags)
            .LimitBy(2, x => x.Id)
            .Select(x => new { x.Id });
        command.PrepareCommand(false, TestContext.Current.CancellationToken);

        var before = QueryCommand.PreparedShape.Capture(command);
        var ir = QueryIrCommand.Capture(command);
        _ = Render(command, ir, ClickHouseDialect.Instance);

        var after = QueryCommand.PreparedShape.Capture(command);
        after!.Matches(before).Should().BeTrue(
            "rendering consumes the IR; it never rewrites the identity stream");
    }

    private static QueryCommand CreatePerParentCommand(SqliteDataContext ctx)
    {
        var child = ctx.From<EntityParent>()
            .OrderBy(x => x.Id)
            .Offset(1)
            .Limit(2)
            .ToCommand();
        child.PerParentPaging = true;
        child.PerParentPartition = (Expression<Func<EntityParent, int>>)(x => x.Id);
        return child;
    }

    [SqlTable("ir_array_entity")]
    public sealed class IrArrayEntity
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("tags")]
        public string[] Tags { get; set; } = [];

        [Column("nums")]
        public long[] Nums { get; set; } = [];
    }
}
