using System.Data;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

/// <summary>
/// SQL generation of the batch surface on SQLite (no database connection). SQLite has no
/// <see cref="System.Data.Common.DbBatch"/>, so the statements are rendered as one <c>;</c>-joined
/// command; a DML step shares the batch's parameter sequence, and <c>TRUNCATE</c> is rejected.
/// </summary>
public class BatchSqlGenerationTests
{
    [Fact]
    public void Batch_UpdateThenQuery_ShouldJoinWithSemicolon()
    {
        using var ctx = SqliteTestContext.Create();
        var value = 42;
        var min = 5;

        var sql = ctx.CreateBatchBuilder()
            .Update(ctx.CreateUpdateBuilder<ISimpleEntity>().Set(x => x.Id, value).Where(x => x.Id > min))
            .Query(ctx.From<ISimpleEntity>().Where(x => x.Id > min).Select(x => new { x.Id }))
            .ToSql();

        var statements = sql.Split("; ");
        statements.Should().HaveCount(2);
        statements[0].Should().Be("update simple_entity set id = $p0 where (id > $b0_min)");
        statements[1].Should().Be("select id\n from simple_entity\n where (id > $b1_min)");
    }

    [Fact]
    public void Batch_LambdaOverloads_ShouldRejectNullCallbacksAndResults()
    {
        using var ctx = SqliteTestContext.Create();
        var batch = ctx.CreateBatchBuilder();

        FluentActions.Invoking(() => batch.Insert<ISimpleEntity>(configure: null!))
            .Should().Throw<ArgumentNullException>().WithParameterName("configure");
        FluentActions.Invoking(() => batch.Query<int>(buildQuery: null!))
            .Should().Throw<ArgumentNullException>().WithParameterName("buildQuery");

        // Null literals must still bind to the existing overloads.
        FluentActions.Invoking(() => batch.Insert<ISimpleEntity>(null!))
            .Should().Throw<ArgumentNullException>().WithParameterName("insert");
        FluentActions.Invoking(() => batch.Query<int>(null!))
            .Should().Throw<ArgumentNullException>().WithParameterName("query");

        FluentActions.Invoking(() => batch.Insert<ISimpleEntity>(_ => null!))
            .Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => batch.Query<int>(_ => null!))
            .Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Batch_LambdaOverloads_ShouldRejectStepsFromAnotherContext()
    {
        using var ctx = SqliteTestContext.Create();
        using var other = SqliteTestContext.Create();
        var batch = ctx.CreateBatchBuilder();

        FluentActions.Invoking(() => batch.Insert<ISimpleEntity>(_ =>
                other.CreateInsertBuilder<ISimpleEntity>().Value(x => x.Id, 42)))
            .Should().Throw<ArgumentException>().WithMessage("*different data context*");
        FluentActions.Invoking(() => batch.Query(_ => other.From<ISimpleEntity>().Select(x => x.Id)))
            .Should().Throw<ArgumentException>().WithMessage("*different data context*");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Batch_LambdaOverloads_ShouldRejectStepsAfterResultWithoutInvokingCallbacks(bool terminal)
    {
        using var ctx = SqliteTestContext.Create();
        var batch = ctx.CreateBatchBuilder();
        var command = ctx.From<ISimpleEntity>().Select(x => x.Id);
        if (terminal)
        {
            batch.Query(db => db.From<ISimpleEntity>().Select(x => x.Id));
            FluentActions.Invoking(() => batch.AddQuery(command))
                .Should().Throw<InvalidOperationException>().WithMessage("*ended with Query()*");
        }
        else
        {
            batch.AddQuery(command);
        }

        FluentActions.Invoking(() => batch.Insert<ISimpleEntity>(_ => throw new NotSupportedException()))
            .Should().Throw<InvalidOperationException>().WithMessage("*result-bearing query*");
        FluentActions.Invoking(() => batch.Query<int>(_ => throw new NotSupportedException()))
            .Should().Throw<InvalidOperationException>().WithMessage("*result-bearing query*");
    }

    [Fact]
    public void Batch_MutationThenTwoAddQueries_ShouldRenderBothSelectsInOrder()
    {
        using var ctx = SqliteTestContext.Create();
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
        statements[0].Should().StartWith("update simple_entity set id = $p0");
        statements[1].Should().Contain("select id\n from simple_entity").And.Contain("$b1_min");
        statements[2].Should().Contain("select id\n from simple_entity").And.Contain("$b2_max");
    }

    [Fact]
    public void Batch_ToSql_WithoutResultQuery_ShouldThrow()
    {
        using var ctx = SqliteTestContext.Create();
        var batch = ctx.CreateBatchBuilder();
        batch.Delete(ctx.CreateDeleteBuilder<ISimpleEntity>().Where(x => x.Id == 1));

        var act = () => batch.ToSql();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Batch_CreateTableDropExisting_ShouldRenderDropThenCreate()
    {
        using var ctx = SqliteTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .CreateTable("archive", ctx.From<ISimpleEntity>().Select(x => new { x.Id }), new CreateTableOptions { DropExisting = true })
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        var statements = sql.Split("; ");
        statements.Should().HaveCount(3);
        statements[0].Should().Be("drop table if exists archive");
        statements[1].Should().Be("create table archive as select id\n from simple_entity");
        statements[2].Should().Be("select id\n from simple_entity");
    }

    [Fact]
    public void Batch_CreateTableDropExistingViaBuilder_ShouldRenderDropThenCreate()
    {
        using var ctx = SqliteTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .CreateTable("archive", ctx.From<ISimpleEntity>().Select(x => new { x.Id }), o => o.DropExisting())
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        var statements = sql.Split("; ");
        statements.Should().HaveCount(3);
        statements[0].Should().Be("drop table if exists archive");
        statements[1].Should().Be("create table archive as select id\n from simple_entity");
        statements[2].Should().Be("select id\n from simple_entity");
    }

    [Fact]
    public void Batch_CreateTempTableDropExisting_ShouldThrow()
    {
        using var ctx = SqliteTestContext.Create();

        var act = () => ctx.CreateBatchBuilder()
            .CreateTempTable("t", ctx.From<ISimpleEntity>().Select(x => new { x.Id }), new CreateTableOptions { DropExisting = true })
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        act.Should().Throw<NotSupportedException>().WithMessage("*persistent*");
    }

    [Fact]
    public void Batch_TruncateThenQuery_ShouldThrow()
    {
        using var ctx = SqliteTestContext.Create();

        var act = () => ctx.CreateBatchBuilder()
            .Truncate(ctx.CreateTruncateBuilder<ISimpleEntity>())
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void Batch_RawThenQuery_ShouldRenderRawVerbatimBeforeSelect()
    {
        using var ctx = SqliteTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .Raw("drop table if exists archive")
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        sql.Should().Be("drop table if exists archive; select id\n from simple_entity");
    }

    [Fact]
    public void Batch_MultipleRawThenQuery_ShouldRenderInInsertionOrder()
    {
        using var ctx = SqliteTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .Raw("create table raw_a (id integer)")
            .Raw("create table raw_b (id integer)")
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        sql.Should().Be("create table raw_a (id integer); create table raw_b (id integer); select id\n from simple_entity");
    }

    [Fact]
    public void Batch_RawAfterResultQuery_ShouldRenderInSequence()
    {
        using var ctx = SqliteTestContext.Create();

        // Issue #655: Raw may appear anywhere in the step sequence; only the single-result
        // Query() terminal closes the batch to further statements.
        var afterQuery = ctx.CreateBatchBuilder();
        afterQuery.Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }));
        var actAfterQuery = () => afterQuery.Raw("drop table if exists archive");

        actAfterQuery.Should().Throw<InvalidOperationException>();

        var afterAddQuery = ctx.CreateBatchBuilder()
            .AddQuery(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .Raw("drop table if exists archive");
        afterAddQuery.ToSql().Should().Contain("drop table if exists archive");
    }


    [Fact]
    public void Batch_RawOnly_ShouldThrow()
    {
        using var ctx = SqliteTestContext.Create();
        var batch = ctx.CreateBatchBuilder();
        batch.Raw("drop table if exists archive");

        // A raw-only batch carries no result-bearing query, so it is rejected when rendered: ToSql()
        // throws InvalidOperationException (and Execute()/ExecuteAsync() via the same guard).
        var act = () => batch.ToSql();

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Batch_RawNullOrWhitespace_ShouldThrow()
    {
        using var ctx = SqliteTestContext.Create();

        var actNull = () => ctx.CreateBatchBuilder().Raw(null!);
        var actWhitespace = () => ctx.CreateBatchBuilder().Raw("  ");

        actNull.Should().Throw<ArgumentException>();
        actWhitespace.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Batch_RawPlaceholderText_ShouldRenderVerbatim()
    {
        using var ctx = SqliteTestContext.Create();

        // Raw binds no parameters, so placeholder-looking text must survive byte-for-byte: `@p`, `{0}`
        // and `$1` are emitted as written rather than being rewritten into the batch's parameter scheme.
        var sql = ctx.CreateBatchBuilder()
            .Raw("select @p as v, {0}, $1")
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        sql.Should().Be("select @p as v, {0}, $1; select id\n from simple_entity");
    }

    [Fact]
    public void Batch_RawWithParameters_ShouldRenderVerbatimWithOriginalPlaceholderNames()
    {
        using var ctx = SqliteTestContext.Create();

        // The parameterized form binds by name but never rewrites the text: `@p` stays `@p`
        // instead of being renumbered into the batch's generated `b{i}_…`/`p{i}` scheme.
        var sql = ctx.CreateBatchBuilder()
            .Raw("insert into archive (id) values (@p)", [new ProcedureParameter("p", 42)])
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        sql.Should().Be("insert into archive (id) values (@p); select id\n from simple_entity");
    }

    [Fact]
    public void Batch_RawWithParameters_PrefixedName_ShouldKeepSqlVerbatim()
    {
        using var ctx = SqliteTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .Raw("insert into archive (id) values (@p)", [new ProcedureParameter("@p", 42)])
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        sql.Should().Be("insert into archive (id) values (@p); select id\n from simple_entity");
    }

    [Fact]
    public void Batch_RawWithParameters_SamePlaceholderWithOneBinding_ShouldNotCollide()
    {
        using var ctx = SqliteTestContext.Create();

        // Reusing one placeholder with the single binding that serves it is not a collision.
        var sql = ctx.CreateBatchBuilder()
            .Raw("insert into archive (id) values (@p + @p)", [new ProcedureParameter("p", 42)])
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        sql.Should().Be("insert into archive (id) values (@p + @p); select id\n from simple_entity");

        // The same effective name in a different physical batch is likewise allowed.
        var second = ctx.CreateBatchBuilder()
            .Raw("insert into archive (id) values (@p)", [new ProcedureParameter("p", 7)])
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        second.Should().Be("insert into archive (id) values (@p); select id\n from simple_entity");
    }

    [Fact]
    public void Batch_RawWithParameters_DuplicateNameInOneList_ShouldThrow()
    {
        using var ctx = SqliteTestContext.Create();

        FluentActions.Invoking(() => ctx.CreateBatchBuilder()
                .Raw("insert into archive (id) values (@p)", [new ProcedureParameter("p", 1), new ProcedureParameter("p", 2)]))
            .Should().Throw<ArgumentException>().WithMessage("*'p'*duplicated*");
    }

    [Fact]
    public void Batch_RawWithParameters_SameNameInTwoSteps_ShouldThrowBeforeExecution()
    {
        using var ctx = SqliteTestContext.Create();
        var batch = ctx.CreateBatchBuilder()
            .Raw("insert into archive (id) values (@p)", [new ProcedureParameter("p", 1)])
            .Raw("insert into archive (id) values (@p)", [new ProcedureParameter("p", 2)])
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }));

        var act = () => batch.ToSql();

        act.Should().Throw<InvalidOperationException>().WithMessage("*'p'*conflicts*");
    }

