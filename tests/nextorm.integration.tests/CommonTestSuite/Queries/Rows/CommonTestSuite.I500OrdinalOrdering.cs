namespace NextORM.Integration.Tests;

/// <summary>
/// I500 (issue #500, P02): live ordinal <c>ORDER BY</c> execution on the shared providers
/// (SQLite, PostgreSQL, SQL Server, MySQL), asserted by row id for the primary key and for the
/// subsequent <c>ThenBy</c> key in both explicit modes. MariaDB and ClickHouse re-pin the same
/// scenario body from their dedicated classes because they have no <c>CommonTestSuite</c>-derived
/// integration class.
/// </summary>
public abstract partial class CommonTestSuite
{
    [Fact]
    public void I500_OrdinalOrdering_PrimaryKey_BothModes_LiveByRows()
        => Issue500OrdinalOrderingFixture.PrimaryKeyBothModes(_sut.DataProvider);

    [Fact]
    public void I500_OrdinalOrdering_SubsequentKey_BothModes_LiveByRows()
        => Issue500OrdinalOrderingFixture.SubsequentKeyBothModes(_sut.DataProvider);
}
