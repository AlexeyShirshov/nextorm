using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Sqlite;

namespace NextORM.Core.Tests;

public sealed class AttributedColumnDefaultEntity
{
    public int Id { get; set; }

    [ColumnDefault("7")]
    public int Score { get; set; }

    [ColumnDefault("NULL")]
    public string? Note { get; set; }

    [ColumnDefault("CURRENT_TIMESTAMP")]
    public string? Created { get; set; }

    [ColumnDefault("(1 + 2)")]
    public int Expression { get; set; }

    public int Plain { get; set; }
}

public sealed class FluentColumnDefaultEntity
{
    public int Id { get; set; }
    public int Score { get; set; }
    public string? Note { get; set; }
}

public sealed class DynamicStoreColumnDefaultEntity
{
    public int Id { get; set; }
    public Dictionary<string, object?> Extra { get; set; } = new();
}

[SqlTable("gen_column_defaults")]
public sealed class GenColumnDefaultEntity
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("score")]
    [ColumnDefault("7")]
    public int Score { get; set; }

    [Column("note")]
    [ColumnDefault("NULL")]
    public string? Note { get; set; }

    [Column("plain")]
    public int Plain { get; set; }
}

[Table("scaffold_defaults")]
public sealed class ScaffoldDefaultsRow
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("score")]
    [ColumnDefault("7")]
    public int Score { get; set; }

    [Column("note")]
    [ColumnDefault("NULL")]
    public string? Note { get; set; }

    [Column("created")]
    [ColumnDefault("CURRENT_TIMESTAMP")]
    public string? Created { get; set; }
}

