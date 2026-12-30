using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineRangeColumnsTests
{
    [Fact]
    public void ProjectsBoundedInt4RangeThroughRangeColumns()
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-range-columns-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataSession();
            context.Engine.Execute("""
                create table range_columns_source (span int4range not null);
                insert into range_columns_source values ('[3,11)');
                create view range_columns_projection as
                    select lower(span) as span_low, upper(span) as span_high
                    from range_columns_source;
                """);

            var rows = context.From<ProjectedRange>().ToList();

            rows.Should().ContainSingle().Which.Span.Should().Be(new Range<int>(3, 11));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [SqlTable("range_columns_projection")]
    private sealed class ProjectedRange
    {
        [RangeColumns("span_low", "span_high")]
        public Range<int> Span { get; set; }
    }
}
