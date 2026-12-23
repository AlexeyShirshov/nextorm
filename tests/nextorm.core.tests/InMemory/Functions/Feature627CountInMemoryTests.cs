using FluentAssertions;

namespace NextORM.Core.Tests;

/// <summary>
/// #627 in-memory arm (QFN-001): <c>Sql.count()</c> in a projection without
/// <c>GroupBy</c> or pagination counts all rows of the filtered query.
/// </summary>
public class Feature627CountInMemoryTests
{
    private readonly InMemoryRepository _sut;

    public Feature627CountInMemoryTests(InMemoryRepository sut) => _sut = sut;

    [Fact]
    public void Qfn001Mem_CountProjectionWithoutGroupBy_CountsAllFilteredRows()
    {
        _sut.SimpleEntity.WithData(new[]
        {
            new SimpleEntity { Id = 1 },
            new SimpleEntity { Id = 2 },
            new SimpleEntity { Id = 3 },
        });

        var filtered = _sut.SimpleEntity
            .Where(row => row.Id > 1)
            .Select(row => SqlFunctions.Sql.count())
            .ToList();
        var all = _sut.SimpleEntity
            .Select(row => SqlFunctions.Sql.count())
            .ToList();

        filtered.Should().ContainSingle().Which.Should().Be(2);
        all.Should().ContainSingle().Which.Should().Be(3);
    }
}
