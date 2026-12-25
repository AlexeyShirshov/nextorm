using FluentAssertions;

namespace NextORM.Core.Tests;

public sealed class JoinOuter
{
    public int Id { get; set; }
}

public sealed class JoinInner
{
    public int OuterId { get; set; }
    public string Name { get; set; } = "";
}

public class InMemorySelectManyTests
{
    private readonly InMemoryRepository _sut;

    public InMemorySelectManyTests(InMemoryRepository sut)
    {
        _sut = sut;
        _sut.SimpleEntity.WithData(new[] { new SimpleEntity { Id = 1 }, new SimpleEntity { Id = 2 } });
    }

    [Fact]
    public void SelectMany_ShouldFlatten()
    {
        var items = new[] { 10, 20 };

        var r = _sut.SimpleEntity.SelectMany(_ => items).Select(x => x).ToList();

        r.Should().Equal(10, 20, 10, 20);
    }

    [Fact]
    public void SelectMany_Correlated_ShouldFlattenPerRow()
    {
        var r = _sut.SimpleEntity.SelectMany(x => Enumerable.Range(0, x.Id)).Select(x => x).ToList();

        // Outer 1 -> [0]; outer 2 -> [0, 1].
        r.Should().Equal(0, 0, 1);
    }

    [Fact]
    public void SelectMany_WithResultSelector_ShouldProjectPairs()
    {
        var r = _sut.SimpleEntity
            .SelectMany(x => Enumerable.Range(0, x.Id), (x, n) => x.Id * 10 + n)
            .Select(x => x)
            .ToList();

        r.Should().Equal(10, 20, 21);
    }

    [Fact]
    public void SelectMany_WhereAndSelect_ShouldApplyToFlattenedRows()
    {
        var r = _sut.SimpleEntity
            .SelectMany(x => Enumerable.Range(0, x.Id))
            .Where(n => n > 0)
            .Select(n => new { N = n })
            .ToList();

        r.Should().ContainSingle().Which.N.Should().Be(1);
    }

    [Fact]
    public async Task SelectMany_ToListAsync_ShouldFlatten()
    {
        var r = await _sut.SimpleEntity
            .SelectMany(x => Enumerable.Range(0, x.Id))
            .Select(x => x)
            .ToListAsync();

        r.Should().Equal(0, 0, 1);
    }

    [Fact]
    public async Task NativeQueryableSelectManyUsesInMemoryFlatteningAndNativeAsyncMaterialization()
    {
        var root = _sut.SimpleEntity.AsQueryable();
        var flattened = root.SelectMany(row => Enumerable.Range(0, row.Id));
        flattened.ToArray().Should().Equal(0, 0, 1);

        var projected = root.Where(row => row.Id > 1)
            .SelectMany(row => Enumerable.Range(0, row.Id), (row, value) => row.Id * 10 + value);
        var command = projected.ToQueryCommand();
        (await command.ToListAsync()).Should().Equal(20, 21);
    }

    [Fact]
    public void NativeQueryableGroupJoinPreservesEmptyGroupsAndInnerFilters()
    {
        var outer = _sut.DataProvider.From<JoinOuter>();
        outer.WithData(new[] { new JoinOuter { Id = 1 }, new JoinOuter { Id = 2 } });
        var inner = _sut.DataProvider.From<JoinInner>();
        inner.WithData(new[]
        {
            new JoinInner { OuterId = 1, Name = "keep" },
            new JoinInner { OuterId = 1, Name = "exclude" },
        });

        var query = outer.AsQueryable().GroupJoin(inner.AsQueryable().Where(row => row.Name != "exclude"),
            row => row.Id, row => row.OuterId, (row, matches) => new { row.Id, Count = matches.Count() });

        query.ToArray().Should().Equal(new { Id = 1, Count = 1 }, new { Id = 2, Count = 0 });
    }

    [Fact]
    public void NativeQueryableOuterJoinsUseFilteredOperandsAndKeepDefaultValues()
    {
        var left = _sut.SimpleEntity.AsQueryable().Select(row => row.Id);
        var right = left.Where(id => id == 2).Select(id => id + 1);
        right.ToArray().Should().Equal(3);

        left.LeftJoin(right, id => id + 1, id => id, (id, match) => id * 10 + match)
            .ToQueryCommand().ToArray().Should().Equal(10, 23);
        left.Take(0).RightJoin(right, id => id + 1, id => id, (match, id) => match * 10 + id)
            .ToArray().Should().Equal(3);
        left.LeftJoin(right, id => id == 1 ? (int?)null : id + 1, _ => (int?)null,
            (id, match) => id * 10 + match).ToArray().Should().Equal(10, 20);
    }

    [Fact]
    public async Task NativeQueryableSelectManyComposesAfterProjectedAndPagedCommands()
    {
        var command = _sut.SimpleEntity.OrderBy(row => -row.Id).Select(row => row.Id).Page(1, 1);
        var expected = _sut.DataProvider.From(command)
            .SelectMany(id => Enumerable.Range(0, id + 1), (id, item) => id * 10 + item)
            .Select(value => value).ToArray();
        var query = command.AsQueryable()
            .SelectMany(id => Enumerable.Range(0, id + 1), (id, item) => id * 10 + item);

        expected.Should().Equal(10, 11);
        command.AsQueryable().ToArray().Should().Equal(1);
        command.AsQueryable().Count().Should().Be(1);
        query.ToArray().Should().Equal(expected);
        (await query.ToQueryCommand().ToListAsync()).Should().Equal(expected);
        query.SelectMany(value => new[] { value, -value }).ToArray().Should().Equal(10, -10, 11, -11);
        command.AsQueryable().Take(0).SelectMany(id => new[] { id }).ToArray().Should().BeEmpty();
    }

