using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

/// <summary>
/// Live proof of the #461 slices: a parameterized Nextorm query planned neutrally against a
/// PostgreSQL context (whose placeholder connection string points at a server that does not
/// exist, so any ADO.NET/Npgsql execution would fail to connect) is executed by standalone
/// PgInline against an embedded PostgreSQL in this process and materialised into typed rows;
/// a simple parameterized single-row Nextorm <c>INSERT … RETURNING</c> likewise changes the
/// embedded database and returns the typed value of the mutation itself, and a simple
/// parameterized single-table <c>UPDATE … WHERE … RETURNING</c> changes only the rows matching
/// its predicate and returns the typed value of that same mutation, and a simple parameterized
/// single-table DELETE … WHERE … RETURNING deletes only the matching row and returns its typed
/// value, and a planning-only PostgreSQL SQL context from <c>nextorm.postgres.sql</c> (no driver)
/// forms the same parameterized <c>SELECT</c> this executor then runs live; and a consumer-owned
/// native transaction begun on this executor runs the same insert form, with commit persisting it
/// and rollback (or disposing the handle) undoing it, and the same update form, with commit
/// persisting the new value and rollback restoring the previous one, and the same delete form,
/// with commit persisting the deletion and rollback restoring the deleted row, and one named savepoint
/// in the same transaction, with rollback-to undoing only the post-savepoint work and release removing
/// the savepoint without undoing or committing anything, and an asynchronously begun native transaction
/// running the same insert and query forms through their async overloads, with async commit persisting
/// the insert and async rollback undoing it (the async query sees the uncommitted insert before commit
/// and reading does not end the transaction) while synchronous calls refuse to join it, and the same
/// update form through its async overload, with the typed RETURNING value from that same mutation,
/// predicate isolation, and async commit persisting / async rollback restoring the previous value
/// while synchronous and non-participating calls refuse to join it, and the same delete form
/// through its async overload, with the typed RETURNING value from that same mutation, predicate
/// isolation and no-match empty, and async commit persisting / async rollback restoring the
/// deleted row while synchronous and non-participating calls refuse to join it. These cases open a
/// real database, so they live in the integration lane, not in `nextorm.postgres.tests` (which
/// needs no database). PgInline allows one engine lifetime per process (pginline#80), so every
/// live case shares the single harness engine; insert cases use fresh ids (44+), update
/// cases fresh ids (60+), delete cases fresh ids (70+) and transaction cases fresh ids (80+; savepoint 120+,
/// savepoint release 130+), and filter by id, so case order does not matter.
/// </summary>
[Collection("PgInline")]
public class PgInlinePostgresExecutorTests
{
    private const string PlannerPlaceholderConnectionString =
        "Host=localhost;Port=5432;Database=nextorm;Username=nextorm;Password=nextorm";

    private static IDataContext CreatePlannerContext()
        => new PostgresDataContext(PlannerPlaceholderConnectionString, new DataContextBuilder());

    [Fact]
    public void ToList_ParameterizedEntityQuery_ShouldReturnTypedRowDeterminedByTheParameter()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var id = 42;
        var name = "alpha";
        var query = ctx.From<PgInlineItem>().Where(x => x.Id == id && x.Name == name);

        var rows = harness.Executor.ToList<PgInlineItem>(ctx, query);

