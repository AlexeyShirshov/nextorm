using FluentAssertions;
using NextORM.Sqlite;

namespace NextORM.Core.Tests;

/// <summary>
/// #543 (IR/D1): packed-program ownership — after the writer is returned and the same thread
/// prepares another form, a previously packed program (and its child references) must be unchanged.
/// Snapshots are taken through the packed stream's own cursor walk (kind/bits/payload identity +
/// fingerprint + count), never through the authored command afterwards.
/// </summary>
[Collection("Query cache controls")]
public sealed class PackedProgramOwnershipTests
{
    private static SqliteDataContext CreateSqliteContext()
        => new("Data Source=:memory:", new DataContextBuilder());

    private sealed record Snapshot(int Fingerprint, int Count, List<(RawShapeTokenKind Kind, long Bits, object? Payload)> Tokens);

    private static Snapshot TakeSnapshot(PackedShapeTokens packed)
    {
        var tokens = new List<(RawShapeTokenKind, long, object?)>();
        var cursor = new PackedShapeTokens.Cursor();
        for (var i = 0; i < packed.Count; i++)
        {
            var token = cursor.Next(packed);
            tokens.Add((token.Kind, token.Bits, token.Payload));
        }

        return new Snapshot(packed.Fingerprint, packed.Count, tokens);
    }

    private static void AssertSnapshotUnchanged(PackedShapeTokens packed, Snapshot snapshot)
    {
        packed.Fingerprint.Should().Be(snapshot.Fingerprint);
        packed.Count.Should().Be(snapshot.Count);
        var now = TakeSnapshot(packed);
        now.Tokens.Should().HaveCount(snapshot.Tokens.Count);
        for (var i = 0; i < snapshot.Tokens.Count; i++)
        {
            now.Tokens[i].Kind.Should().Be(snapshot.Tokens[i].Kind, $"token {i} kind survives the writer cycle");
            now.Tokens[i].Bits.Should().Be(snapshot.Tokens[i].Bits, $"token {i} bits survive the writer cycle");
            now.Tokens[i].Payload.Should().BeSameAs(snapshot.Tokens[i].Payload, $"token {i} payload reference survives the writer cycle");
        }
    }

    private sealed class MutablePayload
    {
        public int Value { get; set; }
    }

    [Fact]
    public void PayloadOwnership_ForCacheIsolatesArraySlotsButBorrowsObjectsAndLists()
    {
        var payload = new MutablePayload { Value = 1 };
        var list = new List<int> { 2 };
        var array = new object[] { payload, list, "initial" };
        var writer = ShapeTokenWriter.CreatePackedBuild();
        writer.AddObject(payload);
        writer.AddObject(list);
        writer.AddObject(array);
        var packed = writer.ToPacked();
        var cached = packed.ForCache(new QueryCommand.SqlKeyExpressionRewriter());
        var packedBefore = TakeSnapshot(packed);
        var cachedBefore = TakeSnapshot(cached);
        var cachedArray = (object[])cachedBefore.Tokens[2].Payload!;

        packedBefore.Tokens[0].Payload.Should().BeSameAs(payload);
        packedBefore.Tokens[1].Payload.Should().BeSameAs(list);
        packedBefore.Tokens[2].Payload.Should().BeSameAs(array);
        cachedBefore.Tokens[0].Payload.Should().BeSameAs(payload);
        cachedBefore.Tokens[1].Payload.Should().BeSameAs(list);
        cachedArray.Should().NotBeSameAs(array);
        cachedArray[0].Should().BeSameAs(payload);
        cachedArray[1].Should().BeSameAs(list);
        array[2].Should().Be("initial");
        cachedArray[2].Should().Be("initial");
        ((MutablePayload)packedBefore.Tokens[0].Payload!).Value.Should().Be(1);
        ((MutablePayload)cachedBefore.Tokens[0].Payload!).Value.Should().Be(1);
        ((List<int>)packedBefore.Tokens[1].Payload!).Should().Equal(2);
        ((List<int>)cachedBefore.Tokens[1].Payload!).Should().Equal(2);

        // Neither fixture is published or read concurrently. The direct write to the
        // derived clone is a test probe, not a permitted write to a published key.
        payload.Value = 3;
        list.Add(4);
        array[2] = "source";
        cachedArray[2].Should().Be("initial");
        cachedArray[2] = "derivative";
        array[2].Should().Be("source");
        ((MutablePayload)TakeSnapshot(packed).Tokens[0].Payload!).Value.Should().Be(3);
        ((MutablePayload)TakeSnapshot(cached).Tokens[0].Payload!).Value.Should().Be(3);
        ((List<int>)TakeSnapshot(packed).Tokens[1].Payload!).Should().Equal(2, 4);
        ((List<int>)TakeSnapshot(cached).Tokens[1].Payload!).Should().Equal(2, 4);
        ((MutablePayload)cachedArray[0]).Value.Should().Be(3);
        ((List<int>)cachedArray[1]).Should().Equal(2, 4);

        AssertSnapshotUnchanged(packed, packedBefore);
        AssertSnapshotUnchanged(cached, cachedBefore);
    }

