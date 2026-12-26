using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Linq.Expressions;
using FluentAssertions;
using MySqlConnector;
using NextORM.Core;
using NextORM.MariaDb;

namespace NextORM.MariaDb.Tests;

/// <summary>
/// Issue #632 (QCC-018-MARIADB): the unified vector-search surface on MariaDB, SQL generation only
/// (no connection is opened). The gate is the <em>configured</em> server version: MariaDB 11.7+
/// renders the native <c>VEC_DISTANCE_EUCLIDEAN</c>/<c>VEC_DISTANCE_COSINE</c> functions, an
/// unversioned or older context refuses before any SQL, and <c>DotProduct</c> is refused by name on
/// eligible contexts. Exact search wraps the call in <c>cast(... as double)</c> so the ORDER BY
/// form cannot engage a VECTOR index (probed on MariaDB 12.2.2); approximate search keeps the bare
/// index-eligible form.
/// </summary>
public sealed class MariaDbVectorSearchSqlGenerationTests
{
    [SqlTable("mariadb_vector_probe")]
    public sealed class VectorProbe
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("embedding")]
        public Vector Embedding { get; set; } = default!;
    }

    private static readonly Vector Query = new(new[] { 1f, 0f, 0f });

    // float32 little-endian [1,0,0]
    private const string QueryVectorHex = "0000803F0000000000000000";

    private static string Normalize(string sql) => sql.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd();

    private static DbPreparedQueryCommand<T> Prepared<T>(IDataContext context, QueryCommand<T> command)
        => (DbPreparedQueryCommand<T>)context.GetPreparedQueryCommand(command, false, false, CancellationToken.None);

    private static string PreparedSql<T>(IDataContext context, QueryCommand<T> command)
        => Normalize(Prepared(context, command).DbCommand.CommandText);

    private static QueryCommand<VectorSearchResult<VectorProbe>> Search(
        IDataContext context, VectorDistanceMetric metric, VectorSearchMode mode, int topK = 4)
        => context.From<VectorProbe>().VectorSearch(row => row.Embedding, Query, metric, topK, mode);

    [Theory]
    [InlineData(VectorDistanceMetric.Euclidean, VectorSearchMode.Exact, "cast(vec_distance_euclidean(embedding, @queryVector) as double)")]
    [InlineData(VectorDistanceMetric.Euclidean, VectorSearchMode.Approximate, "vec_distance_euclidean(embedding, @queryVector)")]
    [InlineData(VectorDistanceMetric.Cosine, VectorSearchMode.Exact, "cast(vec_distance_cosine(embedding, @queryVector) as double)")]
    [InlineData(VectorDistanceMetric.Cosine, VectorSearchMode.Approximate, "vec_distance_cosine(embedding, @queryVector)")]
    public void VectorSearch_V117Boundary_ShouldRenderModeSpecificNativeFunctionAsBoundParameter(
        VectorDistanceMetric metric, VectorSearchMode mode, string distanceExpression)
    {
        using var context = MariaDbTestContext.Create(new Version(11, 7));

        var prepared = Prepared(context, Search(context, metric, mode));
        var sql = Normalize(prepared.DbCommand.CommandText);

        sql.Should().Contain($"select id, embedding, {distanceExpression}", "the projected distance uses the mode-specific form");
        sql.Should().Contain($"order by {distanceExpression}", "nearest-first ordering uses the same form");
        sql.Should().Contain("limit 4", "topK becomes the LIMIT");
        prepared.DbCommandParams.Count.Should().Be(1, "the query vector binds as one parameter");
        prepared.DbCommandParams[0].ParameterName.Should().Contain("queryVector");

        if (mode == VectorSearchMode.Approximate)
            sql.Should().NotContain("cast(vec_distance", "approximate search keeps the bare index-eligible form");
    }

    [Fact]
    public void VectorDistance_Euclidean_V12_ShouldRenderNativeFunctionForScalarUses()
    {
        using var context = MariaDbTestContext.Create(new Version(12, 2));

        var sql = PreparedSql(context, context.From<VectorProbe>()
            .Select(row => SqlFunctions.VectorDistance(row.Embedding, Query, VectorDistanceMetric.Euclidean)));

        sql.Should().Contain("vec_distance_euclidean(embedding, @Query)",
            "the scalar distance renders the native MariaDB function");
    }

    [Fact]
    public void VectorDistance_Cosine_V12_ShouldRenderNativeFunctionForScalarUses()
    {
        using var context = MariaDbTestContext.Create(new Version(12, 2));

        var sql = PreparedSql(context, context.From<VectorProbe>()
            .Select(row => SqlFunctions.VectorDistance(row.Embedding, Query, VectorDistanceMetric.Cosine)));

        sql.Should().Contain("vec_distance_cosine(embedding, @Query)",
            "the scalar distance renders the native MariaDB function");
    }

    [Fact]
    public void VectorDistance_ConstantOperand_ShouldRenderPackedHexLiteral()
    {
        using var context = MariaDbTestContext.Create(new Version(12, 2));
        var parameter = Expression.Parameter(typeof(VectorProbe), "row");
        var distance = Expression.Call(
            typeof(SqlFunctions).GetMethod(nameof(SqlFunctions.VectorDistance))!.MakeGenericMethod(typeof(Vector)),
            Expression.Property(parameter, nameof(VectorProbe.Embedding)),
            Expression.Constant(Query, typeof(Vector)),
            Expression.Constant(VectorDistanceMetric.Euclidean));
        var selector = Expression.Lambda<Func<VectorProbe, double?>>(distance, parameter);

        var sql = PreparedSql(context, context.From<VectorProbe>().Select(selector));

        sql.Should().Contain($"vec_distance_euclidean(embedding, X'{QueryVectorHex}')",
            "a compile-time constant vector renders as the packed float32 hex literal MariaDB accepts");
    }

    [Fact]
    public void CreateParam_Vector_ShouldBindPackedLittleEndianBytes()
    {
        using var context = MariaDbTestContext.CreateMariaDb(new Version(11, 7));

        var parameter = context.CreateParam("queryVector", Query);

        var mySqlParameter = parameter.Should().BeOfType<MySqlParameter>().Subject;
        mySqlParameter.MySqlDbType.Should().Be(MySqlDbType.Binary);
        mySqlParameter.Value.Should().BeOfType<byte[]>().Which.Should().Equal(
            0x00, 0x00, 0x80, 0x3F, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00);
    }

    [Fact]
    public void VectorSearch_Unversioned_ShouldRefuseWithBaselineMessage()
    {
        // Baseline contract (pre-#632 HEAD assertion in UnifiedVectorSearchTests): the unversioned
        // context refuses with the generic provider message, byte-identical to HEAD. Declared-older
        // versions below name the 11.7 gate instead.
        using var context = MariaDbTestContext.Create();

        var act = () => Prepared(context, Search(context, VectorDistanceMetric.Euclidean, VectorSearchMode.Exact));

        act.Should().ThrowExactly<NotSupportedException>()
            .WithMessage("Vector distance and nearest-neighbor search are not supported by the MariaDbDialect provider.");
    }

    [Theory]
    [InlineData(11, 4, "11.4")]
    [InlineData(11, 6, "11.6")]
    public void VectorSearch_OlderThan117_ShouldRefuseNamingConfiguredVersion(int major, int minor, string configured)
    {
        using var context = MariaDbTestContext.Create(new Version(major, minor));

        var act = () => Prepared(context, Search(context, VectorDistanceMetric.Cosine, VectorSearchMode.Approximate));

        act.Should().ThrowExactly<NotSupportedException>()
            .WithMessage($"Vector distance and nearest-neighbor search require MariaDB 11.7 or later; the configured server version is {configured}.");
    }

    [Fact]
    public void VectorDistance_Unversioned_ShouldRefuseBeforeAnySql()
    {
        using var context = MariaDbTestContext.Create();

        var act = () => Prepared(context, context.From<VectorProbe>()
            .Select(row => SqlFunctions.VectorDistance(row.Embedding, Query, VectorDistanceMetric.Euclidean)));

        act.Should().ThrowExactly<NotSupportedException>()
            .WithMessage("Vector distance and nearest-neighbor search are not supported by the MariaDbDialect provider.");
    }

    [Theory]
    [InlineData(VectorSearchMode.Exact)]
    [InlineData(VectorSearchMode.Approximate)]
    public void VectorSearch_DotProductOnGatePassingContext_ShouldRefuseByNameWithoutSubstitute(
        VectorSearchMode mode)
    {
        using var context = MariaDbTestContext.Create(new Version(11, 7));

        var act = () => Prepared(context, Search(context, VectorDistanceMetric.DotProduct, mode));

        act.Should().ThrowExactly<NotSupportedException>()
            .WithMessage("*DotProduct*not supported*: MariaDB provides VEC_DISTANCE_EUCLIDEAN and VEC_DISTANCE_COSINE only*no substitute*");
    }

    [Fact]
    public void VectorDistance_DotProductOnGatePassingContext_ShouldRefuseByName()
    {
        using var context = MariaDbTestContext.Create(new Version(12, 2));

        var act = () => Prepared(context, context.From<VectorProbe>()
            .Select(row => SqlFunctions.VectorDistance(row.Embedding, Query, VectorDistanceMetric.DotProduct)));

        act.Should().ThrowExactly<NotSupportedException>()
            .WithMessage("*DotProduct*not supported*");
    }

    [Fact]
    public void VectorSearch_PreparedMaterialization_ShouldUnpackVectorColumnBytes()
    {
        using var context = MariaDbTestContext.Create(new Version(12, 2));
        var prepared = Prepared(context,
            Search(context, VectorDistanceMetric.Euclidean, VectorSearchMode.Exact, topK: 2));

        var table = new DataTable();
        table.Columns.Add("id", typeof(int));
        table.Columns.Add("embedding", typeof(byte[]));
        table.Columns.Add("distance", typeof(double));
        table.Rows.Add(7, new byte[] { 0x00, 0x00, 0x80, 0x3F, 0x00, 0x00, 0x00, 0x40, 0x00, 0x00, 0x40, 0x40 }, 0.25d);

        using var reader = table.CreateDataReader();
        reader.Read().Should().BeTrue();
        prepared.MapDelegate.Should().NotBeNull();
        var result = prepared.MapDelegate!(reader);

        result.Entity.Id.Should().Be(7);
        // The packed float32 bytes unpack with dimensions and ordered values preserved.
        result.Entity.Embedding.ToArray().Should().Equal(1f, 2f, 3f);
        result.Distance.Should().Be(0.25d);
    }
}
