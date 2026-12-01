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
        var endpoint = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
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
                CREATE TABLE "{schema}".audit (row_id int GENERATED ALWAYS AS IDENTITY, source text, backend integer);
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

            const string raw = """
                INSERT INTO audit (source, backend)
                SELECT CASE WHEN position('view_seed_3' in definition)>0 THEN 'three' ELSE 'five' END,
                    pg_backend_pid() FROM pg_views
                WHERE schemaname = (SELECT nspname FROM pg_namespace WHERE oid = pg_my_temp_schema())
                    AND viewname LIKE '__nextorm_temp_%'
                """;
            observer.Measuring = true;
            BatchResult result;
            try
            {
                result = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
                {
                    batch.CreateView("work", batch.From<ViewSeed>().Select(row => row));
                    batch.Raw(raw);
                    var offset = batch.Variant.Key == "3" ? 10 : 20;
                    batch.Read<ViewSeed, int>("work", row => row.Value + offset);
                    batch.Drop("work");
                });
            }
            finally
            {
                observer.Measuring = false;
            }
            result.Read<int>().Should().Equal(313);
            result.Read<int>().Should().Equal(525);
            observer.Commands.Should().BeEmpty();
            var sql = observer.Batches.Should().ContainSingle().Which;
            sql.Split(raw, StringSplitOptions.None).Should().HaveCount(3);
            var firstRaw = sql.IndexOf(raw, StringComparison.Ordinal);
            var secondRaw = sql.LastIndexOf(raw, StringComparison.Ordinal);
            var lower = sql.ToLowerInvariant();
            lower[..firstRaw].Should().Contain("create temp view").And.Contain("view_seed_3");
            lower[(firstRaw + raw.Length)..secondRaw].Should().Contain("drop view if exists")
                .And.Contain("create temp view").And.Contain("view_seed_5");
            lower[(secondRaw + raw.Length)..].Should().Contain("drop view if exists");

            var manager = context.ManagerFor(new("3"), [typeof(ViewSeed)], CommandKind.Write);
            manager.Should().BeSameAs(context.ManagerFor(new("5"), [typeof(ViewSeed)], CommandKind.Write));
            var connection = (NpgsqlConnection)manager.GetConnection();
            connection.CanCreateBatch.Should().BeTrue();
            using var audit = connection.CreateCommand();
            audit.CommandText = "SELECT source,backend FROM audit ORDER BY row_id";
            var rows = new List<(string Source, int Backend)>();
            using (var reader = audit.ExecuteReader())
            {
                while (reader.Read())
                    rows.Add((reader.GetString(0), reader.GetInt32(1)));
            }
            rows.Should().Equal(("three", connection.ProcessID), ("five", connection.ProcessID));
            audit.CommandText = "SELECT count(*) FROM pg_class WHERE relnamespace = pg_my_temp_schema() AND relkind = 'v'";
            audit.ExecuteScalar().Should().Be(0L);
            audit.CommandText = "SELECT value FROM work";
            audit.ExecuteScalar().Should().Be(17);
            output.WriteLine($"variants=3,5; native_batches=1; standalone_commands=0; sessions=1; backend={connection.ProcessID}; results=313,525; raw_audit=three,five; temp_views_after=0; persistent_sentinel=17");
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
