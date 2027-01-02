using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

/// <summary>
/// The PgInline slice binds the planner's named placeholders positionally. These tests pin the
/// translator contract without an engine: placeholders rewrite by binding order, look-alikes
/// inside literals, quoted identifiers and comments are left alone, and an undeclared placeholder
/// fails loudly instead of binding the wrong value.
/// </summary>
public class PgInlineSqlTranslatorTests
{
    [Fact]
    public void Translate_ShouldRewriteNamedPlaceholdersToPositionalByBindingOrder()
    {
        var translated = PgInlineSqlTranslator.Translate(
            "select id from t where id = @p0 and name = @p1 and again = @p0",
            ["p0", "p1"]);

        translated.Should().Be("select id from t where id = $1 and name = $2 and again = $1");
    }

    [Fact]
    public void Translate_ShouldIgnoreAtPrefixOnPlannedNames()
    {
        var translated = PgInlineSqlTranslator.Translate("select @P0", ["@p0"]);

        translated.Should().Be("select $1");
    }

    [Fact]
    public void Translate_ShouldLeavePlaceholdersInsideLiteralsIdentifiersAndCommentsUntouched()
    {
        var translated = PgInlineSqlTranslator.Translate(
            "select '@p0', \"@p0\" -- @p0\n/* @p0 */ from t where id = @p0",
            ["p0"]);

        translated.Should().Be("select '@p0', \"@p0\" -- @p0\n/* @p0 */ from t where id = $1");
    }

    [Fact]
    public void Translate_ShouldLeaveDollarQuotedBodiesAndOperatorsUntouched()
    {
        var translated = PgInlineSqlTranslator.Translate(
            "select $$@p0$$, tags @> @p0 from t",
            ["p0"]);

        translated.Should().Be("select $$@p0$$, tags @> $1 from t");
    }

    [Fact]
    public void Translate_ShouldThrowByNameOnUndeclaredPlaceholder()
    {
        var act = () => PgInlineSqlTranslator.Translate("select @missing", ["p0"]);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*'@missing'*no parameter*");
    }

    [Fact]
    public void Translate_ShouldThrowOnDirectPositionalPlaceholder()
    {
        var act = () => PgInlineSqlTranslator.Translate("select id from t where id = $1", ["p0"]);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*direct positional placeholder '$1'*outside the PgInline contract*named '@name'*");
    }

    [Fact]
    public void Translate_ShouldThrowOnRepeatedDirectPositionalPlaceholder()
    {
        var act = () => PgInlineSqlTranslator.Translate("select id from t where id = $1 or other = $1", ["p0"]);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*direct positional placeholder '$1'*");
    }

    [Fact]
    public void Translate_ShouldThrowOnDirectPositionalPlaceholderBeyondBoundParameters()
    {
        var act = () => PgInlineSqlTranslator.Translate("select id from t where id = $2", ["p0"]);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*direct positional placeholder '$2'*");
    }

    [Fact]
    public void Translate_ShouldThrowOnDirectZeroPlaceholder()
    {
        var act = () => PgInlineSqlTranslator.Translate("select id from t where id = $0", ["p0"]);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*direct positional placeholder '$0'*");
    }

    [Fact]
    public void Translate_ShouldThrowOnDirectPositionalPlaceholderWithNoParameters()
    {
        var act = () => PgInlineSqlTranslator.Translate("select $1", []);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*direct positional placeholder '$1'*");
    }

    [Fact]
    public void Translate_ShouldThrowOnMixedNamedAndDirectPositionalPlaceholders()
    {
        var act = () => PgInlineSqlTranslator.Translate("select id from t where name = @p0 and id = $1", ["p0"]);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*direct positional placeholder '$1'*");
    }

    [Fact]
    public void Translate_ShouldThrowOnUnterminatedDollarTag()
    {
        var act = () => PgInlineSqlTranslator.Translate("select id from t where tag = $target", ["p0"]);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*dollar placeholder '$target'*");
    }

    [Fact]
    public void Translate_ShouldLeaveDollarLookalikesInsideLiteralsIdentifiersCommentsAndDollarQuotedBodiesUntouched()
    {
        var translated = PgInlineSqlTranslator.Translate(
            "select '$1', \"$1\", '$target' -- $1\n/* $1 */ $$ $1 $$, $body$ $1 $target $body$ from t where id = @p0",
            ["p0"]);

        translated.Should().Be(
            "select '$1', \"$1\", '$target' -- $1\n/* $1 */ $$ $1 $$, $body$ $1 $target $body$ from t where id = $1");
    }

    [Fact]
    public void EnsureNoDirectDollarPlaceholders_ShouldThrowOnDirectPositionalPlaceholder()
    {
        var act = () => PgInlineSqlTranslator.EnsureNoDirectDollarPlaceholders("copy t from stdin where id = $1");

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*direct positional placeholder '$1'*outside the PgInline contract*named '@name'*");
    }

    [Fact]
    public void EnsureNoDirectDollarPlaceholders_ShouldThrowOnUnterminatedDollarTag()
    {
        var act = () => PgInlineSqlTranslator.EnsureNoDirectDollarPlaceholders("copy t to stdout where tag = $target");

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*dollar placeholder '$target'*");
    }

