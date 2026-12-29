using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

public sealed class PostgresTypedVariantBatchTests
{
    [Fact]
    public void PreparedBatchRebindsEachBucketIndependentlyOnEveryExecution()
    {
        var endpoint = PostgresContainer.ConnectionString;
        using var setup = new NpgsqlConnection(endpoint);
        setup.Open();
        var schema = $"prepared_{Guid.NewGuid():N}";
        Execute(setup, $"create schema {schema}");
        try
        {
            Execute(setup, $"""
                create table {schema}.typed_row_3 (id integer primary key, value integer);
                create table {schema}.typed_row_5 (id integer primary key, value integer);
                insert into {schema}.typed_row_3 values (301, 11), (302, 22), (303, 33), (304, 44);
                insert into {schema}.typed_row_5 values (501, 11), (502, 22), (503, 33), (504, 44);
                """);
            var settings = new NpgsqlConnectionStringBuilder(endpoint) { SearchPath = schema, Pooling = false };
            using var observer = new BatchObserver();
            using var logger = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(observer));
            var sourceBuilder = new NpgsqlDataSourceBuilder(settings.ConnectionString);
            sourceBuilder.UseLoggerFactory(logger);
            using var source = sourceBuilder.Build();
            var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
            topology.AddShard("one", settings.ConnectionString);
            var options = new DataSessionBuilder().UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", settings.ConnectionString));
            using var context = new ObservedContext(options, source);
            observer.CaptureBackends = () => context.Connections
                .Where(connection => connection.State == System.Data.ConnectionState.Open)
                .Select(connection => connection.ProcessID).ToArray();
            var query = context.From<BucketRow>(new MappingVariant("3"))
                .Where(row => row.Value == SqlFunctions.Parameter<int>(0)).Select(row => row.Id);

            var prepared = context.CreateBatchBuilder().AddQuery(query)
                .AcrossBuckets([new("3"), new("5")]).Prepare();
            observer.Batches.Should().BeEmpty();
            observer.Standalone.Should().Be(0);

            // One runtime slot in the declaration; values are supplied in variant order.
            var first = prepared.Execute(11, 22);
            first.ResultSetCount.Should().Be(2);
            first.Read<int>().Should().Equal(301);
            first.Read<int>().Should().Equal(502);
            var firstBatch = observer.Batches.Should().ContainSingle().Which;
            firstBatch.Should().HaveCount(2);
            firstBatch[0].Should().Contain("typed_row_3");
            firstBatch[1].Should().Contain("typed_row_5");
            observer.Standalone.Should().Be(0);
            var firstBackend = observer.Backends.Should().ContainSingle().Which;
            firstBackend.Should().ContainSingle().Which.Should().BePositive();

            observer.Batches.Clear();
            observer.Backends.Clear();
            var second = prepared.Execute(44, 33);
            second.ResultSetCount.Should().Be(2);
            second.Read<int>().Should().Equal(304);
            second.Read<int>().Should().Equal(503);
            var secondBatch = observer.Batches.Should().ContainSingle().Which;
            secondBatch.Should().Equal(firstBatch);
            observer.Standalone.Should().Be(0);
            observer.Backends.Should().ContainSingle().Which.Should().ContainSingle().Which.Should().BePositive();
        }
        finally
        {
            Execute(setup, $"drop schema {schema} cascade");
        }
    }

    [Theory]
    [InlineData("insert", "1:30,2:90", "1:50,2:90")]
    [InlineData("update", "1:90", "1:90")]
    [InlineData("delete", "", "1:50")]
    [InlineData("merge", "1:90", "1:90")]
    [InlineData("truncate", "", "")]
    public void TypedMutationUsesBothBucketTablesInOneBatch(string operation, string three, string five)
    {
        var endpoint = PostgresContainer.ConnectionString;
        using var setup = new NpgsqlConnection(endpoint);
        setup.Open();
        var schema = $"typed_{Guid.NewGuid():N}";
        Execute(setup, $"create schema {schema}");
        try
        {
            Execute(setup, $"""
                create table {schema}.typed_row (id integer primary key, value integer);
                create table {schema}.typed_row_3 (like {schema}.typed_row including all);
                create table {schema}.typed_row_5 (like {schema}.typed_row including all);
                insert into {schema}.typed_row values (1, 70);
                insert into {schema}.typed_row_3 values (1, 30);
                insert into {schema}.typed_row_5 values (1, 50);
                """);
            var settings = new NpgsqlConnectionStringBuilder(endpoint) { SearchPath = schema, Pooling = false };
            using var observer = new BatchObserver();
            using var logger = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(observer));
            var sourceBuilder = new NpgsqlDataSourceBuilder(settings.ConnectionString);
            sourceBuilder.UseLoggerFactory(logger);
            using var source = sourceBuilder.Build();
            var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
            topology.AddShard("one", settings.ConnectionString);
            var options = new DataSessionBuilder().UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", settings.ConnectionString));
            using var context = new ObservedContext(options, source);
            var batch = context.CreateBatchBuilder();
            switch (operation)
            {
                case "insert":
                    batch.Insert(context.CreateInsertBuilder<BucketRow>().Values([new BucketRow { Id = 2, Value = 90 }]));
                    break;
                case "update":
                    batch.Update(context.CreateUpdateBuilder<BucketRow>().Set(row => row.Value, 90).Where(row => row.Value > 0));
                    break;
                case "delete":
                    batch.Delete(context.CreateDeleteBuilder<BucketRow>().Where(row => row.Value == 30));
                    break;
                case "merge":
                    batch.Merge(context.CreateMergeBuilder<BucketRow>().Using(new BucketRow { Id = 1, Value = 90 })
                        .OnKeys().WhenMatchedUpdate().WhenNotMatchedInsert());
                    break;
                case "truncate":
                    batch.Truncate(context.CreateTruncateBuilder<BucketRow>());
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(operation));
            }

            var query = context.From<BucketRow>(new MappingVariant("3")).Select(row => row.Value);
            var result = batch.AddQuery(query).AcrossBuckets([new("3"), new("5")]).Execute();

            result.ResultSetCount.Should().Be(2);
            observer.Standalone.Should().Be(0);
            var statements = observer.Batches.Should().ContainSingle().Which;
            statements.Should().HaveCount(4);
            statements[0].Should().Contain("typed_row_3");
            statements[2].Should().Contain("typed_row_5");
            Read(setup, schema, "typed_row_3").Should().Be(three);
            Read(setup, schema, "typed_row_5").Should().Be(five);
            Read(setup, schema, "typed_row").Should().Be("1:70");
        }
        finally
        {
            Execute(setup, $"drop schema {schema} cascade");
        }
    }

    private static void Execute(NpgsqlConnection connection, string sql)
    {
        using var command = new NpgsqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }

    private static string Read(NpgsqlConnection connection, string schema, string table)
    {
        using var command = new NpgsqlCommand(
            $"select coalesce(string_agg(id || ':' || value, ',' order by id), '') from {schema}.{table}", connection);
        return (string)command.ExecuteScalar()!;
    }

    [Table("typed_row")]
    [ShardKey(nameof(Id))]
    private sealed class BucketRow
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("value")] public int Value { get; set; }
    }

    private sealed class ObservedContext(DataSessionBuilder options, NpgsqlDataSource source) : PostgresDataSession(options)
    {
        public List<NpgsqlConnection> Connections { get; } = [];

        protected override DbConnection CreateDbConnection(string? connectionString)
        {
            var connection = source.CreateConnection();
            Connections.Add(connection);
            return connection;
        }
    }

    private sealed class BatchObserver : ILoggerProvider, ILogger
    {
        public List<string[]> Batches { get; } = [];
        public List<int[]> Backends { get; } = [];
        public Func<int[]>? CaptureBackends { get; set; }
        public int Standalone { get; private set; }
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => level is LogLevel.Debug or LogLevel.Information;

        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var text = formatter(state, exception);
            if (text.StartsWith("Executing batch:", StringComparison.Ordinal))
            {
                var fields = (IReadOnlyList<KeyValuePair<string, object?>>)(object)state!;
                Batches.Add((string[])fields.First(pair => pair.Key == "BatchCommands").Value!);
                if (CaptureBackends is { } capture)
                    Backends.Add(capture());
            }
            else if (text.StartsWith("Executing command:", StringComparison.Ordinal))
                Standalone++;
        }

        public void Dispose() { }
    }
}
