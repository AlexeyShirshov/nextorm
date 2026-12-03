using System.ComponentModel.DataAnnotations;
using System.Data;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using NetTopologySuite.Geometries;
using NextORM.Core;

namespace NextORM.SqlServer.Tests;

public sealed class SqlServerSpatialTests
{
    [SqlTable("spatial_probe")]
    public sealed class Row
    {
        [Key]
        public int Id { get; set; }
        public SqlServerGeometry? Planar { get; set; }
        public SqlServerGeography? Earth { get; set; }
    }

    [Fact]
    public void SpatialParametersUseDistinctNativeTypesAndPreserveSrid()
    {
        using var ctx = new SpatialTestContext();
        var point = new Point(-80, 40) { SRID = 4326 };
        var planar = new SqlServerGeometry(point);
        var earth = new SqlServerGeography(point);
        point.SRID = 0;
        planar.Srid.Should().Be(4326);
        earth.Srid.Should().Be(4326);
        earth.ToGeometry().Coordinate.X.Should().Be(-80);
        earth.ToGeometry().Coordinate.Y.Should().Be(40);
        var planarParameter = (SqlParameter)ctx.CreateParam("planar", planar);
        var earthParameter = (SqlParameter)ctx.CreateParam("earth", earth);
        planarParameter.SqlDbType.Should().Be(SqlDbType.Udt);
        earthParameter.SqlDbType.Should().Be(SqlDbType.VarBinary);
        planarParameter.UdtTypeName.Should().Be("geometry");
        earthParameter.Value.Should().BeOfType<byte[]>();
        ctx.Dialect.MakeTypeName(typeof(SqlServerGeometry)).Should().Be("geometry");
        ctx.Dialect.MakeTypeName(typeof(SqlServerGeography)).Should().Be("geography");
    }

    [Fact]
    public void NativeMethodsTranslateInWhereSelectAndOrderBy()
    {
        using var ctx = new SpatialTestContext();
        var planar = new SqlServerGeometry(new Point(1, 2) { SRID = 0 });
        var earth = new SqlServerGeography(new Point(1, 2) { SRID = 4326 });
        var query = ctx.From<Row>()
            .Where(row => row.Planar.Intersects(planar) == true && row.Earth.Within(earth) == true)
            .OrderBy(row => row.Earth.Distance(earth))
            .Select(row => new { Distance = row.Planar.Distance(planar), Contains = row.Earth.Contains(earth) });
        var sql = Render(ctx, query);
        sql.Should().Contain(".STIntersects(").And.Contain(".STWithin(")
            .And.Contain(".STDistance(").And.Contain(".STContains(").And.Contain("order by");
    }

    [Fact]
    public void SpatialReaderAcceptsOrdinaryDataAndRejectsAnIncompleteValue()
    {
        var point = new Point(3, 4) { SRID = 0 };
        var polygon = new NetTopologySuite.IO.WKTReader().Read("POLYGON ((0 0,4 0,4 4,0 4,0 0),(1 1,1 2,2 2,2 1,1 1))");
        polygon.SRID = 0;
        foreach (var geometry in new[] { (Geometry)point, polygon })
        {
            var bytes = SqlServerSpatialCodec.Write(geometry, isGeography: false);
            SqlServerSpatialCodec.Read(bytes, isGeography: false).EqualsExact(geometry).Should().BeTrue();
            FluentActions.Invoking(() => SqlServerSpatialCodec.Read(bytes[..^1], isGeography: false))
                .Should().Throw<FormatException>().WithMessage("SQL Server spatial data has an invalid or unsupported structure.");
        }
    }

    [Fact]
    public void SpatialReadRejectsLengthsOutsideItsBoundBeforeMaterializing()
    {
        SqlServerSpatialReadBounds.ValidateLength(SqlServerSpatialReadBounds.MaxBytes)
            .Should().Be(SqlServerSpatialReadBounds.MaxBytes);
        FluentActions.Invoking(() => SqlServerSpatialReadBounds.ValidateLength((long)SqlServerSpatialReadBounds.MaxBytes + 1))
            .Should().Throw<FormatException>().WithMessage("SQL Server spatial data length is outside the supported range.");
    }

    private sealed class SpatialTestContext() : SqlServerDataContext(new Version(16, 0),
        "Server=localhost;Database=nextorm;Integrated Security=True")
    {
    }

    private static string Render<T>(SqlServerDataContext ctx, QueryCommand<T> query) =>
        ((DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(query, false, false, CancellationToken.None)).DbCommand.CommandText;
}
