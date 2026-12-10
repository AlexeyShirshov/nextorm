using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresCrcBigintLiveTests
{
    [Fact]
    public void Checksums_OnPg18_PreserveTheFullNumericValue()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 18 endpoint.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Assert.SkipUnless(connection.PostgreSqlVersion.Major >= 18, "Requires PostgreSQL 18 or later.");
        using var context = new Pg18CrcContext(connection);
        var bytes = "123456789"u8.ToArray();
        byte[]? nullBytes = null;

        var result = context.FromSql("select 1 as id")
            .Select(_ => new
            {
                Crc32 = SqlFunctions.Postgres.crc32_bigint(bytes),
                Crc32C = SqlFunctions.Postgres.crc32c_bigint(bytes),
                Null32 = SqlFunctions.Postgres.crc32_bigint(nullBytes),
                Null32C = SqlFunctions.Postgres.crc32c_bigint(nullBytes)
            }).First();

        result.Crc32.Should().Be(3_421_780_262L);
        result.Crc32C.Should().Be(3_808_858_755L);
        result.Null32.Should().BeNull();
        result.Null32C.Should().BeNull();
    }

    [Fact]
    public void Checksums_WithPg17Dialect_AreRefusedWithoutConnecting()
    {
        using var connection = new NpgsqlConnection();
        using var context = new Pg17CrcContext(connection);
        var source = context.FromSql("select 1 as id");
        var bytes = "123456789"u8.ToArray();
        var crc32 = () => source.Select(_ => new { Value = SqlFunctions.Postgres.crc32_bigint(bytes) }).First();
        var crc32c = () => source.Select(_ => new { Value = SqlFunctions.Postgres.crc32c_bigint(bytes) }).First();

        crc32.Should().Throw<NotSupportedException>().WithMessage("*crc32*explicit PostgreSQL 18*");
        crc32c.Should().Throw<NotSupportedException>().WithMessage("*crc32c*explicit PostgreSQL 18*");
    }

    private sealed class Pg18CrcContext(NpgsqlConnection connection)
        : PostgresDataContext(connection, new DataContextBuilder(), new Version(18, 0));

    private sealed class Pg17CrcContext(NpgsqlConnection connection)
        : PostgresDataContext(connection, new DataContextBuilder(), new Version(17, 0));
}
