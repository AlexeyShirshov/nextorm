using FluentAssertions;
using NextORM.Core;
using NextORM.MariaDb;

namespace NextORM.Integration.Tests;

/// <summary>
/// I500 (issue #500, P02): live ordinal <c>ORDER BY</c> execution against a real MariaDB server.
/// MariaDB has no <see cref="CommonTestSuite"/>-derived integration class and inherits the MySQL
/// dialect, so the shared scenario body is re-pinned here through the established harness route
/// (<see cref="MariaDbContainer.ConnectionString"/> + <see cref="MariaDBDataContext"/>); MariaDB is
/// never run through the MySQL container.
/// </summary>
public sealed class Issue500OrdinalOrderingMariaDbIntegrationTests : IDisposable
{
    private readonly IDataContext _ctx;

    public Issue500OrdinalOrderingMariaDbIntegrationTests(ITestOutputHelper output)
    {
        MariaDbContainer.IsAvailable.Should().BeTrue(
            "the MariaDB container must be reachable for the I500 live matrix: " +
            $"{MariaDbContainer.Failure ?? "unavailable without a reported reason"}");

        _ctx = new MariaDbDataContext(MariaDbContainer.ConnectionString, new DataContextBuilder());

        using var version = _ctx.ExecuteRaw("select version() as version");
        var banner = version.Read<string>().Single();
        banner.Should().Contain("MariaDB",
            "the live matrix must run against the MariaDB container, never through the MySQL container");
        output.WriteLine($"I500 MariaDB server version: {banner}");
    }

    public void Dispose() => _ctx.Dispose();

    [Fact]
    public void I500_MariaDb_OrdinalOrdering_PrimaryKey_BothModes_LiveByRows()
        => Issue500OrdinalOrderingFixture.PrimaryKeyBothModes(_ctx);

    [Fact]
    public void I500_MariaDb_OrdinalOrdering_SubsequentKey_BothModes_LiveByRows()
        => Issue500OrdinalOrderingFixture.SubsequentKeyBothModes(_ctx);
}
