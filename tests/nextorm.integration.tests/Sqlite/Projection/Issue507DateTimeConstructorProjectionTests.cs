using FluentAssertions;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// #507: a row-dependent <c>new DateTime(year, month, day)</c> constructor in a SQL projection must
/// translate to a valid dialect date-from-parts expression (or be refused at preparation) instead of
/// rendering invalid SQL that the provider rejects with a syntax error. The seeded
/// <c>simple_entity</c> ids are 1..10, so <c>x.Id % 2 + 1</c> alternates the day between 2 and 1.
/// </summary>
[Collection("Sqlite")]
public sealed class Issue507DateTimeConstructorProjectionTests : ProviderTestSuite
{
    protected override ITestProvider Provider => SqliteTestProvider.Instance;

    private IDataContext Context => _sut.DataProvider;

    [Fact]
    public void DateTimeConstructor_RowDependentDay_ShouldReturnTheConstructedDatePerRow()
    {
        var rows = Context.From<ISimpleEntity>()
            .Where(x => x.Id <= 4)
            .OrderBy(x => x.Id)
            .Select(x => new { x.Id, Day = new DateTime(2024, 1, x.Id % 2 + 1) })
            .ToList();

        rows.Select(x => x.Id).Should().Equal(1, 2, 3, 4);
        rows.Select(x => x.Day).Should().Equal(
            new DateTime(2024, 1, 2),
            new DateTime(2024, 1, 1),
            new DateTime(2024, 1, 2),
            new DateTime(2024, 1, 1));
    }

    [Fact]
    public void DateTimeConstructor_RowDependentTicks_ShouldRefuseAtPreparation()
    {
        var act = () => Context.From<ISimpleEntity>()
            .Select(x => new { Day = new DateTime((long)x.Id) })
            .ToList();

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*row-dependent DateTime constructor is supported only in the new DateTime(year, month, day) form*");
    }
}
