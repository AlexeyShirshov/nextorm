using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineUnsignedBindingLiveTests
{
    [Fact]
    public void UintParameterAgainstInt8Column_ReturnsMatchingRow()
    {
        WithContext(db =>
        {
            Seed(db);

            // B6 uint control: the captured uint is bound as OID 26 and the
            // uint->long conversion renders cast(@u as bigint); seed row 2 is
            // the only int8 row equal to uint.MaxValue. Row 4 (-1) separates a
            // lossless widening from a wrapped/truncated binding.
            uint u = uint.MaxValue;
            db.From<UnsignedBindingRow>().Where(x => x.V == u).Select(x => x.Id).ToList()
                .Should().Equal(2L);
            PgInlineSqlTranslator.ToPgParameter(u).TypeOid.Should().Be(26u);
        });
    }

    [Fact]
    public void UlongParameterAgainstInt8Column_ReturnsMatchingRow()
    {
        WithContext(db =>
        {
            Seed(db);

            // B6 ulong case: the captured ulong is bound as Xid8 (OID 5069),
            // for which PostgreSQL has no direct cast to bigint. The
            // ulong->long conversion must reach the int8 column through a
            // server-supported cast chain while the parameter stays Xid8;
            // seed row 3 is the only int8 row equal to Int64.MaxValue.
            ulong ul = (ulong)long.MaxValue;
            db.From<UnsignedBindingRow>().Where(x => x.V == (long)ul).Select(x => x.Id).ToList()
                .Should().Equal(3L);
            PgInlineSqlTranslator.ToPgParameter(ul).TypeOid.Should().Be(5069u);
        });
    }

    [Fact]
    public void UlongParameterAboveInt64MaxAgainstInt8Column_ReturnsNoRow()
    {
        WithContext(db =>
        {
            Seed(db);

            // B6 ulong above-range case: ulong.MaxValue equals no int8 value.
            // The -1 seed row separates exact numeric comparison from an
            // unchecked wrap to Int64, which would incorrectly match row 4.
            ulong ul = ulong.MaxValue;
            db.From<UnsignedBindingRow>().Where(x => x.V == (long)ul).Select(x => x.Id).ToList()
                .Should().BeEmpty();
            PgInlineSqlTranslator.ToPgParameter(ul).TypeOid.Should().Be(5069u);
        });
    }

    private static void Seed(PgInlineDataSession db)
    {
        db.Engine.Execute("""
            create table unsigned_binding_items (id bigint primary key, v bigint not null);
            insert into unsigned_binding_items values
              (1, 42), (2, 4294967295), (3, 9223372036854775807), (4, -1), (5, 0);
            """);
    }

    private static void WithContext(Action<PgInlineDataSession> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-unsigned-binding-");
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

    [SqlTable("unsigned_binding_items")]
    private sealed class UnsignedBindingRow
    {
        [Key, Column("id")]
        public long Id { get; set; }

        [Column("v")]
        public long V { get; set; }
    }
}
