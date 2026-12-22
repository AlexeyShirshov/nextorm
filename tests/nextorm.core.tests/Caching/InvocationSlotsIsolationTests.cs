using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using FluentAssertions;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Core.Tests;

/// <summary>
/// #544 (IR/D2): invocation-slot isolation — sources/values of one call are separated from the
/// shared published plan: first-owner release (GC), per-call rebind values, parallel first-hit
/// and reentrant bind of the same command without slot overwrite.
/// </summary>
[Collection("Query cache controls")]
public sealed class InvocationSlotsIsolationTests
{
    private sealed class SlotEntity
    {
        public int Id { get; set; }
    }

    private sealed class CountingHolder
    {
        public int Reads;
        private int _value;

        public int Value
        {
            get
            {
                Reads++;
                return _value;
            }
            set => _value = value;
        }
    }

    private sealed class ReentrantBox
    {
        private int _value = 10;

        public IDataContext? Context;
        public QueryCommand<int>? SameCommand;
        public bool NestedDone;
        public bool NestedReadDone;
        public int? NestedValue;
        public Exception? NestedError;
        public int Reads;

        public int Value
        {
            get
            {
                Reads++;
                if (NestedDone)
                {
                    if (!NestedReadDone)
                    {
                        NestedReadDone = true;
                        return 99;
                    }

                    return _value;
                }
                NestedDone = true;
                try
                {
                    var nested = ((DataContext)Context!).GetPreparedQueryCommand(
                        SameCommand!, createEnumerator: false, storeInCache: true, CancellationToken.None);
                    NestedValue = (int)((BoundQueryInvocation<int>)nested).Values[0]!;
                }
                catch (Exception ex)
                {
                    NestedError = ex;
                }

                _value = 20;
                return 10;
            }
        }
    }

    private static QueryCommand<int> CapturedCommand(IDataContext ctx, Expression<Func<SlotEntity, bool>> condition)
        => ctx.CreateCommand<int>(new QueryDefinition
        {
            SrcType = typeof(SlotEntity),
            Exp = (Expression<Func<SlotEntity, int>>)(x => x.Id),
            Condition = condition,
        });

    // One lambda site: every call creates a fresh display-class holder instance over the given box.
    private static Expression<Func<SlotEntity, bool>> CapturedCondition(CountingHolder holder)
        => x => x.Id > holder.Value;

    private static Expression<Func<SlotEntity, bool>> CapturedListCondition(int[] values)
        => x => values.Contains(x.Id);

    private static BoundQueryInvocation<int> Bind(BinderTestContext ctx, QueryCommand<int> command, bool storeInCache = true)
        => (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            command, createEnumerator: false, storeInCache, CancellationToken.None);

    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    [Fact]
    public void HolderIdentity_TwoEntryPoints_PackedEqualityVsPlanSharing()
    {
        // (i) Packed-stream equality (PreparedPlanComparer on two already-prepared commands):
        // payload identity is part of the stream, so a different holder instance compares false
        // even at equal fingerprint/structure — the Step3 context.
        using var sqlite = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder());
        var token = TestContext.Current.CancellationToken;
        var box = new CountingHolder { Value = 2 };
        var otherBox = new CountingHolder { Value = 2 };

        var sameA = (QueryCommand<int>)sqlite.From<SimpleEntity>().Where(x => x.Id > box.Value).Select(x => x.Id);
        var sameB = (QueryCommand<int>)sqlite.From<SimpleEntity>().Where(x => x.Id > box.Value).Select(x => x.Id);
        var diffHolder = (QueryCommand<int>)sqlite.From<SimpleEntity>().Where(x => x.Id > otherBox.Value).Select(x => x.Id);
        sameA.PrepareCommand(false, token);
        sameB.PrepareCommand(false, token);
        diffHolder.PrepareCommand(false, token);

