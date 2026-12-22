using System.Data.Common;
using System.Linq.Expressions;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Core.Tests;

/// <summary>
/// #547 (IR/F1): exact equality — hash selects only the bucket; Matches/Equals compare the full
/// IR structure (operations, operands, nested IR, binding/result schema, provider). OBSERVED
/// lines carry the deciding facts (Matches/Equals/hit outcomes) into the log tail.
/// </summary>
[Collection("Query cache controls")]
public sealed class ExactEqualityTests
{
    private sealed class Scale10Converter : ValueConverter<int, int>
    {
        public override int ConvertToProvider(int model) => model * 10;
        public override int ConvertFromProvider(int provider) => provider / 10;
    }

    private sealed class Scale100Converter : ValueConverter<int, int>
    {
        public override int ConvertToProvider(int model) => model * 100;
        public override int ConvertFromProvider(int provider) => provider / 100;
    }

    [SqlTable("conv_rows")]
    private sealed class ConvRowA
    {
        public int Id { get; set; }
        [ValueConverter(typeof(Scale10Converter))]
        public int Code { get; set; }
    }

    [SqlTable("conv_rows")]
    private sealed class ConvRowB
    {
        public int Id { get; set; }
        [ValueConverter(typeof(Scale100Converter))]
        public int Code { get; set; }
    }

    private sealed class ConvRowC
    {
        public int Id { get; set; }
        public int Code { get; set; }
    }

    private sealed class EqObj
    {
        public EqObj(int value) => Value = value;
        public override bool Equals(object? obj) => obj is EqObj other && other.Value == Value;
        public override int GetHashCode() => Value;
        public int Value { get; }
    }

    private static SqliteDataContext CreateSqlite()
        => new("Data Source=:memory:", new DataContextBuilder());

    private static void Observed(string fact) => Console.Out.WriteLine($"OBSERVED {fact}");

    private static PackedShapeTokens BuildPacked(params (RawShapeTokenKind Kind, object? Payload, long Bits)[] tokens)
    {
        var writer = ShapeTokenWriter.CreatePackedBuild();
        foreach (var (kind, payload, bits) in tokens)
            writer.Add(kind, payload, bits);
        return writer.ToPacked();
    }

    private static object?[] ParamValues(DbPreparedQueryCommand<int> plan)
        => plan.DbCommand.Parameters.Cast<DbParameter>().Select(p => p.Value).ToArray();

    [Fact]
    public void ConvMember_TwoEntityTypesWithDifferentConverters_DiscriminatedEndToEnd()
    {
        using var ctxA = CreateSqlite();
        using var ctxB = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctxA.PurgeQueryCache();

        var cmdA = (QueryCommand<int>)ctxA.From<ConvRowA>().Where(x => x.Code == 5).Select(x => x.Id);
        var cmdB = (QueryCommand<int>)ctxB.From<ConvRowB>().Where(x => x.Code == 5).Select(x => x.Id);
        cmdA.PrepareCommand(false, token);
        cmdB.PrepareCommand(false, token);
        var shapeA = cmdA.Prep!.Analysis!.Shape!;
        var shapeB = cmdB.Prep!.Analysis!.Shape!;
        var matches = shapeA.Matches(shapeB);

        var preparedA = ctxA.GetPreparedQueryCommand(
            (QueryCommand<int>)ctxA.From<ConvRowA>().Where(x => x.Code == 5).Select(x => x.Id), false, true, token);
        var planA = BoundQueryInvocation<int>.GetPlan(preparedA)!;
        var preparedB = ctxB.GetPreparedQueryCommand(
            (QueryCommand<int>)ctxB.From<ConvRowB>().Where(x => x.Code == 5).Select(x => x.Id), false, true, token);
        var planB = BoundQueryInvocation<int>.GetPlan(preparedB)!;

        matches.Should().BeFalse("different entity types (and their member converters) are different packed forms");
        planB.Should().NotBeSameAs(planA, "the store never serves the other converter's plan here");
        ParamValues((DbPreparedQueryCommand<int>)planA).Should().Contain(50, "scale10 converts 5 to 50");
        ParamValues((DbPreparedQueryCommand<int>)planB).Should().Contain(500, "scale100 converts 5 to 500");
        Observed($"conv-member-types matches={matches} fpEqual={shapeA.Fingerprint == shapeB.Fingerprint} samePlan={ReferenceEquals(planA, planB)} paramsA={string.Join(",", ParamValues((DbPreparedQueryCommand<int>)planA))} paramsB={string.Join(",", ParamValues((DbPreparedQueryCommand<int>)planB))}");
    }

