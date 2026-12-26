using FluentAssertions;
using Microsoft.Extensions.Logging;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

public sealed class PostgresDeferredVariantBatchTests(ITestOutputHelper output)
{
    [Fact]
    public void DeferredReadsUseTheirVariantAndOneNativeBatch()
    {
        var endpoint = PostgresContainer.ConnectionString;
        using var observation = new BatchObservation();
        using var logger = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(observation));
        var sourceBuilder = new NpgsqlDataSourceBuilder(new NpgsqlConnectionStringBuilder(endpoint) { Pooling = false }.ConnectionString);
        sourceBuilder.UseLoggerFactory(logger);
        using var dataSource = sourceBuilder.Build();
        using var connection = dataSource.CreateConnection();
        connection.Open();
        connection.PostgreSqlVersion.Major.Should().BeGreaterThanOrEqualTo(17);
        var process = connection.ProcessID;
        using var setup = connection.CreateCommand();
        setup.CommandText = """
            CREATE TEMP TABLE "DeferredSeed" ("Value" integer);
            INSERT INTO "DeferredSeed" VALUES (303), (505);
            """;
        setup.ExecuteNonQuery();
        using var context = new PostgresDataContext(connection, new DataContextBuilder().UseQuotedIdentifiers(true));

        // Unified form: the deferred source is declared once and read for every variant with
        // the same inputs; each variant materializes its own copy in the one native batch.
        var source = context.From<DeferredSeed>().Where(row => row.Value > 0)
            .Select(row => new { Output = row.Value }).AsTempTable();
        observation.Measuring = true;
        var result = context.CreateBatchBuilder()
            .AddQuery(context.From(source).Select(row => row.GetInt32("Output")))
            .AcrossBuckets([new("3"), new("5")])
            .Execute();
        observation.Measuring = false;

        result.Read<int>().Should().Equal(303, 505);
        result.Read<int>().Should().Equal(303, 505);
        connection.ProcessID.Should().Be(process);
        observation.Standalone.Should().Be(0);
        var statements = observation.Batches.Should().ContainSingle().Which;
        statements.Should().HaveCount(6);
        for (var i = 0; i < 2; i++)
        {
            var start = i * 3;
            statements[start].Should().StartWithEquivalentOf("drop table if exists").And.Contain("pg_temp");
            statements[start + 1].Should().StartWithEquivalentOf("create temporary table");
            statements[start + 2].Should().StartWithEquivalentOf("select");
            statements.Skip(start).Take(3).Should().OnlyContain(sql => sql.Contains(source.Name));
        }
        setup.CommandText = $"SELECT string_agg(\"Output\"::text, ',' ORDER BY \"Output\") FROM pg_temp.\"{source.Name}\"";
        setup.ExecuteScalar().Should().Be("303,505");
        setup.CommandText = """SELECT sum("Value") FROM "DeferredSeed" """;
        setup.ExecuteScalar().Should().Be(808L);
        output.WriteLine("results=303,505,303,505; native_batches=1; standalone=0; sessions=1; statements=6; sequential_copies=2; seed_sum=808");
    }

    private sealed class DeferredSeed
    {
        public int Value { get; set; }
    }

    private sealed class BatchObservation : ILoggerProvider, ILogger
    {
        public bool Measuring { get; set; }
        public List<string[]> Batches { get; } = [];
        public int Standalone { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => level is LogLevel.Debug or LogLevel.Information;

        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!Measuring)
                return;

            var text = formatter(state, exception);
            if (text.StartsWith("Executing batch:", StringComparison.Ordinal) &&
                state is IReadOnlyList<KeyValuePair<string, object?>> fields &&
                fields.FirstOrDefault(pair => pair.Key == "BatchCommands").Value is string[] statements)
                Batches.Add(statements);
            else if (text.StartsWith("Executing command:", StringComparison.Ordinal))
                Standalone++;
        }

        public ILogger CreateLogger(string categoryName) => this;
        public void Dispose() { }
    }
}
