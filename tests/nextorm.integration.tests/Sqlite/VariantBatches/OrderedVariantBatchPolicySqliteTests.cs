using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

/// <summary>
/// Unified variant batches under a configured entity-access policy, executed against a real
/// SQLite database through the sharded variant topology: with an allowing policy the batch
/// preflights, executes per variant and returns both results in order; with a denying policy
/// the preflight refuses before any variant runs and the seed rows stay intact.
/// </summary>
public sealed class OrderedVariantBatchPolicySqliteTests
{
    [Fact]
    public void AllowingPolicy_OrderedVariantBatchPreflightsAndReadsBothVariants()
    {
        var file = NewDatabase();
        try
        {
            var policy = new RecordingPolicy();
            using var context = CreateContext(file, policy);

            var result = context.CreateBatchBuilder()
                .CreateTempTable("work", context.From<PolicySeed>(new MappingVariant("3")).Select(row => row))
                .AddQuery(context.From("work").Select(t => t.GetInt32("Value")))
                .Raw("DROP TABLE IF EXISTS work")
                .AcrossBuckets([new("3"), new("5")])
                .Execute();

            result.Read<int>().Should().Equal(303);
            result.Read<int>().Should().Equal(505);
            policy.Requests.Should().Contain(r => r.EntityType == typeof(PolicySeed));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void DenyingPolicy_OrderedVariantBatchRefusesBeforeExecuting()
    {
        var file = NewDatabase();
        try
        {
            var policy = new RecordingPolicy { DeniedOperation = EntityOperation.Select };
            using var context = CreateContext(file, policy);

            var batch = context.CreateBatchBuilder()
                .CreateTempTable("work", context.From<PolicySeed>(new MappingVariant("3")).Select(row => row))
                .AddQuery(context.From("work").Select(t => t.GetInt32("Value")))
                .Raw("DROP TABLE IF EXISTS work")
                .AcrossBuckets([new("3")]);
            var act = () => batch.Execute();

            FluentActions.Invoking(act).Should().Throw<UnauthorizedAccessException>()
                .WithMessage("*Entity access denied*");
            using (var verify = new SqliteConnection($"Data Source={file};Pooling=False"))
            {
                verify.Open();
                using var command = verify.CreateCommand();
                command.CommandText = "SELECT Value FROM PolicySeed_3";
                command.ExecuteScalar().Should().Be(303L);
            }
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static string NewDatabase()
    {
        var file = Path.Combine(Path.GetTempPath(), $"nextorm-variant-policy-{Guid.NewGuid():N}.db");
        using var connection = new SqliteConnection($"Data Source={file};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE PolicySeed_3 (Tenant TEXT, Value INTEGER);
            CREATE TABLE PolicySeed_5 (Tenant TEXT, Value INTEGER);
            INSERT INTO PolicySeed_3 VALUES ('three', 303);
            INSERT INTO PolicySeed_5 VALUES ('five', 505);
            """;
        command.ExecuteNonQuery();
        return file;
    }

    private static SqliteDataContext CreateContext(string file, IEntityAccessPolicy policy)
    {
        var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
        topology.AddShard("one", $"Data Source={file};Pooling=False");
        var builder = new DataContextBuilder().UseSharding(topology)
            .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:"))
            .AddEntityAccessPolicy(policy);
        return new SqliteDataContext(builder);
    }

    private sealed class RecordingPolicy : IEntityAccessPolicy
    {
        public EntityOperation? DeniedOperation { get; set; }
        public List<(Type EntityType, EntityOperation Operation)> Requests { get; } = [];

        public bool IsDenied(Type entityType, EntityOperation operation, IDataContext dataContext)
        {
            Requests.Add((entityType, operation));
            return operation == DeniedOperation;
        }
    }

    [ShardKey(nameof(Tenant))]
    private sealed class PolicySeed
    {
        public string Tenant { get; set; } = "";
        public int Value { get; set; }
    }
}