    private static List<PackedShapeTokens> ChildPrograms(PackedShapeTokens packed)
        => TakeSnapshot(packed).Tokens
            .Select(t => t.Payload)
            .OfType<PackedShapeTokens>()
            .ToList();

    [Fact]
    public void MainScenario_FreshPrepare_OtherFormSameThread_PackedUnchanged()
    {
        using var ctx = CreateSqliteContext();
        var token = TestContext.Current.CancellationToken;

        var x = (QueryCommand<int>)ctx.From<SimpleEntity>()
            .Where(s => s.Id > 1)
            .Select(s => s.Id);
        x.PrepareCommand(false, token);
        var packedX = x.Prep!.Analysis!.Shape!;
        var snapshot = TakeSnapshot(packedX);

        // A different form on the same thread (the writer was returned after x's preparation).
        var y = (QueryCommand<int>)ctx.From<SimpleEntity>()
            .Where(s => s.Id < 100 && s.Id > 5)
            .OrderBy(s => s.Id)
            .Select(s => s.Id);
        y.PrepareCommand(false, token);

        AssertSnapshotUnchanged(packedX, snapshot);

        var xAgain = (QueryCommand<int>)ctx.From<SimpleEntity>()
            .Where(s => s.Id > 1)
            .Select(s => s.Id);
        xAgain.PrepareCommand(false, token);
        packedX.Matches(xAgain.Prep!.Analysis!.Shape!).Should().BeTrue(
            "the surviving packed program still matches a fresh packing of the same form");
    }

    [Fact]
    public void MainScenario_RebuildPath_OldPackedUnchanged()
    {
        using var ctx = CreateSqliteContext();
        var token = TestContext.Current.CancellationToken;
        var ids = new List<int> { 1 };

        var inner = ctx.From<SimpleEntity>().Where(s => ids.Contains(s.Id)).Select(s => new { s.Id });
        var parent = (QueryCommand<int>)ctx.From(inner).Select(t => t.Id);
        parent.PrepareCommand(false, token);
        var oldPacked = parent.Prep!.Analysis!.Shape!;
        var snapshot = TakeSnapshot(oldPacked);

        ids.Add(2);
        parent.RefreshInValuesShape();
        var rebuilt = parent.EnsureAnalysis();

        rebuilt.Shape.Should().NotBeSameAs(oldPacked);
        AssertSnapshotUnchanged(oldPacked, snapshot);
    }

    [Fact]
    public void CteDoublePack_BodyIdentityInShapeAndStable()
    {
        using var ctx = CreateSqliteContext();
        var token = TestContext.Current.CancellationToken;

        var body = ctx.From<SimpleEntity>().Where(s => s.Id > 1).Select(s => new { s.Id });
        var q = ctx.With("recent", body).From("recent").Select(t => t["id"].AsInt);
        var cmd = (QueryCommand<int>)q;
        cmd.PrepareCommand(false, token);
        var analysis = cmd.Prep!.Analysis!;
        var bodySnapshot = TakeSnapshot(analysis.Body!);
        var shapeSnapshot = TakeSnapshot(analysis.Shape!);

        ChildPrograms(analysis.Shape!).Should().Contain(
            child => ReferenceEquals(child, analysis.Body),
            "the Shape stream embeds the Body program itself as a child object reference");

        var other = (QueryCommand<int>)ctx.From<SimpleEntity>()
            .Where(s => s.Id < 50)
            .Select(s => s.Id);
        other.PrepareCommand(false, token);

        AssertSnapshotUnchanged(analysis.Body!, bodySnapshot);
        AssertSnapshotUnchanged(analysis.Shape!, shapeSnapshot);
    }

