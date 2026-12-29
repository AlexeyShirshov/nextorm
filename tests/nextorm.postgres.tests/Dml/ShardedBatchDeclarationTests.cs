using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Postgres.Tests;

public sealed class ShardedBatchDeclarationTests
{
    private const string Endpoint = "Host=offline.invalid;Database=batch_test";

    [Fact]
    public void ScopedBatchCanPrepareWithoutConnecting()
    {
        using var context = CreateContext();
        var query = context.From<BucketRow>(new NextORM.Core.MappingVariant("3")).Where(row => row.Value == SqlFunctions.Parameter<int>(0))
            .Select(row => row.Value);

        FluentActions.Invoking(() => context.CreateBatchBuilder().AddQuery(query)
            .AcrossBuckets([new("3"), new("5")]).Prepare()).Should().NotThrow();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShardedMutationCanBeDeclaredBeforeItsScope(bool merge)
    {
        using var context = CreateContext();
        var batch = context.CreateBatchBuilder();

        FluentActions.Invoking(() =>
        {
            if (merge)
                batch.Merge(context.CreateMergeBuilder<BucketRow>().Using(new BucketRow { Id = 1, Value = 9 })
                    .OnKeys().WhenMatchedUpdate().WhenNotMatchedInsert());
            else
                batch.Delete(context.CreateDeleteBuilder<BucketRow>().Where(row => row.Value == 9));
        }).Should().NotThrow();
    }

    [Fact]
    public void StandaloneDeleteStillRejectsAnUnresolvedBucket()
    {
        using var context = CreateContext();
        var delete = context.CreateDeleteBuilder<BucketRow>().Where(row => row.Value == 9);

        FluentActions.Invoking(() => delete.Delete()).Should().Throw<InvalidOperationException>()
            .WithMessage("*sharded*");
    }

    [Fact]
    public void UnscopedBatchRejectsAnUnresolvedDeleteBeforeSendingSql()
    {
        using var context = CreateContext();
        var batch = context.CreateBatchBuilder()
            .Delete(context.CreateDeleteBuilder<BucketRow>().Where(row => row.Value == 9))
            .AddQuery(context.From("batch_row").Select(row => row["id"].AsInt));

        FluentActions.Invoking(() => batch.Execute()).Should().Throw<InvalidOperationException>()
            .WithMessage("*scope the batch with AcrossBuckets*");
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
