using FluentAssertions;
using NextORM.Core;

namespace NextORM.Postgres.Tests;

/// <summary>
/// SQL generation of the batch surface on PostgreSQL (no database connection): the CTAS statement and
/// the reading query share one parameter sequence, and a captured member is prefixed per statement so
/// two statements capturing the same variable do not collide.
/// </summary>
public class BatchSqlGenerationTests
{
    [Fact]
    public void CreateTempTableThenQuery_ShouldRenderCreateAndReadAsOneBatch()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .CreateTempTable("recent_ids", ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .Query(ctx.From("recent_ids").Select(t => new { Id = t["id"].AsInt }))
            .ToSql();

        sql.Should().Be("create temporary table recent_ids as select id\n from simple_entity; select id\n from recent_ids");
    }

    [Fact]
    public void CreateTempTableThenQuery_WithCapturedParameter_ShouldPrefixTheParameter()
    {
        using var ctx = PostgresTestContext.Create();
        var min = 5;

        var sql = ctx.CreateBatchBuilder()
            .CreateTempTable("recent_ids", ctx.From<ISimpleEntity>().Where(x => x.Id > min).Select(x => new { x.Id }))
            .Query(ctx.From("recent_ids").Select(t => new { Id = t["id"].AsInt }))
            .ToSql();

        sql.Should().Be("create temporary table recent_ids as select id\n from simple_entity\n where (id > @b0_min); select id\n from recent_ids");
    }

    [Fact]
    public void CreateTableThenQuery_ShouldRenderPersistentCreateAndRead()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .CreateTable("archive_ids", ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .Query(ctx.From("archive_ids").Select(t => new { Id = t["id"].AsInt }))
            .ToSql();

        sql.Should().Be("create table archive_ids as select id\n from simple_entity; select id\n from archive_ids");
    }

    [Fact]
    public void Batch_CapturedMemberName_ShouldBePrefixedPerStatement()
    {
        using var ctx = PostgresTestContext.Create();
        var min = 5;

        var sql = ctx.CreateBatchBuilder()
            .CreateTempTable("recent_ids", ctx.From<ISimpleEntity>().Where(x => x.Id > min).Select(x => new { x.Id }))
            .Query(ctx.From<ISimpleEntity>().Where(x => x.Id > min).Select(x => new { x.Id }))
            .ToSql();

        sql.Should().Contain("@b0_min");
        sql.Should().Contain("@b1_min");
    }

    [Fact]
    public void Batch_MultipleMaterialisations_ShouldPrecedeTheResult()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .CreateTempTable("first_ids", ctx.From<ISimpleEntity>().Where(x => x.Id > 1).Select(x => new { x.Id }))
            .CreateTempTable("second_ids", ctx.From("first_ids").Select(t => new { Id = t["id"].AsInt }))
            .Query(ctx.From("second_ids").Select(t => new { Id = t["id"].AsInt }))
            .ToSql();

