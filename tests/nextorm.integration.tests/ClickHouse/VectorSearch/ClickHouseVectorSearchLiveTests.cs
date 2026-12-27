using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using ClickHouse.Driver.ADO;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// #631 live arm: the unified <c>VectorSearch</c> API against a real ClickHouse 25.8 server.
/// Round-trips <c>Vector</c> values through an <c>Array(Float32)</c> column, executes exact
/// filtered/unfiltered search for every metric even with a <c>vector_similarity</c> index
/// present, and executes unfiltered approximate search only in the bare index-eligible form,
/// verifying the <c>Skip</c>/<c>vector_similarity</c> participation signal with
/// <c>EXPLAIN indexes = 1</c>. The SQL-generation shapes are pinned in
/// <c>tests/nextorm.clickhouse.tests</c>; this class owns only its scratch table
/// (<c>issue631_vector_probe</c>), dropped in <see langword="finally"/> blocks.
/// </summary>
[Collection("ClickHouse")]
public sealed class ClickHouseVectorSearchLiveTests : ProviderTestSuite
{
    private const string Table = "issue631_vector_probe";
    private static readonly Version VectorIndexVersion = new(25, 8);

    protected override ITestProvider Provider => ClickHouseTestProvider.Instance;

    [SqlTable(Table)]
    public sealed class VectorProbe
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("cat")]
        public string Cat { get; set; } = string.Empty;

        [Column("embedding")]
        public Vector Embedding { get; set; } = default!;
    }

    private const string PlainTable = "issue631_vector_probe_noidx";

    [SqlTable(PlainTable)]
    public sealed class PlainProbe
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("embedding")]
        public Vector Embedding { get; set; } = default!;
    }

    private static string SqlOf<T>(IDataContext ctx, QueryCommand<T> cmd)
        => ((DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(cmd, false, false, CancellationToken.None))
            .DbCommand.CommandText.Replace("\r\n", "\n");

    /// <summary>The live server version, read through raw ADO.NET (never through the dialect under test).</summary>
    private static Version ServerVersion()
    {
        using var connection = new ClickHouseConnection(ClickHouseContainer.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT version()";
        var raw = Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture)!;
        return Version.Parse(raw.Split(' ')[0]);
    }

    private static void ExecuteRaw(string sql)
    {
        using var connection = new ClickHouseConnection(ClickHouseContainer.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static string Explain(string generatedSql, string queryVectorLiteral)
    {
        var sql = "EXPLAIN indexes = 1 " + generatedSql.Replace("@queryVector", queryVectorLiteral, StringComparison.Ordinal);
        using var connection = new ClickHouseConnection(ClickHouseContainer.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var lines = new List<string>();
        while (reader.Read())
            lines.Add(Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture) ?? string.Empty);
        return string.Join("\n", lines);
    }

    private static void PersistObservation(string label, string text)
    {
        var outputPath = Environment.GetEnvironmentVariable("NEXTORM_631_VECTOR_OBSERVATIONS");
        if (string.IsNullOrWhiteSpace(outputPath))
            return;

        var fullPath = Path.GetFullPath(outputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.AppendAllText(fullPath, $"\n--- {label} ---\n{text}\n");
    }

    private static ClickHouseDataContext CreateContext()
        => new(ClickHouseContainer.ConnectionString, new DataContextBuilder());

    private static Vector[] Seed()
    {
        ExecuteRaw($"DROP TABLE IF EXISTS {Table}");
        ExecuteRaw(
            $"CREATE TABLE {Table} (id Int32, cat String, embedding Array(Float32), "
            + "INDEX idx631_cos embedding TYPE vector_similarity('hnsw', 'cosineDistance', 3) GRANULARITY 1, "
            + "INDEX idx631_l2 embedding TYPE vector_similarity('hnsw', 'L2Distance', 3) GRANULARITY 1) "
            + "ENGINE = MergeTree() ORDER BY id SETTINGS index_granularity = 8192");

        var rows = new[]
        {
            new VectorProbe { Id = 1, Cat = "a", Embedding = new Vector(new[] { 1f, 0f, 0f }) },
            new VectorProbe { Id = 2, Cat = "b", Embedding = new Vector(new[] { 0.9f, 0.1f, 0f }) },
            new VectorProbe { Id = 3, Cat = "a", Embedding = new Vector(new[] { 0f, 1f, 0f }) },
            new VectorProbe { Id = 4, Cat = "b", Embedding = new Vector(new[] { 0f, 0f, 1f }) },
            new VectorProbe { Id = 5, Cat = "a", Embedding = new Vector(new[] { 0.8f, 0.6f, 0f }) },
            new VectorProbe { Id = 6, Cat = "b", Embedding = new Vector(new[] { 2f, 0f, 0f }) }
        };

        using var context = CreateContext();
        context.CreateInsertBuilder<VectorProbe>().Values(rows).Insert();
        ExecuteRaw($"OPTIMIZE TABLE {Table} FINAL");
        return rows.Select(row => row.Embedding).ToArray();
    }

    // Same fixture rows on a plain table with NO vector_similarity index (corrective-2
    // discrimination arm): no index substitution can occur here.
    private static void SeedPlain()
    {
        ExecuteRaw($"DROP TABLE IF EXISTS {PlainTable}");
        ExecuteRaw(
            $"CREATE TABLE {PlainTable} (id Int32, embedding Array(Float32)) "
            + "ENGINE = MergeTree() ORDER BY id SETTINGS index_granularity = 8192");
        var rows = new[]
        {
            new PlainProbe { Id = 1, Embedding = new Vector(new[] { 1f, 0f, 0f }) },
            new PlainProbe { Id = 2, Embedding = new Vector(new[] { 0.9f, 0.1f, 0f }) },
            new PlainProbe { Id = 3, Embedding = new Vector(new[] { 0f, 1f, 0f }) },
            new PlainProbe { Id = 4, Embedding = new Vector(new[] { 0f, 0f, 1f }) },
            new PlainProbe { Id = 5, Embedding = new Vector(new[] { 0.8f, 0.6f, 0f }) },
            new PlainProbe { Id = 6, Embedding = new Vector(new[] { 2f, 0f, 0f }) }
        };

        using var context = CreateContext();
        context.CreateInsertBuilder<PlainProbe>().Values(rows).Insert();
        ExecuteRaw($"OPTIMIZE TABLE {PlainTable} FINAL");
    }

    [Fact]
    public void ExactVectorSearch_ShouldRoundTripAndReturnTrueTopK()
    {
        var version = ServerVersion();
        Assert.SkipWhen(version < VectorIndexVersion,
            $"the live server is {version}; vector_similarity indexes require ClickHouse 25.8 or later");
        PersistObservation("server version", version.ToString(4));

        try
        {
            Seed();
            using var context = CreateContext();
            var queryVector = new Vector(new[] { 1f, 0f, 0f });

            // Round-trip: the stored Array(Float32) reads back as the shared Vector value.
            var materialized = context.From<VectorProbe>().Where(row => row.Id == 1).First();
            materialized.Embedding.ToArray().Should().Equal(1f, 0f, 0f);

            // Exact filtered cosine: category "a" candidates only, true topK before any ANN effect.
            var exactCosine = context.From<VectorProbe>()
                .Where(row => row.Cat == "a")
                .VectorSearch(row => row.Embedding, queryVector, VectorDistanceMetric.Cosine, 2, VectorSearchMode.Exact)
                .ToList();
            exactCosine.Select(result => result.Entity.Id).Should().Equal(1, 5);
            exactCosine[0].Distance!.Value.Should().BeApproximately(0d, 1e-6);
            exactCosine[1].Distance!.Value.Should().BeApproximately(0.2d, 1e-5);
            exactCosine.Select(result => result.Distance!.Value).Should().BeInAscendingOrder();

            // Exact unfiltered Euclidean.
            var exactEuclidean = context.From<VectorProbe>()
                .VectorSearch(row => row.Embedding, queryVector, VectorDistanceMetric.Euclidean, 3, VectorSearchMode.Exact)
                .ToList();
            exactEuclidean.Select(result => result.Entity.Id).Should().Equal(1, 2, 5);

            // Exact DotProduct: the emitted distance is the negative inner product, ascending.
            var exactDot = context.From<VectorProbe>()
                .VectorSearch(row => row.Embedding, queryVector, VectorDistanceMetric.DotProduct, 2, VectorSearchMode.Exact)
                .ToList();
            exactDot.Select(result => result.Entity.Id).Should().Equal(6, 1);
            exactDot[0].Distance!.Value.Should().BeApproximately(-2d, 1e-6);
            exactDot[1].Distance!.Value.Should().BeApproximately(-1d, 1e-6);

            // Scalar distance projections use the same native semantics.
            var scalarCosine = context.From<VectorProbe>().Where(row => row.Id == 5)
                .Select(row => SqlFunctions.VectorDistance(row.Embedding, queryVector, VectorDistanceMetric.Cosine)).First();
            scalarCosine!.Value.Should().BeApproximately(0.2d, 1e-5);
            var scalarDot = context.From<VectorProbe>().Where(row => row.Id == 5)
                .Select(row => SqlFunctions.VectorDistance(row.Embedding, queryVector, VectorDistanceMetric.DotProduct)).First();
            scalarDot!.Value.Should().BeApproximately(-0.8d, 1e-6);

            // The wrapped exact form must not engage the vector_similarity index.
            var exactSql = SqlOf(context, context.From<VectorProbe>()
                .VectorSearch(row => row.Embedding, queryVector, VectorDistanceMetric.Cosine, 3, VectorSearchMode.Exact));
            var exactExplain = Explain(exactSql, "[1.0,0.0,0.0]");
            PersistObservation("exact explain", exactExplain);
            exactExplain.Should().NotContain("vector_similarity",
                "exact search must stay a true topK scan even with an ANN index present");
        }
        finally
        {
            ExecuteRaw($"DROP TABLE IF EXISTS {Table}");
        }
    }

    [Fact]
    public void ApproximateVectorSearch_ShouldUseVectorSimilarityIndex()
    {
        var version = ServerVersion();
        Assert.SkipWhen(version < VectorIndexVersion,
            $"the live server is {version}; vector_similarity indexes require ClickHouse 25.8 or later");
        PersistObservation("server version (approximate arm)", version.ToString(4));

        try
        {
            Seed();
            using var context = CreateContext();
            var queryVector = new Vector(new[] { 1f, 0f, 0f });

            // The bare approximate form engages the matching vector_similarity index.
            var cosineSql = SqlOf(context, context.From<VectorProbe>()
                .VectorSearch(row => row.Embedding, queryVector, VectorDistanceMetric.Cosine, 3, VectorSearchMode.Approximate));
            var cosineExplain = Explain(cosineSql, "[1.0,0.0,0.0]");
            PersistObservation("approximate cosine explain", cosineExplain);
            cosineExplain.Should().Contain("Skip", "the vector index participates as a skipping index");
            cosineExplain.Should().Contain("vector_similarity");
            cosineExplain.Should().Contain("idx631_cos");

            var approximateCosine = context.From<VectorProbe>()
                .VectorSearch(row => row.Embedding, queryVector, VectorDistanceMetric.Cosine, 3, VectorSearchMode.Approximate)
                .ToList();
            approximateCosine.Should().HaveCount(3);
            approximateCosine.Select(result => result.Entity.Id).Should().BeEquivalentTo(new[] { 1, 2, 6 });
            approximateCosine.Select(result => result.Distance!.Value).Should().BeInAscendingOrder();

            var l2Sql = SqlOf(context, context.From<VectorProbe>()
                .VectorSearch(row => row.Embedding, queryVector, VectorDistanceMetric.Euclidean, 3, VectorSearchMode.Approximate));
            var l2Explain = Explain(l2Sql, "[1.0,0.0,0.0]");
            PersistObservation("approximate l2 explain", l2Explain);
            l2Explain.Should().Contain("vector_similarity");
            l2Explain.Should().Contain("idx631_l2");

            var approximateEuclidean = context.From<VectorProbe>()
                .VectorSearch(row => row.Embedding, queryVector, VectorDistanceMetric.Euclidean, 3, VectorSearchMode.Approximate)
                .ToList();
            approximateEuclidean.Select(result => result.Entity.Id).Should().BeEquivalentTo(new[] { 1, 2, 5 });
            approximateEuclidean.Select(result => result.Distance!.Value).Should().BeInAscendingOrder();

            // DotProduct has no eligible 25.8 index form and is refused by metric and mode.
            FluentActions.Invoking(() => context.From<VectorProbe>()
                    .VectorSearch(row => row.Embedding, queryVector, VectorDistanceMetric.DotProduct, 3, VectorSearchMode.Approximate))
                .Should().ThrowExactly<NotSupportedException>()
                .WithMessage("*metric 'DotProduct' with mode 'Approximate'*");

            // A filtered approximate request is refused instead of post-filtering ANN candidates.
            FluentActions.Invoking(() => context.From<VectorProbe>()
                    .Where(row => row.Cat == "a")
                    .VectorSearch(row => row.Embedding, queryVector, VectorDistanceMetric.Cosine, 3, VectorSearchMode.Approximate))
                .Should().ThrowExactly<NotSupportedException>()
                .WithMessage("*metric 'Cosine' with mode 'Approximate'*source filters*");
        }
        finally
        {
            ExecuteRaw($"DROP TABLE IF EXISTS {Table}");
        }
    }

    // Corrective regression for 631-ANN-EUCLIDEAN-SELECTOR-DISTANCE (cycle-2 CHECK v3):
    // a custom selector referencing only the key column is served by the L2 index, which
    // returns squared distances; the projection must still yield true L2 values. The default
    // projection and the scalar form are asserted on the same fixture against independently
    // computed expectations (query [1,0,0]; id2 Euclid sqrt(0.02), id5 sqrt(0.4)).
    [Fact]
    public void ApproximateCustomSelector_ShouldReturnTrueEuclideanAndCosineDistances()
    {
        var version = ServerVersion();
        Assert.SkipWhen(version < VectorIndexVersion,
            $"the live server is {version}; vector_similarity indexes require ClickHouse 25.8 or later");
        PersistObservation("server version (custom selector arm)", version.ToString(4));

        try
        {
            Seed();
            using var context = CreateContext();
            var queryVector = new Vector(new[] { 1f, 0f, 0f });

            var customEuclidean = context.From<VectorProbe>()
                .VectorSearch(row => row.Embedding, queryVector, VectorDistanceMetric.Euclidean, 3,
                    (row, distance) => new { row.Id, Distance = distance }, VectorSearchMode.Approximate)
                .ToList();
            customEuclidean.Should().HaveCount(3);
            customEuclidean.Select(result => result.Id).Should().BeEquivalentTo(new[] { 1, 2, 5 });
            customEuclidean.Select(result => result.Distance!.Value).Should().BeInAscendingOrder();
            foreach (var result in customEuclidean)
            {
                result.Distance.Should().NotBeNull();
                ((object)result.Distance!.Value).Should().BeOfType<double>();
            }
            customEuclidean.Single(result => result.Id == 1).Distance!.Value.Should().BeApproximately(0d, 5e-3);
            customEuclidean.Single(result => result.Id == 2).Distance!.Value.Should().BeApproximately(0.141421374149721d, 5e-3,
                "custom-selector Euclidean is true L2, not the squared index distance");
            customEuclidean.Single(result => result.Id == 5).Distance!.Value.Should().BeApproximately(0.6324555508823199d, 5e-3);

            var defaultEuclidean = context.From<VectorProbe>()
                .VectorSearch(row => row.Embedding, queryVector, VectorDistanceMetric.Euclidean, 3, VectorSearchMode.Approximate)
                .ToList();
            defaultEuclidean.Single(result => result.Entity.Id == 2).Distance!.Value.Should().BeApproximately(0.141421374149721d, 1e-5,
                "the default projection already returns true L2 and must not be transformed");
            defaultEuclidean.Single(result => result.Entity.Id == 5).Distance!.Value.Should().BeApproximately(0.6324555508823199d, 1e-5);

            var customCosine = context.From<VectorProbe>()
                .VectorSearch(row => row.Embedding, queryVector, VectorDistanceMetric.Cosine, 3,
                    (row, distance) => new { row.Id, Distance = distance }, VectorSearchMode.Approximate)
                .ToList();
            customCosine.Select(result => result.Distance!.Value).Should().BeInAscendingOrder();
            customCosine.Single(result => result.Id == 2).Distance!.Value.Should().BeApproximately(0.006116265828075562d, 1e-3);

            // Scalar Euclidean distance (no index involvement): true L2 for row 5.
            var scalarEuclidean = context.From<VectorProbe>().Where(row => row.Id == 5)
                .Select(row => SqlFunctions.VectorDistance(row.Embedding, queryVector, VectorDistanceMetric.Euclidean)).First();
            scalarEuclidean.Should().NotBeNull();
            ((object)scalarEuclidean!.Value).Should().BeOfType<double>();
            scalarEuclidean.Value.Should().BeApproximately(0.6324555508823199d, 1e-5);
        }
        finally
        {
            ExecuteRaw($"DROP TABLE IF EXISTS {Table}");
        }
    }

    // Corrective-2 regression for 631-ANN-EUCLIDEAN-SELECTOR-NOSUBSTITUTION: the same
    // custom key-only Approximate Euclidean query on a NON-indexed table must also return
    // true L2 distances (no index substitution occurs there, so any sqrt-style correction
    // keyed only to selector shape would corrupt the values to sqrt(true L2)).
    [Fact]
    public void ApproximateCustomSelectorOnNonIndexedTable_ShouldReturnTrueEuclideanDistances()
    {
        var version = ServerVersion();
        Assert.SkipWhen(version < VectorIndexVersion,
            $"the live server is {version}; vector_similarity indexes require ClickHouse 25.8 or later");
        PersistObservation("server version (non-indexed arm)", version.ToString(4));

        try
        {
            SeedPlain();
            using var context = CreateContext();
            var queryVector = new Vector(new[] { 1f, 0f, 0f });

            var customEuclidean = context.From<PlainProbe>()
                .VectorSearch(row => row.Embedding, queryVector, VectorDistanceMetric.Euclidean, 3,
                    (row, distance) => new { row.Id, Distance = distance }, VectorSearchMode.Approximate)
                .ToList();
            customEuclidean.Should().HaveCount(3);
            customEuclidean.Select(result => result.Id).Should().Equal(1, 2, 5);
            customEuclidean.Select(result => result.Distance!.Value).Should().BeInAscendingOrder();
            foreach (var result in customEuclidean)
            {
                result.Distance.Should().NotBeNull();
                ((object)result.Distance!.Value).Should().BeOfType<double>();
            }

            customEuclidean.Single(result => result.Id == 1).Distance!.Value.Should().BeApproximately(0d, 1e-5);
            customEuclidean.Single(result => result.Id == 2).Distance!.Value.Should().BeApproximately(0.141421374149721d, 1e-5,
                "without index substitution the custom Euclidean distance is still true L2");
            customEuclidean.Single(result => result.Id == 5).Distance!.Value.Should().BeApproximately(0.6324555508823199d, 1e-5);

            var defaultEuclidean = context.From<PlainProbe>()
                .VectorSearch(row => row.Embedding, queryVector, VectorDistanceMetric.Euclidean, 3, VectorSearchMode.Approximate)
                .ToList();
            defaultEuclidean.Single(result => result.Entity.Id == 2).Distance!.Value.Should().BeApproximately(0.141421374149721d, 1e-5);
            defaultEuclidean.Single(result => result.Entity.Id == 5).Distance!.Value.Should().BeApproximately(0.6324555508823199d, 1e-5);
        }
        finally
        {
            ExecuteRaw($"DROP TABLE IF EXISTS {PlainTable}");
        }
    }
}
