using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

/// <summary>
/// A parameterized <see cref="BatchBuilder.Raw(string, IReadOnlyList{ProcedureParameter})"/>
/// step runs between the temp-table creation and its read in a scoped batch, binding the
/// declared value by name in the one native batch for every variant.
/// </summary>
public sealed class PostgresVariantRawParameterTests
{
    [Fact]
    public void ParameterizedRawBetweenCreateAndRead_KeepsPerVariantValuesInOneNativeBatch()
    {
        var endpoint = PostgresContainer.ConnectionString;
        using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(endpoint) { Pooling = false }.ConnectionString);
        connection.Open();
        var process = connection.ProcessID;
        using var setup = connection.CreateCommand();
        setup.CommandText = """
            CREATE TEMP TABLE "Raw649Seed" ("Value" integer);
            INSERT INTO "Raw649Seed" VALUES (303), (505);
            CREATE TEMP TABLE "Raw649Audit" ("Value" integer);
            """;
        setup.ExecuteNonQuery();
        using var context = new PostgresDataContext(connection, new DataContextBuilder().UseQuotedIdentifiers(true));

        var result = context.CreateBatchBuilder()
            .CreateTempTable("work", context.From<Raw649Seed>().Select(row => row))
            .Raw("INSERT INTO \"Raw649Audit\" (\"Value\") VALUES (@p)", [new ProcedureParameter("p", 42)])
            .AddQuery(context.From("work").Select(t => t.GetInt32("Value")))
            .Raw("DROP TABLE IF EXISTS \"work\"")
            .AcrossBuckets([new("3"), new("5")])
            .Execute();

        result.Read<int>().Should().Equal(303, 505);
        result.Read<int>().Should().Equal(303, 505);
        connection.ProcessID.Should().Be(process);
        setup.CommandText = """SELECT string_agg("Value"::text, ',') FROM "Raw649Audit" """;
        setup.ExecuteScalar().Should().Be("42,42");
    }

    private sealed class Raw649Seed
    {
        public int Value { get; set; }
    }
}
