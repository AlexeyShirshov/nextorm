using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Data.Common;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineConnectionOpenInterceptorLiveTests
{
    [Fact]
    public void ConnectionInterceptorParticipatesInFacadeOpenDuringLiveQuery()
    {
        var recorder = new RecordingConnectionInterceptor();
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-dobopen-");
        try
        {
            using var db = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName)
                .AddInterceptor(recorder)
                .CreateDataSession();
            db.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);

            // Seed through the engine directly; the recorder is cleared after
            // seeding so only events of the facade opening below are observed.
            db.Engine.Execute("""
                create table dob_rows (id integer primary key, label text not null);
                insert into dob_rows values (1, 'alpha'), (2, 'beta');
                """);
            recorder.Events.Clear();

            var facade = db.GetConnection();
            facade.Should().BeOfType<PgInlineDbConnection>();

            // One ordinary live query through the facade. Its first execution
            // opens the facade connection (PgInlineDbConnection.Open) via the
            // standard opening path and returns the seeded rows from the
            // embedded engine, so the opening is bound to a real execution.
            db.From<DobRow>().OrderBy(x => x.Id).Select(x => x.Label).ToList()
                .Should().Equal("alpha", "beta");

            // DOB-OPEN-INTERCEPT-LIVE only: the configured interceptor must be
            // observed participating in this same opening of this same facade
            // connection -- opening while it is still Closed, opened while it
            // is Open, both bound to this context and this connection
            // instance. Only the existence of these bound events, recorded at
            // execution time, is asserted; no exact total count and no event
            // order beyond this binding is claimed. A bypassed opening (a
            // direct facade Open) or a log-only record produces no such bound
            // events and fails here. Logging, query/preparation interception
            // and entity-access policy are not part of this fact.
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
            facade.State.Should().Be(ConnectionState.Open);

            // The read changed nothing.
            db.From<DobRow>().OrderBy(x => x.Id).Select(x => x.Label).ToList()
                .Should().Equal("alpha", "beta");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed record ObservedEvent(string Callback, DbConnection Connection, ConnectionState State, IDataSession DataSession);

    private sealed class RecordingConnectionInterceptor : IConnectionInterceptor
    {
        public List<ObservedEvent> Events { get; } = [];

        public void ConnectionOpening(ConnectionEventData eventData)
            => Events.Add(new ObservedEvent("opening", eventData.Connection, eventData.Connection.State, eventData.DataSession));

        public void ConnectionOpened(ConnectionEventData eventData)
            => Events.Add(new ObservedEvent("opened", eventData.Connection, eventData.Connection.State, eventData.DataSession));
    }

    [SqlTable("dob_rows")]
    private sealed class DobRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }
}
