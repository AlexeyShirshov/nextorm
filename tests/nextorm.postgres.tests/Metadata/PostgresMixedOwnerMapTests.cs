using System.Globalization;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Postgres.Tests;

public sealed class PostgresMixedOwnerMapTests
{
    [Fact]
    public void Mixed_upgrade_is_independent_of_bucket_owners()
    {
        const string initialVariable = "NEXTORM_I09_INITIAL";
        var initial = Environment.GetEnvironmentVariable(initialVariable);
        using var scratch = new TemporaryHistory();
        initial ??= scratch.GenerateInitial();
        var output = Environment.GetEnvironmentVariable("NEXTORM_I09_OUTPUT");

        var a52 = Generate(initial, output, "A", new OwnerTopology("west", "north"), 52, "west");
        var a53 = Generate(initial, output, "A", new OwnerTopology("west", "north"), 53, "north");
        var b52 = Generate(initial, output, "B", new OwnerTopology("north", "west"), 52, "north");
        var b53 = Generate(initial, output, "B", new OwnerTopology("north", "west"), 53, "west");

        a53.Should().Be(a52);
        b52.Should().Be(a52);
        b53.Should().Be(a52);
    }

    private static (long Version, string GlobalSql, string BucketSql, string Snapshot) Generate(
        string initial, string? output, string map, OwnerTopology topology, int bucket, string owner)
    {
        var key = bucket.ToString(CultureInfo.InvariantCulture);
        var context = new TopologyContext(new global::NextORM.Core.MappingVariant(key), CommandKind.Write, null);
        topology.TryGetHost(context, out _).Should().BeTrue();
        topology.Ring.GetShard(bucket).Should().Be(owner);
        var options = new DataContextBuilder().UsePostgres().UseSharding(topology);
        var release = PostgresMigrationHistory.GenerateMixedBucketUpgrade(options, bucket, 1, initial,
            typeof(PostgresMixedBucketMigrationTests.Category), typeof(PostgresMixedBucketMigrationTests.Entry));
        release.Version.Should().Be(2);
        if (output is not null)
        {
            var directory = Path.Combine(output, map, key);
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "global.sql"), release.GlobalSql);
            File.WriteAllText(Path.Combine(directory, "bucket.sql"), release.BucketSql);
            File.WriteAllText(Path.Combine(directory, "2_mixed.snapshot.json"), release.Snapshot);
            File.WriteAllText(Path.Combine(directory, "input.txt"),
                $"owner={topology.Ring.GetShard(bucket)}; bucket={key}; mode={topology.PlacementMode}; version=1→2; initial={Path.GetFileName(initial)}");
        }
        return release;
    }

    private sealed class TemporaryHistory : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

        public string GenerateInitial()
        {
            var options = new DataContextBuilder().UsePostgres().UseSharding(new OwnerTopology("west", "north"));
            var initial = PostgresMigrationHistory.GenerateBucketInitial(options, 52, _directory.FullName,
                _directory.FullName, typeof(PostgresMigrationHistoryTests.BucketEntry))!.Value;
            var path = Path.Combine(_directory.FullName, "1_initial.snapshot.json");
            File.WriteAllText(path, initial.Snapshot);
            return path;
        }

        public void Dispose() => _directory.Delete(recursive: true);
    }

    private sealed class OwnerTopology(string owner52, string owner53) : IShardTopology
    {
        public string Name => "sharding";
        public int Version => Ring.Version;
        public IConsistentHashRing Ring { get; } = new OwnerRing(owner52, owner53);
        public IReadOnlyList<string> ShardIds => Ring.ShardIds;
        public BucketPlacementMode PlacementMode => BucketPlacementMode.SchemaPerBucket;
        public string GetConnectionString(string shardId) => $"Host={shardId}.invalid;Database=unused";

        public bool TryGetHost(in TopologyContext context, out HostTarget host)
        {
            var owner = context.HostId;
            if (owner is null && int.TryParse(context.Variant.Key, NumberStyles.None, CultureInfo.InvariantCulture,
                    out var bucket) && (uint)bucket < (uint)Ring.BucketCount)
                owner = Ring.GetShard(bucket);

            host = owner is not null ? new HostTarget(owner, GetConnectionString(owner)) : default;
            return owner is not null;
        }
    }

    private sealed class OwnerRing(string owner52, string owner53) : IConsistentHashRing
    {
        private readonly ConsistentHashRing _ring = new(["north", "west"], 128);

        public int BucketCount => _ring.BucketCount;
        public int Version => _ring.Version;
        public IReadOnlyList<string> ShardIds => _ring.ShardIds;
        public int GetBucket(ReadOnlySpan<byte> key) => _ring.GetBucket(key);
        public string GetShard(int bucket) => bucket switch { 52 => owner52, 53 => owner53, _ => _ring.GetShard(bucket) };
    }
}