    [Fact]
    public void UnionChild_ReferenceStableAfterNextPreparation()
    {
        using var ctx = CreateSqliteContext();
        var token = TestContext.Current.CancellationToken;

        var right = ctx.From<SimpleEntity>().Where(s => s.Id > 10).Select(s => s.Id);
        var union = (QueryCommand<int>)ctx.From<SimpleEntity>().Select(s => s.Id).Union(right);
        union.PrepareCommand(false, token);
        var packed = union.Prep!.Analysis!.Shape!;
        var snapshot = TakeSnapshot(packed);
        var children = ChildPrograms(packed);

        children.Should().NotBeEmpty("the union operand is folded as a child object reference");

        var other = (QueryCommand<int>)ctx.From<SimpleEntity>()
            .Where(s => s.Id < 50 && s.Id > 3)
            .Select(s => s.Id);
        other.PrepareCommand(false, token);

        AssertSnapshotUnchanged(packed, snapshot);
        ChildPrograms(packed).Should().Equal(children,
            "the union child reference is the same object after the writer cycle");
    }

    [Fact]
    public void RecursiveRent_OuterWriterUntouchedByNestedRental()
    {
        using var _ = CreateSqliteContext();

        var outer = ShapeTokenWriter.RentAnalysis();
        try
        {
            outer.Add(RawShapeTokenKind.Node, typeof(int), (long)System.Linq.Expressions.ExpressionType.Call);
            outer.Add(RawShapeTokenKind.Scalar, 42L);

            var inner = ShapeTokenWriter.RentAnalysis();
            try
            {
                inner.Add(RawShapeTokenKind.Node, typeof(string), (long)System.Linq.Expressions.ExpressionType.Constant);
                inner.Add(RawShapeTokenKind.Scalar, 7L);
                var innerPacked = inner.ToPacked();
                innerPacked.Count.Should().Be(2);
            }
            finally
            {
                inner.ReturnAnalysis();
            }

            outer.Add(RawShapeTokenKind.Node, typeof(long), (long)System.Linq.Expressions.ExpressionType.MemberAccess);
            var outerPacked = outer.ToPacked();
            var snapshot = TakeSnapshot(outerPacked);

            // The pooled writer reused by the next rent builds a different stream without touching the first.
            var again = ShapeTokenWriter.RentAnalysis();
            try
            {
                again.Add(RawShapeTokenKind.Node, typeof(bool), (long)System.Linq.Expressions.ExpressionType.Negate);
                var againPacked = again.ToPacked();
                againPacked.Count.Should().Be(1);
            }
            finally
            {
                again.ReturnAnalysis();
            }

            AssertSnapshotUnchanged(outerPacked, snapshot);
            snapshot.Tokens.Select(t => t.Kind).Should().Equal(new[] { RawShapeTokenKind.Node, RawShapeTokenKind.Scalar, RawShapeTokenKind.Node });
        }
        finally
        {
            outer.ReturnAnalysis();
        }
    }