    [Fact]
    public void EnsureNoDirectDollarPlaceholders_ShouldAcceptStatementWithoutDirectDollarPlaceholders()
    {
        var act = () => PgInlineSqlTranslator.EnsureNoDirectDollarPlaceholders(
            "copy t from stdin with (format csv) -- $1\n/* $2 */ select '$3', \"$4\", $$ $5 $$");

        act.Should().NotThrow();
    }

    [Fact]
    public void ToPgParameter_ShouldRejectUnsupportedValueTypeByName()
    {
        var act = () => PgInlineSqlTranslator.ToPgParameter(TimeSpan.FromMinutes(1));

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*System.TimeSpan*");
    }

    [Fact]
    public void ToPgParameter_ShouldBindNullAsUnknownTypedNull()
    {
        var parameter = PgInlineSqlTranslator.ToPgParameter(null);

        parameter.IsNull.Should().BeTrue();
    }

    [Fact]
    public void ToPgParameter_ShouldBindNullableAndRectangularArrayShape()
    {
        Check(new long?[] { 4294967296, null, -7 }, 1016, "{\"4294967296\",NULL,\"-7\"}");
        Check(new[,] { { 3, 1 }, { -4, 9 } }, 1007, "{{\"3\",\"1\"},{\"-4\",\"9\"}}");
        var bounded = (long[,])Array.CreateInstance(typeof(long), [1, 2], [-2, 0]);
        bounded[-2, 0] = 7;
        bounded[-2, 1] = -9;
        Check(bounded, 1016, "[-2:-2][0:1]={{\"7\",\"-9\"}}");
    }

    [Fact]
    public void ToPgParameter_ShouldBindPgInlineArraysWithElementTypesAndValues()
    {
        Check(new long[] { long.MinValue }, 1016, "{\"-9223372036854775808\"}");
        Check(new short[] { short.MinValue }, 1005, "{\"-32768\"}");
        Check(new string?[] { "a,b", "\"", "\\", "", "NULL", null }, 1009,
            "{\"a,b\",\"\\\"\",\"\\\\\",\"\",\"NULL\",NULL}");
        Check(new[] { Guid.Parse("12345678-1234-5678-9abc-123456789abc") }, 2951,
            "{\"12345678-1234-5678-9abc-123456789abc\"}");
        Check(new[] { true, false }, 1000, "{\"t\",\"f\"}");
        Check(new[] { 1.25f }, 1021, "{\"1.25\"}");
        Check(new[] { -2.5d }, 1022, "{\"-2.5\"}");
        Check(new[] { 123.45m }, 1231, "{\"123.45\"}");
        Check(new[] { uint.MaxValue }, 1028, "{\"4294967295\"}");
        Check(new[] { new DateTime(2024, 3, 2, 1, 2, 3) }, 1115, "{\"2024-03-02 01:02:03.000000\"}");
        Check(new[] { new DateOnly(2024, 3, 2) }, 1182, "{\"2024-03-02\"}");
        Check(new[] { new TimeOnly(1, 2, 3) }, 1183, "{\"01:02:03.000000\"}");
        Check(new[] { new DateTimeOffset(2024, 3, 2, 1, 2, 3, TimeSpan.FromHours(2)) }, 1185,
            "{\"2024-03-01 23:02:03.000000+00:00\"}");
        Check(new byte[][] { [0, 255], [] }, 1001, "{\"\\\\x00FF\",\"\\\\x\"}");
        Check(Array.Empty<string>(), 1009, "{}");
        Check(new[] { 1, -2 }, 0, "{1,-2}");
        PgInlineSqlTranslator.ToPgParameter(new byte[] { 0, 255 }).TypeOid.Should().Be(17u);
    }

    [Fact]
    public void ToPgParameter_ShouldBindVectorArray()
    {
        CheckVectorArray(new[] { PgVector.Parse("[1,2]"), PgVector.Parse("[-3,4]") }, "vector", 41001, "{\"[1,2]\",\"[-3,4]\"}");
        CheckVectorArray(Array.Empty<PgVector>(), "vector", 41001, "{}");
    }

    [Fact]
    public void ToPgParameter_ShouldBindHalfVectorArray()
    {
        CheckVectorArray(new[] { PgHalfVector.Parse("[1.5,-2]"), PgHalfVector.Parse("[3,4]") }, "halfvec", 41011, "{\"[1.5,-2]\",\"[3,4]\"}");
        CheckVectorArray(Array.Empty<PgHalfVector>(), "halfvec", 41011, "{}");
    }

    [Fact]
    public void ToPgParameter_ShouldBindSparseVectorArray()
    {
        CheckVectorArray(new[] { PgSparseVector.Parse("{1:2,3:-4}/3"), PgSparseVector.Parse("{2:5}/3") }, "sparsevec", 41021,
            "{\"{1:2,3:-4}/3\",\"{2:5}/3\"}");
        CheckVectorArray(Array.Empty<PgSparseVector>(), "sparsevec", 41021, "{}");
    }

