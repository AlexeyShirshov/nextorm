using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

/// <summary>
/// Live proof (CI on a glibc-capable host) of E5-CONSTRUCT-FIRST: the session creation whose
/// acquisition opens the embedded engine reports exactly one opening/opened pair plus the debug
/// <c>Opening connection</c> log on a facade connection over the new engine, before any query:
/// Opening is raised before the engine-opening construction completes (facade not yet attached
/// to any executor), Opened after it succeeds on the same facade attached to the live engine.
/// A second session sharing the live engine reports nothing at creation. The ordinary facade
/// opening on first query (credited separately) is unchanged.
/// </summary>
public sealed class PgInlineFirstEngineOpenLiveTests
{
    [Fact]
    public void FirstSessionCreationReportsEngineOpeningAndSharingSessionReportsNoneAtCreation()
    {
        var recorder = new RecordingConnectionInterceptor();
        var loggerRecorder = new RecordingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder =>
            builder.SetMinimumLevel(LogLevel.Debug).AddProvider(loggerRecorder));
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-first-open-");
        try
        {
            PgInlineDbConnection firstOpenConnection;
            using (var db = (PgInlineDataSession)new DataSessionBuilder()
                       .UsePgInline(directory.FullName)
                       .AddInterceptor(recorder)
                       .UseLoggerFactory(loggerFactory)
                       .CreateDataSession())
            {
                db.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);

                // Observed immediately after creation, before any GetConnection/query on this
                // session: exactly one opening (Closed) then opened (Open) pair, bound to this
                // creating session and to a facade connection over the same engine instance,
                // plus exactly one debug "Opening connection" log for the same opening.
                recorder.Events.Should().HaveCount(2);
                recorder.Events[0].Callback.Should().Be("opening");
                recorder.Events[0].State.Should().Be(ConnectionState.Closed);
                // Order proof: at Opening the facade is not yet attached to any executor, so
                // the engine-opening construction has not completed (Opening precedes it);
                // at Opened the same facade is attached to the session's live engine.
                recorder.Events[0].EngineState.Should().Be("not-attached");
                recorder.Events[1].Callback.Should().Be("opened");
                recorder.Events[1].State.Should().Be(ConnectionState.Open);
                recorder.Events[1].EngineState.Should().Be("attached");
                recorder.Events[0].Connection.Should().BeOfType<PgInlineDbConnection>();
                recorder.Events[1].Connection.Should().BeSameAs(recorder.Events[0].Connection);
                recorder.Events[0].DataSession.Should().BeSameAs(db);
                recorder.Events[1].DataSession.Should().BeSameAs(db);
                firstOpenConnection = (PgInlineDbConnection)recorder.Events[0].Connection;
                firstOpenConnection.Engine.Should().BeSameAs(db.Engine);
                loggerRecorder.Messages.Should().ContainSingle(message =>
                    message.Level == LogLevel.Debug && message.Message == "Opening connection");

                // The credited facade opening is unchanged: seeding through the engine, then
                // the first ordinary query, opens the session's own facade connection with its
                // own opening/opened pair bound to that connection instance.
                db.Engine.Execute("""
                    create table first_open_rows (id integer primary key, label text not null);
                    insert into first_open_rows values (1, 'alpha');
                    """);
                recorder.Events.Clear();
                var facade = db.GetConnection();
                facade.Should().NotBeSameAs(firstOpenConnection);
                db.From<FirstOpenRow>().OrderBy(x => x.Id).Select(x => x.Label).ToList()
                    .Should().Equal("alpha");
                recorder.Events.Should().Contain(e =>
                    e.Callback == "opening"
                    && ReferenceEquals(e.Connection, facade)
                    && ReferenceEquals(e.DataSession, db)
                    && e.State == ConnectionState.Closed);
                recorder.Events.Should().Contain(e =>
                    e.Callback == "opened"
                    && ReferenceEquals(e.Connection, facade)
                    && ReferenceEquals(e.DataSession, db)
                    && e.State == ConnectionState.Open);

                // A second session for the same directory reuses the live engine: its creation
                // reports no engine opening, and it shares the very same engine instance.
                var sharingRecorder = new RecordingConnectionInterceptor();
                using (var sharing = (PgInlineDataSession)new DataSessionBuilder()
                           .UsePgInline(directory.FullName)
                           .AddInterceptor(sharingRecorder)
                           .CreateDataSession())
                {
                    sharingRecorder.Events.Should().BeEmpty();
                    sharing.Engine.Should().BeSameAs(db.Engine);
                }
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed record ObservedEvent(string Callback, DbConnection Connection, ConnectionState State, IDataSession DataSession, string EngineState);

    private sealed class RecordingConnectionInterceptor : IConnectionInterceptor
    {
        public List<ObservedEvent> Events { get; } = [];

        public void ConnectionOpening(ConnectionEventData eventData)
            => Events.Add(new ObservedEvent("opening", eventData.Connection, eventData.Connection.State, eventData.DataSession, DescribeEngine(eventData.Connection)));

        public void ConnectionOpened(ConnectionEventData eventData)
            => Events.Add(new ObservedEvent("opened", eventData.Connection, eventData.Connection.State, eventData.DataSession, DescribeEngine(eventData.Connection)));

        private static string DescribeEngine(DbConnection connection)
        {
            if (connection is not PgInlineDbConnection facade)
                return "other";
            try
            {
                _ = facade.Engine;
                return "attached";
            }
            catch (InvalidOperationException)
            {
                return "not-attached";
            }
        }
    }

    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        public List<(LogLevel Level, string Message)> Messages { get; } = [];

        public ILogger CreateLogger(string categoryName) => new RecordingLogger(Messages);

        public void Dispose()
        {
        }

        private sealed class RecordingLogger(List<(LogLevel Level, string Message)> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
                => messages.Add((logLevel, formatter(state, exception)));
        }
    }

    [SqlTable("first_open_rows")]
    private sealed class FirstOpenRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }
}
