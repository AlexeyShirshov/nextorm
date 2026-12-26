using System.Data.Common;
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
                CREATE TABLE "{schema}".cte_target_3 (tenant text, id integer, value integer);
                CREATE TABLE "{schema}".cte_target_5 (tenant text, id integer, value integer);
                INSERT INTO "{schema}".cte_target_3 VALUES ('three', 3, 303);
                INSERT INTO "{schema}".cte_target_5 VALUES ('five', 5, 505);
                CREATE TABLE "{schema}".cte_delta_3 (tenant text, id integer, amount integer);
                CREATE TABLE "{schema}".cte_delta_5 (tenant text, id integer, amount integer);
                INSERT INTO "{schema}".cte_delta_3 VALUES ('three', 3, 10);
                INSERT INTO "{schema}".cte_delta_5 VALUES ('five', 5, 20);
                """);
            var sourceBuilder = new NpgsqlDataSourceBuilder(settings.ConnectionString);
            using var source = sourceBuilder.Build();
            var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
            topology.AddShard("one", settings.ConnectionString);
            var builder = new DataContextBuilder().UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", settings.ConnectionString));
            using var context = new ObservedContext(builder, source);
            RegisterMappings(context);

            var update = context.From<RoutedCteTarget>(new MappingVariant("3"))
                .Join(context.From<RoutedCteDelta>(new MappingVariant("3")), (target, delta) => target.Id == delta.Id)
                .CreateUpdateJoinBuilder()
                .Set(row => row.Item1.Value, row => row.Item1.Value + row.Item2.Amount)
                .Returning(row => new { row.Item1.Id, row.Item1.Value });
            var batch = context.CreateBatchBuilder()
                .AddQuery(context.With("updated", update).From("updated").Select(row => row.Value))
                .AcrossBuckets([new("3"), new("5")])
                .Execute();

            batch.Read<int>().Should().Equal(313);
            batch.Read<int>().Should().Equal(525);
            using var sql = setup.CreateCommand();
            sql.CommandText = $"SELECT value FROM \"{schema}\".cte_target_3";
            sql.ExecuteScalar().Should().Be(313);
            sql.CommandText = $"SELECT value FROM \"{schema}\".cte_target_5";
            sql.ExecuteScalar().Should().Be(525);
            output.WriteLine($"variant_results=313,525; effects=313,525; schema={schema}");
        }
        finally
        {
            Execute(setup, $"""DROP SCHEMA "{schema}" CASCADE""");
        }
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

    private static void RegisterMappings(DataContext context)
    {
        _ = context.From<RoutedCteTarget>(mapping =>
        {
            mapping.Table("cte_target");
            mapping.Property(row => row.Tenant).HasColumnName("tenant");
            mapping.Property(row => row.Id).HasColumnName("id");
            mapping.Property(row => row.Value).HasColumnName("value");
        });
        _ = context.From<RoutedCteDelta>(mapping =>
        {
            mapping.Table("cte_delta");
            mapping.Property(row => row.Tenant).HasColumnName("tenant");
            mapping.Property(row => row.Id).HasColumnName("id");
            mapping.Property(row => row.Amount).HasColumnName("amount");
        });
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

    private static void Execute(NpgsqlConnection connection, string sql)
    {
        using var command = new NpgsqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }

    private static NpgsqlConnection Open()
    {
        var endpoint = PostgresContainer.ConnectionString;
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

    private sealed class ObservedContext(DataContextBuilder builder, NpgsqlDataSource source) : PostgresDataContext(builder)
    {
        protected override DbConnection CreateDbConnection(string? connectionString) => source.CreateConnection();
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

    [ShardKey(nameof(Tenant))]
    private sealed class RoutedCteTarget
    {
        public string Tenant { get; set; } = string.Empty;
        public int Id { get; set; }
        public int Value { get; set; }
    }

    [ShardKey(nameof(Tenant))]
    private sealed class RoutedCteDelta
    {
        public string Tenant { get; set; } = string.Empty;
        public int Id { get; set; }
        public int Amount { get; set; }
    }
}
