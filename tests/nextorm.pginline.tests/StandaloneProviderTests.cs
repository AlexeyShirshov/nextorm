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
    public void StandaloneProvider_ShouldReadFixedIntervalsAcrossOutputStyles()
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-interval-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataSession();
            context.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
            foreach (var style in new[] { "postgres", "postgres_verbose", "sql_standard", "iso_8601" })
            {
                context.Engine.Execute($"set intervalstyle = '{style}'");
                context.Engine.Scalar<string>("show intervalstyle").Should().Be(style);
                var result = context.Engine.Query("""
                    select interval '-1 day -2 hours -3 minutes -4.123456 seconds' as negative,
                           interval '-1 day +2 hours +3 minutes +4.123456 seconds' as mixed,
                           interval '0' as zero, null::interval as missing
                    """);
                using var reader = new PgInlineDbDataReader(result, connection: null, closeConnectionOnDispose: false);
                reader.Read().Should().BeTrue();
                reader.GetValue(0).Should().BeOfType<TimeSpan>().Which.Ticks.Should().Be(-937841234560L, style);
                reader.GetFieldValue<TimeSpan>(1).Ticks.Should().Be(-790158765440L, style);
                reader.GetFieldValue<TimeSpan>(2).Should().Be(TimeSpan.Zero, style);
                FluentActions.Invoking(() => reader.GetFieldValue<TimeSpan>(3)).Should().Throw<InvalidCastException>();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void StandaloneProvider_ShouldRunParameterizedQueryAndMutationInTheConsumerProcess()
    {
        var dataDirectory = Directory.CreateTempSubdirectory("nextorm-pginline-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(dataDirectory.FullName)
                .CreateDataSession();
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
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataSession();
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
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataSession();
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

    [Fact]
    public void StandaloneProvider_ShouldBindCapturedRanges()
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-range-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataSession();
            context.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
            context.Engine.Execute("""
                create table standalone_ranges (id integer primary key, span int4range);
                insert into standalone_ranges values
                    (1, '[2,7)'), (2, '[3,8)'), (3, '(,8)'), (4, '[0,)'),
                    (5, 'empty'), (6, null), (7, '(,)');
                """);

            Check(new Range<int>(2, 7), 1);
            Check(new Range<int>(2, 7, false, true), 2);
            Check(new Range<int>(0, 7, false, true, true, false), 3);
            Check(new Range<int>(0, 0, true, false, false, true), 4);
            Check(Range<int>.Empty, 5);
            Check(new Range<int>(0, 0, false, false, true, true), 7);

            void Check(Range<int> captured, int expected)
                => context.From<RangeItem>().Where(x => x.Span == captured)
                    .Select(x => x.Id).ToList().Should().Equal(expected);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void StandaloneProvider_ShouldBindCapturedVectorArray()
        => CheckVectorArray("vector", "[1,2]", "[-3,4]",
            new[] { PgVector.Parse("[1,2]"), PgVector.Parse("[-3,4]") });

    [Fact]
    public void StandaloneProvider_ShouldBindCapturedHalfVectorArray()
        => CheckVectorArray("halfvec", "[1.5,-2]", "[3,4]",
            new[] { PgHalfVector.Parse("[1.5,-2]"), PgHalfVector.Parse("[3,4]") });

    [Fact]
    public void StandaloneProvider_ShouldBindCapturedSparseVectorArray()
        => CheckVectorArray("sparsevec", "{1:2,3:-4}/3", "{2:5}/3",
            new[] { PgSparseVector.Parse("{1:2,3:-4}/3"), PgSparseVector.Parse("{2:5}/3") });

    private static void CheckVectorArray<T>(string family, string first, string second, T[] captured)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-vector-array-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataSession();
            context.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
            context.Engine.Execute("create extension if not exists vector");
            // The tokens are fixed, test-owned SQL fixtures, independent of the binder.
            context.Engine.Execute($"""
                create table standalone_vector_arrays (id integer primary key, items {family}[]);
                insert into standalone_vector_arrays values
                    (1, array['{first}'::{family}, '{second}'::{family}]),
                    (2, array['{second}'::{family}, '{first}'::{family}]),
                    (3, array['{first}'::{family}]),
                    (4, array[]::{family}[]);
                """);

            context.From<VectorArrayItem<T>>().Where(x => x.Items == captured)
                .Select(x => x.Id).ToList().Should().Equal(1);

            var arrayOid = context.Engine.GetTypeInfo(family).ArrayOid;
            arrayOid.Should().NotBe(0u);
            var bind = context.Executor.GetType().GetMethod("ConvertParameterValue",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var parameter = (global::PgInline.PgParameter)bind.Invoke(context.Executor, [captured])!;
            parameter.TypeOid.Should().Be(arrayOid, $"the production binder must send typed {family}[]");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [SqlTable("standalone_vector_arrays")]
    private sealed class VectorArrayItem<T>
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("items")]
        public T[] Items { get; set; } = [];
    }

    [Fact]
    public void StandaloneProvider_ShouldMaterializeRangesAndMultiranges()
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-read-range-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataSession();
            context.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
            context.Engine.Execute("""
                create table standalone_r4 (id integer primary key, span int4range, periods int4multirange);
                insert into standalone_r4 values (1, '(,7)', '{[2,7),[9,)}'), (2, 'empty', '{}');
                """);
            var rows = context.From<RangeReadItem>().OrderBy(x => x.Id).ToList();
            rows.Should().HaveCount(2);
            rows[0].Span.Should().Be(new Range<int>(null, 7, false, false, true, false, false));
            rows[0].Periods.Should().Equal(new Range<int>(2, 7), new Range<int>(9, null, true, false, false, true, false));
            rows[1].Span.Should().Be(Range<int>.Empty);
            rows[1].Periods.Should().BeEmpty();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [SqlTable("standalone_r4")]
    private sealed class RangeReadItem
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("span")]
        public Range<int> Span { get; set; }

        [Column("periods")]
        public Range<int>[] Periods { get; set; } = [];
    }

    [SqlTable("standalone_ranges")]
    private sealed class RangeItem
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("span")]
        public Range<int> Span { get; set; }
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
