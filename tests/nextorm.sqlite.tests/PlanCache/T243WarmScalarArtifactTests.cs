using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

/// <summary>
/// Correctness safeguards for the scalar terminals (<c>Count</c>/<c>LongCount</c>/member
/// <c>Sum</c>) on SQLite — a real database, because the prepared plan executes against stored data
/// and must recompute the value on every call.
/// <para>
/// There is no scalar bypass: every terminal takes the standard preparation route (fresh command,
/// IR analysis in <c>Prep.Analysis</c>, plan-key lookup, stored-holder execution), binding captured
/// values from the analysis handles on a hit. Tests therefore observe reuse through the stored
/// holder (<see cref="BoundQueryInvocation{T}"/> unwrapping) and the slot-bind diagnostics, never
/// through a bypass counter. The value itself is always asserted, so a test that proves reuse also
/// proves the value is right.
/// </para>
/// </summary>
[Collection("Query plan cache")]
public sealed class T243WarmScalarArtifactTests
{
    private const string Schema = """
        create table d243_scalar_a (id integer primary key, amount integer null, other integer not null);
        create table d243_scalar_b (id integer primary key, amount integer null, other integer not null);
        create table d243_scalar_c (id integer primary key, amount integer null, other integer not null);
        create table d243_scalar_d (id integer primary key, amount integer null, other integer not null);
        create table d243_scalar_empty (id integer primary key, amount integer null);
        create table d243_scalar_nulls (id integer primary key, amount integer null);
        create table d243_filter_rows (id integer primary key, amount integer null);
        create table d243_tenant_rows (id integer primary key, tenant_id integer not null);
        create table d243_parent (id integer primary key, name text);
        create table d243_child (id integer primary key, parent_id integer, name text);
        insert into d243_scalar_a (id, amount, other) values (1, 10, 100), (2, 20, 200), (3, null, 300);
        insert into d243_scalar_b (id, amount, other) values (1, 1, 1), (2, 2, 2);
        insert into d243_scalar_c (id, amount, other) values (1, 1, 1), (2, 2, 2);
        insert into d243_scalar_d (id, amount, other) values (1, 1, 1), (2, 2, 2);
        insert into d243_scalar_nulls (id, amount) values (1, null), (2, null);
        insert into d243_filter_rows (id, amount) values (1, 10), (2, 20), (3, null);
        insert into d243_tenant_rows (id, tenant_id) values (1, 1), (2, 1), (3, 2), (4, 2);
        insert into d243_parent (id, name) values (1, 'p1'), (2, 'p2'), (3, 'p3');
        insert into d243_child (id, parent_id, name) values (10, 1, 'c1'), (11, 1, 'c2'), (12, 2, 'c3');
        """;

    private const string TenantKey = "d243_tenant";

    // ------------------------------------------------------------------ Count / LongCount

    [Fact]
    public void Count_ShouldReturnInt_Repeat_AndRecomputeAfterDataChange()
    {
        var (db, path) = CreateDb();
        try
        {
            // Parameterless sync terminals on a fresh fluent query: `int` and `long` results.
            db.From<ScalarRowA>().Count().Should().Be(3);
            db.From<ScalarRowA>().LongCount().Should().Be(3L);

            // Repeated calls on one context, and a fluent query rebuilt every time, stay correct.
            var rows = db.From<ScalarRowA>();
            rows.Count().Should().Be(3);
            rows.Count().Should().Be(3);
            db.From<ScalarRowA>().Count().Should().Be(3);
            db.From<ScalarRowA>().LongCount().Should().Be(3L);

            // Warm shape: five more calls stay correct, and freshly built count commands resolve
            // to the one stored holder through the standard preparation route.
            for (var i = 0; i < 5; i++)
                db.From<ScalarRowA>().Count().Should().Be(3);
            var plan = PlanOf(db, CountCommand(db.From<ScalarRowA>()));
            PlanOf(db, CountCommand(db.From<ScalarRowA>())).Should().BeSameAs(plan,
                "a warm scalar shape executes the stored prepared plan");
            plan.CommandText.Should().Contain("d243_scalar_a");
        }
        finally { db.Dispose(); File.Delete(path); }
    }

