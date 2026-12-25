using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

public sealed class PostgresOrderedUpdateCteFollowUpTests(ITestOutputHelper output)
{
    [Fact]
    public void UpdateCteAndScopedReadReturnResultsInVariantAndStepOrder()
    {
        var endpoint = PostgresContainer.ConnectionString;
        var settings = new NpgsqlConnectionStringBuilder(endpoint) { Pooling = false };
        using var connection = new NpgsqlConnection(settings.ConnectionString);
        connection.Open();
        connection.PostgreSqlVersion.Major.Should().BeGreaterThanOrEqualTo(17);
        using var sql = connection.CreateCommand();
        sql.CommandText = """
            CREATE TEMP TABLE "FollowUpTarget" ("Id" integer primary key, "Value" integer);
            CREATE TEMP TABLE "FollowUpDelta" ("Id" integer primary key, "Amount" integer);
            INSERT INTO "FollowUpTarget" VALUES (3,303), (5,505), (7,35), (8,53), (9,17);
            INSERT INTO "FollowUpDelta" VALUES (3,10), (5,20);
            """;
        sql.ExecuteNonQuery();
        var backend = connection.ProcessID;
        using var context = new PostgresDataContext(connection, new DataContextBuilder().UseQuotedIdentifiers(true));
        var result = context.ExecuteVariantBatch([new("3"), new("5")], scope =>
        {
            var first = scope.Variant.Key == "3";
            var mutationKey = first ? 3 : 5;
            var readKey = first ? 7 : 8;
            var update = scope.From<FollowUpTarget>()
                .Join(scope.From<FollowUpDelta>(), (target, delta) => target.Id == delta.Id)
                .CreateUpdateJoinBuilder()
                .Where(row => row.Item1.Id == mutationKey)
                .Set(row => row.Item1.Value, row => row.Item1.Value + row.Item2.Amount)
                .Returning(row => new { row.Item1.Id, row.Item1.Value });
            scope.AddQuery(context.With("updated", update).From("updated").Select(row => row.Value));
            scope.AddQuery(scope.From<FollowUpTarget>().Where(row => row.Id == readKey).Select(row => row.Value));
        });

        result.ResultSetCount.Should().Be(4);
        foreach (var value in new[] { 313, 35, 525, 53 })
            result.Read<int>().Should().Equal(value);
        connection.ProcessID.Should().Be(backend);
        sql.CommandText = """SELECT string_agg("Value"::text, ',' ORDER BY "Id") FROM "FollowUpTarget" """;
        sql.ExecuteScalar().Should().Be("313,525,35,53,17");
        output.WriteLine("two_step_results=313,35,525,53; effects=313,525,35,53,17; same_pid=True");
    }

    [Fact]
    public void NonScopedFollowUpRead_RefusesInVariantBatch()
    {
        var endpoint = PostgresContainer.ConnectionString;
        var settings = new NpgsqlConnectionStringBuilder(endpoint) { Pooling = false };
        using var connection = new NpgsqlConnection(settings.ConnectionString);
        connection.Open();
        connection.PostgreSqlVersion.Major.Should().BeGreaterThanOrEqualTo(17);
        using var sql = connection.CreateCommand();
        sql.CommandText = """
            CREATE TEMP TABLE "FollowUpTarget" ("Id" integer primary key, "Value" integer);
            CREATE TEMP TABLE "FollowUpDelta" ("Id" integer primary key, "Amount" integer);
            INSERT INTO "FollowUpTarget" VALUES (3,303), (7,35);
            INSERT INTO "FollowUpDelta" VALUES (3,10);
            """;
        sql.ExecuteNonQuery();
        using var context = new PostgresDataContext(connection, new DataContextBuilder().UseQuotedIdentifiers(true));

        QueryCommand<int> UpdatedRead(VariantTemporaryBatch scope)
        {
            var update = scope.From<FollowUpTarget>()
                .Join(scope.From<FollowUpDelta>(), (target, delta) => target.Id == delta.Id)
                .CreateUpdateJoinBuilder()
                .Where(row => row.Item1.Id == 3)
                .Set(row => row.Item1.Value, row => row.Item1.Value + row.Item2.Amount)
                .Returning(row => new { row.Item1.Id, row.Item1.Value });
            return context.With("updated", update).From("updated").Select(row => row.Value);
        }

        FluentActions.Invoking(() => context.ExecuteVariantBatch([new("3")], scope =>
            {
                scope.AddQuery(UpdatedRead(scope));
                scope.AddQuery(scope.From<FollowUpTarget>()
                    .Join(scope.From<FollowUpDelta>(), (target, delta) => target.Id == delta.Id)
                    .Where(row => row.Item1.Id == 7)
                    .Select(row => row.Item1.Value));
            }))
            .Should().Throw<NotSupportedException>().WithMessage("*scoped table read*");

        FluentActions.Invoking(() => context.ExecuteVariantBatch([new("3")], scope =>
            {
                scope.AddQuery(UpdatedRead(scope));
                scope.AddQuery(context.With("again",
                        scope.From<FollowUpTarget>().Select(row => row))
                    .From("again").Select(row => row["Value"].AsInt));
            }))
            .Should().Throw<NotSupportedException>().WithMessage("*scoped table read*");
    }

    private sealed class FollowUpTarget
    {
        public int Id { get; set; }
        public int Value { get; set; }
    }

    private sealed class FollowUpDelta
    {
        public int Id { get; set; }
        public int Amount { get; set; }
    }
}
