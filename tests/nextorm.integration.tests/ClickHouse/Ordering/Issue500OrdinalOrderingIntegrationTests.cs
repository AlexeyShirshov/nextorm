namespace NextORM.Integration.Tests;

/// <summary>
/// I500 (issue #500, P02): live ordinal <c>ORDER BY</c> execution against a real ClickHouse server.
/// ClickHouse has no <see cref="CommonTestSuite"/>-derived integration class, so the shared
/// scenario body runs here over <see cref="ProviderTestSuite"/>, whose constructor fails closed
/// when the provider is unreachable — a missing container must not turn the row into a skip.
/// </summary>
[Collection("ClickHouse")]
public sealed class Issue500OrdinalOrderingClickHouseIntegrationTests : ProviderTestSuite
{
    protected override ITestProvider Provider => ClickHouseTestProvider.Instance;

    [Fact]
    public void I500_ClickHouse_OrdinalOrdering_PrimaryKey_BothModes_LiveByRows()
        => Issue500OrdinalOrderingFixture.PrimaryKeyBothModes(_sut.DataProvider);

    [Fact]
    public void I500_ClickHouse_OrdinalOrdering_SubsequentKey_BothModes_LiveByRows()
        => Issue500OrdinalOrderingFixture.SubsequentKeyBothModes(_sut.DataProvider);
}