    [Fact]
    public void Count_ShouldRecomputeAfterDataChange()
    {
        var (db, path) = CreateDb();
        try
        {
            db.From<ScalarRowA>().Count().Should().Be(3);
            db.From<ScalarRowA>().Sum(x => x.Id).Should().Be(6L);

            Execute(db, "insert into d243_scalar_a (id, amount, other) values (4, 40, 400);");

            // No cached result: the stored plan executes against the data, so the new row is counted.
            db.From<ScalarRowA>().Count().Should().Be(4);
            db.From<ScalarRowA>().LongCount().Should().Be(4L);
            db.From<ScalarRowA>().Sum(x => x.Id).Should().Be(10L);

            db.From<ScalarRowA>().Count().Should().Be(4);
            var plan = PlanOf(db, CountCommand(db.From<ScalarRowA>()));
            PlanOf(db, CountCommand(db.From<ScalarRowA>())).Should().BeSameAs(plan,
                "the shape is warm again after the data change");
        }
        finally { db.Dispose(); File.Delete(path); }
    }

    // ------------------------------------------------------------------ Sum

    [Fact]
    public void Sum_InlineAndCachedLambda_ShouldAgreeAndShareOnePlan()
    {
        var (db, path) = CreateDb();
        try
        {
            Expression<Func<ScalarRowA, long>> cached = x => x.Id;

            // A structurally identical but distinct tree: same parameter-rooted member read, no shared
            // instance. The IR plan key holds the shape, never the expression instance.
            var parameter = Expression.Parameter(typeof(ScalarRowA), "row");
            var fresh = Expression.Lambda<Func<ScalarRowA, long>>(
                Expression.Property(parameter, nameof(ScalarRowA.Id)),
                parameter);
            fresh.Should().NotBeSameAs(cached);

            db.From<ScalarRowA>().Sum(fresh).Should().Be(6L);
            db.From<ScalarRowA>().Sum(cached).Should().Be(6L);
            db.From<ScalarRowA>().Sum(fresh).Should().Be(6L);

            var freshCommand = SumCommand(db, fresh);
            var freshPlan = PlanOf(db, freshCommand);
            var cachedCommand = SumCommand(db, cached);
            PlanOf(db, cachedCommand).Should().BeSameAs(freshPlan,
                "an equivalent cached lambda resolves to the holder the fresh tree warmed");
            freshCommand.Prep!.Analysis!.Shape!.Matches(cachedCommand.Prep!.Analysis!.Shape!).Should().BeTrue(
                "the two trees are one IR shape");
            freshCommand.Prep!.Analysis!.Captures.Should().BeEmpty("a parameter-rooted member read captures nothing");
        }
        finally { db.Dispose(); File.Delete(path); }
    }

    [Fact]
    public void Sum_ShouldSupportNullableAndNonNullableMembers()
    {
        var (db, path) = CreateDb();
        try
        {
            // Non-nullable member.
            db.From<ScalarRowA>().Sum(x => x.Id).Should().Be(6L);
            db.From<ScalarRowA>().Sum(x => x.Other).Should().Be(600L);

            // Nullable member over a mixed set: SQL ignores the NULL row.
            db.From<ScalarRowA>().Sum(x => x.Amount).Should().Be(30);
            db.From<ScalarRowA>().Sum(x => x.Amount).Should().Be(30);
            var amountPlan = PlanOf(db, SumCommand(db, (ScalarRowA x) => x.Amount));
            PlanOf(db, SumCommand(db, (ScalarRowA x) => x.Amount)).Should().BeSameAs(amountPlan,
                "the nullable member is a supported shape too");
            PlanOf(db, SumCommand(db, (ScalarRowA x) => x.Id)).Should().NotBeSameAs(amountPlan,
                "another summed member is another plan");

            // Nullable member over an all-NULL set: the SQL aggregate is NULL, so is the result.
            db.From<NullRow>().Sum(x => x.Amount).Should().BeNull();
            db.From<NullRow>().Sum(x => x.Amount).Should().BeNull();
            var nullPlan = PlanOf(db, SumCommand<NullRow, int?>(db, x => x.Amount));
            PlanOf(db, SumCommand<NullRow, int?>(db, x => x.Amount)).Should().BeSameAs(nullPlan);
        }
        finally { db.Dispose(); File.Delete(path); }
    }

