using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineJoinSetLiveTests
{
    [Theory]
    [InlineData("QCC-022")]
    [InlineData("QCC-023")]
    [InlineData("QCC-024")]
    public void KeyedSetOperations(string criterion)
    {
        WithContext(db =>
        {
            Seed(db);
            var left = db.From<JoinSetLiveRow>().Where(x => x.Id <= 3);
            var right = db.From<JoinSetLiveRow>().Where(x => x.Id >= 4);
            var rows = criterion switch
            {
                "QCC-022" => left.UnionBy(right, x => x.Bucket),
                "QCC-023" => left.IntersectBy(right, x => x.Bucket),
                "QCC-024" => left.ExceptBy(right, x => x.Bucket),
                _ => throw new ArgumentOutOfRangeException(nameof(criterion))
            };
            var actual = rows.ToList().OrderBy(x => x.Bucket).Select(x => (x.Bucket, x.Label)).ToArray();
            switch (criterion)
            {
                case "QCC-022": actual.Should().Equal((1, "left-match"), (2, "left-only"), (3, "right-only")); break;
                case "QCC-023": actual.Should().Equal((1, "left-match")); break;
                case "QCC-024": actual.Should().Equal((2, "left-only")); break;
            }
        });
    }

    [Fact]
    public void JoinAndSetOperations()
    {
        WithContext(db =>
        {
            Seed(db);
            var source = db.From<JoinSetLiveRow>();
            var left = source.Where(x => x.Id <= 3).Select(x => x.Bucket);
            var right = source.Where(x => x.Id >= 4).Select(x => x.Bucket);
            var union = left.Union(right).ToList().Order().ToArray();
            var all = left.UnionAll(right).ToList().Order().ToArray();
            var intersection = left.Intersect(right).ToList().Order().ToArray();
            var difference = left.Except(right).ToList().Order().ToArray();
            union.Should().Equal(1, 2, 3);
            all.Should().Equal(1, 1, 2, 2, 3);
            intersection.Should().Equal(1);
            difference.Should().Equal(2);
        });
    }

    [Theory]
    [InlineData("QCC-006")]
    [InlineData("QCC-007")]
    [InlineData("QCC-008")]
    [InlineData("QCC-010")]
    public void FluentJoins(string criterion)
    {
        WithContext(db =>
        {
            Seed(db);
            var left = db.From<JoinSetLiveRow>().Where(x => x.Id <= 3);
            var right = db.From<JoinSetLiveRow>().Where(x => x.Id >= 4).ToCommand();
            var query = criterion switch
            {
                "QCC-006" => left.Join(right, (a, b) => a.Bucket == b.Bucket),
                "QCC-007" => left.LeftJoin(right, (a, b) => a.Bucket == b.Bucket),
                "QCC-008" => left.RightJoin(right, (a, b) => a.Bucket == b.Bucket),
                "QCC-010" => left.CrossJoin(right),
                _ => throw new ArgumentOutOfRangeException(nameof(criterion))
            };
            var actual = query.Select(p => new { Left = (int?)p.Item1.Id, Right = (int?)p.Item2.Id })
                .ToList().OrderBy(x => x.Left).ThenBy(x => x.Right).Select(x => (x.Left, x.Right)).ToArray();
            switch (criterion)
            {
                case "QCC-006": actual.Should().Equal(((int?)1, (int?)4)); break;
                case "QCC-007": actual.Should().Equal((1, 4), (2, null), (3, null)); break;
                case "QCC-008": actual.Should().Equal((null, 5), (1, 4)); break;
                case "QCC-010": actual.Should().Equal((1, 4), (1, 5), (2, 4), (2, 5), (3, 4), (3, 5)); break;
            }
        });
    }

    private static void Seed(PgInlineDataSession db) => db.Engine.Execute("""
        create table joinset_live_rows (id integer primary key, bucket integer not null, label text not null);
        insert into joinset_live_rows values
          (1, 1, 'left-match'), (2, 2, 'left-only'), (3, 2, 'left-only'),
          (4, 1, 'right-match'), (5, 3, 'right-only');
        """);

    private static void WithContext(Action<PgInlineDataSession> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-joinset-");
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

    [SqlTable("joinset_live_rows")]
    private sealed class JoinSetLiveRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("bucket")]
        public int Bucket { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }
}
