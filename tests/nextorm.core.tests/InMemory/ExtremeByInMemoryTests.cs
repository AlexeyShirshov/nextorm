using FluentAssertions;
using NextORM.Core;

namespace NextORM.Core.Tests;

/// <summary>
/// Issue #509 in-memory arm: the engine extremum-by-key operation (<c>MaxBy</c>/<c>MinBy</c> on
/// builder and command) and its native LINQ provider mapping, including pinned tie (first in
/// source order), NULL-key (null is smallest) and empty-source semantics.
/// </summary>
public class ExtremeByInMemoryTests
{
    private static EntityBuilder<AvgFixture> Source(params AvgFixture[] rows)
    {
        // The context must outlive the returned builder, so it is intentionally not disposed here.
        var context = new InMemoryDataContext();
        return context.From<AvgFixture>().WithData(rows);
    }

    private static AvgFixture Row(int id, int score, int? nullableScore = null)
        => new() { Id = id, I = score, NI = nullableScore };

    [Fact]
    public void Engine_MaxBy_ReturnsWholeElementWithGreatestKey()
    {
        var source = Source(Row(1, 3), Row(2, 9), Row(3, 5));

        var result = source.MaxBy(row => row.I).First();

        result.Id.Should().Be(2);
        source.MaxBy(row => row.I).ToList().Should().ContainSingle();
    }

    [Fact]
    public void Engine_MinBy_ReturnsWholeElementWithSmallestKey()
    {
        var source = Source(Row(1, 3), Row(2, 9), Row(3, 5));

        source.MinBy(row => row.I).First().Id.Should().Be(1);
    }

    [Fact]
    public void Engine_SingleRow_ReturnsThatRowForBothDirections()
    {
        var source = Source(Row(7, 4));

        source.MaxBy(row => row.I).First().Id.Should().Be(7);
        source.MinBy(row => row.I).First().Id.Should().Be(7);
    }