    [Fact]
    public void Sum_OnEmptySet_ShouldReturnDefaults()
    {
        var (db, path) = CreateDb();
        try
        {
            db.From<EmptyRow>().Count().Should().Be(0);
            db.From<EmptyRow>().LongCount().Should().Be(0L);
            db.From<EmptyRow>().Sum(x => x.Id).Should().Be(0L);
            db.From<EmptyRow>().Sum(x => x.Amount).Should().BeNull();

            // Second round: the empty-set shape is warm and still returns the defaults.
            db.From<EmptyRow>().Count().Should().Be(0);
            db.From<EmptyRow>().LongCount().Should().Be(0L);
            db.From<EmptyRow>().Sum(x => x.Id).Should().Be(0L);
            db.From<EmptyRow>().Sum(x => x.Amount).Should().BeNull();
            var countPlan = PlanOf(db, CountCommand(db.From<EmptyRow>()));
            PlanOf(db, CountCommand(db.From<EmptyRow>())).Should().BeSameAs(countPlan);
            var sumPlan = PlanOf(db, SumCommand<EmptyRow, long>(db, x => x.Id));
            PlanOf(db, SumCommand<EmptyRow, long>(db, x => x.Id)).Should().BeSameAs(sumPlan);
            PlanOf(db, SumCommand<EmptyRow, int?>(db, x => x.Amount)).Should().NotBeSameAs(sumPlan);
        }
        finally { db.Dispose(); File.Delete(path); }
    }

    [Fact]
    public void Sum_WithCapturedClosure_ShouldBeFreshAndBindTheCurrentValue()
    {
        var (db, path) = CreateDb();
        try
        {
            var offset = 1L;
            db.From<ScalarRowA>().Sum(x => x.Id + offset).Should().Be(9L);

            // The closure changed between calls: the value must follow it (the hit binds the
            // current slot value instead of reusing the published one).
            offset = 10L;
            db.From<ScalarRowA>().Sum(x => x.Id + offset).Should().Be(36L);

            ResetCounters();
            db.From<ScalarRowA>().Sum(x => x.Id + offset).Should().Be(36L);
            QueryPlanner.PreparedSlotBinds.Should().Be(1,
                "a warm hit binds the current closure value from the analysis handles");
            QueryPlanner.PreparedSlotRejects.Should().Be(0);

            // Composite/conditional selector: correct result through the same standard route.
            db.From<ScalarRowA>().Sum(x => x.Id > 1 ? x.Id : 0L).Should().Be(5L);
            var conditional = SumCommand(db, (ScalarRowA x) => x.Id > 1 ? x.Id : 0L);
            var conditionalPlan = PlanOf(db, conditional);
            PlanOf(db, SumCommand(db, (ScalarRowA x) => x.Id > 1 ? x.Id : 0L)).Should().BeSameAs(conditionalPlan);
            conditional.Prep!.Analysis!.Captures.Should().BeEmpty("a conditional over literals captures nothing");
        }
        finally { db.Dispose(); File.Delete(path); }
    }

    // ------------------------------------------------------------------ filters

