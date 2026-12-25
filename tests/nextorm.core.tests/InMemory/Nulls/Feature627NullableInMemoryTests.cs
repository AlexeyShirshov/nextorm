using FluentAssertions;

namespace NextORM.Core.Tests;

/// <summary>
/// #627 in-memory arm (QCC-002): a filter over a nullable property with the
/// <c>??</c> fallback substitutes the fallback for null rows.
/// </summary>
public class Feature627NullableInMemoryTests
{
    private readonly InMemoryRepository _sut;

    public Feature627NullableInMemoryTests(InMemoryRepository sut) => _sut = sut;

    private sealed class NullableRow627
    {
        public int Id { get; set; }
        public int? Score { get; set; }
        public string? Label { get; set; }
    }

    [Fact]
    public void Qcc002Mem_NullableCoalesceFilter_SubstitutesTheFallbackForNullRows()
    {
        _sut.DataProvider.From<NullableRow627>().WithData(new[]
        {
            new NullableRow627 { Id = 1, Score = null, Label = null },
            new NullableRow627 { Id = 2, Score = 42, Label = "alpha" },
            new NullableRow627 { Id = 3, Score = 7, Label = "beta" },
            new NullableRow627 { Id = 4, Score = null, Label = "gamma" },
        });

        var byLabel = _sut.DataProvider.From<NullableRow627>()
            .Where(row => (row.Label ?? "missing") == "missing")
            .Select(row => row.Id)
            .ToList();
        var nullScores = _sut.DataProvider.From<NullableRow627>()
            .Where(row => (row.Score ?? 0) == 0)
            .OrderBy(row => row.Id)
            .Select(row => row.Id)
            .ToList();
        var fallbackScores = _sut.DataProvider.From<NullableRow627>()
            .Where(row => (row.Score ?? 42) == 42)
            .OrderBy(row => row.Id)
            .Select(row => row.Id)
            .ToList();

        byLabel.Should().Equal(1);
        nullScores.Should().Equal(1, 4);
        fallbackScores.Should().Equal(1, 2, 4);
    }
}
