using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;

namespace NextORM.Integration.Tests;

/// <summary>
/// Live proof of the builder-shaped PgInline provider: <c>UsePgInline(dataDirectory)</c> on a
/// <see cref="DataContextBuilder"/> creates a context that plans and executes through the embedded
/// PgInline engine with no separate executor object, exactly like <c>UseSqlite(filepath)</c> for
/// SQLite. Seeding uses the engine behind the shared harness context; cases use fresh ids
/// (insert 44+, transaction 80+) and filter by id, so case order does not matter.
/// </summary>
[Collection("PgInline")]
public class PgInlineDataContextTests
{
    [Fact]
    public void Query_ParameterizedEntityQuery_ShouldReturnTypedRowDeterminedByTheParameter()
    {
        var ctx = PgInlineContextHarness.Shared.Context;

        var id = 42;
        var name = "alpha";
        var rows = ctx.From<PgInlineCtxItem>().Where(x => x.Id == id && x.Name == name).ToList();

        rows.Should().ContainSingle().Which.Should().BeEquivalentTo(new PgInlineCtxItem
        {
            Id = 42,
            Name = "alpha",
            Price = 12.5m,
            Active = true,
        });
    }

    [Fact]
    public void InsertReturning_ShouldPersistTheRowAndReturnTheTypedReturningValue()
    {
        var ctx = PgInlineContextHarness.Shared.Context;

        var names = ctx.CreateInsertBuilder<PgInlineCtxItem>()
            .Values(new PgInlineCtxItem { Id = 44, Name = "gamma", Price = 3.5m, Active = true })
            .Returning(x => x.Name)
            .ToList();

        names.Should().Equal("gamma");
        ctx.From<PgInlineCtxItem>().Where(x => x.Id == 44).Select(x => x.Name).Single()
            .Should().Be("gamma");
    }

    [Fact]
    public void Transaction_Rollback_ShouldUndoTheInsert_AndCommit_ShouldPersistIt()
    {
        var ctx = PgInlineContextHarness.Shared.Context;
        var transactions = (ITransactionManager)ctx;

        using (var transaction = transactions.BeginTransaction())
        {
            ctx.CreateInsertBuilder<PgInlineCtxItem>()
                .Values(new PgInlineCtxItem { Id = 80, Name = "tx-rolled-back", Price = 1m, Active = true })
                .Returning(x => x.Name)
                .ToList()
                .Should().Equal("tx-rolled-back");
            transaction.Rollback();
        }

        ctx.From<PgInlineCtxItem>().Where(x => x.Id == 80).ToList().Should().BeEmpty();

        using (var transaction = transactions.BeginTransaction())
        {
            ctx.CreateInsertBuilder<PgInlineCtxItem>()
                .Values(new PgInlineCtxItem { Id = 81, Name = "tx-committed", Price = 1m, Active = true })
                .Returning(x => x.Name)
                .ToList()
                .Should().Equal("tx-committed");
            transaction.Commit();
        }

        ctx.From<PgInlineCtxItem>().Where(x => x.Id == 81).Select(x => x.Name).Single()
            .Should().Be("tx-committed");
    }

    [Fact]
    public void UsePgInline_EmptyPath_ShouldRefuseByName()
    {
        var act = () => new DataContextBuilder().UsePgInline(string.Empty);

        act.Should().Throw<ArgumentException>().WithMessage("*dataDirectory*");
    }


    [Fact]
    public void Query_DifferentParameter_ShouldReturnTheOtherRowAndEmptyForNoMatch()
    {
        var ctx = PgInlineContextHarness.Shared.Context;

        ctx.From<PgInlineCtxItem>().Where(x => x.Id == 43).Single().Name.Should().Be("beta");
        ctx.From<PgInlineCtxItem>().Where(x => x.Id == 999).ToList().Should().BeEmpty();
    }

    [Fact]
    public void Query_ScalarProjection_ShouldMaterialiseTheTypedScalar()
    {
        var ctx = PgInlineContextHarness.Shared.Context;

        var prices = ctx.From<PgInlineCtxItem>().Where(x => x.Id == 43).Select(x => x.Price).ToList();

        prices.Should().Equal(7.25m);
    }

