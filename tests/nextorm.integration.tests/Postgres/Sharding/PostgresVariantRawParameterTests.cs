using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

/// <summary>
/// Issue #649: a parameterized <see cref="VariantTemporaryBatch.Raw(string, IReadOnlyList{ProcedureParameter})"/>
/// step runs between <c>Create</c> and <c>Read</c> in a PostgreSQL variant batch, binding each
/// variant's own value by name in the one native batch.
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
        const string table = "work";
        var declarations = 0;

        var result = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
        {
            declarations++;
            var seed = batch.Variant.Key == "3" ? 303 : 505;
            batch.Create(table, batch.From<Raw649Seed>().Where(row => row.Value == seed).Select(row => row));
            // Disjoint names per variant: both variants share one physical batch (one connection),
            // so each configure call binds its own name with its own variant's value.
            var name = "p" + batch.Variant.Key;
            batch.Raw($"INSERT INTO \"Raw649Audit\" (\"Value\") VALUES (@{name})", [new ProcedureParameter(name, seed + 10)]);
            batch.Read<Raw649Seed, int>(table, row => row.Value);
            batch.Drop(table);
        });

        declarations.Should().Be(2);
        result.Read<int>().Should().Equal(303);
        result.Read<int>().Should().Equal(505);
        connection.ProcessID.Should().Be(process);
        setup.CommandText = """SELECT string_agg("Value"::text, ',') FROM "Raw649Audit" """;
        setup.ExecuteScalar().Should().Be("313,515");
    }

    private sealed class Raw649Seed
    {
        public int Value { get; set; }
    }
}
