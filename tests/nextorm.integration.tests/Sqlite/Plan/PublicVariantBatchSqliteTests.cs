using System.Data;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

public sealed class PublicVariantBatchSqliteTests
{
    [Fact]
    public void PublicBatchKeepsTemporaryStateAndVerbatimRawInOneExecution()
    {
        using var database = new ObservedConnection("Data Source=:memory:", []);
        database.Open();
        using var context = new SqliteDataContext(database, new DataContextBuilder());
        ExecuteSetup(database, """
            CREATE TABLE Seed (Value INTEGER);
            INSERT INTO Seed VALUES (303), (505);
            CREATE TEMP TABLE audit (TablesInScope INTEGER);
            """);
        const string raw = "INSERT INTO audit SELECT count(*) FROM sqlite_temp_master WHERE name GLOB '__nextorm_temp_*'";
        const string table = "work";
        var declarations = 0;
        database.Calls.Clear();

        var result = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
        {
            declarations++;
            var seed = batch.Variant.Key == "3" ? 303 : 505;
            batch.Create(table, batch.From<Seed>().Where(row => row.Value == seed).Select(row => row));
            batch.Raw(raw);
            batch.Update<Seed, int>(table, row => row.Value, seed + 10, row => row.Value == seed);
            batch.Read<Seed, int>(table, row => row.Value);
            batch.Drop(table);
        });

        declarations.Should().Be(2);
        result.Read<int>().Should().Equal(313);
        result.Read<int>().Should().Equal(515);
        var execution = database.Calls.Should().ContainSingle().Which;
        execution.Connection.Should().BeSameAs(database);
        execution.Kind.Should().Be("reader");
        var statements = execution.Sql.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        statements.Should().HaveCount(10);
        foreach (var index in new[] { 1, 6 })
        {
            statements[index].Should().Be(raw);
            statements[index - 1].Should().StartWith("create temporary table");
            statements[index + 1].Should().StartWith("update ");
        }
        using var probe = database.CreateCommand();
        probe.CommandText = "SELECT group_concat(TablesInScope, ',') FROM audit";
        probe.ExecuteScalar().Should().Be("1,1");
        probe.CommandText = "SELECT count(*) FROM sqlite_temp_master WHERE name GLOB '__nextorm_temp_*'";
        probe.ExecuteScalar().Should().Be(0L);
    }

    [Fact]
    public void ExplicitReadAndSelectedAcrossBucketsUseOneIdenticalBatchOnTheSameConnection()
    {
        var file = Path.Combine(Path.GetTempPath(), $"nextorm-variant-{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={file};Pooling=False";
        try
        {
            using (var initial = new SqliteConnection(connectionString))
            {
                initial.Open();
                ExecuteSetup(initial, """
                    CREATE TABLE RoutedSeed_3 (Id INTEGER, Tenant TEXT);
                    CREATE TABLE RoutedSeed_5 (Id INTEGER, Tenant TEXT);
                    INSERT INTO RoutedSeed_3 VALUES (3, 'three');
                    INSERT INTO RoutedSeed_5 VALUES (5, 'five');
                    """);
            }
            var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
            topology.AddShard("one", connectionString);
            var builder = new DataContextBuilder()
                .UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:"));
            using var context = new ObservedContext(builder);
            var min = 2;
            var manual = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
                batch.AddQuery(batch.From<RoutedSeed>().Where(row => row.Id >= min).Select(row => row.Tenant)));
            manual.Read<string>().Should().Equal("three");
            manual.Read<string>().Should().Equal("five");
            var first = context.Calls.Should().ContainSingle().Which;
            context.Calls.Clear();

            var fanOut = context.From<RoutedSeed>().AcrossBuckets([3, 5], parallelism: null)
                .Where(row => row.Id >= min).Select(row => row.Tenant).ToList();
            fanOut.SelectMany(rows => rows).Should().Equal("three", "five");
            var second = context.Calls.Should().ContainSingle().Which;
            second.Kind.Should().Be("reader");
            second.Connection.Should().BeSameAs(first.Connection);
            second.Sql.Should().Be(first.Sql);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static void ExecuteSetup(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private sealed class Seed
    {
        public int Value { get; set; }
    }

    [ShardKey(nameof(Tenant))]
    private sealed class RoutedSeed
    {
        public int Id { get; set; }
        public string Tenant { get; set; } = string.Empty;
    }

    private sealed record Execution(DbConnection? Connection, string Kind, string Sql);

    private sealed class ObservedContext(DataContextBuilder builder) : SqliteDataContext(builder)
    {
        public List<Execution> Calls { get; } = [];
        protected override DbConnection CreateDbConnection(string? connectionString) =>
            new ObservedConnection(connectionString, Calls);
    }

    private sealed class ObservedConnection(string? connectionString, List<Execution> calls)
        : SqliteConnection(connectionString)
    {
        public List<Execution> Calls { get; } = calls;
        protected override DbCommand CreateDbCommand() => new ObservedCommand(this);

        private sealed class ObservedCommand(ObservedConnection owner) : SqliteCommand(null, owner)
        {
            private int _depth;
            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
                Observe("reader", () => base.ExecuteDbDataReader(behavior));
            public override int ExecuteNonQuery() => Observe("nonquery", base.ExecuteNonQuery);
            public override object? ExecuteScalar() => Observe("scalar", base.ExecuteScalar);

            private T Observe<T>(string kind, Func<T> execute)
            {
                if (_depth++ == 0)
                    owner.Calls.Add(new(Connection, kind, CommandText));
                try
                {
                    return execute();
                }
                finally
                {
                    _depth--;
                }
            }
        }
    }
}
