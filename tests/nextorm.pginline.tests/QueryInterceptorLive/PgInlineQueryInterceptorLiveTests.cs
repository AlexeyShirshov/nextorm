using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineQueryInterceptorLiveTests
{
    [Fact]
    public void QueryInterceptorObservesExecutedMatrixRowsCommand()
    {
        var recorder = new RecordingQueryInterceptor();
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-queryinterceptor-");
        try
        {
            using var db = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName)
                .AddInterceptor((IQueryInterceptor)recorder)
                .CreateDataSession();
            db.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);

            // Seed through the engine directly, exactly as the source
            // scenario seeds matrix_rows; the recorder is cleared after
            // seeding (and the plan cache purged) so only the executed
            // command of the single facade query below is observed.
            db.Engine.Execute("""
                create table matrix_rows (id integer primary key, bucket integer not null, label text not null);
                insert into matrix_rows values
                  (1, 1, 'left-match'), (2, 2, 'left-only'), (3, 2, 'left-only'),
                  (4, 1, 'right-match'), (5, 3, 'right-only');
                """);
            recorder.Clear();
            db.PurgeQueryCache();

            // DOB-QUERY-RESULT / DOB-QUERY-INTERCEPT only: one ordinary live
            // query through the facade -- the same Read() shape as the source
            // scenario (From<...>().Where(Id == 1).Select(Label)) -- must
            // return ["left-match"], and the configured IQueryInterceptor
            // must observe exactly one executed command of this same query,
            // whose text contains matrix_rows. The recorder was cleared
            // immediately before this query and saw no other facade query
            // since, so the single recorded command belongs to this
            // execution; a logger record (DOB-001), merely rendered SQL or
            // a command of an unrelated query would not satisfy this.
            // Multiplicity/order are claimed only for this scenario, not as
            // a global callback contract. Connection-open (DOB-003),
            // preparation (DOB-004), entity Select denial (DOB-005) and E5
            // are not part of this fact.
            db.From<QueryInterceptorRow>().Where(x => x.Id == 1).Select(x => x.Label).ToList()
                .Should().Equal("left-match");
            recorder.Commands.Should().ContainSingle(command =>
                command.Contains("matrix_rows", StringComparison.Ordinal));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private sealed class RecordingQueryInterceptor : IQueryInterceptor
    {
        public List<string> Commands { get; } = [];

        public void Clear() => Commands.Clear();

        public void CommandExecuted(CommandEventData eventData, DbCommand command, TimeSpan elapsed)
            => Commands.Add(command.CommandText);
    }

    [SqlTable("matrix_rows")]
    private sealed class QueryInterceptorRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("bucket")]
        public int Bucket { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }
}