    [Fact]
    public void QueryFilter_ShouldApply_AndNeverBeBypassed()
    {
        var (db, path) = CreateDb();
        try
        {
            _ = db.From<FilterRow>(cfg => cfg.HasQueryFilter(x => x.Amount != null));

            db.From<FilterRow>().Count().Should().Be(2);
            db.From<FilterRow>().LongCount().Should().Be(2L);
            db.From<FilterRow>().Sum(x => x.Id).Should().Be(3L);

            // Warm calls keep observing the filter (the guard re-resolves it on every call).
            db.From<FilterRow>().Count().Should().Be(2);
            db.From<FilterRow>().Sum(x => x.Id).Should().Be(3L);

            // IgnoreFilters keeps its own meaning: the unfiltered statement, not the warm filtered one.
            db.From<FilterRow>().IgnoreFilters().Count().Should().Be(3);
            db.From<FilterRow>().IgnoreFilters().Sum(x => x.Id).Should().Be(6L);

            // The filter is rendered into the prepared statement and keyed into its plan: the
            // filtered holder's SQL names the filtered column, the unfiltered one's does not.
            var filteredCommand = db.From<FilterRow>(cfg => cfg.HasQueryFilter(x => x.Amount != null))
                .SelectParent(e => SqlFunctions.Sql.count());
            filteredCommand.SingleRow = true;
            var filteredPlan = PlanOf(db, filteredCommand);
            filteredPlan.CommandText.Should().Contain("amount",
                "the declared filter is part of the prepared statement");
            var unfilteredPlan = PlanOf(db, CountCommand(db.From<FilterRow>().IgnoreFilters()));
            unfilteredPlan.Should().NotBeSameAs(filteredPlan);
            unfilteredPlan.CommandText.Should().NotContain("amount");
        }
        finally { db.Dispose(); File.Delete(path); }
    }

    [Fact]
    public void ContextDependentFilter_ShouldNotLeakAcrossContexts()
    {
        var (dbA, pathA) = CreateDb();
        var (dbB, pathB) = CreateDb();
        try
        {
            // The filter reads the executing context, so both contexts share the plan but not the value.
            _ = dbA.From<TenantRow>(cfg => cfg.HasQueryFilter((e, c) => e.TenantId == (int)c.Properties[TenantKey]));
            dbA.Properties[TenantKey] = 1;
            dbB.Properties[TenantKey] = 2;

            dbA.From<TenantRow>().Count().Should().Be(2);
            dbB.From<TenantRow>().Count().Should().Be(2);
            dbA.From<TenantRow>().Sum(x => x.Id).Should().Be(3L);
            dbB.From<TenantRow>().Sum(x => x.Id).Should().Be(7L);

            // Repeated calls keep resolving the filter against the calling context.
            dbA.From<TenantRow>().Count().Should().Be(2);
            dbA.From<TenantRow>().Sum(x => x.Id).Should().Be(3L);
            dbB.From<TenantRow>().Sum(x => x.Id).Should().Be(7L);

            // Both contexts' prepared statements carry the tenant predicate; the values above are
            // what differ, resolved per executing context.
            var planA = PlanOf(dbA, CountCommand(dbA.From<TenantRow>(
                cfg => cfg.HasQueryFilter((e, c) => e.TenantId == (int)c.Properties[TenantKey]))));
            var planB = PlanOf(dbB, CountCommand(dbB.From<TenantRow>(
                cfg => cfg.HasQueryFilter((e, c) => e.TenantId == (int)c.Properties[TenantKey]))));
            planA.CommandText.Should().Contain("tenant_id");
            planB.CommandText.Should().Contain("tenant_id");
        }
        finally
        {
            dbA.Dispose();
            dbB.Dispose();
            File.Delete(pathA);
            File.Delete(pathB);
        }
    }

    // ------------------------------------------------------------------ cache controls