    [Fact]
    public void ConvMember_SameTypeSecondContextFluentConfigIgnored_SharesConsistently()
    {
        using var ctxA = CreateSqlite();
        using var ctxB = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctxA.PurgeQueryCache();

        var scale10 = new Scale10Converter();
        var fluentA = ctxA.From<ConvRowC>(cfg => cfg.Property(x => x.Code).HasConversion(scale10))
            .Where(x => x.Code == 5).Select(x => x.Id);
        var preparedA = ctxA.GetPreparedQueryCommand((QueryCommand<int>)fluentA, false, true, token);
        var planA = BoundQueryInvocation<int>.GetPlan(preparedA)!;

        // Metadata is process-wide per (type, variant): the second fluent configuration is
        // ignored, so ctxB's effective converter is the same registered scale10 instance.
        var fluentB = ctxB.From<ConvRowC>(cfg => cfg.Property(x => x.Code).HasConversion(new Scale100Converter()))
            .Where(x => x.Code == 5).Select(x => x.Id);
        var preparedB = ctxB.GetPreparedQueryCommand((QueryCommand<int>)fluentB, false, true, token);
        var planB = BoundQueryInvocation<int>.GetPlan(preparedB)!;

        planB.Should().BeSameAs(planA, "same registered metadata means the shared plan carries the correct (only) converter");
        ParamValues((DbPreparedQueryCommand<int>)planB).Should().Contain(50);
        Observed($"conv-member-sametype samePlan={ReferenceEquals(planA, planB)} paramB={string.Join(",", ParamValues((DbPreparedQueryCommand<int>)planB))}");
    }

    [Fact]
    public void ConvProj_DifferentConverterInstancesSameFingerprint_MatchesFalse_StoreNotAlien()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var inst1 = new Scale10Converter();
        var inst2 = new Scale10Converter();

        QueryCommand<int> WithConverter(Scale10Converter converter)
        {
            var command = (QueryCommand<int>)ctx.From<ConvRowC>().Select(x => x.Code);
            command.PrepareCommand(false, token);
            command.SelectList![0].Converter = converter;
            command.InvalidatePlanKey();
            command.PrepareCommand(false, token);
            return command;
        }

        var cmd1 = WithConverter(inst1);
        var cmd2 = WithConverter(inst2);
        var cmd1Again = WithConverter(inst1);

        var shape1 = cmd1.Prep!.Analysis!.Shape!;
        var shape2 = cmd2.Prep!.Analysis!.Shape!;
        var shape1Again = cmd1Again.Prep!.Analysis!.Shape!;

        shape1.Fingerprint.Should().Be(shape2.Fingerprint, "EqualityReference contributes 0 to the fingerprint (same bucket by design)");
        shape1.Matches(shape2).Should().BeFalse("a different converter instance is a different binding schema");
        shape1.Matches(shape1Again).Should().BeTrue("the same converter instance is the same schema");

