using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineTypedResultsLiveTests
{
    [Fact]
    public void GroupBySqlCount_ReturnsIntCountsPerBucket()
    {
        WithContext(context =>
        {
            SeedRows(context);

            var first = context.From<TypedResultsRow>().GroupBy(x => x.Bucket)
                .Select(x => new { x.Bucket, Count = SqlFunctions.Sql.count() }).ToList();
            var second = context.From<TypedResultsRow>().GroupBy(x => x.Bucket)
                .Select(x => new { x.Bucket, Count = SqlFunctions.Sql.count() }).ToList();

            first.OrderBy(x => x.Bucket).Select(x => (x.Bucket, x.Count))
                .Should().Equal((10, 3), (20, 1), (30, 2));
            second.OrderBy(x => x.Bucket).Select(x => (x.Bucket, x.Count))
                .Should().Equal((10, 3), (20, 1), (30, 2));
        });
    }

    [Fact]
    public void WindowRowNumber_ReturnsIntRanksPerNamedWindow()
    {
        WithContext(context =>
        {
            SeedRows(context);
            var source = context.From<TypedResultsRow>();

            var values = source.Window("w", partitionBy: [x => x.Bucket], orderBy: [source.Asc(x => x.Id)])
                .Select(x => new { x.Id, Rank = SqlFunctions.Sql.row_number().Over("w") }).ToList();

            values.OrderBy(x => x.Id).Select(x => (x.Id, x.Rank))
                .Should().Equal((1, 1), (2, 2), (3, 3), (4, 1), (5, 1), (6, 2));
        });
    }

    [Fact]
    public void PgVectorPropertyProjection_ReturnsTypedVectorComponents()
    {
        WithContext(context =>
        {
            context.Engine.Execute("create extension if not exists vector");
            context.Engine.Execute("create table typed_results_vectors (id integer primary key, value vector(3))");
            context.Engine.Execute("insert into typed_results_vectors values (1, '[9,8,7]'), (2, '[0.5,-2,1.5]')");

            var actual = context.From<TypedVectorRow>().Where(x => x.Id == 2).Select(x => x.Value).ToList();

            var vector = actual.Should().ContainSingle().Which;
            vector.Should().Be(PgVector.Parse("[0.5,-2,1.5]"));
            vector.ToArray().Should().Equal(0.5f, -2f, 1.5f);
            vector.Dimensions.Should().Be(3);
            vector.ToString().Should().Be("[0.5,-2,1.5]");
        });
    }

    private static void SeedRows(PgInlineDataContext context)
    {
        context.Engine.Execute("""
            create table typed_results_rows (id integer primary key, bucket integer not null, label text not null);
            insert into typed_results_rows values
              (1, 10, 'a'), (2, 10, 'b'), (3, 10, 'c'),
              (4, 20, 'd'),
              (5, 30, 'e'), (6, 30, 'f');
            """);
    }

    private static void WithContext(Action<PgInlineDataContext> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-typed-results-");
        try
        {
            using var context = (PgInlineDataContext)new DataContextBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataContext();
            run(context);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [SqlTable("typed_results_rows")]
    private sealed class TypedResultsRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("bucket")]
        public int Bucket { get; set; }

        [Column("label")]
        public string Label { get; set; } = "";
    }

    [SqlTable("typed_results_vectors")]
    private sealed class TypedVectorRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("value")]
        public PgVector Value { get; set; }
    }
}
