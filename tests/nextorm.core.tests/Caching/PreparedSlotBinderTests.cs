using System.Linq.Expressions;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Core.Tests;

/// <summary>
/// Phase-3c coverage: the normal route's prepared IR key publishes the same capture slots the raw
/// shape does, and a verified prepared hit binds the current closure values from the probe handles
/// instead of the guarded refresh recipe.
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
    public void PreparedIrHit_ShouldBindFreshClosureFromTheProbeHandles()
    {
        using var ctx = new ParamRefreshRecipeTests.RecipeTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();
        ParamRefreshRecipe.ResetCounters();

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
            "the prepared-IR hit binds from the probe handles");
        QueryPlanner.PreparedSlotRejects.Should().Be(0);
        QueryPlanner.FallbackRefreshes.Should().Be(0, "the hit did not fall back to ExtractParams");
        InvocationSlotBinder.BindHits.Should().Be(1);
        ParamRefreshRecipe.FastBindHits.Should().Be(1,
            "the slot binder counts as the fast compiled-reader path");
    }

    [Fact]
    public void PreparedIrHit_ShouldBindCapturedAndStableParametersTogether()
    {
        using var ctx = new ParamRefreshRecipeTests.RecipeTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();
        ParamRefreshRecipe.ResetCounters();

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
        QueryPlanner.FallbackRefreshes.Should().Be(0, "a stable parameter no longer forces the recipe fallback");
        InvocationSlotBinder.BindHits.Should().Be(1);
    }

    [Fact]
    public void PreparedIrHit_ShouldLeaveRuntimePlaceholdersForTheInvocation()
    {
        using var ctx = new ParamRefreshRecipeTests.RecipeTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();
        ParamRefreshRecipe.ResetCounters();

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
        QueryPlanner.FallbackRefreshes.Should().Be(0, "a runtime placeholder no longer forces the recipe fallback");
    }

    [Fact]
    public void PreparedIrHit_ShouldRebindNullFromTheProbeHandles()
    {
        using var ctx = new ParamRefreshRecipeTests.RecipeTestContext();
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
    public void SharedAnyWrapper_ShouldBindTheReferencedCaptureFromTheProbeHandles()
    {
        using var ctx = new ParamRefreshRecipeTests.RecipeTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        QueryPlanner.ResetCounters();
        ParamRefreshRecipe.ResetCounters();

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
        second.Values.Should().Equal([2], "the referenced query's capture is read through its probe slot");
        secondHolder.Reads.Should().Be(1);
        QueryPlanner.PreparedSlotBinds.Should().Be(1,
            "the shared Any wrapper is outside the raw route and binds through the prepared key");
        QueryPlanner.FallbackRefreshes.Should().Be(0);
    }

    [Fact]
    public void PreparedIrHit_ShouldExpandTheCapturedScalarListIntoItsPositions()
    {
        using var ctx = new ParamRefreshRecipeTests.RecipeTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();
        ParamRefreshRecipe.ResetCounters();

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
        QueryPlanner.FallbackRefreshes.Should().Be(0, "the value list no longer falls back to ExtractParams");
        InvocationSlotBinder.BindHits.Should().Be(1);
        ParamRefreshRecipe.FastBindHits.Should().Be(1);
    }

    [Fact]
    public void PreparedIrHit_ShouldExpandTheCapturedLookupIntoKeyValuePairs()
    {
        using var ctx = new ParamRefreshRecipeTests.RecipeTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();
        ParamRefreshRecipe.ResetCounters();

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
        QueryPlanner.FallbackRefreshes.Should().Be(0);
        InvocationSlotBinder.BindHits.Should().Be(1);
    }

    [Fact]
    public void PreparedIrHit_ShouldBindRepeatedCaptureOccurrencesFromOneGroup()
    {
        using var ctx = new ParamRefreshRecipeTests.RecipeTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();
        ParamRefreshRecipe.ResetCounters();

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
        QueryPlanner.FallbackRefreshes.Should().Be(0);
        InvocationSlotBinder.BindHits.Should().Be(1);
    }

    [Fact]
    public void MemoizedPreparedHit_ShouldReprobeAndBindFromTheFreshHandles()
    {
        using var ctx = new ParamRefreshRecipeTests.RecipeTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        var holder = new CountingHolder { Value = 4 };
        var command = CapturedCommand(ctx, CapturedCondition(holder));

        QueryPlanner.ResetCounters();
        ParamRefreshRecipe.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            command, false, true, CancellationToken.None);
        first.Values.Should().Equal([4]);

        holder.Value = 5;
        holder.Reads = 0;
        QueryPlanner.ResetCounters();
        ParamRefreshRecipe.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        // The same command matches its memoized plan key by reference. The released handle generation
        // cannot feed the bind, so the hit re-probes the (unchanged) prepared command before binding.
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            command, false, true, CancellationToken.None);

        ReferenceEquals(BoundQueryInvocation<int>.GetPlan(first), BoundQueryInvocation<int>.GetPlan(second))
            .Should().BeTrue("the same command reuses its plan by reference");
        second.Values.Should().Equal([5]);
        holder.Reads.Should().Be(1, "the slot binder evaluates the current closure exactly once");
        QueryPlanner.PreparedSlotBinds.Should().Be(1,
            "the memoized hit re-probes and binds through the slot binder");
        QueryPlanner.PreparedSlotRejects.Should().Be(0);
        InvocationSlotBinder.BindHits.Should().Be(1);
        ParamRefreshRecipe.FastBindHits.Should().Be(1);
        QueryPlanner.FallbackRefreshes.Should().Be(0);
    }

    [Fact]
    public void ProbeHandles_ShouldBelongToTheProbeUntilReleased()
    {
        using var ctx = new ParamRefreshRecipeTests.RecipeTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        var holder = new CountingHolder { Value = 7 };
        var command = CapturedCommand(ctx, CapturedCondition(holder));
        command.PrepareCommand(false, CancellationToken.None);

        var captures = QueryCommand.PreparedShape.Capture(command, recordCaptures: true)!.Captures!;
        var plan = new QueryPlan(command, null);
        plan.TryGetProbeHandles(1, out var handles).Should().BeTrue(
            "the plan stores the generation of its own probe");
        handles.Length.Should().Be(1);
        captures[0].ClosureType.IsInstanceOfType(handles[0]).Should().BeTrue(
            "the handle is the live display-class receiver of the capture slot");

        QueryCommand.PreparedShape.ReleaseProbeHandles();
        plan.TryGetProbeHandles(1, out _).Should().BeFalse(
            "a released probe must not feed a later hit");
    }

    [Fact]
    public void ProbeHandles_ShouldNotCrossThreads()
    {
        using var ctx = new ParamRefreshRecipeTests.RecipeTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        var holder = new CountingHolder { Value = 3 };
        var command = CapturedCommand(ctx, CapturedCondition(holder));
        command.PrepareCommand(false, CancellationToken.None);

        var plan = new QueryPlan(command, null);
        plan.TryGetProbeHandles(1, out _).Should().BeTrue();

        var otherThreadMatched = true;
        var other = new Thread(() => otherThreadMatched = plan.TryGetProbeHandles(1, out _));
        other.Start();
        other.Join();
        otherThreadMatched.Should().BeFalse("another thread's probe buffer never feeds this plan");
        QueryCommand.PreparedShape.ReleaseProbeHandles();
    }
}
