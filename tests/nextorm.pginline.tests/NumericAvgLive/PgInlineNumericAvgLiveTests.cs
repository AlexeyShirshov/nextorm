using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineNumericAvgLiveTests
{
    [Fact]
    public void NumericAverageReturnsExpectedMeanDistinguishableFromOtherAggregates()
    {
        WithContext(db =>
        {
            db.Engine.Execute("""
                create table avg_rows (id integer primary key, amount integer not null);
                insert into avg_rows values
                  (1, 10), (2, 20), (3, 30), (4, 40), (5, 50);
                """);

            var source = db.From<AvgRow>();

            // Numeric AVG over all rows: mean(Id) = 3, mean(Amount) = 30.
            // Both differ from every other aggregate over the same data
            // (sum 15/150, count 5, min 1/10, max 5/50), so returning a
            // different aggregate — or merely executing successfully —
            // cannot pass. This is the numeric QFN-002 case only: the
            // combined historical N16 count observation (QFN-001) is
            // not asserted or credited here.
            var idAverage = source.Avg(x => x.Id);
            idAverage.Should().Be(3.0);
            idAverage.Should().NotBe(15.0);
            idAverage.Should().NotBe(5.0);
            idAverage.Should().NotBe(1.0);

            var amountAverage = source.Avg(x => x.Amount);
            amountAverage.Should().Be(30.0);
            amountAverage.Should().NotBe(150.0);
            amountAverage.Should().NotBe(5.0);
            amountAverage.Should().NotBe(10.0);
            amountAverage.Should().NotBe(50.0);

            // Filtered subset (Id >= 4): mean(Id) = 4.5 is fractional,
            // which no integer aggregate over {4, 5} (sum 9, count 2,
            // min 4, max 5) can mimic; mean(Amount) = 45 likewise
            // differs from sum 90, count 2, min 40 and max 50.
            var filteredIdAverage = source.Where(x => x.Id >= 4).Avg(x => x.Id);
            filteredIdAverage.Should().Be(4.5);
            filteredIdAverage.Should().NotBe(9.0);
            filteredIdAverage.Should().NotBe(2.0);
            filteredIdAverage.Should().NotBe(4.0);
            filteredIdAverage.Should().NotBe(5.0);

            var filteredAmountAverage = source.Where(x => x.Id >= 4).Avg(x => x.Amount);
            filteredAmountAverage.Should().Be(45.0);
            filteredAmountAverage.Should().NotBe(90.0);
            filteredAmountAverage.Should().NotBe(2.0);
            filteredAmountAverage.Should().NotBe(40.0);
            filteredAmountAverage.Should().NotBe(50.0);
        });
    }

    private static void WithContext(Action<PgInlineDataContext> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-numavg-");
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

    [SqlTable("avg_rows")]
    private sealed class AvgRow
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("amount")]
        public int Amount { get; set; }
    }
}
