using System.Data.Common;
using LinqToDB.DataProvider;
using LinqToDB.DataProvider.SQLite;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Benchmark;

public class SqliteBatchExecutionBenchmark : BatchExecutionBenchmark
{
    protected override DbConnection CreateConnection()
        => new SqliteConnection("Data Source=:memory:;Pooling=False");

    protected override DataContext CreateNextormContext(DbConnection connection, DataContextBuilder options)
        => new SqliteDataContext(connection, options);

    protected override IDataProvider GetLinq2DbProvider(DbConnection connection)
        => SQLiteTools.GetDataProvider(SQLiteProvider.Microsoft);

    protected override void ConfigureEfCore(DbContextOptionsBuilder options, DbConnection connection)
        => options.UseSqlite(connection);
}