        var statements = sql.Split("; ");
        statements.Should().HaveCount(3);
        statements[0].Should().StartWith("create temporary table first_ids as ");
        statements[1].Should().Be("create temporary table second_ids as select id\n from first_ids");
        statements[2].Should().Be("select id\n from second_ids");
    }

    [Fact]
    public void Batch_MaterialisationAfterQuery_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var batch = ctx.CreateBatchBuilder();
        batch.Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }));

        var act = () => batch.CreateTempTable("late_ids", ctx.From<ISimpleEntity>().Select(x => new { x.Id }));

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Batch_SecondQuery_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var batch = ctx.CreateBatchBuilder();
        batch.Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }));

        var act = () => batch.Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }));

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Dialect_ShouldReportBatchSupport()
    {
        using var ctx = PostgresTestContext.Create();
        var dialect = ((DataContext)ctx).Dialect;

        dialect.SupportsBatch.Should().BeTrue();
        dialect.BatchUsesJoinedCommand.Should().BeFalse();
    }

    [Fact]
    public void Batch_StatementFromAnotherContext_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        using var other = PostgresTestContext.Create();
        var batch = ctx.CreateBatchBuilder();

        var act = () => batch.Query(other.From<ISimpleEntity>().Select(x => new { x.Id }));

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Batch_UpdateThenQuery_ShouldShareParameterSequence()
    {
        using var ctx = PostgresTestContext.Create();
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
        using var ctx = PostgresTestContext.Create();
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
    public void Batch_InsertThenQuery_ShouldRenderInsertFirst()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .Insert(ctx.CreateInsertBuilder<IInsertEntity>().Value(x => x.Name, "a").Value(x => x.Age, 5))
            .Query(ctx.From<IInsertEntity>().Select(x => new { x.Name }))
            .ToSql();

        var statements = sql.Split("; ");
        statements.Should().HaveCount(2);
        statements[0].Should().Be("insert into insert_entity (name, age) values (@p0, @p1)");
        statements[1].Should().Be("select name\n from insert_entity");
    }

    [Fact]
    public void Batch_DeleteThenQuery_ShouldPrefixTheCapturedMember()
    {
        using var ctx = PostgresTestContext.Create();
        var max = 5;

        var sql = ctx.CreateBatchBuilder()
            .Delete(ctx.CreateDeleteBuilder<ISimpleEntity>().Where(x => x.Id > max))
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        var statements = sql.Split("; ");
        statements.Should().HaveCount(2);
        statements[0].Should().Be("delete from simple_entity where (id > @b0_max)");
        statements[1].Should().Be("select id\n from simple_entity");
    }

    [Fact]
    public void Batch_TruncateThenQuery_ShouldRenderTruncateFirst()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .Truncate(ctx.CreateTruncateBuilder<ISimpleEntity>())
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        var statements = sql.Split("; ");
        statements.Should().HaveCount(2);
        statements[0].Should().Be("truncate table simple_entity");
        statements[1].Should().Be("select id\n from simple_entity");
    }

    [Fact]
    public void Batch_MergeThenQuery_ShouldRenderUpsertFirstWithBoundParameters()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .Merge(ctx.CreateMergeBuilder<IMergeEntity>()
                .Using(new MergeEntity { Id = 1, Name = "a", Age = 5 })
                .OnKeys()
                .WhenMatchedUpdate()
                .WhenNotMatchedInsert())
            .Query(ctx.From<IMergeEntity>().Select(x => new { x.Id, x.Name }))
            .ToSql();

        var statements = sql.Split("; ");
        statements.Should().HaveCount(2);
        statements[0].Should().Be("insert into merge_entity (id, name, age) values (@p0, @p1, @p2) on conflict (id) do update set name = excluded.name, age = excluded.age");
        statements[1].Should().Be("select id, name\n from merge_entity");
        statements[0].Should().NotContain("'a'", "the source value is a bound parameter, never an interpolated literal");
    }

    [Fact]
    public void Batch_MergeThenQuery_WithCapturedMember_ShouldPrefixTheCapturedMemberPerStatement()
    {
        using var ctx = PostgresTestContext.Create();
        var min = 5;

        var sql = ctx.CreateBatchBuilder()
            .Merge(ctx.CreateMergeBuilder<IMergeEntity>()
                .Using(new MergeEntity { Id = 1, Name = "a", Age = 5 })
                .OnKeys()
                .WhenMatchedUpdate()
                .WhenNotMatchedInsert())
            .Query(ctx.From<IMergeEntity>().Where(x => x.Id > min).Select(x => new { x.Id }))
            .ToSql();

        var statements = sql.Split("; ");
        statements.Should().HaveCount(2);
        statements[0].Should().Contain("on conflict (id) do update");
        statements[1].Should().Contain("@b1_min");
    }

    [Fact]
    public void Batch_MergeCallback_ShouldRenderTheUpsertStep()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .Merge<IMergeEntity>(merge => merge
                .Using(new MergeEntity { Id = 1, Name = "a", Age = 5 })
                .OnKeys()
                .WhenMatchedUpdate()
                .WhenNotMatchedInsert())
            .Query(ctx.From<IMergeEntity>().Select(x => new { x.Id }))
            .ToSql();

        var statements = sql.Split("; ");
        statements.Should().HaveCount(2);
        statements[0].Should().StartWith("insert into merge_entity (id, name, age) values (@p0, @p1, @p2) on conflict (id) do update");
        statements[1].Should().Be("select id\n from merge_entity");
    }

    [Fact]
    public void Batch_MergeThenInsertThenQuery_ShouldRenderStepsInDeclarationOrder()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .Merge(ctx.CreateMergeBuilder<IMergeEntity>()
                .Using(new MergeEntity { Id = 1, Name = "a", Age = 5 })
                .OnKeys()
                .WhenMatchedUpdate()
                .WhenNotMatchedInsert())
            .Insert(ctx.CreateInsertBuilder<IInsertEntity>().Value(x => x.Name, "b").Value(x => x.Age, 6))
            .Query(ctx.From<IMergeEntity>().Select(x => new { x.Id }))
            .ToSql();

        var statements = sql.Split("; ");
        statements.Should().HaveCount(3);
        statements[0].Should().Contain("on conflict (id) do update", "the merge step is declared first");
        statements[1].Should().Be("insert into insert_entity (name, age) values (@p3, @p4)", "the insert step follows and continues the shared parameter sequence");
        statements[2].Should().Be("select id\n from merge_entity");
    }

    [Fact]
    public void Batch_MergeAfterQuery_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var batch = ctx.CreateBatchBuilder();
        batch.Query(ctx.From<IMergeEntity>().Select(x => new { x.Id }));

        var act = () => batch.Merge(ctx.CreateMergeBuilder<IMergeEntity>()
            .Using(new MergeEntity { Id = 1, Name = "a", Age = 5 })
            .OnKeys()
            .WhenMatchedUpdate()
            .WhenNotMatchedInsert());

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Batch_MergeFromAnotherContext_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        using var other = PostgresTestContext.Create();

        var act = () => ctx.CreateBatchBuilder().Merge(other.CreateMergeBuilder<IMergeEntity>()
            .Using(new MergeEntity { Id = 1, Name = "a", Age = 5 })
            .OnKeys()
            .WhenMatchedUpdate()
            .WhenNotMatchedInsert());

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Batch_ExecuteAfterQuery_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        var batch = ctx.CreateBatchBuilder();
        batch.Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }));

        var act = () => batch.Update(ctx.CreateUpdateBuilder<ISimpleEntity>().Set(x => x.Id, 1));

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Batch_MutationFromAnotherContext_ShouldThrow()
    {
        using var ctx = PostgresTestContext.Create();
        using var other = PostgresTestContext.Create();

        var act = () => ctx.CreateBatchBuilder().Update(other.CreateUpdateBuilder<ISimpleEntity>().Set(x => x.Id, 1));

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Batch_Default_ShouldRenderStatementsOnOneLine()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .CreateTempTable("first_ids", ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .Query(ctx.From("first_ids").Select(t => new { Id = t["id"].AsInt }))
            .ToSql();

        sql.Should().Contain("; ");
        sql.Should().NotContain(";\n");
    }

    [Fact]
    public void Batch_Multiline_ShouldPlaceEachStatementOnItsOwnLine()
    {
        using var ctx = PostgresTestContext.CreateMultiline();

        var sql = ctx.CreateBatchBuilder()
            .CreateTempTable("first_ids", ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .Query(ctx.From("first_ids").Select(t => new { Id = t["id"].AsInt }))
            .ToSql();

        sql.Should().Contain(";\n");
        sql.Should().NotContain("; ");
        sql.Split(";\n").Should().HaveCount(2);
    }

    [Fact]
    public void Batch_RawWithParameters_ShouldRenderVerbatimWithOriginalPlaceholderNames()
    {
        using var ctx = PostgresTestContext.Create();

        // The parameterized form binds by name but never rewrites the text: `@p` stays `@p`
        // instead of being renumbered into the batch's generated `b{i}_…`/`p{i}` scheme.
        var sql = ctx.CreateBatchBuilder()
            .Raw("insert into archive (id) values (@p)", [new ProcedureParameter("p", 42)])
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        sql.Should().Be("insert into archive (id) values (@p); select id\n from simple_entity");
    }

    [Fact]
    public void Batch_RawWithParameters_CaseVariantNames_ShouldThrowAsOneEffectiveName()
    {
        using var ctx = PostgresTestContext.Create();

        // Npgsql binds @P and @p to one parameter (case-insensitive), so they collide.
        var batch = ctx.CreateBatchBuilder()
            .Raw("insert into archive (id) values (@P)", [new ProcedureParameter("P", 1)])
            .Raw("insert into archive (id) values (@p)", [new ProcedureParameter("p", 2)])
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }));

        var act = () => batch.ToSql();

        act.Should().Throw<InvalidOperationException>().WithMessage("*conflicts*");
    }
}
