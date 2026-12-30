using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineRangeReaderTests
{
    [Fact]
    public void Int4() => Check(3904, 4451, "[2,7)", new Range<int>(2, 7));

    [Fact]
    public void Int8() => Check(3926, 4536, "(,9000000000)", new Range<long>(null, 9000000000L, false, false, true, false, false));

    [Fact]
    public void Numeric() => Check(3906, 4532, "(-0.5,2.75]", new Range<decimal>(-.5m, 2.75m, false, true));

    [Fact]
    public void Timestamp() => Check(3908, 4533, "[\"2026-01-02 03:04:05.123456\",)",
        new Range<DateTime>(new DateTime(2026, 1, 2, 3, 4, 5).AddTicks(1234560), null, true, false, false, true, false));

    [Fact]
    public void TimestampWithZone() => Check(3910, 4534, "(,\"2026-01-02 03:04:05+02\"]",
        new Range<DateTimeOffset>(null, new DateTimeOffset(2026, 1, 2, 1, 4, 5, TimeSpan.Zero), false, true, true, false, false));

    [Fact]
    public void Date() => Check(3912, 4535, "[-infinity,2026-01-02)", new Range<DateOnly>(DateOnly.MinValue, new DateOnly(2026, 1, 2)));

    [Fact]
    public void Composition()
    {
        using var reader = Read(4451, "{(,0),[2,7),[9,)}");
        reader.GetFieldValue<Range<int>[]>(0).Should().Equal(
            new Range<int>(null, 0, false, false, true, false, false),
            new Range<int>(2, 7),
            new Range<int>(9, null, true, false, false, true, false));
    }

    private static void Check<T>(uint oid, uint multiOid, string text, Range<T> expected)
        where T : struct, IComparable<T>
    {
        using var scalar = Read(oid, text);
        scalar.GetFieldValue<Range<T>>(0).Should().Be(expected);
        scalar.GetFieldType(0).Should().Be(typeof(Range<T>));
        using var empty = Read(oid, "empty");
        empty.GetFieldValue<Range<T>>(0).Should().Be(Range<T>.Empty);
        using var multi = Read(multiOid, "{" + text + "}");
        multi.GetFieldValue<Range<T>[]>(0).Should().Equal(expected);
        multi.GetFieldType(0).Should().Be(typeof(Range<T>[]));
        using var emptyMulti = Read(multiOid, "{}");
        emptyMulti.GetFieldValue<Range<T>[]>(0).Should().BeEmpty();
    }

    private static PgInlineDbDataReader Read(uint oid, string text)
    {
        var result = new global::PgInline.PgResult(["value"], [[text]])
        {
            Fields = [new("value", oid, 0, 0, -1, -1, global::PgInline.PgFormat.Text)],
        };
        var reader = new PgInlineDbDataReader(result, connection: null, closeConnectionOnDispose: false);
        reader.Read().Should().BeTrue();
        return reader;
    }
}