        var comparer = sameA.GetPreparedPlanComparer();
        comparer.Equals(sameA, sameB).Should().BeTrue("same holder instance, same packed stream");
        comparer.GetHashCode(sameA).Should().Be(comparer.GetHashCode(sameB));
        comparer.Equals(sameA, diffHolder).Should().BeFalse(
            "packed payload identity differs: a different holder instance is a different slot identity on this entry point");
        sameA.Prep!.Analysis!.Shape!.Fingerprint.Should().NotBe(diffHolder.Prep!.Analysis!.Shape!.Fingerprint,
            "the packed fingerprint hashes payload identity, so a different holder instance changes it (measured fact, OQ-544-1)");

        // (ii) Plan-store sharing (fresh commands through GetPreparedQueryCommand): the store key
        // is structural, so different holder instances share one published plan and each binds
        // its own values — the binder-test context.
        using var ctx = new BinderTestContext();
        _ = ctx.From<SlotEntity>();
        ctx.PurgeQueryCache();

        var firstHolder = new CountingHolder { Value = 1 };
        var secondHolder = new CountingHolder { Value = 2 };
        var firstCommand = CapturedCommand(ctx, CapturedCondition(firstHolder));
        var secondCommand = CapturedCommand(ctx, CapturedCondition(secondHolder));
        var first = Bind(ctx, firstCommand);
        var second = Bind(ctx, secondCommand);

        firstCommand.Prep!.Analysis!.Shape!.Fingerprint.Should().Be(
            secondCommand.Prep!.Analysis!.Shape!.Fingerprint,
            "on the store route the hit serves the shared structural shape: fingerprints converge even though independently-prepared packed streams (above) are holder-sensitive");