/// <summary>
/// Unit tests for the declared column SQL <c>DEFAULT</c> expression mapping
/// (<see cref="IPropertyMetadata.DefaultExpression"/>), its attribute and fluent sources, the
/// tri-state outcome (not declared vs declared-with-expression, including <c>NULL</c>), and the
/// unchanged insert-time behavior of a column omitted from an insert. SQLite runs in-process.
/// </summary>
public class ColumnDefaultMetadataTests
{
    [Fact]
    public void ColumnDefaultAttribute_ShouldCarryExpressionVerbatim()
    {
        var metadata = new EntityMetadataBuilder<AttributedColumnDefaultEntity>().Build();

        metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(AttributedColumnDefaultEntity.Score))
            .DefaultExpression.Should().Be("7");
        metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(AttributedColumnDefaultEntity.Note))
            .DefaultExpression.Should().Be("NULL");
        metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(AttributedColumnDefaultEntity.Created))
            .DefaultExpression.Should().Be("CURRENT_TIMESTAMP");
        metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(AttributedColumnDefaultEntity.Expression))
            .DefaultExpression.Should().Be("(1 + 2)", "the supplied text is carried, not evaluated or rewritten");
    }

    [Fact]
    public void NoDeclaration_ShouldReportNoDefault()
    {
        var metadata = new EntityMetadataBuilder<AttributedColumnDefaultEntity>().Build();

        metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(AttributedColumnDefaultEntity.Plain))
            .DefaultExpression.Should().BeNull("no declaration invents no default");
    }

    [Fact]
    public void ExplicitDefaultNull_ShouldBeDistinguishableFromAbsence()
    {
        var metadata = new EntityMetadataBuilder<AttributedColumnDefaultEntity>().Build();

        var note = metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(AttributedColumnDefaultEntity.Note));
        var plain = metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(AttributedColumnDefaultEntity.Plain));

        note.DefaultExpression.Should().Be("NULL");
        note.DefaultExpression.Should().NotBe(plain.DefaultExpression);
    }

    [Fact]
    public void FluentColumnDefault_ShouldSetExpressionAndLeaveOthersUndeclared()
    {
        var builder = new EntityMetadataBuilder<FluentColumnDefaultEntity>();
        _ = builder.Property(x => x.Id);
        _ = builder.Property(x => x.Score).ColumnDefault("7");
        _ = builder.Property(x => x.Note!).ColumnDefault("NULL");
        var metadata = builder.Build();

        metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(FluentColumnDefaultEntity.Score))
            .DefaultExpression.Should().Be("7");
        metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(FluentColumnDefaultEntity.Note))
            .DefaultExpression.Should().Be("NULL");
        metadata.Properties.Single(p => p.PropertyInfo.Name == nameof(FluentColumnDefaultEntity.Id))
            .DefaultExpression.Should().BeNull("a fluent property without the call stays undeclared");
    }

    [Fact]
    public void FluentColumnDefault_WithNullOrWhitespace_ShouldThrow()
    {
        var builder = new EntityMetadataBuilder<FluentColumnDefaultEntity>();

        FluentActions.Invoking(() => builder.Property(x => x.Score).ColumnDefault(null!))
            .Should().Throw<ArgumentException>().WithParameterName("expression");
        FluentActions.Invoking(() => builder.Property(x => x.Score).ColumnDefault("  "))
            .Should().Throw<ArgumentException>().WithParameterName("expression");
    }

    [Fact]
    public void ColumnDefaultAttribute_WithEmptyExpression_ShouldThrow()
    {
        FluentActions.Invoking(() => new ColumnDefaultAttribute(""))
            .Should().Throw<ArgumentException>().WithParameterName("expression");
    }

    [Fact]
    public void FluentColumnDefault_OnDynamicColumnsStore_ShouldThrowOnBuild()
    {
        var builder = new EntityMetadataBuilder<DynamicStoreColumnDefaultEntity>();
        _ = builder.Property(x => x.Extra).DynamicColumnsStore().ColumnDefault("7");

        FluentActions.Invoking(() => builder.Build())
            .Should().Throw<InvalidOperationException>().WithMessage("*Extra*cannot also declare a column mapping*");
    }

    [Fact]
    public void ExistingImplementer_WithoutDefaultMember_ShouldReportNoDefault()
    {
        // A pre-existing external implementer declares only the required members; the default
        // interface implementation reports no declared default, so it keeps compiling and working.
        var property = new StubPropertyMetadata
        {
            PropertyInfo = typeof(AttributedColumnDefaultEntity).GetProperty(nameof(AttributedColumnDefaultEntity.Score))!,
            ColumnName = "score",
        };

        ((IPropertyMetadata)property).DefaultExpression.Should().BeNull();
    }

    [Fact]
    public void GeneratedDescription_ShouldCarryColumnDefault_LikeTheReflectiveBuild()
    {
        GeneratedEntityMetadata.TryGet(typeof(GenColumnDefaultEntity), out var factory).Should().BeTrue(
            "the generator must describe the entity");

        var generated = factory();
        var reflected = new EntityMetadataBuilder<GenColumnDefaultEntity>().AutoBuild();

        foreach (var expected in reflected.Properties)
        {
            var actual = generated.Properties.Single(p => p.PropertyInfo.Name == expected.PropertyInfo.Name);
            actual.DefaultExpression.Should().Be(expected.DefaultExpression);
        }

        generated.Properties.Single(p => p.PropertyInfo.Name == nameof(GenColumnDefaultEntity.Score))
            .DefaultExpression.Should().Be("7");
        generated.Properties.Single(p => p.PropertyInfo.Name == nameof(GenColumnDefaultEntity.Note))
            .DefaultExpression.Should().Be("NULL");
        generated.Properties.Single(p => p.PropertyInfo.Name == nameof(GenColumnDefaultEntity.Plain))
            .DefaultExpression.Should().BeNull();
    }

    [Fact]
    public void DeclaredDefault_DoesNotChangeInsertBehavior_OmittedColumnUsesDatabaseDefault()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                CREATE TABLE scaffold_defaults (
                    id INTEGER PRIMARY KEY,
                    score INTEGER DEFAULT 7,
                    note TEXT DEFAULT NULL,
                    created TEXT DEFAULT CURRENT_TIMESTAMP
                );
                """;
            command.ExecuteNonQuery();
        }

        using var context = new SqliteDataContext(connection, new DataContextBuilder());

        // Only the key is written; the declared defaults are mapping data and do not change the
        // insert: the omitted columns take the database defaults.
        context.CreateInsertBuilder<ScaffoldDefaultsRow>().Value(x => x.Id, 1).Insert();

        var row = context.From<ScaffoldDefaultsRow>().ToList().Should().ContainSingle().Subject;
        row.Score.Should().Be(7);
        row.Note.Should().BeNull();
        row.Created.Should().NotBeNullOrWhiteSpace();
    }

    private sealed class StubPropertyMetadata : IPropertyMetadata
    {
        public required PropertyInfo PropertyInfo { get; init; }
        public required string ColumnName { get; init; }
    }
}
