using FluentAssertions;
using NextORM.Core;
using Xunit;

namespace NextORM.Valkey.Tests;

public sealed class ValkeyMappingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DecodesStoredTextThroughTheConfiguredConverter(bool json)
    {
        var mapping = CreateMapping(json);
        var field = mapping.Fields[0];

        mapping.DecodeField(field, json ? "\"nebula\""u8.ToArray() : "nebula"u8.ToArray())
            .Should().Be(new Caption("nebula"));
    }

    [Fact]
    public void RejectsSchemaWithTheWrongFieldKind()
    {
        var mapping = CreateMapping(json: false);
        var schema = new ValkeyIndexSchema("documents", ValkeyStorageKind.Hash,
            new Dictionary<string, ValkeySchemaField>
            {
                ["caption_idx"] = new("caption", ValkeyFieldKind.Numeric, true, false)
            });

        var validate = () => mapping.ValidateSchema(schema);

        validate.Should().Throw<InvalidOperationException>()
            .WithMessage("*FT.INFO schema mismatch*caption_idx*Title*");
    }

    private static BoundValkeyMapping CreateMapping(bool json)
    {
        var builder = new EntityMetadataBuilder<Document>();
        builder.HasValkeyIndex("documents", json ? ValkeyStorageKind.Json : ValkeyStorageKind.Hash);
        builder.Property(doc => doc.Title)
            .HasValkeyField("caption_idx", json ? "$.caption" : "caption", ValkeyFieldKind.Text)
            .HasConversion(new CaptionConverter());
        return new BoundValkeyMapping(builder.Build());
    }

    public sealed record Caption(string Value);

    public sealed class Document
    {
        public Caption Title { get; set; } = new("");
    }

    private sealed class CaptionConverter : ValueConverter<Caption, string>
    {
        public override string? ConvertToProvider(Caption? model) => model?.Value;

        public override Caption? ConvertFromProvider(string? provider) => provider is null ? null : new(provider);
    }
}
