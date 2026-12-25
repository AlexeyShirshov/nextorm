using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using ClickHouse.Driver.ADO.Parameters;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.ClickHouse.Tests;

/// <summary>
/// SQL-generation coverage for the unified <c>VectorSearch</c> surface on ClickHouse (#631,
/// QCC-018-CH): the native distance functions per metric, the exact/approximate SQL shapes and
/// their refusals. Live execution lives in the integration suite.
/// </summary>
public sealed class ClickHouseVectorSearchSqlGenerationTests
{
    private const string PlaceholderConnectionString =
        "Host=localhost;Port=8123;Username=default;Password=nextorm;Database=nextorm";

    [SqlTable("unified_vector_search_probe")]
    internal interface IVectorSearchProbe
    {
        [Key]
        [Column("id")]
        int Id { get; set; }

        [Column("embedding")]
        Vector Embedding { get; set; }
    }

    private static DbPreparedQueryCommand<T> Prepared<T>(IDataContext context, QueryCommand<T> command)
        => (DbPreparedQueryCommand<T>)context.GetPreparedQueryCommand(command, false, false, CancellationToken.None);

    private static string Normalize(string sql) => sql.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd();

    private static string SqlOf<T>(IDataContext context, QueryCommand<T> command)
        => Normalize(Prepared(context, command).DbCommand.CommandText);

    [Theory]
    [InlineData(VectorDistanceMetric.Cosine, "toFloat64(cosineDistance(embedding, @queryVector))")]
    [InlineData(VectorDistanceMetric.Euclidean, "toFloat64(L2Distance(embedding, @queryVector))")]
    [InlineData(VectorDistanceMetric.DotProduct, "toFloat64(-dotProduct(embedding, @queryVector))")]
    public void VectorSearchExact_ShouldRenderNativeMetricWrappedToFloat64(
        VectorDistanceMetric metric, string distanceExpression)
    {
        using var context = ClickHouseTestContext.Create();
        var target = new Vector(new[] { 1f, 2f, 3f });

        var prepared = Prepared(context, context.From<IVectorSearchProbe>()
            .OrderBy(row => row.Id)
            .Page(50, 7)
            .VectorSearch(row => row.Embedding, target, metric, 4, VectorSearchMode.Exact));
        var sql = Normalize(prepared.DbCommand.CommandText);

        sql.Should().Contain($"order by {distanceExpression}", "exact search orders by the wrapped native distance");
        sql.Should().EndWith("limit 4", "exact search replaces the caller paging with topK");
        sql.Should().NotContain("cosineDistance(embedding, @queryVector) asc", "the exact form must not be the bare ANN template");
        DbParameter? vectorParameter = null;
        foreach (var item in prepared.DbCommandParams)
        {
            if (item is DbParameter parameter && parameter.ParameterName.Contains("queryVector"))
            {
                vectorParameter.Should().BeNull("the query vector is bound once");
                vectorParameter = parameter;
            }
        }
        vectorParameter.Should().NotBeNull("the query vector parameter is present");
        vectorParameter!.Value.Should().BeOfType<float[]>().Which.Should().Equal(1f, 2f, 3f);
        ((ClickHouseDbParameter)vectorParameter!).ClickHouseType.Should().Be("Array(Float32)");
    }

    [Theory]
    [InlineData(VectorDistanceMetric.Cosine, "cosineDistance(embedding, @queryVector)")]
    [InlineData(VectorDistanceMetric.Euclidean, "L2Distance(embedding, @queryVector)")]
    public void VectorSearchApproximate_ShouldRenderBareIndexEligibleNativeMetric(
        VectorDistanceMetric metric, string distanceExpression)
    {
        using var context = ClickHouseTestContext.Create();
        var target = new Vector(new[] { 1f, 2f, 3f });

        var sql = SqlOf(context, context.From<IVectorSearchProbe>()
            .VectorSearch(row => row.Embedding, target, metric, 4, VectorSearchMode.Approximate));

        sql.Should().Contain($"order by {distanceExpression}", "approximate search keeps the bare ANN-eligible distance call");
        sql.Should().EndWith("limit 4");
        sql.Should().NotContain("toFloat64(", "approximate search must not wrap the distance call");
    }

    [Fact]
    public void VectorDistanceScalar_ShouldRenderNativeMetrics()
    {
        using var context = ClickHouseTestContext.Create();
        var target = new Vector(new[] { 1f, 2f, 3f });

        var cosine = SqlOf(context, context.From<IVectorSearchProbe>()
            .Select(row => SqlFunctions.VectorDistance(row.Embedding, target, VectorDistanceMetric.Cosine)));
        var euclidean = SqlOf(context, context.From<IVectorSearchProbe>()
            .Select(row => SqlFunctions.VectorDistance(row.Embedding, target, VectorDistanceMetric.Euclidean)));
        var dotProduct = SqlOf(context, context.From<IVectorSearchProbe>()
            .Select(row => SqlFunctions.VectorDistance(row.Embedding, target, VectorDistanceMetric.DotProduct)));

        cosine.Should().Contain("cosineDistance(embedding, @target)");
        euclidean.Should().Contain("L2Distance(embedding, @target)");
        dotProduct.Should().Contain("-dotProduct(embedding, @target)");
    }

