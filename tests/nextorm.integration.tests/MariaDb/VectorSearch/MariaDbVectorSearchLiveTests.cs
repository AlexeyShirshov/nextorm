using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using FluentAssertions;
using MySqlConnector;
using NextORM.Core;
using NextORM.MariaDb;

namespace NextORM.Integration.Tests;

/// <summary>
/// Issue #632 (QCC-018-MARIADB) live counterpart: round-trip and top-K vector search against a real
/// MariaDB 11.7+ server through <see cref="MariaDbDataContext"/> configured with the server's own
/// version, so the 11.7 vector gate passes from the observed version rather than live discovery in
/// the dialect. The suite fixture default image is MariaDB 11.4 (below the gate); these tests skip
/// explicitly there and run against an external 11.7+ endpoint named by
/// <c>NEXTORM_MARIADB_CONNECTION</c>. Scratch tables are run-owned and dropped in <see cref="Dispose"/>.
/// <para>
/// Seed vectors (3-dim): 1=[1,2,3], 2=[1,0,0], 3=[0,0,5], 4=[2,0,0], 5=[10,10,10], 6=[1,1,1].
/// Query [1,0,0]: Euclidean nearest are 2 (0), 4 (1), 6 (sqrt2); Cosine nearest are 2 (0), 4 (0),
/// 6 (~0.4226). The main table carries a Euclidean VECTOR index; a second table carries a cosine
/// VECTOR index (MariaDB allows one VECTOR index per table).
/// </para>
/// </summary>
public sealed class MariaDbVectorSearchLiveTests : IDisposable
{
    private const string EuclideanTable = "issue632_vector_euc";
    private const string CosineTable = "issue632_vector_cos";
    private static readonly Version VectorMinVersion = new(11, 7);

    private static readonly Vector Query100 = new(new[] { 1f, 0f, 0f });

    private readonly MariaDbDataContext _ctx;
    private readonly ITestOutputHelper _output;
    private readonly string _serverVersionText;

