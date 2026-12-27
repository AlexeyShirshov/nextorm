using FluentAssertions;
using NextORM.Core;
using NextORM.Extensions;
using NextORM.Postgres;
using NextORM.SqlServer;
using NextORM.MySql;
using NextORM.MariaDb;
using NextORM.ClickHouse;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Extensions.Tests;

public sealed class DialectShapeTests
{
    private sealed class Entity
    {
        public int Id { get; set; }
        public int? GroupKey { get; set; }
        public int Value { get; set; }
    }

    [Fact]
    public void NullableGroupedAll_SelectsExpectedShapeForEachDialect()
    {
        AssertShape(new PostgresDataSession("Host=localhost;Database=none", new DataSessionBuilder()), rank: false);
        AssertShape(new SqlServerDataSession("Server=localhost;Database=none", new DataSessionBuilder()), rank: false);
        AssertShape(new MySqlDataSession("Server=localhost;Database=none", new DataSessionBuilder()), rank: false);
        AssertShape(new MariaDbDataSession("Server=localhost;Database=none", new DataSessionBuilder()), rank: false);
        AssertShape(new SqliteDataSession("Data Source=:memory:", new DataSessionBuilder()), rank: false);
        AssertShape(new ClickHouseDataSession("Host=localhost", new DataSessionBuilder()), rank: true);
    }

    private static void AssertShape(DataSession context, bool rank)
    {
        using (context)
        {
            var command = context.From<Entity>()
                .SelectWhereMin(x => x.Value, ExtremeRowTies.All, x => x.GroupKey)
                .ToCommand();
            var prepared = (DbPreparedQueryCommand<Entity>)context.GetPreparedQueryCommand(command, false, true, CancellationToken.None);
            var sql = prepared.SqlStmt!;
            if (rank)
                sql.Should().Contain("rank()");
            else
                sql.Should().Contain(" join ").And.NotContain("rank()");
        }
    }
}
