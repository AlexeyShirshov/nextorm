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
        var endpoint = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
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
        var names = new List<string>();
        var result = context.ExecuteVariantBatch([new("3"), new("5")], scope =>
        {
            var seed = scope.Variant.Key == "3" ? 303 : 505;
            var source = scope.From<NestedDeferredSeed>().Where(row => row.Value == seed)
                .Select(row => new { Output = row.Value }).AsTempTable();
            names.Add(source.Name);
            var nested = context.From(source).Select(row => new { NestedOutput = row.GetInt32("Output") });
            scope.AddQuery(context.From(nested).Select(row => row.NestedOutput));
        });

        result.Read<int>().Should().Equal(303);
        result.Read<int>().Should().Equal(505);
        connection.ProcessID.Should().Be(backend);
        names.Should().HaveCount(2).And.OnlyHaveUniqueItems();
        for (var i = 0; i < names.Count; i++)
        {
            setup.CommandText = $"SELECT \"Output\" FROM pg_temp.\"{names[i]}\"";
            setup.ExecuteScalar().Should().Be(i == 0 ? 303 : 505);
        }
        setup.CommandText = """SELECT sum("Value") FROM "NestedDeferredSeed" """;
        setup.ExecuteScalar().Should().Be(808L);
        output.WriteLine("nested_results=303,505; sessions=1; separate_objects=2; seed_sum=808");
    }

    private sealed class NestedDeferredSeed
    {
        public int Value { get; set; }
    }
}
