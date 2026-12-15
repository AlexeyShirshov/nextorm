using System.Text;
using System.Xml;
using FluentAssertions;
using NextORM.Edm;
using Xunit;

namespace NextORM.Edm.Tests;

public class EdmStreamingTests
{
    public enum WidgetStatus
    {
        Draft = 0,
        Active = 1,
    }

    private sealed class Widget
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public WidgetStatus Status { get; set; }
        public decimal Price { get; set; }
    }

    private sealed class UnsupportedThing
    {
        public int Id { get; set; }
        public Widget? Nested { get; set; }
    }

    [Fact]
    public void Generate_ToStream_ProducesSameDocumentAsString_AndLeavesStreamOpen()
    {
        var expected = EdmMetadataGenerator.Generate("MyShop", typeof(Widget));
        using var stream = new MemoryStream();

        EdmMetadataGenerator.Generate("MyShop", stream, typeof(Widget));

        stream.CanWrite.Should().BeTrue("the destination stream stays open and remains the caller's");
        Encoding.UTF8.GetString(stream.ToArray()).Should().Be(expected);
    }

    [Fact]
    public void Generate_ToTextWriter_ProducesSameDocumentModuloDeclarationEncoding()
    {
        var expected = EdmMetadataGenerator.Generate("MyShop", typeof(Widget));
        using var writer = new StringWriter();

        EdmMetadataGenerator.Generate("MyShop", writer, typeof(Widget));

        var actual = writer.ToString();
        actual.Should().StartWith("<?xml version=\"1.0\" encoding=\"utf-16\"?>", "a plain StringWriter's encoding governs the declaration");
        actual[(actual.IndexOf('>') + 1)..].Should().Be(expected[(expected.IndexOf('>') + 1)..]);
    }

    [Fact]
    public void Generate_ToXmlWriter_FlushesWithoutDisposing_TheCallerWriter()
    {
        var expected = EdmMetadataGenerator.Generate("MyShop", typeof(Widget));
        using var stream = new MemoryStream();
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            CloseOutput = false,
            Indent = true,
            IndentChars = "  ",
            NewLineChars = "\r\n",
            NewLineHandling = NewLineHandling.Replace,
        };

        using (var xmlWriter = XmlWriter.Create(stream, settings))
        {
            EdmMetadataGenerator.Generate("MyShop", xmlWriter, typeof(Widget));
            stream.Length.Should().BeGreaterThan(0, "Generate flushed the caller's writer without disposing it");
        }

        Encoding.UTF8.GetString(stream.ToArray()).Should().Be(expected);
    }

    [Fact]
    public void BuilderGenerate_ToStream_ReflectsFluentMapping_WithoutMaterializingString()
    {
        using var stream = new MemoryStream();

        new EdmModelBuilder("MyShop")
            .Entity<Widget>(cfg => cfg.Property(w => w.Price).DecimalPrecision(18, 2))
            .Generate(stream);

        Encoding.UTF8.GetString(stream.ToArray())
            .Should().Contain("<Property Name=\"Price\" Type=\"Edm.Decimal\" Nullable=\"false\" Precision=\"18\" Scale=\"2\" />");
    }

    [Fact]
    public void Generate_NullDestination_ThrowsArgumentNullException()
    {
        FluentActions.Invoking(() => EdmMetadataGenerator.Generate("MyShop", (Stream)null!, typeof(Widget)))
            .Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => EdmMetadataGenerator.Generate("MyShop", (TextWriter)null!, typeof(Widget)))
            .Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => EdmMetadataGenerator.Generate("MyShop", (XmlWriter)null!, typeof(Widget)))
            .Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Generate_ToReadOnlyStream_ThrowsArgumentException()
    {
        using var stream = new MemoryStream(new byte[8], writable: false);

        var act = () => EdmMetadataGenerator.Generate("MyShop", stream, typeof(Widget));

        act.Should().Throw<ArgumentException>().WithMessage("*not writable*");
    }

    [Fact]
    public void Generate_ModelError_LeavesDestinationEmpty()
    {
        using var stream = new MemoryStream();

        var act = () => EdmMetadataGenerator.Generate("MyShop", stream, typeof(UnsupportedThing));

        act.Should().Throw<NotSupportedException>();
        stream.Length.Should().Be(0, "the model is resolved and validated before the first byte is written");
    }
}
