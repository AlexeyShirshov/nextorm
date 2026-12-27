using System.Data.Common;
using System.Linq.Expressions;
using System.Reflection;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Core.Tests;

/// <summary>
/// Phase-3c coverage: the normal route's prepared IR key publishes the same capture slots the raw
/// shape does, and a verified prepared hit binds the current closure values through the slots owned
/// by the hit's own command (never through storage on the shared plan).
/// </summary>
[Collection("Query cache controls")]
public class PreparedSlotBinderTests
{
    private sealed class BinderEntity
    {
        public int Id { get; set; }
        public DateTime Created { get; set; }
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

    private sealed class NullableHolder
    {
        public int? Value { get; set; }
    }

    private static QueryCommand<int> CapturedCommand(IDataContext ctx, Expression<Func<BinderEntity, bool>> condition)
        => ctx.CreateCommand<int>(new QueryDefinition
        {
            SrcType = typeof(BinderEntity),
            Exp = (Expression<Func<BinderEntity, int>>)(x => x.Id),
            Condition = condition,
        });

    // The same lambda site creates one display-class type, so two calls produce an equal prepared IR
    // shape from different closure instances — exactly the fresh-command hit the prepared route serves.
    private static Expression<Func<BinderEntity, bool>> CapturedCondition(CountingHolder holder)
        => x => x.Id > holder.Value;

    private static Expression<Func<BinderEntity, bool>> CapturedListCondition(int[] values)
        => x => values.Contains(x.Id);

    private static Expression<Func<BinderEntity, bool>> CapturedTupleLookupCondition(Dictionary<int, int> lookup)
        => x => lookup[x.Id] > 10;

