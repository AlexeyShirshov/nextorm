using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Xml;
using System.Xml.Linq;
using FluentAssertions;
using Microsoft.OData.Edm;
using Microsoft.OData.Edm.Csdl;
using Microsoft.OData.Edm.Validation;
using NextORM.Edm;
using Xunit;

namespace NextORM.Edm.Tests;

public class EdmMetadataTests
{
    private static readonly XNamespace Edm = "http://docs.oasis-open.org/odata/ns/edm";
    private static readonly XNamespace Edmx = "http://docs.oasis-open.org/odata/ns/edmx";

    public enum OrderStatus
    {
        Open = 0,
        Shipped = 1,
        Cancelled = 2,
    }

    [Flags]
    public enum Permissions
    {
        None = 0,
        Read = 1,
        Write = 2,
    }

    private enum SmallRank : byte
    {
        None = 0,
        Lead = 200,
    }

    private enum BigRevenue : long
    {
        Loss = -5_000_000_000L,
        Huge = 5_000_000_000L,
    }

    private sealed class LedgerEntry
    {
        public int Id { get; set; }
        public SmallRank Rank { get; set; }
        public BigRevenue Revenue { get; set; }
    }

    [Table("Orders")]
    private sealed class Order
    {
        public int Id { get; set; }
        public string? CustomerName { get; set; }
        public string Note { get; set; } = string.Empty;
        public decimal Total { get; set; }
        public int? Quantity { get; set; }
        public Guid ExternalId { get; set; }
        public DateTime PlacedAt { get; set; }
        public DateOnly DueDate { get; set; }
        public TimeSpan Duration { get; set; }
        public bool Paid { get; set; }
        public double Score { get; set; }
        public long RowVersionNumber { get; set; }
        public OrderStatus Status { get; set; }
        public OrderStatus? ReviewStatus { get; set; }
        public Permissions Access { get; set; }
        public byte[]? Attachment { get; set; }
        public List<string> Tags { get; set; } = new();
    }

    [Table("OrderLines")]
    private sealed class Line
    {
        [Key]
        public int OrderId { get; set; }

        [Key]
        public int LineNumber { get; set; }

        public string Sku { get; set; } = string.Empty;
        public decimal UnitPrice { get; set; }
    }

    private sealed class KeylessThing
    {
        public string Label { get; set; } = string.Empty;
    }

    [Fact]
    public void Generate_ProducesParseableODataMetadata_ForTheSuppliedModel()
    {
        var xml = EdmMetadataGenerator.Generate("MyShop", typeof(Order), typeof(Line));

        var (model, errors) = Parse(xml);
        errors.Should().BeEmpty("the generated document must be a valid CSDL model: {0}", string.Join("; ", errors.Select(e => e.ErrorMessage)));

        var order = model.FindDeclaredType("MyShop.Order");
        order.Should().NotBeNull();
        order!.Name.Should().Be("Order");
        model.SchemaElements.OfType<IEdmEntityType>()
            .Where(e => e.Name == "Order")
            .SelectMany(e => e.DeclaredStructuralProperties())
            .Select(p => p.Name)
            .Should().Contain(new[] { "Id", "CustomerName", "Total", "Status" });

        model.FindDeclaredType("MyShop.Line").Should().NotBeNull();

        model.EntityContainer!.FindEntitySet("Orders").Should().NotBeNull("the [Table] name becomes the entity set name");
        model.EntityContainer.FindEntitySet("OrderLines").Should().NotBeNull();
    }

    [Fact]
    public void Generate_MapsTypesNullabilityAndKeys_FromTheModelProperties()
    {
        var xml = EdmMetadataGenerator.Generate("MyShop", typeof(Order), typeof(Line));
        var schema = XDocument.Parse(xml).Root!.Element(Edmx + "DataServices")!.Element(Edm + "Schema")!;

        schema.Attribute("Namespace")!.Value.Should().Be("MyShop");

        var order = schema.Elements(Edm + "EntityType").Single(e => e.Attribute("Name")!.Value == "Order");
        order.Element(Edm + "Key")!.Elements(Edm + "PropertyRef").Select(p => p.Attribute("Name")!.Value)
            .Should().Equal(new[] { "Id" }, "the Id key convention applies");

        var properties = order.Elements(Edm + "Property").ToDictionary(p => p.Attribute("Name")!.Value);
        properties["Id"].Attribute("Type")!.Value.Should().Be("Edm.Int32");
        properties["Id"].Attribute("Nullable")!.Value.Should().Be("false", "a key property is never nullable");
        properties["CustomerName"].Attribute("Type")!.Value.Should().Be("Edm.String");
        properties["CustomerName"].Attribute("Nullable")!.Value.Should().Be("true");
        properties["Note"].Attribute("Nullable")!.Value.Should().Be("false", "a non-nullable string annotation is not nullable");
        properties["Total"].Attribute("Type")!.Value.Should().Be("Edm.Decimal");
        properties["Quantity"].Attribute("Type")!.Value.Should().Be("Edm.Int32");
        properties["Quantity"].Attribute("Nullable")!.Value.Should().Be("true");
        properties["ExternalId"].Attribute("Type")!.Value.Should().Be("Edm.Guid");
        properties["PlacedAt"].Attribute("Type")!.Value.Should().Be("Edm.DateTimeOffset");
        properties["DueDate"].Attribute("Type")!.Value.Should().Be("Edm.Date");
        properties["Duration"].Attribute("Type")!.Value.Should().Be("Edm.Duration");
        properties["Paid"].Attribute("Type")!.Value.Should().Be("Edm.Boolean");
        properties["Score"].Attribute("Type")!.Value.Should().Be("Edm.Double");
        properties["RowVersionNumber"].Attribute("Type")!.Value.Should().Be("Edm.Int64");
        properties["Status"].Attribute("Type")!.Value.Should().Be("MyShop.OrderStatus");
        properties["Status"].Attribute("Nullable")!.Value.Should().Be("false");
        properties["ReviewStatus"].Attribute("Type")!.Value.Should().Be("MyShop.OrderStatus");
        properties["ReviewStatus"].Attribute("Nullable")!.Value.Should().Be("true");
        properties["Attachment"].Attribute("Type")!.Value.Should().Be("Edm.Binary");
        properties["Tags"].Attribute("Type")!.Value.Should().Be("Collection(Edm.String)");

        var enumType = schema.Elements(Edm + "EnumType").Single(e => e.Attribute("Name")!.Value == "OrderStatus");
        enumType.Elements(Edm + "Member").Select(m => m.Attribute("Name")!.Value)
            .Should().Equal("Open", "Shipped", "Cancelled");
        enumType.Elements(Edm + "Member").Select(m => m.Attribute("Value")!.Value)
            .Should().Equal("0", "1", "2");

        var flags = schema.Elements(Edm + "EnumType").Single(e => e.Attribute("Name")!.Value == "Permissions");
        flags.Attribute("IsFlags")!.Value.Should().Be("true");
    }

