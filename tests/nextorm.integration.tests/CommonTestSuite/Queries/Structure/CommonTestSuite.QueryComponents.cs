using FluentAssertions;
using NextORM.Core;
using NextORM.QueryComponents;

namespace NextORM.Integration.Tests;

public sealed class ExtremaProjectionDto
{
    public int Id { get; set; }
    public string Label { get; set; } = string.Empty;
}

public abstract partial class CommonTestSuite
{
    private EntityBuilder<ExtremaEntity> ExternalExtrema => _sut.DataProvider.From<ExtremaEntity>();

    private static void AssertIds(IEnumerable<ExtremaEntity> rows, params int[] ids)
        => rows.Select(e => e.Id).OrderBy(id => id).Should().Equal(ids);

    [Fact]
    public void QueryComponents_MinOne_MaxAll_ShouldSelectExtremeRows()
    {
        var externalMin = ExternalExtrema.ExternalSelectWhereMin(e => e.Score).ToList();
        externalMin.Select(e => e.Score).Should().Equal(1);

        var externalMax = ExternalExtrema.ExternalSelectWhereMax(e => e.Score, ExtremeRowTies.All).ToList();
        AssertIds(externalMax, 3, 4);
    }

    [Fact]
    public void QueryComponents_CompositeValue_ShouldCompareLexicographically()
    {
        var external = ExternalExtrema.ExternalSelectWhereMin(e => new { e.Category, e.Score }).ToList();
        AssertIds(external, 2);

        var externalMax = ExternalExtrema.ExternalSelectWhereMax(e => new { e.Category, e.Score }, ExtremeRowTies.All).ToList();
        AssertIds(externalMax, 9);
    }

    [Fact]
    public void QueryComponents_GroupedSingleAndComposite_ShouldPartitionByKey()
    {
        var external = ExternalExtrema.ExternalSelectWhereMax(e => e.Score, ExtremeRowTies.All, e => e.Category).ToList();
        AssertIds(external, 3, 4, 5, 8, 9);

        var externalComposite = ExternalExtrema.ExternalSelectWhereMin(e => e.Score, ExtremeRowTies.One, e => new { e.Category, e.Label }).ToList();
        AssertIds(externalComposite, 2, 3, 4, 5, 6, 8, 9, 10);
    }

    [Fact]
    public void QueryComponents_NullValueAndNullGroup_ShouldExcludeOnlyNullValues()
    {
        var external = ExternalExtrema.ExternalSelectWhereMax(e => e.Score, ExtremeRowTies.All, e => e.Category).ToList();
        AssertIds(external, 3, 4, 5, 8, 9);
        external.Should().NotContain(e => e.Category == "d");
        external.Should().Contain(e => e.Category == null);
    }

    [Fact]
    public void QueryComponents_CapturedFilter_ShouldApplyBeforeRanking()
    {
        int threshold = 3;
        var external = ExternalExtrema.Where(e => e.Score > threshold).ExternalSelectWhereMin(e => e.Score).ToList();
        external.Should().ContainSingle();
        external[0].Score.Should().Be(4);
    }

    [Fact]
    public void QueryComponents_Projection_ShouldHideRank()
    {
        var external = ExternalExtrema.ExternalSelectWhereMin(e => e.Score, e => new ExtremaProjectionDto { Id = e.Id, Label = e.Label }, ExtremeRowTies.All).ToList();
        external.Select(x => (x.Id, x.Label)).OrderBy(x => x.Id).Should().Equal((6, "six"), (10, "ten"));
    }

    [Fact]
    public void QueryComponents_OuterOrder_ShouldSortSurvivors()
    {
        var external = ExternalExtrema.ExternalSelectWhereMin(e => e.Score, ExtremeRowTies.All).OrderBy(e => e.Id).ThenBy(e => e.Label).ToList();
        external.Select(e => e.Id).Should().Equal(6, 10);
    }

    [Fact]
    public void QueryComponents_Paging_ShouldBeRejected()
    {
        FluentActions.Invoking(() => ExternalExtrema.ExternalSelectWhereMin(e => e.Score).Limit(1).ToList())
            .Should().Throw<BuildSqlCommandException>().WithMessage("*cannot be combined with paging*");
    }

    [Fact]
    public void QueryComponents_SlotReplacement_AndIncompatibility()
    {
        var replaced = ExternalExtrema
            .ExternalSelectWhereMin(e => e.Score)
            .ExternalSelectWhereMax(e => e.Score, ExtremeRowTies.All)
            .ToList();
        AssertIds(replaced, 3, 4);

        var conflicting = ExternalExtrema
            .WithComponent(new ExternalSelectWhereComponent<ExtremaEntity>(
                ExternalExtremeKind.Min,
                (System.Linq.Expressions.Expression<Func<ExtremaEntity, object?>>)(e => e.Score),
                ExtremeRowTies.One,
                null))
            .WithComponent(new ConflictingReshapeComponent<ExtremaEntity>());

        FluentActions.Invoking(() => conflicting.ToList())
            .Should().Throw<Exception>()
            .WithMessage("*exclusive row-source reshape*");
    }

    [Fact]
    public void QueryComponents_WarmCache_CapturedAndPositional_ShouldRebind()
    {
        int threshold = 3;
        var cmd = (QueryCommand<ExtremaEntity>)ExternalExtrema
            .Where(e => e.Score > threshold)
            .ExternalSelectWhereMin(e => e.Score);

        var first = _sut.DataProvider.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None);
        _sut.DataProvider.ToList(first).Should().ContainSingle(e => e.Score == 4);

        threshold = 8;
        var second = _sut.DataProvider.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None);
        _sut.DataProvider.ToList(second).Should().ContainSingle(e => e.Score == 9);

        var positional = (QueryCommand<ExtremaEntity>)ExternalExtrema
            .Where(e => e.Score > SqlFunctions.Parameter<int>(0))
            .ExternalSelectWhereMin(e => e.Score);
        var prepared = _sut.DataProvider.GetPreparedQueryCommand(positional, false, true, CancellationToken.None);
        ((DataContext)_sut.DataProvider).ToList(prepared, new object[] { 3 })
            .Should().ContainSingle(e => e.Score == 4);
        ((DataContext)_sut.DataProvider).ToList(prepared, new object[] { 8 })
            .Should().ContainSingle(e => e.Score == 9);
    }

    [Fact]
    public void QueryComponents_NoComponents_Control_ShouldNotUseRankArtefacts()
    {
        var prepared = (DbPreparedQueryCommand<ExtremaEntity>)_sut.DataProvider.GetPreparedQueryCommand(
            (QueryCommand<ExtremaEntity>)ExternalExtrema.Where(e => e.Category == "a"),
            false,
            true,
            CancellationToken.None);
        var sql = prepared.SqlStmt!;

        sql.Should().NotContainEquivalentOf("row_number");
        sql.Should().NotContainEquivalentOf("__nextorm_ext_rn");
        var rows = _sut.DataProvider.ToList(prepared);
        rows.Should().NotBeEmpty();
    }
}
