using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

/// <summary>
/// RED/comparison probe for issue #667 (S1): Npgsql-native behavior for reading
/// a bigint column as ulong (reverse cast direction). The raw ADO.NET probe
/// characterizes the provider baseline (no native ulong reader for bigint);
/// the LINQ probe records the nextorm-over-Npgsql outcome. A failure here is
/// intended evidence (actual exception type appears in the CI failure output).
/// </summary>
[Collection("Postgres")]
public sealed class PostgresReverseCastProbeLiveTests
{
    [Fact]
    public void RawNpgsqlGetFieldValueUlongOnBigint_ThrowsInvalidCast()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, "PostgreSQL is unavailable.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = "CREATE TEMP TABLE probe667_reverse (v bigint); INSERT INTO probe667_reverse VALUES (42);";
            setup.ExecuteNonQuery();
        }

        using var read = connection.CreateCommand();
        read.CommandText = "SELECT v FROM probe667_reverse";
        using var reader = read.ExecuteReader();
        reader.Read().Should().BeTrue();

        FluentActions.Invoking(() => reader.GetFieldValue<ulong>(0))
            .Should()
            .Throw<InvalidCastException>();
    }

    [Fact]
    public void LinqReverseCastUlongOnNpgsql_ThrowsInvalidCast()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, "PostgreSQL is unavailable.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = "CREATE TEMP TABLE probe667_reverse_linq (v bigint); INSERT INTO probe667_reverse_linq VALUES (42);";
            setup.ExecuteNonQuery();
        }

        using var context = new PostgresDataSession(connection, new DataSessionBuilder());

        FluentActions.Invoking(() => context.From<Probe667Row>().Select(x => (ulong)x.V).ToList())
            .Should()
            .Throw<InvalidCastException>();
    }

    [SqlTable("probe667_reverse_linq")]
    public sealed class Probe667Row
    {
        [Column("v")]
        public long V { get; set; }
    }
}
