using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class StandaloneProviderTests
{
    [Fact]
    public void StandaloneProvider_ShouldRunParameterizedQueryAndMutationInTheConsumerProcess()
    {
        var dataDirectory = Directory.CreateTempSubdirectory("nextorm-pginline-");
        try
        {
            using var context = (PgInlineDataContext)new DataContextBuilder()
                .UsePgInline(dataDirectory.FullName)
                .CreateDataContext();
            context.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
            context.Engine.Execute("create table standalone_items (id integer primary key, name text not null)");

            var expected = new Item { Id = 10, Name = "standalone" };
            context.CreateInsertBuilder<Item>().Values(expected).Returning().ToList()
                .Should().ContainSingle().Which.Should().BeEquivalentTo(expected);

            var id = expected.Id;
            var query = context.From<Item>().Where(x => x.Id == id);
            query.ToList().Should().ContainSingle().Which.Should().BeEquivalentTo(expected);
            id++;
            query.ToList().Should().BeEmpty();
        }
        finally
        {
            dataDirectory.Delete(recursive: true);
        }
    }

    [Fact]
    public void StandaloneProvider_ShouldCompareMappedTextAndBinaryArrays()
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-arrays-");
        try
        {
            using var context = (PgInlineDataContext)new DataContextBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataContext();
            context.Engine.Execute("""
                create table standalone_arrays (id integer primary key, labels text[], blobs bytea[]);
                """);
            context.Engine.Execute("""
                insert into standalone_arrays values
                    (1, array['a,b', chr(34), chr(92), '', 'NULL'], array[decode('00ff', 'hex'), decode('', 'hex')]),
                    (2, array['a', 'b'], array[decode('ff00', 'hex')])
                """);
            string[] labels = ["a,b", "\"", "\\", "", "NULL"];
            byte[][] blobs = [[0, 255], []];

            context.From<ArrayItem>().Where(x => x.Labels == labels && x.Blobs == blobs)
                .Select(x => x.Id).ToList().Should().Equal(1);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData((byte)255, 255L)]
    [InlineData((sbyte)-128, -128L)]
    [InlineData((ushort)65535, 65535L)]
    public void StandaloneProvider_ShouldCompareSmallIntegerParameterWithInt8(object value, long expected)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-small-int-");
        try
        {
            using var context = (PgInlineDataContext)new DataContextBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataContext();
            context.Engine.Execute("create table small_integer_items (id bigint primary key)");
            context.Engine.Execute($"insert into small_integer_items values ({expected - 1}), ({expected})");
            var parameter = PgInlineSqlTranslator.ToPgParameter(value);
            context.Engine.Scalar<long>("select id from small_integer_items where id = $1", [parameter])
                .Should().Be(expected);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [SqlTable("standalone_arrays")]
    private sealed class ArrayItem
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("labels")]
        public string[] Labels { get; set; } = [];

        [Column("blobs")]
        public byte[][] Blobs { get; set; } = [];
    }

    [SqlTable("standalone_items")]
    private sealed class Item
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string Name { get; set; } = string.Empty;
    }
}
