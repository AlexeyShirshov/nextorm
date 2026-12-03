using System.Globalization;
using FluentAssertions;
using Xunit;

namespace NextORM.Valkey.Tests;

public sealed class ValkeyGrammarTests
{
    [Fact]
    public void TagEscapesDelimitersSpacesAndBackslash()
    {
        ValkeyGrammar.Tag(@"Café {red|blue},\*").Should().Be(@"Café\ \{red\|blue\}\,\\\*");
    }

    [Fact]
    public void TextGrammarOnlyAddsSyntaxForTheSelectedOperation()
    {
        ValkeyGrammar.Term(@"foo|@bar:*").Should().Be(@"foo\|\@bar\:\*");
        ValkeyGrammar.Phrase("say \"hello\" | world").Should().Be("\"say \\\"hello\\\" \\| world\"");
        ValkeyGrammar.Prefix("foo*").Should().Be(@"foo\**");
    }

    [Fact]
    public void InvalidLiteralAndIdentifierInputsAreRejected()
    {
        ValkeyGrammar.FieldName("field_42").Should().Be("field_42");
        FluentActions.Invoking(() => ValkeyGrammar.FieldName("field|other")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => ValkeyGrammar.Tag("field\0other")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => ValkeyGrammar.Term("two words")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => ValkeyGrammar.Prefix("two words")).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void NumericRangesAreInvariantAndOnlyUnboundedEndsAllowInfinity()
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            ValkeyGrammar.NumericRange(1.25, false, 2.5, true).Should().Be("[(1.25 2.5]");
            ValkeyGrammar.NumericRange(null, false, 2.5, false).Should().Be("[-inf (2.5]");
            ValkeyGrammar.NumericRange(-1.5, true, null, false).Should().Be("[-1.5 +inf]");
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }

        FluentActions.Invoking(() => ValkeyGrammar.Number(double.NaN)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => ValkeyGrammar.Number(double.PositiveInfinity)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void VectorBytesAreLittleEndianFloat32AndRequireFiniteElementsAndMatchingDimensions()
    {
        ValkeyGrammar.VectorBytes([1f, -2.5f], 2).Should().Equal(0, 0, 128, 63, 0, 0, 32, 192);
        FluentActions.Invoking(() => ValkeyGrammar.VectorBytes([1f], 2)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => ValkeyGrammar.VectorBytes([float.NaN], 1)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => ValkeyGrammar.VectorBytes([float.PositiveInfinity], 1)).Should().Throw<ArgumentException>();
    }
}