    [Fact]
    public void QueryCacheDisabled_ShouldFallBack_AndLeaveNoStickyState()
    {
        var (db, path) = CreateDb();
        try
        {
            db.QueryCacheEnabled = false;
            db.From<ScalarRowA>().Count().Should().Be(3);
            db.From<ScalarRowA>().Sum(x => x.Id).Should().Be(6L);
            db.From<ScalarRowA>().Count().Should().Be(3);

            db.QueryCacheEnabled = true;
            db.From<ScalarRowA>().Count().Should().Be(3);
            db.From<ScalarRowA>().Count().Should().Be(3);

            db.From<ScalarRowA>().Count().Should().Be(3);
            var plan = PlanOf(db, CountCommand(db.From<ScalarRowA>()));
            PlanOf(db, CountCommand(db.From<ScalarRowA>())).Should().BeSameAs(plan,
                "the cacheable call re-warmed the shape after the disabled window");
        }
        finally { db.Dispose(); File.Delete(path); }
    }

    [Fact]
    public void DisablingCacheAfterWarm_ShouldNotServeTheStoredPlan_AndRestoreReuse()
    {
        var (db, path) = CreateDb();
        try
        {
            // Warm the supported shape while the cache is enabled: the first call prepares and publishes
            // the plan, every later call executes the stored holder.
            db.From<ScalarRowA>().Count().Should().Be(3);
            db.From<ScalarRowA>().Count().Should().Be(3);

            var warmPlan = PlanOf(db, CountCommand(db.From<ScalarRowA>()));
            PlanOf(db, CountCommand(db.From<ScalarRowA>())).Should().BeSameAs(warmPlan,
                "the warmed shape resolves to the stored holder");

            // `QueryCacheEnabled` is a live switch: disabling it after the warm-up must stop the stored
            // plan from serving. Each call builds an execution-local holder instead of reusing the warm one.
            db.QueryCacheEnabled = false;
            var disabledFirst = PlanOf(db, CountCommand(db.From<ScalarRowA>()));
            var disabledSecond = PlanOf(db, CountCommand(db.From<ScalarRowA>()));
            disabledFirst.Should().NotBeSameAs(warmPlan, "a disabled context does not reuse the warm plan");
            disabledSecond.Should().NotBeSameAs(disabledFirst,
                "nothing is cached while the cache is disabled, so every call prepares its own holder");
            db.From<ScalarRowA>().Count().Should().Be(3, "the value is still recomputed correctly");

            // Re-enabling restores reuse: the plan warmed before the disabled window is still owned
            // by the store and serves again.
            db.QueryCacheEnabled = true;
            PlanOf(db, CountCommand(db.From<ScalarRowA>())).Should().BeSameAs(warmPlan,
                "the re-enabled context executes the warm plan again");

            // No sticky state: the toggle did not permanently disable the cache for later calls.
            db.From<ScalarRowA>().Count().Should().Be(3);
            db.From<ScalarRowA>().Sum(x => x.Id).Should().Be(6L);
            var sumPlan = PlanOf(db, SumCommand(db, (ScalarRowA x) => x.Id));
            PlanOf(db, SumCommand(db, (ScalarRowA x) => x.Id)).Should().BeSameAs(sumPlan,
                "the shapes warmed after the toggle keep standard reuse");
        }
        finally { db.Dispose(); File.Delete(path); }
    }

    [Fact]
    public void CacheDisabledCommand_ShouldNotPublishArtifact()
    {
        var (db, path) = CreateDb();
        try
        {
            // `QueryCommand.Cache = false` cannot be reached through the fluent terminal today: the
            // terminal builds its own command. The publish guard is therefore exercised at its own
            // standalone seam (no reflection, no private state).
            var command = db.From<ScalarRowA>().SelectParent(e => SqlFunctions.Sql.count());
            command.SingleRow = true;
            command.Cache = false;
            command.ExecuteScalar().Should().Be(3);

            var key = new ScalarArtifactKey(typeof(ScalarRowA), typeof(int), ScalarTerminal.Count, null);
            db.PublishScalarArtifact(key, command);

            db.TryExecuteScalarArtifact<int>(key, ReadOnlySpan<object?>.Empty, out _)
                .Should().BeFalse("a command that was never stored in the plan cache publishes no artifact");

            // The ordinary path still works and re-warms a cacheable command.
            db.From<ScalarRowA>().Count().Should().Be(3);
            db.From<ScalarRowA>().Count().Should().Be(3);
        }
        finally { db.Dispose(); File.Delete(path); }
    }

