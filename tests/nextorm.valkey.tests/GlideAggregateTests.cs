using FluentAssertions;
using Valkey.Glide;
using Xunit;

namespace NextORM.Valkey.Tests;

public sealed class GlideAggregateTests
{
    [Fact]
    public void DecodesEveryGlideOutputRowWithoutDroppingTheFirst()
    {
        object?[] page =
        [
            new Dictionary<GlideString, object?> { [new("members")] = 2L },
            new Dictionary<GlideString, object?> { [new("members")] = 1L }
        ];

        GlideAggregate.DecodePage(page, 2).Select(row => row["members"]).Should().Equal(2L, 1L);
        GlideAggregate.DecodePage(Array.Empty<object?>(), 1).Should().BeEmpty();
    }

    [Fact]
    public void RejectsWindowsThatExceedTheLimitAndRowsThatAreNotGlideMaps()
    {
        var row = new Dictionary<GlideString, object?> { [new("members")] = 2L };
        var oversized = () => GlideAggregate.DecodePage(new object?[] { row, row }, 1);
        var notAMap = () => GlideAggregate.DecodePage(new object?[] { 1L, row }, 2);

        oversized.Should().Throw<InvalidDataException>().WithMessage("*FT.AGGREGATE*result window or row layout*");
        notAMap.Should().Throw<InvalidDataException>().WithMessage("*FT.AGGREGATE*result window or row layout*");
    }
}
