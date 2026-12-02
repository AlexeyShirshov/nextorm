using FluentAssertions;
using NextORM.Core;
using NextORM.Integration.Tests;
using NextORM.LibSql;
using Xunit;

namespace NextORM.LibSql.Tests;

public sealed class LibSqlIntegrationTests : CommonTestSuite
{
    protected override ITestProvider Provider => LibSqlTestProvider.Instance;

    [Fact]
    public void DirectMode_ParameterizedFromSql_RebindsCapturedValues()
    {
        using var db = (LibSqlDataContext)Provider.CreateContext();
        const string sql = "select @value as value";

        foreach (var value in new[] { "first", "second-'" })
        {
            db.FromSql(sql, new { value }).Select(row => row.GetString("value"))
                .Single().Should().Be(value);
        }
    }

    [Fact]
    public async Task DirectMode_RejectsSyncAndPushWithoutOpeningConnection()
    {
        await using var db = LibSqlTestProvider.OpenContext("Data Source=http://127.0.0.1:1");
        await FluentActions.Awaiting(() => db.Sync()).Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*require a local replica*");
        await FluentActions.Awaiting(() => db.Push()).Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*require a local replica*");
        db.GetConnection().State.Should().Be(System.Data.ConnectionState.Closed);
    }
}
