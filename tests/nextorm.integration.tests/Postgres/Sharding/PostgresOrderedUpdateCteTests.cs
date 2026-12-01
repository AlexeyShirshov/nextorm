using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

public sealed class PostgresOrderedUpdateCteTests(ITestOutputHelper output)
{
    [Fact]
    public void VariantBatchReturnsAndUpdatesOnlyTheRequestedRows()
    {
        using var connection = Open();
        using var context = new PostgresDataContext(connection, new DataContextBuilder().UseQuotedIdentifiers(true));
        var backend = connection.ProcessID;
        var batch = context.ExecuteVariantBatch([new("3"), new("5")], scope =>
        {
            var key = scope.Variant.Key == "3" ? 3 : 5;
            scope.AddQuery(ReadUpdated(context, scope.From<CteTarget>(), scope.From<CteDelta>(), key));
        });

        batch.Read<int>().Should().Equal(313);
        batch.Read<int>().Should().Equal(525);
        ReadEffects(connection).Should().Be("313,525,17");
        connection.ProcessID.Should().Be(backend);
        output.WriteLine("variant_results=313,525; effects=313,525,17; same_pid=True");
    }

    [Fact]
    public void OrdinaryUpdateCteDoesNotFanOut()
    {
        using var connection = Open();
        using var context = new PostgresDataContext(connection, new DataContextBuilder().UseQuotedIdentifiers(true));
        var backend = connection.ProcessID;
        var rows = ReadUpdated(context, context.From<CteTarget>(), context.From<CteDelta>(), 3).ToList();

        rows.Should().Equal(313);
        ReadEffects(connection).Should().Be("313,505,17");
        connection.ProcessID.Should().Be(backend);
        output.WriteLine("ordinary_results=313; effects=313,505,17; same_pid=True");
    }

    private static QueryCommand<int> ReadUpdated(PostgresDataContext context, EntityBuilder<CteTarget> target,
        EntityBuilder<CteDelta> delta, int key)
    {
        var update = target.Join(delta, (left, right) => left.Id == right.Id)
            .CreateUpdateJoinBuilder()
            .Where(row => row.Item1.Id == key)
            .Set(row => row.Item1.Value, row => row.Item1.Value + row.Item2.Amount)
            .Returning(row => new { row.Item1.Id, row.Item1.Value });
        return context.With("updated", update).From("updated").Select(row => row.Value);
    }

    private static NpgsqlConnection Open()
    {
        var endpoint = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
        var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(endpoint) { Pooling = false }.ConnectionString);
        try
        {
            connection.Open();
            connection.PostgreSqlVersion.Major.Should().BeGreaterThanOrEqualTo(17);
            using var setup = connection.CreateCommand();
            setup.CommandText = """
                CREATE TEMP TABLE "CteTarget" ("Id" integer primary key, "Value" integer);
                CREATE TEMP TABLE "CteDelta" ("Id" integer primary key, "Amount" integer);
                INSERT INTO "CteTarget" VALUES (3,303), (5,505), (9,17);
                INSERT INTO "CteDelta" VALUES (3,10), (5,20);
                """;
            setup.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static string? ReadEffects(NpgsqlConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """SELECT string_agg("Value"::text, ',' ORDER BY "Id") FROM "CteTarget" """;
        return (string?)command.ExecuteScalar();
    }

    private sealed class CteTarget
    {
        public int Id { get; set; }
        public int Value { get; set; }
    }

    private sealed class CteDelta
    {
        public int Id { get; set; }
        public int Amount { get; set; }
    }
}