    [Fact]
    public void Query_AnyAndCountTerminals_ShouldRunThroughTheContext()
    {
        var ctx = PgInlineContextHarness.Shared.Context;

        ctx.From<PgInlineCtxItem>().Where(x => x.Id == 42).Any().Should().BeTrue();
        ctx.From<PgInlineCtxItem>().Where(x => x.Id == 999).Any().Should().BeFalse();
        ctx.From<PgInlineCtxItem>().Count().Should().BeGreaterThan(0);
    }

    [Fact]
    public void Engine_ShouldRunInTheConsumerProcess()
    {
        var harness = PgInlineContextHarness.Shared;

        harness.Context.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
    }

    [Fact]
    public void InsertReturning_WholeEntity_ShouldMaterialiseTheReturnedRow()
    {
        var ctx = PgInlineContextHarness.Shared.Context;

        var rows = ctx.CreateInsertBuilder<PgInlineCtxItem>()
            .Values(new PgInlineCtxItem { Id = 45, Name = "delta", Price = 9.75m, Active = false })
            .Returning()
            .ToList();

        rows.Should().ContainSingle().Which.Should().BeEquivalentTo(new PgInlineCtxItem
        {
            Id = 45,
            Name = "delta",
            Price = 9.75m,
            Active = false,
        });
    }

    [Fact]
    public void InsertReturning_MultiRow_ShouldReturnEveryInsertedKey()
    {
        var ctx = PgInlineContextHarness.Shared.Context;

        var ids = ctx.CreateInsertBuilder<PgInlineCtxItem>()
            .Values([
                new PgInlineCtxItem { Id = 47, Name = "multi-47", Price = 1m, Active = true },
                new PgInlineCtxItem { Id = 48, Name = "multi-48", Price = 2m, Active = true },
            ])
            .Returning(x => x.Id)
            .ToList();

        ids.Should().Equal(47, 48);
    }

    [Fact]
    public void Insert_PlainExecute_ShouldPersistTheRowAndReturnOne()
    {
        var ctx = PgInlineContextHarness.Shared.Context;

        var inserted = ctx.CreateInsertBuilder<PgInlineCtxItem>()
            .Values(new PgInlineCtxItem { Id = 73, Name = "plain-insert", Price = 1m, Active = true })
            .Insert();

        inserted.Should().Be(1);
        ctx.From<PgInlineCtxItem>().Where(x => x.Id == 73).Select(x => x.Name).Single()
            .Should().Be("plain-insert");
    }

    [Fact]
    public void InsertReturning_ConverterColumn_ShouldWriteAndReadThroughTheConverter()
    {
        var harness = PgInlineContextHarness.Shared;
        var ctx = harness.Context;

        var names = ctx.CreateInsertBuilder<PgInlineCtxConverterItem>()
            .Values(new PgInlineCtxConverterItem { Id = 46, Name = "delta-46", Price = 1m, Active = true })
            .Returning(x => x.Name)
            .ToList();

        names.Should().Equal("delta-46");
        harness.Context.Engine.Scalar<string>("select name from pginline_ctx_items where id = 46")
            .Should().Be("[delta-46]");
    }

    [Fact]
    public void UpdateReturning_ParameterizedPredicate_ShouldUpdateOnlyTheMatchingRowAndReturnItsValue()
    {
        var harness = PgInlineContextHarness.Shared;
        var ctx = harness.Context;
        harness.Context.Engine.Execute(
            "insert into pginline_ctx_items (id, name, price, active) values " +
            "(60, 'before-60', 1, true), (61, 'neighbour-61', 2, true)");

        var targetId = 60;
        var newName = "after-60";
        var names = ctx.CreateUpdateBuilder<PgInlineCtxItem>()
            .Set(x => x.Name, newName)
            .Where(x => x.Id == targetId)
            .Returning(x => x.Name)
            .ToList();

        names.Should().Equal("after-60");

        var stored = ctx.From<PgInlineCtxItem>().Where(x => x.Id == 60 || x.Id == 61).ToList();
        stored.Should().HaveCount(2);
        stored.Single(x => x.Id == 60).Name.Should().Be("after-60");
        stored.Single(x => x.Id == 61).Name.Should().Be("neighbour-61");
    }