    [Fact]
    public void Engine_EmptySource_YieldsEmptyResult()
    {
        var source = Source();

        source.MaxBy(row => row.I).ToList().Should().BeEmpty();
        source.MinBy(row => row.I).ToList().Should().BeEmpty();
        source.MaxBy(row => row.I).FirstOrDefault().Should().BeNull();
        FluentActions.Invoking(() => source.MinBy(row => row.I).First())
            .Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Engine_Ties_ReturnFirstRowInSourceOrder()
    {
        var source = Source(Row(3, 5), Row(1, 5), Row(2, 5), Row(4, 1));

        source.MaxBy(row => row.I).First().Id.Should().Be(3);
        source.MinBy(row => row.I).First().Id.Should().Be(4);
    }

    [Fact]
    public void Engine_TiesAfterOrderBy_ReturnFirstRowInThatOrder()
    {
        var source = Source(Row(3, 5), Row(1, 5), Row(2, 5));

        source.OrderBy(row => row.Id).MaxBy(row => row.I).First().Id.Should().Be(1);
        source.OrderByDescending(row => row.Id).MinBy(row => row.I).First().Id.Should().Be(3);
    }

    [Fact]
    public void Engine_NullKeys_CountAsSmallest()
    {
        var source = Source(Row(1, 0, null), Row(2, 0, 7), Row(3, 0, 2));

        source.MaxBy(row => row.NI).First().Id.Should().Be(2);
        source.MinBy(row => row.NI).First().Id.Should().Be(1);
    }

    [Fact]
    public void Engine_AllNullKeys_ReturnFirstRowInSourceOrder()
    {
        var source = Source(Row(5, 0, null), Row(6, 0, null));

        source.MaxBy(row => row.NI).First().Id.Should().Be(5);
        source.MinBy(row => row.NI).First().Id.Should().Be(5);
    }

    [Fact]
    public void Engine_WhereComposition_TakesExtremumOverFilteredSource()
    {
        var source = Source(Row(1, 3), Row(2, 9), Row(3, 5));

        source.Where(row => row.I < 9).MaxBy(row => row.I).First().Id.Should().Be(3);
        source.Where(row => row.I > 3).MinBy(row => row.I).First().Id.Should().Be(3);
    }

    [Fact]
    public void Engine_PagedSource_RefusesWithReason()
    {
        var source = Source(Row(1, 3), Row(2, 9));

        FluentActions.Invoking(() => source.Limit(1).MaxBy(row => row.I))
            .Should().Throw<NotSupportedException>().WithMessage("*paged*");
    }

    [Fact]
    public void Engine_CommandMaxBy_AppliesExtremumAndWhere()
    {
        using var context = new InMemoryDataContext();
        var command = context.From<AvgFixture>().WithData([Row(1, 3), Row(2, 9), Row(3, 5)])
            .Where(row => row.Id != 2).ToCommand();

        command.MaxBy(row => row.I).First().Id.Should().Be(3);
        command.MinBy(row => row.I).First().Id.Should().Be(1);
    }

    [Fact]
    public void Engine_NonOrderableKey_RefusesWithReason()
    {
        var source = Source(Row(1, 3));

        FluentActions.Invoking(() => source.MaxBy(row => row))
            .Should().Throw<NotSupportedException>().WithMessage("*orderable scalar*");

        FluentActions.Invoking(() => source.MaxBy<int>(null!))
            .Should().Throw<ArgumentNullException>().WithParameterName("keySelector");
    }

    [Fact]
    public void Provider_MaxByMinBy_ReturnExtremalElements()
    {
        var root = Source(Row(1, 3), Row(2, 9), Row(3, 5)).AsQueryable();

        root.MaxBy(row => row.I)!.Id.Should().Be(2);
        root.MinBy(row => row.I)!.Id.Should().Be(1);
    }

    [Fact]
    public void Provider_WhereAndOrderByComposition_HonorsFilteredAndOrderedSource()
    {
        var root = Source(Row(3, 5), Row(1, 5), Row(2, 5)).AsQueryable();

        root.Where(row => row.I < 9).MaxBy(row => row.I)!.Id.Should().Be(3);
        root.OrderBy(row => row.Id).MaxBy(row => row.I)!.Id.Should().Be(1);
        root.OrderByDescending(row => row.Id).MinBy(row => row.I)!.Id.Should().Be(3);
    }

    [Fact]
    public void Provider_SelectComposition_TakesExtremumOverProjectedElements()
    {
        var root = Source(Row(1, 3), Row(2, 9), Row(3, 5)).AsQueryable();

        var result = root.Select(row => new { row.Id, row.I }).MaxBy(row => row.I)!;

        result.Id.Should().Be(2);
        result.I.Should().Be(9);
    }

    [Fact]
    public void Provider_NullKeys_FollowComparerDefaultSemantics()
    {
        var root = Source(Row(1, 0, null), Row(2, 0, 7), Row(3, 0, 2)).AsQueryable();

        root.MaxBy(row => row.NI)!.Id.Should().Be(2);
        root.MinBy(row => row.NI)!.Id.Should().Be(1);
    }

    [Fact]
    public void Provider_EmptySource_MaxByThrowsOrDefaultReturnsDefault()
    {
        var root = Source().AsQueryable();

        FluentActions.Invoking(() => root.MaxBy(row => row.I))
            .Should().Throw<InvalidOperationException>().WithMessage("*no elements*");
        FluentActions.Invoking(() => root.MinBy(row => row.I))
            .Should().Throw<InvalidOperationException>().WithMessage("*no elements*");
        root.MaxByOrDefault(row => row.I).Should().BeNull();
        root.MinByOrDefault(row => row.I).Should().BeNull();
    }

    [Fact]
    public void Provider_ComparerOverloads_RefuseWithReason()
    {
        var root = Source(Row(1, 3)).AsQueryable();

        FluentActions.Invoking(() => root.MaxBy(row => row.I, Comparer<int>.Default))
            .Should().Throw<NotSupportedException>().WithMessage("*comparer*");
#pragma warning disable SYSLIB0061 // The obsolete IComparer<TSource> overload must still refuse explicitly.
        FluentActions.Invoking(() => root.MinBy(row => row.I, Comparer<AvgFixture>.Default))
            .Should().Throw<NotSupportedException>().WithMessage("*comparer*");
#pragma warning restore SYSLIB0061
    }

    [Fact]
    public void Provider_UntypedExecute_MaxByReturnsBoxedElement()
    {
        var root = Source(Row(1, 3), Row(2, 9)).AsQueryable();

        root.Provider.Execute(ExtractMaxByCall(root)).Should().BeOfType<AvgFixture>()
            .Which.Id.Should().Be(2);
    }

    private static System.Linq.Expressions.MethodCallExpression ExtractMaxByCall(IQueryable<AvgFixture> root)
    {
        System.Linq.Expressions.Expression<Func<IQueryable<AvgFixture>, AvgFixture?>> expression =
            rows => rows.MaxBy(row => row.I);
        var body = (System.Linq.Expressions.MethodCallExpression)expression.Body;
        return body.Update(null, [root.Expression, .. body.Arguments.Skip(1)])!;
    }
}
