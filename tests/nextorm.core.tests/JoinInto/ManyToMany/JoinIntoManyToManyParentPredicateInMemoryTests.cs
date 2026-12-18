using FluentAssertions;
using NextORM.Core;

namespace NextORM.Core.Tests;

/// <summary>
/// In-memory many-to-many <c>JoinInto</c> with a parent-dependent caller predicate: the same seeded
/// parents make the predicate true for one parent and false for the others, so a condition that ignored
/// the parent side would produce a different tag list. The two tests pin the exact per-parent collections
/// for each truth value of the predicate.
/// </summary>
public class JoinIntoManyToManyParentPredicateInMemoryTests
{
    public JoinIntoManyToManyParentPredicateInMemoryTests() => DataContextCache.Clear();

    public sealed class ParentPredicateParent
    {
        public int Id { get; set; }
        public ICollection<ParentPredicateTag> Tags { get; set; } = new List<ParentPredicateTag>();
    }

    public sealed class ParentPredicateTag
    {
        public int Id { get; set; }
    }

    public sealed class ParentPredicateLink
    {
        public int ParentId { get; set; }
        public int TagId { get; set; }
    }

    private static InMemoryDataContext CreateContext()
    {
        var context = new InMemoryDataContext();
        context.From<ParentPredicateParent>(b => b
                .HasManyThrough<ParentPredicateTag, ParentPredicateLink, int, int>(
                    p => p.Tags, p => p.Id, l => l.ParentId, t => t.Id, l => l.TagId))
            .WithData(new[]
            {
                new ParentPredicateParent { Id = 1 },
                new ParentPredicateParent { Id = 2 },
                new ParentPredicateParent { Id = 3 },
            });
        context.From<ParentPredicateTag>().WithData(new[]
        {
            new ParentPredicateTag { Id = 100 },
            new ParentPredicateTag { Id = 101 },
            new ParentPredicateTag { Id = 102 },
        });
        context.From<ParentPredicateLink>().WithData(new[]
        {
            new ParentPredicateLink { ParentId = 1, TagId = 100 },
            new ParentPredicateLink { ParentId = 1, TagId = 101 },
            new ParentPredicateLink { ParentId = 2, TagId = 102 },
        });
        return context;
    }

    [Fact]
    public void ParentPredicateTrueForOneParent_ShouldFilterOtherParents()
    {
        using var context = CreateContext();

        var parents = context.From<ParentPredicateParent>()
            .JoinInto(context.From<ParentPredicateTag>(), (p, t) => p.Id == 1, p => p.Tags)
            .OrderBy(p => p.Id)
            .ToList();

        parents.Select(p => p.Id).Should().Equal(new[] { 1, 2, 3 });
        parents[0].Tags.Select(t => t.Id).OrderBy(id => id).Should().Equal(new[] { 100, 101 },
            "the predicate is true for parent 1");
        parents[1].Tags.Should().BeEmpty("the predicate is false for parent 2");
        parents[2].Tags.Should().BeEmpty("the predicate is false for parent 3");
    }

    [Fact]
    public void ParentPredicateTrueForSecondParent_ShouldSelectOnlyThatParentsTags()
    {
        using var context = CreateContext();

        var parents = context.From<ParentPredicateParent>()
            .JoinInto(context.From<ParentPredicateTag>(), (p, t) => p.Id == 2, p => p.Tags)
            .OrderBy(p => p.Id)
            .ToList();

        parents.Select(p => p.Id).Should().Equal(new[] { 1, 2, 3 });
        parents[0].Tags.Should().BeEmpty("the predicate is false for parent 1");
        parents[1].Tags.Select(t => t.Id).OrderBy(id => id).Should().Equal(new[] { 102 },
            "the predicate is true for parent 2");
        parents[2].Tags.Should().BeEmpty("the predicate is false for parent 3");
    }
}
