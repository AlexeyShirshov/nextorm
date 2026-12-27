using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineCteLiveTests
{
    [Fact]
    public void CteQueryReturnsExpectedRowsFromCteSubset()
    {
        WithContext(db =>
        {
            db.Engine.Execute("""
                create table cte_rows (id integer primary key, bucket integer not null, label text not null);
                insert into cte_rows values
                  (1, 1, 'left-match'), (2, 2, 'left-only'), (3, 2, 'left-only'),
                  (4, 1, 'right-match'), (5, 3, 'right-only');
                """);

            var cte = db.From<CteRow>().Where(x => x.Id >= 4).ToCommand().AsCte("cte_right");

            var labels = db.From(cte).OrderBy(x => x.Id).Select(x => x.Label).ToList();
            labels.Should().Equal("right-match", "right-only");

            var rows = db.From(cte).OrderBy(x => x.Id)
                .Select(x => new { x.Id, x.Bucket, x.Label }).ToList();
            rows.Should().Equal(
                new { Id = 4, Bucket = 1, Label = "right-match" },
                new { Id = 5, Bucket = 3, Label = "right-only" });

            // The CTE subset (Id >= 4), not the base table, must drive these results:
            // over the base table bucket 1 would also return id 1 ('left-match'),
            // and the unfiltered count would be 5 instead of the CTE count 2.
            var bucketOne = db.From(cte).Where(x => x.Bucket == 1)
                .OrderBy(x => x.Id).Select(x => x.Label).ToList();
            bucketOne.Should().Equal("right-match");

            var bucketThree = db.From(cte).Where(x => x.Bucket == 3)
                .OrderBy(x => x.Id).Select(x => x.Label).ToList();
            bucketThree.Should().Equal("right-only");

            db.From(cte).Count().Should().Be(2);
        });
    }

    private static void WithContext(Action<PgInlineDataContext> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-cte-");
        try
        {
            using var db = (PgInlineDataContext)new DataContextBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataContext();
            db.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
            run(db);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [SqlTable("cte_rows")]
    private sealed class CteRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("bucket")]
        public int Bucket { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }
}
