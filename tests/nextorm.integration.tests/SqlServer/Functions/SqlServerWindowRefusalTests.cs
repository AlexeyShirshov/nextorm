using FluentAssertions;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// SQL Server window-surface refusals against the live server: the residual
/// <c>percentile</c> member has no OVER form on SQL Server (only the WITHIN GROUP ordered-set
/// surface exists), so the window translation refuses before any SQL reaches the server.
/// </summary>
[Collection("SqlServer")]
public sealed class SqlServerWindowRefusalTests : ProviderTestSuite
{
    protected override ITestProvider Provider => SqlServerTestProvider.Instance;

    [Fact]
    public void PercentileOver_Refuses()
    {
        var act = () => _sut.SimpleEntity
            .Select(x => SqlFunctions.SqlServer.percentile(0.5, x.Id)
                .Over(SqlFunctions.Sql.asc(() => x.Id)))
            .ToList();

        FluentActions.Invoking(act).Should().Throw<NotSupportedException>()
            .WithMessage("*percentile function is not supported*");
    }

    [Fact]
    public void MedianOver_ComputesPercentileWindow()
    {
        var rows = _sut.SimpleEntity
            .Where(x => x.Id <= 3)
            .OrderBy(x => x.Id)
            .Select(x => SqlFunctions.SqlServer.median(x.Id).Over())
            .ToList();

        rows.Should().Equal(new double?[] { 2.0, 2.0, 2.0 });
    }

    [Fact]
    public void MedianOverWithOrderBy_Refuses()
    {
        var act = () => _sut.SimpleEntity
            .Select(x => SqlFunctions.SqlServer.median(x.Id).Over(SqlFunctions.Sql.asc(() => x.Id)))
            .ToList();

        FluentActions.Invoking(act).Should().Throw<NotSupportedException>()
            .WithMessage("*partition-only OVER clause*");
    }
}