    [Fact]
    public void Generate_EmitsEnumUnderlyingTypes_FromClrUnderlyingTypes()
    {
        var xml = EdmMetadataGenerator.Generate("MyShop", typeof(LedgerEntry));

        var (model, errors) = Parse(xml);
        errors.Should().BeEmpty("enum underlying types and their members must stay valid CSDL: {0}", string.Join("; ", errors.Select(e => e.ErrorMessage)));
        model.FindDeclaredType("MyShop.BigRevenue").Should().NotBeNull();

        var schema = XDocument.Parse(xml).Root!.Element(Edmx + "DataServices")!.Element(Edm + "Schema")!;
        var enums = schema.Elements(Edm + "EnumType").ToDictionary(e => e.Attribute("Name")!.Value);
        enums["SmallRank"].Attribute("UnderlyingType")!.Value.Should().Be("Edm.Byte");
        enums["BigRevenue"].Attribute("UnderlyingType")!.Value.Should().Be("Edm.Int64");
        enums["BigRevenue"].Elements(Edm + "Member")
            .ToDictionary(m => m.Attribute("Name")!.Value)[nameof(BigRevenue.Huge)]
            .Attribute("Value")!.Value.Should().Be("5000000000");
    }

    [Fact]
    public void Generate_EmitsCompositeKey_InDeclaredPropertyOrder()
    {
        var xml = EdmMetadataGenerator.Generate("MyShop", typeof(Line));
        var schema = XDocument.Parse(xml).Root!.Element(Edmx + "DataServices")!.Element(Edm + "Schema")!;
        var line = schema.Elements(Edm + "EntityType").Single(e => e.Attribute("Name")!.Value == "Line");

        line.Element(Edm + "Key")!.Elements(Edm + "PropertyRef").Select(p => p.Attribute("Name")!.Value)
            .Should().Equal("OrderId", "LineNumber");
    }

    [Fact]
    public void Generate_OmitsKey_ForKeylessEntity_AndStillParses()
    {
        var xml = EdmMetadataGenerator.Generate("MyShop", typeof(KeylessThing));

        var (model, errors) = Parse(xml);
        errors.Should().BeEmpty();
        model.FindDeclaredType("MyShop.KeylessThing").Should().NotBeNull();

        var schema = XDocument.Parse(xml).Root!.Element(Edmx + "DataServices")!.Element(Edm + "Schema")!;
        var entity = schema.Elements(Edm + "EntityType").Single();
        entity.Element(Edm + "Key").Should().BeNull("no key is declared for a keyless entity");
    }

    [Fact]
    public void Generate_ReflectsTheSuppliedModel_NotAStaticDocument()
    {
        var first = EdmMetadataGenerator.Generate("Alpha", typeof(KeylessThing));
        var second = EdmMetadataGenerator.Generate("Beta", typeof(Order));

        first.Should().Contain("<EntityType Name=\"KeylessThing\"");
        first.Should().NotContain("Order");
        second.Should().Contain("Beta");
        second.Should().NotContain("Alpha");
        second.Should().NotContain("KeylessThing");
    }

    [Fact]
    public void Generate_WithNoEntities_ProducesAnEmptySchemaAndContainer()
    {
        var xml = EdmMetadataGenerator.Generate("Empty");

        var (model, _) = Parse(xml);
        model.SchemaElements.OfType<IEdmEntityType>().Should().BeEmpty();

        var container = XDocument.Parse(xml).Descendants(Edm + "EntityContainer").Single();
        container.Attribute("Name")!.Value.Should().Be("Default");
        container.Elements(Edm + "EntitySet").Should().BeEmpty();
    }

    internal static (IEdmModel Model, IReadOnlyList<EdmError> Errors) Parse(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml));
        CsdlReader.TryParse(reader, out var model, out var errors).Should().BeTrue("the generated XML must parse as CSDL");
        return (model, errors.ToList());
    }
}
