using FluentAssertions;
using NextORM.Core;

namespace NextORM.Core.Tests;

/// <summary>
/// In-memory <c>JoinInto</c> with more than one many-to-many declaration: each declaration appends a
/// junction item followed by its child item to the accumulated projection, so the link edge of a later
/// declaration re-roots its parent onto <c>Item1</c> and the child edge reads that declaration's own
/// junction slot (<c>ItemN</c>) rather than the first junction. These tests pin that both junction pairs
/// are stitched by value when two many-to-many declarations share one parent.
/// </summary>
public class JoinIntoManyToManyMultiDeclarationInMemoryTests
{
    public JoinIntoManyToManyMultiDeclarationInMemoryTests() => DataContextCache.Clear();

    public sealed class MultiParent
    {
        public int Id { get; set; }
        public ICollection<MultiTag> Tags { get; set; } = new List<MultiTag>();
        public ICollection<MultiCategory> Categories { get; set; } = new List<MultiCategory>();
    }

    public sealed class MultiTag
    {
        public int Id { get; set; }
    }

    public sealed class MultiCategory
    {
        public int Id { get; set; }
    }

    public sealed class MultiParentTag
    {
        public int ParentId { get; set; }
        public int TagId { get; set; }
    }

    public sealed class MultiParentCategory
    {
        public int ParentId { get; set; }
        public int CategoryId { get; set; }
    }

    private static InMemoryDataContext CreateContext()
    {
        var context = new InMemoryDataContext();
        context.From<MultiParent>(b => b
                .HasManyThrough<MultiTag, MultiParentTag, int, int>(
                    p => p.Tags, p => p.Id, l => l.ParentId, t => t.Id, l => l.TagId)
                .HasManyThrough<MultiCategory, MultiParentCategory, int, int>(
                    p => p.Categories, p => p.Id, l => l.ParentId, c => c.Id, l => l.CategoryId))
            .WithData(new[]
            {
                new MultiParent { Id = 1 },
                new MultiParent { Id = 2 },
                new MultiParent { Id = 3 },
            });
        context.From<MultiTag>().WithData(new[]
        {
            new MultiTag { Id = 100 },
            new MultiTag { Id = 101 },
            new MultiTag { Id = 102 },
        });
        context.From<MultiCategory>().WithData(new[]
        {
            new MultiCategory { Id = 200 },
            new MultiCategory { Id = 201 },
        });
        context.From<MultiParentTag>().WithData(new[]
        {
            new MultiParentTag { ParentId = 1, TagId = 100 },
            new MultiParentTag { ParentId = 1, TagId = 101 },
            new MultiParentTag { ParentId = 2, TagId = 102 },
        });
        context.From<MultiParentCategory>().WithData(new[]
        {
            new MultiParentCategory { ParentId = 1, CategoryId = 200 },
            new MultiParentCategory { ParentId = 2, CategoryId = 201 },
        });
        return context;
    }

    [Fact]
    public void TwoManyToManyDeclarations_ShouldStitchEachCollectionFromItsOwnJunction()
    {
        using var context = CreateContext();

        var parents = context.From<MultiParent>()
            .JoinInto(context.From<MultiTag>(), (p, t) => p.Id > 0, p => p.Tags)
            .JoinInto(context.From<MultiCategory>(), (p, c) => p.Id > 0 && c.Id != 201, p => p.Categories)
            .OrderBy(p => p.Id)
            .ToList();

        parents.Select(p => p.Id).Should().Equal(new[] { 1, 2, 3 });
        parents[0].Tags.Select(t => t.Id).OrderBy(id => id).Should().Equal(new[] { 100, 101 },
            "the first declaration stitches through its own junction");
        parents[0].Categories.Select(c => c.Id).Should().Equal(new[] { 200 },
            "the second declaration reads its own junction slot and applies its caller predicate");
        parents[1].Tags.Select(t => t.Id).Should().Equal(new[] { 102 });
        parents[1].Categories.Should().BeEmpty("category 201 is excluded by the second predicate");
        parents[2].Tags.Should().BeEmpty();
        parents[2].Categories.Should().BeEmpty();
    }
}
