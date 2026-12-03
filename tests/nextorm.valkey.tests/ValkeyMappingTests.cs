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
        var field = new ValkeyFieldMapping(nameof(Document.Title), "caption_idx", json ? "$.caption" : "caption",
            ValkeyFieldKind.Text, Converter: new CaptionConverter());
        var mapping = new ValkeyEntityMapping<Document>("documents",
            json ? ValkeyStorageKind.Json : ValkeyStorageKind.Hash, [field]);

        mapping.DecodeField(field, json ? "\"nebula\""u8.ToArray() : "nebula"u8.ToArray())
            .Should().Be(new Caption("nebula"));
    }

    [Fact]
    public void RejectsSchemaWithTheWrongFieldKind()
    {
        var mapping = new ValkeyEntityMapping<Document>("documents", ValkeyStorageKind.Hash,
            [new(nameof(Document.Title), "caption_idx", "caption", ValkeyFieldKind.Text,
                Converter: new CaptionConverter())]);
        var schema = new ValkeyIndexSchema("documents", ValkeyStorageKind.Hash,
            new Dictionary<string, ValkeySchemaField>
            {
                ["caption_idx"] = new("caption", ValkeyFieldKind.Numeric, true, false)
            });

        var validate = () => mapping.ValidateSchema(schema);

        validate.Should().Throw<InvalidOperationException>()
            .WithMessage("*FT.INFO schema mismatch*caption_idx*Title*");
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
