using FluentAssertions;
using NextORM.Core;

namespace NextORM.SqlServer.Tests;

/// <summary>
/// SQL generation of the batch surface on SQL Server (no database connection): the materialisation is
/// the <c>SELECT ... INTO</c> form, and the reading query follows in the same batch.
/// </summary>
public class BatchSqlGenerationTests
{
    [Fact]
    public void CreateTableThenQuery_ShouldRenderSelectIntoAndRead()
    {
        using var ctx = SqlServerTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .CreateTable("archive_ids", ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .Query(ctx.From("archive_ids").Select(t => new { Id = t["id"].AsInt }))
            .ToSql();

        sql.Should().Be("select id into archive_ids\n from simple_entity; select id\n from archive_ids");
    }

    [Fact]
    public void CreateTempTableThenQuery_ShouldThrow()
    {
        using var ctx = SqlServerTestContext.Create();

        var act = () => ctx.CreateBatchBuilder()
            .CreateTempTable("recent_ids", ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .Query(ctx.From("recent_ids").Select(t => new { Id = t["id"].AsInt }))
            .ToSql();

        act.Should().Throw<NotSupportedException>().WithMessage("*temporary table*");
    }

    [Fact]
    public void Dialect_ShouldReportBatchSupport()
    {
        using var ctx = SqlServerTestContext.Create();
        var dialect = ((DataContext)ctx).Dialect;

        dialect.SupportsBatch.Should().BeTrue();
        dialect.BatchUsesJoinedCommand.Should().BeTrue();
    }

    [Fact]
    public void Batch_UpdateThenQuery_ShouldJoinWithSemicolon()
    {
        using var ctx = SqlServerTestContext.Create();
        var value = 42;
        var min = 5;

        var sql = ctx.CreateBatchBuilder()
            .Update(ctx.CreateUpdateBuilder<ISimpleEntity>().Set(x => x.Id, value).Where(x => x.Id > min))
            .Query(ctx.From<ISimpleEntity>().Where(x => x.Id > min).Select(x => new { x.Id }))
            .ToSql();

        var statements = sql.Split("; ");
        statements.Should().HaveCount(2);
        statements[0].Should().Be("update simple_entity set id = @p0 where (id > @b0_min)");
        statements[1].Should().Be("select id\n from simple_entity\n where (id > @b1_min)");
    }

    [Fact]
    public void Batch_MutationThenTwoAddQueries_ShouldRenderBothSelectsInOrder()
    {
        using var ctx = SqlServerTestContext.Create();
        var value = 42;
        var min = 5;
        var max = 6;

        var sql = ctx.CreateBatchBuilder()
            .Update(ctx.CreateUpdateBuilder<ISimpleEntity>().Set(x => x.Id, value).Where(x => x.Id > min))
            .AddQuery(ctx.From<ISimpleEntity>().Where(x => x.Id > min).Select(x => new { x.Id }))
            .AddQuery(ctx.From<ISimpleEntity>().Where(x => x.Id < max).Select(x => new { x.Id }))
            .ToSql();

        var statements = sql.Split("; ");
        statements.Should().HaveCount(3);
        statements[0].Should().StartWith("update simple_entity set id = @p0");
        statements[1].Should().Contain("select id\n from simple_entity").And.Contain("@b1_min");
        statements[2].Should().Contain("select id\n from simple_entity").And.Contain("@b2_max");
    }

    [Fact]
    public void Batch_RawWithParameters_ShouldRenderVerbatimWithOriginalPlaceholderNames()
    {
        using var ctx = SqlServerTestContext.Create();

        // The parameterized form binds by name but never rewrites the text: `@p` stays `@p`
        // instead of being renumbered into the batch's generated `b{i}_…`/`p{i}` scheme.
        var sql = ctx.CreateBatchBuilder()
            .Raw("insert into #r (id) exec dbo.nextorm649_proc @p", [new ProcedureParameter("p", 2)])
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        sql.Should().Be("insert into #r (id) exec dbo.nextorm649_proc @p; select id\n from simple_entity");
    }

    [Fact]
    public void Batch_RawWithParameters_CaseVariantNames_ShouldThrowAsOneEffectiveName()
    {
        using var ctx = SqlServerTestContext.Create();

        // SQL Server binds @P and @p to one variable (case-insensitive), so they collide.
        var batch = ctx.CreateBatchBuilder()
            .Raw("insert into #r (id) values (@P)", [new ProcedureParameter("P", 1)])
            .Raw("insert into #r (id) values (@p)", [new ProcedureParameter("p", 2)])
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }));

        var act = () => batch.ToSql();

        act.Should().Throw<InvalidOperationException>().WithMessage("*conflicts*");
    }
}