    [Fact]
    public void PurgeQueryCache_ShouldDropPlans_AndRebuild()
    {
        var (db, path) = CreateDb();
        try
        {
            db.From<ScalarRowA>().Count().Should().Be(3);
            db.From<ScalarRowA>().Count().Should().Be(3);
            var before = PlanOf(db, CountCommand(db.From<ScalarRowA>()));

            db.PurgeQueryCache();

            db.From<ScalarRowA>().Count().Should().Be(3, "the result is recomputed after the purge");
            var after = PlanOf(db, CountCommand(db.From<ScalarRowA>()));
            after.Should().NotBeSameAs(before, "the purged shape is rebuilt from scratch");
            PlanOf(db, CountCommand(db.From<ScalarRowA>())).Should().BeSameAs(after,
                "the rebuilt shape is warm again");
        }
        finally { db.Dispose(); File.Delete(path); }
    }

    // ------------------------------------------------------------------ capacity / ownership

    [Fact]
    public void SeventeenShapes_ShouldKeepEveryResultCorrectAndReusable()
    {
        var (db, path) = CreateDb();
        try
        {
            // 17 distinct supported shapes: 3 x (Count, LongCount, Sum(Id), Sum(Amount), Sum(Other))
            // plus (Count, LongCount) of a fourth entity. The standard plan store is not a bounded
            // FIFO any more, so no shape is evicted for another.
            var countPlan = PlanOf(db, CountCommand(db.From<ScalarRowA>()));
            CallAllShapes(db);

            // Every shape is still correct after the churn, and the first shape still resolves to
            // its stored holder instead of a neighbour's plan.
            CallAllShapes(db);
            PlanOf(db, CountCommand(db.From<ScalarRowA>())).Should().BeSameAs(countPlan);
        }
        finally { db.Dispose(); File.Delete(path); }
    }

    [Fact]
    public void TwoContexts_ShouldExecuteAgainstOwnData()
    {
        var (dbA, pathA) = CreateDb();
        var (dbB, pathB) = CreateDb();
        try
        {
            Execute(dbB, "insert into d243_scalar_a (id, amount, other) values (4, 40, 400);");

            // Warm context A on its own data.
            dbA.From<ScalarRowA>().Count().Should().Be(3);
            dbA.From<ScalarRowA>().Sum(x => x.Id).Should().Be(6L);

            // Context B must execute against its own data, never reuse A's invocation state
            // (a shared holder would still bind values and run on B's connection).
            dbB.From<ScalarRowA>().Count().Should().Be(4);
            dbB.From<ScalarRowA>().Sum(x => x.Id).Should().Be(10L);

            // And A still sees its own.
            dbA.From<ScalarRowA>().Count().Should().Be(3);
            dbA.From<ScalarRowA>().Sum(x => x.Id).Should().Be(6L);

            // B is warm on its own shape afterwards: freshly built commands resolve to one holder.
            dbB.From<ScalarRowA>().Count().Should().Be(4);
            var planB = PlanOf(dbB, CountCommand(dbB.From<ScalarRowA>()));
            PlanOf(dbB, CountCommand(dbB.From<ScalarRowA>())).Should().BeSameAs(planB);
        }
        finally
        {
            dbA.Dispose();
            dbB.Dispose();
            File.Delete(pathA);
            File.Delete(pathB);
        }
    }

