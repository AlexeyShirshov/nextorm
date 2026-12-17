using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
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
    public void ExecuteInsertReturning_MultiRow_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var insert = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values([
                new PgInlineItem { Id = 46, Name = "epsilon", Price = 1m, Active = true },
                new PgInlineItem { Id = 47, Name = "zeta", Price = 2m, Active = true },
            ])
            .Returning(x => x.Name);

        var act = () => harness.Executor.ExecuteInsertReturning(insert);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*single-row*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 46 || x.Id == 47))
            .Should().BeEmpty();
    }

    [Fact]
    public void ExecuteInsertReturning_InsertSelect_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var insert = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(ctx.From<PgInlineItem>(), s => new { s.Name, s.Price, s.Active })
            .Returning(x => x.Name);

        var act = () => harness.Executor.ExecuteInsertReturning(insert);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*does not execute*");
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
    public void ExecuteInsertReturning_ConverterReturning_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        var insert = ctx.CreateInsertBuilder<PgInlineConverterItem>()
            .Values(new PgInlineConverterItem { Id = 50, Name = "iota", Price = 6m, Active = true })
            .Returning(x => x.Name);

        var act = () => harness.Executor.ExecuteInsertReturning(insert);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*value converter*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 50))
            .Should().BeEmpty();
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
    public void ExecuteUpdateReturning_ColumnReferenceAssignment_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (64, 'before-64', 4, true)");

        var update = ctx.CreateUpdateBuilder<PgInlineItem>()
            .Set(x => x.Price, x => x.Price)
            .Where(x => x.Id == 64)
            .Returning(x => x.Price);

        var act = () => harness.Executor.ExecuteUpdateReturning(update);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*column-reference*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 64))
            .Should().ContainSingle().Which.Price.Should().Be(4m);
    }

    [Fact]
    public void ExecuteUpdateReturning_ExpressionAssignment_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (65, 'before-65', 5, true)");

        var update = ctx.CreateUpdateBuilder<PgInlineItem>()
            .Set(x => x.Price, x => x.Price + 1m)
            .Where(x => x.Id == 65)
            .Returning(x => x.Price);

        var act = () => harness.Executor.ExecuteUpdateReturning(update);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*value expression*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 65))
            .Should().ContainSingle().Which.Price.Should().Be(5m);
    }

    [Fact]
    public void ExecuteUpdateReturning_ConverterReturning_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (66, 'before-66', 6, true)");

        var update = ctx.CreateUpdateBuilder<PgInlineConverterItem>()
            .Set(x => x.Name, "should-not-write")
            .Where(x => x.Id == 66)
            .Returning(x => x.Name);

        var act = () => harness.Executor.ExecuteUpdateReturning(update);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*value converter*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 66))
            .Should().ContainSingle().Which.Name.Should().Be("before-66");
    }

    [Fact]
    public void ExecuteUpdateReturning_ConverterWrittenColumn_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (67, 'before-67', 7, true)");

        var update = ctx.CreateUpdateBuilder<PgInlineConverterItem>()
            .Set(x => x.Name, "should-not-write")
            .Where(x => x.Id == 67)
            .Returning(x => x.Id);

        var act = () => harness.Executor.ExecuteUpdateReturning(update);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*value converter*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 67))
            .Should().ContainSingle().Which.Name.Should().Be("before-67");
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
    public void ExecuteDeleteReturning_All_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (75, 'before-75', 1, true)");

        var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
            .All()
            .Returning(x => x.Name);

        var act = () => harness.Executor.ExecuteDeleteReturning(delete);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*All()*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 75))
            .Should().ContainSingle().Which.Name.Should().Be("before-75");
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
    public void ExecuteDeleteReturning_ConverterReturning_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (77, 'before-77', 6, true)");

        var delete = ctx.CreateDeleteBuilder<PgInlineConverterItem>()
            .Where(x => x.Id == 77)
            .Returning(x => x.Name);

        var act = () => harness.Executor.ExecuteDeleteReturning(delete);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*value converter*");

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 77))
            .Should().ContainSingle().Which.Name.Should().Be("before-77");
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
            var multiRow = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values([
                    new PgInlineItem { Id = 87, Name = "tx-multi-87", Price = 8.7m, Active = true },
                    new PgInlineItem { Id = 88, Name = "tx-multi-88", Price = 8.8m, Active = true },
                ])
                .Returning(x => x.Name);

            var act = () => harness.Executor.ExecuteInsertReturning(multiRow, transaction);

            act.Should().Throw<NotSupportedException>().WithMessage("*single-row*");
            transaction.IsCompleted.Should().BeFalse();

            transaction.Rollback();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 87 || x.Id == 88))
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
        (await executor.ExecuteInsertReturningAsync(before, transaction)).Should().Equal(id);

        Func<Task> missing = () => rollbackTo(transaction, name);
        Func<Task> invalid = () => create(transaction, "bad-name");
        Func<Task> invalidRollback = () => rollbackTo(transaction, "bad-name");
        await missing.Should().ThrowAsync<InvalidOperationException>().WithMessage("*no savepoint created*");
        await invalid.Should().ThrowAsync<ArgumentException>().WithParameterName("name");
        await invalidRollback.Should().ThrowAsync<ArgumentException>().WithParameterName("name");
        transaction.IsCompleted.Should().BeFalse();
        (await executor.ToListAsync<PgInlineItem>(ctx, query, transaction)).Should().ContainSingle().Which.Id.Should().Be(id);

        await create(transaction, name);
        var after = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = afterId, Name = "after-async-savepoint", Price = 2m, Active = true })
            .Returning(x => x.Id);
        (await executor.ExecuteInsertReturningAsync(after, transaction)).Should().Equal(afterId);

        Func<Task> duplicate = () => create(transaction, "sp_other");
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
        (await executor.ToListAsync<PgInlineItem>(ctx, query, transaction)).Select(x => x.Id).Should().BeEquivalentTo([id, afterId]);

        await rollbackTo(transaction, name);
        Func<Task> repeated = () => rollbackTo(transaction, name);
        Func<Task> releaseAfterRollback = () => transaction.ReleaseSavepointAsync(name);
        await repeated.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already rolled back*");
        await releaseAfterRollback.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already rolled back*");
        await duplicate.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already has*");
        transaction.IsCompleted.Should().BeFalse();
        (await executor.ToListAsync<PgInlineItem>(ctx, query, transaction)).Should().ContainSingle().Which.Id.Should().Be(id);

        if (commit)
            await transaction.CommitAsync();
        else
            await transaction.RollbackAsync();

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
            Func<Task> wrongMode = () => synchronous.ReleaseSavepointAsync(name);
            await wrongMode.Should().ThrowAsync<InvalidOperationException>().WithMessage("*begun synchronously*");
            synchronous.ReleaseSavepoint(name);
            synchronous.Rollback();
        }

        using var transaction = await executor.BeginNativeTransactionAsync();
        Func<Task> release = () => transaction.ReleaseSavepointAsync(name);
        Func<Task> invalid = () => transaction.ReleaseSavepointAsync("bad-name");
        await invalid.Should().ThrowAsync<ArgumentException>().WithParameterName("name");
        await release.Should().ThrowAsync<InvalidOperationException>().WithMessage("*no savepoint created*");

        var before = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = id, Name = "before-async-release", Price = 1m, Active = true })
            .Returning(x => x.Id);
        (await executor.ExecuteInsertReturningAsync(before, transaction)).Should().Equal(id);

        await transaction.CreateSavepointAsync(name);
        var after = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = afterId, Name = "after-async-release", Price = 2m, Active = true })
            .Returning(x => x.Id);
        (await executor.ExecuteInsertReturningAsync(after, transaction)).Should().Equal(afterId);

        Func<Task> mismatch = () => transaction.ReleaseSavepointAsync("SP_RELEASE_ASYNC");
        await mismatch.Should().ThrowAsync<InvalidOperationException>().WithMessage("*unknown savepoint name*");
        await release();

        Func<Task> rollbackToReleased = () => transaction.RollbackToSavepointAsync(name);
        await release.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already released*");
        await rollbackToReleased.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already released*");
        transaction.IsCompleted.Should().BeFalse();
        (await executor.ToListAsync<PgInlineItem>(ctx, query, transaction)).Select(x => x.Id).Should().BeEquivalentTo([id, afterId]);

        if (commit)
            await transaction.CommitAsync();
        else
            await transaction.RollbackAsync();

        await release.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already completed*");
        var persisted = executor.ToList<PgInlineItem>(ctx, query).Select(x => x.Id);
        persisted.Should().BeEquivalentTo(commit ? [id, afterId] : Array.Empty<int>());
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

            var secondCreate = () => transaction.CreateSavepoint("sp_other");
            secondCreate.Should().Throw<InvalidOperationException>()
                .WithMessage("*only one savepoint*");

            var unknownRollback = () => transaction.RollbackToSavepoint("sp_other");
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

            var repeatedRollback = () => transaction.RollbackToSavepoint("sp_guard");
            repeatedRollback.Should().Throw<InvalidOperationException>()
                .WithMessage("*already rolled back*repeated rollback-to*");

            var createAfterRollback = () => transaction.CreateSavepoint("sp_second");
            createAfterRollback.Should().Throw<InvalidOperationException>()
                .WithMessage("*only one savepoint*");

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
                .WithMessage("*already released*repeated release*");

            var rollbackToReleased = () => transaction.RollbackToSavepoint("sp_rel_guard");
            rollbackToReleased.Should().Throw<InvalidOperationException>()
                .WithMessage("*already released*cannot be rolled back to*");

            var createAfterRelease = () => transaction.CreateSavepoint("sp_second_rel");
            createAfterRelease.Should().Throw<InvalidOperationException>()
                .WithMessage("*only one savepoint*");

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
    public void TxSavepointRelease_AfterRollbackTo_ShouldRefuseReleaseByNameAndStayActive()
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

            var releaseAfterRollback = () => transaction.ReleaseSavepoint("sp_rel_after_rb");
            releaseAfterRollback.Should().Throw<InvalidOperationException>()
                .WithMessage("*already rolled back*releasing a savepoint after a rollback-to*");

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

        var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);

        names.Should().Equal("async-tx-committed");
        transaction.IsCompleted.Should().BeFalse();

        await transaction.CommitAsync();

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

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);

            names.Should().Equal("async-tx-rolledback");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync();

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

            var insertNames = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);
            insertNames.Should().Equal("async-tx-nested");

            var asyncAct = async () => await harness.Executor.BeginNativeTransactionAsync();
            await asyncAct.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already active*");

            var syncAct = () => harness.Executor.BeginNativeTransaction();
            syncAct.Should().Throw<InvalidOperationException>().WithMessage("*already active*");

            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync();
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

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);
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

            await transaction.CommitAsync();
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

            var insertAct = async () => await harness.Executor.ExecuteInsertReturningAsync(asyncInsert, transaction);
            await insertAct.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*asynchronously*does not accept asynchronous*ExecuteInsertReturning*");

            var commitAct = async () => await transaction.CommitAsync();
            await commitAct.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*asynchronously*use Commit instead*");

            var rollbackAct = async () => await transaction.RollbackAsync();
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
            var multiRow = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values([
                    new PgInlineItem { Id = 159, Name = "async-tx-multi-159", Price = 15.9m, Active = true },
                    new PgInlineItem { Id = 160, Name = "async-tx-multi-160", Price = 16m, Active = true },
                ])
                .Returning(x => x.Name);

            var act = async () => await harness.Executor.ExecuteInsertReturningAsync(multiRow, transaction);

            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*single-row*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 159 || x.Id == 160))
            .Should().BeEmpty();
    }

    [Fact]
    public async Task TxAsyncInsert_ConverterReturning_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineConverterItem>()
                .Values(new PgInlineConverterItem { Id = 161, Name = "async-converter", Price = 16.1m, Active = true })
                .Returning(x => x.Name);

            var act = async () => await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);

            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*value converter*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 161))
            .Should().BeEmpty();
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

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);
            names.Should().Equal("async-tx-committed-162");
            await transaction.CommitAsync();
        }

        var reuse = ctx.CreateInsertBuilder<PgInlineItem>()
            .Values(new PgInlineItem { Id = 163, Name = "async-tx-reused-163", Price = 16.3m, Active = true })
            .Returning(x => x.Name);

        var act = async () => await harness.Executor.ExecuteInsertReturningAsync(reuse, transaction);
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*already completed*");

        var commitAct = async () => await transaction.CommitAsync();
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

        var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);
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

            var act = async () => await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);

            await act.Should().ThrowAsync<ArgumentException>().WithMessage("*PostgreSQL*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync();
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

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);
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

            await transaction.CommitAsync();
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

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);
            names.Should().Equal("async-select-168");

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 168), transaction);

            seen.Should().ContainSingle().Which.Should().BeEquivalentTo(new PgInlineItem
            {
                Id = 168,
                Name = "async-select-168",
                Price = 16.8m,
                Active = true,
            });
            transaction.IsCompleted.Should().BeFalse();

            var scalar = await harness.Executor.ToListAsync(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 168).Select(x => x.Name), transaction);

            scalar.Should().Equal("async-select-168");
            transaction.IsCompleted.Should().BeFalse();

            var unseen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 999), transaction);

            unseen.Should().BeEmpty();
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync();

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

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);
            names.Should().Equal("async-select-169");

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 169), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-select-169");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.CommitAsync();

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

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);
            names.Should().Equal("async-select-171");

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 171), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-select-171");

            await transaction.CommitAsync();
        }

        var act = async () => await harness.Executor.ToListAsync<PgInlineItem>(
            ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 171), transaction);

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

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);
            names.Should().Equal("async-join-172");

            var joined = ctx.From<PgInlineItem>()
                .Join<PgInlineJoinItem>((a, b) => a.Id == b.Id)
                .Where(p => p.Item1.Id == 172)
                .Select(p => p.Item1.Id);

            var act = async () => await harness.Executor.ToListAsync<int>(ctx, joined, transaction);

            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*JOIN/multi-source*before dispatch*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 172), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-join-172");

            await transaction.CommitAsync();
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

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);
            names.Should().Equal("async-cte-173");

            var cte = ctx.From<PgInlineItem>().Where(x => x.Id == 173).Select(x => new { x.Id }).AsCte("tx_async_cte173");

            var act = async () => await harness.Executor.ToListAsync<int>(ctx, ctx.From(cte).Select(r => r.Id), transaction);

            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*WITH/CTE*before dispatch*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 173), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-cte-173");

            await transaction.RollbackAsync();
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
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 174), transaction);

            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*asynchronously*does not accept asynchronous*ToList*");
            transaction.IsCompleted.Should().BeFalse();

            transaction.Commit();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 174))
            .Should().ContainSingle().Which.Name.Should().Be("async-select-sync-174");
    }

    [Fact]
    public async Task TxAsyncSelect_ConverterProjection_ShouldRefuseByNameBeforeDispatchAndKeepTheTransactionActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var insert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 175, Name = "async-converter-select-175", Price = 17.5m, Active = true })
                .Returning(x => x.Name);

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);
            names.Should().Equal("async-converter-select-175");

            var act = async () => await harness.Executor.ToListAsync<PgInlineConverterItem>(
                ctx, ctx.From<PgInlineConverterItem>().Where(x => x.Id == 175), transaction);

            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*value converter*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 175), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-converter-select-175");

            await transaction.RollbackAsync();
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

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);
            names.Should().Equal("async-select-nonpg-176");

            var act = async () => await harness.Executor.ToListAsync<PgInlineItem>(
                sqlite, sqlite.From<PgInlineItem>().Where(x => x.Id == 176), transaction);

            await act.Should().ThrowAsync<ArgumentException>().WithMessage("*PostgreSQL*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync();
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
            var firstNames = await harness.Executor.ExecuteInsertReturningAsync(firstInsert, transaction);
            firstNames.Should().Equal("async-param-177");

            var secondInsert = ctx.CreateInsertBuilder<PgInlineItem>()
                .Values(new PgInlineItem { Id = 178, Name = "async-param-178", Price = 17.8m, Active = false })
                .Returning(x => x.Name);
            var secondNames = await harness.Executor.ExecuteInsertReturningAsync(secondInsert, transaction);
            secondNames.Should().Equal("async-param-178");

            var wanted = 177;
            var firstSeen = await harness.Executor.ToListAsync(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == wanted).Select(x => x.Name), transaction);

            firstSeen.Should().Equal("async-param-177");
            transaction.IsCompleted.Should().BeFalse();

            wanted = 178;
            var secondSeen = await harness.Executor.ToListAsync(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == wanted).Select(x => x.Name), transaction);

            secondSeen.Should().Equal("async-param-178");
            transaction.IsCompleted.Should().BeFalse();

            var other = await harness.Executor.ToListAsync(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 999).Select(x => x.Name), transaction);

            other.Should().BeEmpty();
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync();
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
            ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 42), null!);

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

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);
            names.Should().Equal("async-union-179");

            var union = ctx.From<PgInlineItem>().Where(x => x.Id == 179).Select(x => x.Id)
                .Union(ctx.From<PgInlineItem>().Where(x => x.Id == 179).Select(x => x.Id));

            var act = async () => await harness.Executor.ToListAsync<int>(ctx, union, transaction);

            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*UNION/set-operation*before dispatch*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 179), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-union-179");

            await transaction.RollbackAsync();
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

            var names = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);
            names.Should().Equal("async-derived-180");

            var inner = ctx.From<PgInlineItem>().Where(x => x.Id == 180).Select(x => new { x.Id });
            var derived = ctx.From(inner).Select(r => r.Id);

            var act = async () => await harness.Executor.ToListAsync<int>(ctx, derived, transaction);

            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*before dispatch*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 180), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-derived-180");

            await transaction.RollbackAsync();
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

            var returned = await harness.Executor.ExecuteUpdateReturningAsync(update, transaction);
            returned.Should().Equal("async-after-181");
            transaction.IsCompleted.Should().BeFalse();

            var noMatch = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, "never-999")
                .Where(x => x.Id == 999)
                .Returning(x => x.Name);

            var noMatchReturned = await harness.Executor.ExecuteUpdateReturningAsync(noMatch, transaction);
            noMatchReturned.Should().BeEmpty();
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 181), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-after-181");

            await transaction.RollbackAsync();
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

            var returned = await harness.Executor.ExecuteUpdateReturningAsync(update, transaction);
            returned.Should().Equal("async-after-183");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.CommitAsync();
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

            var returned = await harness.Executor.ExecuteUpdateReturningAsync(update, transaction);
            returned.Should().Equal("async-after-186");
            await transaction.CommitAsync();
        }

        var reuse = ctx.CreateUpdateBuilder<PgInlineItem>()
            .Set(x => x.Name, "never-reused-186")
            .Where(x => x.Id == 186)
            .Returning(x => x.Name);

        var act = async () => await harness.Executor.ExecuteUpdateReturningAsync(reuse, transaction);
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

            var act = async () => await harness.Executor.ExecuteUpdateReturningAsync(update, transaction);
            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*explicit limiting predicate*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 187), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-before-187");

            await transaction.RollbackAsync();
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

            var act = async () => await harness.Executor.ExecuteUpdateReturningAsync(update, transaction);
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

        var act = async () => await harness.Executor.ExecuteUpdateReturningAsync(update, null!);
        await act.Should().ThrowAsync<ArgumentNullException>().WithMessage("*transaction*");
    }

    [Fact]
    public async Task TxAsyncUpdate_WithNonPostgresContext_ShouldRefuseByName()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        using var sqlite = new SqliteDataContext("Data Source=:memory:;Pooling=False", new DataContextBuilder());

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var update = sqlite.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, "never-sqlite")
                .Where(x => x.Id == 181)
                .Returning(x => x.Name);

            var act = async () => await harness.Executor.ExecuteUpdateReturningAsync(update, transaction);
            await act.Should().ThrowAsync<ArgumentException>().WithMessage("*PostgreSQL*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 181))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-181");
    }

    [Fact]
    public async Task TxAsyncUpdate_ConverterReturning_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (190, 'async-before-190', 19, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var update = ctx.CreateUpdateBuilder<PgInlineConverterItem>()
                .Set(x => x.Price, 19.9m)
                .Where(x => x.Id == 190)
                .Returning(x => x.Name);

            var act = async () => await harness.Executor.ExecuteUpdateReturningAsync(update, transaction);
            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*value converter*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 190))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-190");
    }

    [Fact]
    public async Task TxAsyncUpdate_ConverterWrittenColumn_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (191, 'async-before-191', 19.1, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var update = ctx.CreateUpdateBuilder<PgInlineConverterItem>()
                .Set(x => x.Name, "never-converter-191")
                .Where(x => x.Id == 191)
                .Returning(x => x.Price);

            var act = async () => await harness.Executor.ExecuteUpdateReturningAsync(update, transaction);
            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*value converter*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 191), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-before-191");

            await transaction.RollbackAsync();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 191))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-191");
    }

    [Fact]
    public async Task TxAsyncUpdate_ExpressionAssignment_ShouldRefuseByNameBeforeChangingData()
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

            var act = async () => await harness.Executor.ExecuteUpdateReturningAsync(update, transaction);
            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*value expressions*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 192), transaction);

            seen.Should().ContainSingle().Which.Price.Should().Be(19.2m);

            await transaction.RollbackAsync();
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

            var firstReturned = await harness.Executor.ExecuteUpdateReturningAsync(first, transaction);
            firstReturned.Should().Equal("async-param-after-194");
            transaction.IsCompleted.Should().BeFalse();

            wanted = 195;
            newName = "async-param-after-195";
            var second = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, newName)
                .Where(x => x.Id == wanted)
                .Returning(x => x.Name);

            var secondReturned = await harness.Executor.ExecuteUpdateReturningAsync(second, transaction);
            secondReturned.Should().Equal("async-param-after-195");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 194 || x.Id == 195), transaction);

            seen.Should().BeEquivalentTo([
                new PgInlineItem { Id = 194, Name = "async-param-after-194", Price = 19.4m, Active = true },
                new PgInlineItem { Id = 195, Name = "async-param-after-195", Price = 19.5m, Active = false },
            ]);

            await transaction.RollbackAsync();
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

            var inserted = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);
            inserted.Should().Equal("async-update-owner-196");

            var outside = ctx.CreateUpdateBuilder<PgInlineItem>()
                .Set(x => x.Name, "never-outside-196")
                .Where(x => x.Id == 196)
                .Returning(x => x.Name);

            var act = () => harness.Executor.ExecuteUpdateReturning(outside);
            act.Should().Throw<NotSupportedException>()
                .WithMessage("*does not run while a native transaction is active*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.CommitAsync();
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

        var returned = await harness.Executor.ExecuteUpdateReturningAsync(update, transaction);
        returned.Should().Equal("async-after-197");

        transaction.Dispose();

        transaction.IsCompleted.Should().BeTrue();
        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 197))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-197");
    }

    [Fact]
    public async Task TxAsyncUpdate_ColumnReferenceAssignment_ShouldRefuseByNameBeforeChangingData()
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

            var act = async () => await harness.Executor.ExecuteUpdateReturningAsync(update, transaction);
            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*column-reference*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync();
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

            var act = async () => await harness.Executor.ExecuteUpdateReturningAsync(update, transaction);
            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*OUTPUT*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 198), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-before-198");

            await transaction.RollbackAsync();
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

            var returned = await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction);
            returned.Should().Equal("async-delete-201");
            transaction.IsCompleted.Should().BeFalse();

            var noMatch = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == 999)
                .Returning(x => x.Name);

            var noMatchReturned = await harness.Executor.ExecuteDeleteReturningAsync(noMatch, transaction);
            noMatchReturned.Should().BeEmpty();
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 201 || x.Id == 202), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-neighbour-202");

            await transaction.RollbackAsync();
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

            var returned = await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction);
            returned.Should().Equal("async-delete-203");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.CommitAsync();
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

            var returned = await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction);
            returned.Should().Equal("async-delete-206");
            await transaction.CommitAsync();
        }

        var reuse = ctx.CreateDeleteBuilder<PgInlineItem>()
            .Where(x => x.Id == 206)
            .Returning(x => x.Name);

        var act = async () => await harness.Executor.ExecuteDeleteReturningAsync(reuse, transaction);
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

            var act = async () => await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction);
            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*explicit limiting predicate*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 207), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-before-207");

            await transaction.RollbackAsync();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 207))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-207");
    }

    [Fact]
    public async Task TxAsyncDelete_All_ShouldRefuseByNameBeforeChangingDataAndKeepTheTransactionActive()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (208, 'async-before-208', 20.8, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var delete = ctx.CreateDeleteBuilder<PgInlineItem>()
                .All()
                .Returning(x => x.Name);

            var act = async () => await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction);
            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*All()*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 208), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-before-208");

            await transaction.RollbackAsync();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 208))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-208");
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

            var act = async () => await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction);
            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*Limit*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 209), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-before-209");

            await transaction.RollbackAsync();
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

            var act = async () => await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction);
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

            await transaction.RollbackAsync();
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

        var act = async () => await harness.Executor.ExecuteDeleteReturningAsync(delete, null!);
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

            var act = async () => await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction);
            await act.Should().ThrowAsync<ArgumentException>().WithMessage("*PostgreSQL*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.RollbackAsync();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 212))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-212");
    }

    [Fact]
    public async Task TxAsyncDelete_ConverterReturning_ShouldRefuseByNameBeforeChangingData()
    {
        var harness = PgInlineHarness.Shared;
        var ctx = CreatePlannerContext();
        harness.Executor.Execute(
            "insert into pginline_items (id, name, price, active) values (213, 'async-before-213', 21.3, true)");

        using (var transaction = await harness.Executor.BeginNativeTransactionAsync())
        {
            var delete = ctx.CreateDeleteBuilder<PgInlineConverterItem>()
                .Where(x => x.Id == 213)
                .Returning(x => x.Name);

            var act = async () => await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction);
            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*value converter*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 213), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-before-213");

            await transaction.RollbackAsync();
        }

        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 213))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-213");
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

            var act = async () => await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction);
            await act.Should().ThrowAsync<NotSupportedException>().WithMessage("*OUTPUT*");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 214), transaction);

            seen.Should().ContainSingle().Which.Name.Should().Be("async-before-214");

            await transaction.RollbackAsync();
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

            var firstReturned = await harness.Executor.ExecuteDeleteReturningAsync(first, transaction);
            firstReturned.Should().Equal("async-param-215");
            transaction.IsCompleted.Should().BeFalse();

            wanted = 216;
            var second = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == wanted)
                .Returning(x => x.Name);

            var secondReturned = await harness.Executor.ExecuteDeleteReturningAsync(second, transaction);
            secondReturned.Should().Equal("async-param-216");
            transaction.IsCompleted.Should().BeFalse();

            var seen = await harness.Executor.ToListAsync<PgInlineItem>(
                ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 215 || x.Id == 216), transaction);
            seen.Should().BeEmpty();

            await transaction.RollbackAsync();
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

            var inserted = await harness.Executor.ExecuteInsertReturningAsync(insert, transaction);
            inserted.Should().Equal("async-delete-owner-217");

            var outside = ctx.CreateDeleteBuilder<PgInlineItem>()
                .Where(x => x.Id == 217)
                .Returning(x => x.Name);

            var act = () => harness.Executor.ExecuteDeleteReturning(outside);
            act.Should().Throw<NotSupportedException>()
                .WithMessage("*does not run while a native transaction is active*");
            transaction.IsCompleted.Should().BeFalse();

            await transaction.CommitAsync();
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

        var returned = await harness.Executor.ExecuteDeleteReturningAsync(delete, transaction);
        returned.Should().Equal("async-before-218");

        transaction.Dispose();

        transaction.IsCompleted.Should().BeTrue();
        harness.Executor.ToList<PgInlineItem>(ctx, ctx.From<PgInlineItem>().Where(x => x.Id == 218))
            .Should().ContainSingle().Which.Name.Should().Be("async-before-218");
    }

    /// <summary>
    /// The one engine lifetime this test process is allowed (pginline#80): created once, seeded
    /// once, never disposed in-process. Sharing the seeded table between cases is sound: read
    /// cases are filtered by the seeded keys and insert cases use fresh keys (44+); the temp
    /// data directory is reclaimed with the OS temp tree.
    /// </summary>
    private sealed class PgInlineHarness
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
        }

        public static PgInlineHarness Shared => SharedLazy.Value;

        public string DataDirectory { get; }

        public PgInlinePostgresExecutor Executor { get; }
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
}