    [Fact]
    public void ForCache_DerivedMatchesOriginalAndPayloadArrayIsCloned()
    {
        using var ctx = CreateSqliteContext();
        var token = TestContext.Current.CancellationToken;

        // A payload array survives into the packed stream via a captured constant collection slot shape:
        // use a writer-built packed program with an array payload directly.
        var writer = ShapeTokenWriter.CreatePackedBuild();
        var payloadArray = new[] { 1, 2, 3 };
        writer.Add(RawShapeTokenKind.Node, typeof(int[]), (long)System.Linq.Expressions.ExpressionType.Constant);
        writer.AddObject(payloadArray);
        writer.Add(RawShapeTokenKind.Scalar, 5L);
        var packed = writer.ToPacked();

        var derived = packed.ForCache(new QueryCommand.SqlKeyExpressionRewriter());

        // The derivative shares the instruction streams but carries a cloned array payload, so
        // reference-based payload equality (Matches) is false by design; structure is preserved.
        packed.Fingerprint.Should().Be(derived.Fingerprint);
        packed.Count.Should().Be(derived.Count);
        TakeSnapshot(derived).Tokens.Select(t => t.Kind).Should().Equal(TakeSnapshot(packed).Tokens.Select(t => t.Kind));
        TakeSnapshot(derived).Tokens.Select(t => t.Bits).Should().Equal(TakeSnapshot(packed).Tokens.Select(t => t.Bits));

        var derivedPayloadArray = TakeSnapshot(derived).Tokens
            .Select(t => t.Payload)
            .OfType<int[]>()
            .Single();
        derivedPayloadArray.Should().NotBeSameAs(payloadArray,
            "ForCache clones array payloads instead of sharing them");

        payloadArray[0] = 99;
        derivedPayloadArray.Should().Equal(new[] { 1, 2, 3 });
    }

    [Fact]
    public void PayloadBoundary_MutablePayloadMutationIsVisibleByReference()
    {
        // Documented boundary (plan FU-543-1): packed payloads are references; mutating the
        // payload object after packing is visible through the packed stream. The packed
        // structure (kinds/ints/longs/payload indices and references) is unchanged.
        var writer = ShapeTokenWriter.CreatePackedBuild();
        var payload = new List<int> { 1 };
        writer.Add(RawShapeTokenKind.Node, typeof(List<int>), (long)System.Linq.Expressions.ExpressionType.Constant);
        writer.AddObject(payload);
        var packed = writer.ToPacked();
        var before = TakeSnapshot(packed);

        payload.Add(2);

        var now = TakeSnapshot(packed);
        now.Fingerprint.Should().Be(before.Fingerprint);
        now.Count.Should().Be(before.Count);
        now.Tokens.Select(t => t.Kind).Should().Equal(before.Tokens.Select(t => t.Kind));
        now.Tokens.Select(t => t.Bits).Should().Equal(before.Tokens.Select(t => t.Bits));
        ((List<int>)now.Tokens[1].Payload!).Should().Equal(new[] { 1, 2 });
    }

    [Fact]
    public void NestedChild_ReferenceStableAfterNextPreparation()
    {
        using var ctx = CreateSqliteContext();
        var token = TestContext.Current.CancellationToken;

        var inner = ctx.From<SimpleEntity>().Where(s => s.Id > 3).Select(s => new { s.Id });
        var parent = (QueryCommand<int>)ctx.From(inner).Select(t => t.Id);
        parent.PrepareCommand(false, token);
        var packed = parent.Prep!.Analysis!.Shape!;
        var snapshot = TakeSnapshot(packed);
        var children = ChildPrograms(packed);

        children.Should().NotBeEmpty("the nested operand is folded as a child object reference");

        var other = (QueryCommand<int>)ctx.From<SimpleEntity>()
            .Where(s => s.Id < 77 && s.Id > 2)
            .Select(s => s.Id);
        other.PrepareCommand(false, token);

        AssertSnapshotUnchanged(packed, snapshot);
        ChildPrograms(packed).Should().Equal(children,
            "the nested child reference is the same object after the writer cycle");
    }

    [Fact]
    public void JoinedChild_ReferenceStableAfterNextPreparation()
    {
        using var ctx = CreateSqliteContext();
        var token = TestContext.Current.CancellationToken;

        var right = ctx.From<SimpleEntity>().Where(s => s.Id > 20).Select(s => new { s.Id });
        var joined = (QueryCommand<int>)ctx.From<SimpleEntity>()
            .Join(right, (x, y) => x.Id == y.Id)
            .Select(p => p.Item1.Id);
        joined.PrepareCommand(false, token);
        var packed = joined.Prep!.Analysis!.Shape!;
        var snapshot = TakeSnapshot(packed);
        var children = ChildPrograms(packed);

        children.Should().NotBeEmpty("the joined operand is folded as a child object reference");

        var other = (QueryCommand<int>)ctx.From<SimpleEntity>()
            .Where(s => s.Id < 88)
            .Select(s => s.Id);
        other.PrepareCommand(false, token);

        AssertSnapshotUnchanged(packed, snapshot);
        ChildPrograms(packed).Should().Equal(children,
            "the joined child reference is the same object after the writer cycle");
    }