        rows.Should().ContainSingle().Which.Should().BeEquivalentTo(new PgInlineItem
        {
            Id = 42,
            Name = "alpha",
            Price = 12.5m,
            Active = true,
        });
    }

    [Fact]
    public void ToList_DifferentParameter_ShouldReturnTheOtherRowAndEmptyForNoMatch()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var beta = ctx.From<PgInlineItem>().Where(x => x.Id == 43);
        var missing = ctx.From<PgInlineItem>().Where(x => x.Id == 999);

        harness.Executor.ToList<PgInlineItem>(ctx, beta).Should().ContainSingle()
            .Which.Name.Should().Be("beta");
        harness.Executor.ToList<PgInlineItem>(ctx, missing).Should().BeEmpty();
    }

    [Fact]
    public void ToList_ScalarProjection_ShouldMaterialiseTheTypedScalar()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var query = ctx.From<PgInlineItem>().Where(x => x.Id == 43).Select(x => x.Price);

        var prices = harness.Executor.ToList(ctx, query);

        prices.Should().Equal(7.25m);
    }

    [Fact]
    public void Engine_ShouldRunInTheConsumerProcess()
    {
        var harness = PgInlineHarness.Shared;

        var backendPid = harness.Executor.Scalar<int>("select pg_backend_pid()");

        backendPid.Should().Be(Environment.ProcessId);
    }

    [Fact]
    public void ToList_WithNonPostgresContext_ShouldRefuseByName()
    {
        var harness = PgInlineHarness.Shared;
        using var sqlite = new SqliteDataContext("Data Source=:memory:;Pooling=False", new DataContextBuilder());
        var query = sqlite.From<PgInlineItem>().Where(x => x.Id == 42);

        var act = () => harness.Executor.ToList<PgInlineItem>(sqlite, query);

        act.Should().Throw<ArgumentException>()
            .WithMessage("*PostgreSQL*");
    }

    [Fact]
    public void ExecuteInsertReturning_SingleRow_ShouldPersistTheRowAndReturnTheTypedReturningValue()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var insert = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 44, Name = "gamma", Price = 3.5m, Active = true })
            .Returning(x => x.Name);

        var names = harness.Executor.ExecuteInsertReturning(insert);

        names.Should().Equal("gamma");

        // The row the RETURNING value came from is the row now stored: a separate read of the
        // same table, filtered by the inserted key, sees exactly the inserted values.
        var stored = harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 44));

        stored.Should().ContainSingle().Which.Should().BeEquivalentTo(new PgInlineItem
        {
            Id = 44,
            Name = "gamma",
            Price = 3.5m,
            Active = true,
        });
    }

    [Fact]
    public void ExecuteInsertReturning_WholeEntity_ShouldMaterialiseTheReturnedRow()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var insert = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 45, Name = "delta", Price = 9.75m, Active = false })
            .Returning();

        var rows = harness.Executor.ExecuteInsertReturning(insert);

        rows.Should().ContainSingle().Which.Should().BeEquivalentTo(new PgInlineItem
        {
            Id = 45,
            Name = "delta",
            Price = 9.75m,
            Active = false,
        });
    }

    [Fact]
    public void ExecuteInsertReturning_MultiRow_ShouldInsertEveryRowAndReturnTheirValues()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var insert = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values([
                new PgInlineItem { Id = 46, Name = "epsilon", Price = 1m, Active = true },
                new PgInlineItem { Id = 47, Name = "zeta", Price = 2m, Active = true },
            ])
            .Returning(x => x.Name);

        var names = harness.Executor.ExecuteInsertReturning(insert);

        names.Should().BeEquivalentTo(["epsilon", "zeta"]);
        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 46 || x.Id == 47))
            .Should().BeEquivalentTo([
                new PgInlineItem { Id = 46, Name = "epsilon", Price = 1m, Active = true },
                new PgInlineItem { Id = 47, Name = "zeta", Price = 2m, Active = true },
            ]);
    }

    [Fact]
    public void ExecuteInsertReturning_InsertSelect_ShouldInsertTheSelectedRowsAndReturnTheirValues()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var insert = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(ctx.From<PgInlineSourceItem>().Where(x => x.Id == 940 || x.Id == 941),
                s => new { s.Id, s.Name, s.Price, s.Active })
            .Returning(x => x.Name);

        var names = harness.Executor.ExecuteInsertReturning(insert);

        names.Should().BeEquivalentTo(["source-940", "source-941"]);
        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 940 || x.Id == 941))
            .Should().BeEquivalentTo([
                new PgInlineItem { Id = 940, Name = "source-940", Price = 9.4m, Active = true },
                new PgInlineItem { Id = 941, Name = "source-941", Price = 9.5m, Active = false },
            ]);
    }

    [Fact]
    public void ExecuteInsertReturning_IdentityForm_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var insert = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 48, Name = "eta", Price = 4m, Active = true })
            .ReturningIdentity<int>();

        var act = () => harness.Executor.ExecuteInsertReturning(insert);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*identity*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 48))
            .Should().BeEmpty();
    }

    [Fact]
    public void ExecuteInsertReturning_WithNonPostgresContext_ShouldRefuseByName()
    {
        var harness = PgInlineHarness.Shared;
        using var sqlite = new SqliteDataContext("Data Source=:memory:;Pooling=False", new DataContextBuilder());
        var insert = sqlite.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 49, Name = "theta", Price = 5m, Active = true })
            .Returning(x => x.Name);

        var act = () => harness.Executor.ExecuteInsertReturning(insert);

        act.Should().Throw<ArgumentException>()
            .WithMessage("*PostgreSQL*");
    }

    [Fact]
    public void ExecuteInsertReturning_ConverterReturning_ShouldWriteAndReadThroughTheConverter()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var insert = ctx.CreateInsertBuilder<PgInlineConverterItem>()
            .Values(new PgInlineConverterItem { Id = 50, Name = "iota", Price = 6m, Active = true })
            .Returning(x => x.Name);

        var names = harness.Executor.ExecuteInsertReturning(insert);

        names.Should().Equal("iota");
        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 50))
            .Should().ContainSingle().Which.Name.Should().Be("[iota]");
    }

    [Fact]
    public void ExecuteUpdateReturning_ParameterizedPredicate_ShouldUpdateOnlyTheMatchingRowAndReturnItsValue()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values " +
            "(60, 'before-60', 1, true), (61, 'neighbour-61', 2, true)");

        var targetId = 60;
        var newName = "after-60";
        var update = ctx.CreateUpdateBuilder<PgInlineItem>()
            .Set(x => x.Name, newName)
            .Where(x => x.Id == targetId)
            .Returning(x => x.Name);

        var names = harness.Executor.ExecuteUpdateReturning(update);

        names.Should().Equal("after-60");

        var stored = harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 60 || x.Id == 61));
        stored.Should().HaveCount(2);
        stored.Single(x => x.Id == 60).Name.Should().Be("after-60");
        stored.Single(x => x.Id == 61).Name.Should().Be("neighbour-61");
    }

    [Fact]
    public void ExecuteUpdateReturning_WholeEntity_ShouldMaterialiseTheUpdatedRow()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (62, 'whole-62', 3, false)");

        var newPrice = 99.5m;
        var update = ctx.CreateUpdateBuilder<PgInlineItem>()
            .Set(x => x.Price, newPrice)
            .Where(x => x.Id == 62)
            .Returning();

        var rows = harness.Executor.ExecuteUpdateReturning(update);

        rows.Should().ContainSingle().Which.Should().BeEquivalentTo(new PgInlineItem
        {
            Id = 62,
            Name = "whole-62",
            Price = 99.5m,
            Active = false,
        });

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 62))
            .Should().ContainSingle().Which.Price.Should().Be(99.5m);
    }

    [Fact]
    public void ExecuteUpdateReturning_WithoutPredicate_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (63, 'before-63', 1, true)");

        var update = ctx.CreateUpdateBuilder<PgInlineItem>()
            .Set(x => x.Name, "should-not-write")
            .Returning(x => x.Name);

        var act = () => harness.Executor.ExecuteUpdateReturning(update);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*predicate*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 63))
            .Should().ContainSingle().Which.Name.Should().Be("before-63");
    }

    [Fact]
    public void ExecuteUpdateReturning_ColumnReferenceAssignment_ShouldUpdateFromTheReferencedColumn()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (64, 'before-64', 4, true)");

        var update = ctx.CreateUpdateBuilder<PgInlineItem>()
            .Set(x => x.Price, x => x.Price)
            .Where(x => x.Id == 64)
            .Returning(x => x.Price);

        harness.Executor.ExecuteUpdateReturning(update).Should().Equal(4m);

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 64))
            .Should().ContainSingle().Which.Price.Should().Be(4m);
    }

    [Fact]
    public void ExecuteUpdateReturning_ExpressionAssignment_ShouldUpdateUsingTheExpression()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (65, 'before-65', 5, true)");

        var update = ctx.CreateUpdateBuilder<PgInlineItem>()
            .Set(x => x.Price, x => x.Price + 1m)
            .Where(x => x.Id == 65)
            .Returning(x => x.Price);

        harness.Executor.ExecuteUpdateReturning(update).Should().Equal(6m);

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 65))
            .Should().ContainSingle().Which.Price.Should().Be(6m);
    }

    [Fact]
    public void ExecuteUpdateReturning_ConverterReturning_ShouldWriteAndReturnThroughTheConverter()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (66, 'before-66', 6, true)");

        var update = ctx.CreateUpdateBuilder<PgInlineConverterItem>()
            .Set(x => x.Name, "updated-66")
            .Where(x => x.Id == 66)
            .Returning(x => x.Name);

        harness.Executor.ExecuteUpdateReturning(update).Should().Equal("updated-66");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 66))
            .Should().ContainSingle().Which.Name.Should().Be("[updated-66]");
    }

    [Fact]
    public void ExecuteUpdateReturning_ConverterWrittenColumn_ShouldWriteThroughTheConverter()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (67, 'before-67', 7, true)");

        var update = ctx.CreateUpdateBuilder<PgInlineConverterItem>()
            .Set(x => x.Name, "updated-67")
            .Where(x => x.Id == 67)
            .Returning(x => x.Id);

        harness.Executor.ExecuteUpdateReturning(update).Should().Equal(67);

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 67))
            .Should().ContainSingle().Which.Name.Should().Be("[updated-67]");
    }

    [Fact]
    public void ExecuteUpdateReturning_OutputInto_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (68, 'before-68', 8, true)");

        var update = ctx.CreateUpdateBuilder<PgInlineItem>()
            .Set(x => x.Name, "should-not-write")
            .Where(x => x.Id == 68)
            .Returning(x => x.Name)
            .OutputIntoThenOutput("pginline_items");

        var act = () => harness.Executor.ExecuteUpdateReturning(update);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*OUTPUT*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 68))
            .Should().ContainSingle().Which.Name.Should().Be("before-68");
    }

    [Fact]
    public void ExecuteUpdateReturning_WithNonPostgresContext_ShouldRefuseByName()
    {
        var harness = PgInlineHarness.Shared;
        using var sqlite = new SqliteDataContext("Data Source=:memory:;Pooling=False", new DataContextBuilder());
        var update = sqlite.CreateUpdateBuilder<PgInlineItem>()
            .Set(x => x.Name, "should-not-write")
            .Where(x => x.Id == 69)
            .Returning(x => x.Name);

        var act = () => harness.Executor.ExecuteUpdateReturning(update);

        act.Should().Throw<ArgumentException>()
            .WithMessage("*PostgreSQL*");
    }

    [Fact]
    public void ExecuteDeleteReturning_ParameterizedPredicate_ShouldDeleteOnlyTheMatchingRowAndReturnItsValue()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values " +
            "(70, 'delete-70', 1, true), (71, 'neighbour-71', 2, true)");

        var targetId = 70;
        var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
            .Where(x => x.Id == targetId)
            .Returning(x => x.Name);

        var names = harness.Executor.ExecuteDeleteReturning(delete);

        names.Should().Equal("delete-70");

        var stored = harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 70 || x.Id == 71));
        stored.Should().ContainSingle().Which.Should().BeEquivalentTo(new PgInlineItem
        {
            Id = 71,
            Name = "neighbour-71",
            Price = 2m,
            Active = true,
        });
    }

    [Fact]
    public void ExecuteDeleteReturning_WholeEntity_ShouldMaterialiseTheDeletedRow()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (72, 'whole-72', 3, false)");

        var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
            .Where(x => x.Id == 72)
            .Returning();

        var rows = harness.Executor.ExecuteDeleteReturning(delete);

        rows.Should().ContainSingle().Which.Should().BeEquivalentTo(new PgInlineItem
        {
            Id = 72,
            Name = "whole-72",
            Price = 3m,
            Active = false,
        });

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 72))
            .Should().BeEmpty();
    }

    [Fact]
    public void ExecuteDeleteReturning_NoMatch_ShouldDeleteNothingAndReturnNoRow()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (73, 'keeper-73', 1, true)");

        var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
            .Where(x => x.Id == 999)
            .Returning(x => x.Name);

        var names = harness.Executor.ExecuteDeleteReturning(delete);

        names.Should().BeEmpty();

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 73))
            .Should().ContainSingle().Which.Name.Should().Be("keeper-73");
    }

    [Fact]
    public void ExecuteDeleteReturning_WithoutPredicate_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (74, 'before-74', 1, true)");

        var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
            .Returning(x => x.Name);

        var act = () => harness.Executor.ExecuteDeleteReturning(delete);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*predicate*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 74))
            .Should().ContainSingle().Which.Name.Should().Be("before-74");
    }

    [Fact]
    public void ExecuteDeleteReturning_All_ShouldDeleteEveryRowAndReturnTheirValues()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute("delete from pginline_all_items");
        harness.Executor.Execute(
            "insert into pginline_all_items (id, name, price, active) values " +
            "(880, 'all-a-880', 1, true), (881, 'all-b-881', 2, false)");

        var delete = ctx.CreateDeleteBuilder<PgInlineAllItem>()
            .All()
            .Returning(x => x.Name);

        var names = harness.Executor.ExecuteDeleteReturning(delete);

        names.Should().BeEquivalentTo(["all-a-880", "all-b-881"]);
        harness.Executor.ToList<PgInlineAllItem>(ctx, ctx.From<PgInlineAllItem>())
            .Should().BeEmpty();
    }

    [Fact]
    public void ExecuteDeleteReturning_Limit_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (76, 'before-76', 1, true)");

        var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
            .Where(x => x.Id == 76)
            .Limit(1)
            .Returning(x => x.Name);

        var act = () => harness.Executor.ExecuteDeleteReturning(delete);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*Limit*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 76))
            .Should().ContainSingle().Which.Name.Should().Be("before-76");
    }

    [Fact]
    public void ExecuteDeleteReturning_ConverterReturning_ShouldReturnTheValueThroughTheConverter()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (77, '[before-77]', 6, true)");

        var delete = ctx.CreateDeleteBuilder<PgInlineConverterItem>()
            .Where(x => x.Id == 77)
            .Returning(x => x.Name);

        harness.Executor.ExecuteDeleteReturning(delete).Should().Equal("before-77");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 77))
            .Should().BeEmpty();
    }

    [Fact]
    public void ExecuteDeleteReturning_OutputInto_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (78, 'before-78', 8, true)");

        var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
            .Where(x => x.Id == 78)
            .Returning(x => x.Name)
            .OutputIntoThenOutput("pginline_items");

        var act = () => harness.Executor.ExecuteDeleteReturning(delete);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*OUTPUT*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 78))
            .Should().ContainSingle().Which.Name.Should().Be("before-78");
    }

    [Fact]
    public void ExecuteDeleteReturning_WithNonPostgresContext_ShouldRefuseByName()
    {
        var harness = PgInlineHarness.Shared;
        using var sqlite = new SqliteDataContext("Data Source=:memory:;Pooling=False", new DataContextBuilder());
        var delete = sqlite.CreateDeleteBuilder<PgInlineItem>()
            .Where(x => x.Id == 79)
            .Returning(x => x.Name);

        var act = () => harness.Executor.ExecuteDeleteReturning(delete);

        act.Should().Throw<ArgumentException>()
            .WithMessage("*PostgreSQL*");
    }

    [Fact]
    public void SqlOnlyContext_PrepareSqlQuery_ShouldFormPostgresSelectAndExecutorShouldRunItLive()
    {
        var harness = PgInlineHarness.Shared;
        using var ctx = new PostgresSqlDataContext(new DataContextBuilder());

        var id = 42;
        var name = "alpha";
        var prepared = ctx.PrepareSqlQuery(
            ctx.From<PgInlineItem>().Where(x => x.Id == id && x.Name == name),
            CancellationToken.None);

        prepared.Sql.Should().Contain("@id").And.Contain("@name");
        prepared.Parameters.Select(p => p.Value).Should().Equal(42, "alpha");

        var rows = harness.Executor.ToList<PgInlineItem>(
            ctx, ctx.From<PgInlineItem>().Where(x => x.Id == id && x.Name == name));

        rows.Should().ContainSingle().Which.Should().BeEquivalentTo(new PgInlineItem
        {
            Id = 42,
            Name = "alpha",
            Price = 12.5m,
            Active = true,
        });
    }

    [Fact]
    public void SqlOnlyContext_ExecuteQuery_ShouldRefuseByNameBeforeAnyConnection()
    {
        using var ctx = new PostgresSqlDataContext(new DataContextBuilder());
        var query = ctx.From<PgInlineItem>().Where(x => x.Id == 42);

        var act = () => query.ToList();

        act.Should().Throw<NotSupportedException>().WithMessage("*no connection factory*");
    }

    [Fact]
    public void TxInsert_Commit_ShouldPersistTheRowAndReturnTheTypedReturningValue()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using var transaction = harness.Executor.BeginNativeTransaction();
        transaction.IsCompleted.Should().BeFalse();

        var insert = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 80, Name = "tx-committed", Price = 8m, Active = true })
            .Returning(x => x.Name);

        var names = harness.Executor.ExecuteInsertReturning(insert, transaction);

        names.Should().Equal("tx-committed");
        transaction.IsCompleted.Should().BeFalse();

        transaction.Commit();

        transaction.IsCompleted.Should().BeTrue();
        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 80))
            .Should().ContainSingle().Which.Name.Should().Be("tx-committed");
    }

    [Fact]
    public void TxInsert_Rollback_ShouldUndoTheRowAndLeaveTheSessionUsable()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 81, Name = "tx-rolledback", Price = 8.1m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(insert, transaction).Should().Equal("tx-rolledback");

            transaction.Rollback();

            transaction.IsCompleted.Should().BeTrue();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 81))
            .Should().BeEmpty();

        var after = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 82, Name = "after-rollback", Price = 8.2m, Active = true })
            .Returning(x => x.Name);

        harness.Executor.ExecuteInsertReturning(after).Should().Equal("after-rollback");
    }

    [Fact]
    public void Tx_BeginWhileActive_ShouldRefuseByNameAndLeaveTheActiveTransactionUnchanged()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 83, Name = "tx-nested", Price = 8.3m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(insert, transaction).Should().Equal("tx-nested");

            var act = () => harness.Executor.BeginNativeTransaction();

            act.Should().Throw<InvalidOperationException>().WithMessage("*already active*");
            transaction.IsCompleted.Should().BeFalse();

            transaction.Rollback();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 83))
            .Should().BeEmpty();

        var committed = harness.Executor.BeginNativeTransaction();
        using (committed)
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 84, Name = "tx-after-nested-refusal", Price = 8.4m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(insert, committed).Should().Equal("tx-after-nested-refusal");
            committed.Commit();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 84))
            .Should().ContainSingle().Which.Name.Should().Be("tx-after-nested-refusal");
    }

    [Fact]
    public void Tx_OutsideCallsWhileActive_ShouldRefuseByNameWithoutEndingOrCommittingTheTransaction()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 85, Name = "tx-owner-work", Price = 8.5m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(insert, transaction).Should().Equal("tx-owner-work");

            var outsideInsert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 86, Name = "outside-86", Price = 8.6m, Active = true })
                .Returning(x => x.Name);

            var insertAct = () => harness.Executor.ExecuteInsertReturning(outsideInsert);
            insertAct.Should().Throw<NotSupportedException>()
                .WithMessage("*does not run while a native transaction is active*");

            var queryAct = () => harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 85));
            queryAct.Should().Throw<NotSupportedException>()
                .WithMessage("*does not run while a native transaction is active*");

            var update = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, "changed-outside")
                .Where(x => x.Id == 85)
                .Returning(x => x.Name);

            var updateAct = () => harness.Executor.ExecuteUpdateReturning(update);
            updateAct.Should().Throw<NotSupportedException>()
                .WithMessage("*does not run while a native transaction is active*");

            transaction.IsCompleted.Should().BeFalse();
            var nestedAct = () => harness.Executor.BeginNativeTransaction();
            nestedAct.Should().Throw<InvalidOperationException>().WithMessage("*already active*");

            transaction.Commit();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 85 || x.Id == 86))
            .Should().ContainSingle().Which.Name.Should().Be("tx-owner-work");
    }

    [Fact]
    public void TxInsert_UnsupportedShape_ShouldRefuseByNameBeforeWritingAndKeepTheTransactionActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var identityFunction = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 87, Name = "tx-idfunc-87", Price = 8.7m, Active = true })
                .ReturningIdentity<int>();

            var act = () => harness.Executor.ExecuteInsertReturning(identityFunction, transaction);

            act.Should().Throw<NotSupportedException>().WithMessage("*identity*");
            transaction.IsCompleted.Should().BeFalse();

            transaction.Rollback();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 87))
            .Should().BeEmpty();
    }

    [Fact]
    public void Tx_CommittedTransactionReuse_ShouldRefuseByNameBeforeWriting()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var transaction = harness.Executor.BeginNativeTransaction();
        using (transaction)
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 89, Name = "tx-committed-89", Price = 8.9m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(insert, transaction).Should().Equal("tx-committed-89");
            transaction.Commit();
        }

        var reuse = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 90, Name = "tx-reused-90", Price = 9m, Active = true })
            .Returning(x => x.Name);

        var act = () => harness.Executor.ExecuteInsertReturning(reuse, transaction);

        act.Should().Throw<InvalidOperationException>().WithMessage("*already completed*");

        var commitAct = () => transaction.Commit();
        commitAct.Should().Throw<InvalidOperationException>().WithMessage("*already completed*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 90))
            .Should().BeEmpty();
    }

    [Fact]
    public void Tx_DisposeWithoutEnding_ShouldRollBackTheInsert()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var transaction = harness.Executor.BeginNativeTransaction();
        var insert = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 91, Name = "tx-disposed-91", Price = 9.1m, Active = true })
            .Returning(x => x.Name);

        harness.Executor.ExecuteInsertReturning(insert, transaction).Should().Equal("tx-disposed-91");

        transaction.Dispose();

        transaction.IsCompleted.Should().BeTrue();
        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 91))
            .Should().BeEmpty();
    }

    [Fact]
    public void TxSelect_SeesOwnInsertBeforeCommit_AndRollbackUndoesIt()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 92, Name = "tx-select-92", Price = 9.2m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(insert, transaction).Should().Equal("tx-select-92");

            var seen = harness.Executor.ToList<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 92), transaction);

            seen.Should().ContainSingle().Which.Should().BeEquivalentTo(new PgInlineItem
            {
                Id = 92,
                Name = "tx-select-92",
                Price = 9.2m,
                Active = true,
            });
            transaction.IsCompleted.Should().BeFalse();

            var unseen = harness.Executor.ToList<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 999), transaction);

            unseen.Should().BeEmpty();
            transaction.IsCompleted.Should().BeFalse();

            transaction.Rollback();

            transaction.IsCompleted.Should().BeTrue();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 92))
            .Should().BeEmpty();
    }

    [Fact]
    public void TxSelect_Commit_ShouldPersistTheRowAndLeaveTheSessionUsable()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 93, Name = "tx-select-93", Price = 9.3m, Active = false })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(insert, transaction).Should().Equal("tx-select-93");

            harness.Executor.ToList<PgInlineItem>(
                    ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 93), transaction)
                .Should().ContainSingle().Which.Name.Should().Be("tx-select-93");

            transaction.Commit();

            transaction.IsCompleted.Should().BeTrue();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 93))
            .Should().ContainSingle().Which.Name.Should().Be("tx-select-93");
    }

    [Fact]
    public void TxSelect_CompletedTransaction_ShouldRefuseByNameBeforeReading()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var transaction = harness.Executor.BeginNativeTransaction();
        using (transaction)
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 94, Name = "tx-select-94", Price = 9.4m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(insert, transaction).Should().Equal("tx-select-94");
            transaction.Commit();
        }

        var act = () => harness.Executor.ToList<PgInlineItem>(
            ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 94), transaction);

        act.Should().Throw<InvalidOperationException>().WithMessage("*already completed*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 94))
            .Should().ContainSingle().Which.Name.Should().Be("tx-select-94");
    }

    [Fact]
    public void TxSelect_Join_ShouldRefuseByNameBeforeDispatchAndKeepTheTransactionActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 95, Name = "tx-join-95", Price = 9.5m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(insert, transaction).Should().Equal("tx-join-95");

            var joined = ctx.From<PgInlineItem>()
                .Join<PgInlineJoinItem>((a, b) => a.Id == b.Id)
                .Where(p => p.Item1.Id == 95)
                .Select(p => p.Item1.Id);

            var act = () => harness.Executor.ToList<int>(ctx, joined, transaction);

            act.Should().Throw<NotSupportedException>().WithMessage("*JOIN/multi-source*before dispatch*");
            transaction.IsCompleted.Should().BeFalse();

            harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 95), transaction)
                .Should().ContainSingle().Which.Name.Should().Be("tx-join-95");

            transaction.Commit();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 95))
            .Should().ContainSingle().Which.Name.Should().Be("tx-join-95");
    }

    [Fact]
    public void TxSelect_ReadOnlyCte_ShouldRefuseByNameBeforeDispatchAndKeepTheTransactionActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 96, Name = "tx-cte-96", Price = 9.6m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(insert, transaction).Should().Equal("tx-cte-96");

            var cte = ctx.From<PgInlineItem>().Where(x => x.Id == 96).Select(x => new { x.Id }).AsCte("tx_cte96");

            var act = () => harness.Executor.ToList<int>(ctx, ctx.From(cte).Select(r => r.Id), transaction);

            act.Should().Throw<NotSupportedException>().WithMessage("*WITH/CTE*before dispatch*");
            transaction.IsCompleted.Should().BeFalse();

            harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 96), transaction)
                .Should().ContainSingle().Which.Name.Should().Be("tx-cte-96");

            transaction.Rollback();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 96))
            .Should().BeEmpty();
    }

    [Fact]
    public void TxUpdate_Rollback_ShouldRestoreThePreviousValueAndLeaveNeighboursUntouched()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values " +
            "(97, 'before-97', 9.7, true), (98, 'neighbour-98', 9.8, true)");

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var targetId = 97;
            var newName = "tx-after-97";
            var update = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, newName)
                .Where(x => x.Id == targetId)
                .Returning(x => x.Name);

            harness.Executor.ExecuteUpdateReturning(update, transaction).Should().Equal("tx-after-97");
            transaction.IsCompleted.Should().BeFalse();

            var noMatch = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, "never-999")
                .Where(x => x.Id == 999)
                .Returning(x => x.Name);

            harness.Executor.ExecuteUpdateReturning(noMatch, transaction).Should().BeEmpty();
            transaction.IsCompleted.Should().BeFalse();

            var seen = harness.Executor.ToList<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 97), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("tx-after-97");

            transaction.Rollback();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 97 || x.Id == 98))
            .Should().BeEquivalentTo([
                new PgInlineItem { Id = 97, Name = "before-97", Price = 9.7m, Active = true },
                new PgInlineItem { Id = 98, Name = "neighbour-98", Price = 9.8m, Active = true },
            ]);
    }

    [Fact]
    public void TxUpdate_Commit_ShouldPersistTheNewValueAndCompletedReuseShouldRefuseByName()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values " +
            "(99, 'before-99', 9.9, false), (100, 'neighbour-100', 10, false)");

        var transaction = harness.Executor.BeginNativeTransaction();
        using (transaction)
        {
            var update = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, "tx-after-99")
                .Where(x => x.Id == 99)
                .Returning(x => x.Name);

            harness.Executor.ExecuteUpdateReturning(update, transaction).Should().Equal("tx-after-99");
            transaction.IsCompleted.Should().BeFalse();

            transaction.Commit();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 99 || x.Id == 100))
            .Should().BeEquivalentTo([
                new PgInlineItem { Id = 99, Name = "tx-after-99", Price = 9.9m, Active = false },
                new PgInlineItem { Id = 100, Name = "neighbour-100", Price = 10m, Active = false },
            ]);

        var reuse = ctx.CreateUpdateBuilder<PgInlineItem>()
            .Set(x => x.Name, "never-reused")
            .Where(x => x.Id == 99)
            .Returning(x => x.Name);

        var act = () => harness.Executor.ExecuteUpdateReturning(reuse, transaction);

        act.Should().Throw<InvalidOperationException>().WithMessage("*already completed*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 99))
            .Should().ContainSingle().Which.Name.Should().Be("tx-after-99");
    }

    [Fact]
    public void TxUpdate_WithoutPredicate_ShouldRefuseByNameBeforeChangingDataAndKeepTheTransactionActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (101, 'before-101', 10.1, true)");

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var update = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, "never-101")
                .Returning(x => x.Name);

            var act = () => harness.Executor.ExecuteUpdateReturning(update, transaction);

            act.Should().Throw<NotSupportedException>().WithMessage("*explicit limiting predicate*");
            transaction.IsCompleted.Should().BeFalse();

            harness.Executor.ToList<PgInlineItem>(
                    ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 101), transaction)
                .Should().ContainSingle().Which.Name.Should().Be("before-101");

            transaction.Rollback();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 101))
            .Should().ContainSingle().Which.Name.Should().Be("before-101");
    }

    [Fact]
    public void TxDelete_Rollback_ShouldRestoreTheDeletedRowAndLeaveNeighboursUntouched()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values " +
            "(102, 'delete-102', 10.2, true), (103, 'neighbour-103', 10.3, true)");

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var targetId = 102;
            var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == targetId)
                .Returning(x => x.Name);

            harness.Executor.ExecuteDeleteReturning(delete, transaction).Should().Equal("delete-102");
            transaction.IsCompleted.Should().BeFalse();

            var noMatch = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == 999)
                .Returning(x => x.Name);

            harness.Executor.ExecuteDeleteReturning(noMatch, transaction).Should().BeEmpty();
            transaction.IsCompleted.Should().BeFalse();

            var seen = harness.Executor.ToList<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 102 || x.Id == 103), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("neighbour-103");

            transaction.Rollback();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 102 || x.Id == 103))
            .Should().BeEquivalentTo([
                new PgInlineItem { Id = 102, Name = "delete-102", Price = 10.2m, Active = true },
                new PgInlineItem { Id = 103, Name = "neighbour-103", Price = 10.3m, Active = true },
            ]);
    }

    [Fact]
    public void TxDelete_Commit_ShouldPersistTheDeletionAndCompletedReuseShouldRefuseByName()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values " +
            "(104, 'delete-104', 10.4, false), (105, 'neighbour-105', 10.5, false)");

        var transaction = harness.Executor.BeginNativeTransaction();
        using (transaction)
        {
            var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == 104)
                .Returning(x => x.Name);

            harness.Executor.ExecuteDeleteReturning(delete, transaction).Should().Equal("delete-104");
            transaction.IsCompleted.Should().BeFalse();

            transaction.Commit();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 104 || x.Id == 105))
            .Should().BeEquivalentTo([
                new PgInlineItem { Id = 105, Name = "neighbour-105", Price = 10.5m, Active = false },
            ]);

        var reuse = ctx.CreateDeleteBuilder<PgInlineItem>()
            .Where(x => x.Id == 105)
            .Returning(x => x.Name);

        var act = () => harness.Executor.ExecuteDeleteReturning(reuse, transaction);

        act.Should().Throw<InvalidOperationException>().WithMessage("*already completed*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 105))
            .Should().ContainSingle().Which.Name.Should().Be("neighbour-105");
    }

    [Fact]
    public void TxDelete_WithoutPredicate_ShouldRefuseByNameBeforeChangingDataAndKeepTheTransactionActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (106, 'before-106', 10.6, true)");

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Returning(x => x.Name);

            var act = () => harness.Executor.ExecuteDeleteReturning(delete, transaction);

            act.Should().Throw<NotSupportedException>().WithMessage("*explicit limiting predicate*");
            transaction.IsCompleted.Should().BeFalse();

            harness.Executor.ToList<PgInlineItem>(
                    ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 106), transaction)
                .Should().ContainSingle().Which.Name.Should().Be("before-106");

            transaction.Rollback();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 106))
            .Should().ContainSingle().Which.Name.Should().Be("before-106");
    }

    [Fact]
    public void TxSavepoint_RollbackTo_ShouldKeepThePreSavepointInsertAndUndoThePostSavepointInsert()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var before = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 120, Name = "before-sp-120", Price = 12m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(before, transaction).Should().Equal("before-sp-120");

            transaction.CreateSavepoint("sp_after_120");
            transaction.IsCompleted.Should().BeFalse();

            var after = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 121, Name = "after-sp-121", Price = 12.1m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(after, transaction).Should().Equal("after-sp-121");

            harness.Executor.ToList<PgInlineItem>(
                    ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 120 || x.Id == 121), transaction)
                .Should().BeEquivalentTo([
                    new PgInlineItem { Id = 120, Name = "before-sp-120", Price = 12m, Active = true },
                    new PgInlineItem { Id = 121, Name = "after-sp-121", Price = 12.1m, Active = true },
                ]);

            transaction.RollbackToSavepoint("sp_after_120");
            transaction.IsCompleted.Should().BeFalse();

            harness.Executor.ToList<PgInlineItem>(
                    ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 120 || x.Id == 121), transaction)
                .Should().ContainSingle().Which.Name.Should().Be("before-sp-120");

            transaction.Commit();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 120 || x.Id == 121))
            .Should().ContainSingle().Which.Name.Should().Be("before-sp-120");

        var usable = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 122, Name = "after-sp-commit-122", Price = 12.2m, Active = true })
            .Returning(x => x.Name);

        harness.Executor.ExecuteInsertReturning(usable).Should().Equal("after-sp-commit-122");
    }

    [Theory]
    [InlineData(true, 260)]
    [InlineData(false, 262)]
    public async Task TxAsyncSavepoint_PartialRollback_ShouldLeaveTheOuterOutcomeToTheCaller(bool commit, int id)
    {
        var executor = PgInlineHarness.Shared.Executor;
        var ctx = CreatePlannerContext();
        var afterId = id + 1;
        var query = ctx.From<PgInlineItem>().Where(x => x.Id == id || x.Id == afterId);
        const string name = "sp_async";

        // Resolve the additive API by signature so this regression also executes on the accepted basis.
        var create = GetTransactionOperation("CreateSavepointAsync");
        var rollbackTo = GetTransactionOperation("RollbackToSavepointAsync");

        using (var synchronous = executor.BeginNativeTransaction())
        {
            Func<Task> wrongCreate = () => create(synchronous, name);
            Func<Task> wrongRollback = () => rollbackTo(synchronous, name);
            await wrongCreate.Should().ThrowAsync<InvalidOperationException>().WithMessage("*begun synchronously*");
            await wrongRollback.Should().ThrowAsync<InvalidOperationException>().WithMessage("*begun synchronously*");
            synchronous.IsCompleted.Should().BeFalse();
            synchronous.Rollback();
        }

        using var transaction = await executor.BeginNativeTransactionAsync();
        var before = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = id, Name = "before-async-savepoint", Price = 1m, Active = true })
            .Returning(x => x.Id);
        (await executor.ExecuteInsertReturningAsync(before, transaction, TestContext.Current.CancellationToken)).Should().Equal(id);

        Func<Task> missing = () => rollbackTo(transaction, name);
        Func<Task> invalid = () => create(transaction, "bad-name");
        Func<Task> invalidRollback = () => rollbackTo(transaction, "bad-name");
        await missing.Should().ThrowAsync<InvalidOperationException>().WithMessage("*no savepoint created*");
        await invalid.Should().ThrowAsync<ArgumentException>().WithParameterName("name");
        await invalidRollback.Should().ThrowAsync<ArgumentException>().WithParameterName("name");
        transaction.IsCompleted.Should().BeFalse();
        (await executor.ToListAsync<PgInlineItem>(ctx, query, transaction, TestContext.Current.CancellationToken)).Should().ContainSingle().Which.Id.Should().Be(id);

        await create(transaction, name);
        var after = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = afterId, Name = "after-async-savepoint", Price = 2m, Active = true })
            .Returning(x => x.Id);
        (await executor.ExecuteInsertReturningAsync(after, transaction, TestContext.Current.CancellationToken)).Should().Equal(afterId);

        Func<Task> duplicate = () => create(transaction, name);
        Func<Task> mismatch = () => rollbackTo(transaction, "SP_ASYNC");
        await duplicate.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already has*");
        await mismatch.Should().ThrowAsync<InvalidOperationException>().WithMessage("*unknown savepoint name*");
        Action syncCreate = () => transaction.CreateSavepoint("sp_other");
        Action syncRollback = () => transaction.RollbackToSavepoint(name);
        Action syncRelease = () => transaction.ReleaseSavepoint(name);
        syncCreate.Should().Throw<InvalidOperationException>().WithMessage("*begun asynchronously*");
        syncRollback.Should().Throw<InvalidOperationException>().WithMessage("*begun asynchronously*");
        syncRelease.Should().Throw<InvalidOperationException>().WithMessage("*begun asynchronously*");
        transaction.IsCompleted.Should().BeFalse();
        (await executor.ToListAsync<PgInlineItem>(ctx, query, transaction, TestContext.Current.CancellationToken)).Select(x => x.Id).Should().BeEquivalentTo([id, afterId]);

        await rollbackTo(transaction, name);
        await duplicate.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already has*");
        await rollbackTo(transaction, name);
        await transaction.ReleaseSavepointAsync(name, TestContext.Current.CancellationToken);
        transaction.IsCompleted.Should().BeFalse();
        (await executor.ToListAsync<PgInlineItem>(ctx, query, transaction, TestContext.Current.CancellationToken)).Should().ContainSingle().Which.Id.Should().Be(id);

        if (commit)
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        else
            await transaction.RollbackAsync(TestContext.Current.CancellationToken);

        transaction.IsCompleted.Should().BeTrue();
        Func<Task> completedCreate = () => create(transaction, name);
        Func<Task> completedRollback = () => rollbackTo(transaction, name);
        await completedCreate.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already completed*");
        await completedRollback.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already completed*");

        var persisted = executor.ToList<PgInlineItem>(ctx, query);
        if (commit)
            persisted.Should().ContainSingle().Which.Id.Should().Be(id);
        else
            persisted.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true, 264)]
    [InlineData(false, 266)]
    public async Task TxAsyncSavepoint_Release_ShouldLeaveTheOuterOutcomeToTheCaller(bool commit, int id)
    {
        var executor = PgInlineHarness.Shared.Executor;
        var ctx = CreatePlannerContext();
        var afterId = id + 1;
        var query = ctx.From<PgInlineItem>().Where(x => x.Id == id || x.Id == afterId);
        const string name = "sp_release_async";

        using (var synchronous = executor.BeginNativeTransaction())
        {
            synchronous.CreateSavepoint(name);
            Func<Task> wrongMode = () => synchronous.ReleaseSavepointAsync(name, TestContext.Current.CancellationToken);
            await wrongMode.Should().ThrowAsync<InvalidOperationException>().WithMessage("*begun synchronously*");
            synchronous.ReleaseSavepoint(name);
            synchronous.Rollback();
        }

        using var transaction = await executor.BeginNativeTransactionAsync();
        Func<Task> release = () => transaction.ReleaseSavepointAsync(name, TestContext.Current.CancellationToken);
        Func<Task> invalid = () => transaction.ReleaseSavepointAsync("bad-name", TestContext.Current.CancellationToken);
        await invalid.Should().ThrowAsync<ArgumentException>().WithParameterName("name");
        await release.Should().ThrowAsync<InvalidOperationException>().WithMessage("*no savepoint created*");

        var before = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = id, Name = "before-async-release", Price = 1m, Active = true })
            .Returning(x => x.Id);
        (await executor.ExecuteInsertReturningAsync(before, transaction, TestContext.Current.CancellationToken)).Should().Equal(id);

        await transaction.CreateSavepointAsync(name, TestContext.Current.CancellationToken);
        var after = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = afterId, Name = "after-async-release", Price = 2m, Active = true })
            .Returning(x => x.Id);
        (await executor.ExecuteInsertReturningAsync(after, transaction, TestContext.Current.CancellationToken)).Should().Equal(afterId);

        Func<Task> mismatch = () => transaction.ReleaseSavepointAsync("SP_RELEASE_ASYNC", TestContext.Current.CancellationToken);
        await mismatch.Should().ThrowAsync<InvalidOperationException>().WithMessage("*unknown savepoint name*");
        await release();

        Func<Task> rollbackToReleased = () => transaction.RollbackToSavepointAsync(name, TestContext.Current.CancellationToken);
        await release.Should().ThrowAsync<InvalidOperationException>().WithMessage("*no savepoint created*");
        await rollbackToReleased.Should().ThrowAsync<InvalidOperationException>().WithMessage("*no savepoint created*");
        transaction.IsCompleted.Should().BeFalse();
        (await executor.ToListAsync<PgInlineItem>(ctx, query, transaction, TestContext.Current.CancellationToken)).Select(x => x.Id).Should().BeEquivalentTo([id, afterId]);

        if (commit)
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        else
            await transaction.RollbackAsync(TestContext.Current.CancellationToken);

        await release.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already completed*");
        var persisted = executor.ToList<PgInlineItem>(ctx, query).Select(x => x.Id);
        persisted.Should().BeEquivalentTo(commit ? [id, afterId] : Array.Empty<int>());
    }


    [Fact]
    public async Task ToList_PreparedPlanCache_ShouldReusePlanRebindParametersAndAllowOneOffBypass()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        long PreparedCount() => harness.Executor.ExecuteRaw("select count(*) from pg_prepared_statements").Scalar<long>();

        var baseline = PreparedCount();
        var minPrice = 0m;
        var id = 940;
        var active = true;
        var firstQuery = ctx.From<PgInlineSourceItem>()
            .Where(x => x.Id == id && x.Price > minPrice && x.Active == active)
            .Select(x => new { x.Id, x.Name, x.Price });

        var first = harness.Executor.ToList(ctx, firstQuery);
        first.Should().ContainSingle().Which.Name.Should().Be("source-940");
        var afterFirst = PreparedCount();
        afterFirst.Should().Be(baseline + 1);

        var id2 = 941;
        var active2 = false;
        var secondQuery = ctx.From<PgInlineSourceItem>()
            .Where(x => x.Id == id2 && x.Price > minPrice && x.Active == active2)
            .Select(x => new { x.Id, x.Name, x.Price });

        var second = await harness.Executor.ToListAsync(ctx, secondQuery, TestContext.Current.CancellationToken);
        second.Should().ContainSingle().Which.Name.Should().Be("source-941");
        PreparedCount().Should().Be(afterFirst);

        var bypass = harness.Executor.ToList(ctx, secondQuery, storeInCache: false);
        bypass.Should().ContainSingle().Which.Name.Should().Be("source-941");

        var third = await harness.Executor.ToListAsync(ctx, firstQuery, TestContext.Current.CancellationToken);
        third.Should().ContainSingle().Which.Name.Should().Be("source-940");
        PreparedCount().Should().Be(afterFirst);

        var mixed = ctx.From<PgInlineSourceItem>()
            .Where(x => x.Id == id && x.Name != "absent")
            .Select(x => new { x.Id, x.Name });
        harness.Executor.ToList(ctx, mixed).Should().ContainSingle().Which.Name.Should().Be("source-940");
        PreparedCount().Should().Be(afterFirst + 1);
    }

    [Fact]
    public async Task ExecuteRawAndProcedure_ShouldBindParametersProceduresAndRefuseOutputParameters()
    {
        var harness = PgInlineHarness.Shared;
        var executor = harness.Executor;
        executor.Execute("drop table if exists pginline_raw_items");
        executor.Execute("create table pginline_raw_items (id integer primary key, name text not null)");

        var insert = executor.ExecuteRaw(
            "insert into pginline_raw_items (id, name) values (@id, @name)",
            new ProcedureParameter("id", 1),
            new ProcedureParameter("name", "raw-one"));
        insert.AffectedRows.Should().Be(1);

        var selected = executor.ExecuteRaw(
            "select name from pginline_raw_items where id = @id",
            new ProcedureParameter("id", 1));
        selected.RowCount.Should().Be(1);
        selected.Columns.Should().Equal("name");
        selected.Scalar<string>().Should().Be("raw-one");

        var updated = executor.ExecuteRaw(
            "update pginline_raw_items set name = @name where id = @id",
            new ProcedureParameter("name", "raw-updated"),
            new ProcedureParameter("id", 1));
        updated.AffectedRows.Should().Be(1);
        executor.ExecuteRaw("select name from pginline_raw_items where id = 1").Scalar<string>().Should().Be("raw-updated");

        var asyncInsert = await executor.ExecuteRawAsync(
            "insert into pginline_raw_items (id, name) values (@id, @name)",
            new[] { new ProcedureParameter("id", 2), new ProcedureParameter("name", "raw-two") },
            TestContext.Current.CancellationToken);
        asyncInsert.AffectedRows.Should().Be(1);

        using (var cts = new CancellationTokenSource())
        {
            cts.Cancel();
            Func<Task> canceled = async () => await executor.ExecuteRawAsync(
                "insert into pginline_raw_items (id, name) values (@id, @name)",
                new[] { new ProcedureParameter("id", 3), new ProcedureParameter("name", "raw-canceled") },
                cts.Token);
            await canceled.Should().ThrowAsync<OperationCanceledException>();
        }
        executor.ExecuteRaw("select count(*) from pginline_raw_items where id = 3").Scalar<long>().Should().Be(0);

        Action output = () => executor.ExecuteRaw(
            "insert into pginline_raw_items (id, name) values (@id, @name)",
            new ProcedureParameter("id", 4, ParameterDirection.Output),
            new ProcedureParameter("name", "raw-output"));
        output.Should().Throw<NotSupportedException>().WithMessage("*input parameters only*");
        executor.ExecuteRaw("select count(*) from pginline_raw_items where id = 4").Scalar<long>().Should().Be(0);

        executor.Execute(
            "create or replace procedure pginline_raw_proc(p_id integer, p_name text) " +
            "language sql as $$ insert into pginline_raw_items (id, name) values (p_id, p_name) $$");
        executor.ExecuteProcedure(
            "pginline_raw_proc",
            new ProcedureParameter("p_id", 10),
            new ProcedureParameter("p_name", "proc-ten"));
        executor.ExecuteRaw("select name from pginline_raw_items where id = 10").Scalar<string>().Should().Be("proc-ten");

        using (var transaction = executor.BeginNativeTransaction())
        {
            executor.ExecuteProcedure(
                "pginline_raw_proc",
                new[] { new ProcedureParameter("p_id", 11), new ProcedureParameter("p_name", "proc-eleven") },
                transaction);
            executor.ExecuteRaw("select name from pginline_raw_items where id = 11", Array.Empty<ProcedureParameter>(), transaction)
                .Scalar<string>().Should().Be("proc-eleven");
            transaction.Rollback();
        }
        executor.ExecuteRaw("select count(*) from pginline_raw_items where id = 11").Scalar<long>().Should().Be(0);

        Action procOutput = () => executor.ExecuteProcedure(
            "pginline_raw_proc",
            new ProcedureParameter("p_id", 12, ParameterDirection.Output),
            new ProcedureParameter("p_name", "proc-output"));
        procOutput.Should().Throw<NotSupportedException>().WithMessage("*input parameters only*");
        executor.ExecuteRaw("select count(*) from pginline_raw_items where id = 12").Scalar<long>().Should().Be(0);
    }

    [Fact]
    public async Task ExecuteBatch_ShouldPreserveOrderAtomicRollbackAndSequentialFailure()
    {
        var harness = PgInlineHarness.Shared;
        var executor = harness.Executor;
        executor.Execute("drop table if exists pginline_batch_items");
        executor.Execute("create table pginline_batch_items (id integer primary key, name text not null)");

        PgInlineBatchStatement Insert(int id, string name) => new(
            "insert into pginline_batch_items (id, name) values (@id, @name)",
            new ProcedureParameter("id", id),
            new ProcedureParameter("name", name));

        var atomic = executor.ExecuteBatch(
            [Insert(1, "batch-one"), Insert(2, "batch-two")],
            PgInlineBatchMode.Atomic);
        atomic.Results.Should().HaveCount(2);
        atomic.Results.Select(r => r.AffectedRows).Should().Equal(1L, 1L);
        executor.ExecuteRaw("select count(*) from pginline_batch_items").Scalar<long>().Should().Be(2);

        var atomicFailure = () => executor.ExecuteBatch(
            [Insert(3, "batch-three"), Insert(1, "batch-duplicate"), Insert(4, "batch-four")],
            PgInlineBatchMode.Atomic);
        var atomicError = atomicFailure.Should().Throw<PgInlineBatchException>().Which;
        atomicError.FailedIndex.Should().Be(1);
        atomicError.CompletedResults.Should().ContainSingle();
        executor.ExecuteRaw("select count(*) from pginline_batch_items where id in (3, 4)").Scalar<long>().Should().Be(0);

        var sequentialFailure = () => executor.ExecuteBatch(
            [Insert(5, "batch-five"), Insert(1, "batch-duplicate"), Insert(6, "batch-six")],
            PgInlineBatchMode.Sequential);
        var sequentialError = sequentialFailure.Should().Throw<PgInlineBatchException>().Which;
        sequentialError.FailedIndex.Should().Be(1);
        sequentialError.CompletedResults.Should().ContainSingle();
        executor.ExecuteRaw("select count(*) from pginline_batch_items where id = 5").Scalar<long>().Should().Be(1);
        executor.ExecuteRaw("select count(*) from pginline_batch_items where id = 6").Scalar<long>().Should().Be(0);

        var asyncBatch = await executor.ExecuteBatchAsync(
            [Insert(7, "batch-seven"), Insert(8, "batch-eight")],
            PgInlineBatchMode.Atomic,
            TestContext.Current.CancellationToken);
        asyncBatch.Results.Should().HaveCount(2);
        executor.ExecuteRaw("select count(*) from pginline_batch_items where id in (7, 8)").Scalar<long>().Should().Be(2);

        Action empty = () => executor.ExecuteBatch(Array.Empty<PgInlineBatchStatement>(), PgInlineBatchMode.Atomic);
        empty.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task Copy_ShouldStreamContentSupportProgressAndLeaveSessionUsableAfterEarlyFailure()
    {
        var harness = PgInlineHarness.Shared;
        var executor = harness.Executor;
        executor.Execute("drop table if exists pginline_copy_items");
        executor.Execute("create table pginline_copy_items (id integer primary key, name text not null)");
        executor.Execute("insert into pginline_copy_items (id, name) values (1, 'alpha'), (2, 'beta')");

        var progress = new RecordingProgress();
        var destination = new MemoryStream();
        var export = executor.CopyTo(
            "COPY (SELECT id, name FROM pginline_copy_items ORDER BY id) TO STDOUT WITH (FORMAT csv)",
            destination,
            progress);
        export.Rows.Should().Be(2);
        export.ColumnCount.Should().Be(2);
        export.Format.Should().Be("Text");
        export.BytesTransferred.Should().BeGreaterThan(0);
        Encoding.UTF8.GetString(destination.ToArray()).Should().Be("1,alpha\n2,beta\n");
        progress.Values.Should().NotBeEmpty();

        using var source = new MemoryStream(Encoding.UTF8.GetBytes("3,gamma\n4,\"delta,four\"\n"));
        var import = executor.CopyFrom(
            "COPY pginline_copy_items (id, name) FROM STDIN WITH (FORMAT csv)",
            source);
        import.Rows.Should().Be(2);
        executor.ExecuteRaw("select name from pginline_copy_items where id = 4").Scalar<string>().Should().Be("delta,four");

        using var asyncSource = new MemoryStream(Encoding.UTF8.GetBytes("5,epsilon\n"));
        var asyncImport = await executor.CopyFromAsync(
            "COPY pginline_copy_items (id, name) FROM STDIN WITH (FORMAT csv)",
            asyncSource,
            TestContext.Current.CancellationToken);
        asyncImport.Rows.Should().Be(1);
        executor.ExecuteRaw("select count(*) from pginline_copy_items where id = 5").Scalar<long>().Should().Be(1);

        Action earlyFailure = () => executor.CopyTo(
            "COPY (SELECT id, name FROM pginline_copy_items ORDER BY id) TO STDOUT WITH (FORMAT csv)",
            new ThrowingWriteStream(3));
        earlyFailure.Should().Throw<IOException>();
        executor.ExecuteRaw("select count(*) from pginline_copy_items").Scalar<long>().Should().Be(5);
    }

    [Fact]
    public async Task Stream_ShouldReadTypedRowsOneByOneWithConverterAndAsyncSupport()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        var executor = harness.Executor;
        executor.Execute(
            "insert into pginline_items (id, name, price, active) values (221, '[stream-221]', 22.1, true)");
        executor.Execute(
            "update pginline_items set name = '[stream-221]' where id = 221");

        using (var reader = executor.Stream<PgInlineItem>(
                   ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 42 || x.Id == 43)))
        {
            var rows = new List<PgInlineItem>();
            while (reader.Read())
                rows.Add(reader.Current);
            rows.Select(r => r.Id).Should().BeEquivalentTo([42, 43]);
            reader.Columns.Should().Contain("id").And.Contain("name");
        }

        await using (var asyncReader = await executor.StreamAsync<PgInlineItem>(
                         ctx,
                         ctx.From<PgInlineItem>().Where(x => x.Id == 42 || x.Id == 43),
                         TestContext.Current.CancellationToken))
        {
            var rows = new List<PgInlineItem>();
            while (await asyncReader.ReadAsync(TestContext.Current.CancellationToken))
                rows.Add(asyncReader.Current);
            rows.Select(r => r.Id).Should().BeEquivalentTo([42, 43]);
        }

        using (var converterReader = executor.Stream<PgInlineConverterItem>(
                   ctx, ctx.From<PgInlineConverterItem>().Where(x => x.Id == 221)))
        {
            converterReader.Read().Should().BeTrue();
            converterReader.Current.Name.Should().Be("stream-221");
            converterReader.Read().Should().BeFalse();
        }

        using (var transaction = executor.BeginNativeTransaction())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 222, Name = "stream-tx-222", Price = 22.2m, Active = true })
                .Returning(x => x.Name);
            executor.ExecuteInsertReturning(insert, transaction).Should().Equal("stream-tx-222");

            using (var reader = executor.Stream<PgInlineItem>(
                       ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 222), transaction))
            {
                reader.Read().Should().BeTrue();
                reader.Current.Name.Should().Be("stream-tx-222");
                reader.Read().Should().BeFalse();
            }
            transaction.Rollback();
        }
        executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 222)).Should().BeEmpty();
        executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 42))
            .Should().ContainSingle().Which.Name.Should().Be("alpha");
    }

    [Fact]
    public void PgVector_ShouldBindParametersAndMaterialiseEntityValuesIncludingNull()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        var executor = harness.Executor;
        executor.Execute("create extension if not exists vector");
        executor.Execute("drop table if exists pginline_vector_items");
        executor.Execute("create table pginline_vector_items (id integer primary key, embedding vector(3))");

        executor.ExecuteRaw(
            "insert into pginline_vector_items (id, embedding) values (@id, @embedding)",
            new ProcedureParameter("id", 1),
            new ProcedureParameter("embedding", new PgVector([1f, 2f, 3f]))).AffectedRows.Should().Be(1);
        executor.ExecuteRaw(
            "insert into pginline_vector_items (id, embedding) values (@id, @embedding)",
            new ProcedureParameter("id", 2),
            new ProcedureParameter("embedding", null)).AffectedRows.Should().Be(1);

        executor.ExecuteRaw("select embedding::text from pginline_vector_items where id = 1")
            .Scalar<string>().Should().Be("[1,2,3]");

        var rows = executor.ToList<PgInlineVectorItem>(
            ctx, ctx.From<PgInlineVectorItem>().Where(x => x.Id == 1 || x.Id == 2));
        rows.Should().HaveCount(2);
        rows.Single(r => r.Id == 1).Embedding!.Value.ToArray().Should().Equal(1f, 2f, 3f);
        rows.Single(r => r.Id == 2).Embedding.Should().BeNull();
    }


    [Fact]
    public void NativeIntArray_ShouldBindParametersAndMaterialiseEntityValuesIncludingNullEmptyAndBounds()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        var executor = harness.Executor;
        executor.Execute("drop table if exists pginline_r5_array_items");
        executor.Execute("create table pginline_r5_array_items (id integer primary key, scores integer[])");
        executor.Execute(
            "insert into pginline_r5_array_items (id, scores) values (1, ARRAY[7,8,9]), (2, '{}'::integer[]), (3, null)");

        executor.ExecuteRaw(
            "insert into pginline_r5_array_items (id, scores) values (@id, @scores)",
            new ProcedureParameter("id", 4),
            new ProcedureParameter("scores", new[] { int.MaxValue, -5, int.MinValue })).AffectedRows.Should().Be(1);

        var matched = executor.ExecuteRaw(
            "select id from pginline_r5_array_items where scores = @scores order by id",
            new ProcedureParameter("scores", new[] { 7, 8, 9 }));
        matched.RowCount.Should().Be(1);
        matched.Get<int>(0, 0).Should().Be(1);

        var inserted = executor.ExecuteInsertReturning(
            ctx.CreateInsertBuilder<PgInlineR5ArrayItem>()
                .Values(new PgInlineR5ArrayItem { Id = 5, Scores = new[] { 42 } })
                .Returning(x => x.Scores));
        inserted.Should().ContainSingle();
        inserted[0].Should().Equal(42);

        var rows = executor.ToList<PgInlineR5ArrayItem>(
            ctx, ctx.From<PgInlineR5ArrayItem>().Where(x => x.Id >= 1 && x.Id <= 5));
        rows.Should().HaveCount(5);
        rows.Single(r => r.Id == 1).Scores.Should().Equal(7, 8, 9);
        rows.Single(r => r.Id == 2).Scores.Should().BeEmpty();
        rows.Single(r => r.Id == 3).Scores.Should().BeNull();
        rows.Single(r => r.Id == 4).Scores.Should().Equal(int.MaxValue, -5, int.MinValue);
        rows.Single(r => r.Id == 5).Scores.Should().Equal(42);

        using (var reader = executor.Stream(ctx, ctx.From<PgInlineR5ArrayItem>().Where(x => x.Id == 1).Select(x => x)))
        {
            reader.Read().Should().BeTrue();
            reader.Current.Scores.Should().Equal(7, 8, 9);
            reader.Read().Should().BeFalse();
        }
    }

    [Fact]
    public void TypesAndNulls_ShouldMaterialiseProviderValuesThroughTheNativeMapper()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        var executor = harness.Executor;
        executor.Execute("drop table if exists pginline_type_items");
        executor.Execute(
            "create table pginline_type_items (id integer primary key, small int2, big int8, ratio float8, flag boolean, " +
            "label text, uid uuid, day date, time time, at timestamptz, payload bytea, doc jsonb)");
        executor.Execute(
            "insert into pginline_type_items values " +
            "(1, 12, 9000000000, 2.5, true, 'typed', '11111111-1111-1111-1111-111111111111', " +
            "'2024-02-03', '04:05:06', '2024-02-03T04:05:06+00:00', '\\x010203'::bytea, '{\"a\":1}'::jsonb)");
        executor.Execute(
            "insert into pginline_type_items values " +
            "(2, null, null, null, false, null, null, null, null, null, null, null)");

        var typed = executor.ToList<PgInlineTypeItem>(ctx, ctx.From<PgInlineTypeItem>().Where(x => x.Id == 1))
            .Should().ContainSingle().Subject;
        typed.Small.Should().Be(12);
        typed.Big.Should().Be(9000000000);
        typed.Ratio.Should().Be(2.5);
        typed.Flag.Should().BeTrue();
        typed.Label.Should().Be("typed");
        typed.Uid.Should().Be(Guid.Parse("11111111-1111-1111-1111-111111111111"));
        typed.Day.Should().Be(new DateOnly(2024, 2, 3));
        typed.Time.Should().Be(new TimeOnly(4, 5, 6));
        typed.At.Should().Be(new DateTimeOffset(2024, 2, 3, 4, 5, 6, TimeSpan.Zero));
        typed.Payload.Should().Equal(1, 2, 3);
        typed.Doc.Should().NotBeNull();
        typed.Doc!.Value.GetProperty("a").GetInt32().Should().Be(1);

        var withNulls = executor.ToList(
                ctx,
                ctx.From<PgInlineTypeItem>().Where(x => x.Id == 2).Select(x => new { x.Flag, x.Label, x.Payload, x.Doc }))
            .Should().ContainSingle().Subject;
        withNulls.Flag.Should().BeFalse();
        withNulls.Label.Should().BeNull();
        withNulls.Payload.Should().BeNull();
        withNulls.Doc.Should().BeNull();
    }

    [Fact]
    public async Task NativeTransaction_IsolationCancellationAndDisposeAsync_ShouldPreserveSemantics()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        var executor = harness.Executor;

        Action invalidIsolation = () => executor.BeginNativeTransaction(IsolationLevel.Chaos);
        invalidIsolation.Should().Throw<NotSupportedException>();

        using (var serializable = executor.BeginNativeTransaction(IsolationLevel.Serializable))
        {
            serializable.IsolationLevel.Should().Be(IsolationLevel.Serializable);
            executor.ExecuteRaw("show transaction_isolation", Array.Empty<ProcedureParameter>(), serializable)
                .Scalar<string>().Should().Be("serializable");
            serializable.Rollback();
        }

        using (var repeatable = await executor.BeginNativeTransactionAsync(
                   IsolationLevel.RepeatableRead, TestContext.Current.CancellationToken))
        {
            repeatable.IsolationLevel.Should().Be(IsolationLevel.RepeatableRead);
            var isolation = await executor.ExecuteRawAsync(
                "show transaction_isolation",
                Array.Empty<ProcedureParameter>(),
                repeatable,
                TestContext.Current.CancellationToken);
            isolation.Scalar<string>().Should().Be("repeatable read");
            await repeatable.RollbackAsync(TestContext.Current.CancellationToken);
        }

        var activeTx = await executor.BeginNativeTransactionAsync();
        var insertActive = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 501, Name = "dispose-async-active", Price = 5m, Active = true })
            .Returning(x => x.Name);
        (await executor.ExecuteInsertReturningAsync(insertActive, activeTx, TestContext.Current.CancellationToken))
            .Should().Equal("dispose-async-active");
        (await executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 501), activeTx, TestContext.Current.CancellationToken))
            .Should().ContainSingle();
        await activeTx.DisposeAsync();
        activeTx.IsCompleted.Should().BeTrue();
        executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 501)).Should().BeEmpty();

        var committedTx = await executor.BeginNativeTransactionAsync();
        var insertCommitted = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 502, Name = "dispose-async-committed", Price = 5.1m, Active = true })
            .Returning(x => x.Name);
        (await executor.ExecuteInsertReturningAsync(insertCommitted, committedTx, TestContext.Current.CancellationToken))
            .Should().Equal("dispose-async-committed");
        await committedTx.CommitAsync(TestContext.Current.CancellationToken);
        await committedTx.DisposeAsync();
        executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 502))
            .Should().ContainSingle().Which.Name.Should().Be("dispose-async-committed");

        var transaction = await executor.BeginNativeTransactionAsync();
        var insert = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 503, Name = "cancel-503", Price = 5.2m, Active = true })
            .Returning(x => x.Name);
        (await executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken))
            .Should().Equal("cancel-503");
        using (var cts = new CancellationTokenSource())
        {
            cts.Cancel();
            Func<Task> canceledQuery = async () => await executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 503), transaction, cts.Token);
            await canceledQuery.Should().ThrowAsync<OperationCanceledException>();

            Func<Task> canceledCommit = async () => await transaction.CommitAsync(cts.Token);
            await canceledCommit.Should().ThrowAsync<OperationCanceledException>();
        }
        transaction.IsCompleted.Should().BeFalse();
        (await executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 503), transaction, TestContext.Current.CancellationToken))
            .Should().ContainSingle().Which.Name.Should().Be("cancel-503");
        await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 503)).Should().BeEmpty();
    }

    [Fact]
    public void TxSavepoint_MultipleSavepoints_ShouldFollowPostgresRollbackAndReleaseOrder()
    {
        var harness = PgInlineHarness.Shared;
        var executor = harness.Executor;
        executor.Execute("delete from pginline_all_items");

        using (var transaction = executor.BeginNativeTransaction())
        {
            executor.ExecuteRaw(
                "insert into pginline_all_items (id, name, price, active) values (@id, @name, 1, true)",
                new[] { new ProcedureParameter("id", 601), new ProcedureParameter("name", "multi-601") },
                transaction);

            transaction.CreateSavepoint("sp_a");
            executor.ExecuteRaw(
                "insert into pginline_all_items (id, name, price, active) values (@id, @name, 1, true)",
                new[] { new ProcedureParameter("id", 602), new ProcedureParameter("name", "multi-602") },
                transaction);

            transaction.CreateSavepoint("sp_b");
            executor.ExecuteRaw(
                "insert into pginline_all_items (id, name, price, active) values (@id, @name, 1, true)",
                new[] { new ProcedureParameter("id", 603), new ProcedureParameter("name", "multi-603") },
                transaction);

            transaction.RollbackToSavepoint("sp_a");
            executor.ExecuteRaw(
                    "select count(*) from pginline_all_items where id in (601, 602, 603)",
                    Array.Empty<ProcedureParameter>(),
                    transaction)
                .Scalar<long>().Should().Be(1);

            Action rollbackB = () => transaction.RollbackToSavepoint("sp_b");
            rollbackB.Should().Throw<InvalidOperationException>().WithMessage("*unknown savepoint name*");

            transaction.RollbackToSavepoint("sp_a");
            transaction.ReleaseSavepoint("sp_a");
            transaction.IsCompleted.Should().BeFalse();

            Action releaseAgain = () => transaction.ReleaseSavepoint("sp_a");
            releaseAgain.Should().Throw<InvalidOperationException>().WithMessage("*no savepoint created*");
            transaction.Commit();
        }

        executor.ExecuteRaw("select count(*) from pginline_all_items where id in (601, 602, 603)")
            .Scalar<long>().Should().Be(1);
        executor.ExecuteRaw("select count(*) from pginline_all_items where id = 601")
            .Scalar<long>().Should().Be(1);
    }

    private static Func<PgInlinePostgresTransaction, string, Task> GetTransactionOperation(string name)
    {
        var method = typeof(PgInlinePostgresTransaction).GetMethod(name, [typeof(string)]);
        method.Should().NotBeNull($"the public native transaction must support {name}");
        return method!.CreateDelegate<Func<PgInlinePostgresTransaction, string, Task>>();
    }

    [Fact]
    public void TxSavepoint_InvalidAndRepeatedCalls_ShouldRefuseByNameWithoutChangingDataOrEndingTheTransaction()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var before = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 123, Name = "guard-sp-123", Price = 12.3m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(before, transaction).Should().Equal("guard-sp-123");

            var rollbackBeforeCreate = () => transaction.RollbackToSavepoint("sp_missing");
            rollbackBeforeCreate.Should().Throw<InvalidOperationException>()
                .WithMessage("*has no savepoint created*");
            transaction.IsCompleted.Should().BeFalse();

            var nullName = () => transaction.CreateSavepoint(null!);
            nullName.Should().Throw<ArgumentNullException>().WithParameterName("name");

            var emptyName = () => transaction.CreateSavepoint("");
            emptyName.Should().Throw<ArgumentException>().WithParameterName("name");

            var hyphenName = () => transaction.CreateSavepoint("bad-name");
            hyphenName.Should().Throw<ArgumentException>().WithMessage("*savepoint name*is invalid*");

            var digitName = () => transaction.CreateSavepoint("1abc");
            digitName.Should().Throw<ArgumentException>().WithParameterName("name");

            var longName = () => transaction.CreateSavepoint(new string('a', 64));
            longName.Should().Throw<ArgumentException>().WithMessage("*savepoint name*is invalid*");

            transaction.CreateSavepoint("sp_guard");
            transaction.IsCompleted.Should().BeFalse();

            transaction.CreateSavepoint("sp_other");
            transaction.IsCompleted.Should().BeFalse();

            var unknownRollback = () => transaction.RollbackToSavepoint("sp_missing");
            unknownRollback.Should().Throw<InvalidOperationException>()
                .WithMessage("*does not match*unknown savepoint name*");

            var after = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 124, Name = "guard-after-124", Price = 12.4m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(after, transaction).Should().Equal("guard-after-124");

            transaction.RollbackToSavepoint("sp_guard");
            transaction.IsCompleted.Should().BeFalse();

            harness.Executor.ToList<PgInlineItem>(
                    ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 123 || x.Id == 124), transaction)
                .Should().ContainSingle().Which.Name.Should().Be("guard-sp-123");

            transaction.RollbackToSavepoint("sp_guard");
            transaction.IsCompleted.Should().BeFalse();

            transaction.CreateSavepoint("sp_second");
            transaction.IsCompleted.Should().BeFalse();
            transaction.Commit();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 123 || x.Id == 124))
            .Should().ContainSingle().Which.Name.Should().Be("guard-sp-123");
    }

    [Fact]
    public void TxSavepoint_FullRollback_ShouldDiscardThePreSavepointInsertToo()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var before = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 125, Name = "full-rollback-125", Price = 12.5m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(before, transaction).Should().Equal("full-rollback-125");

            transaction.CreateSavepoint("sp_full_rollback");
            transaction.RollbackToSavepoint("sp_full_rollback");
            transaction.IsCompleted.Should().BeFalse();

            transaction.Rollback();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 125))
            .Should().BeEmpty();
    }

    [Fact]
    public void TxSavepoint_DisposeWithoutEnding_ShouldDiscardThePreSavepointInsertToo()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var before = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 127, Name = "dispose-sp-127", Price = 12.7m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(before, transaction).Should().Equal("dispose-sp-127");

            transaction.CreateSavepoint("sp_dispose");
            transaction.RollbackToSavepoint("sp_dispose");
            transaction.IsCompleted.Should().BeFalse();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 127))
            .Should().BeEmpty();
    }

    [Fact]
    public void TxSavepoint_CompletedTransaction_ShouldRefuseCreateAndRollbackToByName()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var transaction = harness.Executor.BeginNativeTransaction();
        using (transaction)
        {
            var before = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 129, Name = "completed-sp-129", Price = 12.9m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(before, transaction).Should().Equal("completed-sp-129");

            transaction.CreateSavepoint("sp_done");
            transaction.RollbackToSavepoint("sp_done");
            transaction.Commit();
        }

        var createAct = () => transaction.CreateSavepoint("sp_new");
        createAct.Should().Throw<InvalidOperationException>().WithMessage("*already completed*");

        var rollbackAct = () => transaction.RollbackToSavepoint("sp_done");
        rollbackAct.Should().Throw<InvalidOperationException>().WithMessage("*already completed*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 129))
            .Should().ContainSingle().Which.Name.Should().Be("completed-sp-129");
    }

    [Fact]
    public void TxSavepointRelease_Release_ShouldKeepBeforeAndAfterInsertsAndStayActiveUntilCommit()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var before = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 130, Name = "before-rel-130", Price = 13m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(before, transaction).Should().Equal("before-rel-130");

            transaction.CreateSavepoint("sp_rel_130");

            var after = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 131, Name = "after-rel-131", Price = 13.1m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(after, transaction).Should().Equal("after-rel-131");

            transaction.ReleaseSavepoint("sp_rel_130");
            transaction.IsCompleted.Should().BeFalse();

            var afterRelease = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 132, Name = "after-release-132", Price = 13.2m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(afterRelease, transaction).Should().Equal("after-release-132");

            harness.Executor.ToList<PgInlineItem>(
                    ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 130 || x.Id == 131 || x.Id == 132), transaction)
                .Should().BeEquivalentTo([
                    new PgInlineItem { Id = 130, Name = "before-rel-130", Price = 13m, Active = true },
                    new PgInlineItem { Id = 131, Name = "after-rel-131", Price = 13.1m, Active = true },
                    new PgInlineItem { Id = 132, Name = "after-release-132", Price = 13.2m, Active = true },
                ]);

            transaction.Commit();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 130 || x.Id == 131 || x.Id == 132))
            .Should().BeEquivalentTo([
                new PgInlineItem { Id = 130, Name = "before-rel-130", Price = 13m, Active = true },
                new PgInlineItem { Id = 131, Name = "after-rel-131", Price = 13.1m, Active = true },
                new PgInlineItem { Id = 132, Name = "after-release-132", Price = 13.2m, Active = true },
            ]);

        var usable = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 133, Name = "after-rel-commit-133", Price = 13.3m, Active = true })
            .Returning(x => x.Name);

        harness.Executor.ExecuteInsertReturning(usable).Should().Equal("after-rel-commit-133");
    }

    [Fact]
    public void TxSavepointRelease_ReleaseThenRollback_ShouldDiscardBeforeAndAfterInserts()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var before = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 134, Name = "rel-rollback-134", Price = 13.4m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(before, transaction).Should().Equal("rel-rollback-134");

            transaction.CreateSavepoint("sp_rel_rollback");

            var after = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 135, Name = "rel-rollback-after-135", Price = 13.5m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(after, transaction).Should().Equal("rel-rollback-after-135");

            transaction.ReleaseSavepoint("sp_rel_rollback");
            transaction.IsCompleted.Should().BeFalse();

            transaction.Rollback();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 134 || x.Id == 135))
            .Should().BeEmpty();
    }

    [Fact]
    public void TxSavepointRelease_DisposeAfterRelease_ShouldDiscardBeforeAndAfterInserts()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var before = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 136, Name = "rel-dispose-136", Price = 13.6m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(before, transaction).Should().Equal("rel-dispose-136");

            transaction.CreateSavepoint("sp_rel_dispose");

            var after = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 137, Name = "rel-dispose-after-137", Price = 13.7m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(after, transaction).Should().Equal("rel-dispose-after-137");

            transaction.ReleaseSavepoint("sp_rel_dispose");
            transaction.IsCompleted.Should().BeFalse();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 136 || x.Id == 137))
            .Should().BeEmpty();
    }

    [Fact]
    public void TxSavepointRelease_InvalidAndAfterReleaseCalls_ShouldRefuseByNameWithoutChangingDataOrEndingTheTransaction()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var before = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 138, Name = "rel-guard-138", Price = 13.8m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(before, transaction).Should().Equal("rel-guard-138");

            var releaseBeforeCreate = () => transaction.ReleaseSavepoint("sp_missing");
            releaseBeforeCreate.Should().Throw<InvalidOperationException>()
                .WithMessage("*has no savepoint created*");
            transaction.IsCompleted.Should().BeFalse();

            var nullName = () => transaction.ReleaseSavepoint(null!);
            nullName.Should().Throw<ArgumentNullException>().WithParameterName("name");

            var emptyName = () => transaction.ReleaseSavepoint("");
            emptyName.Should().Throw<ArgumentException>().WithParameterName("name");

            var hyphenName = () => transaction.ReleaseSavepoint("bad-name");
            hyphenName.Should().Throw<ArgumentException>().WithMessage("*savepoint name*is invalid*");

            var digitName = () => transaction.ReleaseSavepoint("1abc");
            digitName.Should().Throw<ArgumentException>().WithParameterName("name");

            var longName = () => transaction.ReleaseSavepoint(new string('a', 64));
            longName.Should().Throw<ArgumentException>().WithMessage("*savepoint name*is invalid*");

            transaction.CreateSavepoint("sp_rel_guard");
            transaction.IsCompleted.Should().BeFalse();

            var unknownRelease = () => transaction.ReleaseSavepoint("sp_other");
            unknownRelease.Should().Throw<InvalidOperationException>()
                .WithMessage("*does not match*unknown savepoint name*");

            var caseOnlyRelease = () => transaction.ReleaseSavepoint("SP_REL_GUARD");
            caseOnlyRelease.Should().Throw<InvalidOperationException>()
                .WithMessage("*does not match*unknown savepoint name*");

            var after = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 139, Name = "rel-guard-after-139", Price = 13.9m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(after, transaction).Should().Equal("rel-guard-after-139");

            transaction.ReleaseSavepoint("sp_rel_guard");
            transaction.IsCompleted.Should().BeFalse();

            var repeatedRelease = () => transaction.ReleaseSavepoint("sp_rel_guard");
            repeatedRelease.Should().Throw<InvalidOperationException>()
                .WithMessage("*no savepoint created*");

            var rollbackToReleased = () => transaction.RollbackToSavepoint("sp_rel_guard");
            rollbackToReleased.Should().Throw<InvalidOperationException>()
                .WithMessage("*no savepoint created*");

            transaction.CreateSavepoint("sp_second_rel");
            transaction.IsCompleted.Should().BeFalse();

            var afterRelease = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 140, Name = "rel-guard-after-release-140", Price = 14m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(afterRelease, transaction).Should().Equal("rel-guard-after-release-140");

            harness.Executor.ToList<PgInlineItem>(
                    ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 138 || x.Id == 139 || x.Id == 140), transaction)
                .Should().BeEquivalentTo([
                    new PgInlineItem { Id = 138, Name = "rel-guard-138", Price = 13.8m, Active = true },
                    new PgInlineItem { Id = 139, Name = "rel-guard-after-139", Price = 13.9m, Active = true },
                    new PgInlineItem { Id = 140, Name = "rel-guard-after-release-140", Price = 14m, Active = true },
                ]);

            transaction.Commit();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 138 || x.Id == 139 || x.Id == 140))
            .Should().BeEquivalentTo([
                new PgInlineItem { Id = 138, Name = "rel-guard-138", Price = 13.8m, Active = true },
                new PgInlineItem { Id = 139, Name = "rel-guard-after-139", Price = 13.9m, Active = true },
                new PgInlineItem { Id = 140, Name = "rel-guard-after-release-140", Price = 14m, Active = true },
            ]);
    }

    [Fact]
    public void TxSavepointRelease_AfterRollbackTo_ShouldReleaseAndStayActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var before = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 141, Name = "rel-after-rb-141", Price = 14.1m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(before, transaction).Should().Equal("rel-after-rb-141");

            transaction.CreateSavepoint("sp_rel_after_rb");

            var after = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 142, Name = "rel-after-rb-after-142", Price = 14.2m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(after, transaction).Should().Equal("rel-after-rb-after-142");

            transaction.RollbackToSavepoint("sp_rel_after_rb");
            transaction.IsCompleted.Should().BeFalse();

            transaction.ReleaseSavepoint("sp_rel_after_rb");
            transaction.IsCompleted.Should().BeFalse();

            harness.Executor.ToList<PgInlineItem>(
                    ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 141 || x.Id == 142), transaction)
                .Should().ContainSingle().Which.Name.Should().Be("rel-after-rb-141");

            transaction.Commit();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 141 || x.Id == 142))
            .Should().ContainSingle().Which.Name.Should().Be("rel-after-rb-141");
    }

    [Fact]
    public void TxSavepointRelease_CompletedTransaction_ShouldRefuseReleaseCreateAndRollbackToByName()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var transaction = harness.Executor.BeginNativeTransaction();
        using (transaction)
        {
            var before = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 143, Name = "rel-completed-143", Price = 14.3m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(before, transaction).Should().Equal("rel-completed-143");

            transaction.CreateSavepoint("sp_rel_done");
            transaction.ReleaseSavepoint("sp_rel_done");
            transaction.Commit();
        }

        var releaseAct = () => transaction.ReleaseSavepoint("sp_rel_done");
        releaseAct.Should().Throw<InvalidOperationException>().WithMessage("*already completed*");

        var rollbackAct = () => transaction.RollbackToSavepoint("sp_rel_done");
        rollbackAct.Should().Throw<InvalidOperationException>().WithMessage("*already completed*");

        var createAct = () => transaction.CreateSavepoint("sp_rel_new");
        createAct.Should().Throw<InvalidOperationException>().WithMessage("*already completed*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 143))
            .Should().ContainSingle().Which.Name.Should().Be("rel-completed-143");
    }

    [Fact]
    public async Task TxAsyncInsert_Commit_ShouldPersistTheRowAndReturnTheTypedReturningValue()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using var transaction = await harness.Executor.BeginNativeTransactionAsync();
        transaction.IsCompleted.Should().BeFalse();

        var insert = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 150, Name = "async-tx-committed", Price = 15m, Active = true })
            .Returning(x => x.Name);

        var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);

        names.Should().Equal("async-tx-committed");
        transaction.IsCompleted.Should().BeFalse();

        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        transaction.IsCompleted.Should().BeTrue();
        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 150))
            .Should().ContainSingle().Which.Name.Should().Be("async-tx-committed");

        var after = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 151, Name = "after-async-commit", Price = 15.1m, Active = true })
            .Returning(x => x.Name);

        harness.Executor.ExecuteInsertReturning(after).Should().Equal("after-async-commit");
    }

    [Fact]
    public async Task TxAsyncInsert_Rollback_ShouldUndoTheRowAndLeaveTheSessionUsable()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 152, Name = "async-tx-rolledback", Price = 15.2m, Active = true })
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);

            names.Should().Equal("async-tx-rolledback");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);

            transaction.IsCompleted.Should().BeTrue();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 152))
            .Should().BeEmpty();

        var after = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 153, Name = "after-async-rollback", Price = 15.3m, Active = true })
            .Returning(x => x.Name);

        harness.Executor.ExecuteInsertReturning(after).Should().Equal("after-async-rollback");
    }

    [Fact]
    public async Task TxAsync_BeginWhileActive_ShouldRefuseByNameAndLeaveTheActiveTransactionUnchanged()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 154, Name = "async-tx-nested", Price = 15.4m, Active = true })
                .Returning(x => x.Name);

            var insertNames = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);
            insertNames.Should().Equal("async-tx-nested");

            var asyncAct = async () => await harness.Executor.BeginNativeTransactionAsync();
            await asyncAct.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already active*");

            var syncAct = () => harness.Executor.BeginNativeTransaction();
            syncAct.Should().Throw<InvalidOperationException>().WithMessage("*already active*");

            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 154))
            .Should().BeEmpty();
    }

    [Fact]
    public async Task TxAsync_SynchronousCalls_ShouldRefuseByNameWithoutEndingOrCommittingTheTransaction()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 155, Name = "async-owner-work", Price = 15.5m, Active = true })
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);
            names.Should().Equal("async-owner-work");

            var syncInsert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 156, Name = "sync-join-attempt", Price = 15.6m, Active = true })
                .Returning(x => x.Name);

            var insertAct = () => harness.Executor.ExecuteInsertReturning(syncInsert, transaction);
            insertAct.Should().Throw<InvalidOperationException>()
                .WithMessage("*synchronously*does not accept synchronous*ExecuteInsertReturningAsync*");

            var queryAct = () => harness.Executor.ToList<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 155), transaction);
            queryAct.Should().Throw<InvalidOperationException>()
                .WithMessage("*synchronously*async SELECT is not supported*");

            var update = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, "changed-by-sync")
                .Where(x => x.Id == 155)
                .Returning(x => x.Name);

            var updateAct = () => harness.Executor.ExecuteUpdateReturning(update, transaction);
            updateAct.Should().Throw<InvalidOperationException>()
                .WithMessage("*synchronously*async UPDATE is not supported*");

            var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == 155)
                .Returning(x => x.Name);

            var deleteAct = () => harness.Executor.ExecuteDeleteReturning(delete, transaction);
            deleteAct.Should().Throw<InvalidOperationException>()
                .WithMessage("*synchronously*async DELETE is not supported*");

            var commitAct = () => transaction.Commit();
            commitAct.Should().Throw<InvalidOperationException>()
                .WithMessage("*synchronously*CommitAsync*");

            var rollbackAct = () => transaction.Rollback();
            rollbackAct.Should().Throw<InvalidOperationException>()
                .WithMessage("*synchronously*RollbackAsync*");

            var savepointAct = () => transaction.CreateSavepoint("sp_async_tx");
            savepointAct.Should().Throw<InvalidOperationException>()
                .WithMessage("*synchronously*async savepoints are not supported*");

            transaction.IsCompleted.Should().BeFalse();

            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 155 || x.Id == 156))
            .Should().ContainSingle().Which.Name.Should().Be("async-owner-work");
    }

    [Fact]
    public async Task TxSync_AsynchronousCalls_ShouldRefuseByNameWithoutEndingOrCommittingTheTransaction()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 157, Name = "sync-owner-work", Price = 15.7m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(insert, transaction).Should().Equal("sync-owner-work");

            var asyncInsert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 158, Name = "async-join-attempt", Price = 15.8m, Active = true })
                .Returning(x => x.Name);

            var insertAct = async () => await harness.Executor.ExecuteInsertReturningAsync(asyncInsert, transaction, TestContext.Current.CancellationToken);
            await insertAct.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*asynchronously*does not accept asynchronous*ExecuteInsertReturning*");

            var commitAct = async () => await transaction.CommitAsync(TestContext.Current.CancellationToken);
            await commitAct.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*asynchronously*use Commit instead*");

            var rollbackAct = async () => await transaction.RollbackAsync(TestContext.Current.CancellationToken);
            await rollbackAct.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*asynchronously*use Rollback instead*");

            transaction.IsCompleted.Should().BeFalse();

            transaction.Commit();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 157 || x.Id == 158))
            .Should().ContainSingle().Which.Name.Should().Be("sync-owner-work");
    }

    [Fact]
    public async Task TxAsyncInsert_UnsupportedShape_ShouldRefuseByNameBeforeWritingAndKeepTheTransactionActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var identityFunction = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 159, Name = "async-tx-idfunc-159", Price = 15.9m, Active = true })
                .ReturningIdentity<int>();

            var act = async () => await harness.Executor.ExecuteInsertReturningAsync(identityFunction, transaction, TestContext.Current.CancellationToken);

            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*identity*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 159))
            .Should().BeEmpty();
    }

    [Fact]
    public async Task TxAsyncInsert_ConverterReturning_ShouldWriteAndReadThroughTheConverter()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineConverterItem>()
                .Values(new PgInlineConverterItem { Id = 161, Name = "async-converter", Price = 16.1m, Active = true })
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);

            names.Should().Equal("async-converter");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 161))
            .Should().ContainSingle().Which.Name.Should().Be("[async-converter]");
    }

    [Fact]
    public async Task TxAsyncInsert_CompletedReuse_ShouldRefuseByNameBeforeWriting()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var transaction = await harness.Executor.BeginNativeTransactionAsync();
        using (transaction)
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 162, Name = "async-tx-committed-162", Price = 16.2m, Active = true })
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);
            names.Should().Equal("async-tx-committed-162");
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        var reuse = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 163, Name = "async-tx-reused-163", Price = 16.3m, Active = true })
            .Returning(x => x.Name);

        var act = async () => await harness.Executor.ExecuteInsertReturningAsync(reuse, transaction, TestContext.Current.CancellationToken);
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already completed*");

        var commitAct = async () => await transaction.CommitAsync(TestContext.Current.CancellationToken);
        await commitAct.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already completed*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 163))
            .Should().BeEmpty();
    }

    [Fact]
    public async Task TxAsync_DisposeWithoutEnding_ShouldRollBackTheInsert()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var transaction = await harness.Executor.BeginNativeTransactionAsync();
        var insert = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 164, Name = "async-tx-disposed-164", Price = 16.4m, Active = true })
            .Returning(x => x.Name);

        var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);
        names.Should().Equal("async-tx-disposed-164");

        transaction.Dispose();

        transaction.IsCompleted.Should().BeTrue();
        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 164))
            .Should().BeEmpty();
    }

    [Fact]
    public async Task TxAsyncInsert_WithNonPostgresContext_ShouldRefuseByName()
    {
        var harness = PgInlineHarness.Shared;
        using var sqlite = new SqliteDataContext("Data Source=:memory:;Pooling=False", new DataContextBuilder());

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = sqlite.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 165, Name = "async-nonpg", Price = 16.5m, Active = true })
                .Returning(x => x.Name);

            var act = async () => await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);

            await act.Should().ThrowAsync<ArgumentException>().WithMessage("*PostgreSQL*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task TxAsync_OutsideNonTransactionalCalls_ShouldRefuseWhileActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 166, Name = "async-owner-166", Price = 16.6m, Active = true })
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);
            names.Should().Equal("async-owner-166");

            var outsideInsert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 167, Name = "outside-167", Price = 16.7m, Active = true })
                .Returning(x => x.Name);

            var insertAct = () => harness.Executor.ExecuteInsertReturning(outsideInsert);
            insertAct.Should().Throw<NotSupportedException>()
                .WithMessage("*does not run while a native transaction is active*");

            var queryAct = () => harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 166));
            queryAct.Should().Throw<NotSupportedException>()
                .WithMessage("*does not run while a native transaction is active*");

            transaction.IsCompleted.Should().BeFalse();

            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 166 || x.Id == 167))
            .Should().ContainSingle().Which.Name.Should().Be("async-owner-166");
    }

    [Fact]
    public async Task TxAsyncSelect_SeesOwnInsertBeforeCommit_AndRollbackUndoesIt()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 168, Name = "async-select-168", Price = 16.8m, Active = true })
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);
            names.Should().Equal("async-select-168");

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 168), transaction, TestContext.Current.CancellationToken);

            seen.Should().ContainSingle().Which.Should().BeEquivalentTo(new PgInlineItem
            {
                Id = 168,
                Name = "async-select-168",
                Price = 16.8m,
                Active = true,
            });
            transaction.IsCompleted.Should().BeFalse();

            var scalar = await harness.Executor.ToListAsync(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 168).Select(x => x.Name), transaction, TestContext.Current.CancellationToken);

            scalar.Should().Equal("async-select-168");
            transaction.IsCompleted.Should().BeFalse();

            var unseen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 999), transaction, TestContext.Current.CancellationToken);

            unseen.Should().BeEmpty();
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);

            transaction.IsCompleted.Should().BeTrue();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 168))
            .Should().BeEmpty();
    }

    [Fact]
    public async Task TxAsyncSelect_Commit_ShouldPersistTheRowAndLeaveTheSessionUsable()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 169, Name = "async-select-169", Price = 16.9m, Active = false })
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);
            names.Should().Equal("async-select-169");

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 169), transaction, TestContext.Current.CancellationToken);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-select-169");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.CommitAsync(TestContext.Current.CancellationToken);

            transaction.IsCompleted.Should().BeTrue();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 169))
            .Should().ContainSingle().Which.Name.Should().Be("async-select-169");

        var after = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 170, Name = "after-async-select-commit", Price = 17m, Active = true })
            .Returning(x => x.Name);

        harness.Executor.ExecuteInsertReturning(after).Should().Equal("after-async-select-commit");
    }

    [Fact]
    public async Task TxAsyncSelect_CompletedTransaction_ShouldRefuseByNameBeforeReading()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var transaction = await harness.Executor.BeginNativeTransactionAsync();
        using (transaction)
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 171, Name = "async-select-171", Price = 17.1m, Active = true })
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);
            names.Should().Equal("async-select-171");

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 171), transaction, TestContext.Current.CancellationToken);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-select-171");

            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        var act = async () => await harness.Executor.ToListAsync<PgInlineItem>(
            ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 171), transaction, TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already completed*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 171))
            .Should().ContainSingle().Which.Name.Should().Be("async-select-171");
    }

    [Fact]
    public async Task TxAsyncSelect_Join_ShouldRefuseByNameBeforeDispatchAndKeepTheTransactionActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 172, Name = "async-join-172", Price = 17.2m, Active = true })
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);
            names.Should().Equal("async-join-172");

            var joined = ctx.From<PgInlineItem>()
                .Join<PgInlineJoinItem>((a, b) => a.Id == b.Id)
                .Where(p => p.Item1.Id == 172)
                .Select(p => p.Item1.Id);

            var act = async () => await harness.Executor.ToListAsync<int>(ctx, joined, transaction, TestContext.Current.CancellationToken);

            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*JOIN/multi-source*before dispatch*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 172), transaction, TestContext.Current.CancellationToken);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-join-172");

            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 172))
            .Should().ContainSingle().Which.Name.Should().Be("async-join-172");
    }

    [Fact]
    public async Task TxAsyncSelect_ReadOnlyCte_ShouldRefuseByNameBeforeDispatchAndKeepTheTransactionActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 173, Name = "async-cte-173", Price = 17.3m, Active = true })
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);
            names.Should().Equal("async-cte-173");

            var cte = ctx.From<PgInlineItem>().Where(x => x.Id == 173).Select(x => new { x.Id }).AsCte("tx_async_cte173");

            var act = async () => await harness.Executor.ToListAsync<int>(ctx, ctx.From(cte).Select(r => r.Id), transaction, TestContext.Current.CancellationToken);

            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*WITH/CTE*before dispatch*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 173), transaction, TestContext.Current.CancellationToken);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-cte-173");

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 173))
            .Should().BeEmpty();
    }

    [Fact]
    public async Task TxAsyncSelect_OnSyncTransaction_ShouldRefuseByNameWithoutEndingTheTransaction()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 174, Name = "async-select-sync-174", Price = 17.4m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(insert, transaction).Should().Equal("async-select-sync-174");

            var act = async () => await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 174), transaction, TestContext.Current.CancellationToken);

            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*asynchronously*does not accept asynchronous*ToList*");
            transaction.IsCompleted.Should().BeFalse();

            transaction.Commit();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 174))
            .Should().ContainSingle().Which.Name.Should().Be("async-select-sync-174");
    }

    [Fact]
    public async Task TxAsyncSelect_ConverterProjection_ShouldMaterialiseThroughTheConverterAndKeepTheTransactionActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineConverterItem>()
                .Values(new PgInlineConverterItem { Id = 175, Name = "async-converter-select-175", Price = 17.5m, Active = true })
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);
            names.Should().Equal("async-converter-select-175");

            var seen = await harness.Executor.ToListAsync<PgInlineConverterItem>(
                ctx, ctx.From<PgInlineConverterItem>().Where(x => x.Id == 175), transaction, TestContext.Current.CancellationToken);

            seen.Should().ContainSingle().Which.Should().BeEquivalentTo(new PgInlineConverterItem
            {
                Id = 175,
                Name = "async-converter-select-175",
                Price = 17.5m,
                Active = true,
            });
            transaction.IsCompleted.Should().BeFalse();

            var stored = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 175), transaction, TestContext.Current.CancellationToken);
            stored.Should().ContainSingle().Which.Name.Should().Be("[async-converter-select-175]");

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 175))
            .Should().BeEmpty();
    }

    [Fact]
    public async Task TxAsyncSelect_WithNonPostgresContext_ShouldRefuseByName()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        using var sqlite = new SqliteDataContext("Data Source=:memory:;Pooling=False", new DataContextBuilder());

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 176, Name = "async-select-nonpg-176", Price = 17.6m, Active = true })
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);
            names.Should().Equal("async-select-nonpg-176");

            var act = async () => await harness.Executor.ToListAsync<PgInlineItem>(
                sqlite, sqlite.From<PgInlineItem>().Where(x => x.Id == 176), transaction, TestContext.Current.CancellationToken);

            await act.Should().ThrowAsync<ArgumentException>().WithMessage("*PostgreSQL*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 176))
            .Should().BeEmpty();
    }

    [Fact]
    public async Task TxAsyncSelect_CurrentParameter_DeterminesTheTypedResultInsideTheTransaction()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var firstInsert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 177, Name = "async-param-177", Price = 17.7m, Active = true })
                .Returning(x => x.Name);
            var firstNames = await harness.Executor.ExecuteInsertReturningAsync(firstInsert, transaction, TestContext.Current.CancellationToken);
            firstNames.Should().Equal("async-param-177");

            var secondInsert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 178, Name = "async-param-178", Price = 17.8m, Active = false })
                .Returning(x => x.Name);
            var secondNames = await harness.Executor.ExecuteInsertReturningAsync(secondInsert, transaction, TestContext.Current.CancellationToken);
            secondNames.Should().Equal("async-param-178");

            var wanted = 177;
            var firstSeen = await harness.Executor.ToListAsync(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == wanted).Select(x => x.Name), transaction, TestContext.Current.CancellationToken);

            firstSeen.Should().Equal("async-param-177");
            transaction.IsCompleted.Should().BeFalse();

            wanted = 178;
            var secondSeen = await harness.Executor.ToListAsync(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == wanted).Select(x => x.Name), transaction, TestContext.Current.CancellationToken);

            secondSeen.Should().Equal("async-param-178");
            transaction.IsCompleted.Should().BeFalse();

            var other = await harness.Executor.ToListAsync(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 999).Select(x => x.Name), transaction, TestContext.Current.CancellationToken);

            other.Should().BeEmpty();
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 177 || x.Id == 178))
            .Should().BeEmpty();
    }

    [Fact]
    public async Task TxAsyncSelect_NullTransaction_ShouldRefuseByName()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var act = async () => await harness.Executor.ToListAsync<PgInlineItem>(
            ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 42), null!, TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<ArgumentNullException>().WithMessage("*transaction*");
    }

    [Fact]
    public async Task TxAsyncSelect_Union_ShouldRefuseByNameBeforeDispatchAndKeepTheTransactionActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 179, Name = "async-union-179", Price = 17.9m, Active = true })
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);
            names.Should().Equal("async-union-179");

            var union = ctx.From<PgInlineItem>().Where(x => x.Id == 179).Select(x => x.Id)
                .Union(ctx.From<PgInlineItem>().Where(x => x.Id == 179).Select(x => x.Id));

            var act = async () => await harness.Executor.ToListAsync<int>(ctx, union, transaction, TestContext.Current.CancellationToken);

            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*UNION/set-operation*before dispatch*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 179), transaction, TestContext.Current.CancellationToken);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-union-179");

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 179))
            .Should().BeEmpty();
    }

    [Fact]
    public async Task TxAsyncSelect_DerivedSource_ShouldRefuseByNameBeforeDispatchAndKeepTheTransactionActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 180, Name = "async-derived-180", Price = 18m, Active = true })
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);
            names.Should().Equal("async-derived-180");

            var inner = ctx.From<PgInlineItem>().Where(x => x.Id == 180).Select(x => new { x.Id });
            var derived = ctx.From(inner).Select(r => r.Id);

            var act = async () => await harness.Executor.ToListAsync<int>(ctx, derived, transaction, TestContext.Current.CancellationToken);

            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*before dispatch*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 180), transaction, TestContext.Current.CancellationToken);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-derived-180");

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 180))
            .Should().BeEmpty();
    }

    [Fact]
    public async Task TxAsyncUpdate_Rollback_ShouldRestoreThePreviousValueAndLeaveNeighboursUntouched()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values " +
            "(181, 'async-before-181', 18.1, true), (182, 'async-neighbour-182', 18.2, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var targetId = 181;
            var newName = "async-after-181";
            var update = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, newName)
                .Where(x => x.Id == targetId)
                .Returning(x => x.Name);

            var returned = await harness.Executor.ExecuteUpdateReturningAsync(update, transaction, TestContext.Current.CancellationToken);
            returned.Should().Equal("async-after-181");
            transaction.IsCompleted.Should().BeFalse();

            var noMatch = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, "never-999")
                .Where(x => x.Id == 999)
                .Returning(x => x.Name);

            var noMatchReturned = await harness.Executor.ExecuteUpdateReturningAsync(noMatch, transaction, TestContext.Current.CancellationToken);
            noMatchReturned.Should().BeEmpty();
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 181), transaction, TestContext.Current.CancellationToken);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-after-181");

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 181 || x.Id == 182))
            .Should().BeEquivalentTo([
                new PgInlineItem { Id = 181, Name = "async-before-181", Price = 18.1m, Active = true },
                new PgInlineItem { Id = 182, Name = "async-neighbour-182", Price = 18.2m, Active = true },
            ]);
    }

    [Fact]
    public async Task TxAsyncUpdate_Commit_ShouldPersistTheNewValueAndLeaveTheSessionUsable()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values " +
            "(183, 'async-before-183', 18.3, false), (184, 'async-neighbour-184', 18.4, false)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var update = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, "async-after-183")
                .Where(x => x.Id == 183)
                .Returning(x => x.Name);

            var returned = await harness.Executor.ExecuteUpdateReturningAsync(update, transaction, TestContext.Current.CancellationToken);
            returned.Should().Equal("async-after-183");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.CommitAsync(TestContext.Current.CancellationToken);
            transaction.IsCompleted.Should().BeTrue();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 183 || x.Id == 184))
            .Should().BeEquivalentTo([
                new PgInlineItem { Id = 183, Name = "async-after-183", Price = 18.3m, Active = false },
                new PgInlineItem { Id = 184, Name = "async-neighbour-184", Price = 18.4m, Active = false },
            ]);

        var after = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 185, Name = "after-async-update-commit", Price = 18.5m, Active = true })
            .Returning(x => x.Name);

        harness.Executor.ExecuteInsertReturning(after).Should().Equal("after-async-update-commit");
    }

    [Fact]
    public async Task TxAsyncUpdate_CompletedReuse_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (186, 'async-before-186', 18.6, true)");

        var transaction = await harness.Executor.BeginNativeTransactionAsync();
        using (transaction)
        {
            var update = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, "async-after-186")
                .Where(x => x.Id == 186)
                .Returning(x => x.Name);

            var returned = await harness.Executor.ExecuteUpdateReturningAsync(update, transaction, TestContext.Current.CancellationToken);
            returned.Should().Equal("async-after-186");
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        var reuse = ctx.CreateUpdateBuilder<PgInlineItem>()
            .Set(x => x.Name, "never-reused-186")
            .Where(x => x.Id == 186)
            .Returning(x => x.Name);

        var act = async () => await harness.Executor.ExecuteUpdateReturningAsync(reuse, transaction, TestContext.Current.CancellationToken);
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already completed*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 186))
            .Should().ContainSingle().Which.Name.Should().Be("async-after-186");
    }

    [Fact]
    public async Task TxAsyncUpdate_WithoutPredicate_ShouldRefuseByNameBeforeChangingDataAndKeepTheTransactionActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (187, 'async-before-187', 18.7, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var update = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, "never-187")
                .Returning(x => x.Name);

            var act = async () => await harness.Executor.ExecuteUpdateReturningAsync(update, transaction, TestContext.Current.CancellationToken);
            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*explicit limiting predicate*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 187), transaction, TestContext.Current.CancellationToken);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-before-187");

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 187))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-187");
    }

    [Fact]
    public async Task TxAsyncUpdate_OnSyncTransaction_ShouldRefuseByNameWithoutEndingTheTransaction()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 188, Name = "sync-owner-188", Price = 18.8m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(insert, transaction).Should().Equal("sync-owner-188");

            var update = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, "changed-by-async")
                .Where(x => x.Id == 188)
                .Returning(x => x.Name);

            var act = async () => await harness.Executor.ExecuteUpdateReturningAsync(update, transaction, TestContext.Current.CancellationToken);
            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*asynchronously*does not accept asynchronous*ExecuteUpdateReturning*");
            transaction.IsCompleted.Should().BeFalse();

            transaction.Commit();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 188))
            .Should().ContainSingle().Which.Name.Should().Be("sync-owner-188");
    }

    [Fact]
    public async Task TxAsyncUpdate_NullTransaction_ShouldRefuseByName()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var update = ctx.CreateUpdateBuilder<PgInlineItem>()
            .Set(x => x.Name, "never-null-tx")
            .Where(x => x.Id == 42)
            .Returning(x => x.Name);

        var act = async () => await harness.Executor.ExecuteUpdateReturningAsync(update, null!, TestContext.Current.CancellationToken);
        await act.Should().ThrowAsync<ArgumentNullException>().WithMessage("*transaction*");
    }

    [Fact]
    public async Task TxAsyncUpdate_WithNonPostgresContext_ShouldRefuseByName()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (231, 'async-before-231', 18.1, true)");
        using var sqlite = new SqliteDataContext("Data Source=:memory:;Pooling=False", new DataContextBuilder());

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var update = sqlite.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, "never-sqlite")
                .Where(x => x.Id == 231)
                .Returning(x => x.Name);

            var act = async () => await harness.Executor.ExecuteUpdateReturningAsync(update, transaction, TestContext.Current.CancellationToken);
            await act.Should().ThrowAsync<ArgumentException>().WithMessage("*PostgreSQL*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 231))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-231");
    }

    [Fact]
    public async Task TxAsyncUpdate_ConverterReturning_ShouldReturnThroughTheConverterInsideTheTransaction()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (190, '[async-before-190]', 19, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var update = ctx.CreateUpdateBuilder<PgInlineConverterItem>()
                .Set(x => x.Price, 19.9m)
                .Where(x => x.Id == 190)
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteUpdateReturningAsync(update, transaction, TestContext.Current.CancellationToken);
            names.Should().Equal("async-before-190");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 190))
            .Should().ContainSingle().Which.Price.Should().Be(19m);
    }

    [Fact]
    public async Task TxAsyncUpdate_ConverterWrittenColumn_ShouldWriteThroughTheConverterInsideTheTransaction()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (191, 'before-191', 19.1, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var update = ctx.CreateUpdateBuilder<PgInlineConverterItem>()
                .Set(x => x.Name, "converter-191")
                .Where(x => x.Id == 191)
                .Returning(x => x.Price);

            var prices = await harness.Executor.ExecuteUpdateReturningAsync(update, transaction, TestContext.Current.CancellationToken);
            prices.Should().Equal(19.1m);
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 191), transaction, TestContext.Current.CancellationToken);

            seen.Should().ContainSingle().Which.Name.Should().Be("[converter-191]");

            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 191))
            .Should().ContainSingle().Which.Name.Should().Be("[converter-191]");
    }

    [Fact]
    public async Task TxAsyncUpdate_ExpressionAssignment_ShouldUpdateUsingTheExpressionInsideTheTransaction()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (192, 'async-before-192', 19.2, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var update = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Price, x => x.Price + 1m)
                .Where(x => x.Id == 192)
                .Returning(x => x.Price);

            var prices = await harness.Executor.ExecuteUpdateReturningAsync(update, transaction, TestContext.Current.CancellationToken);
            prices.Should().Equal(20.2m);
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 192), transaction, TestContext.Current.CancellationToken);

            seen.Should().ContainSingle().Which.Price.Should().Be(20.2m);

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 192))
            .Should().ContainSingle().Which.Price.Should().Be(19.2m);
    }

    [Fact]
    public async Task TxAsyncUpdate_CurrentParameters_DetermineTheValueAndTheRowInsideTheTransaction()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values " +
            "(194, 'async-param-before-194', 19.4, true), (195, 'async-param-before-195', 19.5, false)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var wanted = 194;
            var newName = "async-param-after-194";
            var first = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, newName)
                .Where(x => x.Id == wanted)
                .Returning(x => x.Name);

            var firstReturned = await harness.Executor.ExecuteUpdateReturningAsync(first, transaction, TestContext.Current.CancellationToken);
            firstReturned.Should().Equal("async-param-after-194");
            transaction.IsCompleted.Should().BeFalse();

            wanted = 195;
            newName = "async-param-after-195";
            var second = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, newName)
                .Where(x => x.Id == wanted)
                .Returning(x => x.Name);

            var secondReturned = await harness.Executor.ExecuteUpdateReturningAsync(second, transaction, TestContext.Current.CancellationToken);
            secondReturned.Should().Equal("async-param-after-195");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 194 || x.Id == 195), transaction, TestContext.Current.CancellationToken);

            seen.Should().BeEquivalentTo([
                new PgInlineItem { Id = 194, Name = "async-param-after-194", Price = 19.4m, Active = true },
                new PgInlineItem { Id = 195, Name = "async-param-after-195", Price = 19.5m, Active = false },
            ]);

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 194 || x.Id == 195))
            .Should().BeEquivalentTo([
                new PgInlineItem { Id = 194, Name = "async-param-before-194", Price = 19.4m, Active = true },
                new PgInlineItem { Id = 195, Name = "async-param-before-195", Price = 19.5m, Active = false },
            ]);
    }

    [Fact]
    public async Task TxAsyncUpdate_NonParticipatingSyncUpdate_ShouldRefuseWhileActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 196, Name = "async-update-owner-196", Price = 19.6m, Active = true })
                .Returning(x => x.Name);

            var inserted = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);
            inserted.Should().Equal("async-update-owner-196");

            var outside = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, "never-outside-196")
                .Where(x => x.Id == 196)
                .Returning(x => x.Name);

            var act = () => harness.Executor.ExecuteUpdateReturning(outside);
            act.Should().Throw<NotSupportedException>()
                .WithMessage("*does not run while a native transaction is active*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 196))
            .Should().ContainSingle().Which.Name.Should().Be("async-update-owner-196");
    }

    [Fact]
    public async Task TxAsyncUpdate_DisposeWithoutEnding_ShouldRollBackTheUpdate()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (197, 'async-before-197', 19.7, true)");

        var transaction = await harness.Executor.BeginNativeTransactionAsync();
        var update = ctx.CreateUpdateBuilder<PgInlineItem>()
            .Set(x => x.Name, "async-after-197")
            .Where(x => x.Id == 197)
            .Returning(x => x.Name);

        var returned = await harness.Executor.ExecuteUpdateReturningAsync(update, transaction, TestContext.Current.CancellationToken);
        returned.Should().Equal("async-after-197");

        transaction.Dispose();

        transaction.IsCompleted.Should().BeTrue();
        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 197))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-197");
    }

    [Fact]
    public async Task TxAsyncUpdate_ColumnReferenceAssignment_ShouldUpdateFromTheReferencedColumnInsideTheTransaction()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (193, 'async-before-193', 19.3, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var update = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Price, x => x.Price)
                .Where(x => x.Id == 193)
                .Returning(x => x.Price);

            var prices = await harness.Executor.ExecuteUpdateReturningAsync(update, transaction, TestContext.Current.CancellationToken);
            prices.Should().Equal(19.3m);
            transaction.IsCompleted.Should().BeFalse();

            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 193))
            .Should().ContainSingle().Which.Price.Should().Be(19.3m);
    }

    [Fact]
    public async Task TxAsyncUpdate_OutputInto_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (198, 'async-before-198', 19.8, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var update = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, "never-outputinto-198")
                .Where(x => x.Id == 198)
                .Returning(x => x.Name)
                .OutputIntoThenOutput("pginline_items");

            var act = async () => await harness.Executor.ExecuteUpdateReturningAsync(update, transaction, TestContext.Current.CancellationToken);
            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*OUTPUT*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 198), transaction, TestContext.Current.CancellationToken);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-before-198");

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 198))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-198");
    }

    [Fact]
    public async Task TxAsyncDelete_Rollback_ShouldRestoreTheDeletedRowAndLeaveNeighboursUntouched()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values " +
            "(201, 'async-delete-201', 20.1, true), (202, 'async-neighbour-202', 20.2, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var targetId = 201;
            var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == targetId)
                .Returning(x => x.Name);

            var returned = await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction, TestContext.Current.CancellationToken);
            returned.Should().Equal("async-delete-201");
            transaction.IsCompleted.Should().BeFalse();

            var noMatch = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == 999)
                .Returning(x => x.Name);

            var noMatchReturned = await harness.Executor.ExecuteDeleteReturningAsync(noMatch, transaction, TestContext.Current.CancellationToken);
            noMatchReturned.Should().BeEmpty();
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 201 || x.Id == 202), transaction, TestContext.Current.CancellationToken);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-neighbour-202");

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 201 || x.Id == 202))
            .Should().BeEquivalentTo([
                new PgInlineItem { Id = 201, Name = "async-delete-201", Price = 20.1m, Active = true },
                new PgInlineItem { Id = 202, Name = "async-neighbour-202", Price = 20.2m, Active = true },
            ]);
    }

    [Fact]
    public async Task TxAsyncDelete_Commit_ShouldPersistTheDeletionAndLeaveTheSessionUsable()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values " +
            "(203, 'async-delete-203', 20.3, false), (204, 'async-neighbour-204', 20.4, false)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == 203)
                .Returning(x => x.Name);

            var returned = await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction, TestContext.Current.CancellationToken);
            returned.Should().Equal("async-delete-203");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.CommitAsync(TestContext.Current.CancellationToken);
            transaction.IsCompleted.Should().BeTrue();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 203 || x.Id == 204))
            .Should().BeEquivalentTo([
                new PgInlineItem { Id = 204, Name = "async-neighbour-204", Price = 20.4m, Active = false },
            ]);

        var after = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 205, Name = "after-async-delete-commit", Price = 20.5m, Active = true })
            .Returning(x => x.Name);

        harness.Executor.ExecuteInsertReturning(after).Should().Equal("after-async-delete-commit");
    }

    [Fact]
    public async Task TxAsyncDelete_CompletedReuse_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (206, 'async-delete-206', 20.6, true)");

        var transaction = await harness.Executor.BeginNativeTransactionAsync();
        using (transaction)
        {
            var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == 206)
                .Returning(x => x.Name);

            var returned = await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction, TestContext.Current.CancellationToken);
            returned.Should().Equal("async-delete-206");
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        var reuse = ctx.CreateDeleteBuilder<PgInlineItem>()
            .Where(x => x.Id == 206)
            .Returning(x => x.Name);

        var act = async () => await harness.Executor.ExecuteDeleteReturningAsync(reuse, transaction, TestContext.Current.CancellationToken);
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already completed*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 206))
            .Should().BeEmpty();
    }

    [Fact]
    public async Task TxAsyncDelete_WithoutPredicate_ShouldRefuseByNameBeforeChangingDataAndKeepTheTransactionActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (207, 'async-before-207', 20.7, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Returning(x => x.Name);

            var act = async () => await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction, TestContext.Current.CancellationToken);
            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*explicit limiting predicate*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 207), transaction, TestContext.Current.CancellationToken);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-before-207");

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 207))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-207");
    }

    [Fact]
    public async Task TxAsyncDelete_All_ShouldDeleteEveryRowInsideTheTransactionAndRollBack()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute("delete from pginline_all_items");
        harness.Executor.Execute(
            "insert into pginline_all_items (id, name, price, active) values " +
            "(882, 'async-all-a-882', 1, true), (883, 'async-all-b-883', 2, false)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var delete = ctx.CreateDeleteBuilder<PgInlineAllItem>()
                .All()
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction, TestContext.Current.CancellationToken);
            names.Should().BeEquivalentTo(["async-all-a-882", "async-all-b-883"]);
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineAllItem>(ctx, ctx.From<PgInlineAllItem>(), transaction, TestContext.Current.CancellationToken);
            seen.Should().BeEmpty();

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineAllItem>(ctx, ctx.From<PgInlineAllItem>())
            .Should().HaveCount(2);
    }

    [Fact]
    public async Task TxAsyncDelete_Limit_ShouldRefuseByNameBeforeChangingDataAndKeepTheTransactionActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (209, 'async-before-209', 20.9, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == 209)
                .Limit(1)
                .Returning(x => x.Name);

            var act = async () => await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction, TestContext.Current.CancellationToken);
            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*Limit*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 209), transaction, TestContext.Current.CancellationToken);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-before-209");

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 209))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-209");
    }

    [Fact]
    public async Task TxAsyncDelete_OnSyncTransaction_ShouldRefuseByNameWithoutEndingTheTransaction()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 210, Name = "sync-owner-210", Price = 21m, Active = true })
                .Returning(x => x.Name);

            harness.Executor.ExecuteInsertReturning(insert, transaction).Should().Equal("sync-owner-210");

            var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == 210)
                .Returning(x => x.Name);

            var act = async () => await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction, TestContext.Current.CancellationToken);
            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*asynchronously*does not accept asynchronous*ExecuteDeleteReturning*");
            transaction.IsCompleted.Should().BeFalse();

            transaction.Commit();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 210))
            .Should().ContainSingle().Which.Name.Should().Be("sync-owner-210");
    }

    [Fact]
    public async Task TxAsyncDelete_SyncOverloadOnAsyncTransaction_ShouldRefuseByNameWithoutEndingTheTransaction()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (211, 'async-before-211', 21.1, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == 211)
                .Returning(x => x.Name);

            var act = () => harness.Executor.ExecuteDeleteReturning(delete, transaction);
            act.Should().Throw<InvalidOperationException>()
                .WithMessage("*synchronously*async DELETE is not supported*ExecuteDeleteReturningAsync*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 211))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-211");
    }

    [Fact]
    public async Task TxAsyncDelete_NullTransaction_ShouldRefuseByName()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
            .Where(x => x.Id == 42)
            .Returning(x => x.Name);

        var act = async () => await harness.Executor.ExecuteDeleteReturningAsync(delete, null!, TestContext.Current.CancellationToken);
        await act.Should().ThrowAsync<ArgumentNullException>().WithMessage("*transaction*");
    }

    [Fact]
    public async Task TxAsyncDelete_WithNonPostgresContext_ShouldRefuseByName()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        using var sqlite = new SqliteDataContext("Data Source=:memory:;Pooling=False", new DataContextBuilder());
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (212, 'async-before-212', 21.2, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var delete = sqlite.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == 212)
                .Returning(x => x.Name);

            var act = async () => await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction, TestContext.Current.CancellationToken);
            await act.Should().ThrowAsync<ArgumentException>().WithMessage("*PostgreSQL*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 212))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-212");
    }

    [Fact]
    public async Task TxAsyncDelete_ConverterReturning_ShouldReturnThroughTheConverterInsideTheTransaction()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (213, '[async-before-213]', 21.3, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var delete = ctx.CreateDeleteBuilder<PgInlineConverterItem>()
                .Where(x => x.Id == 213)
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction, TestContext.Current.CancellationToken);
            names.Should().Equal("async-before-213");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 213), transaction, TestContext.Current.CancellationToken);
            seen.Should().BeEmpty();

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 213))
            .Should().ContainSingle().Which.Name.Should().Be("[async-before-213]");
    }

    [Fact]
    public async Task TxAsyncDelete_OutputInto_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (214, 'async-before-214', 21.4, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == 214)
                .Returning(x => x.Name)
                .OutputIntoThenOutput("pginline_items");

            var act = async () => await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction, TestContext.Current.CancellationToken);
            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*OUTPUT*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 214), transaction, TestContext.Current.CancellationToken);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-before-214");

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 214))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-214");
    }

    [Fact]
    public async Task TxAsyncDelete_CurrentParameter_DeterminesTheRowInsideTheTransaction()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values " +
            "(215, 'async-param-215', 21.5, true), (216, 'async-param-216', 21.6, false)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var wanted = 215;
            var first = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == wanted)
                .Returning(x => x.Name);

            var firstReturned = await harness.Executor.ExecuteDeleteReturningAsync(first, transaction, TestContext.Current.CancellationToken);
            firstReturned.Should().Equal("async-param-215");
            transaction.IsCompleted.Should().BeFalse();

            wanted = 216;
            var second = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == wanted)
                .Returning(x => x.Name);

            var secondReturned = await harness.Executor.ExecuteDeleteReturningAsync(second, transaction, TestContext.Current.CancellationToken);
            secondReturned.Should().Equal("async-param-216");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 215 || x.Id == 216), transaction, TestContext.Current.CancellationToken);
            seen.Should().BeEmpty();

            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 215 || x.Id == 216))
            .Should().BeEquivalentTo([
                new PgInlineItem { Id = 215, Name = "async-param-215", Price = 21.5m, Active = true },
                new PgInlineItem { Id = 216, Name = "async-param-216", Price = 21.6m, Active = false },
            ]);
    }

    [Fact]
    public async Task TxAsyncDelete_NonParticipatingSyncDelete_ShouldRefuseWhileActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 217, Name = "async-delete-owner-217", Price = 21.7m, Active = true })
                .Returning(x => x.Name);

            var inserted = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction, TestContext.Current.CancellationToken);
            inserted.Should().Equal("async-delete-owner-217");

            var outside = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == 217)
                .Returning(x => x.Name);

            var act = () => harness.Executor.ExecuteDeleteReturning(outside);
            act.Should().Throw<NotSupportedException>()
                .WithMessage("*does not run while a native transaction is active*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 217))
            .Should().ContainSingle().Which.Name.Should().Be("async-delete-owner-217");
    }

    [Fact]
    public async Task TxAsyncDelete_DisposeWithoutEnding_ShouldRollBackTheDeletion()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (218, 'async-before-218', 21.8, true)");

        var transaction = await harness.Executor.BeginNativeTransactionAsync();
        var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
            .Where(x => x.Id == 218)
            .Returning(x => x.Name);

        var returned = await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction, TestContext.Current.CancellationToken);
        returned.Should().Equal("async-before-218");

        transaction.Dispose();

        transaction.IsCompleted.Should().BeTrue();
        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 218))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-218");
    }

    [Fact]
    public async Task TemporarySources_ToListAndToListAsync_ShouldMaterialiseReadAndCleanUp()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var tempTable = ctx.From<PgInlineItem>()
            .Where(x => x.Id == 42)
            .Select(x => new { x.Id, x.Name })
            .AsTempTable();
        var tableQuery = ctx.From(tempTable)
            .Where(t => t.GetInt32("id") == 42)
            .Select(t => new { Id = t.GetInt32("id"), Name = t.GetString("name") });

        var rows = harness.Executor.ToList(ctx, tableQuery);
        rows.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Id = 42, Name = "alpha" });

        var asyncRows = await harness.Executor.ToListAsync(
            ctx, tableQuery, TestContext.Current.CancellationToken);
        asyncRows.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Id = 42, Name = "alpha" });

        // A repeated read must drop and recreate the lazy temporary table without a stale duplicate.
        harness.Executor.ToList(ctx, tableQuery)
            .Should().ContainSingle().Which.Should().BeEquivalentTo(new { Id = 42, Name = "alpha" });

        var tempView = ctx.From<PgInlineItem>()
            .Where(x => x.Id == 43)
            .Select(x => new { id = x.Id, name = x.Name })
            .AsTempView();
        var viewQuery = ctx.From(tempView)
            .Select(t => new { Id = t.GetInt32("id"), Name = t.GetString("name") });
        harness.Executor.ToList(ctx, viewQuery)
            .Should().ContainSingle().Which.Should().BeEquivalentTo(new { Id = 43, Name = "beta" });
        harness.Executor.Scalar<long>(
            $"select count(*) from pg_class where relname = '{tempView.Name}'").Should().Be(0);
    }

    [Fact]
    public async Task FluentBatch_ShouldRunMutationsInOrderMaterialiseQueryAndPreserveFailureModes()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "delete from pginline_r3_items where id in (2001, 2002, 2003, 2004)");

        var rows = harness.Executor.Batch()
            .Insert(ctx.CreateInsertBuilder<PgInlineR3Item>()
                .Values(new PgInlineR3Item { Id = 2001, Name = "batch-before", Price = 1m, Active = true }))
            .Update(ctx.CreateUpdateBuilder<PgInlineR3Item>()
                .Set(x => x.Name, "batch-after")
                .Where(x => x.Id == 2001))
            .Query(ctx, ctx.From<PgInlineR3Item>().Where(x => x.Id == 2001).Select(x => x.Name))
            .ToList();
        rows.Should().Equal("batch-after");
        harness.Executor.Scalar<long>(
            "select count(*) from pginline_r3_items where id = 2001 and name = 'batch-after'").Should().Be(1);

        var asyncRows = await harness.Executor.Batch()
            .Insert(ctx.CreateInsertBuilder<PgInlineR3Item>()
                .Values(new PgInlineR3Item { Id = 2002, Name = "batch-async", Price = 2m, Active = false }))
            .Query(ctx, ctx.From<PgInlineR3Item>().Where(x => x.Id == 2002).Select(x => x.Name))
            .ToListAsync(TestContext.Current.CancellationToken);
        asyncRows.Should().Equal("batch-async");

        var atomicFailure = () => harness.Executor.Batch()
            .Insert(ctx.CreateInsertBuilder<PgInlineR3Item>()
                .Values(new PgInlineR3Item { Id = 2003, Name = "atomic-present", Price = 3m, Active = true }))
            .Insert(ctx.CreateInsertBuilder<PgInlineR3Item>()
                .Values(new PgInlineR3Item { Id = 2001, Name = "duplicate", Price = 3m, Active = true }))
            .Query(ctx, ctx.From<PgInlineR3Item>().Where(x => x.Id == 2003).Select(x => x.Name))
            .ToList();
        atomicFailure.Should().Throw<PgInlineBatchException>()
            .Which.FailedIndex.Should().Be(1);
        harness.Executor.Scalar<long>(
            "select count(*) from pginline_r3_items where id = 2003").Should().Be(0);

        var sequentialFailure = () => harness.Executor.Batch(PgInlineBatchMode.Sequential)
            .Insert(ctx.CreateInsertBuilder<PgInlineR3Item>()
                .Values(new PgInlineR3Item { Id = 2004, Name = "sequential-present", Price = 4m, Active = true }))
            .Insert(ctx.CreateInsertBuilder<PgInlineR3Item>()
                .Values(new PgInlineR3Item { Id = 2001, Name = "duplicate-seq", Price = 4m, Active = true }))
            .Execute();
        sequentialFailure.Should().Throw<PgInlineBatchException>()
            .Which.FailedIndex.Should().Be(1);
        harness.Executor.Scalar<long>(
            "select count(*) from pginline_r3_items where id = 2004").Should().Be(1);
    }

    [Fact]
    public void OnConflictDoNothingReturning_ShouldSkipExistingRowAndRefuseDoSelectBeforeWrite()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute("delete from pginline_r3_items where id in (2010, 2011)");
        harness.Executor.Execute(
            "insert into pginline_r3_items (id, name, price, active) values (2010, 'existing', 1.0, true)");

        var skipped = harness.Executor.ExecuteInsertReturning(
            ctx.CreateInsertBuilder<PgInlineR3Item>()
                .Values(new PgInlineR3Item { Id = 2010, Name = "conflict", Price = 9m, Active = false })
                .OnConflictDoNothing()
                .Returning(x => x.Name));
        skipped.Should().BeEmpty();
        harness.Executor.ToList<PgInlineR3Item>(ctx, ctx.From<PgInlineR3Item>().Where(x => x.Id == 2010))
            .Should().ContainSingle().Which.Name.Should().Be("existing");

        var inserted = harness.Executor.ExecuteInsertReturning(
            ctx.CreateInsertBuilder<PgInlineR3Item>()
                .Values(new PgInlineR3Item { Id = 2011, Name = "inserted", Price = 2m, Active = true })
                .OnConflictDoNothing()
                .Returning(x => new { x.Id, x.Name }));
        inserted.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Id = 2011, Name = "inserted" });

        var conflictSelect = () => harness.Executor.ExecuteInsertReturning(
            ctx.CreateInsertBuilder<PgInlineR3Item>()
                .Values(new PgInlineR3Item { Id = 2011, Name = "conflict-select", Price = 3m, Active = true })
                .Returning(x => x.Name)
                .OnConflictDoSelect(x => x.Id));
        conflictSelect.Should().Throw<NotSupportedException>().WithMessage("*PostgreSQL 19*");
        harness.Executor.ToList<PgInlineR3Item>(ctx, ctx.From<PgInlineR3Item>().Where(x => x.Id == 2011))
            .Should().ContainSingle().Which.Name.Should().Be("inserted");
    }

    [Fact]
    public void MergeReturning_ShouldUpsertExistingAndNewRowsAndRespectTransactionRollback()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute("delete from pginline_r3_items where id in (2020, 2021, 2022)");
        harness.Executor.Execute(
            "insert into pginline_r3_items (id, name, price, active) values (2020, 'merge-before', 10.0, true)");

        var updated = harness.Executor.ExecuteMergeReturning(
            ctx.CreateMergeBuilder<PgInlineR3Item>()
                .Using(new PgInlineR3Item { Id = 2020, Name = "merge-after", Price = 11m, Active = false })
                .OnKeys()
                .WhenMatchedUpdate()
                .WhenNotMatchedInsert()
                .Returning());
        updated.Should().ContainSingle();
        var updatedRow = updated[0];
        updatedRow.Id.Should().Be(2020);
        updatedRow.Name.Should().Be("merge-after");
        updatedRow.Price.Should().Be(11m);
        updatedRow.Active.Should().BeFalse();

        var inserted = harness.Executor.ExecuteMergeReturning(
            ctx.CreateMergeBuilder<PgInlineR3Item>()
                .Using(new PgInlineR3Item { Id = 2021, Name = "merge-new", Price = 12m, Active = true })
                .OnKeys()
                .WhenMatchedUpdate()
                .WhenNotMatchedInsert()
                .Returning(x => new { x.Id, x.Name }));
        inserted.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Id = 2021, Name = "merge-new" });

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            var rolled = harness.Executor.ExecuteMergeReturning(
                ctx.CreateMergeBuilder<PgInlineR3Item>()
                    .Using(new PgInlineR3Item { Id = 2022, Name = "merge-rolled", Price = 13m, Active = true })
                    .OnKeys()
                    .WhenMatchedUpdate()
                    .WhenNotMatchedInsert()
                    .Returning(x => x.Name),
                transaction);
            rolled.Should().Equal("merge-rolled");
            transaction.Rollback();
        }

        harness.Executor.ToList<PgInlineR3Item>(ctx, ctx.From<PgInlineR3Item>().Where(x => x.Id == 2022)).Should().BeEmpty();
    }

    [Fact]
    public void JoinReturningAndDataModifyingCteDml_ShouldUpdateDeleteAndExposeReturnedRows()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute("delete from pginline_r3_items where id in (2030, 2031, 2032, 2033)");
        harness.Executor.Execute("delete from pginline_r3_delta where id in (2030, 2031, 2032)");
        harness.Executor.Execute(
            "insert into pginline_r3_items (id, name, price, active) values " +
            "(2030, 'target-old', 30.0, true), (2031, 'target-delete', 31.0, true), (2032, 'target-delete-cte', 32.0, true)");
        harness.Executor.Execute(
            "insert into pginline_r3_delta (id, name, price) values " +
            "(2030, 'target-joined', 33.0), (2031, 'delta-delete', 0.0), (2032, 'delta-delete-cte', 0.0)");

        var updated = harness.Executor.ExecuteUpdateJoinReturning(
            ctx.From<PgInlineR3Item>()
                .Join(ctx.From<PgInlineR3Delta>(), (item, delta) => item.Id == delta.Id)
                .CreateUpdateJoinBuilder()
                .Set(p => p.Item1.Name, p => p.Item2.Name)
                .Set(p => p.Item1.Price, p => p.Item2.Price)
                .Where(p => p.Item1.Id == 2030)
                .Returning(p => new { p.Item1.Id, p.Item1.Name, p.Item1.Price }));
        updated.Should().ContainSingle().Which.Should()
            .BeEquivalentTo(new { Id = 2030, Name = "target-joined", Price = 33m });

        var deleted = harness.Executor.ExecuteDeleteJoinReturning(
            ctx.From<PgInlineR3Item>()
                .Join(ctx.From<PgInlineR3Delta>(), (item, delta) => item.Id == delta.Id)
                .Where(p => p.Item1.Id == 2031)
                .CreateDeleteJoinBuilder()
                .Returning(p => new { p.Item1.Id, p.Item1.Name }));
        deleted.Should().ContainSingle().Which.Should()
            .BeEquivalentTo(new { Id = 2031, Name = "target-delete" });
        harness.Executor.ToList<PgInlineR3Item>(ctx, ctx.From<PgInlineR3Item>().Where(x => x.Id == 2031)).Should().BeEmpty();

        var updateCte = ctx.CreateUpdateBuilder<PgInlineR3Item>()
            .Set(x => x.Name, "cte-updated")
            .Where(x => x.Id == 2030)
            .Returning(x => new { x.Id, x.Name });
        var updateRows = harness.Executor.ToList(
            ctx, ctx.With("u", updateCte).From("u").Select(r => new { r.Id, r.Name }));
        updateRows.Should().ContainSingle().Which.Should()
            .BeEquivalentTo(new { Id = 2030, Name = "cte-updated" });

        var deleteJoinCte = ctx.From<PgInlineR3Item>()
            .Join(ctx.From<PgInlineR3Delta>(), (item, delta) => item.Id == delta.Id)
            .Where(p => p.Item1.Id == 2032)
            .CreateDeleteJoinBuilder()
            .Returning(p => new { p.Item1.Id, p.Item1.Name });
        var deleteJoinCteRows = harness.Executor.ToList(
            ctx, ctx.With("dj", deleteJoinCte).From("dj").Select(r => new { r.Id, r.Name }));
        deleteJoinCteRows.Should().ContainSingle().Which.Should()
            .BeEquivalentTo(new { Id = 2032, Name = "target-delete-cte" });
        harness.Executor.ToList<PgInlineR3Item>(ctx, ctx.From<PgInlineR3Item>().Where(x => x.Id == 2032))
            .Should().BeEmpty();

        var insertCte = ctx.CreateInsertBuilder<PgInlineR3Item>()
            .Values(new PgInlineR3Item { Id = 2033, Name = "insert-cte", Price = 34m, Active = true })
            .Returning(x => new { x.Id, x.Name });
        var insertCteRows = harness.Executor.ToList(
            ctx, ctx.With("i", insertCte).From("i").Select(r => new { r.Id, r.Name }));
        insertCteRows.Should().ContainSingle().Which.Should()
            .BeEquivalentTo(new { Id = 2033, Name = "insert-cte" });

        var deleteCte = ctx.CreateDeleteBuilder<PgInlineR3Item>()
            .Where(x => x.Id == 2030)
            .Returning(x => new { x.Id, x.Name });
        var deleteRows = harness.Executor.ToList(
            ctx, ctx.With("d", deleteCte).From("d").Select(r => new { r.Id, r.Name }));
        deleteRows.Should().ContainSingle().Which.Should()
            .BeEquivalentTo(new { Id = 2030, Name = "cte-updated" });
    }

    [Fact]
    public async Task TransactionalCopyAndStreamingLob_ShouldPreserveContentAndTransactionSemantics()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute("delete from pginline_r3_copy");
        harness.Executor.Execute("delete from pginline_r3_lob where id in (2200, 2201)");
        var csv = Encoding.UTF8.GetBytes("2100,copy-one\n2101,copy-two\n");
        const string copyIn = "COPY pginline_r3_copy (id, name) FROM STDIN (FORMAT csv)";
        const string copyOut = "COPY pginline_r3_copy (id, name) TO STDOUT (FORMAT csv)";

        using (var transaction = harness.Executor.BeginNativeTransaction())
        {
            using (var source = new MemoryStream(csv))
            {
                var copied = harness.Executor.CopyFrom(copyIn, source, transaction);
                copied.Rows.Should().Be(2);
            }

            using (var destination = new MemoryStream())
            {
                var exported = harness.Executor.CopyTo(copyOut, destination, transaction);
                exported.Rows.Should().Be(2);
                Encoding.UTF8.GetString(destination.ToArray()).Should().Contain("2100,copy-one");
            }

            transaction.Rollback();
        }

        harness.Executor.Scalar<long>("select count(*) from pginline_r3_copy").Should().Be(0);

        await using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            await using (var source = new MemoryStream(csv))
            {
                var copied = await harness.Executor.CopyFromAsync(
                    copyIn, source, transaction, TestContext.Current.CancellationToken);
                copied.Rows.Should().Be(2);
            }

            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        harness.Executor.Scalar<long>("select count(*) from pginline_r3_copy").Should().Be(2);

        harness.Executor.Execute(
            "insert into pginline_r3_lob (id, payload, note) values " +
            "(2200, '\\x00010203'::bytea, 'lob-note-one'), (2201, '\\x0A0B'::bytea, 'lob-note-two')");

        var binaryQuery = ctx.From("pginline_r3_lob")
            .Where(t => t.GetInt32("id") == 2200)
            .Select(t => new { id = t.GetInt32("id"), payload = t.GetStream("payload") });
        using (var reader = harness.Executor.Stream(ctx, binaryQuery))
        {
            reader.Read().Should().BeTrue();
            var row = reader.Current;
            row.id.Should().Be(2200);
            using var buffer = new MemoryStream();
            row.payload.CopyTo(buffer);
            buffer.ToArray().Should().Equal(new byte[] { 0, 1, 2, 3 });
            reader.Read().Should().BeFalse();
        }

        var textQuery = ctx.From("pginline_r3_lob")
            .Where(t => t.GetInt32("id") == 2201)
            .Select(t => new { id = t.GetInt32("id"), note = t.GetTextReader("note") });
        await using (var reader = await harness.Executor.StreamAsync(
            ctx, textQuery, TestContext.Current.CancellationToken))
        {
            (await reader.ReadAsync(TestContext.Current.CancellationToken)).Should().BeTrue();
            var row = reader.Current;
            row.id.Should().Be(2201);
            row.note.ReadToEnd().Should().Be("lob-note-two");
            (await reader.ReadAsync(TestContext.Current.CancellationToken)).Should().BeFalse();
        }

        var multiQuery = ctx.From("pginline_r3_lob")
            .OrderBy(t => t.GetInt32("id"))
            .Select(t => new { id = t.GetInt32("id"), payload = t.GetStream("payload") });
        using (var early = harness.Executor.Stream(ctx, multiQuery))
        {
            early.Read().Should().BeTrue();
            early.Current.id.Should().Be(2200);
        }

        harness.Executor.ToList(
                ctx,
                ctx.From("pginline_r3_lob").OrderBy(t => t.GetInt32("id")).Select(t => t.GetInt32("id")))
            .Should().Equal(2200, 2201);

        var buffered = () => harness.Executor.ToList(ctx, binaryQuery);
        buffered.Should().Throw<NotSupportedException>().WithMessage("*streaming LOB*");
    }

    /// <summary>
    /// The one engine lifetime this test process is allowed (pginline#80): created once, seeded
    /// once, never disposed in-process. Sharing the seeded table between cases is sound: read
    /// cases are filtered by the seeded keys and insert cases use fresh keys (44+); the temp
    /// data directory is reclaimed with the OS temp tree.
    /// </summary>
    internal sealed class PgInlineHarness
    {
        private static readonly Lazy<PgInlineHarness> SharedLazy = new(
            () => new PgInlineHarness(),
            LazyThreadSafetyMode.ExecutionAndPublication);

        private PgInlineHarness()
        {
            DataDirectory = Path.Combine(Path.GetTempPath(), "nextorm-pginline-tests", Guid.NewGuid().ToString("N"));
            Executor = new PgInlinePostgresExecutor(DataDirectory);
            Executor.Execute(
                "create table pginline_items (id integer primary key, name text not null, price numeric not null, active boolean not null)");
            Executor.Execute(
                "insert into pginline_items (id, name, price, active) values " +
                "(42, 'alpha', 12.5, true), (43, 'beta', 7.25, false)");
            Executor.Execute(
                "create table pginline_source_items (id integer primary key, name text not null, price numeric not null, active boolean not null)");
            Executor.Execute(
                "insert into pginline_source_items (id, name, price, active) values " +
                "(940, 'source-940', 9.4, true), (941, 'source-941', 9.5, false)");
            Executor.Execute(
                "create table pginline_all_items (id integer primary key, name text not null, price numeric not null, active boolean not null)");
            Executor.Execute(
                "create table pginline_r3_items (id integer primary key, name text not null, price numeric not null, active boolean not null)");
            Executor.Execute(
                "create table pginline_r3_delta (id integer primary key, name text not null, price numeric not null)");
            Executor.Execute(
                "create table pginline_r3_copy (id integer primary key, name text not null)");
            Executor.Execute(
                "create table pginline_r3_lob (id integer primary key, payload bytea, note text)");
        }

        public static PgInlineHarness Shared => SharedLazy.Value;

        public string DataDirectory { get; }

        public PgInlinePostgresExecutor Executor { get; }
    }

    private sealed class RecordingProgress : IProgress<long>
    {
        public List<long> Values { get; } = [];

        public void Report(long value) => Values.Add(value);
    }

    private sealed class ThrowingWriteStream(int failAfter) : Stream
    {
        private int _written;

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => _written;
        public override long Position { get => _written; set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (_written + count > failAfter)
                throw new IOException("simulated early destination failure");
            _written += count;
        }
    }

    private sealed class BracketStringConverter : ValueConverter<string, string>
    {
        public override string? ConvertToProvider(string? model) => model is null ? null : "[" + model + "]";

        public override string? ConvertFromProvider(string? provider) => provider?.Trim('[', ']');
    }

    [SqlTable("pginline_items")]
    private sealed class PgInlineConverterItem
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

    [SqlTable("pginline_items")]
    private sealed class PgInlineItem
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

    [SqlTable("pginline_vector_items")]
    private sealed class PgInlineVectorItem
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("embedding")]
        public PgVector? Embedding { get; set; }
    }

    [SqlTable("pginline_type_items")]
    private sealed class PgInlineTypeItem
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("small")]
        public short Small { get; set; }

        [Column("big")]
        public long Big { get; set; }

        [Column("ratio")]
        public double Ratio { get; set; }

        [Column("flag")]
        public bool Flag { get; set; }

        [Column("label")]
        public string? Label { get; set; }

        [Column("uid")]
        public Guid Uid { get; set; }

        [Column("day")]
        public DateOnly Day { get; set; }

        [Column("time")]
        public TimeOnly Time { get; set; }

        [Column("at")]
        public DateTimeOffset At { get; set; }

        [Column("payload")]
        public byte[]? Payload { get; set; }

        [Column("doc")]
        public JsonElement? Doc { get; set; }
    }

    [SqlTable("pginline_source_items")]
    private sealed class PgInlineSourceItem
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

    [SqlTable("pginline_all_items")]
    private sealed class PgInlineAllItem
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

    [SqlTable("pginline_items")]
    private sealed class PgInlineJoinItem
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

    [SqlTable("pginline_r3_items")]
    private sealed class PgInlineR3Item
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


    [SqlTable("pginline_r5_array_items")]
    private sealed class PgInlineR5ArrayItem
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("scores")]
        public int[]? Scores { get; set; }
    }

    [SqlTable("pginline_r3_delta")]
    private sealed class PgInlineR3Delta
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string Name { get; set; } = string.Empty;

        [Column("price")]
        public decimal Price { get; set; }
    }
}
