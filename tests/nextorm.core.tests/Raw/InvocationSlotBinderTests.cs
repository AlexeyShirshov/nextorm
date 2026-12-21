using System.Data.Common;
using System.Linq.Expressions;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Core.Tests;

/// <summary>
/// Phase-2c coverage: the raw capture walk records the publication capture slots and the live
/// invocation handles, and a verified raw hit binds the values from those slots instead of walking the
/// staged prepared expressions.
/// </summary>
[Collection("Query cache controls")]
public class InvocationSlotBinderTests
{
    private sealed class BinderEntity
    {
        public int Id { get; set; }
    }

    private sealed class NestedHolder
    {
        public ValueHolder Probe { get; } = new();
    }

    private sealed class ValueHolder
    {
        public int Value;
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

    private static QueryCommand<int> CapturedCommand(IDataContext ctx, Expression<Func<BinderEntity, bool>> condition)
        => ctx.CreateCommand<int>(new QueryDefinition
        {
            SrcType = typeof(BinderEntity),
            Exp = (Expression<Func<BinderEntity, int>>)(x => x.Id),
            Condition = condition,
        });

    [Fact]
    public void CaptureSlots_ShouldRecordTheFullClosurePathAndParameterName()
    {
        using var ctx = new NextORM.Core.Tests.BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        var holder = new NestedHolder();
        Expression<Func<BinderEntity, bool>> condition = x => x.Id > holder.Probe.Value;
        var shape = QueryCommand.CaptureRawShape(CapturedCommand(ctx, condition));

        shape.Should().NotBeNull("a plain captured predicate has a publishable raw shape");
        shape!.Captures.Should().ContainSingle();
        var capture = shape.Captures![0];
        capture.Name.Should().Be(nameof(ValueHolder.Value),
            "the compiled parameter is named after the outermost captured member");
        capture.Path.Should().HaveCount(3);
        capture.Path[0].DeclaringType.Should().Be(capture.ClosureType,
            "the path starts at the display-class field that holds the captured object");
        capture.Path[^2].Name.Should().Be(nameof(NestedHolder.Probe));
        capture.Path[^1].Name.Should().Be(nameof(ValueHolder.Value),
            "the reader must walk the captured object chain from the closure to the value");
        capture.ValueType.Should().Be(typeof(int));
        capture.ClosureType.Should().Be(shape.Handles![0]!.GetType(),
            "the slot records the display-class type of the live handle");
    }

    [Fact]
    public void Probe_ShouldCarryLiveHandlesWithoutMaterializingCaptures()
    {
        using var ctx = new NextORM.Core.Tests.BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        var holder = new ValueHolder { Value = 3 };
        Expression<Func<BinderEntity, bool>> condition = x => x.Id > holder.Value;
        var shape = QueryCommand.CaptureRawShapeForProbe(CapturedCommand(ctx, condition));

        shape.Should().NotBeNull();
        shape!.Tokens.Should().BeNull("the warm probe must not allocate a token array");
        shape.Handles.Should().ContainSingle("the probe captures the live closure handle");
        shape.Closures.Should().ContainSingle("the probe still carries the identity partition");
        shape.Captures.Should().BeNull("capture slots are a publication artefact");
        ReferenceEquals(shape.Handles![0], shape.Closures![0]).Should().BeFalse(
            "the identity token is never the caller closure");
    }

    [Fact]
    public void NestedProbe_ShouldKeepEachReceiverLocalToItsOperand()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        static Expression<Func<BinderEntity, bool>> Predicate(int bound) => x => x.Id > bound;
        var left = Predicate(1);
        var right = Predicate(5);
        QueryCommand<int> Build(Expression<Func<BinderEntity, bool>> other)
            => CapturedCommand(ctx, left).Except(CapturedCommand(ctx, other));