    [Fact]
    public void JoinInto_ShouldTakeTheOrdinaryPath_AndCountTheParents()
    {
        var (db, path) = CreateDb();
        try
        {
            EntityBuilder<ParentRow> Parents() =>
                db.From<ParentRow>(b => b.HasMany(p => p.Children, c => c.ParentId));

            // JoinInto makes the builder non-plain, so the scalar terminals keep the ordinary path and
            // the existing semantics: the non-list terminals evaluate the parent only.
            Parents()
                .JoinInto(db.From<ChildRow>(), (p, c) => p.Id == c.ParentId, p => p.Children)
                .Count()
                .Should().Be(3);
            Parents()
                .JoinInto(db.From<ChildRow>(), (p, c) => p.Id == c.ParentId, p => p.Children)
                .Sum(x => x.Id)
                .Should().Be(6);
        }
        finally { db.Dispose(); File.Delete(path); }
    }

    [Fact]
    public void TempTableSource_ShouldTakeTheOrdinaryPath_AndStayCorrect()
    {
        var (db, path) = CreateDb();
        try
        {
            // A temp-table source is materialised lazily, so its scalar terminal uses the local
            // `storeInCache: false` path; no stored plan may be reused for it.
            var source = db.From<ScalarRowA>().Select(x => new { x.Id }).AsTempTable();

            db.From(source).Count().Should().Be(3);
            db.From(source).LongCount().Should().Be(3L);
        }
        finally { db.Dispose(); File.Delete(path); }
    }

    // ------------------------------------------------------------------ helpers

    private static void CallAllShapes(SqliteDataContext db)
    {
        db.From<ScalarRowA>().Count().Should().Be(3);
        db.From<ScalarRowA>().LongCount().Should().Be(3L);
        db.From<ScalarRowA>().Sum(x => x.Id).Should().Be(6L);
        db.From<ScalarRowA>().Sum(x => x.Amount).Should().Be(30);
        db.From<ScalarRowA>().Sum(x => x.Other).Should().Be(600L);

        db.From<ScalarRowB>().Count().Should().Be(2);
        db.From<ScalarRowB>().LongCount().Should().Be(2L);
        db.From<ScalarRowB>().Sum(x => x.Id).Should().Be(3L);
        db.From<ScalarRowB>().Sum(x => x.Amount).Should().Be(3);
        db.From<ScalarRowB>().Sum(x => x.Other).Should().Be(3L);

        db.From<ScalarRowC>().Count().Should().Be(2);
        db.From<ScalarRowC>().LongCount().Should().Be(2L);
        db.From<ScalarRowC>().Sum(x => x.Id).Should().Be(3L);
        db.From<ScalarRowC>().Sum(x => x.Amount).Should().Be(3);
        db.From<ScalarRowC>().Sum(x => x.Other).Should().Be(3L);

        db.From<ScalarRowD>().Count().Should().Be(2);
        db.From<ScalarRowD>().LongCount().Should().Be(2L);
    }

    private static (SqliteDataContext Db, string Path) CreateDb()
    {
        var path = Path.Combine(Path.GetTempPath(), $"nextorm-d243-scalar-{Guid.NewGuid():N}.db");
        var db = new SqliteDataContext($"Data Source={path};Pooling=False", new DataContextBuilder());
        db.EnsureConnectionOpen();
        Execute(db, Schema);
        return (db, path);
    }

