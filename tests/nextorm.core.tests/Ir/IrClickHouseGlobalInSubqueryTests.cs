using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Core.Tests;

/// <summary>
/// #588 (FU-C6): the ClickHouse <c>global_in</c> subquery overload is served by the decoded
/// IR path for the single Column-left predicate form, instead of the authored fallback.
/// The oracle is the ordered decoded-emission pair bound to the outer command plus the
/// rendered predicate text; the neighbouring value-list overload and the plain predicate
/// keep their existing decoded rendering (covered by the baseline tests in
/// <see cref="IrTypedOperationTests"/>).
/// </summary>
[Collection("Query cache controls")]
public sealed class IrClickHouseGlobalInSubqueryTests
{
    private static SqliteDataContext CreateContext()
        => new("Data Source=:memory:", new DataContextBuilder());

    private static QueryAnalysis Prepare(QueryCommand command)
    {
        command.PrepareCommand(false, TestContext.Current.CancellationToken);
        return command.Prep!.Analysis!;
    }

    private static SqlBuildContext CreateBuild(QueryCommand command, ISqlDialect dialect)
        => new()
        {
            Dialect = dialect,
            Params = [],
            ColumnsProvider = new DefaultColumnsProvider(),
            QueryProvider = command,
            ParameterProvider = new DefaultParameterProvider(),
            AliasProvider = new DefaultAliasProvider(),
        };

    private static (string Sql, List<QueryIrDiagnostics.Stage> Stages) RenderWhereDecoded(
        QueryCommand command, ISqlDialect dialect)
    {
        var root = Prepare(command).Roots.Where!;
        var build = CreateBuild(command, dialect);
        build.ColumnsProvider.Add(typeof(TypedOpEntity), false);
        var stages = new List<QueryIrDiagnostics.Stage>();
        using var observation = QueryIrDiagnostics.Observe(item =>
        {
            if (ReferenceEquals(item.Command, command))
                stages.Add(item.Stage);
        });
        using var visitor = build.CreateWhereVisitor(typeof(TypedOpEntity), 0, true);
        CompilerTestEmit.TryEmit(visitor, root, predicate: true).Should().BeTrue(
            "the single global_in subquery predicate is served by the decoded IR path");
        return (visitor.ToString(), stages);
    }

    [Fact]
    public void SubqueryGlobalIn_SingleColumnPredicate_RendersFromDecodedIr()
    {
        using var ctx = CreateContext();
        var subquery = ctx.From<TypedOpEntity>().Where(row => row.Id > 1).Select(row => row.Id);
        var command = ctx.From<TypedOpEntity>()
            .Where(row => SqlFunctions.ClickHouse.global_in(row.Id, subquery))
            .Select(row => row.Id);

        var (sql, stages) = RenderWhereDecoded(command, ClickHouseDialect.Instance);

        var callIndex = stages.IndexOf(QueryIrDiagnostics.Stage.DecodedSqlCallEmitted);
        var predicateIndex = stages.IndexOf(QueryIrDiagnostics.Stage.DecodedSqlPredicateEmitted);
        callIndex.Should().BeGreaterThanOrEqualTo(0, "the outer command emits the decoded call");
        predicateIndex.Should().BeGreaterThan(callIndex, "the decoded predicate emission follows the call emission");
        var normalized = string.Join(" ", sql.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries));
        normalized.Should().Be("id global in (select id from ir_typed_op_entity where (id > 1))");
    }

    [Fact]
    public void SubqueryGlobalIn_ComputedLeftOperand_IsRefusedByIr()
    {
        using var ctx = CreateContext();
        var subquery = ctx.From<TypedOpEntity>().Where(row => row.Id > 1).Select(row => row.Id);
        var command = ctx.From<TypedOpEntity>()
            .Where(row => SqlFunctions.ClickHouse.global_in(row.Id + 1, subquery))
            .Select(row => row.Id);
        var root = Prepare(command).Roots.Where!;
        var build = CreateBuild(command, ClickHouseDialect.Instance);
        build.ColumnsProvider.Add(typeof(TypedOpEntity), false);

        using var visitor = build.CreateWhereVisitor(typeof(TypedOpEntity), 0, true);
        CompilerTestEmit.TryEmit(visitor, root, predicate: true).Should().BeFalse(
            "only a Column left operand is in scope for the IR subquery branch; other shapes keep the authored fallback");
    }

    [Fact]
    public void SubqueryGlobalIn_OnDialectWithoutGlobalPredicates_Throws()
    {
        using var ctx = CreateContext();
        var subquery = ctx.From<TypedOpEntity>().Where(row => row.Id > 1).Select(row => row.Id);
        var command = ctx.From<TypedOpEntity>()
            .Where(row => SqlFunctions.ClickHouse.global_in(row.Id, subquery))
            .Select(row => row.Id);
        var root = Prepare(command).Roots.Where!;
        var build = CreateBuild(command, SqliteDialect.Instance);
        build.ColumnsProvider.Add(typeof(TypedOpEntity), false);

        using var visitor = build.CreateWhereVisitor(typeof(TypedOpEntity), 0, true);
        FluentActions.Invoking(() => CompilerTestEmit.TryEmit(visitor, root, predicate: true))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*GLOBAL IN predicate is not supported by this provider*");
    }
}