        var stored = QueryCommand.CaptureRawShape(Build(right))!;
        var probe = QueryCommand.CaptureRawShapeForProbe(Build(right))!;
        probe.Fingerprint.Should().Be(stored.Fingerprint);
        probe.MatchesStored(stored).Should().BeTrue();
        probe.Handles.Should().ContainSingle();
        probe.Union!.Handles.Should().ContainSingle();
        probe.Handles![0].Should().BeSameAs(stored.Handles![0]);
        probe.Union.Handles![0].Should().BeSameAs(stored.Union!.Handles![0]);
        probe.Union.Handles[0].Should().NotBeSameAs(probe.Handles[0]);

        var different = QueryCommand.CaptureRawShapeForProbe(Build(Predicate(5)))!;
        different.MatchesStored(stored).Should().BeFalse();
        probe.MatchesStored(stored).Should().BeTrue("a superseded probe can replay its own identities");
    }

    [Fact]
    public void NestedProbe_ShouldRejectCapturedCommandsInTheRightOperand()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        var other = CapturedCommand(ctx, x => x.Id > 1);
        var command = CapturedCommand(ctx, x => x.Id > 0)
            .Except(CapturedCommand(ctx, x => other != null && x.Id < 5));

        QueryCommand.CaptureRawShapeForProbe(command).Should().BeNull();
    }

    [Fact]
    public void RawHit_ShouldBindTheCurrentValueFromTheAnalysisHandle()
    {
        using var ctx = new NextORM.Core.Tests.BinderTestContext();
        var entity = ctx.From<BinderEntity>();
        _ = entity;
        ctx.PurgeQueryCache();

        // One condition instance (one display class) reused by both commands: the raw shape matches,
        // while the captured value changes between the invocations.
        var holder = new CountingHolder { Value = 1 };
        Expression<Func<BinderEntity, bool>> condition = x => x.Id > holder.Value;

        var binderHits = InvocationSlotBinder.BindHits;
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, condition), false, true, CancellationToken.None);
        first.Values.Should().Equal([1]);

        holder.Value = 2;
        holder.Reads = 0;
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, condition), false, true, CancellationToken.None);

        ReferenceEquals(BoundQueryInvocation<int>.GetPlan(first), BoundQueryInvocation<int>.GetPlan(second))
            .Should().BeTrue("the captured value is not part of the plan key");
        second.Values.Should().Equal([2], "the hit binds the current value from the captured closure");
        holder.Reads.Should().Be(1, "the captured member is evaluated exactly once");
        InvocationSlotBinder.BindHits.Should().Be(binderHits + 1,
            "the verified raw hit binds from the analysis handles");
        InvocationSlotBinder.BindHits.Should().Be(binderHits + 1,
            "the raw binder counts as the fast compiled-reader path, not a full refresh");
    }

    // ---- #539 B2 pinning: raw surface (form 1 RawShape, form 6 RawSqlOverride) ----

    private sealed class TwoPathCountingHolder
    {
        public CountingHolder First { get; } = new();
        public CountingHolder Second { get; } = new();
    }

    private sealed class RawParamsFlat
    {
        public int Zebra { get; set; }
        public int Alpha { get; set; }
        public int Middle { get; set; }
    }

    private class RawParamsBase
    {
        public int Zebra { get; set; }
        public int Alpha { get; set; }
    }

    private sealed class RawParamsDerived : RawParamsBase
    {
        public int Middle { get; set; }
    }

    private sealed class RawParamsDerivedHide : RawParamsBase
    {
        public new int Zebra { get; set; }
        public int Middle { get; set; }
    }

    [Fact]
    public void RawShape_TwoPathsToSameLeaf_ShouldRecordDistinctFullPaths()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        var holder = new TwoPathCountingHolder();
        Expression<Func<BinderEntity, bool>> condition
            = x => x.Id > holder.First.Value && x.Id < holder.Second.Value;
        var shape = QueryCommand.CaptureRawShape(CapturedCommand(ctx, condition));

        shape.Should().NotBeNull("a plain captured predicate has a publishable raw shape");
        shape!.Captures.Should().HaveCount(2);
        shape.Captures![0].Name.Should().Be(nameof(ValueHolder.Value));
        shape.Captures[1].Name.Should().Be(nameof(ValueHolder.Value));
        shape.Captures[0].Path.Select(m => m.Name).Should().Equal("holder", "First", "Value");
        shape.Captures[1].Path.Select(m => m.Name).Should().Equal("holder", "Second", "Value");
        shape.Captures[0].ClosureType.Should().Be(shape.Captures[1].ClosureType,
            "one closure carries both paths; the full path, not the leaf name, separates them");
    }

    [Fact]
    public void RawHit_OneLocalTwoPaths_ShouldBindCurrentValuesDistinctly()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<BinderEntity>();
        ctx.PurgeQueryCache();

        var holder = new TwoPathCountingHolder();
        holder.First.Value = 5;
        holder.Second.Value = 50;
        Expression<Func<BinderEntity, bool>> condition
            = x => x.Id > holder.First.Value && x.Id < holder.Second.Value;

        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, condition), false, true, CancellationToken.None);
        first.Values.Should().Equal([5, 50]);

        holder.First.Value = 6;
        holder.Second.Value = 60;
        holder.First.Reads = 0;
        holder.Second.Reads = 0;
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, condition), false, true, CancellationToken.None);

        second.Values.Should().Equal([6, 60],
            "on the raw surface two paths to one leaf name bind to their own parameter positions");
        holder.First.Reads.Should().Be(1);
        holder.Second.Reads.Should().Be(1);
    }

    [Fact]
    public void RawSqlOverrideFlatPoco_ShouldKeepDeclarationOrder()
    {
        var raw = new RawSqlOverride("SELECT @Zebra,@Alpha,@Middle",
            new RawParamsFlat { Zebra = 1, Alpha = 2, Middle = 3 });

        raw.ParameterNames.ToArray().Should().Equal(["Zebra", "Alpha", "Middle"],
            "a flat POCO lists its public properties in reflection order");
        raw.MakeParams().Select(p => p.Value).Should().Equal(1, 2, 3);
    }

    [Fact]
    public void RawSqlOverrideInheritedPoco_ShouldListDerivedThenBaseWithoutDuplicates()
    {
        var raw = new RawSqlOverride("SELECT @Zebra,@Alpha,@Middle",
            new RawParamsDerived { Zebra = 1, Alpha = 2, Middle = 3 });

        raw.ParameterNames.ToArray().Should().Equal(["Middle", "Zebra", "Alpha"],
            "inherited public properties follow the derived ones in reflection order");
        raw.ParameterNames.ToArray().Should().OnlyHaveUniqueItems(
            "each inherited property contributes exactly one parameter name");
        raw.MakeParams().Select(p => p.Value).Should().Equal(3, 1, 2);
        raw.ReadValues().Should().Equal([3, 1, 2]);
    }

    [Fact]
    public void RawSqlOverrideHiddenMember_ShouldKeepMostDerivedWithoutDuplicate()
    {
        var poco = new RawParamsDerivedHide { Middle = 30, Alpha = 20 };
        poco.Zebra = 222;
        ((RawParamsBase)poco).Zebra = 111;

        var raw = new RawSqlOverride("SELECT @Zebra,@Alpha,@Middle", poco);

        raw.ParameterNames.ToArray().Should().Equal("Zebra", "Middle", "Alpha");
        raw.ParameterNames.ToArray().Should().OnlyHaveUniqueItems(
            "a hidden base member contributes no second parameter of the same name");
        raw.MakeParams().Select(p => p.Value).Should().Equal([222, 30, 20],
            "the hiding derived member is the one that binds");
        raw.ReadValues().Should().Equal([222, 30, 20]);
    }
}
