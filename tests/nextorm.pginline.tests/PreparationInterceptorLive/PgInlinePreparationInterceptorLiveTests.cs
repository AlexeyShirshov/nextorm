using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlinePreparationInterceptorLiveTests
{
    [Fact]
    public void PreparationInterceptorObservesPublicationAndResultDuringLiveQuery()
    {
        var recorder = new RecordingPreparationInterceptor();
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-dob004-");
        try
        {
            using var db = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName)
                .AddPreparationInterceptor(recorder)
                .CreateDataSession();
            db.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);

            // Seed through the engine directly; the recorder is cleared after
            // seeding (and the plan cache purged) so only preparation events
            // of the single facade query below are observed.
            db.Engine.Execute("""
                create table dob004_rows (id integer primary key, label text not null);
                insert into dob004_rows values (1, 'alpha'), (2, 'beta');
                """);
            recorder.Observations.Clear();
            db.PurgeQueryCache();

            // One ordinary live query through the facade. It succeeds against
            // the embedded engine and returns the seeded row, so every event
            // recorded from here on belongs to this same execution.
            db.From<Dob004Row>().Where(x => x.Id == 1).Select(x => x.Label).ToList()
                .Should().Equal("alpha");

            // DOB-004-PREP-EVENTS only: the configured preparation
            // interceptor must be observed receiving BOTH named events --
            // Publication and Result -- for this same successful live query.
            // Only the existence of these named events in the recorder, which
            // was cleared immediately before this query and saw no other
            // facade query since, is asserted; no event order and no exact
            // total count are claimed, and no global contract for all
            // queries is stated. A bypassed preparation (missing either
            // event) or events of another query fail here. Connection-open
            // interception (accepted in N29), logging, query interception
            // and entity-access policy are not part of this fact.
            recorder.Observations.Select(o => o.Event)
                .Should().Contain(QueryPreparationEvents.Publication)
                .And.Contain(QueryPreparationEvents.Result);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed record ObservedPreparation(QueryPreparationEvents Event, QueryPreparationOutcome? Outcome);

    private sealed class RecordingPreparationInterceptor : IQueryPreparationInterceptor
    {
        public List<ObservedPreparation> Observations { get; } = [];

        public void OnPreparation(in QueryPreparationObservation observation)
            => Observations.Add(new ObservedPreparation(observation.Event, observation.Outcome));
    }

    [SqlTable("dob004_rows")]
    private sealed class Dob004Row
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }
}