    [Fact]
    public void Transfer_QueryPlanComparerMatches_StableAfterWriterCycle()
    {
        using var ctx = CreateSqliteContext();
        var token = TestContext.Current.CancellationToken;

        var x = (QueryCommand<int>)ctx.From<SimpleEntity>()
            .Where(s => s.Id > 11)
            .Select(s => s.Id);
        x.PrepareCommand(false, token);
        var packedX = x.Prep!.Analysis!.Shape!;
        var snapshot = TakeSnapshot(packedX);

        var plan = new QueryPlan(x, "SELECT id FROM simple", forcedHash: 42);
        plan.Program.Should().BeSameAs(packedX, "the plan stores the packed program itself");

        var y = (QueryCommand<int>)ctx.From<SimpleEntity>()
            .Where(s => s.Id > 11)
            .Select(s => s.Id);
        y.PrepareCommand(false, token);
        var comparer = PreparedPlanComparer.Instance;
        var equalBefore = comparer.Equals(x, y);
        var hashBefore = comparer.GetHashCode(x);
        var matchesBefore = QueryCommand.PreparedShape.MatchesCommand(packedX, y);

        var other = (QueryCommand<int>)ctx.From<SimpleEntity>()
            .Where(s => s.Id < 500 && s.Id > 9)
            .OrderByDescending(s => s.Id)
            .Select(s => s.Id);
        other.PrepareCommand(false, token);

        AssertSnapshotUnchanged(packedX, snapshot);
        plan.Program!.Fingerprint.Should().Be(snapshot.Fingerprint,
            "the stored fingerprint bucket does not drift after the writer cycle");
        equalBefore.Should().BeTrue();
        comparer.Equals(x, y).Should().Be(equalBefore,
            "the comparer verdict is unchanged by the writer cycle");
        comparer.GetHashCode(x).Should().Be(hashBefore);
        matchesBefore.Should().BeTrue();
        QueryCommand.PreparedShape.MatchesCommand(packedX, y).Should().Be(matchesBefore);
        QueryCommand.PreparedShape.MatchesCommand(packedX, other).Should().BeFalse(
            "a different form still does not match the stored packed program");
    }

    [Fact]
    public void Capture_UnpreparedPackedStableAndPreparedSharesProgram()
    {
        using var ctx = CreateSqliteContext();
        var token = TestContext.Current.CancellationToken;

        var raw = (QueryCommand<int>)ctx.From<SimpleEntity>()
            .Where(s => s.Id > 31)
            .Select(s => s.Id);
        raw.IsPrepared.Should().BeFalse();
        var captured = QueryCommand.PreparedShape.Capture(raw);
        captured.Should().NotBeNull();
        var packed = captured!.Packed!;
        var snapshot = TakeSnapshot(packed);

        var other = (QueryCommand<int>)ctx.From<SimpleEntity>()
            .Where(s => s.Id < 900)
            .Select(s => s.Id);
        other.PrepareCommand(false, token);

        AssertSnapshotUnchanged(packed, snapshot);
        var capturedAgain = QueryCommand.PreparedShape.Capture(raw);
        packed.Matches(capturedAgain!.Packed!).Should().BeTrue(
            "a fresh capture of the same form still matches the surviving packed program");

        // Prepared branch: Capture returns the analysis program itself, no re-packing.
        var prepared = QueryCommand.PreparedShape.Capture(other, recordCaptures: false);
        prepared!.Packed.Should().BeSameAs(other.Prep!.Analysis!.Shape,
            "the prepared branch shares the analysis program instead of packing again");
    }

