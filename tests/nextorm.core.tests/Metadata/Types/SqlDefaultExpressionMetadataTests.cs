using System.Reflection;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Core.Tests;

public sealed class AttributedSqlDefaultEntity
{
    public int Id { get; set; }

    [SqlDefaultExpression("7")]
    public long Quantity { get; set; }

    [SqlDefaultExpression("NULL")]
    public string? Label { get; set; }

    public long Plain { get; set; }
}

public sealed class EmptySqlDefaultEntity
{
    public int Id { get; set; }

    [SqlDefaultExpression(" ")]
    public long Quantity { get; set; }
}

public sealed class FluentSqlDefaultEntity
{
    public int Id { get; set; }
    public long Quantity { get; set; }
    public string Label { get; set; } = string.Empty;
}

/// <summary>
/// A pre-1.1.6 external implementation of <see cref="IPropertyMetadata"/>: it declares only the
/// members that were abstract before the SQL default expression member existed.
/// </summary>
public sealed class LegacyPropertyMetadata : IPropertyMetadata
{
    public required PropertyInfo PropertyInfo { get; init; }
    public required string ColumnName { get; init; }
}

/// <summary>
/// Unit tests for the declared SQL <c>DEFAULT</c> expression mapping metadata
/// (<see cref="IPropertyMetadata.SqlDefaultExpression"/>), its attribute and fluent sources, the
/// tri-state distinction between undeclared, <c>NULL</c> and other expressions, and the default
/// interface implementation that keeps 1.1.5 implementations compiling. No database is involved.
/// </summary>
public class SqlDefaultExpressionMetadataTests
{
    [Fact]
    public void SqlDefaultExpressionAttribute_ShouldSetDeclaredExpression()
    {
        var metadata = new EntityMetadataBuilder<AttributedSqlDefaultEntity>().Build();

        var quantity = metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(AttributedSqlDefaultEntity.Quantity));
        var label = metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(AttributedSqlDefaultEntity.Label));
        var plain = metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(AttributedSqlDefaultEntity.Plain));

        quantity.SqlDefaultExpression.Should().Be("7");
        // An explicit DEFAULT NULL is the expression text "NULL", distinct from undeclared.
        label.SqlDefaultExpression.Should().Be("NULL");
        plain.SqlDefaultExpression.Should().BeNull();
    }

    [Fact]
    public void FluentSqlDefaultExpression_ShouldSetDeclaredExpression()
    {
        var builder = new EntityMetadataBuilder<FluentSqlDefaultEntity>();
        _ = builder.Property(x => x.Quantity).SqlDefaultExpression("7");
        _ = builder.Property(x => x.Label).SqlDefaultExpression("NULL");
        var metadata = builder.Build();

        metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(FluentSqlDefaultEntity.Quantity))
            .SqlDefaultExpression.Should().Be("7");
        metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(FluentSqlDefaultEntity.Label))
            .SqlDefaultExpression.Should().Be("NULL");
    }

    [Fact]
    public void FluentSqlDefaultExpression_WithWhitespace_ShouldThrow()
    {
        var builder = new EntityMetadataBuilder<FluentSqlDefaultEntity>();

        Action act = () => builder.Property(x => x.Quantity).SqlDefaultExpression(" ");

        act.Should().Throw<ArgumentException>().WithParameterName("expression");
    }

    [Fact]
    public void SqlDefaultExpressionAttribute_WithWhitespaceExpression_ShouldThrowOnBuild()
    {
        Action act = () => new EntityMetadataBuilder<EmptySqlDefaultEntity>().Build();

        act.Should().Throw<InvalidOperationException>().WithMessage("*Quantity*");
    }

    [Fact]
    public void DescriptorSqlDefaultExpression_ShouldReachPropertyMetadata()
    {
        var descriptor = new EntityMetadataDescriptor
        {
            TableName = "AttributedSqlDefaultEntity",
            TypeName = nameof(AttributedSqlDefaultEntity),
            Properties = new[]
            {
                new EntityPropertyDescriptor
                {
                    Property = typeof(AttributedSqlDefaultEntity).GetProperty(nameof(AttributedSqlDefaultEntity.Quantity))!,
                    ColumnName = nameof(AttributedSqlDefaultEntity.Quantity),
                    SqlDefaultExpression = "7",
                },
                new EntityPropertyDescriptor
                {
                    Property = typeof(AttributedSqlDefaultEntity).GetProperty(nameof(AttributedSqlDefaultEntity.Plain))!,
                    ColumnName = nameof(AttributedSqlDefaultEntity.Plain),
                },
            },
        };

        var metadata = descriptor.Build();

        metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(AttributedSqlDefaultEntity.Quantity))
            .SqlDefaultExpression.Should().Be("7");
        metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(AttributedSqlDefaultEntity.Plain))
            .SqlDefaultExpression.Should().BeNull();
    }

    [Fact]
    public void LegacyImplementation_ShouldDefaultToUndeclared()
    {
        IPropertyMetadata metadata = new LegacyPropertyMetadata
        {
            PropertyInfo = typeof(AttributedSqlDefaultEntity).GetProperty(nameof(AttributedSqlDefaultEntity.Quantity))!,
            ColumnName = nameof(AttributedSqlDefaultEntity.Quantity),
        };

        metadata.SqlDefaultExpression.Should().BeNull();
    }
}
