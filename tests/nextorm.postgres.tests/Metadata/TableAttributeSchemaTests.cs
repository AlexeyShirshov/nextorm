using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Postgres.Tests;

public sealed class TableAttributeSchemaTests
{
    [Fact]
    public void ReflectionMetadata_QualifiesTable()
    {
        GeneratedEntityMetadata.TryGet(typeof(ReflectionDocumentRow), out _).Should().BeFalse();

        using var db = PostgresTestContext.Create();
        var query = db.From<ReflectionDocumentRow>().Select(row => row.Id);

        SqlOf(db, query).Should().Contain("from reporting.documents");
    }

    [Fact]
    public void GeneratedMetadata_QualifiesTable()
    {
        GeneratedEntityMetadata.TryGet(typeof(GeneratedDocumentRow), out var factory).Should().BeTrue();

        using var db = PostgresTestContext.Create();
        var query = db.From<GeneratedDocumentRow>().Select(row => row.Id);

        SqlOf(db, query).Should().Contain("from reporting.documents");
        var metadata = (EntityMetadata)factory!();
        metadata.AttributeSchema.Should().Be("reporting");
        metadata.Schema.Should().BeNull();
    }

    private static string SqlOf<T>(IDataContext db, QueryCommand<T> query)
        => ((DbPreparedQueryCommand<T>)db.GetPreparedQueryCommand(query, false, false, CancellationToken.None)).DbCommand.CommandText;

    [Fact]
    public void MigrationSchema_PreservesExplicitMappingEqualToAttribute()
    {
        var metadata = new EntityMetadataBuilder<ReflectionDocumentRow>().Schema("reporting").Build();

        metadata.Schema.Should().Be("reporting");
    }

    [Table("documents", Schema = "reporting")]
    private sealed class ReflectionDocumentRow
    {
        public int Id { get; set; }
    }

    [Table("documents", Schema = "reporting")]
    internal sealed class GeneratedDocumentRow
    {
        public int Id { get; set; }
    }
}