    [Fact]
    public void BatchKey_StoredPackedStableAfterWriterCycle()
    {
        using var ctx = CreateSqliteContext();
        var token = TestContext.Current.CancellationToken;

        var x = (QueryCommand<int>)ctx.From<SimpleEntity>()
            .Where(s => s.Id > 41)
            .Select(s => s.Id);
        x.PrepareCommand(false, token);
        var packedX = x.Prep!.Analysis!.Shape!;
        var snapshot = TakeSnapshot(packedX);

        var settings = new BatchTemplateCache.Settings(
            null, null, false, "simple_entities", null, false, false, KeywordCase.Lower);
        var key = new BatchTemplateCache.Key(settings, packedX);
        var hashBefore = key.GetHashCode();

        var other = (QueryCommand<int>)ctx.From<SimpleEntity>()
            .Where(s => s.Id < 4242 && s.Id > 1)
            .Select(s => s.Id);
        other.PrepareCommand(false, token);

        AssertSnapshotUnchanged(packedX, snapshot);
        key.GetHashCode().Should().Be(hashBefore,
            "the batch key hash (packed fingerprint) is unchanged after the writer cycle");
        key.Equals(new BatchTemplateCache.Key(settings, packedX)).Should().BeTrue();
        key.PackedShape.Should().BeSameAs(packedX);
    }

    [Fact]
    public void ForCache_SharedInstructionArraysSurviveNextPreparation()
    {
        using var ctx = CreateSqliteContext();
        var token = TestContext.Current.CancellationToken;

        var x = (QueryCommand<int>)ctx.From<SimpleEntity>()
            .Where(s => s.Id > 51)
            .Select(s => s.Id);
        x.PrepareCommand(false, token);
        var packed = x.Prep!.Analysis!.Shape!;
        var derived = packed.ForCache(new QueryCommand.SqlKeyExpressionRewriter());
        var packedSnapshot = TakeSnapshot(packed);
        var derivedSnapshot = TakeSnapshot(derived);

        var other = (QueryCommand<int>)ctx.From<SimpleEntity>()
            .Where(s => s.Id < 606 && s.Id > 4)
            .OrderBy(s => s.Id)
            .Select(s => s.Id);
        other.PrepareCommand(false, token);

        AssertSnapshotUnchanged(packed, packedSnapshot);
        AssertSnapshotUnchanged(derived, derivedSnapshot);
        derived.Matches(packed).Should().BeTrue(
            "the cache derivative still matches the original after the writer cycle");
    }

    [Fact]
    public void PayloadArrayMutation_VisibleThroughReferenceButStructureUnchanged()
    {
        // OQ-D1-2(ii)/(iv) boundary: an array handed in as a payload is stored by reference;
        // mutating it is visible through the packed stream (FU-543-1), while kinds/ints/longs,
        // indices, fingerprint and count are unchanged. The packed instruction arrays
        // themselves are private readonly copies handed out by ToPacked (OQ-D1-2(iii): no
        // production holder of those references mutates them; the writer keeps only its
        // working lists, cleared by ResetPackedBuilders).
        var writer = ShapeTokenWriter.CreatePackedBuild();
        var payload = new[] { 7, 8 };
        writer.Add(RawShapeTokenKind.Node, typeof(int[]), (long)System.Linq.Expressions.ExpressionType.Constant);
        writer.AddObject(payload);
        var packed = writer.ToPacked();
        var before = TakeSnapshot(packed);

        payload[0] = 70;

        var now = TakeSnapshot(packed);
        now.Fingerprint.Should().Be(before.Fingerprint);
        now.Count.Should().Be(before.Count);
        now.Tokens.Select(t => t.Kind).Should().Equal(before.Tokens.Select(t => t.Kind));
        now.Tokens.Select(t => t.Bits).Should().Equal(before.Tokens.Select(t => t.Bits));
        now.Tokens[1].Payload.Should().BeSameAs(payload);
        ((int[])now.Tokens[1].Payload!).Should().Equal(new[] { 70, 8 },
            "the payload-array mutation is visible through the retained reference (FU-543-1 boundary)");
    }
}
