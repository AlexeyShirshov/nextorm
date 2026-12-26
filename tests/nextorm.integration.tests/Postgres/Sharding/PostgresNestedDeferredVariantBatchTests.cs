using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

public sealed class PostgresNestedDeferredVariantBatchTests(ITestOutputHelper output)
{
    [Fact]
    public void NestedDeferredReadKeepsItsVariantSource()
    {
        var endpoint = PostgresContainer.ConnectionString;
        var settings = new NpgsqlConnectionStringBuilder(endpoint) { Pooling = false };
        using var connection = new NpgsqlConnection(settings.ConnectionString);
        connection.Open();
        connection.PostgreSqlVersion.Major.Should().BeGreaterThanOrEqualTo(17);
        var backend = connection.ProcessID;
        using var setup = connection.CreateCommand();
        setup.CommandText = """
            CREATE TEMP TABLE "NestedDeferredSeed" ("Value" integer);
            INSERT INTO "NestedDeferredSeed" VALUES (303), (505);
            """;
        setup.ExecuteNonQuery();
        using var context = new PostgresDataContext(connection, new DataContextBuilder().UseQuotedIdentifiers(true));

        // Unified form: one deferred source, read through a derived select for every variant.
        var source = context.From<NestedDeferredSeed>().Where(row => row.Value > 0)
            .Select(row => new { Output = row.Value }).AsTempTable();
        var nested = context.From(source).Select(row => new { NestedOutput = row.GetInt32("Output") });
        var result = context.CreateBatchBuilder()
            .AddQuery(context.From(nested).Select(row => row.NestedOutput))
            .AcrossBuckets([new("3"), new("5")])
            .Execute();

        result.Read<int>().Should().Equal(303, 505);
        result.Read<int>().Should().Equal(303, 505);
        connection.ProcessID.Should().Be(backend);
        setup.CommandText = $"SELECT string_agg(\"Output\"::text, ',' ORDER BY \"Output\") FROM pg_temp.\"{source.Name}\"";
        setup.ExecuteScalar().Should().Be("303,505");
        setup.CommandText = """SELECT sum("Value") FROM "NestedDeferredSeed" """;
        setup.ExecuteScalar().Should().Be(808L);
        output.WriteLine("nested_results=303,505,303,505; sessions=1; sequential_copies=2");
    }

    private sealed class NestedDeferredSeed
    {
        public int Value { get; set; }
    }
}