    [Fact]
    public void NativeQueryableGroupJoinComposesWithProjectedOperandsAndEmptyInner()
    {
        var ids = _sut.SimpleEntity.Select(row => row.Id);
        var left = ids.AsQueryable();
        var right = _sut.SimpleEntity.AsQueryable().Select(row => row.Id + 1);
        var expected = _sut.DataProvider.From(ids)
            .GroupJoin(_sut.DataProvider.From(_sut.SimpleEntity.Select(row => row.Id + 1)),
                id => id, id => id, (id, matches) => new { Id = id, Count = matches.Count() })
            .Select(row => row).ToArray();

        expected.Should().Equal(new { Id = 1, Count = 0 }, new { Id = 2, Count = 1 });
        left.GroupJoin(right, id => id, id => id, (id, matches) => new { Id = id, Count = matches.Count() })
            .ToQueryCommand().ToArray().Should().Equal(expected);
        left.GroupJoin(right.Take(0), id => id, id => id, (id, matches) => matches.Count())
            .ToArray().Should().Equal(0, 0);
    }

    [Fact]
    public async Task NativeQueryableReprojectsAndFiltersAnOrderedPage()
    {
        _sut.SimpleEntity.WithData(Enumerable.Range(1, 5).Select(id => new SimpleEntity { Id = id }).ToArray());
        var input = _sut.SimpleEntity.Select(row => new { row.Id, Value = -row.Id });
        var window = input.OrderByDescending(row => row.Id).Page(3, 1);
        var filtered = _sut.DataProvider.From(window).Where(row => row.Id != 3)
            .Select(row => new { row.Id, row.Value });
        var expected = _sut.DataProvider.From(filtered).Select(row => row.Value).ToArray();
        expected.Should().Equal(-4, -2);

        var query = input.AsQueryable().OrderByDescending(row => row.Id).Skip(1).Take(3)
            .Where(row => row.Id != 3).Select(row => row.Value);
        query.ToArray().Should().Equal(expected);
        (await query.ToQueryCommand().ToListAsync()).Should().Equal(expected);

        var nativePage = window.AsQueryable();
        nativePage.OrderBy(row => row.Id % 2).Select(row => row.Id).ToArray().Should().Equal(4, 2, 3);
        nativePage.Reverse().Select(row => row.Id).ToArray().Should().Equal(2, 3, 4);
        (await nativePage.Reverse().Select(row => row.Id).ToQueryCommand().ToListAsync()).Should().Equal(2, 3, 4);
        nativePage.Last().Id.Should().Be(2);
        nativePage.ElementAt(^2).Id.Should().Be(3);
    }

    [Fact]
    public void NativeQueryableGroupByMaterializesRowsWithNullableKeys()
    {
        var root = _sut.SimpleEntity.AsQueryable();
        var groups = root.GroupBy(row => row.Id == 1 ? (int?)null : row.Id).ToArray();

        groups.Select(group => group.Key).Should().Equal(null, 2);
        groups[0].Select(row => row.Id).Should().Equal(1);
        groups[1].Select(row => row.Id).Should().Equal(2);
        root.Select(row => row.Id).Take(0).ToQueryCommand().ToArray().Should().BeEmpty();
    }

    [Fact]
    public void NativeQueryableGroupByAggregatesProjectedInput()
    {
        var command = _sut.SimpleEntity.Select(row => row.Id * 10);
        var native = _sut.DataProvider.From(command).GroupBy(id => id % 10)
            .Select(id => new { Key = id % 10, Count = SqlFunctions.Sql.count() });
        var grouped = command.AsQueryable().GroupBy(id => id % 10);
        var expected = native.ToArray();

        expected.Should().Equal(new { Key = 0, Count = 2 });
        grouped.Select(group => new { group.Key, Count = group.Count() })
            .ToQueryCommand().ToArray().Should().Equal(expected);
        grouped.Count(group => group.Count() == 2).Should().Be(1);
        grouped.Any(group => group.Count() == 1).Should().BeFalse();
    }

    [Fact]
    public void GroupJoin_ShouldGroupInnerRows()
    {
        var outer = _sut.DataProvider.From<JoinOuter>();
        outer.WithData(new[] { new JoinOuter { Id = 1 }, new JoinOuter { Id = 2 }, new JoinOuter { Id = 3 } });

        var inner = _sut.DataProvider.From<JoinInner>();
        inner.WithData(new[]
        {
            new JoinInner { OuterId = 1, Name = "a" },
            new JoinInner { OuterId = 1, Name = "b" },
            new JoinInner { OuterId = 2, Name = "c" },
        });

        var r = outer
            .GroupJoin(inner, o => o.Id, i => i.OuterId, (o, group) => new { o.Id, Names = group.Select(x => x.Name).ToList() })
            .Select(x => x)
            .ToList();

        r.Should().HaveCount(3);
        r.Single(x => x.Id == 1).Names.Should().Equal("a", "b");
        r.Single(x => x.Id == 2).Names.Should().Equal("c");
        r.Single(x => x.Id == 3).Names.Should().BeEmpty();
    }
}
