using System.ComponentModel.DataAnnotations;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using NetTopologySuite.Geometries;
using NextORM.Core;
using NextORM.SqlServer;

namespace NextORM.Integration.Tests;

[Collection("SqlServer")]
public sealed class SqlServerSpatialOperationMatrixTests : ProviderTestSuite
{
    protected override ITestProvider Provider => SqlServerTestProvider.Instance;

    [SqlTable("#issue446_spatial_matrix")]
    public sealed class Row
    {
        [Key]
        public int Id { get; set; }
        public SqlServerGeometry? Planar { get; set; }
        public SqlServerGeography? Earth { get; set; }
    }

    private sealed class MatrixContext(SqlConnection connection) : SqlServerDataContext(new Version(17, 0), connection)
    {
    }

    [Fact]
    public void NativeSpatialMethodsWorkInFiltersAndProjectionsWithReboundValues()
    {
        using var connection = new SqlConnection(SqlServerContainer.ConnectionString);
        connection.Open();
        using var setup = connection.CreateCommand();
        setup.CommandText = """
            create table #issue446_spatial_matrix (Id int not null primary key, Planar geometry null, Earth geography null);
            insert into #issue446_spatial_matrix values(1,
                geometry::STGeomFromText('POLYGON ((0 0,4 0,4 4,0 4,0 0))', 0),
                geography::STGeomFromText('POLYGON ((0 0,4 0,4 4,0 4,0 0))', 4326));
            """;
        setup.ExecuteNonQuery();
        using var context = new MatrixContext(connection);
        var row = context.From<Row>().First();
        SqlServerGeometry? planar = row.Planar;
        SqlServerGeography? earth = row.Earth;
        var filter = context.From<Row>().Where(value =>
            value.Planar.Distance(planar) == 0 && value.Planar.Intersects(planar) == true
            && value.Planar.Contains(planar) == true && value.Planar.Within(planar) == true
            && value.Earth.Distance(earth) == 0 && value.Earth.Intersects(earth) == true
            && value.Earth.Contains(earth) == true && value.Earth.Within(earth) == true);
        var projection = context.From<Row>().Select(value => new
        {
            PlanarDistance = value.Planar.Distance(planar),
            PlanarIntersects = value.Planar.Intersects(planar),
            PlanarContains = value.Planar.Contains(planar),
            PlanarWithin = value.Planar.Within(planar),
            EarthDistance = value.Earth.Distance(earth),
            EarthIntersects = value.Earth.Intersects(earth),
            EarthContains = value.Earth.Contains(earth),
            EarthWithin = value.Earth.Within(earth)
        });
        filter.ToList().Select(value => value.Id).Should().Equal(1);
        var same = projection.ToList().Should().ContainSingle().Subject;
        same.PlanarDistance.Should().Be(0);
        same.PlanarIntersects.Should().BeTrue();
        same.PlanarContains.Should().BeTrue();
        same.PlanarWithin.Should().BeTrue();
        same.EarthDistance.Should().Be(0);
        same.EarthIntersects.Should().BeTrue();
        same.EarthContains.Should().BeTrue();
        same.EarthWithin.Should().BeTrue();

        planar = new SqlServerGeometry(new Point(10, 10) { SRID = 0 });
        earth = new SqlServerGeography(new Point(10, 10) { SRID = 4326 });
        filter.ToList().Should().BeEmpty();
        var distant = projection.ToList().Should().ContainSingle().Subject;
        distant.PlanarDistance.Should().BeGreaterThan(0);
        distant.EarthDistance.Should().BeGreaterThan(0);
        distant.PlanarIntersects.Should().BeFalse();
        distant.EarthIntersects.Should().BeFalse();

        planar = null;
        earth = null;
        filter.ToList().Should().BeEmpty();
        var nulls = projection.ToList().Should().ContainSingle().Subject;
        nulls.PlanarDistance.Should().BeNull();
        nulls.PlanarIntersects.Should().BeNull();
        nulls.PlanarContains.Should().BeNull();
        nulls.PlanarWithin.Should().BeNull();
        nulls.EarthDistance.Should().BeNull();
        nulls.EarthIntersects.Should().BeNull();
        nulls.EarthContains.Should().BeNull();
        nulls.EarthWithin.Should().BeNull();
    }
}
