using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresTemporalRandomLiveTests
{
    [Fact]
    public void TemporalRandomReturnsTypedValuesWithinInclusiveBounds()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 19 endpoint.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Assert.SkipUnless(connection.PostgreSqlVersion.Major == 19, "Requires PostgreSQL 19.");
        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = "CREATE TEMP TABLE pg19_temporal_random_probe (id integer); INSERT INTO pg19_temporal_random_probe VALUES (1);";
            setup.ExecuteNonQuery();
        }

        using var context = new Pg19Context(connection);
        var date = new DateOnly(2026, 1, 2);
        var timestamp = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Unspecified);
        var instant = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var dateMax = date.AddDays(5);
        var timestampMax = timestamp.AddMinutes(2);
        var instantMax = instant.AddMinutes(2);
        var row = context.From<ProbeRow>().Select(_ => new
        {
            Date = SqlFunctions.Postgres.random(date, dateMax),
            Timestamp = SqlFunctions.Postgres.random(timestamp, timestampMax),
            Instant = SqlFunctions.Postgres.random(instant, instantMax),
            ExactDate = SqlFunctions.Postgres.random(date, date),
            ExactTimestamp = SqlFunctions.Postgres.random(timestamp, timestamp),
            ExactInstant = SqlFunctions.Postgres.random(instant, instant),
            NullDate = SqlFunctions.Postgres.random((DateOnly?)null, date),
            NullTimestamp = SqlFunctions.Postgres.random((DateTime?)null, timestamp),
            NullInstant = SqlFunctions.Postgres.random((DateTimeOffset?)null, instant)
        }).First();

        row.Date.Should().NotBeNull();
        row.Date.GetValueOrDefault().DayNumber.Should().BeInRange(date.DayNumber, dateMax.DayNumber);
        row.Timestamp.Should().NotBeNull();
        row.Timestamp.GetValueOrDefault().Should().BeOnOrAfter(timestamp).And.BeOnOrBefore(timestampMax);
        row.Instant.Should().NotBeNull();
        row.Instant.GetValueOrDefault().Should().BeOnOrAfter(instant).And.BeOnOrBefore(instantMax);
        row.ExactDate.Should().Be(date);
        row.ExactTimestamp.Should().Be(timestamp);
        row.ExactInstant.Should().Be(instant);
        row.NullDate.Should().BeNull();
        row.NullTimestamp.Should().BeNull();
        row.NullInstant.Should().BeNull();
    }

    private sealed class Pg19Context(NpgsqlConnection connection)
        : PostgresDataContext(connection, new DataContextBuilder(), new Version(19, 0));

    [SqlTable("pg19_temporal_random_probe")]
    public sealed class ProbeRow
    {
        public int Id { get; set; }
    }
}
