using System.Text;
using FluentAssertions;
using Valkey.Glide;
using Xunit;

namespace NextORM.Valkey.Tests;

public sealed class JsonSearchFieldsTests
{
    [Fact]
    public void HydrationAddsOnlyRequestedValuesToTheAlreadySelectedHit()
    {
        var hit = new SearchRow(new byte[] { 0, 255 }, 0.5,
            new Dictionary<string, object?> { ["nextorm_distance"] = "3"u8.ToArray() });
        var budget = 4096;
        var output = JsonSearchFields.Decode(hit, new GlideString("""{"$.missing":[],"$.explicit":[null],"$.literal":["null"]}"""),
            ["$.missing", "$.explicit", "$.literal"],
            [("$.missing", "missing"), ("$.explicit", "explicit"), ("$.literal", "literal")], ref budget);

        output.Key.Should().Be(hit.Key);
        output.Score.Should().Be(hit.Score);
        output.Fields.Keys.Should().BeEquivalentTo("nextorm_distance", "explicit", "literal");
        output.Fields["nextorm_distance"].Should().BeSameAs(hit.Fields["nextorm_distance"]);
        Encoding.UTF8.GetString((byte[])output.Fields["explicit"]!).Should().Be("null");
        Encoding.UTF8.GetString((byte[])output.Fields["literal"]!).Should().Be("\"null\"");
    }

    [Fact]
    public void VanishedHitIsNotAMissingField()
    {
        var hit = new SearchRow("key"u8.ToArray(), null, new Dictionary<string, object?>());
        var budget = 4096;
        var hydrate = () => JsonSearchFields.Decode(hit, null, ["$.a"], [("$.a", "a")], ref budget);
        hydrate.Should().Throw<IOException>().WithMessage("*disappeared*");
    }

    [Fact]
    public void SearchFieldsCannotImpersonateAMissingHydratedValue()
    {
        var hit = new SearchRow("key"u8.ToArray(), null,
            new Dictionary<string, object?> { ["a"] = "unexpected"u8.ToArray() });
        var budget = 4096;
        var hydrate = () => JsonSearchFields.Decode(hit, new GlideString("[]"), ["$.a"], [("$.a", "a")], ref budget);
        hydrate.Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("[1,2]")]
    [InlineData("{\"$.a\":[1]}")]
    public void ChangedOrMalformedFieldShapeFailsInsteadOfSelectingAnArbitraryValue(string shape)
    {
        var hit = new SearchRow("key"u8.ToArray(), null, new Dictionary<string, object?>());
        var budget = 4096;
        var hydrate = () => JsonSearchFields.Decode(hit, new GlideString(shape), ["$.a"], [("$.a", "a")], ref budget);
        hydrate.Should().Throw<InvalidDataException>();
    }
}
