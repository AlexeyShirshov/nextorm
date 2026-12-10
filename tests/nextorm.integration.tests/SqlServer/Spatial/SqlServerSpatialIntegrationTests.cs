using System.ComponentModel.DataAnnotations;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using NetTopologySuite.Geometries;
using NextORM.Core;
using NextORM.SqlServer;

namespace NextORM.Integration.Tests;

[Collection("SqlServer")]
public sealed class SqlServerSpatialIntegrationTests : ProviderTestSuite
{
    protected override ITestProvider Provider => SqlServerTestProvider.Instance;

    [SqlTable("#issue446_spatial")]
    public sealed class Row
    {
        [Key]
        public int Id { get; set; }
        public SqlServerGeometry? Planar { get; set; }
        public SqlServerGeography? Earth { get; set; }
    }

    private sealed class SpatialTestContext(SqlConnection connection)
        : SqlServerDataContext(new Version(17, 0), connection)
    {
    }

    [Fact]
    public void SpatialRoundTripAndNativeQueriesPreservePolygonShellHoleAndSrid()
    {
        using var connection = new SqlConnection(SqlServerContainer.ConnectionString);
        connection.Open();
        using var setup = connection.CreateCommand();
        setup.CommandText = """
            create table #issue446_spatial (Id int not null primary key, Planar geometry null, Earth geography null);
            insert into #issue446_spatial values(1, geometry::STGeomFromText('POLYGON ((0 0,4 0,4 4,0 4,0 0),(1 1,1 2,2 2,2 1,1 1))', 0),
                geography::STGeomFromText('POLYGON ((0 0,4 0,4 4,0 4,0 0),(1 1,1 2,2 2,2 1,1 1))', 4326));
            """;
        setup.ExecuteNonQuery();
        using var context = new SpatialTestContext(connection);
        var original = context.From<Row>().Where(row => row.Id == 1).First();
        var materialized = original.Earth!.ToGeometry().Should().BeOfType<Polygon>().Subject;
        materialized.NumInteriorRings.Should().Be(1);
        materialized.SRID.Should().Be(4326);
        var converted = new SqlServerGeography(materialized);
        var planar = new SqlServerGeometry(original.Planar!.ToGeometry());
        var point = new SqlServerGeography(new Point(3, 3) { SRID = 4326 });
        var planarPoint = new SqlServerGeometry(new Point(3, 3) { SRID = 0 });
        context.CreateInsertBuilder<Row>().Values([
            new Row { Id = 2, Planar = planar, Earth = converted },
            new Row { Id = 3, Planar = planarPoint, Earth = point },
            new Row { Id = 4 }
        ]).Insert();

        var selected = context.From<Row>().Where(row => row.Earth.Contains(point) == true && row.Planar.Intersects(planarPoint) == true)
            .OrderBy(row => row.Earth.Distance(point)).ThenBy(row => row.Id)
            .Select(row => new { row.Id, Distance = row.Earth.Distance(point), Within = row.Planar.Within(planar) }).ToList();
        selected.Select(row => row.Id).Should().Equal(1, 2, 3);
        selected.Should().OnlyContain(row => row.Distance == 0 && row.Within == true);
        var mismatch = new SqlServerGeometry(new Point(3, 3) { SRID = 4326 });
        context.From<Row>().Where(row => row.Id == 2).Select(row => row.Planar.Distance(mismatch)).First().Should().BeNull();
        var nullRow = context.From<Row>().Where(row => row.Id == 4).First();
        nullRow.Planar.Should().BeNull();
        nullRow.Earth.Should().BeNull();

        using var compare = connection.CreateCommand();
        compare.CommandText = """
            select TYPE_NAME(c.user_type_id), b.Earth.STSrid, a.Earth.STArea(), b.Earth.STArea(), a.Earth.STEquals(b.Earth)
            from #issue446_spatial a cross join #issue446_spatial b
            join tempdb.sys.columns c on c.object_id = object_id('tempdb..#issue446_spatial') and c.name = 'Earth'
            where a.Id = 1 and b.Id = 2;
            """;
        using var comparison = compare.ExecuteReader();
        comparison.Read().Should().BeTrue();
        comparison.GetString(0).Should().Be("geography");
        comparison.GetInt32(1).Should().Be(4326);
        comparison.GetDouble(3).Should().BeApproximately(comparison.GetDouble(2), 1);
        comparison.GetBoolean(4).Should().BeTrue();
    }
}
