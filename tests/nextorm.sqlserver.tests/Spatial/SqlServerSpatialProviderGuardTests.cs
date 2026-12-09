using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;

namespace NextORM.SqlServer.Tests;

public sealed class SqlServerSpatialProviderGuardTests
{
    [Fact]
    public void OtherProviderRejectsTheSqlServerSpatialMethodBeforeExecution()
    {
        using var context = new PostgresDataContext("Host=localhost;Database=nextorm", new DataContextBuilder());
        var query = context.From<SqlServerSpatialTests.Row>().Select(row => row.Earth.Distance(row.Earth));
        FluentActions.Invoking(() => context.GetPreparedQueryCommand(query, false, false, CancellationToken.None))
            .Should().Throw<NotSupportedException>().WithMessage("SQL Server spatial methods require the SQL Server provider.");
    }
}
