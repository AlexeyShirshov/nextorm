using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineCountLiveTests
{
    [Fact]
    public void SeparateCountReturnsRowCardinalityAsInt64()
    {
        WithContext(db =>
        {
            db.Engine.Execute("""
                create table count_rows (id integer primary key, amount integer not null);
                insert into count_rows values
                  (10, 100), (20, 200), (30, 300), (40, 400), (50, 500);
                """);

            var source = db.From<CountRow>();

            // QFN-001 only: a separate scalar count of the matching rows.
            // Over this sample the cardinality 5 differs from every other
            // aggregate over the same data (sum 150/1500, min 10/100,
            // max 50/500, avg 30/300 for Id/Amount), so a GroupBy result,
            // another aggregate, or mere successful execution cannot pass.
            // The terminal is the 64-bit count: PostgreSQL count(*) is
            // bigint (OID 20) and the CLR result is Int64, asserted below
            // at the reader boundary without any conversion that could
            // hide a wrong raw type. The int Count() terminal is not
            // asserted as QFN-001 proof.
            var fullCount = source.LongCount();
            fullCount.Should().Be(5L);
            fullCount.Should().NotBe(150L);
            fullCount.Should().NotBe(1500L);
            fullCount.Should().NotBe(10L);
            fullCount.Should().NotBe(100L);
            fullCount.Should().NotBe(50L);
            fullCount.Should().NotBe(500L);
            fullCount.Should().NotBe(30L);
            fullCount.Should().NotBe(300L);
            ((object)fullCount).Should().BeOfType<long>();

            // Filtered subset (Id >= 30): cardinality 3, distinct from
            // sum 120, min 30, max 50 and avg 40 over {30, 40, 50}.
            var filteredCount = source.Where(x => x.Id >= 30).LongCount();
            filteredCount.Should().Be(3L);
            filteredCount.Should().NotBe(120L);
            filteredCount.Should().NotBe(30L);
            filteredCount.Should().NotBe(50L);
            filteredCount.Should().NotBe(40L);

            // Empty subset: cardinality 0.
            var emptyCount = source.Where(x => x.Id > 1000).LongCount();
            emptyCount.Should().Be(0L);

            // Raw reader boundary: OID 20 surfaces as CLR Int64 natively.
            AssertRawCount(db, "select count(*) as n from count_rows", 5L);
            AssertRawCount(db, "select count(*) as n from count_rows where id >= 30", 3L);
        });
    }

    private static void AssertRawCount(PgInlineDataContext db, string sql, long expected)
    {
        var result = db.Engine.Query(sql);
        using var reader = new PgInlineDbDataReader(result, connection: null, closeConnectionOnDispose: false);
        reader.Read().Should().BeTrue();
        reader.GetFieldType(0).Should().Be(typeof(long));
        reader.GetValue(0).Should().BeOfType<long>().Which.Should().Be(expected);
        reader.GetInt64(0).Should().Be(expected);
        reader.Read().Should().BeFalse();
    }

    private static void WithContext(Action<PgInlineDataContext> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-count-");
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

    [SqlTable("count_rows")]
    private sealed class CountRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("amount")]
        public int Amount { get; set; }
    }
}
