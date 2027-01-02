using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

/// <summary>
/// RED probe for issue #667 (S1): reverse column casts (bigint column read/projected
/// as ulong) on raw PgInline routes. Assertions encode the checked-conversion
/// contract from contract-record.md (non-negative values return the equal ulong;
/// negative values throw OverflowException). On the anchor snapshot these are
/// expected to FAIL (current behavior lacks a reverse-cast route), which is the
/// intended RED evidence when executed on a glibc >= 2.39 CI host.
/// </summary>
public sealed class PgInlineReverseCastLiveProbeTests
{
    [Fact]
    public void LinqProjection_UlongCastOfPositiveBigint_ReturnsEqualUlong()
    {
        WithContext(db =>
        {
            Seed(db);

            db.From<ReverseCastRow>()
                .Where(x => x.Id == 1)
                .Select(x => (ulong)x.V)
                .ToList()
                .Should()
                .Equal(42UL);

            db.From<ReverseCastRow>()
                .Where(x => x.Id == 2)
                .Select(x => (ulong)x.V)
                .ToList()
                .Should()
                .Equal((ulong)long.MaxValue);
        });
    }

    [Fact]
    public void LinqProjection_UlongCastOfNegativeBigint_ThrowsOverflowException()
    {
        WithContext(db =>
        {
            Seed(db);

            FluentActions.Invoking(() => db.From<ReverseCastRow>()
                    .Where(x => x.Id == 3)
                    .Select(x => (ulong)x.V)
                    .ToList())
                .Should()
                .Throw<OverflowException>();
        });
    }

    [Fact]
    public void RawRead_UlongOfPositiveBigint_ReturnsEqualUlong()
    {
        WithContext(db =>
        {
            Seed(db);

            using var result = db.ExecuteRaw(
                "select v from reverse_cast_items where id = @id order by id",
                new ProcedureParameter("id", 1L));

            result.Read<ulong>().Should().Equal(42UL);
        });
    }

    [Fact]
    public void RawRead_UlongOfNegativeBigint_ThrowsOverflowException()
    {
        WithContext(db =>
        {
            Seed(db);

            FluentActions.Invoking(() =>
                {
                    using var result = db.ExecuteRaw(
                        "select v from reverse_cast_items where id = @id order by id",
                        new ProcedureParameter("id", 3L));
                    result.Read<ulong>();
                })
                .Should()
                .Throw<OverflowException>();
        });
    }

    private static void Seed(PgInlineDataSession db)
    {
        db.Engine.Execute("""
            create table reverse_cast_items (id bigint primary key, v bigint not null);
            insert into reverse_cast_items values
              (1, 42), (2, 9223372036854775807), (3, -1), (4, 0);
            """);
    }

    private static void WithContext(Action<PgInlineDataSession> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-reverse-cast-probe-");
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

    [SqlTable("reverse_cast_items")]
    private sealed class ReverseCastRow
    {
        [Key, Column("id")]
        public long Id { get; set; }

        [Column("v")]
        public long V { get; set; }
    }
}
