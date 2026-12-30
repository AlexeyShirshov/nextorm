using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineUnsignedPropertyTests
{
    [Fact]
    public void RoundTripsMappedByte()
    {
        const byte expected = 255;
        WithContext(context =>
        {
            context.Engine.Execute("create table unsigned_bytes (value smallint not null)");
            context.CreateInsertBuilder<ByteRow>().Values(new ByteRow { Value = expected }).Insert();

            context.From<ByteRow>().ToList().Should().ContainSingle().Which.Value.Should().Be(expected);
        });
    }

    [Fact]
    public void RoundTripsMappedUShort()
    {
        const ushort expected = 65535;
        WithContext(context =>
        {
            context.Engine.Execute("create table unsigned_shorts (value integer not null)");
            context.CreateInsertBuilder<UShortRow>().Values(new UShortRow { Value = expected }).Insert();

            context.From<UShortRow>().ToList().Should().ContainSingle().Which.Value.Should().Be(expected);
        });
    }

    private static void WithContext(Action<PgInlineDataSession> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-unsigned-properties-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataSession();
            run(context);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [SqlTable("unsigned_bytes")]
    private sealed class ByteRow
    {
        [Column("value")]
        public byte Value { get; set; }
    }

    [SqlTable("unsigned_shorts")]
    private sealed class UShortRow
    {
        [Column("value")]
        public ushort Value { get; set; }
    }
}