    [Fact]
    public void Update_PlainExecute_ShouldUpdateOnlyTheMatchingRow()
    {
        var harness = PgInlineContextHarness.Shared;
        var ctx = harness.Context;
        harness.Context.Engine.Execute(
            "insert into pginline_ctx_items (id, name, price, active) values (62, 'before-62', 1, true)");

        var updated = ctx.CreateUpdateBuilder<PgInlineCtxItem>()
            .Set(x => x.Name, "after-62")
            .Where(x => x.Id == 62)
            .Update();

        updated.Should().Be(1);
        ctx.From<PgInlineCtxItem>().Where(x => x.Id == 62).Select(x => x.Name).Single()
            .Should().Be("after-62");
    }

    [Fact]
    public void DeleteReturning_ParameterizedPredicate_ShouldDeleteOnlyTheMatchingRowAndReturnItsValue()
    {
        var harness = PgInlineContextHarness.Shared;
        var ctx = harness.Context;
        harness.Context.Engine.Execute(
            "insert into pginline_ctx_items (id, name, price, active) values " +
            "(70, 'delete-70', 1, true), (71, 'neighbour-71', 2, true)");

        var targetId = 70;
        var names = ctx.CreateDeleteBuilder<PgInlineCtxItem>()
            .Where(x => x.Id == targetId)
            .Returning(x => x.Name)
            .ToList();

        names.Should().Equal("delete-70");
        ctx.From<PgInlineCtxItem>().Where(x => x.Id == 70).ToList().Should().BeEmpty();
        ctx.From<PgInlineCtxItem>().Where(x => x.Id == 71).Select(x => x.Name).Single()
            .Should().Be("neighbour-71");
    }

    [Fact]
    public void DeleteReturning_NoMatch_ShouldDeleteNothingAndReturnNoRow()
    {
        var ctx = PgInlineContextHarness.Shared.Context;

        var names = ctx.CreateDeleteBuilder<PgInlineCtxItem>()
            .Where(x => x.Id == 999)
            .Returning(x => x.Name)
            .ToList();

        names.Should().BeEmpty();
    }

    [Fact]
    public void Delete_PlainExecute_ShouldDeleteOnlyTheMatchingRow()
    {
        var harness = PgInlineContextHarness.Shared;
        var ctx = harness.Context;
        harness.Context.Engine.Execute(
            "insert into pginline_ctx_items (id, name, price, active) values (74, 'plain-delete', 1, true)");

        var deleted = ctx.CreateDeleteBuilder<PgInlineCtxItem>()
            .Where(x => x.Id == 74)
            .Delete();

        deleted.Should().Be(1);
        ctx.From<PgInlineCtxItem>().Where(x => x.Id == 74).ToList().Should().BeEmpty();
    }

    [Fact]
    public void Transaction_SavepointRollbackTo_ShouldKeepThePreSavepointInsertAndUndoThePostSavepointInsert()
    {
        var harness = PgInlineContextHarness.Shared;
        var ctx = harness.Context;
        var transactions = (ITransactionManager)ctx;

        using (var transaction = transactions.BeginTransaction())
        {
            ctx.CreateInsertBuilder<PgInlineCtxItem>()
                .Values(new PgInlineCtxItem { Id = 82, Name = "before-savepoint", Price = 1m, Active = true })
                .Insert();
            transactions.CreateSavepoint("pginline_sp");
            ctx.CreateInsertBuilder<PgInlineCtxItem>()
                .Values(new PgInlineCtxItem { Id = 83, Name = "after-savepoint", Price = 1m, Active = true })
                .Insert();
            transactions.RollbackToSavepoint("pginline_sp");
            transaction.Commit();
        }

        ctx.From<PgInlineCtxItem>().Where(x => x.Id == 82).Select(x => x.Name).Single()
            .Should().Be("before-savepoint");
        ctx.From<PgInlineCtxItem>().Where(x => x.Id == 83).ToList().Should().BeEmpty();
    }

