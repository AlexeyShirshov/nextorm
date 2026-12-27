using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineRangeOverlapTests
{
    [Fact]
    public void CapturedInt4RangeOverlapReturnsOnlyIntersectingRows()
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-overlap-");
        try
        {
            using var context = (PgInlineDataContext)new DataContextBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataContext();
            context.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
            context.Engine.Execute("""
                create table range_overlap_probe (id integer primary key, span int4range);
                insert into range_overlap_probe values
                    (1, '[10,20)'), (2, '[5,15)'), (3, 'empty'), (4, '[25,30)');
                """);

            var window = new Range<int>(15, 25);
            var rows = context.From<OverlapItem>()
                .Where(x => SqlFunctions.Postgres.overlaps(x.Span, window))
                .Select(x => x.Id).ToList();

            rows.Should().Equal(1);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [SqlTable("range_overlap_probe")]
    private sealed class OverlapItem
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("span")]
        public Range<int> Span { get; set; }
    }
}
