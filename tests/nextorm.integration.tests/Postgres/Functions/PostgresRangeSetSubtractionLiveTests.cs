using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresRangeSetSubtractionLiveTests
{
    [Fact]
    public void RangeSubtractionReturnsPiecesAsSeparateRows()
    {
        using var connection = Open();
        using var context = new Pg19Context(connection);
        var left = new Range<int>(1, 10);
        var middle = new Range<int>(4, 7);

        var split = context.From(() => SqlFunctions.Postgres.range_minus_multi(left, middle))
            .Select(row => row.Value).ToList();
        var empty = context.From(() => SqlFunctions.Postgres.range_minus_multi(left, left))
            .Select(row => row.Value).ToList();

        split.Should().Equal(new Range<int>(1, 4), new Range<int>(7, 10));
        empty.Should().BeEmpty();
    }

    [Fact]
    public void MultirangeSubtractionReturnsOneMultirangeRowOrNoRows()
    {
        using var connection = Open();
        using var context = new Pg19Context(connection);
        var left = new[] { new Range<int>(1, 10), new Range<int>(20, 30) };
        var middle = new[] { new Range<int>(4, 7) };

        var split = context.From(() => SqlFunctions.Postgres.multirange_minus_multi(left, middle))
            .Select(row => row.Value).ToList();
        var empty = context.From(() => SqlFunctions.Postgres.multirange_minus_multi(left, left))
            .Select(row => row.Value).ToList();

        split.Should().ContainSingle().Which
            .Should().Equal(new Range<int>(1, 4), new Range<int>(7, 10), new Range<int>(20, 30));
        empty.Should().BeEmpty();
    }

    private static NpgsqlConnection Open()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 19 endpoint.");
        var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        try
        {
            connection.Open();
            Assert.SkipUnless(connection.PostgreSqlVersion.Major == 19, "Requires PostgreSQL 19.");
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private sealed class Pg19Context(NpgsqlConnection connection)
        : PostgresDataContext(connection, new DataContextBuilder(), new Version(19, 0));
}
