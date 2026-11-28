using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

public sealed class SqliteParameterLimitTests
{
    [Fact]
    public void CapturedContainsChecksWholeCommandAgainstConnectionLimit()
    {
        using var connection = new SqliteConnection("Data Source=:memory:;Pooling=False");
        connection.Open();
        SQLitePCL.raw.sqlite3_limit(connection.Handle!, SQLitePCL.raw.SQLITE_LIMIT_VARIABLE_NUMBER, 3);
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        var ids = new[] { 1, 2, 3 };
        var minimum = 0;
        var source = context.FromSql("select 1 as id");

        source.Where(x => ids.Contains(SqlFunctions.Column<int>(x, "id")))
            .Select(x => SqlFunctions.Column<int>(x, "id")).ToList()
            .Should().Equal(1);

        var query = source.Where(x => ids.Contains(SqlFunctions.Column<int>(x, "id"))
            && SqlFunctions.Column<int>(x, "id") > minimum)
            .Select(x => SqlFunctions.Column<int>(x, "id"));

        FluentActions.Invoking(() => query.ToList()).Should().Throw<InvalidOperationException>()
            .WithMessage("*4 parameters*SqliteDialect limit of 3*");
    }
}
