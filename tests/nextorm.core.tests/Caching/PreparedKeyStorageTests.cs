using FluentAssertions;
using NextORM.SqlServer;

namespace NextORM.Core.Tests;

/// <summary>
/// Phase-3b storage contract: the stored plan key keeps the packed prepared-command IR and replaces the
/// command's expression graphs with a metadata skeleton. A fresh equal command still matches the stored
/// key by streaming its own walk against the packed stream.
/// </summary>
[Collection("Query cache controls")] // clears the process-wide plan store; see Caching/QueryCacheControlsTests
public sealed class PreparedKeyStorageTests
{
    private const string SqlServerPlaceholder =
        "Server=localhost,1433;Database=nextorm;User Id=sa;Password=nextorm!Passw0rd;TrustServerCertificate=True";

    private static SqlServerDataContext CreateSqlServerContext()
        => new(SqlServerPlaceholder, new DataContextBuilder());

    private static QueryCommand<int> SimpleShape(IDataContext ctx)
        => ctx.From<SimpleEntity>().Where(x => x.Id > 10).Select(x => x.Id);

    private static QueryCommand<int> Prepare(QueryCommand<int> command)
    {
        command.PrepareCommand(false, TestContext.Current.CancellationToken);
        return command;
    }

    [Fact]
    public void StoredKey_ShouldKeepThePackedStreamAndSkeletonizeTheCommand()
    {
        using var ctx = CreateSqlServerContext();
        var command = Prepare(SimpleShape(ctx));
        var plan = new QueryPlan(command, null);
        var hash = plan.GetHashCode();

        plan.GetCacheVersion();

        plan.QueryCommand.Should().NotBeSameAs(command, "the live tree is swapped for a cache clone");
        plan.QueryCommand.PreparedCondition.Should().BeNull(
            "the packed IR stream carries the predicate identity");
        plan.QueryCommand.SelectList.Should().NotBeNull();
        plan.QueryCommand.SelectList!.Should().OnlyContain(column => column.Expression == null,
            "projection expressions are carried by the IR stream");
        plan.QueryCommand.EntityType.Should().Be(typeof(SimpleEntity), "metadata remains on the skeleton");
        plan.GetHashCode().Should().Be(hash, "plan identity must survive the cache-version swap");
    }

    [Fact]
    public void StoredKey_ShouldMatchAFreshEqualCommand()
    {
        using var ctx = CreateSqlServerContext();
        var stored = new QueryPlan(Prepare(SimpleShape(ctx)), null).GetCacheVersion();
        var equal = new QueryPlan(Prepare(SimpleShape(ctx)), null);
        var different = new QueryPlan(
            Prepare(ctx.From<SimpleEntity>().Where(x => x.Id > 11).Select(x => x.Id)), null);

        stored.Equals(equal).Should().BeTrue("the stored packed stream must match the fresh command");
        stored.GetHashCode().Should().Be(equal.GetHashCode(), "equal keys must hash alike");
        stored.Equals(different).Should().BeFalse("a different predicate must not match the stored key");
    }

    [Fact]
    public void PreparedCommand_ShouldReuseItsProgramForLookup()
    {
        using var ctx = CreateSqlServerContext();
        var storedCommand = Prepare(SimpleShape(ctx));
        var stored = QueryCommand.PreparedShape.Capture(storedCommand);

        stored.Should().NotBeNull();
        stored!.Packed.Should().NotBeNull("the publication form keeps the packed stream");

        var equalCommand = Prepare(SimpleShape(ctx));
        var analysis = equalCommand.Prep!.Analysis!;
        var key = equalCommand.GetOrCreatePlanKey(null);
        key.GetHashCode().Should().Be(analysis.Shape!.Fingerprint);
        equalCommand.GetOrCreatePlanKey(null).Should().BeSameAs(key);
        equalCommand.Prep.Analysis.Should().BeSameAs(analysis);
        stored.MatchesCommand(equalCommand).Should().BeTrue(
            "the fresh command stream must match the stored packed stream");
        QueryCommand.PreparedShape.MatchesCommand(stored.Packed!, equalCommand).Should().BeTrue();
    }

    private sealed class TrackingConverter : IPropertyValueConverter
    {
        public Type ProviderType => typeof(int);
        public bool ConvertsNulls => false;
        public object? ConvertToProvider(object? model) => model;
        public object? ConvertFromProvider(object? provider) => provider;
    }

