using System.Text.Json;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Postgres;
using NextORM.Sqlite;

namespace NextORM.Core.Tests;

/// <summary>
/// Phase 4b.6: the query roots embedded in a DML statement (the predicate of an update/delete and the
/// source/join tree of a joined mutation) are rendered from the same canonical <see cref="QueryIrCommand"/>
/// view the identity writer serialises. Mutations themselves have no plan-identity axis, so the corpus
/// proves the renderer reads the view and that DML rendering never rewrites the packed shape.
/// </summary>
public sealed class IrDmlDifferentialTests
{
    private static SqliteDataContext CreateSqliteContext()
        => new("Data Source=:memory:", new DataContextBuilder());

    private static PostgresDataContext CreatePostgresContext()
        => new("Host=localhost;Database=nextorm;Username=nextorm;Password=nextorm", new DataContextBuilder());

    private static QueryPlanner CreatePlanner(IDataContext context)
        => new(
            context,
            static () => SqliteDialect.Instance,
            context.GetType(),
            new ProviderHooks(
                static (_, parameter) => parameter,
                static (_, name, value) => new SqliteParameter(name, value ?? DBNull.Value),
                static (name, value) => new SqliteParameter(name, value ?? DBNull.Value)),
            new LoggingOptions(null));

    private static string SerializeParameters(IEnumerable<Parameter> parameters)
        => JsonSerializer.Serialize(parameters.Select(static p => new { p.Name, p.Value }));

    private static (string Sql, List<Parameter> Parameters) RenderJoin(
        SqlBuilder builder,
        UpdateJoinCommand? update,
        DeleteJoinCommand? delete,
        in QueryIrCommand ir)
        => update is not null
            ? builder.MakeUpdateJoin(update, in ir)
            : builder.MakeDeleteJoin(delete!, in ir);

    private static SqlBuildContext CreateJoinContext(
        ISqlDialect dialect,
        QueryCommand source,
        List<Parameter> parameters)
        => new()
        {
            Dialect = dialect,
            ParamMode = false,
            Params = parameters,
            ColumnsProvider = new DefaultColumnsProvider(),
            QueryProvider = source,
            ParameterProvider = new DefaultParameterProvider(),
            AliasProvider = new DefaultAliasProvider(),
            QuoteIdentifiers = source.ResolvedQuoteIdentifiers,
            NamingConvention = source.ResolvedNamingConvention,
            KeywordCase = source.ResolvedKeywordCase,
            MetadataProvider = new DefaultEntityMetadataProvider(),
        };

    [Fact]
    public void Predicate_ShouldRenderByteIdenticallyFromIrAndCommand()
    {
        using var context = CreateSqliteContext();
        var planner = CreatePlanner(context);

        var update = context.From<EntityParent>()
            .Where(x => x.Id > 5 && x.Name == "a")
            .ToCommand();
        update.PrepareCommand(false, TestContext.Current.CancellationToken);

        var ir = QueryIrCommand.Capture(update);
        var fromIr = planner.RenderPredicateCore(
            update, null, null, string.Empty, null, false, null, false, in ir);
        var fromCommand = planner.RenderPredicate(update);

        fromIr.Sql.Should().Be(fromCommand.Sql);
        SerializeParameters(fromIr.Parameters).Should().Be(SerializeParameters(fromCommand.Parameters));
        fromIr.Sql.Should().Contain("id > 5");
    }

    [Fact]
    public void DetachedIr_ShouldDrivePredicateAfterCommandMutation()
    {
        using var context = CreateSqliteContext();
        var planner = CreatePlanner(context);

        var command = context.From<EntityParent>()
            .Where(x => x.Id > 5 && x.Name == "a")
            .ToCommand();
        command.PrepareCommand(false, TestContext.Current.CancellationToken);
        var ir = QueryIrCommand.Capture(command);

        var before = planner.RenderPredicateCore(
            command, null, null, string.Empty, null, false, null, false, in ir);
        before.Sql.Should().NotBeEmpty();

        command.PreparedCondition = null;

        var detached = planner.RenderPredicateCore(
            command, null, null, string.Empty, null, false, null, false, in ir);
        detached.Sql.Should().Be(before.Sql, "the captured view keeps rendering the original IR");
        SerializeParameters(detached.Parameters).Should().Be(SerializeParameters(before.Parameters));

        planner.RenderPredicate(command).Sql.Should().BeEmpty("a fresh capture sees the removed predicate");
    }

