using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineExecuteRawLiveTests
{
    [Fact]
    public void ExecuteRawNamedParameterBindsByNameAndPersistsBoundEffect()
    {
        WithContext(db =>
        {
            db.Engine.Execute("""
                create table raw_named_rows (id integer primary key, bucket integer not null, label text not null);
                insert into raw_named_rows values
                  (1, 1, 'left-match'), (2, 2, 'left-only'), (3, 2, 'left-only'),
                  (4, 1, 'right-match'), (5, 3, 'right-only');
                """);

            using (var target2 = db.ExecuteRaw(
                       "select distinct label from raw_named_rows where bucket = @target order by label",
                       new ProcedureParameter("target", 2)))
            {
                target2.Read<string>().Should().Equal("left-only");
            }

            using (var target3 = db.ExecuteRaw(
                       "select distinct label from raw_named_rows where bucket = @target order by label",
                       new ProcedureParameter("target", 3)))
            {
                target3.Read<string>().Should().Equal("right-only");
            }

            using (var targetUnknown = db.ExecuteRaw(
                       "select distinct label from raw_named_rows where bucket = @target order by label",
                       new ProcedureParameter("target", 99)))
            {
                targetUnknown.Read<string>().Should().BeEmpty();
            }

            // Parameters are deliberately supplied in (label, bucket, id) order while the SQL
            // placeholders follow column order (@id, @bucket, @label): positional misbinding
            // would put the text value into the integer id column and fail, a no-op leaves no row.
            using (var insert = db.ExecuteRaw(
                       "insert into raw_named_rows (id, bucket, label) values (@id, @bucket, @label)",
                       new ProcedureParameter("label", "raw-inserted"),
                       new ProcedureParameter("bucket", 3),
                       new ProcedureParameter("id", 6)))
            {
                insert.OutputParameters.Should().BeEmpty();
            }

            var inserted = db.From<RawRow>().Where(x => x.Id == 6)
                .Select(x => new { x.Id, x.Bucket, x.Label }).ToList();
            inserted.Should().Equal(new { Id = 6, Bucket = 3, Label = "raw-inserted" });
            var state = db.From<RawRow>().OrderBy(x => x.Id).Select(x => x.Label).ToList();
            state.Should().Equal("left-match", "left-only", "left-only", "right-match", "right-only", "raw-inserted");

            using var insertedByBoundBucket = db.ExecuteRaw(
                "select label from raw_named_rows where id = @id",
                new ProcedureParameter("id", 6));
            insertedByBoundBucket.Read<string>().Should().Equal("raw-inserted");
        });
    }

    private static void WithContext(Action<PgInlineDataSession> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-execute-raw-");
        try
        {
            using var db = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataSession();
            db.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
            run(db);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [SqlTable("raw_named_rows")]
    private sealed class RawRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("bucket")]
        public int Bucket { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }
}