    [SqlTable(EuclideanTable)]
    public sealed class EuclideanProbe
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("embedding")]
        public Vector Embedding { get; set; } = default!;
    }

    [SqlTable(CosineTable)]
    public sealed class CosineProbe
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("embedding")]
        public Vector Embedding { get; set; } = default!;
    }

    public MariaDbVectorSearchLiveTests(ITestOutputHelper output)
    {
        _output = output;
        Assert.SkipUnless(MariaDbContainer.IsAvailable, MariaDbContainer.Failure ?? "MariaDB is not available.");

        _serverVersionText = ReadServerVersionText();
        var serverVersion = ParseServerVersion(_serverVersionText);
        Assert.SkipUnless(
            serverVersion is not null && serverVersion >= VectorMinVersion,
            $"MariaDB vector search requires server 11.7 or later; the endpoint reports '{_serverVersionText}'.");

        _ctx = new MariaDbDataContext(MariaDbContainer.ConnectionString, new DataContextBuilder(), serverVersion);
        _output.WriteLine($"actual server version: {_serverVersionText}; configured version: {serverVersion}");
        Seed();
    }

    public void Dispose()
    {
        Execute($"drop table if exists {EuclideanTable}");
        Execute($"drop table if exists {CosineTable}");
        _ctx.Dispose();
    }

    [Fact]
    public void RoundTrip_BoundParameterInsert_ShouldReadBackDimensionsAndValues()
    {
        _ctx.CreateInsertBuilder<EuclideanProbe>().Values([
            new EuclideanProbe { Id = 7, Embedding = new Vector(new[] { 9f, 8f, 7f }) }
        ]).Insert();

        var rows = _ctx.From<EuclideanProbe>().Where(x => x.Id == 7).ToList();
        rows.Should().ContainSingle();
        var row = rows[0];

        row.Embedding.Dimensions.Should().Be(3);
        row.Embedding.ToArray().Should().Equal(9f, 8f, 7f);
        _output.WriteLine($"round-trip id=7 embedding={row.Embedding}");
    }

    [Fact]
    public void ScalarDistance_ConstantOperand_ShouldExecutePackedHexLiteral()
    {
        var parameter = Expression.Parameter(typeof(EuclideanProbe), "row");
        var distance = Expression.Call(
            typeof(SqlFunctions).GetMethod(nameof(SqlFunctions.VectorDistance))!.MakeGenericMethod(typeof(Vector)),
            Expression.Property(parameter, nameof(EuclideanProbe.Embedding)),
            Expression.Constant(Query100, typeof(Vector)),
            Expression.Constant(VectorDistanceMetric.Euclidean));
        var selector = Expression.Lambda<Func<EuclideanProbe, double?>>(distance, parameter);

        var value = _ctx.From<EuclideanProbe>().Where(x => x.Id == 2).Select(selector).Single();

        value.Should().Be(0d, "row 2 is exactly the query vector [1,0,0]");
    }

    [Fact]
    public void Exact_Euclidean_WithVectorIndexPresent_ShouldReturnTrueNearestK()
    {
        var results = _ctx.From<EuclideanProbe>()
            .VectorSearch(row => row.Embedding, Query100, VectorDistanceMetric.Euclidean, 3, VectorSearchMode.Exact)
            .ToList();

        results.Select(r => r.Entity.Id).Should().Equal(2, 4, 6); // exact: never approximate candidate selection
        results[0].Distance.Should().Be(0d);
        results[1].Distance.Should().Be(1d);
        results[2].Distance.Should().BeApproximately(Math.Sqrt(2), 1e-9);
        WriteResults("exact euclidean", results.Select(r => (r.Entity.Id, r.Distance)));
    }

    [Fact]
    public void Exact_Cosine_ShouldReturnTrueNearestK()
    {
        var results = _ctx.From<EuclideanProbe>()
            .VectorSearch(row => row.Embedding, Query100, VectorDistanceMetric.Cosine, 3, VectorSearchMode.Exact)
            .ToList();

        results.Select(r => r.Entity.Id).Should().Equal(2, 4, 6);
        results[0].Distance.Should().Be(0d);
        results[1].Distance.Should().Be(0d);
        results[2].Distance.Should().BeApproximately(0.42264973081037416d, 1e-9);
        WriteResults("exact cosine", results.Select(r => (r.Entity.Id, r.Distance)));
    }

    [Fact]
    public void Exact_Filtered_ShouldFilterBeforeTopK()
    {
        var results = _ctx.From<EuclideanProbe>()
            .Where(row => row.Id > 2)
            .VectorSearch(row => row.Embedding, Query100, VectorDistanceMetric.Euclidean, 2, VectorSearchMode.Exact)
            .ToList();

        results.Select(r => r.Entity.Id).Should().Equal(4, 6); // the filter applies before the top-K limit
    }

    [Fact]
    public void Approximate_Euclidean_ShouldUseVectorIndexForBareForm()
    {
        var results = _ctx.From<EuclideanProbe>()
            .VectorSearch(row => row.Embedding, Query100, VectorDistanceMetric.Euclidean, 3, VectorSearchMode.Approximate)
            .ToList();

        results.Select(r => r.Entity.Id).Should().Equal(2, 4, 6);
        WriteResults("approximate euclidean", results.Select(r => (r.Entity.Id, r.Distance)));

        ExplainKey(
            $"select id from {EuclideanTable} order by vec_distance_euclidean(embedding, X'0000803F0000000000000000') limit 3")
            .Should().Be("idx_euc", "the bare ORDER BY form is the VECTOR-index-eligible shape");
        ExplainKey(
            $"select id from {EuclideanTable} order by cast(vec_distance_euclidean(embedding, X'0000803F0000000000000000') as double) limit 3")
            .Should().BeNull("the exact wrapped form cannot engage the VECTOR index");
    }

    [Fact]
    public void Approximate_Cosine_WithCosineIndex_ShouldUseVectorIndexForBareForm()
    {
        var results = _ctx.From<CosineProbe>()
            .VectorSearch(row => row.Embedding, Query100, VectorDistanceMetric.Cosine, 3, VectorSearchMode.Approximate)
            .ToList();

        results.Select(r => r.Entity.Id).Should().Equal(2, 4, 6);
        WriteResults("approximate cosine", results.Select(r => (r.Entity.Id, r.Distance)));

        ExplainKey(
            $"select id from {CosineTable} order by vec_distance_cosine(embedding, X'0000803F0000000000000000') limit 3")
            .Should().Be("idx_cos", "a cosine VECTOR index matches the cosine metric");
    }

    [Fact]
    public void Approximate_Filtered_ShouldStillReturnDistanceOrderedTopK()
    {
        // Documented ineligible-index behavior: with a WHERE clause the optimizer does not select
        // the VECTOR index (probed on 12.2.2), so MariaDB scans and sorts — the returned top-K is
        // still distance-ordered, computed exactly.
        var results = _ctx.From<EuclideanProbe>()
            .Where(row => row.Id > 2)
            .VectorSearch(row => row.Embedding, Query100, VectorDistanceMetric.Euclidean, 2, VectorSearchMode.Approximate)
            .ToList();

        results.Select(r => r.Entity.Id).Should().Equal(4, 6);
    }

    [Fact]
    public void DotProduct_ShouldRefuseByNameBeforeExecution()
    {
        var act = () => _ctx.From<EuclideanProbe>()
            .VectorSearch(row => row.Embedding, Query100, VectorDistanceMetric.DotProduct, 3, VectorSearchMode.Exact)
            .ToList();

        act.Should().ThrowExactly<NotSupportedException>().WithMessage("*DotProduct*not supported*");
    }

    [Fact]
    public void DimensionMismatch_ShouldYieldNullDistances()
    {
        var results = _ctx.From<EuclideanProbe>()
            .VectorSearch(row => row.Embedding, new Vector(new[] { 1f, 0f }), VectorDistanceMetric.Euclidean, 2, VectorSearchMode.Exact)
            .ToList();

        results.Should().HaveCount(2);
        results.Should().OnlyContain(r => !r.Distance.HasValue,
            "MariaDB returns NULL for a dimension-mismatched distance (probed on 12.2.2)");
    }

    private void WriteResults(string label, IEnumerable<(int Id, double? Distance)> results)
    {
        foreach (var (id, distance) in results)
            _output.WriteLine($"{label}: id={id} distance={distance}");
    }

    private string? ExplainKey(string selectSql)
    {
        using var connection = new MySqlConnection(MariaDbContainer.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "explain " + selectSql;
        using var reader = command.ExecuteReader();
        reader.Read().Should().BeTrue();
        return reader.IsDBNull(reader.GetOrdinal("key")) ? null : reader.GetString("key");
    }

    private string ReadServerVersionText()
    {
        using var connection = new MySqlConnection(MariaDbContainer.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "select version()";
        return command.ExecuteScalar()?.ToString() ?? string.Empty;
    }

    private static Version? ParseServerVersion(string versionText)
    {
        var numeric = versionText.Split('-', StringSplitOptions.RemoveEmptyEntries)[0].Trim();
        return Version.TryParse(numeric, out var version) ? version : null;
    }

    private void Seed()
    {
        Execute($"drop table if exists {EuclideanTable}");
        Execute($"drop table if exists {CosineTable}");
        Execute($"create table {EuclideanTable} (id int not null primary key, embedding vector(3) not null)");
        Execute($"create table {CosineTable} (id int not null primary key, embedding vector(3) not null)");
        Execute($"alter table {EuclideanTable} add vector index idx_euc (embedding)");
        Execute($"alter table {CosineTable} add vector index idx_cos (embedding) distance=cosine");
        const string rows =
            "(1,X'0000803F0000004000004040'),(2,X'0000803F0000000000000000')," +
            "(3,X'00000000000000000000A040'),(4,X'000000400000000000000000')," +
            "(5,X'000020410000204100002041'),(6,X'0000803F0000803F0000803F')";
        Execute($"insert into {EuclideanTable} (id, embedding) values {rows}");
        Execute($"insert into {CosineTable} (id, embedding) values {rows}");
    }

    private void Execute(string sql)
    {
        _ctx.EnsureConnectionOpen();
        using var cmd = _ctx.CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }
}
