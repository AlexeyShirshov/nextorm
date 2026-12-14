using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Xml.Linq;
using FluentAssertions;
using NextORM.Core;
using NextORM.OData;
using Xunit;

namespace NextORM.OData.Tests;

public class ODataModelInputTests
{
    private static readonly XNamespace Edm = "http://docs.oasis-open.org/odata/ns/edm";
    private static readonly XNamespace Edmx = "http://docs.oasis-open.org/odata/ns/edmx";

    private sealed class Category
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;

        [Relationship(ForeignKey = nameof(Product.CategoryId))]
        public List<Product> Products { get; set; } = new();
    }

    private sealed class Product
    {
        [Key]
        public int Id { get; set; }

        public int CategoryId { get; set; }
        public string Title { get; set; } = string.Empty;

        [Relationship(ForeignKey = nameof(CategoryId))]
        public Category? Category { get; set; }
    }

    private sealed class Money
    {
        public decimal Amount { get; set; }
    }

    private sealed class Invoice
    {
        public int Id { get; set; }
        public Money Total { get; set; } = new();
    }

    private sealed class StringMoneyConverter : ValueConverter<Money, string>
    {
        public override string? ConvertToProvider(Money? model)
            => model?.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public override Money? ConvertFromProvider(string? provider)
            => provider is null ? null : new Money { Amount = decimal.Parse(provider, System.Globalization.CultureInfo.InvariantCulture) };
    }

    private static XElement SchemaOf(string xml)
        => XDocument.Parse(xml).Root!.Element(Edmx + "DataServices")!.Element(Edm + "Schema")!;

    private static XElement EntityOf(string xml, string name)
        => SchemaOf(xml).Elements(Edm + "EntityType").Single(e => e.Attribute("Name")!.Value == name);

    [Fact]
    public void Fluent_configuration_DrivesTheGeneratedKeyAndTypes()
    {
        var xml = new ODataModelBuilder("Shop")
            .Entity<Invoice>(cfg =>
            {
                cfg.Table("invoices");
                cfg.Property(i => i.Id).Key();
                cfg.Property(i => i.Total).HasConversion(new StringMoneyConverter());
            })
            .Generate();

        var (model, errors) = ODataMetadataTests.Parse(xml);
        errors.Should().BeEmpty();
        model.EntityContainer!.FindEntitySet("invoices").Should().NotBeNull();

        var invoice = EntityOf(xml, "Invoice");
        invoice.Element(Edm + "Key")!.Element(Edm + "PropertyRef")!.Attribute("Name")!.Value.Should().Be("Id");
        var total = invoice.Elements(Edm + "Property").Single(p => p.Attribute("Name")!.Value == "Total");
        total.Attribute("Type")!.Value.Should().Be("Edm.String", "the converter provider type is the bound EDM type");
    }

    [Fact]
    public void Explicit_IEntityMetadata_IsConsumedAsSupplied()
    {
        var metadata = new EntityMetadataBuilder<Category>().AutoBuild();

        var xml = new ODataModelBuilder("Shop")
            .Entity(typeof(Category), metadata)
            .Entity<Product>()
            .Generate();

        var (model, errors) = ODataMetadataTests.Parse(xml);
        errors.Should().BeEmpty(string.Join("; ", errors.Select(e => e.ErrorMessage)));
        model.FindDeclaredType("Shop.Category").Should().NotBeNull();
    }

    private sealed class Priced
    {
        public int Id { get; set; }
        public decimal Amount { get; set; }
    }

    [Fact]
    public void DecimalPrecision_IsEmittedAsPrecisionAndScaleFacets()
    {
        var xml = new ODataModelBuilder("Shop")
            .Entity<Priced>(cfg =>
            {
                cfg.Property(p => p.Id).Key();
                cfg.Property(p => p.Amount).DecimalPrecision(18, 2);
            })
            .Generate();

        var amount = EntityOf(xml, "Priced").Elements(Edm + "Property")
            .Single(p => p.Attribute("Name")!.Value == "Amount");
        amount.Attribute("Type")!.Value.Should().Be("Edm.Decimal");
        amount.Attribute("Precision")!.Value.Should().Be("18");
        amount.Attribute("Scale")!.Value.Should().Be("2");
    }

    [Fact]
    public void DeclaredNavigations_BecomeNavigationProperties()
    {
        var xml = ODataMetadataGenerator.Generate("Shop", typeof(Category), typeof(Product));

        var (model, errors) = ODataMetadataTests.Parse(xml);
        errors.Should().BeEmpty(string.Join("; ", errors.Select(e => e.ErrorMessage)));

        var category = EntityOf(xml, "Category");
        var products = category.Elements(Edm + "NavigationProperty").Single(n => n.Attribute("Name")!.Value == "Products");
        products.Attribute("Type")!.Value.Should().Be("Collection(Shop.Product)");

        var product = EntityOf(xml, "Product");
        var nav = product.Elements(Edm + "NavigationProperty").Single(n => n.Attribute("Name")!.Value == "Category");
        nav.Attribute("Type")!.Value.Should().Be("Shop.Category");
        nav.Attribute("Nullable")!.Value.Should().Be("true", "the navigation is declared Category?");
    }

    [Fact]
    public void EntitySetOverride_RenamesTheSet()
    {
        var xml = new ODataModelBuilder("Shop")
            .Entity<Category>()
            .Entity<Product>()
            .EntitySet("CatalogProducts", typeof(Product))
            .Generate();

        var schema = SchemaOf(xml);
        schema.Descendants(Edm + "EntitySet").Select(s => s.Attribute("Name")!.Value)
            .Should().Contain("CatalogProducts");
    }

    [Fact]
    public void ContainerName_IsConfigurable()
    {
        var xml = new ODataModelBuilder("Shop")
            .EntityContainer("ShopContainer")
            .Entity<Category>()
            .Entity<Product>()
            .Generate();

        SchemaOf(xml).Element(Edm + "EntityContainer")!.Attribute("Name")!.Value.Should().Be("ShopContainer");
    }
}
