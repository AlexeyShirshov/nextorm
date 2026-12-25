using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresTidAccessorsLiveTests
{
    [Fact]
    public void ReadsBlockAndOffsetFromBoundTupleIdentifiers()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 19 endpoint.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Assert.SkipUnless(connection.PostgreSqlVersion.Major == 19, "Requires PostgreSQL 19.");
        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = "CREATE TEMP TABLE pg19_tid_probe (id integer); INSERT INTO pg19_tid_probe VALUES (1);";
            setup.ExecuteNonQuery();
        }

        using var context = new Pg19Context(connection);
        var supplied = new PgTid(42, 7);
        var boundary = new PgTid(uint.MaxValue, ushort.MaxValue);
        PgTid? missing = null;
        var row = context.From<ProbeRow>().Select(_ => new
        {
            Block = SqlFunctions.Postgres.tid_block(supplied),
            Offset = SqlFunctions.Postgres.tid_offset(supplied),
            BoundaryBlock = SqlFunctions.Postgres.tid_block(boundary),
            BoundaryOffset = SqlFunctions.Postgres.tid_offset(boundary),
            NullBlock = SqlFunctions.Postgres.tid_block(missing),
            NullOffset = SqlFunctions.Postgres.tid_offset(missing)
        }).First();

        row.Block.Should().Be(42L);
        row.Offset.Should().Be(7);
        row.BoundaryBlock.Should().Be((long)uint.MaxValue);
        row.BoundaryOffset.Should().Be((int)ushort.MaxValue);
        row.NullBlock.Should().BeNull();
        row.NullOffset.Should().BeNull();
    }

    [Fact]
    public void RefusesOnPre19Dialect()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL endpoint.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Assert.SkipUnless(connection.PostgreSqlVersion.Major == 17, "Requires PostgreSQL 17.");
        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = "CREATE TEMP TABLE pg17_tid_probe (id integer); INSERT INTO pg17_tid_probe VALUES (1);";
            setup.ExecuteNonQuery();
        }

        using var context = new PostgresDataContext(connection, new DataContextBuilder());
        var act = () => context.From<ProbeRow>().Select(_ => SqlFunctions.Postgres.tid_block(new PgTid(3, 4))).ToList();

        FluentActions.Invoking(act).Should().Throw<NotSupportedException>()
            .WithMessage("*TID accessors require a PostgreSQL dialect configured for version 19*");
    }

    private sealed class Pg19Context(NpgsqlConnection connection)
        : PostgresDataContext(connection, new DataContextBuilder(), new Version(19, 0));

    [SqlTable("pg19_tid_probe")]
    public sealed class ProbeRow
    {
        public int Id { get; set; }
    }
}
