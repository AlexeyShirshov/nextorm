using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineJoinLiveTests
{
    [Fact]
    public void LinqJoinSameSourceWhereAndSelectBothSides_ReturnsDistinguishedPairs()
    {
        WithContext(db =>
        {
            db.Engine.Execute("""
                create table matrix_rows (id integer primary key, bucket integer not null, label text not null);
                insert into matrix_rows values
                  (1, 1, 'left-match'), (2, 2, 'left-only'), (3, 2, 'left-only'),
                  (4, 1, 'right-match'), (5, 3, 'right-only');
                """);

            // QLN-003 self-join: both sides come from the same mapped source
            // and are read back through the transparent identifier after a
            // Where on both Ids. Only the (1, 4) pair satisfies Bucket
            // equality with left.Id <= 3 and right.Id >= 4, so the single
            // result distinguishes every side assignment: the Ids pin which
            // physical rows were paired and the labels pin which side each
            // projected column was read from. A collapsed or swapped side
            // changes the Ids, the labels, or the pair count.
            var rows = db.From<JoinRow>().AsQueryable();
            var joined = (from left in rows
                          join right in rows on left.Bucket equals right.Bucket
                          where left.Id <= 3 && right.Id >= 4
                          select new
                          {
                              LeftId = left.Id,
                              RightId = right.Id,
                              Left = left.Label,
                              Right = right.Label
                          }).ToList();

            var single = joined.Should().ContainSingle().Which;
            single.LeftId.Should().Be(1);
            single.RightId.Should().Be(4);
            single.Left.Should().Be("left-match");
            single.Right.Should().Be("right-match");
        });
    }

    private static void WithContext(Action<PgInlineDataContext> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-join-live-");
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

    [SqlTable("matrix_rows")]
    private sealed class JoinRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("bucket")]
        public int Bucket { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }
}
