using System.ComponentModel.DataAnnotations.Schema;
using System.Text;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

// #559 B-03 round 3 baseline-pair probes: this exact file is also copied into the
// f168f38f baseline export (base-f168) and executed there unchanged. Assertions
// cover only outcomes (bytes/content/results/exceptions) that must agree across
// the pair; cache-counter deltas are recorded via Obs for the map comparison.
#pragma warning disable xUnit1051

[Collection("Query plan cache")]
public sealed class SqliteB03PairProbeTests : IDisposable
{
    [Table("b03pair_row")]
    private sealed class Row
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public string? Name { get; set; }
        public byte[]? Blob { get; set; }
        public string? Body { get; set; }
    }

    private readonly SqliteConnection _connection;
    private readonly SqliteDataContext _context;
    private readonly ITestOutputHelper _output;

    public SqliteB03PairProbeTests(ITestOutputHelper output)
    {
        _output = output;
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText =
                "create table b03pair_row (id integer primary key, value integer, name text, blob blob, body text); " +
                "insert into b03pair_row (id, value, name, blob, body) values " +
                "(1, 10, 'a', x'0102', 'lob-one'), (2, 20, null, x'03', 'lob-two'), (3, 30, 'c', null, null);";
            setup.ExecuteNonQuery();
        }

        _context = new SqliteDataContext(_connection, new DataContextBuilder());
        QueryPlanStore.Clear();
        _context.PurgeQueryCache();
        MapperCache.Clear();
        _context.TerminalPlanCacheForTesting.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private void Obs(string line)
    {
        _output.WriteLine(line);
        Console.Out.WriteLine(line);
    }

    [Fact]
    public async Task JsonManaged_PairOutcomeAndCancelledToken()
    {
        var cache = _context.JsonRowWriterCacheForTesting;
        string Write(bool uncached = false)
        {
            var command = _context.From<Row>().OrderBy(x => x.Id).Select(x => x.Id);
            if (uncached)
                command.Cache = false;
            using var buffer = new MemoryStream();
            command.WriteJson(buffer);
            return Encoding.UTF8.GetString(buffer.ToArray());
        }

        var miss = Write();
        var hit = Write();
        var uncached = Write(uncached: true);
        Obs($"PAIRJSON miss={miss} hit={hit} uncached={uncached} entries={cache.EntryCount} compilations={cache.CompilationCount}");
        hit.Should().Be(miss);
        uncached.Should().Be(miss);
        miss.Should().Be("[1,2,3]");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var command = _context.From<Row>().OrderBy(x => x.Id).Select(x => x.Id);
        using var buffer = new MemoryStream();
        await FluentActions.Invoking(async () => await command.WriteJsonAsync(buffer, new JsonStreamOptions(), cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void Csv_PairOutcome()
    {
        var cache = _context.TerminalPlanCacheForTesting;
        string Write(bool uncached = false)
        {
            var command = _context.From<Row>()
                .OrderBy(x => x.Id)
                .Select(x => new { x.Id, x.Name });
            if (uncached)
                command.Cache = false;
            using var destination = new MemoryStream();
            command.WriteCsv(destination, null, CancellationToken.None);
            return Encoding.UTF8.GetString(destination.ToArray());
        }

        var uncachedFirst = Write(uncached: true);
        var afterU = (cache.EntryCount, cache.CompilationCount);
        var miss = Write();
        var hit = Write();
        Obs($"PAIRCSV bytes={miss.Replace("\r\n", "\\r\\n")} afterUEntries={afterU.Item1} afterUCompilations={afterU.Item2} finalEntries={cache.EntryCount} finalCompilations={cache.CompilationCount}");
        miss.Should().Be(uncachedFirst);
        hit.Should().Be(miss);
        miss.Should().StartWith("Id,Name");
    }

    [Fact]
    public void Lob_PairOutcome()
    {
        string ReadBody()
        {
            var stages = new List<QueryIrDiagnostics.Stage>();
            using var scope = QueryIrDiagnostics.Observe(e => stages.Add(e.Stage));
            var command = _context.From<Row>().Where(x => x.Id == 1).Select(x => x.Body!);
            using var reader = command.ToTextReader();
            var text = reader.ReadToEnd();
            Obs($"PAIRLOB stages=[{string.Join(",", stages)}]");
            return text;
        }

        ReadBody().Should().Be("lob-one");
        ReadBody().Should().Be("lob-one");
    }

    [Table("b03pair_shard_row")]
    [ShardKey(nameof(Tenant))]
    private sealed class ShardRow
    {
        public int Id { get; set; }
        public string? Tenant { get; set; }
        public string? Name { get; set; }
    }

    [Fact]
    public void ShardingRead_PairOutcome()
    {
        var directory = Path.Combine(Path.GetTempPath(), "nextorm-b03pair-shard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            const int bucketCount = 8;
            string Conn(string shardId) => $"Data Source={Path.Combine(directory, shardId + ".db")}";
            var topology = new ShardTopology(bucketCount, BucketPlacementMode.TableSuffix);
            topology.AddShard("shard-a", Conn("shard-a"));
            topology.AddShard("shard-b", Conn("shard-b"));
            var router = new ShardRouter(topology);
            foreach (var shardId in topology.ShardIds)
            {
                var statements = Enumerable.Range(0, bucketCount)
                    .Where(bucket => router.GetShard(bucket) == shardId)
                    .Select(bucket => $"CREATE TABLE b03pair_shard_row_{bucket} (Id INTEGER PRIMARY KEY, Tenant TEXT NOT NULL, Name TEXT NOT NULL)")
                    .ToArray();
                if (statements.Length == 0)
                    continue;
                using var setupContext = new SqliteDataContext(topology.GetConnectionString(shardId), new DataContextBuilder());
                setupContext.EnsureConnectionOpen();
                foreach (var sql in statements)
                {
                    using var setup = setupContext.ExecuteRaw(sql);
                }
            }

            SqliteDataContext CreateContext(bool cacheEnabled)
            {
                var ctx = new SqliteDataContext(new DataContextBuilder()
                    .UseSharding(topology)
                    .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:")));
                ctx.EnsureConnectionOpen();
                ctx.QueryCacheEnabled = cacheEnabled;
                return ctx;
            }

            using (var seeder = CreateContext(true))
            {
                seeder.TryGetShardRouter(out var shardRouter).Should().BeTrue();
                var rows = new ShardRow?[bucketCount];
                for (var index = 0; index < 100_000 && rows.Any(r => r is null); index++)
                {
                    var candidate = new ShardRow { Id = index + 1, Tenant = $"tenant-{index}", Name = string.Empty };
                    var bucket = shardRouter!.GetBucket(candidate);
                    rows[bucket] ??= new ShardRow { Id = bucket + 1, Tenant = candidate.Tenant, Name = $"bucket-{bucket}" };
                }
                foreach (var row in rows)
                    seeder.CreateInsertBuilder<ShardRow>().Values(row!).Insert().Should().Be(1);
            }

            static long Builds() => RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds;

            List<string?[]> ReadNames(SqliteDataContext ctx)
                => ctx.From<ShardRow>().AcrossBuckets(parallelism: 1)
                    .Where(row => row.Id > 0).OrderBy(row => row.Id).Select(row => row.Name)
                    .ToList().Select(bucket => bucket.ToArray()).ToList();

            List<string?[]> miss;
            using (var ctx = CreateContext(true))
            {
                var builds0 = Builds();
                miss = ReadNames(ctx);
                var missBuilds = Builds() - builds0;
                var builds1 = Builds();
                ReadNames(ctx).Should().BeEquivalentTo(miss);
                Obs($"PAIRSHARD missBuilds={missBuilds} hitBuilds={Builds() - builds1}");
            }

            using (var ctx = CreateContext(false))
            {
                var builds2 = Builds();
                var uncached = ReadNames(ctx);
                Obs($"PAIRSHARD uncachedBuilds={Builds() - builds2}");
                uncached.Should().BeEquivalentTo(miss);
            }

            miss.Should().HaveCount(bucketCount);
            for (var bucket = 0; bucket < bucketCount; bucket++)
                miss[bucket].Should().Equal($"bucket-{bucket}");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