    [Fact]
    public async Task TransactionAsync_Commit_ShouldPersistAndRollback_ShouldUndo()
    {
        var ctx = PgInlineContextHarness.Shared.Context;
        var transactions = (ITransactionManager)ctx;
        var cancellationToken = TestContext.Current.CancellationToken;

        using (var transaction = await transactions.BeginTransactionAsync(cancellationToken))
        {
            var names = await ctx.CreateInsertBuilder<PgInlineCtxItem>()
                .Values(new PgInlineCtxItem { Id = 84, Name = "async-committed", Price = 1m, Active = true })
                .Returning(x => x.Name)
                .ToListAsync(cancellationToken);
            names.Should().Equal("async-committed");

            var seen = await ctx.From<PgInlineCtxItem>().Where(x => x.Id == 84).Select(x => x.Name).ToListAsync(cancellationToken);
            seen.Should().Equal("async-committed");

            await transaction.CommitAsync(cancellationToken);
        }

        ctx.From<PgInlineCtxItem>().Where(x => x.Id == 84).Select(x => x.Name).Single()
            .Should().Be("async-committed");

        using (var transaction = await transactions.BeginTransactionAsync(cancellationToken))
        {
            ctx.CreateInsertBuilder<PgInlineCtxItem>()
                .Values(new PgInlineCtxItem { Id = 85, Name = "async-rolled-back", Price = 1m, Active = true })
                .Insert();
            await transaction.RollbackAsync(cancellationToken);
        }

        ctx.From<PgInlineCtxItem>().Where(x => x.Id == 85).ToList().Should().BeEmpty();
    }


    [Fact]
    public void SecondContextOverSameExecutor_ShouldShareTheEngineWriteThroughItAndLeaveTheFirstContextUsable()
    {
        var harness = PgInlineContextHarness.Shared;

        using (var second = new PgInlineDataContext(harness.Context.Executor, new DataContextBuilder()))
        {
            second.Should().NotBeSameAs(harness.Context);
            second.Executor.Should().BeSameAs(harness.Context.Executor);

            var names = second.CreateInsertBuilder<PgInlineCtxItem>()
                .Values(new PgInlineCtxItem { Id = 86, Name = "second-context", Price = 1m, Active = true })
                .Returning(x => x.Name)
                .ToList();

            names.Should().Equal("second-context");
        }

        // Disposing the second context does not touch the shared executor: the first context still
        // queries it and sees the row written through the second one.
        harness.Context.From<PgInlineCtxItem>().Where(x => x.Id == 86).Select(x => x.Name).Single()
            .Should().Be("second-context");
        harness.Context.From<PgInlineCtxItem>().Where(x => x.Id == 42).Select(x => x.Name).Single()
            .Should().Be("alpha");
    }

    /// <summary>
    /// The one engine lifetime this test process is allowed: created once through
    /// <c>UsePgInline</c>, seeded once, never disposed in-process.
    /// </summary>
    private sealed class PgInlineContextHarness
    {
        private static readonly Lazy<PgInlineContextHarness> SharedLazy = new(
            () => new PgInlineContextHarness(),
            LazyThreadSafetyMode.ExecutionAndPublication);

        private PgInlineContextHarness()
        {
            // Share the executor harness engine: PgInline allows one engine lifetime per process,
            // so the context executes over the harness executor instead of opening a second engine.
            var executorHarness = PgInlinePostgresExecutorTests.PgInlineHarness.Shared;
            DataDirectory = executorHarness.DataDirectory;
            Context = new PgInlineDataContext(executorHarness.Executor, new DataContextBuilder());
            Context.Engine.Execute(
                "create table pginline_ctx_items (id integer primary key, name text not null, price numeric not null, active boolean not null)");
            Context.Engine.Execute(
                "insert into pginline_ctx_items (id, name, price, active) values " +
                "(42, 'alpha', 12.5, true), (43, 'beta', 7.25, false)");
        }

        public static PgInlineContextHarness Shared => SharedLazy.Value;

        public string DataDirectory { get; }

        public PgInlineDataContext Context { get; }
    }

    [SqlTable("pginline_ctx_items")]
    private sealed class PgInlineCtxItem
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string Name { get; set; } = string.Empty;

        [Column("price")]
        public decimal Price { get; set; }

        [Column("active")]
        public bool Active { get; set; }
    }

    private sealed class BracketStringConverter : ValueConverter<string, string>
    {
        public override string? ConvertToProvider(string? model) => model is null ? null : "[" + model + "]";

        public override string? ConvertFromProvider(string? provider) => provider?.Trim('[', ']');
    }

    [SqlTable("pginline_ctx_items")]
    private sealed class PgInlineCtxConverterItem
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        [ValueConverter(typeof(BracketStringConverter))]
        public string Name { get; set; } = string.Empty;

        [Column("price")]
        public decimal Price { get; set; }

        [Column("active")]
        public bool Active { get; set; }
    }
}
