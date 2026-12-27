using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineLoggingLiveTests
{
    [Fact]
    public void LoggingObservesSingleExecutingQueryMatrixRowsMessage()
    {
        var recorder = new RecordingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder =>
            builder.SetMinimumLevel(LogLevel.Debug).AddProvider(recorder));
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-logging-");
        try
        {
            using var db = (PgInlineDataContext)new DataContextBuilder()
                .UsePgInline(directory.FullName)
                .UseLoggerFactory(loggerFactory)
                .CreateDataContext();
            db.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);

            // Seed through the engine directly, exactly as the source
            // scenario seeds matrix_rows; the logger recorder is cleared
            // after seeding (and the plan cache purged) so only messages
            // of the single facade query below are observed.
            db.Engine.Execute("""
                create table matrix_rows (id integer primary key, bucket integer not null, label text not null);
                insert into matrix_rows values
                  (1, 1, 'left-match'), (2, 2, 'left-only'), (3, 2, 'left-only'),
                  (4, 1, 'right-match'), (5, 3, 'right-only');
                """);
            recorder.Clear();
            db.PurgeQueryCache();

            // DOB-001-LOGGER-MESSAGE only: one ordinary live query through
            // the facade -- the same Read() shape as the source scenario
            // (From<...>().Where(Id == 1).Select(Label)) -- with a logger
            // configured via UseLoggerFactory must produce exactly one
            // logger message of this same read that both starts with
            // "Executing query:" and contains matrix_rows. The recorder
            // was cleared immediately before this query and saw no other
            // facade query since, so the single matching message belongs
            // to this execution; an IQueryInterceptor record (DOB-002),
            // merely rendered SQL or a message of an unrelated query
            // would not satisfy this. Multiplicity is claimed only for
            // messages matching both signs in this scenario, not as a
            // contract on total log volume or any global logging
            // behavior, and no criterion is placed on the returned
            // sample. Connection-open (DOB-003), preparation (DOB-004),
            // entity Select denial (DOB-005) and E5 are not part of
            // this fact.
            _ = db.From<LoggingRow>().Where(x => x.Id == 1).Select(x => x.Label).ToList();
            recorder.Messages.Should().ContainSingle(message =>
                message.StartsWith("Executing query:", StringComparison.Ordinal)
                && message.Contains("matrix_rows", StringComparison.Ordinal));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        public List<string> Messages { get; } = [];

        public void Clear() => Messages.Clear();

        public ILogger CreateLogger(string categoryName) => new RecordingLogger(Messages);

        public void Dispose()
        {
        }

        private sealed class RecordingLogger(List<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) => messages.Add(formatter(state, exception));
        }
    }

    [SqlTable("matrix_rows")]
    private sealed class LoggingRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("bucket")]
        public int Bucket { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }
}
