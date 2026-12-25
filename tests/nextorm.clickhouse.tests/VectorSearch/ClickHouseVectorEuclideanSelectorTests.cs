using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.ClickHouse.Tests;

/// <summary>
/// Regression coverage for defect `631-ANN-EUCLIDEAN-SELECTOR-DISTANCE` (#631 cycle 2 corrective):
/// an approximate ClickHouse Euclidean search with a custom result selector that references only
/// key columns is served by the `vector_similarity` L2 index, whose returned distance is the
/// index-internal squared value. The projection occurrence recomputes true L2 in Float64
/// (`L2Distance` over `arrayMap(x -> toFloat64(x), ...)` operands, correct with or without
/// index substitution) while the ORDER BY occurrence stays the bare parameterized call that
/// engages the index. The default
/// result projection and selectors touching non-key columns are recomputed by ClickHouse from
/// the fetched row and must not be transformed.
/// </summary>
public sealed class ClickHouseVectorEuclideanSelectorTests
{
    [SqlTable("unified_vector_search_probe")]
    internal interface IEuclideanSelectorProbe
    {
        [Key]
        [Column("id")]
        int Id { get; set; }

        [Column("embedding")]
        Vector Embedding { get; set; }
    }

    private static string SqlOf<T>(IDataContext context, QueryCommand<T> command)
        => ((DbPreparedQueryCommand<T>)context.GetPreparedQueryCommand(command, false, false, CancellationToken.None))
            .DbCommand.CommandText.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd();

    [Fact]
    public void ApproximateEuclideanCustomKeySelector_ShouldExactL2ProjectionKeepBareOrderBy()
    {
        using var context = ClickHouseTestContext.Create();
        var target = new Vector(new[] { 1f, 0f, 0f });

        var sql = SqlOf(context, context.From<IEuclideanSelectorProbe>()
            .VectorSearch(row => row.Embedding, target, VectorDistanceMetric.Euclidean, 3,
                (row, distance) => new { row.Id, Distance = distance }, VectorSearchMode.Approximate));

        sql.Should().Contain("order by L2Distance(embedding, @queryVector)",
            "the ORDER BY occurrence stays the bare index-matching call");
        sql.Should().Contain("L2Distance(arrayMap(x -> toFloat64(x), embedding), arrayMap(x -> toFloat64(x), @queryVector))",
            "the custom projection recomputes true L2 in Float64, correct with or without index substitution");
        sql.Should().NotContain("sqrt(", "sqrt of the bare call would corrupt non-substituted (non-indexed) results");
    }

    [Fact]
    public void ApproximateEuclideanDefaultResult_ShouldNotTransformProjection()
    {
        using var context = ClickHouseTestContext.Create();
        var target = new Vector(new[] { 1f, 0f, 0f });

        var sql = SqlOf(context, context.From<IEuclideanSelectorProbe>()
            .VectorSearch(row => row.Embedding, target, VectorDistanceMetric.Euclidean, 3, VectorSearchMode.Approximate));

        sql.Should().Contain("order by L2Distance(embedding, @queryVector)");
        sql.Should().NotContain("sqrt(", "the default full-entity projection is recomputed from the fetched row");
    }

    [Fact]
    public void ApproximateEuclideanCustomNonKeySelector_ShouldNotTransformProjection()
    {
        using var context = ClickHouseTestContext.Create();
        var target = new Vector(new[] { 1f, 0f, 0f });

        var sql = SqlOf(context, context.From<IEuclideanSelectorProbe>()
            .VectorSearch(row => row.Embedding, target, VectorDistanceMetric.Euclidean, 3,
                (row, distance) => new { Embedding = row.Embedding, Distance = distance }, VectorSearchMode.Approximate));

        sql.Should().Contain("order by L2Distance(embedding, @queryVector)");
        sql.Should().NotContain("sqrt(", "a selector touching the embedding column forces row recomputation");
    }

    [Fact]
    public void ApproximateCosineCustomKeySelector_ShouldNotTransformProjection()
    {
        using var context = ClickHouseTestContext.Create();
        var target = new Vector(new[] { 1f, 0f, 0f });

        var sql = SqlOf(context, context.From<IEuclideanSelectorProbe>()
            .VectorSearch(row => row.Embedding, target, VectorDistanceMetric.Cosine, 3,
                (row, distance) => new { row.Id, Distance = distance }, VectorSearchMode.Approximate));

        sql.Should().Contain("order by cosineDistance(embedding, @queryVector)");
        sql.Should().NotContain("sqrt(", "the cosine index distance is already on the cosine-distance scale");
    }
}
