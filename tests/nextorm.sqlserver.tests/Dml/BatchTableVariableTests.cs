using FluentAssertions;
using NextORM.Core;

namespace NextORM.SqlServer.Tests;

public sealed class BatchTableVariableTests
{
    [Fact]
    public void RendersIndependentSchemasAndOrderedNamedProcedureInputs()
    {
        using var ctx = SqlServerTestContext.Create();
        var batch = ctx.CreateBatchBuilder();
        var left = batch.DeclareTableVariable<Row>("@r", schema =>
        {
            schema.Property(x => x.Id).HasName("renamed");
            schema.Property(x => x.Amount).DecimalPrecision(12, 3);
            schema.Property(x => x.Label).HasLength(40).IsNullable(false);
        });
        var right = batch.DeclareTableVariable<Row>("other");
        batch.InsertInto(left, x => new { x.Id, x.Amount }).FromProcedure("dbo.GetRows", new ProcedureParameter("p", 42));
        batch.InsertInto(right, x => x.Id).FromProcedure("dbo.GetRows", new ProcedureParameter("@p", 73));
        batch.AddQuery(batch.From(left).Where(x => x.Id > 0).Select(x => x.Id));
        batch.AddQuery(batch.From(right).Select(x => x.Id));

        var statements = batch.ToSql().Split("; ");
        statements.Should().HaveCount(6);
        statements[0].Should().Be("declare @r table ([renamed] int not null, [Amount] decimal(12,3) not null, [Label] nvarchar(40) not null)");
        statements[1].Should().Be("declare @other table ([Id] int not null, [Amount] decimal(38,18) not null, [Label] nvarchar(max) null)");
        statements[2].Should().Be("insert into @r ([renamed], [Amount]) exec [dbo].[GetRows] @p = @b2_tv0");
        statements[3].Should().Be("insert into @other ([Id]) exec [dbo].[GetRows] @p = @b3_tv0");
        statements[4].Should().Contain("from @r").And.Contain("[renamed]");
        statements[5].Should().Contain("from @other");
    }

    [Fact]
    public void WritesBothInsertFormsThenUpdatesAndDeletesUsingTheLocalColumn()
    {
        using var ctx = SqlServerTestContext.Create();
        var batch = ctx.CreateBatchBuilder();
        var variable = batch.DeclareTableVariable<Row>("r", s => s.Property(x => x.Id).HasName("local_id"));
        var insert = batch.InsertInto(variable, x => new { x.Id, x.Amount });
        insert.FromValues(new Row { Id = 1, Amount = 3 });
        insert.FromSelect(batch.From(variable).Where(x => x.Id == 1).Select(x => new { Id = x.Id + 1, x.Amount }));
        batch.Update(variable, x => x.Amount, 4m, x => x.Id == 2);
        batch.Delete(variable, x => x.Id == 1);
        var statements = batch.Query(batch.From(variable).Select(x => x.Id)).ToSql().Split("; ");
        statements.Should().HaveCount(6);
        statements[1].Should().StartWith("insert into @r ([local_id], [Amount]) values (");
        statements[2].Should().StartWith("insert into @r ([local_id], [Amount]) select ").And.Contain("from @r").And.Contain("where");
        statements[3].Should().StartWith("update @r set [Amount] = ").And.Contain(" where ").And.Contain("[local_id]");
        statements[4].Should().StartWith("delete from @r").And.Contain(" where ").And.Contain("[local_id]");
    }

    [Fact]
    public void JoinsSameRowTypeUsingEachDeclarationsOwnColumnNames()
    {
        using var ctx = SqlServerTestContext.Create();
        var batch = ctx.CreateBatchBuilder();
        var left = batch.DeclareTableVariable<Row>("l", s => s.Property(x => x.Id).HasName("left_id"));
        var right = batch.DeclareTableVariable<Row>("r", s => s.Property(x => x.Id).HasName("right_id"));
        var query = batch.From(left).Join(batch.From(right), (a, b) => a.Id == b.Id)
            .Select(x => new { Left = x.Item1.Id, Right = x.Item2.Id });
        var sql = batch.Query(query).ToSql();
        sql.Should().Contain("t1.[left_id]").And.Contain("t2.[right_id]").And.Contain("on t1.[left_id] = t2.[right_id]");
    }

    [Fact]
    public void ReadsAWholeMappedRowAndRejectsCollidingParameterNamesBeforeExecution()
    {
        using var ctx = SqlServerTestContext.Create();
        var batch = ctx.CreateBatchBuilder();
        var variable = batch.DeclareTableVariable<Row>("r", s => s.Property(x => x.Id).HasName("local_id"));
        batch.Query(batch.From(variable).Select(x => x)).ToSql()
            .Should().Contain("select [local_id], [Amount], [Label]").And.Contain("from @r");

        var collision = ctx.CreateBatchBuilder();
        var destination = collision.DeclareTableVariable<Row>("r");
        collision.InsertInto(destination, x => x.Id).FromProcedure("dbo.GetRows", new ProcedureParameter("arg", 55));
        collision.DeclareTableVariable<Row>("b1_tv0");
        var terminal = collision.Query(collision.From(destination).Select(x => x.Id));
        FluentActions.Invoking(() => terminal.ToSql())
            .Should().Throw<InvalidOperationException>().WithMessage("*conflicts with a bound batch parameter*");
    }

    [Fact]
    public void RefusesSameNamedForeignSourceAndMalformedDeclarations()
    {
        using var ctx = SqlServerTestContext.Create();
        var owner = ctx.CreateBatchBuilder();
        var foreign = ctx.CreateBatchBuilder();
        var variable = owner.DeclareTableVariable<Row>("r");
        foreign.DeclareTableVariable<Row>("r");
        var query = owner.From(variable).Select(x => x.Id);
        FluentActions.Invoking(() => foreign.From(variable)).Should().Throw<InvalidOperationException>().WithMessage("*different batch*");
        FluentActions.Invoking(() => foreign.AddQuery(query)).Should().Throw<InvalidOperationException>().WithMessage("*different batch*");
        FluentActions.Invoking(() => owner.DeclareTableVariable<Row>("R")).Should().Throw<InvalidOperationException>().WithMessage("*already registered*");
        FluentActions.Invoking(() => owner.DeclareTableVariable<Row>("bad.name")).Should().Throw<ArgumentException>().WithParameterName("variableName");
        FluentActions.Invoking(() => owner.DeclareTableVariable<Row>("invalid", s => s.Property(x => x.Id).HasLength(20)))
            .Should().Throw<ArgumentException>().WithMessage("*Invalid length*");
        FluentActions.Invoking(() => owner.InsertInto(variable, x => x.Id).FromProcedure("dbo..GetRows"))
            .Should().Throw<ArgumentException>().WithParameterName("procedureName");
        FluentActions.Invoking(() => owner.InsertInto(variable, x => x.Id).FromProcedure("dbo.GetRows",
            new ProcedureParameter("p", 1), new ProcedureParameter("@P", 2)))
            .Should().Throw<ArgumentException>().WithMessage("*distinct, valid names*");
    }

    public sealed class Row
    {
        public int Id { get; set; }
        public decimal Amount { get; set; }
        public string? Label { get; set; }
    }
}
