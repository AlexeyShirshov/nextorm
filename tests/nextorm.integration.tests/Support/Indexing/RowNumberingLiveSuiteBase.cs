using System.Data.Common;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// Cross-provider live facts for positional numbering: the engine assigns 1-based positions over the
/// ordered sequence the caller wrote, paging before the numbering step numbers the page, an empty
/// source yields no rows, the first row is 1, an unordered source is refused with a reason, and the
/// native LINQ provider preserves the CLR's 0-based index semantics.
/// </summary>
public abstract class RowNumberingLiveSuiteBase : ProviderTestSuite
{
    [Fact]
    public void BuilderIndex_Ordered_IsOneBased()
    {
        var rows = _sut.SimpleEntity.OrderBy(x => x.Id).Index().ToList();

        rows.Should().HaveCount(10);
        rows.Select(row => row.Index).Should().Equal(Enumerable.Range(1, 10));
        rows.Select(row => row.Item.Id).Should().Equal(Enumerable.Range(1, 10));
    }

    [Fact]
    public void BuilderIndex_Paged_NumbersThePage()
    {
        var rows = _sut.SimpleEntity.OrderBy(x => x.Id).Page(3, 2).Index().ToList();

        rows.Select(row => row.Index).Should().Equal(1, 2, 3);
        rows.Select(row => row.Item.Id).Should().Equal(3, 4, 5);
    }

    [Fact]
    public void BuilderIndex_AfterUnion_NumbersTheSetResult()
    {
        var union = _sut.SimpleEntity.Where(x => x.Id <= 2)
            .Union(_sut.SimpleEntity.Where(x => x.Id > 8))
            .OrderBy(x => x.Id);

        var rows = union.Index().ToList();

        rows.Select(row => row.Index).Should().Equal(1, 2, 3, 4);
        rows.Select(row => row.Item.Id).Should().Equal(1, 2, 9, 10);
    }

    [Fact]
    public void BuilderIndex_PageAfterNumbering_KeepsPositions()
    {
        var numbered = _sut.SimpleEntity.OrderBy(x => x.Id).Index();
        var rows = numbered.Page(3, 2).ToList();

        rows.Select(row => row.Index).Should().Equal(3, 4, 5);
        rows.Select(row => row.Item.Id).Should().Equal(3, 4, 5);
    }

    [Fact]
    public void BuilderIndex_Empty_NoRows()
    {
        var rows = _sut.SimpleEntity.Where(x => x.Id > 100).OrderBy(x => x.Id).Index().ToList();
        rows.Should().BeEmpty();
    }

    [Fact]
    public void BuilderIndex_SingleRow_IsOne()
    {
        var rows = _sut.SimpleEntity.Where(x => x.Id == 7).OrderBy(x => x.Id).Index().ToList();
        rows.Should().ContainSingle();
        rows[0].Index.Should().Be(1);
        rows[0].Item.Id.Should().Be(7);
    }

    [Fact]
    public void BuilderIndex_Unordered_Refuses()
    {
        var act = () => _sut.SimpleEntity.Index().ToList();
        act.Should().Throw<NotSupportedException>().WithMessage("*ordered source*");
    }

    [Fact]
    public void BuilderWhereIndexed_ItemOnlyProjection_NoRankLeak()
    {
        var filtered = _sut.SimpleEntity.OrderBy(x => x.Id).WhereIndexed((x, i) => i % 2 == 1);
        var command = _sut.From(filtered).Select(x => new { x.Id });
        var rows = command.ToList();

        rows.Select(row => row.Id).Should().Equal(1, 3, 5, 7, 9);
        var sql = Sql(command);
        var outerProjection = sql[..sql.IndexOf(" from (", StringComparison.Ordinal)];
        outerProjection.Should().NotContain("__nextorm_rn");
    }

    [Fact]
    public void ProviderUnordered_RefusesWithOrderedReason()
    {
        var query = _sut.SimpleEntity.AsQueryable().Select((x, i) => new { x.Id, Position = i });

        var act = () => query.ToList();

        act.Should().Throw<NotSupportedException>().WithMessage("*ordered source*");
    }