    private static void CheckVectorArray<T>(T[] values, string family, uint arrayOid, string expected)
    {
        var elementOid = arrayOid + 1;
        var parameter = PgInlineSqlTranslator.ToPgParameter(values, name => name switch
        {
            _ when name == family => new(elementOid, "extensions", family, global::PgInline.PgTypeKind.Base, 0, arrayOid, 0, ',', 0, 0, 0, 0),
            _ when name == family + "[]" => new(arrayOid, "extensions", "_" + family, global::PgInline.PgTypeKind.Array, elementOid, 0, 0, ',', 0, 0, 0, 0),
            _ => throw new InvalidOperationException($"Unexpected type lookup: {name}")
        });

        parameter.TypeOid.Should().Be(arrayOid);
        parameter.Format.ToString().Should().Be("Text");
        var payload = (byte[])parameter.GetType()
            .GetProperty("Payload", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(parameter)!;
        System.Text.Encoding.UTF8.GetString(payload).Should().Be(expected);
    }

    [Fact]
    public void ToPgParameter_ShouldRejectMultidimensionalVectorArray()
    {
        var act = () => PgInlineSqlTranslator.ToPgParameter(new PgVector[1, 1]);
        act.Should().Throw<NotSupportedException>().WithMessage("*PgVector[,]*");
    }

    [Fact]
    public void ToPgParameter_ShouldRejectArrayWithUnsupportedElementType()
    {
        var act = () => PgInlineSqlTranslator.ToPgParameter(new[] { TimeSpan.FromSeconds(1) });
        act.Should().Throw<NotSupportedException>().WithMessage("*System.TimeSpan[]*");

        var unsigned = () => PgInlineSqlTranslator.ToPgParameter(new ulong[] { ulong.MaxValue });
        unsigned.Should().Throw<NotSupportedException>().WithMessage("*System.UInt64[]*");
    }

    [Theory]
    [InlineData((byte)255, 21u, "00FF")]
    [InlineData((sbyte)-128, 21u, "FF80")]
    [InlineData((ushort)65535, 23u, "0000FFFF")]
    public void ToPgParameter_ShouldBindSmallIntegersWithLosslessSignedTypes(object value, uint oid, string hex)
    {
        var parameter = PgInlineSqlTranslator.ToPgParameter(value);
        parameter.TypeOid.Should().Be(oid);
        parameter.Format.ToString().Should().Be("Binary");
        // The pinned package exposes the wire format and OID but not the payload publicly.
        var payload = (byte[])parameter.GetType()
            .GetProperty("Payload", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(parameter)!;
        Convert.ToHexString(payload).Should().Be(hex);
    }

    [Fact]
    public void ToPgParameter_ShouldBindCoreRangesAsTypedRangeText()
    {
        Check(new NextORM.Core.Range<int>(-2, 7), 3904, "[-2,7)");
        Check(new NextORM.Core.Range<int>(-2, 7, false, true), 3904, "(-2,7]");
        Check(new NextORM.Core.Range<int>(99, 7, true, true, true, false), 3904, "(,7]");
        Check(new NextORM.Core.Range<int>(0, 99, true, true, false, true), 3904, "[0,)");
        Check(new NextORM.Core.Range<int>(99, 99, true, true, true, true), 3904, "(,)");
        Check(NextORM.Core.Range<int>.Empty, 3904, "empty");
        Check(default(NextORM.Core.Range<int>), 3904, "empty");
        Check(new NextORM.Core.Range<long>(long.MinValue, long.MaxValue), 3926, "[-9223372036854775808,9223372036854775807)");
        Check(new NextORM.Core.Range<decimal>(-1.25m, 2.5m), 3906, "[-1.25,2.5)");
        Check(new NextORM.Core.Range<DateOnly>(new(2024, 3, 2), new(2024, 3, 3)), 3912, "[2024-03-02,2024-03-03)");
        Check(new NextORM.Core.Range<DateTime>(new(2024, 3, 2, 1, 2, 3), new(2024, 3, 3)),
            3908, "[\"2024-03-02 01:02:03.0000000\",\"2024-03-03 00:00:00.0000000\")");
        Check(new NextORM.Core.Range<DateTimeOffset>(new(2024, 3, 2, 1, 2, 3, TimeSpan.FromHours(2)),
            new(2024, 3, 3, 0, 0, 0, TimeSpan.Zero)),
            3910, "[\"2024-03-02 01:02:03.0000000+02:00\",\"2024-03-03 00:00:00.0000000+00:00\")");
    }

    private static void Check(object value, uint oid, string text)
    {
        var parameter = PgInlineSqlTranslator.ToPgParameter(value);
        parameter.TypeOid.Should().Be(oid);
        parameter.Format.ToString().Should().Be("Text");
        // The pinned package exposes the wire format and OID but not the payload publicly.
        var payload = (byte[])parameter.GetType()
            .GetProperty("Payload", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(parameter)!;
        System.Text.Encoding.UTF8.GetString(payload).Should().Be(text);
    }
}