    [Fact]
    public void Batch_RawWithParameters_NameCollidingWithTypedParameter_ShouldThrow()
    {
        using var ctx = SqliteTestContext.Create();
        var min = 5;
        // The update step (index 0) binds its captured member as `b0_min`; a raw binding of the
        // same effective name in the same physical batch must be rejected with the name in the
        // diagnostic, before any SQL is sent.
        var batch = ctx.CreateBatchBuilder()
            .Update(ctx.CreateUpdateBuilder<ISimpleEntity>().Set(x => x.Id, 42).Where(x => x.Id > min))
            .Raw("insert into archive (id) values (@b0_min)", [new ProcedureParameter("b0_min", 1)])
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }));

        var act = () => batch.ToSql();

        act.Should().Throw<InvalidOperationException>().WithMessage("*b0_min*conflicts*");
    }

    // Issue #649 cycle 2 (649-A3/649-NAMES): typed generated names render with the $ prefix on
    // SQLite, so a raw @b0_min binding is distinct from the typed $b0_min binding and renders,
    // while a raw $b0_min binding is the same full name and is refused in either step order.
    [Fact]
    public void Batch_RawWithParameters_DistinctAtPrefixAgainstTypedParameter_ShouldRender()
    {
        using var ctx = SqliteTestContext.Create();
        var min = 5;

        var sql = ctx.CreateBatchBuilder()
            .Update(ctx.CreateUpdateBuilder<ISimpleEntity>().Set(x => x.Id, 42).Where(x => x.Id > min))
            .Raw("insert into archive (id) values (@b0_min)", [new ProcedureParameter("@b0_min", 100)])
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        sql.Should().Contain("$b0_min").And.Contain("@b0_min");
    }

    [Fact]
    public void Batch_RawWithParameters_SameDollarNameAsTypedParameter_ShouldThrow()
    {
        using var ctx = SqliteTestContext.Create();
        var min = 5;
        var batch = ctx.CreateBatchBuilder()
            .Update(ctx.CreateUpdateBuilder<ISimpleEntity>().Set(x => x.Id, 42).Where(x => x.Id > min))
            .Raw("insert into archive (id) values ($b0_min)", [new ProcedureParameter("$b0_min", 100)])
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }));

        var act = () => batch.ToSql();

        act.Should().Throw<InvalidOperationException>().WithMessage("*$b0_min*conflicts*");
    }

    [Theory]
    [InlineData(ParameterDirection.Output)]
    [InlineData(ParameterDirection.InputOutput)]
    [InlineData(ParameterDirection.ReturnValue)]
    public void Batch_RawWithParameters_NonInputDirection_ShouldThrow(ParameterDirection direction)
    {
        using var ctx = SqliteTestContext.Create();

        FluentActions.Invoking(() => ctx.CreateBatchBuilder()
                .Raw("insert into archive (id) values (@p)", [new ProcedureParameter("p", 1, direction)]))
            .Should().Throw<ArgumentException>().WithMessage($"*{direction}*Input*");
    }

    [Fact]
    public void Batch_RawWithParameters_NullParameters_ShouldThrow()
    {
        using var ctx = SqliteTestContext.Create();

        FluentActions.Invoking(() => ctx.CreateBatchBuilder()
                .Raw("insert into archive (id) values (@p)", (IReadOnlyList<ProcedureParameter>)null!))
            .Should().Throw<ArgumentNullException>().WithParameterName("parameters");
    }

    // Defect 649-SQLITE-RAW-ALIAS-FALSE-COLLISION: Microsoft.Data.Sqlite binds case-distinct
    // names separately (probed @P=1 + @p=2 sums to 3), so the guard must not reject them.
    [Fact]
    public void Batch_RawWithParameters_CaseDistinctNamesInOneList_ShouldRenderVerbatim()
    {
        using var ctx = SqliteTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .Raw("insert into archive (id) values (@P + @p)", [new ProcedureParameter("P", 1), new ProcedureParameter("p", 2)])
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        sql.Should().Be("insert into archive (id) values (@P + @p); select id\n from simple_entity");
    }

    [Fact]
    public void Batch_RawWithParameters_CaseDistinctNamesAcrossSteps_ShouldRenderVerbatim()
    {
        using var ctx = SqliteTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .Raw("insert into archive (id) values (@P)", [new ProcedureParameter("P", 1)])
            .Raw("insert into archive (id) values (@p)", [new ProcedureParameter("p", 2)])
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        sql.Should().Be("insert into archive (id) values (@P); insert into archive (id) values (@p); select id\n from simple_entity");
    }

    // Defect 649-SQLITE-RAW-PREFIX-COLLAPSE: Microsoft.Data.Sqlite binds explicit @p/$p
    // descriptors independently, so the guard must not collapse their prefixes.
    [Fact]
    public void Batch_RawWithParameters_PrefixedDistinctNamesInOneList_ShouldRenderVerbatim()
    {
        using var ctx = SqliteTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .Raw("insert into archive (id) values (@p + $p)", [new ProcedureParameter("@p", 1), new ProcedureParameter("$p", 2)])
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        sql.Should().Be("insert into archive (id) values (@p + $p); select id\n from simple_entity");
    }

    [Fact]
    public void Batch_RawWithParameters_PrefixedDistinctNamesAcrossSteps_ShouldRenderVerbatim()
    {
        using var ctx = SqliteTestContext.Create();

        var sql = ctx.CreateBatchBuilder()
            .Raw("insert into archive (id) values (@p)", [new ProcedureParameter("@p", 1)])
            .Raw("insert into archive (id) values ($p)", [new ProcedureParameter("$p", 2)])
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }))
            .ToSql();

        sql.Should().Be("insert into archive (id) values (@p); insert into archive (id) values ($p); select id\n from simple_entity");
    }

    [Fact]
    public void Batch_RawWithParameters_PrefixedTrueDuplicateAcrossSteps_ShouldThrow()
    {
        using var ctx = SqliteTestContext.Create();
        var batch = ctx.CreateBatchBuilder()
            .Raw("insert into archive (id) values (@p)", [new ProcedureParameter("@p", 1)])
            .Raw("insert into archive (id) values (@p)", [new ProcedureParameter("@p", 2)])
            .Query(ctx.From<ISimpleEntity>().Select(x => new { x.Id }));

        var act = () => batch.ToSql();

        act.Should().Throw<InvalidOperationException>().WithMessage("*'@p'*conflicts*");
    }

    [Fact]
    public void Batch_RawWithParameters_UnprefixedPlusPrefixedSameName_ShouldThrow()
    {
        using var ctx = SqliteTestContext.Create();

        // An unprefixed descriptor matches any prefixed form of its name at the driver, so
        // pairing it with @p in one list is one effective binding, not two.
        FluentActions.Invoking(() => ctx.CreateBatchBuilder()
                .Raw("insert into archive (id) values (@p + $p)", [new ProcedureParameter("p", 1), new ProcedureParameter("@p", 2)]))
            .Should().Throw<ArgumentException>().WithMessage("*duplicated*");
    }
}