    [Fact]
    public void BuilderSelectIndexed_PagingOnEitherSideOfNumbering()
    {
        var before = _sut.SimpleEntity.OrderBy(x => x.Id).Page(3, 2)
            .SelectIndexed((x, i) => new { x.Id, Position = i })
            .ToList();
        before.Select(row => row.Position).Should().Equal(1, 2, 3);
        before.Select(row => row.Id).Should().Equal(3, 4, 5);

        var numbered = _sut.SimpleEntity.OrderBy(x => x.Id)
            .SelectIndexed((x, i) => new { x.Id, Position = i });
        var after = numbered.Page(3, 2).ToList();
        after.Select(row => row.Position).Should().Equal(3, 4, 5);
        after.Select(row => row.Id).Should().Equal(3, 4, 5);
    }

    [Fact]
    public void BuilderSelectIndexed_UsesOneBasedPositions()
    {
        var rows = _sut.SimpleEntity.OrderBy(x => x.Id)
            .SelectIndexed((x, i) => new { x.Id, Position = i })
            .ToList();

        rows.Select(row => row.Position).Should().Equal(Enumerable.Range(1, 10));
    }

    [Fact]
    public void BuilderWhereIndexed_FiltersOnPosition()
    {
        var rows = _sut.SimpleEntity.OrderBy(x => x.Id)
            .WhereIndexed((x, i) => i % 2 == 1)
            .ToList();

        rows.Select(row => row.Id).Should().Equal(1, 3, 5, 7, 9);
    }

    private string Sql<T>(QueryCommand<T> command)
        => ((DbPreparedQueryCommand<T>)_sut.DataProvider.GetPreparedQueryCommand(command, false, false, CancellationToken.None))
            .DbCommand.CommandText;

    [Fact]
    public void LinqIndexedSelect_UsesZeroBasedLinqIndex()
    {
        var rows = _sut.SimpleEntity.AsQueryable().OrderBy(x => x.Id)
            .Select((x, i) => new { x.Id, Position = i })
            .ToList();

        rows.Select(row => row.Position).Should().Equal(Enumerable.Range(0, 10));
    }

    [Fact]
    public void LinqIndexedWhere_FiltersOnZeroBasedLinqIndex()
    {
        var rows = _sut.SimpleEntity.AsQueryable().OrderBy(x => x.Id)
            .Where((x, i) => i % 2 == 0)
            .ToList();

        rows.Select(row => row.Id).Should().Equal(1, 3, 5, 7, 9);
    }

    [Fact]
    public void LinqIndex_ReturnsTupleWithZeroBasedIndex()
    {
        var rows = _sut.SimpleEntity.AsQueryable().OrderBy(x => x.Id).Index().ToList();

        rows.Should().HaveCount(10);
        rows.Select(row => row.Index).Should().Equal(Enumerable.Range(0, 10));
        rows.Select(row => row.Item.Id).Should().Equal(Enumerable.Range(1, 10));
    }

    [Fact]
    public void LinqIndex_Select_KeepsEngineNumbering()
    {
        var rows = _sut.SimpleEntity.AsQueryable().OrderBy(x => x.Id)
            .Index().Select(row => new { row.Item.Id, row.Index })
            .ToList();

        rows.Select(row => row.Index).Should().Equal(Enumerable.Range(0, 10));
        rows.Select(row => row.Id).Should().Equal(Enumerable.Range(1, 10));
    }

    [Fact]
    public void LinqIndex_Paged_IsZeroBasedOnPage()
    {
        var rows = _sut.SimpleEntity.AsQueryable().OrderBy(x => x.Id).Skip(2).Take(3).Index().ToList();

        rows.Select(row => row.Index).Should().Equal(0, 1, 2);
        rows.Select(row => row.Item.Id).Should().Equal(3, 4, 5);
    }
}