    [Fact]
    public void JoinedUpdate_ShouldRenderByteIdenticallyFromIrAndCommand()
    {
        using var context = CreateSqliteContext();
        var builder = context.From<EntityParent>()
            .Join(context.From<EntityParent>(), (a, b) => a.Id == b.Id)
            .CreateUpdateJoinBuilder()
            .Set(p => p.Item1.Name, "x")
            .Where(p => p.Item1.Id > 1);

        var command = builder.BuildCommand();
        var source = command.Source;
        source.PrepareCommand(false, TestContext.Current.CancellationToken);
        var ir = QueryIrCommand.Capture(source);

        var parameters = new List<Parameter>();
        var build = CreateJoinContext(SqliteDialect.Instance, source, parameters);
        var (sql, _) = new SqlBuilder(in build).MakeUpdateJoin(command, in ir);

        sql.Should().Be(builder.ToSql());
    }

    [Fact]
    public void JoinedDelete_ShouldRenderByteIdenticallyFromIrAndCommand()
    {
        using var context = CreatePostgresContext();
        var builder = context.From<EntityParent>()
            .Join(context.From<EntityParent>(), (a, b) => a.Id == b.Id)
            .CreateDeleteJoinBuilder()
            .Returning(p => new { p.Item1.Id });

        var command = (DeleteJoinCommand)builder.BuildMutationCommand();
        var source = command.Source;
        source.PrepareCommand(false, TestContext.Current.CancellationToken);
        var ir = QueryIrCommand.Capture(source);

        var parameters = new List<Parameter>();
        var build = CreateJoinContext(PostgresDialect.Instance, source, parameters);
        var (sql, _) = new SqlBuilder(in build).MakeDeleteJoin(command, in ir);

        sql.Should().Be(builder.ToSql());
    }

    [Fact]
    public void DetachedIr_ShouldDriveJoinedRootsAfterCommandMutation()
    {
        using var context = CreateSqliteContext();
        var command = context.From<EntityParent>()
            .Join(context.From<EntityParent>(), (a, b) => a.Id == b.Id)
            .CreateUpdateJoinBuilder()
            .Set(p => p.Item1.Name, "x")
            .Where(p => p.Item1.Id > 1)
            .BuildCommand();
        var source = command.Source;
        source.PrepareCommand(false, TestContext.Current.CancellationToken);
        var ir = QueryIrCommand.Capture(source);

        var parameters = new List<Parameter>();
        var firstBuild = Build();
        var before = new SqlBuilder(in firstBuild).MakeUpdateJoin(command, in ir).Sql;
        before.Should().Contain("where");

        source.PreparedCondition = null;

        var detachedBuild = Build();
        var detached = new SqlBuilder(in detachedBuild).MakeUpdateJoin(command, in ir).Sql;
        detached.Should().Be(before, "the captured view keeps rendering the original predicate");

        var freshBuild = Build();
        var fresh = new SqlBuilder(in freshBuild)
            .MakeUpdateJoin(command, QueryIrCommand.Capture(source)).Sql;
        fresh.Should().NotBe(before, "a fresh capture sees the removed predicate");

        SqlBuildContext Build()
        {
            parameters.Clear();
            return CreateJoinContext(SqliteDialect.Instance, source, parameters);
        }
    }

    [Fact]
    public void RenderingThroughTheIr_ShouldNotMutateThePackedShape()
    {
        using var context = CreateSqliteContext();
        var command = context.From<EntityParent>()
            .Join(context.From<EntityParent>(), (a, b) => a.Id == b.Id)
            .CreateUpdateJoinBuilder()
            .Set(p => p.Item1.Name, "x")
            .Where(p => p.Item1.Id > 1)
            .BuildCommand();
        var source = command.Source;
        source.PrepareCommand(false, TestContext.Current.CancellationToken);

        var before = QueryCommand.PreparedShape.Capture(source);
        var ir = QueryIrCommand.Capture(source);
        var build = CreateJoinContext(SqliteDialect.Instance, source, []);
        _ = new SqlBuilder(in build).MakeUpdateJoin(command, in ir);

        var after = QueryCommand.PreparedShape.Capture(source);
        after!.Matches(before).Should().BeTrue(
            "rendering consumes the IR; it never rewrites the identity stream");
    }
}