    [Fact]
    public void StoredKey_ShouldNotOwnTheColumnConverter()
    {
        var (key, converter) = Build();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        converter.IsAlive.Should().BeFalse("the packed IR key stores the converter's identity token only");
        GC.KeepAlive(key);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static (QueryPlan Key, WeakReference Converter) Build()
        {
            using var ctx = CreateSqlServerContext();
            var command = Prepare(SimpleShape(ctx));
            var instance = new TrackingConverter();
            command.SelectList![0].ProviderType = typeof(int);
            command.SelectList[0].Converter = instance;
            var plan = new QueryPlan(command, null).GetCacheVersion();
            return (plan, new WeakReference(instance));
        }
    }

    [Fact]
    public void StoredKey_ShouldKeepCteMetadataButClearTheBodies()
    {
        using var ctx = CreateSqlServerContext();
        var recent = ctx.From<SimpleEntity>().Where(c => c.Id > 1).Select(c => new { c.Id });
        var command = ctx.With("recent", recent)
            .From("recent")
            .Join(ctx.From<SimpleEntity>(), (r, s) => r["id"].AsInt == s.Id)
            .Select(p => p.Item1["id"].AsInt);
        command.PrepareCommand(false, TestContext.Current.CancellationToken);

        var plan = new QueryPlan(command, null);
        plan.GetCacheVersion();

        plan.QueryCommand.Ctes.Should().NotBeNullOrEmpty("the skeleton keeps the declaration names");
        plan.QueryCommand.Ctes![0].Name.Should().Be("recent");
        plan.QueryCommand.Ctes[0].Query.PreparedCondition.Should().BeNull(
            "the CTE body expression graph is carried by the IR stream");
    }

    [Fact]
    public void StoredKey_ShouldPromoteACommandWithPreparedComponents()
    {
        using var ctx = CreateSqlServerContext();
        var command = Prepare(SimpleShape(ctx));
        command.PreparedComponents = [new TestQueryComponentDescriptor("group", 11)];

        var plan = new QueryPlan(command, null);
        var hash = plan.GetHashCode();
        plan.GetCacheVersion();

        plan.QueryCommand.PreparedCondition.Should().BeNull(
            "the packed IR stream carries the predicate identity");
        plan.QueryCommand.PreparedComponents.Should().ContainSingle(
            "descriptors stay as immutable metadata on the skeleton");
        plan.GetHashCode().Should().Be(hash, "plan identity must survive the cache-version swap");

        var equal = Prepare(SimpleShape(ctx));
        equal.PreparedComponents = [new TestQueryComponentDescriptor("group", 11)];
        plan.Equals(new QueryPlan(equal, null)).Should().BeTrue(
            "the descriptor token reproduces the legacy component contract");
    }

    [Fact]
    public void ParentAnalysis_ShouldRebuildWhenNestedCteBodyIsReprepared()
    {
        using var ctx = CreateSqlServerContext();
        var body = ctx.From<SimpleEntity>().Where(c => c.Id > 1).Select(c => new { c.Id });
        var command = ctx.With("recent", body)
            .From("recent")
            .Join(ctx.From<SimpleEntity>(), (r, s) => r["id"].AsInt == s.Id)
            .Select(p => p.Item1["id"].AsInt);
        command.PrepareCommand(false, TestContext.Current.CancellationToken);

        var parentAnalysis = command.Prep!.Analysis!;
        var bodyAnalysis = body.Prep!.Analysis!;
        command.EnsureAnalysis().Should().BeSameAs(parentAnalysis,
            "an unchanged nested preparation keeps the parent analysis");

        body.ResetPreparation();
        body.PrepareCommand(false, TestContext.Current.CancellationToken);
        body.Prep!.Analysis.Should().NotBeSameAs(bodyAnalysis);

        var rebuilt = command.EnsureAnalysis();
        rebuilt.Should().NotBeSameAs(parentAnalysis,
            "the parent folded the old body stream in; a re-prepared body must invalidate it");
        command.EnsureAnalysis().Should().BeSameAs(rebuilt,
            "the rebuilt parent analysis is stable for the new body preparation");
    }

    [Fact]
    public void ParentAnalysis_ShouldStayStableForRecursiveCteShape()
    {
        using var ctx = CreateSqlServerContext();
        var anchor = ctx.From<SimpleEntity>().Where(s => s.Id == 1).Select(s => s.Id);
        var step = ctx.From("nums").Where(t => t["n"].AsInt < 5).Select(t => t["n"].AsInt + 1);
        var command = ctx.WithRecursive("nums", anchor.UnionAll(step)).From("nums").Select(t => t["n"].AsInt);
        command.PrepareCommand(false, TestContext.Current.CancellationToken);

        var analysis = command.Prep!.Analysis!;
        command.EnsureAnalysis().Should().BeSameAs(analysis,
            "the recursive step reaches the anchor/body graph without a cycle or a spurious rebuild");
        command.EnsureAnalysis().Should().BeSameAs(analysis);
    }
}