    [Fact]
    public void VectorSearchExactFiltered_ShouldConstrainCandidatesBeforeTopK()
    {
        using var context = ClickHouseTestContext.Create();
        var target = new Vector(new[] { 1f, 2f, 3f });

        var sql = SqlOf(context, context.From<IVectorSearchProbe>()
            .Where(row => row.Id > 10)
            .VectorSearch(row => row.Embedding, target, VectorDistanceMetric.Cosine, 4, VectorSearchMode.Exact));

        var whereIndex = sql.IndexOf("where", StringComparison.Ordinal);
        var orderIndex = sql.IndexOf("order by", StringComparison.Ordinal);
        whereIndex.Should().BeGreaterThanOrEqualTo(0, "the source filter is retained");
        orderIndex.Should().BeGreaterThan(whereIndex, "the filter constrains candidates before distance ranking and topK");
        sql.Should().EndWith("limit 4");
    }

    [Theory]
    [InlineData(VectorDistanceMetric.Cosine)]
    [InlineData(VectorDistanceMetric.Euclidean)]
    public void VectorSearchApproximateFiltered_ShouldRefuseNamingMetricAndMode(VectorDistanceMetric metric)
    {
        using var context = ClickHouseTestContext.Create();
        var target = new Vector(new[] { 1f, 2f, 3f });
        var source = context.From<IVectorSearchProbe>().Where(row => row.Id > 10);

        FluentActions.Invoking(() => source.VectorSearch(row => row.Embedding, target, metric, 4, VectorSearchMode.Approximate))
            .Should().ThrowExactly<NotSupportedException>()
            .WithMessage($"*ClickHouse vector search metric '{metric}' with mode 'Approximate'*source filters*mode 'Exact'*");
    }

    [Fact]
    public void VectorSearchApproximateDotProduct_ShouldRefuseNamingMetricAndMode()
    {
        using var context = ClickHouseTestContext.Create();
        var target = new Vector(new[] { 1f, 2f, 3f });

        FluentActions.Invoking(() => context.From<IVectorSearchProbe>()
                .VectorSearch(row => row.Embedding, target, VectorDistanceMetric.DotProduct, 4, VectorSearchMode.Approximate))
            .Should().ThrowExactly<NotSupportedException>()
            .WithMessage("*ClickHouse vector search metric 'DotProduct' with mode 'Approximate'*cosineDistance and L2Distance*");
    }

    [Fact]
    public void VectorSearchWithResultSelector_ShouldProjectEntityAndDistance()
    {
        using var context = ClickHouseTestContext.Create();
        var target = new Vector(new[] { 1f, 2f, 3f });

        var sql = SqlOf(context, context.From<IVectorSearchProbe>()
            .VectorSearch(row => row.Embedding, target, VectorDistanceMetric.Euclidean, 3,
                (row, distance) => new { row.Id, Distance = distance }, VectorSearchMode.Exact));

        sql.Should().Contain("toFloat64(L2Distance(embedding, @queryVector))");
        sql.Should().EndWith("limit 3");
    }

    [Fact]
    public void SupportsVectorSearch_ShouldFollowTheDeclaredVersionGate()
    {
        new ClickHouseDialect().SupportsVectorSearch.Should().BeTrue("the undeclared dialect is the pinned 25.8 baseline");
        new ClickHouseDialect(new Version(25, 8)).SupportsVectorSearch.Should().BeTrue("vector_similarity is GA in 25.8");
        new ClickHouseDialect(new Version(25, 7)).SupportsVectorSearch.Should().BeFalse("the ANN index form starts in 25.8");
    }

    [Fact]
    public void DeclaredOldVersion_ShouldRefuseVectorSearchDuringPreparation()
    {
        using var context = new Declared257Context();
        var target = new Vector(new[] { 1f, 2f, 3f });
        var query = context.From<IVectorSearchProbe>()
            .VectorSearch(row => row.Embedding, target, VectorDistanceMetric.Cosine, 4, VectorSearchMode.Exact);

        FluentActions.Invoking(() => SqlOf(context, query))
            .Should().ThrowExactly<NotSupportedException>()
            .WithMessage("Vector distance and nearest-neighbor search are not supported by the ClickHouseDialect provider.");
    }

    private sealed class Declared257Context : ClickHouseDataContext
    {
        public Declared257Context()
            : base(new Version(25, 7), PlaceholderConnectionString, new DataContextBuilder())
        {
        }
    }
}