        var publishCmd = WithConverter(inst1);
        var plan1 = BoundQueryInvocation<int>.GetPlan(ctx.GetPreparedQueryCommand(publishCmd, false, true, token))!;
        var alienCmd = WithConverter(inst2);
        var plan2 = BoundQueryInvocation<int>.GetPlan(ctx.GetPreparedQueryCommand(alienCmd, false, true, token))!;
        plan2.Should().NotBeSameAs(plan1, "the store never serves the other converter instance's plan");
        Observed($"conv-proj fpEqual=true matchesDiffInstance={shape1.Matches(shape2)} matchesSameInstance={shape1.Matches(shape1Again)} samePlan={ReferenceEquals(plan1, plan2)}");
    }

    [Fact]
    public void CollStore_ForcedHashCoexists_RepeatHitOwnForm()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        QueryPlanStore.Clear();

        QueryCommand<int> BuildA()
            => (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 1).Select(x => x.Id);
        QueryCommand<int> BuildB()
            => (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 2).Select(x => x.Id);

        var cmdA = BuildA(); cmdA.PrepareCommand(false, token);
        var cmdA2 = BuildA(); cmdA2.PrepareCommand(false, token);
        var cmdB = BuildB(); cmdB.PrepareCommand(false, token);

        const int forcedHash = 0x547_547;
        var contextType = typeof(ExactEqualityTests);
        var holderA = new StubHolder();
        var holderB = new StubHolder();
        var planA = new QueryPlan(cmdA, null, forcedHash);
        var planA2 = new QueryPlan(cmdA2, null, forcedHash);
        var planB = new QueryPlan(cmdB, null, forcedHash);

        planA.Equals(planA2).Should().BeTrue();
        planA.Equals(planB).Should().BeFalse("same forced hash, different IR: hash chooses only the bucket");

        QueryPlanStore.Set(contextType, planA, holderA);
        QueryPlanStore.TryGet(contextType, planB, out var alienHolder, out _).Should().BeFalse("the alien form is not found under the forced hash");
        alienHolder.Should().BeNull();
        QueryPlanStore.Set(contextType, planB, holderB);
        QueryPlanStore.TryGet(contextType, planA2, out var foundA, out _).Should().BeTrue();
        foundA.Should().BeSameAs(holderA, "form A repeat hit finds its own plan");
        QueryPlanStore.TryGet(contextType, planB, out var foundB, out _).Should().BeTrue();
        foundB.Should().BeSameAs(holderB, "form B repeat hit finds its own plan");
        Observed($"coll-store equalsA={planA.Equals(planA2)} equalsB={planA.Equals(planB)} hitA={ReferenceEquals(foundA, holderA)} hitB={ReferenceEquals(foundB, holderB)}");
    }

    private sealed class StubHolder : IDbCommandHolder
    {
        public void ResetConnection(DbConnection conn, IDataContext dbContext) { }
        public void EvictConnection(DbConnection conn) { }
        public void OnCommandDisposed() { }
    }

    [Fact]
    public void TokPolarities_WriterLevel()
    {
        // Constant: structural equality.
        BuildPacked((RawShapeTokenKind.Constant, 5, 0)).Matches(BuildPacked((RawShapeTokenKind.Constant, 5, 0)))
            .Should().BeTrue("equal constants match");
        BuildPacked((RawShapeTokenKind.Constant, 5, 0)).Matches(BuildPacked((RawShapeTokenKind.Constant, 6, 0)))
            .Should().BeFalse("different constants do not match");
        BuildPacked((RawShapeTokenKind.Constant, new[] { 1, 2 }, 0)).Matches(BuildPacked((RawShapeTokenKind.Constant, new[] { 1, 2 }, 0)))
            .Should().BeTrue("constant arrays compare structurally");

        // Reference: identity only.
        var shared = new EqObj(7);
        BuildPacked((RawShapeTokenKind.Reference, shared, 0)).Matches(BuildPacked((RawShapeTokenKind.Reference, shared, 0)))
            .Should().BeTrue("the same reference matches");
        BuildPacked((RawShapeTokenKind.Reference, shared, 0)).Matches(BuildPacked((RawShapeTokenKind.Reference, new EqObj(7), 0)))
            .Should().BeFalse("an equal-but-distinct reference does not match");

        // TextIgnoreCase.
        BuildPacked((RawShapeTokenKind.TextIgnoreCase, "AbC", 0)).Matches(BuildPacked((RawShapeTokenKind.TextIgnoreCase, "aBc", 0)))
            .Should().BeTrue("ignore-case text matches case-insensitively");
        BuildPacked((RawShapeTokenKind.TextIgnoreCase, "AbC", 0)).Matches(BuildPacked((RawShapeTokenKind.TextIgnoreCase, "abD", 0)))
            .Should().BeFalse("different text does not match");

        // Default branch: Bits (node type) + payload.
        BuildPacked((RawShapeTokenKind.Node, typeof(int), (long)ExpressionType.Call))
            .Matches(BuildPacked((RawShapeTokenKind.Node, typeof(int), (long)ExpressionType.Add)))
            .Should().BeFalse("different node bits do not match");
        BuildPacked((RawShapeTokenKind.Node, typeof(int), (long)ExpressionType.Call))
            .Matches(BuildPacked((RawShapeTokenKind.Node, typeof(int), (long)ExpressionType.Call)))
            .Should().BeTrue("same bits and payload type match");

        // NeverEqual: never matches, even itself.
        var never = BuildPacked((RawShapeTokenKind.NeverEqual, null, 0));
        never.Matches(never).Should().BeFalse("NeverEqual never matches, even itself");

        // Descriptor: structural equality of both descriptors.
        BuildPacked((RawShapeTokenKind.Descriptor, new TestQueryComponentDescriptor("same", 7), 0))
            .Matches(BuildPacked((RawShapeTokenKind.Descriptor, new TestQueryComponentDescriptor("same", 7), 0)))
            .Should().BeTrue("structurally equal descriptors match");
        BuildPacked((RawShapeTokenKind.Descriptor, new TestQueryComponentDescriptor("same", 7), 0))
            .Matches(BuildPacked((RawShapeTokenKind.Descriptor, new TestQueryComponentDescriptor("diff", 7), 0)))
            .Should().BeFalse("differently-discriminated descriptors do not match");
        BuildPacked((RawShapeTokenKind.Descriptor, new TestQueryComponentDescriptor("same", 7), 0))
            .Matches(BuildPacked((RawShapeTokenKind.Node, new TestQueryComponentDescriptor("same", 7), 0)))
            .Should().BeFalse("a non-descriptor counterpart does not match");

        Observed("tok-polarities const/ref/text/default/never/desc all as asserted");
    }

    [Fact]
    public void AdoptDedup_WriterLevel_MatchesTrueCanAdoptFalse()
    {
        var stream1 = BuildPacked(
            (RawShapeTokenKind.Object, new EqObj(1), 0),
            (RawShapeTokenKind.Object, new EqObj(2), 0));
        var stream2 = BuildPacked(
            (RawShapeTokenKind.Object, new EqObj(1), 0),
            (RawShapeTokenKind.Object, new EqObj(2), 0));

        stream1.Matches(stream2).Should().BeTrue("payload Equals makes the streams equal");
        stream1.CanAdopt(stream2).Should().BeFalse("CanAdopt requires ReferenceEquals (or immutable constants): distinct instances cannot be adopted");
        Observed($"adopt-dedup matches={stream1.Matches(stream2)} canAdopt={stream1.CanAdopt(stream2)}");
    }

    [Fact]
    public void ChildNested_DifferingDescendantMatchesFalse_IdenticalTrue()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;

        QueryCommand<int> Union10()
        {
            var right = ctx.From<SimpleEntity>().Where(x => x.Id > 10).Select(x => x.Id);
            return (QueryCommand<int>)ctx.From<SimpleEntity>().Select(x => x.Id).Union(right);
        }
        QueryCommand<int> Union11()
        {
            var right = ctx.From<SimpleEntity>().Where(x => x.Id > 11).Select(x => x.Id);
            return (QueryCommand<int>)ctx.From<SimpleEntity>().Select(x => x.Id).Union(right);
        }

        var a = Union10(); a.PrepareCommand(false, token);
        var b = Union11(); b.PrepareCommand(false, token);
        var a2 = Union10(); a2.PrepareCommand(false, token);

        a.Prep!.Analysis!.Shape!.Matches(b.Prep!.Analysis!.Shape!).Should().BeFalse(
            "a differing nested child (any depth) makes the parent unequal under any bucket");
        a.Prep!.Analysis!.Shape!.Matches(a2.Prep!.Analysis!.Shape!).Should().BeTrue(
            "identical nested children match recursively");
        Observed($"child-nested differingChildMatches={a.Prep!.Analysis!.Shape!.Matches(b.Prep!.Analysis!.Shape!)} identicalMatches={a.Prep!.Analysis!.Shape!.Matches(a2.Prep!.Analysis!.Shape!)}");
    }

    [Fact]
    public void JoinApply_JoinTypesPairwiseDiscriminated()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;

        QueryCommand<int> Inner()
            => (QueryCommand<int>)ctx.From<SimpleEntity>().Join<SimpleEntity>((x, y) => x.Id == y.Id).Select(p => p.Item1.Id);
        QueryCommand<int> Left()
            => (QueryCommand<int>)ctx.From<SimpleEntity>().LeftJoin<SimpleEntity>((x, y) => x.Id == y.Id).Select(p => p.Item1.Id);
        QueryCommand<int> Right()
            => (QueryCommand<int>)ctx.From<SimpleEntity>().RightJoin<SimpleEntity>((x, y) => x.Id == y.Id).Select(p => p.Item1.Id);
        QueryCommand<int> Full()
            => (QueryCommand<int>)ctx.From<SimpleEntity>().FullJoin<SimpleEntity>((x, y) => x.Id == y.Id).Select(p => p.Item1.Id);
        QueryCommand<int> InnerOtherCond()
            => (QueryCommand<int>)ctx.From<SimpleEntity>().Join<SimpleEntity>((x, y) => x.Id == y.Id + 1).Select(p => p.Item1.Id);

        var forms = new (string Name, QueryCommand<int> Cmd)[]
        {
            ("inner", Inner()), ("left", Left()), ("right", Right()), ("full", Full()), ("inner-other-cond", InnerOtherCond()),
        };
        foreach (var (_, cmd) in forms)
            cmd.PrepareCommand(false, token);

        var results = new List<string>();
        for (var i = 0; i < forms.Length; i++)
        {
            for (var j = i + 1; j < forms.Length; j++)
            {
                var matches = forms[i].Cmd.Prep!.Analysis!.Shape!.Matches(forms[j].Cmd.Prep!.Analysis!.Shape!);
                matches.Should().BeFalse("{0} vs {1} must be discriminated", forms[i].Name, forms[j].Name);
                results.Add($"{forms[i].Name}~{forms[j].Name}={matches}");
            }
        }

        var innerAgain = Inner(); innerAgain.PrepareCommand(false, token);
        forms[0].Cmd.Prep!.Analysis!.Shape!.Matches(innerAgain.Prep!.Analysis!.Shape!).Should().BeTrue("same join form matches itself");
        Observed($"join-apply pairwiseFalse={forms.Length * (forms.Length - 1) / 2} sameTypeTrue=true pairs={string.Join(";", results)}");
    }

    [Fact]
    public void InSymbols_PairwiseDiscriminated_UnderAnyBucket()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        var captured = 10;
        var values = new[] { 1, 2, 3 };

        QueryCommand<int> PreparedInner()
        {
            var inner = ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => x.Id);
            inner.PrepareCommand(false, token);
            return inner;
        }

        var anyInner = PreparedInner();
        var allInner = PreparedInner();
        var existsInner = PreparedInner();

        var forms = new (string Name, QueryCommand<int> Cmd)[]
        {
            ("equality", (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id == captured).Select(x => x.Id)),
            ("in-list", (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => values.Contains(x.Id)).Select(x => x.Id)),
            ("any", (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id == SqlFunctions.Sql.any(anyInner)).Select(x => x.Id)),
            ("all", (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id == SqlFunctions.Sql.all(allInner)).Select(x => x.Id)),
            ("exists", (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => SqlFunctions.Sql.exists(existsInner)).Select(x => x.Id)),
        };
        foreach (var (_, cmd) in forms)
        {
            cmd.PrepareCommand(false, token);
            cmd.Prep!.Analysis!.Shape.Should().NotBeNull();
        }

        for (var i = 0; i < forms.Length; i++)
        {
            for (var j = i + 1; j < forms.Length; j++)
            {
                forms[i].Cmd.Prep!.Analysis!.Shape!.Matches(forms[j].Cmd.Prep!.Analysis!.Shape!)
                    .Should().BeFalse("{0} vs {1}", forms[i].Name, forms[j].Name);
            }
        }

        Observed($"in-symbols pairwiseFalse={forms.Length * (forms.Length - 1) / 2}");
    }

    [Fact]
    public void InForms_HasNullDiscriminatedUnderForcedHash()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;

        var values = new int?[] { 1, 2 };
        var valuesWithNull = new int?[] { 1, 2, null };

        var cmdA = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => values.Contains(x.Id)).Select(x => x.Id);
        var cmdB = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => valuesWithNull.Contains(x.Id)).Select(x => x.Id);
        cmdA.PrepareCommand(false, token);
        cmdB.PrepareCommand(false, token);

        const int forcedHash = 0x51A7_459;
        var planA = new QueryPlan(cmdA, null, forcedHash);
        var planB = new QueryPlan(cmdB, null, forcedHash);
        planA.GetHashCode().Should().Be(forcedHash);
        planA.Equals(planB).Should().BeFalse("hasNull is part of the value-list shape: different forms stay different under a forced bucket");
        Observed($"in-forms hasNullEquals={planA.Equals(planB)} hash={planA.GetHashCode()}");
    }

    [Fact]
    public void InEqualValues_Captured10vs11_EqualFormsOwnValues()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var threshold = 10;
        var cmd10 = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);
        cmd10.PrepareCommand(false, token);
        threshold = 11;
        var cmd11 = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);
        cmd11.PrepareCommand(false, token);
        cmd10.Prep!.Analysis!.Shape!.Matches(cmd11.Prep!.Analysis!.Shape!)
            .Should().BeTrue("captured values are not part of form equality");

        threshold = 10;
        var first = ctx.GetPreparedQueryCommand(
            (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id), false, true, token);
        threshold = 11;
        var second = ctx.GetPreparedQueryCommand(
            (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id), false, true, token);
        BoundQueryInvocation<int>.GetPlan(second).Should().BeSameAs(BoundQueryInvocation<int>.GetPlan(first),
            "equal forms share the plan with per-call rebind");
        var values = ((BoundQueryInvocation<int>)second).Values;
        values.Should().Equal([11]);
        Observed($"in-equalvalues matches=true samePlan=true secondValues={string.Join(",", values!)}");
    }

    [Fact]
    public void ProvBuckets_DifferentContextTypes_DoNotShare()
    {
        using var sqlite = CreateSqlite();
        using var postgres = new PostgresDataContext(
            "Host=localhost;Database=nextorm;Username=nextorm;Password=nextorm", new DataContextBuilder());
        var token = TestContext.Current.CancellationToken;
        sqlite.PurgeQueryCache();

        var planSqlite = BoundQueryInvocation<int>.GetPlan(sqlite.GetPreparedQueryCommand(
            (QueryCommand<int>)sqlite.From<SimpleEntity>().Where(x => x.Id > 1).Select(x => x.Id), false, true, token));
        var planPg = BoundQueryInvocation<int>.GetPlan(postgres.GetPreparedQueryCommand(
            (QueryCommand<int>)postgres.From<SimpleEntity>().Where(x => x.Id > 1).Select(x => x.Id), false, true, token));

        planPg.Should().NotBeSameAs(planSqlite, "different context types live in different buckets");
        Observed($"prov-buckets samePlan={ReferenceEquals(planSqlite, planPg)}");
    }

    [Fact]
    public void ProvDialect_SameFormDifferentDialectToken_EqualsFalse()
    {
        using var sqlite = CreateSqlite();
        using var binder = new BinderTestContext();
        _ = binder.From<SlotEntityForDialect>();
        sqlite.PurgeQueryCache();

        var cmdSqlite = (QueryCommand<int>)sqlite.From<SimpleEntity>().Where(x => x.Id > 1).Select(x => x.Id);
        cmdSqlite.PrepareCommand(false, TestContext.Current.CancellationToken);
        var planSqlite = new QueryPlan(cmdSqlite, null, 777);

        var cmdBinder = binder.CreateCommand<int>(new QueryDefinition
        {
            SrcType = typeof(SlotEntityForDialect),
            Exp = (Expression<Func<SlotEntityForDialect, int>>)(x => x.Id),
            Condition = (Expression<Func<SlotEntityForDialect, bool>>)(x => x.Id > 1),
        });
        cmdBinder.PrepareCommand(false, TestContext.Current.CancellationToken);
        var planBinder = new QueryPlan(cmdBinder, null, 777);

        var shapeMatches = cmdSqlite.Prep!.Analysis!.Shape!.Matches(cmdBinder.Prep!.Analysis!.Shape!);
        var equals = planSqlite.Equals(planBinder);
        equals.Should().BeFalse("different dialect tokens discriminate at QueryPlan.Equals even under a forced bucket");
        Observed($"prov-dialect shapeMatches={shapeMatches} planEquals={equals} hashSame={planSqlite.GetHashCode() == planBinder.GetHashCode()}");
    }

    private sealed class SlotEntityForDialect
    {
        public int Id { get; set; }
    }

    [Fact]
    public void BindSchema_ResultTypeDiscriminated()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;

        var asInt = (QueryCommand<int>)ctx.From<SimpleEntity>().Select(x => x.Id);
        var asLong = (QueryCommand<long>)ctx.From<SimpleEntity>().Select(x => (long)x.Id);
        asInt.PrepareCommand(false, token);
        asLong.PrepareCommand(false, token);

        asInt.Prep!.Analysis!.Shape!.Matches(asLong.Prep!.Analysis!.Shape!)
            .Should().BeFalse("different result types are different binding/result schemas");
        Observed($"bind-schema resultTypeMatches={asInt.Prep!.Analysis!.Shape!.Matches(asLong.Prep!.Analysis!.Shape!)}");
    }

    [Fact]
    public void WeakOwnerNamed_SameListInstanceSecondCall_OutcomeMeasured()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var ids = new List<int> { 41, 42 };
        var first = ctx.GetPreparedQueryCommand(
            (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => ids.Contains(x.Id)).Select(x => x.Id), false, true, token);
        var firstPlan = BoundQueryInvocation<int>.GetPlan(first);

        var events = new List<QueryIrDiagnostics.Observation>();
        using (QueryIrDiagnostics.Observe(events.Add))
        {
            var secondCmd = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => ids.Contains(x.Id)).Select(x => x.Id);
            var second = ctx.GetPreparedQueryCommand(secondCmd, false, true, token);
            var secondPlan = BoundQueryInvocation<int>.GetPlan(second);
            var lookup = events.Count(e => e.Stage == QueryIrDiagnostics.Stage.PlanLookup && ReferenceEquals(e.Command, secondCmd));
            var publish = events.Count(e => e.Stage == QueryIrDiagnostics.Stage.PlanPublish && ReferenceEquals(e.Command, secondCmd));
            lookup.Should().Be(1, "the weak-owner cell is exactly one logical search");
            Observed($"weak-owner-named lookup={lookup} publish={publish} samePlan={ReferenceEquals(firstPlan, secondPlan)}");
        }
    }
}
