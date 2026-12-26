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
}