    [Fact]
    public void PreparedIrHit_ShouldBindFreshClosureThroughItsOwnCommandSlots()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        var firstHolder = new CountingHolder { Value = 1 };
        var secondHolder = new CountingHolder { Value = 2 };

        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, CapturedCondition(firstHolder)), false, true, CancellationToken.None);
        first.Values.Should().Equal([1]);

        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, CapturedCondition(secondHolder)), false, true, CancellationToken.None);

        ReferenceEquals(BoundQueryInvocation<int>.GetPlan(first), BoundQueryInvocation<int>.GetPlan(second))
            .Should().BeTrue("the captured value and closure instance are not part of the prepared key");
        second.Values.Should().Equal([2], "the hit binds the current fresh closure through its capture slot");
        secondHolder.Reads.Should().Be(1, "the captured member is evaluated exactly once");
        QueryPlanner.PreparedSlotBinds.Should().Be(1,
            "the prepared-IR hit binds through the hit command's own slots");
        QueryPlanner.PreparedSlotRejects.Should().Be(0);
        InvocationSlotBinder.BindHits.Should().Be(1);
        InvocationSlotBinder.BindHits.Should().Be(1,
            "the slot binder counts as the fast compiled-reader path");
    }

    [Fact]
    public void PreparedIrHit_ShouldBindCapturedAndStableParametersTogether()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        static Expression<Func<BinderEntity, bool>> Condition(CountingHolder holder)
            => x => x.Id > holder.Value && x.Created > new DateTime(2020, 1, 1);

        static QueryCommand<int> Command(IDataContext context, CountingHolder holder)
            => CapturedCommand(context, Condition(holder));

        var firstHolder = new CountingHolder { Value = 1 };
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            Command(ctx, firstHolder), false, true, CancellationToken.None);
        first.Values.Should().Equal([1, new DateTime(2020, 1, 1)]);

        var secondHolder = new CountingHolder { Value = 2 };
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            Command(ctx, secondHolder), false, true, CancellationToken.None);

        second.Values.Should().Equal([2, new DateTime(2020, 1, 1)],
            "the captured slot refreshes while the stable folded value is written unchanged");
        QueryPlanner.PreparedSlotBinds.Should().Be(1);
        QueryPlanner.PreparedSlotRejects.Should().Be(0);
        InvocationSlotBinder.BindHits.Should().Be(1);
    }

    [Fact]
    public void PreparedIrHit_ShouldLeaveRuntimePlaceholdersForTheInvocation()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        static Expression<Func<BinderEntity, bool>> Condition(CountingHolder holder)
            => x => x.Id > holder.Value && x.Id < SqlFunctions.Parameter<int>(0);

        static QueryCommand<int> Command(IDataContext context, CountingHolder holder)
            => CapturedCommand(context, Condition(holder));

        var firstHolder = new CountingHolder { Value = 1 };
        _ = ctx.GetPreparedQueryCommand(Command(ctx, firstHolder), false, true, CancellationToken.None);

        var secondHolder = new CountingHolder { Value = 2 };
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            Command(ctx, secondHolder), false, true, CancellationToken.None);

        second.Values![0].Should().Be(2, "the captured slot refreshes");
        second.Values![1].Should().Be(DBNull.Value,
            "the runtime placeholder is bound by the invocation, not by the cached binder");
        QueryPlanner.PreparedSlotBinds.Should().Be(1);
    }

    [Fact]
    public void PreparedIrHit_ShouldRebindNullThroughItsOwnCommandSlots()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        static Expression<Func<BinderEntity, bool>> Condition(NullableHolder holder)
            => x => x.Id > holder.Value;

        static QueryCommand<int> Command(IDataContext context, NullableHolder holder)
            => CapturedCommand(context, Condition(holder));

        var holder = new NullableHolder { Value = 1 };
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            Command(ctx, holder), false, true, CancellationToken.None);
        first.Values.Should().Equal([1]);

        holder.Value = null;
        var nullHit = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            Command(ctx, holder), false, true, CancellationToken.None);
        nullHit.Values![0].Should().Be(DBNull.Value,
            "a null capture binds as a null parameter through the same plan");

        holder.Value = 7;
        var valueHit = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            Command(ctx, holder), false, true, CancellationToken.None);
        valueHit.Values.Should().Equal([7], "the null → value transition reuses the plan and slot");
        ReferenceEquals(BoundQueryInvocation<int>.GetPlan(first), BoundQueryInvocation<int>.GetPlan(valueHit))
            .Should().BeTrue();
    }

    [Fact]
    public void SharedAnyWrapper_ShouldBindTheReferencedCaptureThroughItsOwnCommandSlots()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        static QueryCommand<bool> AnyOf(IDataContext context, CountingHolder holder)
        {
            var parent = context.From<BinderEntity>().Where(x => x.Id > holder.Value).ToParentCommand();
            parent.IgnoreColumns = true;
            return EntityBuilderExtensions.GetAnyCommand(context, parent);
        }

        var firstHolder = new CountingHolder { Value = 1 };
        var first = (BoundQueryInvocation<bool>)ctx.GetPreparedQueryCommand(
            AnyOf(ctx, firstHolder), false, true, CancellationToken.None);
        first.Values.Should().Equal([1]);

        var secondHolder = new CountingHolder { Value = 2 };
        var second = (BoundQueryInvocation<bool>)ctx.GetPreparedQueryCommand(
            AnyOf(ctx, secondHolder), false, true, CancellationToken.None);

        ReferenceEquals(BoundQueryInvocation<bool>.GetPlan(first), BoundQueryInvocation<bool>.GetPlan(second))
            .Should().BeTrue("the wrapper swaps its referenced query under the same plan");
        second.Values.Should().Equal([2], "the referenced query's capture is read through its own command slot");
        secondHolder.Reads.Should().Be(1);
        QueryPlanner.PreparedSlotBinds.Should().Be(1,
            "the shared Any wrapper is outside the raw route and binds through the prepared key");
    }

    [Fact]
    public void PreparedIrHit_ShouldExpandTheCapturedScalarListIntoItsPositions()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        var values = new[] { 1, 2 };
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, CapturedListCondition(values)), false, true, CancellationToken.None);
        first.Values.Should().Equal([1, 2]);

        // Same length => the same shape hash => the same plan; the current elements must be re-read
        // from the captured array through its one capture slot.
        values = [3, 4];
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, CapturedListCondition(values)), false, true, CancellationToken.None);

        ReferenceEquals(BoundQueryInvocation<int>.GetPlan(first), BoundQueryInvocation<int>.GetPlan(second))
            .Should().BeTrue("the list length is part of the plan key and did not change");
        second.Values.Should().Equal([3, 4], "the hit expands the current captured array into both positions");
        QueryPlanner.PreparedSlotBinds.Should().Be(1, "one collection capture explains the whole list");
        QueryPlanner.PreparedSlotRejects.Should().Be(0);
        InvocationSlotBinder.BindHits.Should().Be(1);
        InvocationSlotBinder.BindHits.Should().Be(1);
    }

    [Fact]
    public void PreparedIrHit_ShouldExpandTheCapturedLookupIntoKeyValuePairs()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        var lookup = new Dictionary<int, int> { [1] = 10, [2] = 20 };
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, CapturedTupleLookupCondition(lookup)), false, true, CancellationToken.None);
        first.Values.Should().Equal([1, 10, 2, 20]);

        // The same entry count keeps the plan: only the values change, and they must be re-read.
        lookup[1] = 11;
        lookup[2] = 21;
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, CapturedTupleLookupCondition(lookup)), false, true, CancellationToken.None);

        ReferenceEquals(BoundQueryInvocation<int>.GetPlan(first), BoundQueryInvocation<int>.GetPlan(second))
            .Should().BeTrue("the lookup entry count is the only shape dimension of the plan key");
        second.Values.Should().Equal([1, 11, 2, 21],
            "the hit re-reads the current dictionary and rebuilds the key/value pairs");
        QueryPlanner.PreparedSlotBinds.Should().Be(1);
        QueryPlanner.PreparedSlotRejects.Should().Be(0);
        InvocationSlotBinder.BindHits.Should().Be(1);
    }

    [Fact]
    public void PreparedIrHit_ShouldBindRepeatedCaptureOccurrencesFromOneGroup()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        static Expression<Func<BinderEntity, bool>> Condition(CountingHolder holder)
            => x => x.Id > holder.Value && x.Id != holder.Value;

        static QueryCommand<int> Command(IDataContext context, CountingHolder holder)
            => CapturedCommand(context, Condition(holder));

        var firstHolder = new CountingHolder { Value = 1 };
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            Command(ctx, firstHolder), false, true, CancellationToken.None);
        first.Values.Should().Equal([1], "a repeated occurrence reuses one parameter");

        var secondHolder = new CountingHolder { Value = 2 };
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            Command(ctx, secondHolder), false, true, CancellationToken.None);

        ReferenceEquals(BoundQueryInvocation<int>.GetPlan(first), BoundQueryInvocation<int>.GetPlan(second))
            .Should().BeTrue();
        second.Values.Should().Equal([2], "both live occurrences belong to one capture group");
        secondHolder.Reads.Should().Be(1, "the group reads its closure once, not once per occurrence");
        QueryPlanner.PreparedSlotBinds.Should().Be(1);
        QueryPlanner.PreparedSlotRejects.Should().Be(0);
        InvocationSlotBinder.BindHits.Should().Be(1);
    }

    [Fact]
    public void MemoizedPreparedHit_ShouldBindFromTheCommandsOwnSlots()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        var holder = new CountingHolder { Value = 4 };
        var command = CapturedCommand(ctx, CapturedCondition(holder));

        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            command, false, true, CancellationToken.None);
        first.Values.Should().Equal([4]);

        holder.Value = 5;
        holder.Reads = 0;
        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        // The same command matches its memoized plan key by reference and binds through the slots its
        // own analysis captured at preparation, reading the holder's current value.
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            command, false, true, CancellationToken.None);

        ReferenceEquals(BoundQueryInvocation<int>.GetPlan(first), BoundQueryInvocation<int>.GetPlan(second))
            .Should().BeTrue("the same command reuses its plan by reference");
        second.Values.Should().Equal([5]);
        holder.Reads.Should().Be(1, "the slot binder evaluates the current closure exactly once");
        QueryPlanner.PreparedSlotBinds.Should().Be(1,
            "the memoized hit binds through the command's own slots via the slot binder");
        QueryPlanner.PreparedSlotRejects.Should().Be(0);
        InvocationSlotBinder.BindHits.Should().Be(1);
        InvocationSlotBinder.BindHits.Should().Be(1);
    }

    // The shared (cached) plan is keyed by shape alone, so it must never carry a command's live
    // closure receivers: scan every instance field of the plan (and its bases) and require that no
    // field — nor any element of an array field — is one of the forbidden command-local objects.
    private static void AssertSharedPlanDoesNotStoreHandles(
        DbPreparedQueryCommand<int> sharedPlan, params object?[] forbidden)
    {
        for (var type = sharedPlan.GetType(); type is not null; type = type.BaseType)
        {
            foreach (var field in type.GetFields(
                         BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                var value = field.GetValue(sharedPlan);
                foreach (var held in forbidden)
                {
                    ReferenceEquals(value, held).Should().BeFalse(
                        $"the shared plan must not store a command-local handle; field {type.Name}.{field.Name} aliases one");
                }

                if (value is Array array)
                {
                    foreach (var held in forbidden)
                    {
                        foreach (var element in array)
                        {
                            ReferenceEquals(element, held).Should().BeFalse(
                                $"the shared plan must not store a command-local handle; field {type.Name}.{field.Name} contains one");
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void TwoSimultaneousCommands_ShouldKeepTheirOwnAnalysisSlotsOnOneThread()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        var firstHolder = new CountingHolder { Value = 21 };
        var firstCommand = CapturedCommand(ctx, CapturedCondition(firstHolder));
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            firstCommand, false, true, CancellationToken.None);
        first.Values.Should().Equal([21]);
        var firstAnalysis = firstCommand.Prep!.Analysis!;
        var firstHandle = firstAnalysis.Handles[0];
        firstAnalysis.Handles.Length.Should().Be(1);
        firstAnalysis.Captures[0].ClosureType.IsInstanceOfType(firstHandle).Should().BeTrue(
            "the first command's handle is its live display-class receiver");

        // A second equivalent command is prepared while the first command's analysis is still live
        // on this thread: with command-owned slots both preparations coexist (a single shared
        // thread-static handle buffer would have superseded the first).
        var secondHolder = new CountingHolder { Value = 22 };
        var secondCommand = CapturedCommand(ctx, CapturedCondition(secondHolder));
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            secondCommand, false, true, CancellationToken.None);
        second.Values.Should().Equal([22]);
        var secondAnalysis = secondCommand.Prep!.Analysis!;
        var secondHandle = secondAnalysis.Handles[0];

        var sharedPlan = BoundQueryInvocation<int>.GetPlan(first)!;
        sharedPlan.Should().BeSameAs(BoundQueryInvocation<int>.GetPlan(second),
            "equivalent commands share the cached plan; only the capture slots are command-local");
        AssertSharedPlanDoesNotStoreHandles(sharedPlan,
            firstAnalysis, secondAnalysis, firstAnalysis.Handles, secondAnalysis.Handles,
            firstHandle, secondHandle);

        firstCommand.Prep!.Analysis.Should().BeSameAs(firstAnalysis,
            "preparing a second command on the same thread must not supersede the first command's slots");
        firstAnalysis.Handles[0].Should().BeSameAs(firstHandle);
        first.Values.Should().Equal([21], "the first bound values are a snapshot of its own preparation");
        secondAnalysis.Should().NotBeSameAs(firstAnalysis);
        ReferenceEquals(secondAnalysis.Handles, firstAnalysis.Handles).Should().BeFalse(
            "the handle arrays are per-command, never shared");
        secondHandle.Should().NotBeSameAs(firstHandle,
            "equivalent captures from different holders have distinct live receivers");
        secondAnalysis.Handles.Length.Should().Be(1);
        secondAnalysis.Captures[0].ClosureType.IsInstanceOfType(secondHandle).Should().BeTrue(
            "the second command's handle is its live display-class receiver");

        firstHolder.Value = 31;
        firstHolder.Reads = 0;
        var firstAgain = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            firstCommand, false, true, CancellationToken.None);

        firstAgain.Values.Should().Equal([31],
            "the first command rebinds from its current holder through its own slots");
        firstHolder.Reads.Should().Be(1, "the first command's slot reads its holder exactly once");
        second.Values.Should().Equal([22],
            "rebinding the first command must not rewrite the second command's bound values");
        firstCommand.Prep!.Analysis.Should().BeSameAs(firstAnalysis);
        firstAnalysis.Handles[0].Should().BeSameAs(firstHandle);
        secondCommand.Prep!.Analysis.Should().BeSameAs(secondAnalysis);
        secondAnalysis.Handles[0].Should().BeSameAs(secondHandle);

        secondHolder.Value = 32;
        secondHolder.Reads = 0;
        var secondAgain = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            secondCommand, false, true, CancellationToken.None);

        secondAgain.Values.Should().Equal([32],
            "the second command rebinds from its current holder through its own slots");
        secondHolder.Reads.Should().Be(1, "the second command's slot reads its holder exactly once");
        firstAgain.Values.Should().Equal([31],
            "rebinding the second command must not rewrite the first command's bound values");
        secondCommand.Prep!.Analysis.Should().BeSameAs(secondAnalysis);
        secondAnalysis.Handles[0].Should().BeSameAs(secondHandle);
        firstCommand.Prep!.Analysis.Should().BeSameAs(firstAnalysis);
        firstAnalysis.Handles[0].Should().BeSameAs(firstHandle);
    }

    [Fact]
    public void AnalysisSlots_ShouldStayCommandLocalWhenPreparedOnSeparateThreads()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        var firstHolder = new CountingHolder { Value = 41 };
        var firstCommand = CapturedCommand(ctx, CapturedCondition(firstHolder));
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            firstCommand, false, true, CancellationToken.None);
        first.Values.Should().Equal([41]);
        var firstAnalysis = firstCommand.Prep!.Analysis!;
        var firstHandle = firstAnalysis.Handles[0];

        // An equivalent command is prepared (twice) on another thread, through its own context:
        // its slots are born and refreshed there and must never alias this thread's command.
        var secondHolder = new CountingHolder { Value = 42 };
        BinderTestContext? otherCtx = null;
        BoundQueryInvocation<int>? crossThread = null;
        BoundQueryInvocation<int>? crossThreadAgain = null;
        QueryCommand<int>? crossThreadCommand = null;
        Exception? crossThreadError = null;
        var other = new Thread(() =>
        {
            try
            {
                var threadCtx = new BinderTestContext();
                otherCtx = threadCtx;
                _ = threadCtx.From<BinderEntity>();
                var threadCommand = CapturedCommand(threadCtx, CapturedCondition(secondHolder));
                crossThreadCommand = threadCommand;
                crossThread = (BoundQueryInvocation<int>)threadCtx.GetPreparedQueryCommand(
                    threadCommand, false, true, CancellationToken.None);

                secondHolder.Value = 44;
                secondHolder.Reads = 0;
                crossThreadAgain = (BoundQueryInvocation<int>)threadCtx.GetPreparedQueryCommand(
                    threadCommand, false, true, CancellationToken.None);
            }
            catch (Exception ex)
            {
                crossThreadError = ex;
            }
        });
        other.Start();
        other.Join();

        crossThreadError.Should().BeNull(
            "preparing on another thread must bind through that command's own slots");
        crossThread.Should().NotBeNull();
        crossThreadAgain.Should().NotBeNull();
        crossThreadCommand.Should().NotBeNull();
        var crossThreadBound = crossThread!;
        var crossThreadAgainBound = crossThreadAgain!;
        var crossThreadPreparedCommand = crossThreadCommand!;
        crossThreadBound.Values.Should().Equal([42]);
        crossThreadAgainBound.Values.Should().Equal([44],
            "the other thread's command rebinds its current holder through its own slots");
        secondHolder.Reads.Should().Be(1, "the other thread's slot reads its holder exactly once");

        var sharedPlan = BoundQueryInvocation<int>.GetPlan(first)!;
        sharedPlan.Should().BeSameAs(BoundQueryInvocation<int>.GetPlan(crossThreadBound),
            "both threads resolve to the same shared cached plan");
        var crossAnalysis = crossThreadPreparedCommand.Prep!.Analysis!;
        var crossHandle = crossAnalysis.Handles[0];
        AssertSharedPlanDoesNotStoreHandles(sharedPlan,
            firstAnalysis, crossAnalysis, firstAnalysis.Handles, crossAnalysis.Handles,
            firstHandle, crossHandle);
        crossAnalysis.Should().NotBeSameAs(firstAnalysis,
            "each thread's command owns its analysis even when the plan is shared");
        ReferenceEquals(crossAnalysis.Handles, firstAnalysis.Handles).Should().BeFalse(
            "the handle arrays are per-command, never shared across threads");
        crossHandle.Should().NotBeSameAs(firstHandle,
            "a command prepared on another thread never aliases this command's live receiver");
        crossAnalysis.Handles.Length.Should().Be(1);
        crossAnalysis.Captures[0].ClosureType.IsInstanceOfType(crossHandle).Should().BeTrue(
            "the other thread's handle is its live display-class receiver");

        first.Values.Should().Equal([41],
            "the other thread's preparations must not rewrite this command's bound values");
        firstCommand.Prep!.Analysis.Should().BeSameAs(firstAnalysis,
            "the first command keeps its analysis after another thread prepared an equivalent command");
        firstAnalysis.Handles[0].Should().BeSameAs(firstHandle);

        firstHolder.Value = 43;
        firstHolder.Reads = 0;
        var firstAgain = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            firstCommand, false, true, CancellationToken.None);

        firstAgain.Values.Should().Equal([43],
            "the first command still binds from its own slots after the other thread finished");
        firstHolder.Reads.Should().Be(1, "the first command's slot reads its holder exactly once");
        crossThreadAgainBound.Values.Should().Equal([44],
            "rebinding this command must not rewrite the other thread's bound values");
        firstCommand.Prep!.Analysis.Should().BeSameAs(firstAnalysis);
        firstAnalysis.Handles[0].Should().BeSameAs(firstHandle);
        crossThreadPreparedCommand.Prep!.Analysis.Should().BeSameAs(crossAnalysis);
        crossAnalysis.Handles[0].Should().BeSameAs(crossHandle);

        otherCtx?.Dispose();
    }

    [Fact]
    public void UncachedCapture_ShouldBindOnceAndKeepAnalysisOnTheCommand()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        var holder = new CountingHolder { Value = 11 };
        var command = CapturedCommand(ctx, CapturedCondition(holder));

        var prepared = ctx.GetPreparedQueryCommand(
            command, false, false, CancellationToken.None);

        // An uncached preparation has no invocation wrapper: the returned holder is the plan itself,
        // and because nothing is published the plan retains the live value its one read produced, so
        // the client-visible bound value is read from the plan's diagnostic command parameters.
        prepared.Should().BeOfType<DbPreparedQueryCommand<int>>(
            "an uncached preparation returns the plan itself, with no invocation wrapper to carry its values");
        prepared.Should().NotBeOfType<BoundQueryInvocation<int>>();
        var plan = BoundQueryInvocation<int>.GetPlan(prepared)!;
        plan.Should().BeSameAs(prepared);
        plan.DbCommand.Parameters.Cast<DbParameter>().Select(parameter => parameter.Value)
            .Should().Equal([11],
                "the uncached plan's parameters carry the live value bound from the single read");
        holder.Reads.Should().Be(1,
            "the explicitly uncached capture is evaluated exactly once and bound from that one read; inspecting the plan afterwards does not evaluate it again");

        var analysis = command.Prep!.Analysis!;
        analysis.Handles.Length.Should().Be(1);
        analysis.Handles[0].Should().NotBeNull();
        analysis.Captures.Length.Should().Be(1);
        analysis.Captures[0].ClosureType.IsInstanceOfType(analysis.Handles[0]).Should().BeTrue(
            "the handle is the live closure receiver for the capture slot");
    }

    [Fact]
    public void CachedReusedCommand_ShouldUpdateSlotThroughTheSameAnalysis()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        var holder = new CountingHolder { Value = 4 };
        var command = CapturedCommand(ctx, CapturedCondition(holder));

        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            command, false, true, CancellationToken.None);
        first.Values.Should().Equal([4]);

        var analysis = command.Prep!.Analysis!;
        var handle = analysis.Handles[0];
        analysis.Shape.Should().NotBeNull("the cached preparation materialises the packed shape");

        holder.Value = 5;
        holder.Reads = 0;

        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            command, false, true, CancellationToken.None);

        second.Values.Should().Equal([5],
            "mutating the captured receiver refreshes the reused command's slot");
        holder.Reads.Should().Be(1, "the refreshed slot reads the current receiver exactly once");
        command.Prep!.Analysis.Should().BeSameAs(analysis,
            "the reused command keeps its analysis slot across invocations");
        analysis.Handles[0].Should().BeSameAs(handle,
            "the slot still reads through the analysis's original live handle");
    }

    [Fact]
    public void FreshEquivalentCommand_SharingHolder_ShouldNotShareAnalysisOrHandles()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        var holder = new CountingHolder { Value = 8 };
        var firstCommand = CapturedCommand(ctx, CapturedCondition(holder));
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            firstCommand, false, true, CancellationToken.None);
        first.Values.Should().Equal([8]);
        var firstAnalysis = firstCommand.Prep!.Analysis!;

        holder.Value = 9;
        holder.Reads = 0;

        var secondCommand = CapturedCommand(ctx, CapturedCondition(holder));
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            secondCommand, false, true, CancellationToken.None);

        second.Values.Should().Equal([9], "both commands capture the same holder instance");
        holder.Reads.Should().Be(1);
        ReferenceEquals(BoundQueryInvocation<int>.GetPlan(first), BoundQueryInvocation<int>.GetPlan(second))
            .Should().BeTrue("equivalent fresh commands share the cached plan");

        var secondAnalysis = secondCommand.Prep!.Analysis!;
        secondAnalysis.Should().NotBeSameAs(firstAnalysis,
            "each command owns its analysis even when the plan and holder are shared");
        ReferenceEquals(secondAnalysis.Handles, firstAnalysis.Handles).Should().BeFalse(
            "the handle arrays are per-command, never shared");
        secondAnalysis.Handles.Length.Should().Be(1);
        secondAnalysis.Handles[0].Should().NotBeSameAs(firstAnalysis.Handles[0],
            "equivalent captures from a shared holder still have distinct closure receivers");
        secondAnalysis.Captures.Length.Should().Be(1);
        secondAnalysis.Captures[0].ClosureType.Should().Be(firstAnalysis.Captures[0].ClosureType);
    }

    [Fact]
    public void PublishedCacheClone_ShouldNotCarryAnalysisHandles()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        var holder = new CountingHolder { Value = 3 };
        var command = CapturedCommand(ctx, CapturedCondition(holder));
        _ = ctx.GetPreparedQueryCommand(command, false, true, CancellationToken.None);
        command.Prep!.Analysis.Should().NotBeNull();

        var clone = command.CloneForCache();

        clone.Prep?.Analysis.Should().BeNull(
            "a published cache clone must never retain live closure handles");
    }

    [Fact]
    public void ResetPreparation_ShouldDropAnalysisSoHandlesCannotLeak()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        var holder = new CountingHolder { Value = 6 };
        var command = CapturedCommand(ctx, CapturedCondition(holder));
        _ = ctx.GetPreparedQueryCommand(command, false, true, CancellationToken.None);
        command.Prep!.Analysis.Should().NotBeNull();

        command.ResetPreparation();

        command.IsPrepared.Should().BeFalse();
        command.Prep?.Analysis.Should().BeNull(
            "reset invalidates the analysis so its live handles cannot leak through the prepared slot");
    }

    // ---- #539 B2 pinning: deterministic slot numbering by form class (preparation r2 §2/§4) ----

    private sealed class LoggedHolder
    {
        public string Tag = "";
        public List<string>? Log;
        public int Reads;
        private int _value;

        public int Value
        {
            get
            {
                Reads++;
                Log?.Add(Tag);
                return _value;
            }
            set => _value = value;
        }
    }

    private sealed class TwoPathHolder
    {
        public CountingHolder First { get; } = new();
        public CountingHolder Second { get; } = new();
    }

    private static string Descriptor(ShapeCapture capture)
        => $"{capture.Name}|{capture.ValueType.FullName}|{string.Join(".", capture.Path.Select(m => m.Name))}|{capture.ClosureType.FullName}";

    private static string[] Descriptors(QueryAnalysis analysis)
        => analysis.Captures.Select(Descriptor).ToArray();

    [Fact]
    public void RepeatedCapture_ShouldKeepTwoSlotDescriptorsAndReadOncePerGroup()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        static Expression<Func<BinderEntity, bool>> Condition(CountingHolder holder)
            => x => x.Id > holder.Value && x.Id != holder.Value;

        static QueryCommand<int> Command(IDataContext context, CountingHolder holder)
            => CapturedCommand(context, Condition(holder));

        var firstHolder = new CountingHolder { Value = 5 };
        var firstCommand = Command(ctx, firstHolder);
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            firstCommand, false, true, CancellationToken.None);
        first.Values.Should().Equal([5], "two occurrences of one path bind one parameter on the miss");

        var analysis = firstCommand.Prep!.Analysis!;
        analysis.Captures.Length.Should().Be(2, "each occurrence owns a slot; grouping happens only at bind");
        var repeated = Descriptors(analysis)[0];
        Descriptors(analysis).Should().Equal([repeated, repeated],
            "repeated occurrences record equal slot descriptors");
        analysis.Handles.Length.Should().Be(2);
        ReferenceEquals(analysis.Handles[0], analysis.Handles[1]).Should().BeTrue(
            "both occurrences read through the one live closure of the group");

        var secondHolder = new CountingHolder { Value = 9 };
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            Command(ctx, secondHolder), false, true, CancellationToken.None);
        second.Values.Should().Equal([9]);
        secondHolder.Reads.Should().Be(1, "the group reads its member once, not once per occurrence");
        firstHolder.Reads.Should().Be(1);
    }

    [Fact]
    public void SameLeafFromDifferentLocals_ShouldKeepDistinctSlotsAndBindBoth()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        static Expression<Func<BinderEntity, bool>> Condition(CountingHolder a, CountingHolder b)
            => x => x.Id > a.Value && x.Id < b.Value;

        static QueryCommand<int> Command(IDataContext context, CountingHolder a, CountingHolder b)
            => CapturedCommand(context, Condition(a, b));

        var a1 = new CountingHolder { Value = 3 };
        var b1 = new CountingHolder { Value = 30 };
        var firstCommand = Command(ctx, a1, b1);
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            firstCommand, false, true, CancellationToken.None);
        first.Values.Should().Equal([3, 30]);

        var analysis = firstCommand.Prep!.Analysis!;
        analysis.Captures.Length.Should().Be(2);
        analysis.Captures.Select(c => string.Join(".", c.Path.Select(m => m.Name)))
            .Should().Equal("a.Value", "b.Value");
        ReferenceEquals(analysis.Handles[0], analysis.Handles[1]).Should().BeTrue(
            "both locals live on the one closure of the lambda; the distinction is Path[0]");

        var a2 = new CountingHolder { Value = 4 };
        var b2 = new CountingHolder { Value = 40 };
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            Command(ctx, a2, b2), false, true, CancellationToken.None);
        second.Values.Should().Equal([4, 40],
            "same leaf name from different locals binds to its own parameter position");
        a2.Reads.Should().Be(1);
        b2.Reads.Should().Be(1);
    }

    [Fact]
    public void SameLeafFromOneLocalViaDifferentIntermediates_ShouldBindBoth()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        static Expression<Func<BinderEntity, bool>> Condition(TwoPathHolder holder)
            => x => x.Id > holder.First.Value && x.Id < holder.Second.Value;

        static QueryCommand<int> Command(IDataContext context, TwoPathHolder holder)
            => CapturedCommand(context, Condition(holder));

        var first = new TwoPathHolder();
        first.First.Value = 5;
        first.Second.Value = 50;
        var firstCommand = Command(ctx, first);
        var firstBound = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            firstCommand, false, true, CancellationToken.None);
        firstBound.Values.Should().Equal([5, 50]);

        var analysis = firstCommand.Prep!.Analysis!;
        analysis.Captures.Length.Should().Be(2);
        analysis.Captures.Select(c => string.Join(".", c.Path.Select(m => m.Name)))
            .Should().Equal("holder.First.Value", "holder.Second.Value");

        var second = new TwoPathHolder();
        second.First.Value = 6;
        second.Second.Value = 60;
        var secondBound = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            Command(ctx, second), false, true, CancellationToken.None);
        secondBound.Values.Should().Equal([6, 60],
            "two paths from one closure to the same leaf name stay separate parameters");
        second.First.Reads.Should().Be(1);
        second.Second.Reads.Should().Be(1);
    }

    [Fact]
    public void NestedCaptureChain_ShouldKeepOneSlotWithFullPath()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        static Expression<Func<BinderEntity, bool>> Condition(TwoPathHolder holder)
            => x => x.Id > holder.First.Value;

        static QueryCommand<int> Command(IDataContext context, TwoPathHolder holder)
            => CapturedCommand(context, Condition(holder));

        var holder = new TwoPathHolder();
        holder.First.Value = 11;
        var command = Command(ctx, holder);
        var bound = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            command, false, true, CancellationToken.None);
        bound.Values.Should().Equal([11]);

        var capture = command.Prep!.Analysis!.Captures.Should().ContainSingle().Subject;
        capture.Path.Select(m => m.Name).Should().Equal(["holder", "First", "Value"],
            "a nested chain is one slot whose path walks the closure down to the leaf");
        capture.Name.Should().Be(nameof(CountingHolder.Value));
        capture.ValueType.Should().Be(typeof(int));
    }

    [Fact]
    public void Getters_ShouldReadOncePerDistinctPathInFirstAppearanceOrder()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        static Expression<Func<BinderEntity, bool>> Condition(LoggedHolder h1, LoggedHolder h2, LoggedHolder h3)
            => x => x.Id > h1.Value && x.Id < h2.Value && x.Id != h3.Value && x.Id >= h1.Value;

        static QueryCommand<int> Command(IDataContext context, LoggedHolder h1, LoggedHolder h2, LoggedHolder h3)
            => CapturedCommand(context, Condition(h1, h2, h3));

        var log = new List<string>();
        var h1 = new LoggedHolder { Tag = "h1", Log = log, Value = 1 };
        var h2 = new LoggedHolder { Tag = "h2", Log = log, Value = 2 };
        var h3 = new LoggedHolder { Tag = "h3", Log = log, Value = 3 };
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            Command(ctx, h1, h2, h3), false, true, CancellationToken.None);
        first.Values.Should().Equal([1, 2, 3]);

        log.Clear();
        var g1 = new LoggedHolder { Tag = "h1", Log = log, Value = 10 };
        var g2 = new LoggedHolder { Tag = "h2", Log = log, Value = 20 };
        var g3 = new LoggedHolder { Tag = "h3", Log = log, Value = 30 };
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            Command(ctx, g1, g2, g3), false, true, CancellationToken.None);
        second.Values.Should().Equal([10, 20, 30]);
        log.Should().Equal(["h1", "h2", "h3"],
            "each distinct path is read once, in first-appearance order");
        g1.Reads.Should().Be(1);
        g2.Reads.Should().Be(1);
        g3.Reads.Should().Be(1);
    }

    [Fact]
    public void Repreparation_ShouldKeepSlotDescriptorsAndIntraProcessFingerprint()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        static Expression<Func<BinderEntity, bool>> Condition(CountingHolder a, CountingHolder b)
            => x => x.Id > a.Value && x.Id < b.Value;

        static QueryCommand<int> Command(IDataContext context, CountingHolder a, CountingHolder b)
            => CapturedCommand(context, Condition(a, b));

        var firstCommand = Command(ctx, new CountingHolder { Value = 1 }, new CountingHolder { Value = 2 });
        _ = ctx.GetPreparedQueryCommand(firstCommand, false, true, CancellationToken.None);
        var secondCommand = Command(ctx, new CountingHolder { Value = 7 }, new CountingHolder { Value = 8 });
        _ = ctx.GetPreparedQueryCommand(secondCommand, false, true, CancellationToken.None);

        var firstAnalysis = firstCommand.Prep!.Analysis!;
        var secondAnalysis = secondCommand.Prep!.Analysis!;
        Descriptors(secondAnalysis).Should().Equal(Descriptors(firstAnalysis),
            "an equivalent form renumbered identically keeps its slot descriptors");
        firstAnalysis.Body!.Fingerprint.Should().Be(secondAnalysis.Body!.Fingerprint,
            "the body fingerprint is equal inside one process; cross-process equality is not claimed");
        secondAnalysis.Handles[0].Should().NotBeSameAs(firstAnalysis.Handles[0],
            "handles stay per-command even when descriptors match");
    }

    [Fact]
    public void PositionalMixedWithCapture_ShouldConsumeNoCaptureSlot()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        static Expression<Func<BinderEntity, bool>> Condition(CountingHolder holder)
            => x => x.Id > holder.Value && x.Id < SqlFunctions.Parameter<int>(0);

        static QueryCommand<int> Command(IDataContext context, CountingHolder holder)
            => CapturedCommand(context, Condition(holder));

        var firstHolder = new CountingHolder { Value = 1 };
        var firstCommand = Command(ctx, firstHolder);
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            firstCommand, false, true, CancellationToken.None);
        first.Values![0].Should().Be(1);
        firstCommand.Prep!.Analysis!.Captures.Length.Should().Be(1,
            "the positional parameter occupies no capture slot");

        var secondHolder = new CountingHolder { Value = 2 };
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            Command(ctx, secondHolder), false, true, CancellationToken.None);
        second.Values.Should().Equal([2, DBNull.Value]);
    }

    [Fact]
    public void PurePositional_ShouldEmitNamedParametersWithoutCaptureSlots()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        static Expression<Func<BinderEntity, bool>> Single()
            => x => x.Id > SqlFunctions.Parameter<int>(3);

        static Expression<Func<BinderEntity, bool>> Distinct()
            => x => x.Id > SqlFunctions.Parameter<int>(3) && x.Id < SqlFunctions.Parameter<int>(4);

        var singleCommand = CapturedCommand(ctx, Single());
        var single = ctx.GetPreparedQueryCommand(singleCommand, false, true, CancellationToken.None);
        single.Should().BeOfType<DbPreparedQueryCommand<int>>();
        single.Should().NotBeOfType<BoundQueryInvocation<int>>();
        singleCommand.Prep!.Analysis!.Captures.Should().BeEmpty();
        var singlePlan = (DbPreparedQueryCommand<int>)single;
        singlePlan.DbCommand.Parameters.Cast<DbParameter>().Select(p => p.ParameterName)
            .Should().Equal("norm_p3");
        singlePlan.SqlStmt.Should().Contain("@norm_p3");

        var distinctCommand = CapturedCommand(ctx, Distinct());
        var distinct = (DbPreparedQueryCommand<int>)ctx.GetPreparedQueryCommand(
            distinctCommand, false, true, CancellationToken.None);
        distinctCommand.Prep!.Analysis!.Captures.Should().BeEmpty();
        distinct.DbCommand.Parameters.Cast<DbParameter>().Select(p => p.ParameterName)
            .Should().Equal("norm_p3", "norm_p4");
    }

    [Fact]
    public void PurePositionalDuplicateIndex_ShouldEmitOneParameterPerOccurrence()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        static Expression<Func<BinderEntity, bool>> Duplicate()
            => x => x.Id > SqlFunctions.Parameter<int>(3) && x.Id < SqlFunctions.Parameter<int>(3);

        var command = CapturedCommand(ctx, Duplicate());
        var prepared = ctx.GetPreparedQueryCommand(command, false, true, CancellationToken.None);

        prepared.Should().BeOfType<DbPreparedQueryCommand<int>>(
            "a pure positional form has no capture slots to bind through a bound invocation");
        command.Prep!.Analysis!.Captures.Should().BeEmpty(
            "a duplicated author index still occupies no capture slot");
        var plan = (DbPreparedQueryCommand<int>)prepared;
        plan.DbCommand.Parameters.Cast<DbParameter>().Select(p => p.ParameterName)
            .Should().Equal(["norm_p3", "norm_p3"],
                "each occurrence of the duplicated index emits its own positional parameter");
        plan.SqlStmt!.Split("@norm_p3").Should().HaveCount(3,
            "the placeholder appears once per occurrence in the SQL text");
    }

    [Fact]
    public void FoldedSetOperationSameIdentityDifferentHolders_ShouldBindDistinctValues()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        // Both operands come from the same lambda site, so their capture slots have equal
        // Name+ClosureType+Path; the holders behind them are different instances.
        static Expression<Func<BinderEntity, bool>> Condition(CountingHolder holder)
            => x => x.Id > holder.Value;

        var left = new CountingHolder { Value = 1 };
        var right = new CountingHolder { Value = 10 };
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, Condition(left)).Except(CapturedCommand(ctx, Condition(right))),
            false, true, CancellationToken.None);
        first.Values.Should().Equal([1, 10],
            "folded captures with equal identity but different live holders must not merge into one parameter");

        var left2 = new CountingHolder { Value = 2 };
        var right2 = new CountingHolder { Value = 20 };
        var secondCommand = CapturedCommand(ctx, Condition(left2)).Except(CapturedCommand(ctx, Condition(right2)));
        var second = ctx.GetPreparedQueryCommand(secondCommand, false, true, CancellationToken.None);
        var secondBound = second as BoundQueryInvocation<int>;
        secondBound.Should().NotBeNull("the folded form rebinds through its slots on re-preparation");
        secondBound!.Values.Should().Equal([2, 20]);
        left2.Reads.Should().Be(1);
        right2.Reads.Should().Be(1);
    }

    [Fact]
    public void FoldedSetOperationDifferentOwners_ShouldBindDistinctValues()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        static Expression<Func<BinderEntity, bool>> LeftCondition(CountingHolder a)
            => x => x.Id > a.Value;

        static Expression<Func<BinderEntity, bool>> RightCondition(CountingHolder b)
            => x => x.Id > b.Value;

        var a1 = new CountingHolder { Value = 3 };
        var b1 = new CountingHolder { Value = 30 };
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, LeftCondition(a1)).Except(CapturedCommand(ctx, RightCondition(b1))),
            false, true, CancellationToken.None);
        first.Values.Should().Equal([3, 30]);

        var a2 = new CountingHolder { Value = 4 };
        var b2 = new CountingHolder { Value = 40 };
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, LeftCondition(a2)).Except(CapturedCommand(ctx, RightCondition(b2))),
            false, true, CancellationToken.None);
        second.Values.Should().Equal([4, 40],
            "different owners in folded operands keep separate parameters");
        a2.Reads.Should().Be(1);
        b2.Reads.Should().Be(1);
    }

    [Fact]
    public void CapturedCollection_ShouldOccupyOneSlot()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        var firstCommand = CapturedCommand(ctx, CapturedListCondition([3, 1, 4]));
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            firstCommand, false, true, CancellationToken.None);
        first.Values.Should().Equal([3, 1, 4]);

        var analysis = firstCommand.Prep!.Analysis!;
        analysis.Captures.Length.Should().Be(1, "the whole collection is one capture slot");
        analysis.Captures[0].ValueType.Should().Be(typeof(int[]));
    }

    // #559 B-02 B02-BINDER-REJECT: a true planner hit whose published binder rejects the
    // invocation (here: a binder built for a two-capture shape installed on a one-capture
    // plan, so handle counts disagree) surfaces contractually — no silent execution-local
    // re-preparation. Public fluent constructions reach hit-bind or a new-variant miss
    // instead (see Sqlite559ContractTests); this cell pins the reject mechanics at the
    // planner boundary. The tampered binder is an internal inconsistency, not a correct
    // user input: on the pre-B-02 route the same state silently re-prepared.
    [Fact]
    public void BinderRejectOnHit_ThrowsWithoutRepreparation()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        static Expression<Func<BinderEntity, bool>> TwoCaptureCondition(CountingHolder lo, CountingHolder hi)
            => x => x.Id > lo.Value && x.Id < hi.Value;

        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, CapturedCondition(new CountingHolder { Value = 1 })), false, true, CancellationToken.None);
        var plan1 = BoundQueryInvocation<int>.GetPlan(first)!;
        plan1.ParamBinder.Should().NotBeNull("publication builds the binder (#559 B-02)");

        var two = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, TwoCaptureCondition(new CountingHolder { Value = 1 }, new CountingHolder { Value = 9 })),
            false, true, CancellationToken.None);
        var plan2 = BoundQueryInvocation<int>.GetPlan(two)!;
        plan2.ParamBinder.Should().NotBeNull("the two-capture plan publishes its binder");

        plan1.SetParamBinder(plan2.ParamBinder);

        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();
        var builds0 = RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds;

        FluentActions.Invoking(() => ctx.GetPreparedQueryCommand(
                CapturedCommand(ctx, CapturedCondition(new CountingHolder { Value = 2 })), false, true, CancellationToken.None))
            .Should().Throw<InvalidOperationException>(
                "a binder reject on a verified hit is contractual, not a silent re-preparation cue");

        QueryPlanner.PreparedSlotRejects.Should().Be(1, "the reject is counted exactly once");
        InvocationSlotBinder.BindRejected.Should().Be(1);
        (RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds - builds0)
            .Should().Be(0, "no second preparation pass runs after the reject");
    }
}