    private static void Execute(SqliteDataContext db, string sql)
    {
        using var command = db.GetConnection().CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    /// <summary>Resets the planner's process-wide preparation diagnostics (slot binds/rejects).</summary>
    private static void ResetCounters() => QueryPlanner.ResetCounters();

    /// <summary>
    /// Builds the same count command the <c>Count</c> terminal prepares
    /// (<c>SelectParent(Sql.count())</c>, single-row), so plan reuse can be observed through the
    /// stored holder instead of a bypass counter.
    /// </summary>
    private static QueryCommand<int> CountCommand<TEntity>(EntityBuilder<TEntity> builder)
    {
        var command = builder.SelectParent(e => SqlFunctions.Sql.count());
        command.SingleRow = true;
        return command;
    }

    /// <summary>
    /// Builds the same sum command the <c>Sum</c> terminal prepares (the
    /// <c>AggregateCore</c> <c>SelectParent</c> construction over
    /// <c>CommonFunctions.sum</c>), so sum-plan reuse is observable through the holder.
    /// </summary>
    private static QueryCommand<TResult> SumCommand<TEntity, TResult>(SqliteDataContext db, Expression<Func<TEntity, TResult>> exp)
        where TEntity : class
    {
        var command = db.From<TEntity>().SelectParent(Expression.Lambda<Func<TEntity, TResult>>(
            Expression.Call(CommonFunctions.SQLExpression,
                CommonFunctions.SumMI.MakeGenericMethod(typeof(TResult)), exp.Body),
            exp.Parameters));
        command.SingleRow = true;
        return command;
    }

    /// <summary>
    /// Prepares a command through the standard cached route and returns the stored holder behind
    /// the prepared invocation: two equivalent fresh commands resolve to the same holder, distinct
    /// shapes to different ones.
    /// </summary>
    private static DbPreparedQueryCommand<TResult> PlanOf<TResult>(SqliteDataContext db, QueryCommand<TResult> command)
        => BoundQueryInvocation<TResult>.GetPlan(
            db.GetPreparedQueryCommand(command, false, true, CancellationToken.None))!;

    // ------------------------------------------------------------------ entities

    [SqlTable("d243_scalar_a")]
    public sealed class ScalarRowA
    {
        [Key]
        [Column("id")]
        public long Id { get; set; }

        [Column("amount")]
        public int? Amount { get; set; }

        [Column("other")]
        public long Other { get; set; }
    }

    [SqlTable("d243_scalar_b")]
    public sealed class ScalarRowB
    {
        [Key]
        [Column("id")]
        public long Id { get; set; }

        [Column("amount")]
        public int? Amount { get; set; }

        [Column("other")]
        public long Other { get; set; }
    }

    [SqlTable("d243_scalar_c")]
    public sealed class ScalarRowC
    {
        [Key]
        [Column("id")]
        public long Id { get; set; }

        [Column("amount")]
        public int? Amount { get; set; }

        [Column("other")]
        public long Other { get; set; }
    }

    [SqlTable("d243_scalar_d")]
    public sealed class ScalarRowD
    {
        [Key]
        [Column("id")]
        public long Id { get; set; }

        [Column("amount")]
        public int? Amount { get; set; }

        [Column("other")]
        public long Other { get; set; }
    }

    [SqlTable("d243_scalar_empty")]
    public sealed class EmptyRow
    {
        [Key]
        [Column("id")]
        public long Id { get; set; }

        [Column("amount")]
        public int? Amount { get; set; }
    }

    [SqlTable("d243_scalar_nulls")]
    public sealed class NullRow
    {
        [Key]
        [Column("id")]
        public long Id { get; set; }

        [Column("amount")]
        public int? Amount { get; set; }
    }

    [SqlTable("d243_filter_rows")]
    public sealed class FilterRow
    {
        [Key]
        [Column("id")]
        public long Id { get; set; }

        [Column("amount")]
        public int? Amount { get; set; }
    }

    [SqlTable("d243_tenant_rows")]
    public sealed class TenantRow
    {
        [Key]
        [Column("id")]
        public long Id { get; set; }

        [Column("tenant_id")]
        public int TenantId { get; set; }
    }

    [SqlTable("d243_parent")]
    public sealed class ParentRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string? Name { get; set; }

        public ICollection<ChildRow> Children { get; set; } = new List<ChildRow>();
    }

    [SqlTable("d243_child")]
    public sealed class ChildRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("parent_id")]
        public int ParentId { get; set; }

        [Column("name")]
        public string? Name { get; set; }
    }
}
