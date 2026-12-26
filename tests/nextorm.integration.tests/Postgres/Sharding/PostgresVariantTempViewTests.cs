using System.Data.Common;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;
using Xunit;

namespace NextORM.Integration.Tests;

public sealed class PostgresVariantTempViewTests(ITestOutputHelper output)
{
    [Fact]
    public void BucketsThreeAndFiveUseSeparateViewsInOneNativeBatch()
    {
        var endpoint = PostgresContainer.ConnectionString;
        var schema = $"s434_07_{Guid.NewGuid():N}";
        var settings = new NpgsqlConnectionStringBuilder(endpoint) { SearchPath = schema, Pooling = false };
        using var setup = new NpgsqlConnection(endpoint);
        setup.Open();
        setup.PostgreSqlVersion.Major.Should().BeGreaterThanOrEqualTo(17);
        Execute(setup, $"""CREATE SCHEMA "{schema}" """);
        try
        {
            Execute(setup, $"""
                CREATE TABLE "{schema}".view_seed_3 (tenant text, value integer);
                CREATE TABLE "{schema}".view_seed_5 (tenant text, value integer);
                INSERT INTO "{schema}".view_seed_3 VALUES ('three', 303);
                INSERT INTO "{schema}".view_seed_5 VALUES ('five', 505);
                CREATE VIEW "{schema}".work AS SELECT 17 AS value;
                """);
            using var observer = new BatchLog();
            using var logFactory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(observer));
            var sourceBuilder = new NpgsqlDataSourceBuilder(settings.ConnectionString);
            sourceBuilder.UseLoggerFactory(logFactory);
            using var source = sourceBuilder.Build();

            var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
            topology.AddShard("one", settings.ConnectionString);
            var builder = new DataContextBuilder()
                .UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", settings.ConnectionString));
            using var context = new ObservedContext(builder, source);
            _ = context.From<ViewSeed>(mapping =>
            {
                mapping.Table("view_seed");
                mapping.Property(row => row.Tenant).HasColumnName("tenant");
                mapping.Property(row => row.Value).HasColumnName("value");
            });

            // Unified form: the deferred view source is declared once; the scoped execution
            // creates each variant's view immediately before its read and drops it after.
            var view = context.From<ViewSeed>(new MappingVariant("3")).Select(row => row).AsTempView();
            observer.Measuring = true;
            BatchResult result;
            try
            {
                result = context.CreateBatchBuilder()
                    .AddQuery(context.From(view).Select(row => row.GetInt32("value")))
                    .AcrossBuckets([new("3"), new("5")])
                    .Execute();
            }
            finally
            {
                observer.Measuring = false;
            }
            result.Read<int>().Should().Equal(303);
            result.Read<int>().Should().Equal(505);
            observer.Commands.Should().BeEmpty();
            var sql = observer.Batches.Should().ContainSingle().Which;
            var statements = sql.Split(";\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            statements.Should().HaveCount(6);
            for (var i = 0; i < 2; i++)
            {
                statements[3 * i].Should().StartWithEquivalentOf("create temp view")
                    .And.Contain(i == 0 ? "view_seed_3" : "view_seed_5");
                statements[3 * i + 1].Should().StartWithEquivalentOf("select");
                statements[3 * i + 2].Should().ContainEquivalentOf("drop view if exists");
            }

            var manager = context.ManagerFor(new("3"), [typeof(ViewSeed)], CommandKind.Write);
            manager.Should().BeSameAs(context.ManagerFor(new("5"), [typeof(ViewSeed)], CommandKind.Write));
            var connection = (NpgsqlConnection)manager.GetConnection();
            connection.CanCreateBatch.Should().BeTrue();
            using var audit = connection.CreateCommand();
            audit.CommandText = "SELECT count(*) FROM pg_class WHERE relnamespace = pg_my_temp_schema() AND relkind = 'v'";
            audit.ExecuteScalar().Should().Be(0L);
            audit.CommandText = "SELECT value FROM work";
            audit.ExecuteScalar().Should().Be(17);
            output.WriteLine($"variants=3,5; native_batches=1; standalone_commands=0; sessions=1; backend={connection.ProcessID}; results=303,505; temp_views_after=0; persistent_sentinel=17");
        }
        finally
        {
            Execute(setup, $"""DROP SCHEMA "{schema}" CASCADE""");
        }
    }

    private static void Execute(NpgsqlConnection connection, string sql)
    {
        using var command = new NpgsqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }

    [ShardKey(nameof(Tenant))]
    private sealed class ViewSeed
    {
        public string Tenant { get; set; } = "";
        public int Value { get; set; }
    }

    private sealed class ObservedContext(DataContextBuilder builder, NpgsqlDataSource source) : PostgresDataContext(builder)
    {
        protected override DbConnection CreateDbConnection(string? connectionString) => source.CreateConnection();
    }

    private sealed class BatchLog : ILoggerProvider, ILogger
    {
        public bool Measuring { get; set; }
        public List<string> Batches { get; } = [];
        public List<string> Commands { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel is LogLevel.Debug or LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!Measuring)
                return;

            var text = formatter(state, exception);
            if (text.StartsWith("Executing batch:", StringComparison.Ordinal) &&
                state is IReadOnlyList<KeyValuePair<string, object?>> fields &&
                fields.FirstOrDefault(pair => pair.Key == "BatchCommands").Value is string[] statements)
                Batches.Add(string.Join(";\n", statements));
            else if (text.StartsWith("Executing command:", StringComparison.Ordinal))
                Commands.Add(text);
        }

        public void Dispose() { }
    }
}
