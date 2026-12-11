using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Reflection;
using System.Text;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

/// <summary>
/// Live prepared <c>AcrossBuckets</c> fan-out (issue #513, step-2 slice) over two SQLite shard
/// files: one prepared handle is reused with fresh positional values through the preparing
/// context and through an independent compatible context created after the preparing context is
/// disposed, while the ordinary send budget (one batch per participating connection) is kept.
/// An incompatible mapping is refused before any SQL reaches a shard.
/// </summary>
[Collection("Sqlite")]
public sealed class PreparedShardQueryLiveTests : IDisposable
{
    private const int BucketCount = 8;

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(), "nextorm-prepared-sharding-live-" + Guid.NewGuid().ToString("N"));

    public PreparedShardQueryLiveTests()
    {
        Directory.CreateDirectory(_directory);
        Seed();
    }

    [Fact]
    public async Task PreparedFanOut_ReusedAcrossContextsWithFreshValues_PreservesResultsAndSendBudget()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
            prepared.Buckets.Should().Equal(0, 1, 2, 3, 4, 5, 6, 7);

            context.Calls.Clear();
            var at100 = prepared.ToList(context, 100);
            AssertNames(at100, 100);
            AssertSends(context, "originating threshold=100");

            context.Calls.Clear();
            var at200 = await prepared.ToListAsync(context, cancellationToken, 200);
            AssertNames(at200, 200);
            AssertSends(context, "originating threshold=200");
        }

        // The preparing context is disposed here; the same handle must run through an
        // independently created, mapping-equivalent context without re-preparing.
        using (var context = CreateContext())
        {
            context.Calls.Clear();
            var at100 = prepared.ToList(context, 100);
            AssertNames(at100, 100);
            AssertSends(context, "independent threshold=100");

            context.Calls.Clear();
            var at200 = await prepared.ToListAsync(context, cancellationToken, 200);
            AssertNames(at200, 200);
            AssertSends(context, "independent threshold=200");

            context.Calls.Clear();
            var empty = prepared.ToList(context, 300);
            empty.Should().HaveCount(BucketCount);
            empty.Should().OnlyContain(vector => vector.Count == 0, "empty buckets stay in the result, in bucket order");
            AssertSends(context, "independent threshold=300 (empty)");
        }
    }

    [Fact]
    public void PreparedEntityFanOut_ReturnsEntitiesPerBucketThroughIndependentContext()
    {
        PreparedShardQuery<PreparedSeed> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .PrepareBuffered();
        }

        using var independent = CreateContext();
        independent.Calls.Clear();
        var rows = prepared.ToList(independent, 200);

        rows.Should().HaveCount(BucketCount);
        for (var bucket = 0; bucket < BucketCount; bucket++)
            rows[bucket].Select(row => row.Name).Should().BeEquivalentTo([$"b{bucket}-250"]);
        AssertSends(independent, "entity facade independent threshold=200");
    }

    [Fact]
    public void PreparedFanOut_IncompatibleMapping_IsRefusedBeforeAnySql()
    {
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        using (var incompatible = CreateContext(new RenamedTableMetadataProvider(new DefaultEntityMetadataProvider())))
        {
            incompatible.Calls.Clear();
            FluentActions.Invoking(() => prepared.ToList(incompatible, 100))
                .Should().Throw<InvalidOperationException>()
                .WithMessage("*incompatible*the effective mapping for entity*differs*");
            incompatible.Calls.Should().BeEmpty("the refusal happens before any SQL reaches a shard");
        }

        // The refusal does not poison the handle: a compatible context still executes it.
        using var compatible = CreateContext();
        compatible.Calls.Clear();
        AssertNames(prepared.ToList(compatible, 100), 100);
        AssertSends(compatible, "compatible after refusal threshold=100");
    }

    [Fact]
    public void PreparedFanOut_PolicyOnlyWithoutInterceptor_PreservesOrdinaryPerBucketFallback()
    {
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        var policy = new PolicyOnlyAccessPolicy { Allowed = true };
        using var governed = CreateContext(accessPolicy: policy);

        governed.Calls.Clear();
        var ordinaryRows = governed.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > 100).Select(row => row.Name).ToList();
        AssertNames(ordinaryRows, 100);
        governed.Calls.Should().HaveCount(BucketCount,
            "the ordinary path executes a policy-governed read per bucket");

        governed.Calls.Clear();
        AssertNames(prepared.ToList(governed, 100), 100);
        governed.Calls.Should().HaveCount(BucketCount,
            "the prepared path preserves the ordinary per-bucket fallback under a policy instead of batching");

        policy.Allowed = false;
        governed.Calls.Clear();
        FluentActions.Invoking(() => prepared.ToList(governed, 100))
            .Should().Throw<AggregateException>()
            .WithMessage("*Entity access denied: Select on '*PreparedSeed'*");
        governed.Calls.Should().BeEmpty("a denial after a prior allow sends nothing on any shard");
    }

    [Fact]
    public async Task PreparedFanOut_CountMatchesOrdinaryAcrossContextsAndMixedTerminals()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        PreparedShardQuery<PreparedSeed> preparedEntities;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
            preparedEntities = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .PrepareBuffered();
        }

        // Both preparing contexts are disposed here; the same handles must run through an
        // independent compatible context, choosing list or count at execution.
        using var independent = CreateContext();

        independent.Calls.Clear();
        var ordinaryCounts = independent.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > 100).Select(row => row.Name).Count();
        ordinaryCounts.Should().Equal(Enumerable.Repeat(2, BucketCount));
        AssertCountSends(independent, "ordinary count threshold=100");

        independent.Calls.Clear();
        (await prepared.CountAsync(independent, cancellationToken, 100)).Should().Equal(ordinaryCounts,
            "the prepared async count matches the matched ordinary count");
        AssertCountSends(independent, "prepared count async threshold=100");

        independent.Calls.Clear();
        prepared.Count(independent, 200).Should().Equal(Enumerable.Repeat(1, BucketCount));
        AssertCountSends(independent, "prepared count threshold=200");

        independent.Calls.Clear();
        AssertNames(prepared.ToList(independent, 200), 200);
        AssertSends(independent, "mixed list after count threshold=200");

        independent.Calls.Clear();
        (await prepared.CountAsync(independent, cancellationToken, 300)).Should().Equal(Enumerable.Repeat(0, BucketCount),
            "empty buckets count as zero, in bucket order");
        AssertCountSends(independent, "prepared count threshold=300 (empty)");

        independent.Calls.Clear();
        preparedEntities.Count(independent, 100).Should().Equal(Enumerable.Repeat(2, BucketCount),
            "the entity facade counts through the same prepared shape kind");
        AssertCountSends(independent, "prepared entity count threshold=100");

        (await preparedEntities.CountAsync(independent, cancellationToken, 200))
            .Should().Equal(Enumerable.Repeat(1, BucketCount));

        var entityRows = preparedEntities.ToList(independent, 100);
        entityRows.Should().OnlyContain(vector => vector.Count == 2,
            "the entity list terminal still follows the count calls on the same handle");
    }

    [Fact]
    public async Task PreparedFanOut_CountShapeIsLazyAndReusedAcrossListCalls()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        var countTemplates = CountTemplatesLazy(prepared);
        countTemplates.IsValueCreated.Should().BeFalse(
            "preparation must not build the count shape eagerly");

        using var independent = CreateContext();
        AssertNames(prepared.ToList(independent, 100), 100);
        countTemplates.IsValueCreated.Should().BeFalse(
            "a list-only use must not build the count shape");

        prepared.Count(independent, 100).Should().Equal(Enumerable.Repeat(2, BucketCount));
        countTemplates.IsValueCreated.Should().BeTrue("the first count builds the count shape");
        var built = countTemplates.Value;
        built.Should().HaveCount(BucketCount);

        AssertNames(prepared.ToList(independent, 200), 200);
        (await prepared.CountAsync(independent, cancellationToken, 200)).Should().Equal(Enumerable.Repeat(1, BucketCount),
            "the returned count applies the new values, not the first call's");
        countTemplates.Value.Should().BeSameAs(built,
            "Count -> ToList -> Count reuses the count shape built at the first count");
    }

    [Fact]
    public async Task PreparedFanOut_ConcurrentMixedCallsAcrossContexts_NoCrossTalk()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        var thresholds = new[] { 100, 200, 300, 100, 200, 300, 100, 200 };
        var runs = thresholds.Select(threshold => Task.Run(async () =>
        {
            using var context = CreateContext();
            var counts = await prepared.CountAsync(context, cancellationToken, threshold);
            var rows = await prepared.ToListAsync(context, cancellationToken, threshold);
            var countsAgain = prepared.Count(context, threshold);
            return (threshold, counts, rows, countsAgain, context);
        }, cancellationToken)).ToArray();

        var results = await Task.WhenAll(runs);
        foreach (var (threshold, counts, rows, countsAgain, context) in results)
        {
            var expected = threshold == 100 ? 2 : threshold == 200 ? 1 : 0;
            counts.Should().Equal(Enumerable.Repeat(expected, BucketCount),
                $"concurrent count at threshold {threshold} must not observe another call's values");
            countsAgain.Should().Equal(Enumerable.Repeat(expected, BucketCount));
            AssertNames(rows, threshold);
            context.Calls.Should().HaveCount(18,
                "each context serves exactly its own count (8) + list batch (2) + count (8) sends");
        }
    }

    [Fact]
    public void PreparedFanOut_OwnerChangeBetweenRuns_ReroutesWithoutReprepare()
    {
        ReseedAllBucketsInBothShardFiles();
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        using (var before = CreateContext())
        {
            before.Calls.Clear();
            prepared.Count(before, 100).Should().Equal(Enumerable.Repeat(2, BucketCount));
            before.Calls.Where(call => call.Sql.Contains("PreparedSeed_0", StringComparison.Ordinal))
                .Should().ContainSingle(call => call.ConnectionString!.Contains("shard-a.db", StringComparison.Ordinal),
                    "bucket 0 starts on the shard-a file");
        }

        // The shard ids keep their ring assignment, but the topology now maps them to the other
        // shard files: every bucket's owning connection changes between runs.
        var swapped = new ShardTopology(BucketCount, BucketPlacementMode.TableSuffix);
        swapped.AddShard("shard-a", ConnectionString("shard-b"));
        swapped.AddShard("shard-b", ConnectionString("shard-a"));
        using var after = CreateContext(topology: swapped);

        after.Calls.Clear();
        prepared.Count(after, 100).Should().Equal(Enumerable.Repeat(2, BucketCount),
            "the same handle follows the current owners without re-preparing");
        var calls = after.Calls.ToArray();
        calls.Where(call => call.Sql.Contains("PreparedSeed_0", StringComparison.Ordinal))
            .Should().ContainSingle(call => call.ConnectionString!.Contains("shard-b.db", StringComparison.Ordinal),
                "bucket 0 is rerouted to its new owner file");
        calls.Where(call => call.Sql.Contains("PreparedSeed_1", StringComparison.Ordinal))
            .Should().ContainSingle(call => call.ConnectionString!.Contains("shard-a.db", StringComparison.Ordinal),
                "bucket 1 is rerouted to its new owner file");
        calls.Count(call => call.ConnectionString?.Contains("shard-b.db", StringComparison.Ordinal) == true)
            .Should().Be(6, "the six buckets of shard-a now send to the shard-b file");
        calls.Count(call => call.ConnectionString?.Contains("shard-a.db", StringComparison.Ordinal) == true)
            .Should().Be(2, "the two buckets of shard-b now send to the shard-a file");

        after.Calls.Clear();
        AssertNames(prepared.ToList(after, 100), 100);
        AssertSends(after, "owner-changed list threshold=100");
    }

    [Fact]
    public async Task PreparedFanOut_CountGuards_RefuseBeforeSqlAndRespectPolicy()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        using (var incompatible = CreateContext(new RenamedTableMetadataProvider(new DefaultEntityMetadataProvider())))
        {
            incompatible.Calls.Clear();
            FluentActions.Invoking(() => prepared.Count(incompatible, 100))
                .Should().Throw<InvalidOperationException>()
                .WithMessage("*incompatible*the effective mapping for entity*differs*");
            incompatible.Calls.Should().BeEmpty("the count refusal happens before any SQL reaches a shard");

            Func<Task> act = async () => await prepared.CountAsync(incompatible, cancellationToken, 100);
            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*incompatible*the effective mapping for entity*differs*");
            incompatible.Calls.Should().BeEmpty("the async count refusal also sends nothing");
        }

        var policy = new PolicyOnlyAccessPolicy { Allowed = true };
        using var governed = CreateContext(accessPolicy: policy);

        governed.Calls.Clear();
        prepared.Count(governed, 100).Should().Equal(Enumerable.Repeat(2, BucketCount));
        governed.Calls.Should().HaveCount(BucketCount,
            "a policy-governed count executes per bucket like the ordinary authorized path");

        policy.Allowed = false;
        governed.Calls.Clear();
        FluentActions.Invoking(() => prepared.Count(governed, 100))
            .Should().Throw<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Select on '*PreparedSeed'*");
        governed.Calls.Should().BeEmpty("a denial after a prior allow sends nothing on any shard");

        Func<Task> asyncAct = async () => await prepared.CountAsync(governed, cancellationToken, 100);
        await asyncAct.Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Select on '*PreparedSeed'*");
        governed.Calls.Should().BeEmpty("the async denial also sends nothing");

        policy.Allowed = true;
        prepared.Count(governed, 200).Should().Equal(Enumerable.Repeat(1, BucketCount),
            "the handle is not poisoned by the denial and applies fresh values after it");
    }

    [Fact]
    public async Task PreparedFanOut_TwoConcurrentCountsOverlap_WithoutHandleSerialization()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        // The barrier holds the first command of each call until a command from the other
        // call's context arrives: if the handle serialized calls behind one lock, the first
        // call could never reach execution while the second waits, and the barrier times out.
        using var barrier = new CrossContextOverlapBarrier();
        var first = Task.Run(async () =>
        {
            using var context = CreateContext(interceptor: barrier);
            return await prepared.CountAsync(context, cancellationToken, 100);
        }, cancellationToken);
        var second = Task.Run(async () =>
        {
            using var context = CreateContext(interceptor: barrier);
            return await prepared.CountAsync(context, cancellationToken, 200);
        }, cancellationToken);

        (await first).Should().Equal(Enumerable.Repeat(2, BucketCount));
        (await second).Should().Equal(Enumerable.Repeat(1, BucketCount));
        barrier.DistinctContexts.Should().Be(2, "both calls reached SQL execution");
        barrier.TimedOut.Should().BeFalse(
            "the two calls overlapped inside execution instead of running one after another");
    }

    [Fact]
    public void PreparedFanOut_DoesNotRetainOriginContext_ColdAndInitialized()
    {
        // Regression oracle for 513-S3-ORIGIN-CONTEXT-RETENTION (original #513 §2 / 513-C2):
        // the handle must not transitively reference the originating context — through buffered
        // templates, lazy count sources, or initialized count templates — on either facade,
        // whether the count shape has been materialized or not.
        var origin = CreateContext();
        var proj = origin.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
            .Select(row => row.Name)
            .PrepareBuffered();
        var ent = origin.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
            .PrepareBuffered();

        AssertNoOriginReference(proj, origin, "cold projection handle");
        AssertNoOriginReference(ent, origin, "cold entity handle");

        using var independent = CreateContext();
        proj.Count(independent, 100).Should().Equal(Enumerable.Repeat(2, BucketCount));
        ent.Count(independent, 100).Should().Equal(Enumerable.Repeat(2, BucketCount));

        AssertNoOriginReference(proj, origin, "initialized projection handle");
        AssertNoOriginReference(ent, origin, "initialized entity handle");

        origin.Dispose();
        proj.Count(independent, 200).Should().Equal(Enumerable.Repeat(1, BucketCount),
            "the handle executes through the independent context after the origin is disposed");
    }

    [Fact]
    public async Task PreparedFanOut_ToArrayAndAnyMatchOrdinary_BothFacadesAcrossDisposal()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        PreparedShardQuery<PreparedSeed> preparedEntities;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
            preparedEntities = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .PrepareBuffered();
        }

        // Both preparing contexts are disposed here; the same handles must run through an
        // independent compatible context, choosing array or existence at execution.
        using var independent = CreateContext();

        independent.Calls.Clear();
        var ordinaryArrays = independent.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > 100).Select(row => row.Name).ToArray();
        AssertArrayNames(ordinaryArrays, 100);
        AssertSends(independent, "ordinary array threshold=100");

        independent.Calls.Clear();
        var preparedArrays = prepared.ToArray(independent, 100);
        preparedArrays.Should().BeEquivalentTo(ordinaryArrays,
            "the prepared array matches the matched ordinary array per bucket, in order");
        AssertArrayNames(preparedArrays, 100);
        AssertSends(independent, "prepared array threshold=100");

        independent.Calls.Clear();
        AssertArrayNames(await prepared.ToArrayAsync(independent, cancellationToken, 200), 200);
        AssertSends(independent, "prepared array async threshold=200");

        independent.Calls.Clear();
        var emptyArrays = prepared.ToArray(independent, 300);
        emptyArrays.Should().HaveCount(BucketCount);
        emptyArrays.Should().OnlyContain(vector => vector.Length == 0,
            "empty buckets stay empty arrays, in bucket order");
        AssertSends(independent, "prepared array threshold=300 (empty)");

        independent.Calls.Clear();
        var ordinaryAny = independent.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > 100).Select(row => row.Name).Any();
        ordinaryAny.Should().Equal(Enumerable.Repeat(true, BucketCount));
        AssertAnySends(independent, "ordinary any threshold=100");

        independent.Calls.Clear();
        prepared.Any(independent, 100).Should().Equal(ordinaryAny,
            "the prepared existence matches the matched ordinary Any per bucket");
        AssertAnySends(independent, "prepared any threshold=100");

        independent.Calls.Clear();
        (await prepared.AnyAsync(independent, cancellationToken, 200))
            .Should().Equal(Enumerable.Repeat(true, BucketCount));
        AssertAnySends(independent, "prepared any async threshold=200");

        independent.Calls.Clear();
        prepared.Any(independent, 300).Should().Equal(Enumerable.Repeat(false, BucketCount),
            "existence is false for an empty bucket, per bucket in order");
        AssertAnySends(independent, "prepared any threshold=300 (empty)");

        independent.Calls.Clear();
        var entityArrays = preparedEntities.ToArray(independent, 200);
        entityArrays.Should().HaveCount(BucketCount);
        for (var bucket = 0; bucket < BucketCount; bucket++)
            entityArrays[bucket].Select(row => row.Name).Should().BeEquivalentTo([$"b{bucket}-250"],
                $"entity bucket {bucket} must hold exactly its own rows at threshold 200");
        AssertSends(independent, "prepared entity array threshold=200");

        preparedEntities.Any(independent, 100).Should().Equal(Enumerable.Repeat(true, BucketCount),
            "the entity facade answers existence through the same prepared shape kind");
        (await preparedEntities.AnyAsync(independent, cancellationToken, 300))
            .Should().Equal(Enumerable.Repeat(false, BucketCount));
        (await preparedEntities.ToArrayAsync(independent, cancellationToken, 100))
            .Should().OnlyContain(vector => vector.Length == 2,
                "the entity array terminal still follows the existence calls on the same handle");
    }

    [Fact]
    public async Task PreparedFanOut_AnyShapeIsLazyAndReusedAcrossMixedTerminals()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        var anyTemplates = AnyTemplatesLazy(prepared);
        anyTemplates.IsValueCreated.Should().BeFalse(
            "preparation must not build the existence shape eagerly");

        using var independent = CreateContext();
        AssertArrayNames(prepared.ToArray(independent, 100), 100);
        prepared.Count(independent, 100).Should().Equal(Enumerable.Repeat(2, BucketCount));
        anyTemplates.IsValueCreated.Should().BeFalse(
            "array/count-only use must not build the existence shape");

        prepared.Any(independent, 100).Should().Equal(Enumerable.Repeat(true, BucketCount));
        anyTemplates.IsValueCreated.Should().BeTrue("the first existence call builds the existence shape");
        var built = anyTemplates.Value;
        built.Should().HaveCount(BucketCount);

        AssertNames(prepared.ToList(independent, 200), 200);
        (await prepared.CountAsync(independent, cancellationToken, 200)).Should().Equal(Enumerable.Repeat(1, BucketCount));
        (await prepared.AnyAsync(independent, cancellationToken, 200))
            .Should().Equal(Enumerable.Repeat(true, BucketCount),
                "the returned existence applies the new values, not the first call's");
        prepared.Any(independent, 300).Should().Equal(Enumerable.Repeat(false, BucketCount));
        anyTemplates.Value.Should().BeSameAs(built,
            "Any -> ToList/Count -> Any reuses the existence shape built at the first Any");
    }

    [Fact]
    public async Task PreparedFanOut_AnyAndToArrayGuards_RefuseBeforeSqlAndRespectPolicyCancellationTransaction()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        using (var incompatible = CreateContext(new RenamedTableMetadataProvider(new DefaultEntityMetadataProvider())))
        {
            incompatible.Calls.Clear();
            FluentActions.Invoking(() => prepared.ToArray(incompatible, 100))
                .Should().Throw<InvalidOperationException>()
                .WithMessage("*incompatible*the effective mapping for entity*differs*");
            incompatible.Calls.Should().BeEmpty("the array refusal happens before any SQL reaches a shard");

            incompatible.Calls.Clear();
            FluentActions.Invoking(() => prepared.Any(incompatible, 100))
                .Should().Throw<InvalidOperationException>()
                .WithMessage("*incompatible*the effective mapping for entity*differs*");
            incompatible.Calls.Should().BeEmpty("the existence refusal happens before any SQL reaches a shard");

            Func<Task> arrayAct = async () => await prepared.ToArrayAsync(incompatible, cancellationToken, 100);
            await arrayAct.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*incompatible*the effective mapping for entity*differs*");
            incompatible.Calls.Should().BeEmpty("the async array refusal also sends nothing");

            Func<Task> anyAct = async () => await prepared.AnyAsync(incompatible, cancellationToken, 100);
            await anyAct.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*incompatible*the effective mapping for entity*differs*");
            incompatible.Calls.Should().BeEmpty("the async existence refusal also sends nothing");
        }

        var policy = new PolicyOnlyAccessPolicy { Allowed = true };
        using var governed = CreateContext(accessPolicy: policy);

        governed.Calls.Clear();
        var ordinaryAny = governed.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > 100).Select(row => row.Name).Any();
        ordinaryAny.Should().Equal(Enumerable.Repeat(true, BucketCount));
        AssertAnySends(governed, "ordinary any under policy threshold=100");

        governed.Calls.Clear();
        prepared.Any(governed, 100).Should().Equal(ordinaryAny);
        AssertAnySends(governed, "prepared any under policy threshold=100 matches ordinary per-connection sends");

        governed.Calls.Clear();
        AssertArrayNames(prepared.ToArray(governed, 100), 100);
        governed.Calls.Should().HaveCount(BucketCount,
            "a policy-governed array executes per bucket like the ordinary authorized path");

        policy.Allowed = false;
        governed.Calls.Clear();
        FluentActions.Invoking(() => prepared.Any(governed, 100))
            .Should().Throw<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Select on '*PreparedSeed'*");
        governed.Calls.Should().BeEmpty("a denial after a prior allow sends nothing on any shard");

        Func<Task> asyncAct = async () => await prepared.AnyAsync(governed, cancellationToken, 100);
        await asyncAct.Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Select on '*PreparedSeed'*");
        governed.Calls.Should().BeEmpty("the async denial also sends nothing");

        policy.Allowed = true;
        prepared.Any(governed, 200).Should().Equal(Enumerable.Repeat(true, BucketCount),
            "the handle is not poisoned by the denial and applies fresh values after it");

        using (var independent = CreateContext())
        {
            independent.Calls.Clear();
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            Func<Task> cancelAct = async () => await prepared.AnyAsync(independent, cancelled.Token, 100);
            await cancelAct.Should().ThrowAsync<OperationCanceledException>();
            independent.Calls.Should().BeEmpty("a pre-cancelled existence call sends nothing");
        }

        using (var txContext = CreateContext())
        {
            using var transaction = ((ITransactionManager)txContext).BeginTransaction();
            txContext.Calls.Clear();
            FluentActions.Invoking(() => prepared.Any(txContext, 100))
                .Should().Throw<AggregateException>()
                .WithMessage("*transaction is open on the context connection*");
            txContext.Calls.Should().BeEmpty(
                "shard-routed fan-out is refused before SQL while a transaction is open on the executing context");
        }

        using (var afterTx = CreateContext())
        {
            afterTx.Calls.Clear();
            prepared.Any(afterTx, 100).Should().Equal(Enumerable.Repeat(true, BucketCount),
                "the same handle executes exactly once no transaction is forced onto the executing context");
            AssertAnySends(afterTx, "prepared any after transaction threshold=100");
        }
    }

    [Fact]
    public void PreparedFanOut_AnyAndToArrayOwnerChange_ReroutesWithoutReprepare()
    {
        ReseedAllBucketsInBothShardFiles();
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        using (var before = CreateContext())
        {
            before.Calls.Clear();
            prepared.Any(before, 100).Should().Equal(Enumerable.Repeat(true, BucketCount));
            before.Calls.Where(call => call.Sql.Contains("PreparedSeed_0", StringComparison.Ordinal))
                .Should().ContainSingle(call => call.ConnectionString!.Contains("shard-a.db", StringComparison.Ordinal),
                    "bucket 0 starts on the shard-a file");
        }

        var swapped = new ShardTopology(BucketCount, BucketPlacementMode.TableSuffix);
        swapped.AddShard("shard-a", ConnectionString("shard-b"));
        swapped.AddShard("shard-b", ConnectionString("shard-a"));
        using var after = CreateContext(topology: swapped);

        after.Calls.Clear();
        prepared.Any(after, 100).Should().Equal(Enumerable.Repeat(true, BucketCount),
            "the same handle follows the current owners without re-preparing");
        var calls = after.Calls.ToArray();
        calls.Where(call => call.Sql.Contains("PreparedSeed_0", StringComparison.Ordinal))
            .Should().ContainSingle(call => call.ConnectionString!.Contains("shard-b.db", StringComparison.Ordinal),
                "bucket 0 is rerouted to its new owner file, never its stale route");
        calls.Where(call => call.Sql.Contains("PreparedSeed_1", StringComparison.Ordinal))
            .Should().ContainSingle(call => call.ConnectionString!.Contains("shard-a.db", StringComparison.Ordinal),
                "bucket 1 is rerouted to its new owner file");
        calls.Count(call => call.ConnectionString?.Contains("shard-b.db", StringComparison.Ordinal) == true)
            .Should().Be(6, "the six buckets of shard-a now send to the shard-b file");
        calls.Count(call => call.ConnectionString?.Contains("shard-a.db", StringComparison.Ordinal) == true)
            .Should().Be(2, "the two buckets of shard-b now send to the shard-a file");

        after.Calls.Clear();
        AssertArrayNames(prepared.ToArray(after, 100), 100);
        AssertSends(after, "owner-changed array threshold=100");
    }

    [Fact]
    public async Task PreparedFanOut_ConcurrentAnyAndArrayAcrossContexts_NoCrossTalk()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        var thresholds = new[] { 100, 200, 300, 100, 200, 300, 100, 200 };
        var runs = thresholds.Select(threshold => Task.Run(async () =>
        {
            using var context = CreateContext();
            var any = await prepared.AnyAsync(context, cancellationToken, threshold);
            var arrays = await prepared.ToArrayAsync(context, cancellationToken, threshold);
            var anyAgain = prepared.Any(context, threshold);
            return (threshold, any, arrays, anyAgain, context);
        }, cancellationToken)).ToArray();

        var results = await Task.WhenAll(runs);
        foreach (var (threshold, any, arrays, anyAgain, context) in results)
        {
            var exists = threshold == 300 ? false : true;
            any.Should().Equal(Enumerable.Repeat(exists, BucketCount),
                $"concurrent existence at threshold {threshold} must not observe another call's values");
            anyAgain.Should().Equal(Enumerable.Repeat(exists, BucketCount));
            AssertArrayNames(arrays, threshold);
            context.Calls.Should().HaveCount(18,
                "each context serves exactly its own any (8) + array batch (2) + any (8) sends");
        }
    }

    [Fact]
    public async Task PreparedFanOut_TwoConcurrentAnysOverlap_WithoutHandleSerialization()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        using var barrier = new CrossContextOverlapBarrier();
        var first = Task.Run(async () =>
        {
            using var context = CreateContext(interceptor: barrier);
            return await prepared.AnyAsync(context, cancellationToken, 100);
        }, cancellationToken);
        var second = Task.Run(async () =>
        {
            using var context = CreateContext(interceptor: barrier);
            return await prepared.AnyAsync(context, cancellationToken, 300);
        }, cancellationToken);

        (await first).Should().Equal(Enumerable.Repeat(true, BucketCount));
        (await second).Should().Equal(Enumerable.Repeat(false, BucketCount),
            "the concurrent peer observes its own values, not the first call's");
        barrier.DistinctContexts.Should().Be(2, "both calls reached SQL execution");
        barrier.TimedOut.Should().BeFalse(
            "the two calls overlapped inside execution instead of running one after another");
    }

    [Fact]
    public void PreparedFanOut_DoesNotRetainOriginContext_AfterAnyInitialization()
    {
        var origin = CreateContext();
        var proj = origin.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
            .Select(row => row.Name)
            .PrepareBuffered();
        var ent = origin.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
            .PrepareBuffered();

        AssertNoOriginReference(proj, origin, "cold projection handle with existence templates");
        AssertNoOriginReference(ent, origin, "cold entity handle with existence templates");

        using var independent = CreateContext();
        proj.Any(independent, 100).Should().Equal(Enumerable.Repeat(true, BucketCount));
        ent.Any(independent, 200).Should().Equal(Enumerable.Repeat(true, BucketCount));
        AssertArrayNames(proj.ToArray(independent, 100), 100);

        AssertNoOriginReference(proj, origin, "existence-initialized projection handle");
        AssertNoOriginReference(ent, origin, "existence-initialized entity handle");

        origin.Dispose();
        proj.Any(independent, 300).Should().Equal(Enumerable.Repeat(false, BucketCount),
            "the handle executes existence through the independent context after the origin is disposed");
    }

    [Fact]
    public async Task PreparedFanOut_AsAsyncEnumerableMatchesOrdinary_BothFacadesAcrossDisposal()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        PreparedShardQuery<PreparedSeed> preparedEntities;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
            preparedEntities = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .PrepareBuffered();
        }

        // Both preparing contexts are disposed here; the same handles must stream through an
        // independent compatible context, one vector per bucket in the fixed bucket order.
        using var independent = CreateContext();

        independent.Calls.Clear();
        var ordinaryVectors = await CollectStreamAsync(independent.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > 100).Select(row => row.Name)
            .AsAsyncEnumerable(cancellationToken));
        AssertArrayNames(ordinaryVectors, 100);
        AssertStreamSends(independent, "ordinary stream threshold=100");

        independent.Calls.Clear();
        var preparedVectors = await CollectStreamAsync(
            prepared.AsAsyncEnumerable(independent, cancellationToken, 100));
        AssertArrayNames(preparedVectors, 100);
        for (var bucket = 0; bucket < BucketCount; bucket++)
            preparedVectors[bucket].Should().Equal(ordinaryVectors[bucket],
                $"bucket {bucket} streams exactly the ordinary vector, in fixed bucket order, neither flattened nor duplicated");
        AssertStreamSends(independent, "prepared stream threshold=100");

        independent.Calls.Clear();
        AssertArrayNames(await CollectStreamAsync(
            prepared.AsAsyncEnumerable(independent, cancellationToken, 200)), 200);
        AssertStreamSends(independent, "prepared stream threshold=200");

        independent.Calls.Clear();
        var emptyVectors = await CollectStreamAsync(
            prepared.AsAsyncEnumerable(independent, cancellationToken, 300));
        emptyVectors.Should().HaveCount(BucketCount,
            "empty buckets are streamed, not omitted");
        emptyVectors.Should().OnlyContain(vector => vector.Length == 0,
            "empty buckets stay empty vectors, in bucket order");
        AssertStreamSends(independent, "prepared stream threshold=300 (empty)");

        independent.Calls.Clear();
        var entityVectors = await CollectStreamAsync(
            preparedEntities.AsAsyncEnumerable(independent, cancellationToken, 200));
        entityVectors.Should().HaveCount(BucketCount);
        for (var bucket = 0; bucket < BucketCount; bucket++)
            entityVectors[bucket].Select(row => row.Name).Should().BeEquivalentTo([$"b{bucket}-250"],
                $"entity bucket {bucket} must hold exactly its own rows at threshold 200");
        AssertStreamSends(independent, "prepared entity stream threshold=200");
    }

    [Fact]
    public async Task PreparedFanOut_AsAsyncEnumerable_PreservesBucketLocalOrderingWhereDefined()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        PreparedShardQuery<PreparedSeed> preparedEntities;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .OrderBy(row => row.Id)
                .Select(row => row.Name)
                .PrepareBuffered();
            preparedEntities = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .OrderBy(row => row.Id)
                .PrepareBuffered();
        }

        using var independent = CreateContext();
        var vectors = await CollectStreamAsync(prepared.AsAsyncEnumerable(independent, cancellationToken, 100));
        for (var bucket = 0; bucket < BucketCount; bucket++)
            vectors[bucket].Should().Equal(new[] { $"b{bucket}-150", $"b{bucket}-250" },
                $"bucket {bucket} keeps its defined row order inside the streamed vector");

        var entityVectors = await CollectStreamAsync(
            preparedEntities.AsAsyncEnumerable(independent, cancellationToken, 100));
        for (var bucket = 0; bucket < BucketCount; bucket++)
            entityVectors[bucket].Select(row => row.Name).Should().Equal(new[] { $"b{bucket}-150", $"b{bucket}-250" },
                $"entity bucket {bucket} keeps its defined row order inside the streamed vector");
    }

    [Fact]
    public async Task PreparedFanOut_AsAsyncEnumerable_PartialEnumerationIsSequentialAndCancellationIsTokenBound()
    {
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        using var independent = CreateContext();
        using var cts = new CancellationTokenSource();
        independent.Calls.Clear();
        Func<Task> cancelAct = async () =>
        {
            await foreach (var vector in prepared.AsAsyncEnumerable(independent, cts.Token, 100))
            {
                vector.Should().Equal(new[] { "b0-150", "b0-250" },
                    "the first bucket streams first");
                independent.Calls.ToArray().Should().ContainSingle(
                    call => call.Sql.Contains("PreparedSeed_0", StringComparison.Ordinal)
                        && call.ConnectionString!.Contains("shard-a", StringComparison.Ordinal),
                    "a partial enumeration executes only the bucket it reached, sequentially");
                cts.Cancel();
            }
        };
        var cancelEx = (await cancelAct.Should().ThrowAsync<OperationCanceledException>()).Which;
        cancelEx.CancellationToken.Should().Be(cts.Token,
            "cancellation binds to the enumeration token, not the exception type alone");
        independent.Calls.Should().HaveCount(1,
            "cancellation before the next bucket sends nothing more");

        using var preCancelled = new CancellationTokenSource();
        preCancelled.Cancel();
        independent.Calls.Clear();
        Func<Task> preAct = async () => await CollectStreamAsync(
            prepared.AsAsyncEnumerable(independent, preCancelled.Token, 100));
        var preEx = (await preAct.Should().ThrowAsync<OperationCanceledException>()).Which;
        preEx.CancellationToken.Should().Be(preCancelled.Token);
        independent.Calls.Should().BeEmpty("a pre-cancelled stream sends nothing on any shard");

        independent.Calls.Clear();
        Func<Task> withAct = async () =>
        {
            await foreach (var _ in prepared.AsAsyncEnumerable(independent, CancellationToken.None, 100)
                               .WithCancellation(preCancelled.Token))
            {
            }
        };
        var withEx = (await withAct.Should().ThrowAsync<OperationCanceledException>()).Which;
        withEx.CancellationToken.Should().Be(preCancelled.Token,
            "a WithCancellation token binds exactly like the method token");
        independent.Calls.Should().BeEmpty("a WithCancellation-cancelled stream sends nothing on any shard");
    }

    [Fact]
    public async Task PreparedFanOut_AsAsyncEnumerableGuards_RefuseBeforeSqlAndRespectPolicyAndTransaction()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        using (var incompatible = CreateContext(new RenamedTableMetadataProvider(new DefaultEntityMetadataProvider())))
        {
            incompatible.Calls.Clear();
            Func<Task> act = async () => await CollectStreamAsync(
                prepared.AsAsyncEnumerable(incompatible, cancellationToken, 100));
            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*incompatible*the effective mapping for entity*differs*");
            incompatible.Calls.Should().BeEmpty("the streaming refusal happens before any SQL reaches a shard");
        }

        using (var compatible = CreateContext())
        {
            compatible.Calls.Clear();
            AssertArrayNames(await CollectStreamAsync(
                prepared.AsAsyncEnumerable(compatible, cancellationToken, 100)), 100);
            AssertStreamSends(compatible, "compatible stream after refusal threshold=100");
        }

        var policy = new PolicyOnlyAccessPolicy { Allowed = true };
        using var governed = CreateContext(accessPolicy: policy);

        governed.Calls.Clear();
        var ordinaryVectors = await CollectStreamAsync(governed.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > 100).Select(row => row.Name)
            .AsAsyncEnumerable(cancellationToken));
        AssertArrayNames(ordinaryVectors, 100);
        AssertStreamSends(governed, "ordinary stream under policy threshold=100");

        governed.Calls.Clear();
        AssertArrayNames(await CollectStreamAsync(
            prepared.AsAsyncEnumerable(governed, cancellationToken, 100)), 100);
        AssertStreamSends(governed, "prepared stream under policy threshold=100 matches ordinary per-connection sends");

        policy.Allowed = false;
        governed.Calls.Clear();
        Func<Task> denyAct = async () => await CollectStreamAsync(
            prepared.AsAsyncEnumerable(governed, cancellationToken, 100));
        await denyAct.Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Select on '*PreparedSeed'*");
        governed.Calls.Should().BeEmpty("a denial after a prior allow streams nothing and sends nothing on any shard");

        policy.Allowed = true;
        AssertArrayNames(await CollectStreamAsync(
            prepared.AsAsyncEnumerable(governed, cancellationToken, 200)), 200);

        using (var txContext = CreateContext())
        {
            using var transaction = ((ITransactionManager)txContext).BeginTransaction();
            txContext.Calls.Clear();
            Func<Task> txAct = async () => await CollectStreamAsync(
                prepared.AsAsyncEnumerable(txContext, cancellationToken, 100));
            await txAct.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*transaction is open on the context connection*");
            txContext.Calls.Should().BeEmpty(
                "shard-routed streaming is refused before SQL while a transaction is open on the executing context");
        }
    }

    [Fact]
    public async Task PreparedFanOut_AsAsyncEnumerableOwnerChange_ReroutesWithoutReprepare()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        ReseedAllBucketsInBothShardFiles();
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        using (var before = CreateContext())
        {
            before.Calls.Clear();
            AssertArrayNames(await CollectStreamAsync(
                prepared.AsAsyncEnumerable(before, cancellationToken, 100)), 100);
            before.Calls.Where(call => call.Sql.Contains("PreparedSeed_0", StringComparison.Ordinal))
                .Should().ContainSingle(call => call.ConnectionString!.Contains("shard-a.db", StringComparison.Ordinal),
                    "bucket 0 starts on the shard-a file");
        }

        // The shard ids keep their ring assignment, but the topology now maps them to the other
        // shard files: every bucket's owning connection changes between runs.
        var swapped = new ShardTopology(BucketCount, BucketPlacementMode.TableSuffix);
        swapped.AddShard("shard-a", ConnectionString("shard-b"));
        swapped.AddShard("shard-b", ConnectionString("shard-a"));
        using var after = CreateContext(topology: swapped);

        after.Calls.Clear();
        AssertArrayNames(await CollectStreamAsync(
            prepared.AsAsyncEnumerable(after, cancellationToken, 100)), 100);
        var calls = after.Calls.ToArray();
        calls.Where(call => call.Sql.Contains("PreparedSeed_0", StringComparison.Ordinal))
            .Should().ContainSingle(call => call.ConnectionString!.Contains("shard-b.db", StringComparison.Ordinal),
                "bucket 0 is rerouted to its new owner file, never its stale route");
        calls.Where(call => call.Sql.Contains("PreparedSeed_1", StringComparison.Ordinal))
            .Should().ContainSingle(call => call.ConnectionString!.Contains("shard-a.db", StringComparison.Ordinal),
                "bucket 1 is rerouted to its new owner file");
        calls.Count(call => call.ConnectionString?.Contains("shard-b.db", StringComparison.Ordinal) == true)
            .Should().Be(6, "the six buckets of shard-a now send to the shard-b file");
        calls.Count(call => call.ConnectionString?.Contains("shard-a.db", StringComparison.Ordinal) == true)
            .Should().Be(2, "the two buckets of shard-b now send to the shard-a file");

        after.Calls.Clear();
        AssertArrayNames(await CollectStreamAsync(after.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > 100).Select(row => row.Name)
            .AsAsyncEnumerable(cancellationToken)), 100);
        var ordinaryCalls = after.Calls.ToArray();
        ordinaryCalls.Count(call => call.ConnectionString?.Contains("shard-b.db", StringComparison.Ordinal) == true)
            .Should().Be(6, "the ordinary streaming control under the moved placement sends the same per-connection counts");
        ordinaryCalls.Count(call => call.ConnectionString?.Contains("shard-a.db", StringComparison.Ordinal) == true)
            .Should().Be(2, "the ordinary streaming control under the moved placement sends the same per-connection counts");
    }

    [Fact]
    public async Task PreparedFanOut_ConcurrentStreamsAcrossContexts_NoCrossTalk()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        var thresholds = new[] { 100, 200, 300, 100, 200, 300, 100, 200 };
        var runs = thresholds.Select(threshold => Task.Run(async () =>
        {
            using var context = CreateContext();
            var vectors = await CollectStreamAsync(
                prepared.AsAsyncEnumerable(context, cancellationToken, threshold));
            var rows = await prepared.ToListAsync(context, cancellationToken, threshold);
            return (threshold, vectors, rows, context);
        }, cancellationToken)).ToArray();

        var results = await Task.WhenAll(runs);
        foreach (var (threshold, vectors, rows, context) in results)
        {
            AssertArrayNames(vectors, threshold);
            AssertNames(rows, threshold);
            context.Calls.Should().HaveCount(10,
                "each context serves exactly its own stream (8 per-bucket sends) + list batch (2) sends");
        }
    }

    [Fact]
    public async Task PreparedFanOut_TwoConcurrentStreamsOverlap_WithoutHandleSerialization()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        // The barrier holds the first command of each enumeration until a command from the other
        // enumeration's context arrives: a handle-wide lock would serialize the calls and time out.
        using var barrier = new CrossContextOverlapBarrier();
        var first = Task.Run(async () =>
        {
            using var context = CreateContext(interceptor: barrier);
            return await CollectStreamAsync(prepared.AsAsyncEnumerable(context, cancellationToken, 100));
        }, cancellationToken);
        var second = Task.Run(async () =>
        {
            using var context = CreateContext(interceptor: barrier);
            return await CollectStreamAsync(prepared.AsAsyncEnumerable(context, cancellationToken, 300));
        }, cancellationToken);

        var firstVectors = await first;
        AssertArrayNames(firstVectors, 100);
        var secondVectors = await second;
        secondVectors.Should().HaveCount(BucketCount);
        secondVectors.Should().OnlyContain(vector => vector.Length == 0,
            "the concurrent peer observes its own values, not the first call's");
        barrier.DistinctContexts.Should().Be(2, "both enumerations reached SQL execution");
        barrier.TimedOut.Should().BeFalse(
            "the two enumerations overlapped inside execution instead of running one after another");
    }

    [Fact]
    public async Task PreparedFanOut_AsAsyncEnumerable_DoesNotBuildCountOrAnyShapesAndMixedTerminalsReuseHandle()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed, string> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .Select(row => row.Name)
                .PrepareBuffered();
        }

        var countTemplates = CountTemplatesLazy(prepared);
        var anyTemplates = AnyTemplatesLazy(prepared);

        using var independent = CreateContext();
        AssertArrayNames(await CollectStreamAsync(
            prepared.AsAsyncEnumerable(independent, cancellationToken, 100)), 100);
        countTemplates.IsValueCreated.Should().BeFalse(
            "streaming uses the buffered shape and must not build the count shape");
        anyTemplates.IsValueCreated.Should().BeFalse(
            "streaming uses the buffered shape and must not build the existence shape");

        prepared.Count(independent, 100).Should().Equal(Enumerable.Repeat(2, BucketCount));
        countTemplates.IsValueCreated.Should().BeTrue("the first count builds the count shape");
        anyTemplates.IsValueCreated.Should().BeFalse(
            "a count after streaming still must not build the existence shape");

        prepared.Any(independent, 100).Should().Equal(Enumerable.Repeat(true, BucketCount));
        anyTemplates.IsValueCreated.Should().BeTrue("the first existence call builds the existence shape");

        AssertArrayNames(await CollectStreamAsync(
            prepared.AsAsyncEnumerable(independent, cancellationToken, 200)), 200);
        AssertNames(prepared.ToList(independent, 100), 100);
    }

    [Fact]
    public async Task PreparedFanOut_DoesNotRetainOriginContext_AfterStreaming()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var origin = CreateContext();
        var proj = origin.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
            .Select(row => row.Name)
            .PrepareBuffered();
        var ent = origin.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
            .PrepareBuffered();

        AssertNoOriginReference(proj, origin, "cold projection handle before streaming");
        AssertNoOriginReference(ent, origin, "cold entity handle before streaming");

        using var independent = CreateContext();
        AssertArrayNames(await CollectStreamAsync(
            proj.AsAsyncEnumerable(independent, cancellationToken, 100)), 100);
        var entityVectors = await CollectStreamAsync(
            ent.AsAsyncEnumerable(independent, cancellationToken, 200));
        for (var bucket = 0; bucket < BucketCount; bucket++)
            entityVectors[bucket].Select(row => row.Name).Should().BeEquivalentTo([$"b{bucket}-250"]);

        AssertNoOriginReference(proj, origin, "streamed projection handle");
        AssertNoOriginReference(ent, origin, "streamed entity handle");

        origin.Dispose();
        AssertArrayNames(await CollectStreamAsync(
            proj.AsAsyncEnumerable(independent, cancellationToken, 200)), 200);
    }

    [Fact]
    public void PreparedEntityFanOut_FirstAndSingleMatchOrdinaryAcrossDisposal()
    {
        PreparedShardQuery<PreparedSeed> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .OrderBy(row => row.Id)
                .PrepareBuffered();
        }

        // The preparing context is disposed; ordinary and prepared cardinality terminals must
        // agree per bucket through an independent context, with fresh positional values.
        using var independent = CreateContext();

        independent.Calls.Clear();
        var ordinaryFirst100 = independent.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > 100).OrderBy(row => row.Id).First();
        AssertFirstNames(ordinaryFirst100, 100);
        AssertCardinalitySends(independent, "ordinary first threshold=100", "limit 1");

        independent.Calls.Clear();
        var preparedFirst100 = prepared.First(independent, 100);
        AssertFirstNames(preparedFirst100, 100);
        preparedFirst100.Select(row => row.Name).Should().Equal(ordinaryFirst100.Select(row => row.Name),
            "the prepared first row matches the ordinary first row of every bucket");
        AssertCardinalitySends(independent, "prepared first threshold=100 matches ordinary per-connection sends", "limit 1");

        independent.Calls.Clear();
        AssertFirstNames(prepared.First(independent, 200), 200);
        AssertCardinalitySends(independent, "prepared first threshold=200 with fresh values", "limit 1");

        independent.Calls.Clear();
        var ordinarySingle200 = independent.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > 200).Single();
        AssertSingleNames(ordinarySingle200);
        AssertCardinalitySends(independent, "ordinary single threshold=200", "limit 2");

        independent.Calls.Clear();
        var preparedSingle200 = prepared.Single(independent, 200);
        AssertSingleNames(preparedSingle200);
        preparedSingle200.Select(row => row.Name).Should().Equal(ordinarySingle200.Select(row => row.Name),
            "the prepared single row matches the ordinary single row of every bucket");
        AssertCardinalitySends(independent, "prepared single threshold=200 matches ordinary per-connection sends", "limit 2");
    }

    [Fact]
    public void PreparedFanOut_FirstAndSingleCardinalityFailuresMatchOrdinary()
    {
        PreparedShardQuery<PreparedSeed> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .OrderBy(row => row.Id)
                .PrepareBuffered();
        }

        using var independent = CreateContext();

        // Homogeneous failures: every bucket violates cardinality. The ordinary fan-out wraps the
        // per-bucket executor failures; the prepared terminal must surface the same failure kind.
        AssertCardinalityFailure(
            () => independent.From<PreparedSeed>().AcrossBuckets().Where(row => row.Id > 100).Single(),
            "ordinary single over two rows per bucket");
        AssertCardinalityFailure(() => prepared.Single(independent, 100),
            "prepared single over two rows per bucket matches the ordinary failure");
        AssertCardinalityFailure(
            () => independent.From<PreparedSeed>().AcrossBuckets().Where(row => row.Id > 300).First(),
            "ordinary first over empty buckets");
        AssertCardinalityFailure(() => prepared.First(independent, 300),
            "prepared first over empty buckets matches the ordinary failure");
        AssertCardinalityFailure(
            () => independent.From<PreparedSeed>().AcrossBuckets().Where(row => row.Id > 300).Single(),
            "ordinary single over empty buckets");
        AssertCardinalityFailure(() => prepared.Single(independent, 300),
            "prepared single over empty buckets matches the ordinary failure");

        // Mixed outcomes: bucket 4 (shard-b) empty while every other bucket has rows.
        using (var connection = new SqliteConnection(ConnectionString("shard-b")))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM PreparedSeed_4;";
            command.ExecuteNonQuery();
        }

        AssertCardinalityFailure(
            () => independent.From<PreparedSeed>().AcrossBuckets().Where(row => row.Id > 100).OrderBy(row => row.Id).First(),
            "ordinary first with one empty bucket among nonempty buckets");
        AssertCardinalityFailure(() => prepared.First(independent, 100),
            "prepared first with one empty bucket matches the ordinary failure");
        AssertCardinalityFailure(
            () => independent.From<PreparedSeed>().AcrossBuckets().Where(row => row.Id > 200).Single(),
            "ordinary single with one empty bucket among singletons");
        AssertCardinalityFailure(() => prepared.Single(independent, 200),
            "prepared single with one empty bucket matches the ordinary failure");

        // Mixed outcomes: bucket 4 has two rows over the threshold while every other bucket has one.
        ReseedAllBucketsInBothShardFiles();
        using (var connection = new SqliteConnection(ConnectionString("shard-b")))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO PreparedSeed_4 VALUES (260, 't4', 'b4-260');";
            command.ExecuteNonQuery();
        }

        AssertCardinalityFailure(
            () => independent.From<PreparedSeed>().AcrossBuckets().Where(row => row.Id > 200).Single(),
            "ordinary single with one multi-row bucket among singletons");
        AssertCardinalityFailure(() => prepared.Single(independent, 200),
            "prepared single with one multi-row bucket matches the ordinary failure");

        // The failures do not poison the handle: after reseeding it executes exactly again.
        ReseedAllBucketsInBothShardFiles();
        AssertFirstNames(prepared.First(independent, 200), 200);
        AssertSingleNames(prepared.Single(independent, 200));
    }

    [Fact]
    public void PreparedFanOut_FirstAndSingleGuardsRefuseBeforeSqlAndRespectPolicyAndTransaction()
    {
        PreparedShardQuery<PreparedSeed> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .OrderBy(row => row.Id)
                .PrepareBuffered();
        }

        using (var incompatible = CreateContext(new RenamedTableMetadataProvider(new DefaultEntityMetadataProvider())))
        {
            incompatible.Calls.Clear();
            FluentActions.Invoking(() => prepared.First(incompatible, 100))
                .Should().Throw<InvalidOperationException>()
                .WithMessage("*incompatible*the effective mapping for entity*differs*");
            incompatible.Calls.Should().BeEmpty("the first refusal happens before any SQL reaches a shard");

            incompatible.Calls.Clear();
            FluentActions.Invoking(() => prepared.Single(incompatible, 200))
                .Should().Throw<InvalidOperationException>()
                .WithMessage("*incompatible*the effective mapping for entity*differs*");
            incompatible.Calls.Should().BeEmpty("the single refusal happens before any SQL reaches a shard");
        }

        var policy = new PolicyOnlyAccessPolicy { Allowed = true };
        using var governed = CreateContext(accessPolicy: policy);

        governed.Calls.Clear();
        var ordinaryFirst = governed.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > 100).OrderBy(row => row.Id).First();
        AssertFirstNames(ordinaryFirst, 100);
        // The ordinary authorized First shape sets SingleRow without a server LIMIT (the executor
        // reads the first row), so its SQL carries no limit fragment; the prepared shape bounds
        // the read on the server as well. Sends and results must still match per connection.
        AssertCardinalitySends(governed, "ordinary first under policy threshold=100");

        governed.Calls.Clear();
        var preparedFirst = prepared.First(governed, 100);
        AssertFirstNames(preparedFirst, 100);
        preparedFirst.Select(row => row.Name).Should().Equal(ordinaryFirst.Select(row => row.Name));
        AssertCardinalitySends(governed, "prepared first under policy matches ordinary per-connection sends", "limit 1");

        governed.Calls.Clear();
        AssertSingleNames(prepared.Single(governed, 200));
        AssertCardinalitySends(governed, "prepared single under policy threshold=200", "limit 2");

        policy.Allowed = false;
        governed.Calls.Clear();
        FluentActions.Invoking(() => prepared.First(governed, 100))
            .Should().Throw<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Select on '*PreparedSeed'*");
        governed.Calls.Should().BeEmpty("a denial after a prior allow sends nothing on any shard");

        FluentActions.Invoking(() => prepared.Single(governed, 200))
            .Should().Throw<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Select on '*PreparedSeed'*");
        governed.Calls.Should().BeEmpty("the single denial also sends nothing");

        policy.Allowed = true;
        AssertFirstNames(prepared.First(governed, 200), 200);

        using (var txContext = CreateContext())
        {
            using var transaction = ((ITransactionManager)txContext).BeginTransaction();
            txContext.Calls.Clear();
            FluentActions.Invoking(() => prepared.First(txContext, 100))
                .Should().Throw<AggregateException>()
                .WithMessage("*transaction is open on the context connection*");
            txContext.Calls.Should().BeEmpty(
                "shard-routed fan-out is refused before SQL while a transaction is open on the executing context");
        }

        using (var afterTx = CreateContext())
        {
            afterTx.Calls.Clear();
            AssertFirstNames(prepared.First(afterTx, 100), 100);
            AssertCardinalitySends(afterTx, "prepared first after transaction threshold=100", "limit 1");
        }
    }

    [Fact]
    public void PreparedFanOut_FirstAndSingleOwnerChangeReroutesWithoutReprepare()
    {
        ReseedAllBucketsInBothShardFiles();
        PreparedShardQuery<PreparedSeed> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .OrderBy(row => row.Id)
                .PrepareBuffered();
        }

        using (var before = CreateContext())
        {
            before.Calls.Clear();
            AssertFirstNames(prepared.First(before, 100), 100);
            before.Calls.Where(call => call.Sql.Contains("PreparedSeed_0", StringComparison.Ordinal))
                .Should().ContainSingle(call => call.ConnectionString!.Contains("shard-a.db", StringComparison.Ordinal),
                    "bucket 0 starts on the shard-a file");
        }

        var swapped = new ShardTopology(BucketCount, BucketPlacementMode.TableSuffix);
        swapped.AddShard("shard-a", ConnectionString("shard-b"));
        swapped.AddShard("shard-b", ConnectionString("shard-a"));
        using var after = CreateContext(topology: swapped);

        after.Calls.Clear();
        AssertFirstNames(prepared.First(after, 100), 100);
        var firstCalls = after.Calls.ToArray();
        firstCalls.Where(call => call.Sql.Contains("PreparedSeed_0", StringComparison.Ordinal))
            .Should().ContainSingle(call => call.ConnectionString!.Contains("shard-b.db", StringComparison.Ordinal),
                "bucket 0 is rerouted to its new owner file, never its stale route");
        firstCalls.Count(call => call.ConnectionString?.Contains("shard-b.db", StringComparison.Ordinal) == true)
            .Should().Be(6, "the six buckets of shard-a now send to the shard-b file");
        firstCalls.Count(call => call.ConnectionString?.Contains("shard-a.db", StringComparison.Ordinal) == true)
            .Should().Be(2, "the two buckets of shard-b now send to the shard-a file");

        after.Calls.Clear();
        AssertSingleNames(prepared.Single(after, 200));
        after.Calls.Where(call => call.Sql.Contains("PreparedSeed_1", StringComparison.Ordinal))
            .Should().ContainSingle(call => call.ConnectionString!.Contains("shard-a.db", StringComparison.Ordinal),
                "bucket 1 is rerouted to its new owner file for single as well");
    }

    [Fact]
    public async Task PreparedFanOut_ConcurrentFirstAndSingleAcrossContextsNoCrossTalk()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .OrderBy(row => row.Id)
                .PrepareBuffered();
        }

        var thresholds = new[] { 100, 200, 100, 200, 100, 200, 100, 200 };
        var runs = thresholds.Select((threshold, index) => Task.Run(() =>
        {
            using var context = CreateContext();
            return index % 2 == 0 ? prepared.First(context, threshold) : prepared.Single(context, threshold);
        }, cancellationToken)).ToArray();

        var results = await Task.WhenAll(runs);
        for (var i = 0; i < results.Length; i++)
        {
            if (i % 2 == 0)
                AssertFirstNames(results[i], thresholds[i]);
            else
                AssertSingleNames(results[i]);
        }
    }

    [Fact]
    public async Task PreparedFanOut_TwoConcurrentFirstsOverlapWithoutHandleSerialization()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        PreparedShardQuery<PreparedSeed> prepared;
        using (var context = CreateContext())
        {
            prepared = context.From<PreparedSeed>().AcrossBuckets()
                .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
                .OrderBy(row => row.Id)
                .PrepareBuffered();
        }

        using var barrier = new CrossContextOverlapBarrier();
        var first = Task.Run(() =>
        {
            using var context = CreateContext(interceptor: barrier);
            return prepared.First(context, 100);
        }, cancellationToken);
        var second = Task.Run(() =>
        {
            using var context = CreateContext(interceptor: barrier);
            return prepared.First(context, 200);
        }, cancellationToken);

        AssertFirstNames(await first, 100);
        AssertFirstNames(await second, 200);
        barrier.DistinctContexts.Should().Be(2, "both calls reached SQL execution");
        barrier.TimedOut.Should().BeFalse(
            "the two calls overlapped inside execution instead of running one after another");
    }

    [Fact]
    public void PreparedFanOut_FirstSingleShapesAreLazyAndReusedAndHandleStaysDetached()
    {
        var originRecorder = new PlanInitRecorder();
        var origin = CreateContext(interceptor: originRecorder);
        var ent = origin.From<PreparedSeed>().AcrossBuckets()
            .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
            .OrderBy(row => row.Id)
            .PrepareBuffered();

        originRecorder.Count.Should().Be(0,
            "preparation builds no cardinality plan on the preparing context");
        var firstTemplates = FirstTemplatesLazy(ent);
        var singleTemplates = SingleTemplatesLazy(ent);
        firstTemplates.IsValueCreated.Should().BeFalse("the first shape is not published at preparation");
        singleTemplates.IsValueCreated.Should().BeFalse("the single shape is not published at preparation");
        AssertNoOriginReference(ent, origin, "cold entity handle with cardinality templates");

        var recorder = new PlanInitRecorder();
        using var independent = CreateContext(interceptor: recorder);

        recorder.Reset();
        AssertFirstNames(ent.First(independent, 100), 100);
        recorder.Count.Should().BeGreaterThan(0, "the first first builds its plan shape on the executing context");
        firstTemplates.IsValueCreated.Should().BeTrue("the first use publishes the first shape");
        singleTemplates.IsValueCreated.Should().BeFalse("a first must not build the single shape");

        recorder.Reset();
        AssertFirstNames(ent.First(independent, 200), 200);
        recorder.Count.Should().Be(0, "a repeat first reuses the compatible shape and applies fresh values");

        recorder.Reset();
        ent.ToList(independent, 100);
        recorder.Reset();
        AssertFirstNames(ent.First(independent, 100), 100);
        recorder.Count.Should().Be(0, "the first shape is still reused after an intervening list call");

        recorder.Reset();
        AssertSingleNames(ent.Single(independent, 200));
        recorder.Count.Should().BeGreaterThan(0, "the first single builds its plan shape on the executing context");
        singleTemplates.IsValueCreated.Should().BeTrue("the first single publishes the single shape");

        recorder.Reset();
        AssertSingleNames(ent.Single(independent, 200));
        recorder.Count.Should().Be(0, "a repeat single reuses the compatible shape");

        AssertNoOriginReference(ent, origin, "cardinality-initialized entity handle");
        origin.Dispose();
        AssertFirstNames(ent.First(independent, 100), 100);
    }

    private static void AssertNoOriginReference(object handle, object origin, string because)
    {
        var (found, path, visited, transactions) = OriginWalk(handle, origin);
        found.Should().BeFalse(
            $"{because} must not retain the originating context (walk visited={visited}, path={path}, transactions_reachable={transactions})");
    }

    // Bounded field-only transitive walk (no property getters); stops expanding at any
    // DataContext boundary after the identity check, mirroring the step-3 probe walker.
    private static (bool Found, string? Path, int Visited, int Transactions) OriginWalk(object root, object origin)
    {
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var queue = new Queue<(object Obj, string Path, int Depth)>();
        queue.Enqueue((root, "handle", 0));
        string? foundPath = null;
        var transactions = 0;
        while (queue.Count > 0 && visited.Count < 60000)
        {
            var (obj, path, depth) = queue.Dequeue();
            if (obj is null) continue;
            var type = obj.GetType();
            if (type.IsPrimitive || type.IsEnum || obj is string || obj is Type || obj is MemberInfo || obj is decimal || type.IsValueType) continue;
            if (!visited.Add(obj)) continue;
            if (ReferenceEquals(obj, origin)) { foundPath ??= path; continue; }
            if (obj is DataContext) continue;
            if (obj is DbTransaction) { transactions++; continue; }
            if (obj is DbConnection) continue;
            if (depth > 14) continue;
            if (obj is System.Collections.IEnumerable items)
            {
                var i = 0;
                foreach (var item in items)
                {
                    if (item is not null) queue.Enqueue((item, $"{path}[{i}]", depth + 1));
                    if (++i > 2000) break;
                }
                continue;
            }
            foreach (var field in AllInstanceFields(type))
            {
                object? value;
                try { value = field.GetValue(obj); } catch { continue; }
                if (value is not null) queue.Enqueue((value, $"{path}.{field.Name}", depth + 1));
            }
        }
        return (foundPath is not null, foundPath, visited.Count, transactions);
    }

    private static IEnumerable<FieldInfo> AllInstanceFields(Type type)
    {
        for (var c = type; c is not null && c != typeof(object); c = c.BaseType)
            foreach (var field in c.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                yield return field;
    }

    private static Lazy<QueryCommand<int>[]> CountTemplatesLazy(object prepared)
    {
        var coreField = prepared.GetType().GetField("_core", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("Prepared facade core field not found.");
        var core = coreField.GetValue(prepared)
            ?? throw new InvalidOperationException("Prepared facade core is null.");
        var lazyField = core.GetType().GetField("_countTemplates", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("Count template lazy field not found.");
        return (Lazy<QueryCommand<int>[]>)lazyField.GetValue(core)!;
    }

    private static Lazy<QueryCommand<PreparedSeed>[]> FirstTemplatesLazy(object prepared)
        => CardinalityTemplatesLazy(prepared, "_firstTemplates");

    private static Lazy<QueryCommand<PreparedSeed>[]> SingleTemplatesLazy(object prepared)
        => CardinalityTemplatesLazy(prepared, "_singleTemplates");

    private static Lazy<QueryCommand<PreparedSeed>[]> CardinalityTemplatesLazy(object prepared, string fieldName)
    {
        var coreField = prepared.GetType().GetField("_core", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("Prepared facade core field not found.");
        var core = coreField.GetValue(prepared)
            ?? throw new InvalidOperationException("Prepared facade core is null.");
        var lazyField = core.GetType().GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException($"Cardinality template lazy field '{fieldName}' not found.");
        return (Lazy<QueryCommand<PreparedSeed>[]>)lazyField.GetValue(core)!;
    }

    private static Lazy<QueryCommand[]> AnyTemplatesLazy(object prepared)
    {
        var coreField = prepared.GetType().GetField("_core", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("Prepared facade core field not found.");
        var core = coreField.GetValue(prepared)
            ?? throw new InvalidOperationException("Prepared facade core is null.");
        var lazyField = core.GetType().GetField("_anyTemplates", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("Any template lazy field not found.");
        return (Lazy<QueryCommand[]>)lazyField.GetValue(core)!;
    }

    private static async Task<TResult[][]> CollectStreamAsync<TResult>(IAsyncEnumerable<TResult[]> stream)
    {
        var vectors = new List<TResult[]>();
        await foreach (var vector in stream.ConfigureAwait(false))
            vectors.Add(vector);
        return [.. vectors];
    }

    private static void AssertStreamSends(ObservedContext context, string because)
    {
        var calls = context.Calls.ToArray();
        calls.Should().HaveCount(BucketCount, because + ": one streaming send per bucket, matching the ordinary AsAsyncEnumerable");
        calls.Count(call => call.ConnectionString?.Contains("shard-a", StringComparison.Ordinal) == true)
            .Should().Be(6, because + ": the six shard-a buckets send to shard-a");
        calls.Count(call => call.ConnectionString?.Contains("shard-b", StringComparison.Ordinal) == true)
            .Should().Be(2, because + ": the two shard-b buckets send to shard-b");
        calls.Select(call => call.Sql)
            .Should().OnlyContain(sql => sql.Contains("PreparedSeed_", StringComparison.Ordinal)
                && sql.Contains("select", StringComparison.OrdinalIgnoreCase), because);
    }

    private static void AssertAnySends(ObservedContext context, string because)
    {
        var calls = context.Calls.ToArray();
        calls.Should().HaveCount(BucketCount, because + ": one existence send per bucket, matching the ordinary Any");
        calls.Count(call => call.ConnectionString?.Contains("shard-a", StringComparison.Ordinal) == true)
            .Should().Be(6, because + ": the six shard-a buckets send to shard-a");
        calls.Count(call => call.ConnectionString?.Contains("shard-b", StringComparison.Ordinal) == true)
            .Should().Be(2, because + ": the two shard-b buckets send to shard-b");
        calls.Select(call => call.Sql)
            .Should().OnlyContain(sql => sql.Contains("PreparedSeed_", StringComparison.Ordinal)
                && sql.Contains("exists", StringComparison.OrdinalIgnoreCase), because);
    }

    private static void AssertArrayNames(string[][] rows, int threshold)
    {
        rows.Should().HaveCount(BucketCount);
        var seededIds = new[] { 150, 250 };
        for (var bucket = 0; bucket < BucketCount; bucket++)
        {
            var expected = seededIds.Where(id => id > threshold).Select(id => $"b{bucket}-{id}").ToArray();
            rows[bucket].Should().BeEquivalentTo(expected, $"bucket {bucket} must hold exactly its own rows at threshold {threshold}");
        }
    }

    private static void AssertCardinalitySends(ObservedContext context, string because, string? limitFragment = null)
    {
        var calls = context.Calls.ToArray();
        calls.Should().HaveCount(BucketCount, because + ": one cardinality send per bucket, matching the ordinary terminal");
        calls.Count(call => call.ConnectionString?.Contains("shard-a", StringComparison.Ordinal) == true)
            .Should().Be(6, because + ": the six shard-a buckets send to shard-a");
        calls.Count(call => call.ConnectionString?.Contains("shard-b", StringComparison.Ordinal) == true)
            .Should().Be(2, because + ": the two shard-b buckets send to shard-b");
        if (limitFragment is not null)
        {
            calls.Select(call => call.Sql)
                .Should().OnlyContain(sql => sql.Contains("PreparedSeed_", StringComparison.Ordinal)
                    && sql.Contains(limitFragment, StringComparison.OrdinalIgnoreCase),
                    because + ": cardinality is bounded on the server, not materialized in full on the client");
        }
    }

    private static void AssertFirstNames(PreparedSeed[] rows, int threshold)
    {
        rows.Should().HaveCount(BucketCount);
        var expectedId = threshold == 100 ? 150 : 250;
        for (var bucket = 0; bucket < BucketCount; bucket++)
            rows[bucket].Name.Should().Be($"b{bucket}-{expectedId}",
                $"bucket {bucket} must hold its first row at threshold {threshold}");
    }

    private static void AssertSingleNames(PreparedSeed[] rows)
    {
        rows.Should().HaveCount(BucketCount);
        for (var bucket = 0; bucket < BucketCount; bucket++)
            rows[bucket].Name.Should().Be($"b{bucket}-250",
                $"bucket {bucket} must hold its only row over the threshold");
    }

    private static void AssertCardinalityFailure(Action act, string because)
    {
        var aggregate = FluentActions.Invoking(act).Should().Throw<AggregateException>().Which;
        aggregate.InnerExceptions.Should().NotBeEmpty(because);
        aggregate.InnerExceptions.Should().OnlyContain(error => error is InvalidOperationException,
            because + ": the per-bucket executor cardinality failure surfaces unchanged");
    }

    private static void AssertCountSends(ObservedContext context, string because)
    {
        var calls = context.Calls.ToArray();
        calls.Should().HaveCount(BucketCount, because + ": one count send per bucket, matching the ordinary count");
        calls.Count(call => call.ConnectionString?.Contains("shard-a", StringComparison.Ordinal) == true)
            .Should().Be(6, because + ": the six shard-a buckets send to shard-a");
        calls.Count(call => call.ConnectionString?.Contains("shard-b", StringComparison.Ordinal) == true)
            .Should().Be(2, because + ": the two shard-b buckets send to shard-b");
        calls.Select(call => call.Sql)
            .Should().OnlyContain(sql => sql.Contains("PreparedSeed_", StringComparison.Ordinal)
                && sql.Contains("count(", StringComparison.OrdinalIgnoreCase), because);
    }

    private void ReseedAllBucketsInBothShardFiles()
    {
        foreach (var shardId in new[] { "shard-a", "shard-b" })
        {
            var sql = new StringBuilder();
            for (var bucket = 0; bucket < BucketCount; bucket++)
            {
                sql.Append($"DROP TABLE IF EXISTS PreparedSeed_{bucket}; ")
                    .Append($"CREATE TABLE PreparedSeed_{bucket} (Id INTEGER, Tenant TEXT, Name TEXT); ")
                    .Append($"INSERT INTO PreparedSeed_{bucket} VALUES (150, 't{bucket}', 'b{bucket}-150'), (250, 't{bucket}', 'b{bucket}-250'); ");
            }

            using var connection = new SqliteConnection(ConnectionString(shardId));
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql.ToString();
            command.ExecuteNonQuery();
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // A pooled handle may still hold a file on this platform; the OS temp cleaner owns the rest.
        }
    }

    private static void AssertNames(List<string>[] rows, int threshold)
    {
        rows.Should().HaveCount(BucketCount);
        var seededIds = new[] { 150, 250 };
        for (var bucket = 0; bucket < BucketCount; bucket++)
        {
            var expected = seededIds.Where(id => id > threshold).Select(id => $"b{bucket}-{id}").ToArray();
            rows[bucket].Should().BeEquivalentTo(expected, $"bucket {bucket} must hold exactly its own rows at threshold {threshold}");
        }
    }

    private static void AssertSends(ObservedContext context, string because)
    {
        var calls = context.Calls.ToArray();
        calls.Should().HaveCount(2, because + ": one batch send per participating shard connection");
        calls.Count(call => call.ConnectionString?.Contains("shard-a", StringComparison.Ordinal) == true)
            .Should().Be(1, because + ": shard-a receives exactly one send");
        calls.Count(call => call.ConnectionString?.Contains("shard-b", StringComparison.Ordinal) == true)
            .Should().Be(1, because + ": shard-b receives exactly one send");
        calls.Select(call => call.Sql)
            .Should().OnlyContain(sql => sql.Contains("PreparedSeed_", StringComparison.Ordinal), because);
    }

    private string ConnectionString(string shardId)
        => $"Data Source={Path.Combine(_directory, shardId + ".db")};Pooling=False";

    private ShardTopology CreateTopology()
    {
        var topology = new ShardTopology(BucketCount, BucketPlacementMode.TableSuffix);
        topology.AddShard("shard-a", ConnectionString("shard-a"));
        topology.AddShard("shard-b", ConnectionString("shard-b"));
        return topology;
    }

    private ObservedContext CreateContext(IEntityMetadataProvider? metadataProvider = null, IEntityAccessPolicy? accessPolicy = null, ShardTopology? topology = null, IQueryInterceptor? interceptor = null)
    {
        var builder = new DataContextBuilder();
        if (metadataProvider is not null)
            builder.UseEntityMetadataProvider(metadataProvider);
        if (accessPolicy is not null)
            builder.AddEntityAccessPolicy(accessPolicy);
        if (interceptor is not null)
            builder.AddInterceptor(interceptor);
        builder
            .UseSharding(topology ?? CreateTopology())
            .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:"));
        var context = new ObservedContext(builder);
        context.EnsureConnectionOpen();
        return context;
    }

    private void Seed()
    {
        var router = new ShardRouter(CreateTopology());
        for (var bucket = 0; bucket < BucketCount; bucket++)
        {
            var connectionString = ConnectionString(router.GetShard(bucket));
            using var connection = new SqliteConnection(connectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText =
                $"CREATE TABLE PreparedSeed_{bucket} (Id INTEGER, Tenant TEXT, Name TEXT); " +
                $"INSERT INTO PreparedSeed_{bucket} VALUES (150, 't{bucket}', 'b{bucket}-150'), (250, 't{bucket}', 'b{bucket}-250');";
            command.ExecuteNonQuery();
        }
    }

    private sealed record Execution(string? ConnectionString, string Kind, string Sql);

    private sealed class ObservedContext(DataContextBuilder builder) : SqliteDataContext(builder)
    {
        public ConcurrentBag<Execution> Calls { get; } = [];

        protected override DbConnection CreateDbConnection(string? connectionString) =>
            new ObservedConnection(connectionString, Calls);
    }

    private sealed class ObservedConnection(string? connectionString, ConcurrentBag<Execution> calls)
        : SqliteConnection(connectionString)
    {
        protected override DbCommand CreateDbCommand() => new ObservedCommand(this, calls);

        private sealed class ObservedCommand(ObservedConnection owner, ConcurrentBag<Execution> calls) : SqliteCommand(null, owner)
        {
            private int _depth;

            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
                Observe("reader", () => base.ExecuteDbDataReader(behavior));

            public override async Task<SqliteDataReader> ExecuteReaderAsync(CommandBehavior behavior, CancellationToken cancellationToken)
            {
                if (_depth++ == 0)
                    calls.Add(new(Connection?.ConnectionString, "reader-async", CommandText));
                try
                {
                    return await base.ExecuteReaderAsync(behavior, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    _depth--;
                }
            }

            public override int ExecuteNonQuery() => Observe("nonquery", base.ExecuteNonQuery);

            public override object? ExecuteScalar() => Observe("scalar", base.ExecuteScalar);

            private T Observe<T>(string kind, Func<T> execute)
            {
                if (_depth++ == 0)
                    calls.Add(new(Connection?.ConnectionString, kind, CommandText));
                try
                {
                    return execute();
                }
                finally
                {
                    _depth--;
                }
            }
        }
    }

    /// <summary>Renames the prepared entity's base table; everything else delegates unchanged.</summary>
    private sealed class RenamedTableMetadataProvider(IEntityMetadataProvider inner) : IEntityMetadataProvider
    {
        public IEntityMetadata GetMetadata(Type entityType, in MappingVariant variant)
        {
            var metadata = inner.GetMetadata(entityType, variant);
            return entityType == typeof(PreparedSeed) && variant == MappingVariant.Default
                ? new RenamedMetadata(metadata)
                : metadata;
        }

        public string GetColumnName(PropertyInfo property, in MappingVariant variant, INamingConvention? convention)
            => inner.GetColumnName(property, variant, convention);

        private sealed class RenamedMetadata(IEntityMetadata inner) : IEntityMetadata
        {
            public IReadOnlyList<IPropertyMetadata> Properties => inner.Properties;

            public string? TableName => "PreparedSeedOther";

            public string? Schema => inner.Schema;

            public bool IsTableNameAuto => inner.IsTableNameAuto;

            public IPropertyMetadata? DynamicColumnsStore => inner.DynamicColumnsStore;

            public IReadOnlyList<IQueryFilterMetadata> Filters => inner.Filters;

            public IReadOnlyList<IRelationshipMetadata> Relationships => inner.Relationships;
        }
    }

    /// <summary>
    /// Holds execution until commands from two distinct contexts have both arrived, proving the
    /// calls overlapped instead of serializing. A timeout is recorded, never an exception, so a
    /// serialized handle fails the assertion rather than hanging the suite.
    /// </summary>
    private sealed class CrossContextOverlapBarrier : IQueryInterceptor, IDisposable
    {
        private readonly ConcurrentDictionary<IDataContext, byte> _contexts = [];
        private readonly ManualResetEventSlim _bothContexts = new(false);
        private int _timedOut;

        internal int DistinctContexts => _contexts.Count;

        internal bool TimedOut => Volatile.Read(ref _timedOut) != 0;

        public void CommandInitialized(CommandEventData eventData, DbCommand command) => Rendezvous(eventData);

        public void CommandExecuting(CommandEventData eventData, DbCommand command) => Rendezvous(eventData);

        private void Rendezvous(CommandEventData eventData)
        {
            if (_contexts.TryAdd(eventData.DataContext, 0) && _contexts.Count == 2)
                _bothContexts.Set();
            if (!_bothContexts.Wait(TimeSpan.FromSeconds(20)))
                Interlocked.Exchange(ref _timedOut, 1);
        }

        public void Dispose() => _bothContexts.Dispose();
    }

    /// <summary>Counts <c>CommandInitialized</c> events for commands over the prepared seed tables.</summary>
    private sealed class PlanInitRecorder : IQueryInterceptor
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public void Reset() => Volatile.Write(ref _count, 0);

        public void CommandInitialized(CommandEventData eventData, DbCommand command)
        {
            if (command.CommandText?.Contains("PreparedSeed_", StringComparison.Ordinal) == true)
                Interlocked.Increment(ref _count);
        }

        public void CommandExecuting(CommandEventData eventData, DbCommand command)
        {
        }
    }

    /// <summary>Access policy with no query interceptor registered alongside it.</summary>
    private sealed class PolicyOnlyAccessPolicy : IEntityAccessPolicy
    {
        public bool Allowed { get; set; }

        public bool IsDenied(Type entityType, EntityOperation operation, IDataContext dataContext)
            => !Allowed;
    }

    [ShardKey(nameof(Tenant))]
    private sealed class PreparedSeed
    {
        public int Id { get; set; }
        public string Tenant { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
    }
}
