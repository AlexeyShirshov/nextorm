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
        var endpoint = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
        var observer = new BatchObserver();
        using var logger = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(observer));
        var settings = new NpgsqlConnectionStringBuilder(endpoint) { Pooling = false };
        var sourceBuilder = new NpgsqlDataSourceBuilder(settings.ConnectionString);
        sourceBuilder.UseLoggerFactory(logger);
        using var source = sourceBuilder.Build();
        using var connection = source.OpenConnection();
        connection.PostgreSqlVersion.Major.Should().BeGreaterThanOrEqualTo(17);
        var backend = connection.ProcessID;
        using var sql = connection.CreateCommand();
        sql.CommandText = """
            CREATE TEMP TABLE "ManagedTarget" ("Id" integer primary key, "Value" integer);
            CREATE TEMP TABLE "ManagedDelta" ("Id" integer primary key, "Amount" integer);
            INSERT INTO "ManagedTarget" VALUES (3,303), (5,505), (9,17);
            INSERT INTO "ManagedDelta" VALUES (3,10), (5,20), (9,1000);
            """;
        sql.ExecuteNonQuery();
        using var db = new PostgresDataContext(connection, new DataContextBuilder().UseQuotedIdentifiers(true));
        var variants = new List<string>();

        observer.Measuring = true;
        var results = db.ExecuteVariantBatch([new("3"), new("5")], batch =>
        {
            var key = batch.Variant.Key == "3" ? 3 : 5;
            variants.Add(batch.Variant.Key!);
            batch.Create("work", batch.From<ManagedTarget>()
                .Where(row => row.Id == key).Select(row => row));
            var update = batch.From<ManagedTarget>()
                .Join(batch.From<ManagedDelta>(), (target, delta) => target.Id == delta.Id)
                .CreateUpdateJoinBuilder()
                .Where(row => row.Item1.Id == key)
                .Set(row => row.Item1.Value, row => row.Item1.Value + row.Item2.Amount)
                .Returning(row => new { row.Item1.Id, row.Item1.Value });
            batch.AddQuery(db.With("updated", update).From("updated").Select(row => row.Value));
            batch.ReadNested<ManagedTarget, WorkValue, int>("work",
                row => new WorkValue { SavedValue = row.Value }, row => row.SavedValue);
            batch.Drop("work");
        });
        observer.Measuring = false;

        variants.Should().Equal("3", "5");
        results.ResultSetCount.Should().Be(4);
        foreach (var value in new[] { 313, 303, 525, 505 })
            results.Read<int>().Should().Equal(value);
        observer.BatchCount.Should().Be(1);
        observer.StandaloneCount.Should().Be(0);
        connection.ProcessID.Should().Be(backend);
        observer.Statements.Should().HaveCount(8);
        var names = new List<string>();
        foreach (var start in new[] { 0, 4 })
        {
            var statements = observer.Statements;
            var name = Regex.Match(statements[start], """create (?:temporary|temp) table "([^"]+)" """,
                RegexOptions.IgnoreCase).Groups[1].Value;
            name.Should().NotBeNullOrEmpty();
            names.Add(name);
            statements[start + 1].Should().ContainEquivalentOf("returning");
            statements[start + 2].Should().ContainEquivalentOf("from (select");
            statements[start + 2].Should().ContainEquivalentOf($"from \"{name}\"");
            statements[start + 3].Should().ContainEquivalentOf("drop table");
            statements[start + 3].Should().Contain($"\"{name}\"");
            sql.CommandText = "SELECT to_regclass(@relation) IS NULL";
            sql.Parameters.Clear();
            sql.Parameters.AddWithValue("relation", $"pg_temp.\"{name}\"");
            sql.ExecuteScalar().Should().Be(true);
        }
        names.Should().OnlyHaveUniqueItems();
        sql.CommandText = """SELECT string_agg("Value"::text, ',' ORDER BY "Id") FROM "ManagedTarget" """;
        sql.Parameters.Clear();
        sql.ExecuteScalar().Should().Be("313,525,17");
        output.WriteLine("results=313,303,525,505; effects=313,525,17; batches=1; standalone=0; sessions=1; work_objects=2; dropped=2");

        observer.Measuring = true;
        FluentActions.Invoking(() => db.ExecuteVariantBatch([new("3")], batch =>
        {
            batch.Create("work", batch.From<ManagedTarget>().Select(row => row));
            batch.ReadNested<ManagedTarget, WorkValue, int>("work",
                row => new WorkValue { SavedValue = row.Value }, row => row.SavedValue);
            batch.Drop("work");
        })).Should().Throw<NotSupportedException>()
            .WithMessage("Declare Create, an UPDATE RETURNING CTE result, ReadNested, and Drop in that order.");
        observer.Measuring = false;
        observer.BatchCount.Should().Be(1);
        observer.StandaloneCount.Should().Be(0);
        output.WriteLine("missing_cte_guard=matched; extra_batches=0; extra_standalone=0");
    }

    private sealed class ManagedTarget
    {
        public int Id { get; set; }
        public int Value { get; set; }
    }

    private sealed class ManagedDelta
    {
        public int Id { get; set; }
        public int Amount { get; set; }
    }

    private sealed class WorkValue
    {
        public int SavedValue { get; set; }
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
