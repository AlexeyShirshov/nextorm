using System.Text.Json;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresCopyJsonLiveTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ExportsTheRelationAsNativeJson(bool partitioned, bool forceArray)
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 19 endpoint.");
        var token = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        await connection.OpenAsync(token);
        Assert.SkipUnless(connection.PostgreSqlVersion.Major == 19, "Requires PostgreSQL 19.");
        await using (var seed = connection.CreateCommand())
        {
            seed.CommandText = partitioned
                ? """
                    CREATE TEMP TABLE "copy""json" (id integer, label text) PARTITION BY RANGE (id);
                    CREATE TEMP TABLE copy_json_low PARTITION OF "copy""json" FOR VALUES FROM (0) TO (10);
                    CREATE TEMP TABLE copy_json_high PARTITION OF "copy""json" FOR VALUES FROM (10) TO (20);
                    INSERT INTO "copy""json" VALUES (1, 'first'), (11, NULL);
                    """
                : """
                    CREATE TEMP TABLE "copy""json" (id integer, label text);
                    INSERT INTO "copy""json" VALUES (1, 'first'), (11, NULL);
                    """;
            await seed.ExecuteNonQueryAsync(token);
        }

        using var context = new PostgresDataContext(connection, new DataContextBuilder());
        using var destination = new StringWriter();
        await context.CopyJson("pg_temp", "copy\"json", destination, forceArray, token);

        var rows = new Dictionary<int, string?>();
        var output = destination.ToString();
        if (forceArray)
        {
            using var document = JsonDocument.Parse(output);
            foreach (var row in document.RootElement.EnumerateArray())
                ReadRow(row);
        }
        else
        {
            using var lines = new StringReader(output);
            while (lines.ReadLine() is { } line)
            {
                using var document = JsonDocument.Parse(line);
                ReadRow(document.RootElement);
            }
        }

        rows.Should().BeEquivalentTo(new Dictionary<int, string?> { [1] = "first", [11] = null });

        void ReadRow(JsonElement row) => rows.Add(row.GetProperty("id").GetInt32(), row.GetProperty("label").GetString());
    }
}
