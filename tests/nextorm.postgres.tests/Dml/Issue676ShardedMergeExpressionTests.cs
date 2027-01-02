using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Postgres.Tests;

public sealed class Issue676ShardedMergeExpressionTests
{
    private const string Endpoint = "Host=offline.invalid;Database=batch_test";

    [Fact]
    public void ShardedMergeExpressionCanBeDeclaredBeforeItsScope()
    {
        using var context = CreateContext();
        var batch = context.CreateBatchBuilder();

        FluentActions.Invoking(() =>
            batch.Merge(context.CreateMergeBuilder<BucketRow>().Using(new BucketRow { Id = 1, Value = 9 })
                .OnKeys().WhenMatchedUpdate((target, source) => new { source.Value }).WhenNotMatchedInsert()))
            .Should().NotThrow();
    }

    [Fact]
    public void StandaloneShardedMergeExpressionStillRejectsUnresolvedBucket()
    {
        using var context = CreateContext();
        var merge = context.CreateMergeBuilder<BucketRow>().Using(new BucketRow { Id = 1, Value = 9 })
            .OnKeys().WhenMatchedUpdate((target, source) => new { source.Value }).WhenNotMatchedInsert();

        FluentActions.Invoking(() => merge.Merge()).Should().Throw<InvalidOperationException>()
            .WithMessage("*sharded*");
    }

    [Fact]
    public void UnscopedBatchRejectsUnresolvedMergeExpressionBeforeSendingSql()
    {
        using var context = CreateContext();
        var batch = context.CreateBatchBuilder()
            .Merge(context.CreateMergeBuilder<BucketRow>().Using(new BucketRow { Id = 1, Value = 9 })
                .OnKeys().WhenMatchedUpdate((target, source) => new { source.Value }).WhenNotMatchedInsert())
            .AddQuery(context.From("batch_row").Select(row => row["id"].AsInt));

        FluentActions.Invoking(() => batch.Execute()).Should().Throw<InvalidOperationException>()
            .WithMessage("*AcrossBuckets*");
    }

    private static PostgresDataSession CreateContext()
    {
        var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
        topology.AddShard("one", Endpoint);
        return new PostgresDataSession(new DataSessionBuilder().UseSharding(topology)
            .UseDataRouting(routing => routing.UseDefaultTopology("main", Endpoint)));
    }

    [Table("batch_row")]
    [ShardKey(nameof(Id))]
    private sealed class BucketRow
    {
        [Key] public int Id { get; set; }
        public int Value { get; set; }
    }
}
