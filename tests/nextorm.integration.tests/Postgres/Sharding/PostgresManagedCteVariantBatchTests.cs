using System.Data.Common;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

public sealed class PostgresManagedCteVariantBatchTests(ITestOutputHelper output)
{
    [Fact]
    public void UpdateCteAndNestedManagedReadUseOneBatchAndSeparateWorkTables()
    {
        var endpoint = PostgresContainer.ConnectionString;
        var schema = $"s655_{Guid.NewGuid():N}";
        var observer = new BatchObserver();
        using var logger = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(observer));
        var settings = new NpgsqlConnectionStringBuilder(endpoint) { SearchPath = schema, Pooling = false };
        using var setup = new NpgsqlConnection(endpoint);
        setup.Open();
        setup.PostgreSqlVersion.Major.Should().BeGreaterThanOrEqualTo(17);
        Execute(setup, $"""CREATE SCHEMA "{schema}" """);
        try
        {
            Execute(setup, $"""
                CREATE TABLE "{schema}".managed_target_3 (tenant text, id integer, value integer);
                CREATE TABLE "{schema}".managed_target_5 (tenant text, id integer, value integer);
                INSERT INTO "{schema}".managed_target_3 VALUES ('three', 3, 303);
                INSERT INTO "{schema}".managed_target_5 VALUES ('five', 5, 505);
                CREATE TABLE "{schema}".managed_delta_3 (tenant text, id integer, amount integer);
                CREATE TABLE "{schema}".managed_delta_5 (tenant text, id integer, amount integer);
                INSERT INTO "{schema}".managed_delta_3 VALUES ('three', 3, 10);
                INSERT INTO "{schema}".managed_delta_5 VALUES ('five', 5, 20);
                """);
            var sourceBuilder = new NpgsqlDataSourceBuilder(settings.ConnectionString);
            sourceBuilder.UseLoggerFactory(logger);
            using var source = sourceBuilder.Build();
            var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
            topology.AddShard("one", settings.ConnectionString);
            var builder = new DataContextBuilder().UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", settings.ConnectionString));
            using var context = new ObservedContext(builder, source);
            _ = context.From<ManagedTarget>(mapping =>
            {
                mapping.Table("managed_target");
                mapping.Property(row => row.Tenant).HasColumnName("tenant");
                mapping.Property(row => row.Id).HasColumnName("id");
                mapping.Property(row => row.Value).HasColumnName("value");
            });
            _ = context.From<ManagedDelta>(mapping =>
            {
                mapping.Table("managed_delta");
                mapping.Property(row => row.Tenant).HasColumnName("tenant");
                mapping.Property(row => row.Id).HasColumnName("id");
                mapping.Property(row => row.Amount).HasColumnName("amount");
            });

            var update = context.From<ManagedTarget>(new MappingVariant("3"))
                .Join(context.From<ManagedDelta>(new MappingVariant("3")), (target, delta) => target.Id == delta.Id)
                .CreateUpdateJoinBuilder()
                .Set(row => row.Item1.Value, row => row.Item1.Value + row.Item2.Amount)
                .Returning(row => new { row.Item1.Id, row.Item1.Value });

            observer.Measuring = true;
            var results = context.CreateBatchBuilder()
                .CreateTempTable("work", context.From<ManagedTarget>(new MappingVariant("3")).Select(row => row))
                .AddQuery(context.With("updated", update).From("updated").Select(row => row.Value))
                .AddQuery(context.From(context.From("work").Select(t => new WorkValue { SavedValue = t.GetInt32("value") }))
                    .Select(row => row.SavedValue))
                .Raw("DROP TABLE IF EXISTS work")
                .AcrossBuckets([new("3"), new("5")])
                .Execute();
            observer.Measuring = false;

            results.ResultSetCount.Should().Be(4);
            foreach (var value in new[] { 313, 303, 525, 505 })
                results.Read<int>().Should().Equal(value);
            observer.BatchCount.Should().Be(1);
            observer.StandaloneCount.Should().Be(0);
            observer.Statements.Should().HaveCount(10);
            var names = new List<string>();
            foreach (var start in new[] { 0, 5 })
            {
                var statements = observer.Statements;
                var name = Regex.Match(statements[start + 1], "create (?:temporary|temp) table \"?([A-Za-z0-9_]+)\"?",
                    RegexOptions.IgnoreCase).Groups[1].Value;
                name.Should().Be("work");
                names.Add(name);
                statements[start].Should().ContainEquivalentOf("drop table if exists").And.Contain("\"work\"");
                statements[start + 2].Should().ContainEquivalentOf("returning");
                statements[start + 3].Should().ContainEquivalentOf("from (select");
                statements[start + 3].Should().ContainEquivalentOf("from work");
                statements[start + 4].Should().ContainEquivalentOf("drop table");
                statements[start + 4].Should().Contain(name);
            }

            using var sql = setup.CreateCommand();
            sql.CommandText = "SELECT to_regclass(@relation) IS NULL";
            sql.Parameters.AddWithValue("relation", "pg_temp.\"work\"");
            sql.ExecuteScalar().Should().Be(true);
            sql.Parameters.Clear();
            sql.CommandText = $"SELECT value FROM \"{schema}\".managed_target_3";
            sql.ExecuteScalar().Should().Be(313);
            sql.CommandText = $"SELECT value FROM \"{schema}\".managed_target_5";
            sql.ExecuteScalar().Should().Be(525);
            output.WriteLine($"results=313,303,525,505; effects=313,525; batches=1; standalone=0; sessions=1; schema={schema}");

            observer.Measuring = true;
            FluentActions.Invoking(() => context.CreateBatchBuilder()
                .CreateTempTable("work", context.From<ManagedTarget>(new MappingVariant("3")).Select(row => row))
                .AddQuery(context.From(context.From("work").Select(t => new WorkValue { SavedValue = t.GetInt32("value") }))
                    .Select(row => row.SavedValue))
                .Raw("DROP TABLE IF EXISTS work")
                .AcrossBuckets([new("3")])
                .Execute()).Should().Throw<NotSupportedException>()
                .WithMessage("Declare a temporary-table creation, an UPDATE RETURNING CTE result, a nested read over the temporary table, and a drop in that order.");
            observer.Measuring = false;
            observer.BatchCount.Should().Be(1);
            observer.StandaloneCount.Should().Be(0);
            output.WriteLine("missing_cte_guard=matched; extra_batches=0; extra_standalone=0");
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
    private sealed class ManagedTarget
    {
        public string Tenant { get; set; } = string.Empty;
        public int Id { get; set; }
        public int Value { get; set; }
    }

    [ShardKey(nameof(Tenant))]
    private sealed class ManagedDelta
    {
        public string Tenant { get; set; } = string.Empty;
        public int Id { get; set; }
        public int Amount { get; set; }
    }

    private sealed class WorkValue
    {
        public int SavedValue { get; set; }
    }

    private sealed class ObservedContext(DataContextBuilder builder, NpgsqlDataSource source) : PostgresDataContext(builder)
    {
        protected override DbConnection CreateDbConnection(string? connectionString) => source.CreateConnection();
    }

    private sealed class BatchObserver : ILoggerProvider, ILogger
    {
        public bool Measuring { get; set; }
        public int BatchCount { get; private set; }
        public int StandaloneCount { get; private set; }
        public string[] Statements { get; private set; } = [];

        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel is LogLevel.Debug or LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!Measuring)
                return;

            var message = formatter(state, exception);
            if (message.StartsWith("Executing batch:", StringComparison.Ordinal))
            {
                BatchCount++;
                if (state is IReadOnlyList<KeyValuePair<string, object?>> fields &&
                    fields.FirstOrDefault(field => field.Key == "BatchCommands").Value is string[] statements)
                    Statements = statements;
            }
            else if (message.StartsWith("Executing command:", StringComparison.Ordinal))
            {
                StandaloneCount++;
            }
        }

        public void Dispose() { }
    }
}
