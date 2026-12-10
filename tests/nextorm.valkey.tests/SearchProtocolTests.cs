using FluentAssertions;
using Valkey.Glide;
using Xunit;

namespace NextORM.Valkey.Tests;

public sealed class SearchProtocolTests
{
    [Fact]
    public void ScoresUseTheServerDefaultAndDoNotChangeTheWindow()
    {
        var request = new SearchRequest("documents", "@text:alpha", 13, 17, Scores: true, NoContent: false);

        request.ToArguments().Should().Equal("FT.SEARCH", "documents", "@text:alpha", "WITHSCORES", "LIMIT", "13", "17");
    }

    [Fact]
    public void NativeScoreIsReadAsDoubleWithoutChangingItsScale()
    {
        var page = SearchPage.DecodeArray(
            [3L, new GlideString("doc:7"), new GlideString("1.250e-2"), new object?[] { new GlideString("label"), new GlideString("") }],
            requested: 1, scores: true, noContent: false);

        page.Total.Should().Be(3L);
        var row = page.Rows.Should().ContainSingle().Which;
        row.Score.Should().Be(0.0125);
        row.Fields["label"].Should().BeOfType<byte[]>().Which.Should().BeEmpty();
        row.Fields.ContainsKey("missing").Should().BeFalse();
    }

    [Fact]
    public void InvalidScoreDoesNotProduceAPartialPage()
    {
        var decode = () => SearchPage.DecodeArray(
            [1L, new GlideString("doc:8"), new GlideString("NaN"), Array.Empty<object?>()],
            requested: 1, scores: true, noContent: false);

        decode.Should().Throw<InvalidDataException>().WithMessage("*FT.SEARCH*score*");
    }
    [Fact]
    public void GlideMapPreservesDocumentOrderAndFields()
    {
        var docs = new Dictionary<GlideString, object?>
        {
            [new("doc:b")] = new Dictionary<GlideString, object?> { [new("title")] = new GlideString("beta") },
            [new("doc:a")] = new Dictionary<GlideString, object?> { [new("title")] = new GlideString("alpha") }
        };
        var page = SearchPage.DecodeArray([2L, docs], 2, scores: false, noContent: false);
        page.Rows.Select(row => System.Text.Encoding.UTF8.GetString(row.Key.Span)).Should().Equal("doc:b", "doc:a");
        page.Rows.Select(row => System.Text.Encoding.UTF8.GetString((byte[])row.Fields["title"]!)).Should().Equal("beta", "alpha");
        var invalid = () => SearchPage.DecodeArray([2L, docs], 2, scores: true, noContent: false);
        invalid.Should().Throw<InvalidDataException>();
    }
}
