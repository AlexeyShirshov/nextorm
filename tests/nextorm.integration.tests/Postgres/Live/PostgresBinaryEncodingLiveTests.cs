using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresBinaryEncodingLiveTests
{
    [Theory]
    [InlineData("base64url", "-_8", "-_8")]
    [InlineData("base32hex", "VFVG====", "vfvg")]
    public void ExistingFormatArgumentSupportsPostgres19Encodings(string format, string expected, string encodedInput)
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 19 endpoint.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Assert.SkipUnless(connection.PostgreSqlVersion.Major == 19, "Requires PostgreSQL 19.");
        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = """
                CREATE TEMP TABLE pg19_binary_encoding_row (payload bytea NOT NULL);
                INSERT INTO pg19_binary_encoding_row VALUES (decode('fbff', 'hex'));
                """;
            setup.ExecuteNonQuery();
        }

        using var context = new PostgresDataContext(connection, new DataContextBuilder());
        var result = context.From<EncodingRow>().Select(row => new
        {
            Encoded = SqlFunctions.Postgres.encode(row.Payload, format),
            Decoded = SqlFunctions.Postgres.decode(encodedInput, format)
        }).First();

        result.Encoded.Should().Be(expected);
        result.Decoded.Should().Equal(new byte[] { 0xfb, 0xff });
    }

    [SqlTable("pg19_binary_encoding_row")]
    public sealed class EncodingRow
    {
        public byte[] Payload { get; set; } = [];
    }
}
