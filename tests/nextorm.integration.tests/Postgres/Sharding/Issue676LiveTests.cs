using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

public sealed class Issue676LiveTests
{
    [Fact]
    public void ExpressionMergeResolvesBucketAtExecution()
    {
        var endpoint = PostgresContainer.ConnectionString;
        using var setup = new NpgsqlConnection(endpoint);
        setup.Open();
        var version = setup.PostgreSqlVersion;
        version.Major.Should().BeGreaterThanOrEqualTo(16);

        var schema = $"issue676_{Guid.NewGuid():N}";
        Execute(setup, $"create schema {schema}");
        try
        {
            Execute(setup, $"""
                create table {schema}.typed_row (id integer primary key, value integer);
                create table {schema}.typed_row_3 (like {schema}.typed_row including all);
                create table {schema}.typed_row_5 (like {schema}.typed_row including all);
                insert into {schema}.typed_row_3 values (1, 30);
                insert into {schema}.typed_row_5 values (1, 50);
                """);

            var settings = new NpgsqlConnectionStringBuilder(endpoint) { SearchPath = schema, Pooling = false };
            var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
            topology.AddShard("one", settings.ConnectionString);
            var options = new DataSessionBuilder().UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", settings.ConnectionString));
            using var context = new PostgresDataSession(options);

            // Existing key: update Value from source.
            var updateBatch = context.CreateBatchBuilder();
            updateBatch.Merge(context.CreateMergeBuilder<BucketRow>().Using(new BucketRow { Id = 1, Value = 90 })
                .OnKeys().WhenMatchedUpdate((target, source) => new { source.Value }).WhenNotMatchedInsert());
            var updateResult = updateBatch.AddQuery(context.From<BucketRow>(new MappingVariant("3")).Select(row => row.Value))
                .AcrossBuckets([new("3"), new("5")]).Execute();
            updateResult.ResultSetCount.Should().Be(2);

            Read(setup, schema, "typed_row_3").Should().Be("1:90");
            Read(setup, schema, "typed_row_5").Should().Be("1:90");

            // Missing key: insert.
            var insertBatch = context.CreateBatchBuilder();
            insertBatch.Merge(context.CreateMergeBuilder<BucketRow>().Using(new BucketRow { Id = 2, Value = 77 })
                .OnKeys().WhenMatchedUpdate((target, source) => new { source.Value }).WhenNotMatchedInsert());
            var insertResult = insertBatch.AddQuery(context.From<BucketRow>(new MappingVariant("3")).Select(row => row.Value))
                .AcrossBuckets([new("3"), new("5")]).Execute();
            insertResult.ResultSetCount.Should().Be(2);

            Read(setup, schema, "typed_row_3").Should().Be("1:90,2:77");
            Read(setup, schema, "typed_row_5").Should().Be("1:90,2:77");
        }
        finally
        {
            Execute(setup, $"drop schema {schema} cascade");
        }
    }

    private static void Execute(NpgsqlConnection connection, string sql)
    {
        using var command = new NpgsqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }

    private static string Read(NpgsqlConnection connection, string schema, string table)
    {
        using var command = new NpgsqlCommand(
            $"select coalesce(string_agg(id || ':' || value, ',' order by id), '') from {schema}.{table}", connection);
        return (string)command.ExecuteScalar()!;
    }

    [Table("typed_row")]
    [ShardKey(nameof(Id))]
    private sealed class BucketRow
    {
        [Key] public int Id { get; set; }
        public int Value { get; set; }
    }
}
