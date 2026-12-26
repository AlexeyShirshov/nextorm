using System.Data.Common;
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
        var schema = $"s655_{Guid.NewGuid():N}";
        var settings = new NpgsqlConnectionStringBuilder(endpoint) { SearchPath = schema, Pooling = false };
        using var setup = new NpgsqlConnection(endpoint);
        setup.Open();
        setup.PostgreSqlVersion.Major.Should().BeGreaterThanOrEqualTo(17);
        Execute(setup, $"""CREATE SCHEMA "{schema}" """);
        try
        {
            Execute(setup, $"""
                CREATE TABLE "{schema}".follow_target_3 (tenant text, id integer, value integer);
                CREATE TABLE "{schema}".follow_target_5 (tenant text, id integer, value integer);
                INSERT INTO "{schema}".follow_target_3 VALUES ('three', 3, 303), ('three', 7, 35);
                INSERT INTO "{schema}".follow_target_5 VALUES ('five', 5, 505), ('five', 8, 53);
                CREATE TABLE "{schema}".follow_delta_3 (tenant text, id integer, amount integer);
                CREATE TABLE "{schema}".follow_delta_5 (tenant text, id integer, amount integer);
                INSERT INTO "{schema}".follow_delta_3 VALUES ('three', 3, 10);
                INSERT INTO "{schema}".follow_delta_5 VALUES ('five', 5, 20);
                """);
            var sourceBuilder = new NpgsqlDataSourceBuilder(settings.ConnectionString);
            using var source = sourceBuilder.Build();
            var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
            topology.AddShard("one", settings.ConnectionString);
            var builder = new DataContextBuilder().UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", settings.ConnectionString));
            using var context = new ObservedContext(builder, source);
            RegisterMappings(context);

            var update = context.From<RoutedFollowUpTarget>(new MappingVariant("3"))
                .Join(context.From<RoutedFollowUpDelta>(new MappingVariant("3")), (target, delta) => target.Id == delta.Id)
                .CreateUpdateJoinBuilder()
                .Set(row => row.Item1.Value, row => row.Item1.Value + row.Item2.Amount)
                .Returning(row => new { row.Item1.Id, row.Item1.Value });
            var result = context.CreateBatchBuilder()
                .AddQuery(context.With("updated", update).From("updated").Select(row => row.Value))
                .AddQuery(context.From<RoutedFollowUpTarget>(new MappingVariant("3")).Where(row => row.Value < 100).Select(row => row.Value))
                .AcrossBuckets([new("3"), new("5")])
                .Execute();

            result.ResultSetCount.Should().Be(4);
            foreach (var value in new[] { 313, 35, 525, 53 })
                result.Read<int>().Should().Equal(value);
            using var sql = setup.CreateCommand();
            sql.CommandText = $"SELECT string_agg(value::text, ',' ORDER BY id) FROM \"{schema}\".follow_target_3";
            sql.ExecuteScalar().Should().Be("313,35");
            sql.CommandText = $"SELECT string_agg(value::text, ',' ORDER BY id) FROM \"{schema}\".follow_target_5";
            sql.ExecuteScalar().Should().Be("525,53");
            output.WriteLine($"two_step_results=313,35,525,53; schema={schema}");
        }
        finally
        {
            Execute(setup, $"""DROP SCHEMA "{schema}" CASCADE""");
        }
    }

    [Fact]
    public void NonScopedFollowUpRead_RefusesInVariantBatch()
    {
        var endpoint = PostgresContainer.ConnectionString;
        var settings = new NpgsqlConnectionStringBuilder(endpoint) { Pooling = false };
        using var connection = new NpgsqlConnection(settings.ConnectionString);
        connection.Open();
        using var sql = connection.CreateCommand();
        sql.CommandText = """
            CREATE TEMP TABLE "FollowUpTarget" ("Id" integer primary key, "Value" integer);
            CREATE TEMP TABLE "FollowUpDelta" ("Id" integer primary key, "Amount" integer);
            INSERT INTO "FollowUpTarget" VALUES (3,303), (7,35);
            INSERT INTO "FollowUpDelta" VALUES (3,10);
            """;
        sql.ExecuteNonQuery();
        using var context = new PostgresDataContext(connection, new DataContextBuilder().UseQuotedIdentifiers(true));

        QueryCommand<int> UpdatedRead()
        {
            var update = context.From<FollowUpTarget>(new MappingVariant("3"))
                .Join(context.From<FollowUpDelta>(new MappingVariant("3")), (target, delta) => target.Id == delta.Id)
                .CreateUpdateJoinBuilder()
                .Where(row => row.Item1.Id == 3)
                .Set(row => row.Item1.Value, row => row.Item1.Value + row.Item2.Amount)
                .Returning(row => new { row.Item1.Id, row.Item1.Value });
            return context.With("updated", update).From("updated").Select(row => row.Value);
        }

        FluentActions.Invoking(() => context.CreateBatchBuilder()
                .AddQuery(UpdatedRead())
                .AddQuery(context.From<FollowUpTarget>(new MappingVariant("3"))
                    .Join(context.From<FollowUpDelta>(new MappingVariant("3")), (target, delta) => target.Id == delta.Id)
                    .Where(row => row.Item1.Id == 7)
                    .Select(row => row.Item1.Value))
                .AcrossBuckets([new("3")])
                .Execute())
            .Should().Throw<NotSupportedException>().WithMessage("*scoped table read*");

        FluentActions.Invoking(() => context.CreateBatchBuilder()
                .AddQuery(UpdatedRead())
                .AddQuery(context.With("again",
                        context.From<FollowUpTarget>(new MappingVariant("3")).Select(row => row))
                    .From("again").Select(row => row["Value"].AsInt))
                .AcrossBuckets([new("3")])
                .Execute())
            .Should().Throw<NotSupportedException>().WithMessage("*scoped table read*");
    }

    private static void RegisterMappings(DataContext context)
    {
        _ = context.From<RoutedFollowUpTarget>(mapping =>
        {
            mapping.Table("follow_target");
            mapping.Property(row => row.Tenant).HasColumnName("tenant");
            mapping.Property(row => row.Id).HasColumnName("id");
            mapping.Property(row => row.Value).HasColumnName("value");
        });
        _ = context.From<RoutedFollowUpDelta>(mapping =>
        {
            mapping.Table("follow_delta");
            mapping.Property(row => row.Tenant).HasColumnName("tenant");
            mapping.Property(row => row.Id).HasColumnName("id");
            mapping.Property(row => row.Amount).HasColumnName("amount");
        });
    }

    private static void Execute(NpgsqlConnection connection, string sql)
    {
        using var command = new NpgsqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }

    private sealed class ObservedContext(DataContextBuilder builder, NpgsqlDataSource source) : PostgresDataContext(builder)
    {
        protected override DbConnection CreateDbConnection(string? connectionString) => source.CreateConnection();
    }

    [ShardKey(nameof(Tenant))]
    private sealed class FollowUpTarget
    {
        public string Tenant { get; set; } = string.Empty;
        public int Id { get; set; }
        public int Value { get; set; }
    }

    [ShardKey(nameof(Tenant))]
    private sealed class FollowUpDelta
    {
        public string Tenant { get; set; } = string.Empty;
        public int Id { get; set; }
        public int Amount { get; set; }
    }

    [ShardKey(nameof(Tenant))]
    private sealed class RoutedFollowUpTarget
    {
        public string Tenant { get; set; } = string.Empty;
        public int Id { get; set; }
        public int Value { get; set; }
    }

    [ShardKey(nameof(Tenant))]
    private sealed class RoutedFollowUpDelta
    {
        public string Tenant { get; set; } = string.Empty;
        public int Id { get; set; }
        public int Amount { get; set; }
    }
}
