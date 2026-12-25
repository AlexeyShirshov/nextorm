using FluentAssertions;
using NextORM.Core;

namespace NextORM.Core.Tests;

/// <summary>
/// In-memory <c>JoinInto</c> pair-command re-rooting: a parent <c>Where</c>/<c>OrderBy</c>/<c>GroupBy</c>
/// <c>/Having</c> written against the parent entity is re-rooted onto the denormalized projection
/// parameter (<c>Item1</c>) when the pair command is built for the in-memory provider
/// (<c>EntityBuilder.CreatePairCommand</c>). These tests pin that the re-rooted lambdas keep filtering
/// and ordering the stitched parents exactly as the parent-typed originals did, and that a re-rooted
/// group/having pair command reaches the in-memory grouping engine (which rejects projection-less
/// grouping) instead of failing during command creation.
/// </summary>
public class JoinIntoPairCommandInMemoryTests
{
    public sealed class PairParent
    {
        public int Id { get; set; }
        public ICollection<PairChild> Children { get; set; } = new List<PairChild>();
    }

    public sealed class PairChild
    {
        public int Id { get; set; }
        public int ParentId { get; set; }
    }

    private static InMemoryDataContext CreateContext()
    {
        var context = new InMemoryDataContext();
        context.From<PairParent>(b => b.HasMany(p => p.Children, c => c.ParentId));
        context.From<PairParent>().WithData(new[]
        {
            new PairParent { Id = 1 },
            new PairParent { Id = 2 },
            new PairParent { Id = 3 },
        });
        context.From<PairChild>().WithData(new[]
        {
            new PairChild { Id = 10, ParentId = 1 },
            new PairChild { Id = 11, ParentId = 2 },
            new PairChild { Id = 12, ParentId = 2 },
            new PairChild { Id = 13, ParentId = 3 },
        });
        return context;
    }

    [Fact]
    public void JoinInto_WithWhereAndOrderBy_FiltersAndOrdersStitchedParents()
    {
        using var context = CreateContext();

        var parents = context.From<PairParent>()
            .Where(p => p.Id > 1)
            .JoinInto(context.From<PairChild>(), (p, c) => p.Id == c.ParentId, p => p.Children)
            .OrderByDescending(p => p.Id)
            .ToList();

        parents.Select(p => p.Id).Should().Equal(new[] { 3, 2 }, "the re-rooted condition drops parent 1 and the re-rooted ordering is descending");
        parents[0].Children.Select(c => c.Id).Should().Equal(13);
        parents[1].Children.Select(c => c.Id).Should().Equal(11, 12);
    }

    [Fact]
    public void JoinInto_WithGroupByAndHaving_ReRootsThenHitsInMemoryGroupingLimit()
    {
        using var context = CreateContext();

        // Building the pair command re-roots the group/having lambdas onto the projection parameter;
        // the in-memory grouping engine then rejects a projection-less GroupBy. The throw therefore
        // proves the re-rooted pair command was created and reached grouping unchanged.
        Action act = () => context.From<PairParent>()
            .JoinInto(context.From<PairChild>(), (p, c) => p.Id == c.ParentId, p => p.Children)
            .GroupBy(p => p.Id)
            .Having(p => p.Id > 1)
            .ToList();

        act.Should().Throw<NotSupportedException>()
            .WithMessage("GroupBy requires a projection in the in-memory provider.");
    }
}