        BoundQueryInvocation<int>.GetPlan(second).Should().BeSameAs(BoundQueryInvocation<int>.GetPlan(first),
            "the plan-store key is structural; holder instances are not part of it");
        first.Values.Should().Equal(1);
        second.Values.Should().Equal([2], "each call binds through its own command's slots");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Weak, DbPreparedQueryCommand<int> Plan) PublishFirst(BinderTestContext ctx, int value)
    {
        var holder = new CountingHolder { Value = value };
        var command = CapturedCommand(ctx, CapturedCondition(holder));
        var first = Bind(ctx, command);
        var weak = new WeakReference(command.Prep!.Analysis!.Handles[0]!);
        return (weak, BoundQueryInvocation<int>.GetPlan(first)!);
    }

    [Fact]
    public void RelGc_FirstHolderDeadWhilePublishedPlanLivesAndRebinds()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<SlotEntity>();
        ctx.PurgeQueryCache();

        var (weak, plan) = PublishFirst(ctx, value: 10);
        Collect();

        weak.IsAlive.Should().BeFalse(
            "no published-plan retainer (captures descriptors, fixed slots, compiled readers, value lists) roots the first holder instance");

        var secondHolder = new CountingHolder { Value = 77 };
        var second = Bind(ctx, CapturedCommand(ctx, CapturedCondition(secondHolder)));
        BoundQueryInvocation<int>.GetPlan(second).Should().BeSameAs(plan,
            "the published plan is still alive and serves the rebind hit");
        second.Values.Should().Equal([77], "the rebind reads the new holder's value");
        secondHolder.Reads.Should().Be(1);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Weak, DbPreparedQueryCommand<int> Plan) PublishAndClone(BinderTestContext ctx)
    {
        var holder = new CountingHolder { Value = 5 };
        var command = CapturedCommand(ctx, CapturedCondition(holder));
        var first = Bind(ctx, command);
        var weak = new WeakReference(command.Prep!.Analysis!.Handles[0]!);
        var clone = command.CloneForCache();
        clone.Prep?.Analysis.Should().BeNull("a cache clone never carries live handles (Clone.cs: Analysis=null)");
        return (weak, BoundQueryInvocation<int>.GetPlan(first)!);
    }

    [Fact]
    public void RelClone_CloneDoesNotResurrectOrRetainFirstHolder()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<SlotEntity>();
        ctx.PurgeQueryCache();

        var (weak, plan) = PublishAndClone(ctx);
        Collect();

        weak.IsAlive.Should().BeFalse(
            "cloning neither resurrects nor retains the first holder once the transient clone is gone, while the published plan lives");
        plan.Should().NotBeNull("the published plan outlives the clone");
    }

    [Fact]
    public async Task ParFirstHit_ParallelFirstHitOfOnePlanKey_EachCallKeepsOwnValues()
    {
        using var anchor = new BinderTestContext();
        _ = anchor.From<SlotEntity>();
        anchor.PurgeQueryCache();

        const int n = 8;
        using var barrier = new Barrier(n);
        var tasks = new Task<(int Value, DbPreparedQueryCommand<int> Plan)>[n];
        for (var i = 0; i < n; i++)
        {
            var index = i;
            tasks[i] = Task.Run(() =>
            {
                using var ctx = new BinderTestContext();
                var holder = new CountingHolder { Value = 100 + index };
                var command = CapturedCommand(ctx, CapturedCondition(holder));
                barrier.SignalAndWait();
                var bound = Bind(ctx, command);
                bound.Values[0].Should().Be(100 + index, "no parallel first-hit call inherits another call's value");
                return (100 + index, BoundQueryInvocation<int>.GetPlan(bound)!);
            });
        }

        var results = await Task.WhenAll(tasks);
        results.Select(r => r.Value).Should().Equal(100, 101, 102, 103, 104, 105, 106, 107);
        foreach (var result in results)
            result.Plan.Should().BeSameAs(results[0].Plan,
                "exactly one published plan serves the raced key; losers do not transfer their descriptors");
    }

    [Fact]
    public void ReentSame_GetterExecutesSameCommandNested_OuterValueNotOverwritten()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<SlotEntity>();
        ctx.PurgeQueryCache();

        var box = new ReentrantBox { Context = ctx };
        var command = CapturedCommand(ctx, x => x.Id > box.Value);
        box.SameCommand = command;

        var outer = Bind(ctx, command);

        box.NestedError.Should().BeNull("the nested bind of the same command completes on the same thread");
        box.NestedValue.Should().Be(99,
            "the nested bind read its own first-read value (99), distinct from the outer value");
        outer.Values.Should().Equal([10],
            "the outer staged value survives the nested bind of the same command (no slot overwrite)");
    }

    [Fact]
    public void RepUncached_EachCallBindsOwnValueWithoutSharedPlanSlots()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<SlotEntity>();
        ctx.PurgeQueryCache();

        var firstHolder = new CountingHolder { Value = 11 };
        var first = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, CapturedCondition(firstHolder)), false, false, CancellationToken.None);
        first.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>().Select(p => p.Value)
            .Should().Equal([11]);

        var secondHolder = new CountingHolder { Value = 22 };
        var second = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, CapturedCondition(secondHolder)), false, false, CancellationToken.None);
        second.DbCommand.Parameters.Cast<System.Data.Common.DbParameter>().Select(p => p.Value)
            .Should().Equal([22], "the second uncached call binds its own freshly read value");
        second.Should().NotBeSameAs(first, "nothing is published between uncached calls");
    }

    [Fact]
    public void MutIn_ListGrowShrinkSameLength_EachCallValuesOwn()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<SlotEntity>();
        ctx.PurgeQueryCache();

        var one = new[] { 1 };
        var grown = new[] { 1, 2 };
        var shrunk = new[] { 2 };
        var replacement = new[] { 7 };

        Bind(ctx, CapturedCommand(ctx, CapturedListCondition(one))).Values.Should().Equal([1]);
        Bind(ctx, CapturedCommand(ctx, CapturedListCondition(grown))).Values.Should().Equal([1, 2],
            "grow reads the new collection, not a stale size");
        Bind(ctx, CapturedCommand(ctx, CapturedListCondition(shrunk))).Values.Should().Equal([2],
            "shrink reads the new collection, not the grown one");
        Bind(ctx, CapturedCommand(ctx, CapturedListCondition(replacement))).Values.Should().Equal([7],
            "same-length replacement reads the new elements");
    }
}
