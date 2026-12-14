using System.Xml.Linq;
using FluentAssertions;
using Microsoft.OData.Edm;
using Microsoft.OData.Edm.Validation;
using NextORM.Core;
using NextORM.OData;
using Xunit;

namespace NextORM.OData.Tests;

public class ODataKeylessRegressionTests
{
    private static readonly XNamespace Edm = "http://docs.oasis-open.org/odata/ns/edm";
    private static readonly XNamespace Edmx = "http://docs.oasis-open.org/odata/ns/edmx";

    private sealed class KeylessWidget
    {
        public string Label { get; set; } = string.Empty;
        public int Weight { get; set; }
    }

    private sealed class KeyedWidget
    {
        public int Id { get; set; }
        public string Label { get; set; } = string.Empty;
    }

    private static XElement SchemaOf(string xml)
        => XDocument.Parse(xml).Root!.Element(Edmx + "DataServices")!.Element(Edm + "Schema")!;

    private static void AssertSemanticallyValid(string xml)
    {
        var (model, parseErrors) = ODataMetadataTests.Parse(xml);
        parseErrors.Should().BeEmpty();
        var valid = model.Validate(out var validationErrors);
        validationErrors.Should().BeEmpty(
            "the generated document must have zero IEdmModel.Validate errors: {0}",
            string.Join("; ", validationErrors.Select(e => e.ErrorMessage)));
        valid.Should().BeTrue();
    }

    private static void AssertKeylessWidgetModel(string xml)
    {
        var (model, _) = ODataMetadataTests.Parse(xml);
        model.FindDeclaredType("MyShop.KeylessWidget")
            .Should().NotBeNull("the keyless entity type is preserved from the input model");
        var edmEntity = model.SchemaElements.OfType<IEdmEntityType>()
            .Single(e => e.Name == "KeylessWidget");
        edmEntity.DeclaredStructuralProperties().Select(p => p.Name)
            .Should().Equal("Label", "Weight");
        edmEntity.DeclaredStructuralProperties().Single(p => p.Name == "Label")
            .Type.FullName().Should().Be("Edm.String");
        edmEntity.DeclaredStructuralProperties().Single(p => p.Name == "Weight")
            .Type.FullName().Should().Be("Edm.Int32");
        model.EntityContainer!.FindEntitySet("KeylessWidget").Should().BeNull(
            "a keyless entity type must not be exposed through an entity set");
        var schema = SchemaOf(xml);
        schema.Elements(Edm + "EntityType").Single(e => e.Attribute("Name")!.Value == "KeylessWidget")
            .Element(Edm + "Key").Should().BeNull("no key is invented for a keyless entity");
        schema.Descendants(Edm + "EntitySet")
            .Where(s => s.Attribute("EntityType")!.Value == "MyShop.KeylessWidget")
            .Should().BeEmpty();
    }

    [Fact]
    public void Keyless_Generate_HasZeroSemanticValidationErrors_AndPreservesTheModel()
    {
        var xml = ODataMetadataGenerator.Generate("MyShop", typeof(KeylessWidget));

        AssertSemanticallyValid(xml);
        AssertKeylessWidgetModel(xml);
    }

    [Fact]
    public void Keyless_MixedWithKeyed_HasZeroSemanticValidationErrors_AndOnlyKeyedGetsAnEntitySet()
    {
        var xml = ODataMetadataGenerator.Generate("MyShop", typeof(KeylessWidget), typeof(KeyedWidget));

        AssertSemanticallyValid(xml);
        var (model, _) = ODataMetadataTests.Parse(xml);
        model.EntityContainer!.FindEntitySet("KeyedWidget").Should().NotBeNull();
        AssertKeylessWidgetModel(xml);
    }

    [Fact]
    public void Keyless_FluentAndExplicitMetadata_HaveZeroSemanticValidationErrors()
    {
        var fluent = new ODataModelBuilder("MyShop")
            .Entity<KeylessWidget>(cfg =>
            {
                cfg.Property(w => w.Label);
                cfg.Property(w => w.Weight);
            })
            .Generate();
        AssertSemanticallyValid(fluent);
        AssertKeylessWidgetModel(fluent);

        var metadata = new EntityMetadataBuilder<KeylessWidget>().AutoBuild();
        var explicitXml = new ODataModelBuilder("MyShop")
            .Entity(typeof(KeylessWidget), metadata)
            .Generate();
        AssertSemanticallyValid(explicitXml);
        AssertKeylessWidgetModel(explicitXml);
    }

    [Fact]
    public void Keyless_ExplicitEntitySet_IsRejected_ByItsReason()
    {
        var act = () => new ODataModelBuilder("MyShop")
            .Entity<KeylessWidget>()
            .EntitySet("KeylessWidgets", typeof(KeylessWidget))
            .Generate();

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*KeylessWidget*has no keys defined*entity set*");
    }
}
