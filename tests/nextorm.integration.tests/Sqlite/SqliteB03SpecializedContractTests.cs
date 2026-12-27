using System.ComponentModel.DataAnnotations.Schema;
using System.Text;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

// #559 B-03 probes use CancellationToken.None where the token is not the variable
// under test, so xUnit1051's TestContext-token rule is not applicable in this file.
#pragma warning disable xUnit1051

/// <summary>
/// #559 B-03 (specialized SQL entries over the common lifecycle) permanent SQLite
/// probes: CSV and JSON terminal writer caches are subordinate preparation
/// products, so an uncached call (command Cache=false or the context cache switch
/// off) must neither look up nor publish them; a batch with the context cache off
/// must not consult the batch template/executable caches; the LOB single-column
/// sequential terminal prepares per call without plan publication, by contract.
/// </summary>
[Collection("Query plan cache")]
public sealed class SqliteB03SpecializedContractTests : IDisposable
{
    [Table("b03_row")]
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

    public SqliteB03SpecializedContractTests(ITestOutputHelper output)
    {
        _output = output;
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText =
                "create table b03_row (id integer primary key, value integer, name text, blob blob, body text); " +
                "insert into b03_row (id, value, name, blob, body) values " +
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

    private static string Utf8(MemoryStream stream) => Encoding.UTF8.GetString(stream.ToArray());

    private string WriteCsv(bool uncached = false)
    {
        var command = _context.From<Row>()
            .OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.Name });
        if (uncached)
            command.Cache = false;
        using var destination = new MemoryStream();
        command.WriteCsv(destination, null, CancellationToken.None);
        return Utf8(destination);
    }

    // CSV terminal: M publishes the compiled writer plan, H reuses it (no second
    // compilation), U (either switch) compiles without lookup/publish and yields
    // identical bytes.
    [Fact]
    public void CsvTerminal_MissHitUncached_WriterCacheModes()
    {
        var cache = _context.TerminalPlanCacheForTesting;
        cache.EntryCount.Should().Be(0);
        cache.CompilationCount.Should().Be(0);

        // U first, on an empty cache: neither publishes nor retains anything.
        var uncachedFirst = WriteCsv(uncached: true);
        cache.EntryCount.Should().Be(0, "an uncached first call must not publish the CSV terminal plan");
        cache.CompilationCount.Should().Be(0);

        var miss = WriteCsv();
        miss.Should().Be(uncachedFirst, "the cached miss yields the same bytes as the uncached call");
        Obs($"CSVPROBE miss entries={cache.EntryCount} compilations={cache.CompilationCount}");
        cache.EntryCount.Should().Be(1, "the miss publishes the compiled CSV terminal plan");
        cache.CompilationCount.Should().Be(1);

        var hit = WriteCsv();
        hit.Should().Be(miss);
        cache.EntryCount.Should().Be(1);
        cache.CompilationCount.Should().Be(1, "the hit reuses the compiled plan without recompiling");

        var uncached = WriteCsv(uncached: true);
        uncached.Should().Be(miss, "the uncached call yields identical bytes");
        cache.EntryCount.Should().Be(1, "the uncached call does not publish");
        cache.CompilationCount.Should().Be(1, "the uncached call does not look up or compile into the cache");

        _context.QueryCacheEnabled = false;
        try
        {
            var switchOff = WriteCsv();
            switchOff.Should().Be(miss);
            cache.EntryCount.Should().Be(1);
            cache.CompilationCount.Should().Be(1, "the context cache switch off also excludes the terminal cache");
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }

        Obs($"CSVPROBE done entries={cache.EntryCount} compilations={cache.CompilationCount}");
    }

    // JSON terminal: same writer-cache discipline through the shared terminal cache.
    [Fact]
    public void JsonTerminal_MissHitUncached_WriterCacheModes()
    {
        var cache = _context.JsonRowWriterCacheForTesting;
        cache.EntryCount.Should().Be(0);
        cache.CompilationCount.Should().Be(0);

        static QueryCommand<int> Command(SqliteDataContext ctx) =>
            ctx.From<Row>().OrderBy(x => x.Id).Select(x => x.Id);

        static string WriteJson(QueryCommand<int> command)
        {
            using var buffer = new MemoryStream();
            command.WriteJson(buffer);
            return Encoding.UTF8.GetString(buffer.ToArray());
        }

        // U first, on an empty cache: neither publishes nor retains anything.
        var uncachedFirstCmd = Command(_context);
        uncachedFirstCmd.Cache = false;
        var uncachedFirst = WriteJson(uncachedFirstCmd);
        cache.EntryCount.Should().Be(0, "an uncached first call must not publish the JSON row writer");
        cache.CompilationCount.Should().Be(0);

        var miss = WriteJson(Command(_context));
        miss.Should().Be(uncachedFirst, "the cached miss yields the same bytes as the uncached call");
        Obs($"JSONPROBE miss entries={cache.EntryCount} compilations={cache.CompilationCount} bytes={miss}");
        cache.EntryCount.Should().Be(1, "the miss publishes the compiled JSON row writer");
        cache.CompilationCount.Should().Be(1);

        var hit = WriteJson(Command(_context));
        hit.Should().Be(miss);
        cache.CompilationCount.Should().Be(1, "the hit reuses the compiled writer without recompiling");

        var uncachedCmd = Command(_context);
        uncachedCmd.Cache = false;
        var uncached = WriteJson(uncachedCmd);
        uncached.Should().Be(miss);
        cache.EntryCount.Should().Be(1, "the uncached call does not publish");
        cache.CompilationCount.Should().Be(1, "the uncached call does not look up the writer cache");

        _context.QueryCacheEnabled = false;
        try
        {
            var switchOff = WriteJson(Command(_context));
            switchOff.Should().Be(miss);
            cache.EntryCount.Should().Be(1);
            cache.CompilationCount.Should().Be(1);
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }

        Obs($"JSONPROBE done entries={cache.EntryCount} compilations={cache.CompilationCount}");
    }

    // Batch: with the context cache off, neither the insert-template cache nor the
    // joined batch-executable cache is consulted; results stay correct. With the
    // cache on, the second identical batch hits the insert template.
    [Fact]
    public void BatchInsert_Uncached_NoTemplateOrExecutableHits()
    {
        List<int> Run(int id) => _context.CreateBatchBuilder()
            .Insert(_context.CreateInsertBuilder<Row>().Value(row => row.Id, id).Value(row => row.Value, id))
            .Query(_context.From<Row>().Where(row => row.Id == id).Select(row => row.Id))
            .ToList();

        _context.QueryCacheEnabled = false;
        try
        {
            var templateHits0 = _context.BatchInsertTemplateHits;
            var executableHits0 = _context.BatchExecutableCacheHits;
            Run(10).Should().Equal(10);
            Run(11).Should().Equal(11);
            _context.BatchInsertTemplateHits.Should().Be(templateHits0,
                "an uncached batch never looks up the insert template cache");
            _context.BatchExecutableCacheHits.Should().Be(executableHits0,
                "an uncached batch never checks out a cached executable");
            Obs($"BATCHPROBE uncached templateHits={_context.BatchInsertTemplateHits} executableHits={_context.BatchExecutableCacheHits}");
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }

        Run(12).Should().Equal(12);
        var templateHits1 = _context.BatchInsertTemplateHits;
        Run(13).Should().Equal(13);
        _context.BatchInsertTemplateHits.Should().Be(templateHits1 + 1,
            "the second cached batch hits the published insert template");

        // Warm U (round 3): template and executable for this shape now exist; an
        // uncached call must neither look them up nor bind, on cold or warm cache.
        _context.QueryCacheEnabled = false;
        try
        {
            var warmTemplateHits = _context.BatchInsertTemplateHits;
            var warmExecutableHits = _context.BatchExecutableCacheHits;
            var warmBinderHits = InvocationSlotBinder.BindHits;
            var warmBinderRejected = InvocationSlotBinder.BindRejected;
            Run(14).Should().Equal(14);
            Run(15).Should().Equal(15);
            _context.BatchInsertTemplateHits.Should().Be(warmTemplateHits,
                "warm U must not look up the insert template (a lookup would have hit)");
            _context.BatchExecutableCacheHits.Should().Be(warmExecutableHits,
                "warm U must not check out the batch executable");
            InvocationSlotBinder.BindHits.Should().Be(warmBinderHits, "warm U must not bind");
            InvocationSlotBinder.BindRejected.Should().Be(warmBinderRejected, "warm U must not even reach binder validation");
            Obs($"BATCHPROBE warmUncached templateHits={_context.BatchInsertTemplateHits} executableHits={_context.BatchExecutableCacheHits}");
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }

        var resumedHits = _context.BatchInsertTemplateHits;
        Run(16).Should().Equal(16);
        _context.BatchInsertTemplateHits.Should().Be(resumedHits + 1,
            "the template hit resumes once the cache is re-enabled");
        Obs($"BATCHPROBE cached templateHits={_context.BatchInsertTemplateHits}");
    }

    // #559 B-03 round 2 (B03-BATCH-SECOND-BINDER): batch delete/update/read hits must
    // bind captures through the canonical InvocationSlotBinder (BindHits/LayoutHitBinds
    // markers), never through template-local field reads. U (context cache off) must
    // show no template lookup hit and no binder bind; the first cached run after U must
    // still miss (proving U did not publish), the second must hit through the binder.
    [Fact]
    public void BatchDeleteUpdateRead_CanonicalBinderMissesHitsUncached()
    {
        List<int> RunDelete(int id) => _context.CreateBatchBuilder()
            .Delete(_context.CreateDeleteBuilder<Row>().Where(row => id == row.Id))
            .Query(_context.From<Row>().Where(row => row.Id == id).Select(row => row.Id))
            .ToList();

        List<int> RunUpdate(int id, int score) => _context.CreateBatchBuilder()
            .Update(_context.CreateUpdateBuilder<Row>().Where(row => row.Id == id).Set(row => row.Value, score))
            .Query(_context.From<Row>().Where(row => row.Id == id).Select(row => row.Value))
            .ToList();

        // Cold U on a fresh context: no template hits, no canonical binder binds.
        _context.QueryCacheEnabled = false;
        try
        {
            var deleteHits0 = _context.BatchDeleteTemplateHits;
            var updateHits0 = _context.BatchUpdateTemplateHits;
            var binderHits0 = InvocationSlotBinder.BindHits;
            var layoutHits0 = ParameterBindingCounters.LayoutHitBinds;

            RunDelete(3).Should().BeEmpty();
            RunUpdate(2, 99).Should().Equal(99);
            // Warm U again — still nothing.
            RunDelete(30).Should().BeEmpty();
            RunUpdate(2, 98).Should().Equal(98);

            _context.BatchDeleteTemplateHits.Should().Be(deleteHits0, "U must not look up the delete template");
            _context.BatchUpdateTemplateHits.Should().Be(updateHits0, "U must not look up the update template");
            InvocationSlotBinder.BindHits.Should().Be(binderHits0, "U must not bind through the canonical binder");
            ParameterBindingCounters.LayoutHitBinds.Should().Be(layoutHits0);
            Obs($"BATCHPROBE2 uncached binderHitsDelta={InvocationSlotBinder.BindHits - binderHits0} layoutDelta={ParameterBindingCounters.LayoutHitBinds - layoutHits0}");
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }

        // First cached run after U: still a miss everywhere (U published nothing).
        var deleteHits1 = _context.BatchDeleteTemplateHits;
        var updateHits1 = _context.BatchUpdateTemplateHits;
        RunDelete(31).Should().BeEmpty();
        RunUpdate(2, 97).Should().Equal(97);
        _context.BatchDeleteTemplateHits.Should().Be(deleteHits1, "the first cached delete must miss: U published no template");
        _context.BatchUpdateTemplateHits.Should().Be(updateHits1, "the first cached update must miss: U published no template");

        // Second cached run: template hits bind through the canonical binder.
        var binderHits1 = InvocationSlotBinder.BindHits;
        var layoutHits1 = ParameterBindingCounters.LayoutHitBinds;
        RunDelete(32).Should().BeEmpty();
        (_context.BatchDeleteTemplateHits - deleteHits1).Should().Be(1, "the second cached delete hits its template");
        InvocationSlotBinder.BindHits.Should().BeGreaterThan(binderHits1,
            "the delete hit binds through the canonical InvocationSlotBinder");
        ParameterBindingCounters.LayoutHitBinds.Should().BeGreaterThan(layoutHits1);

        binderHits1 = InvocationSlotBinder.BindHits;
        layoutHits1 = ParameterBindingCounters.LayoutHitBinds;
        RunUpdate(2, 96).Should().Equal(96);
        (_context.BatchUpdateTemplateHits - updateHits1).Should().Be(1, "the second cached update hits its template");
        InvocationSlotBinder.BindHits.Should().BeGreaterThan(binderHits1,
            "the update hit binds through the canonical InvocationSlotBinder");
        ParameterBindingCounters.LayoutHitBinds.Should().BeGreaterThan(layoutHits1);

        // Warm U (round 3): templates for both shapes now exist; uncached calls must
        // neither look them up nor reach the binder (hits/binds/rejects all frozen).
        _context.QueryCacheEnabled = false;
        try
        {
            var warmDeleteHits = _context.BatchDeleteTemplateHits;
            var warmUpdateHits = _context.BatchUpdateTemplateHits;
            var warmExecutableHits = _context.BatchExecutableCacheHits;
            var warmBinderHits = InvocationSlotBinder.BindHits;
            var warmBinderRejected = InvocationSlotBinder.BindRejected;
            RunDelete(34).Should().BeEmpty();
            RunUpdate(2, 95).Should().Equal(95);
            RunDelete(35).Should().BeEmpty();
            RunUpdate(2, 94).Should().Equal(94);
            _context.BatchDeleteTemplateHits.Should().Be(warmDeleteHits, "warm U must not look up the delete template");
            _context.BatchUpdateTemplateHits.Should().Be(warmUpdateHits, "warm U must not look up the update template");
            _context.BatchExecutableCacheHits.Should().Be(warmExecutableHits, "warm U must not check out the batch executable");
            InvocationSlotBinder.BindHits.Should().Be(warmBinderHits, "warm U must not bind");
            InvocationSlotBinder.BindRejected.Should().Be(warmBinderRejected, "warm U must not reach binder validation");
            Obs($"BATCHPROBE2 warmUncached deleteHits={_context.BatchDeleteTemplateHits} updateHits={_context.BatchUpdateTemplateHits}");
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }

        var resumedDeleteHits = _context.BatchDeleteTemplateHits;
        RunDelete(36).Should().BeEmpty();
        _context.BatchDeleteTemplateHits.Should().Be(resumedDeleteHits + 1,
            "the delete template hit resumes once the cache is re-enabled");
        Obs($"BATCHPROBE2 cached binderHitsTotal={InvocationSlotBinder.BindHits}");
    }

    // Batch read cell (B03-BATCH-SECOND-BINDER): pure-read batches take the prepared
    // path, so the read template is exercised as the read-back step of a mutation
    // batch (the route the template cache actually serves). The read-back shape is
    // constant; the delete capture moves between runs.
    [Fact]
    public void BatchRead_CanonicalBinderMissesHitsUncached()
    {
        List<int> Run(int deleteId)
        {
            var threshold = 10;
            return _context.CreateBatchBuilder()
                .Delete(_context.CreateDeleteBuilder<Row>().Where(row => row.Id == deleteId))
                .Query(_context.From<Row>().Where(row => row.Value == threshold).Select(row => row.Value))
                .ToList();
        }

        _context.QueryCacheEnabled = false;
        try
        {
            var readHits0 = _context.BatchReadTemplateHits + _context.BatchScopedReadTemplateHits;
            var binderHits0 = InvocationSlotBinder.BindHits;
            Run(30).Should().Equal(10);
            Run(31).Should().Equal(10);
            (_context.BatchReadTemplateHits + _context.BatchScopedReadTemplateHits).Should().Be(readHits0,
                "U must not look up the read template");
            InvocationSlotBinder.BindHits.Should().Be(binderHits0, "U must not bind through the canonical binder");
            Obs($"BATCHREAD uncached binderHitsDelta={InvocationSlotBinder.BindHits - binderHits0}");
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }

        var readHits1 = _context.BatchReadTemplateHits + _context.BatchScopedReadTemplateHits;
        Run(32).Should().Equal(10);
        (_context.BatchReadTemplateHits + _context.BatchScopedReadTemplateHits).Should().Be(readHits1,
            "the first cached read must miss: U published no template");

        var binderHits1 = InvocationSlotBinder.BindHits;
        var layoutHits1 = ParameterBindingCounters.LayoutHitBinds;
        Run(33).Should().Equal(10);
        (_context.BatchReadTemplateHits + _context.BatchScopedReadTemplateHits).Should().BeGreaterThan(readHits1,
            "the read-back step hits its template on the second cached batch");
        InvocationSlotBinder.BindHits.Should().BeGreaterThan(binderHits1,
            "the read hit binds through the canonical InvocationSlotBinder");
        ParameterBindingCounters.LayoutHitBinds.Should().BeGreaterThan(layoutHits1);
        // Warm U (round 3): read/delete templates exist; uncached calls must not
        // look either up nor reach the binder.
        _context.QueryCacheEnabled = false;
        try
        {
            var warmReadHits = _context.BatchReadTemplateHits + _context.BatchScopedReadTemplateHits;
            var warmDeleteHits = _context.BatchDeleteTemplateHits;
            var warmExecutableHits = _context.BatchExecutableCacheHits;
            var warmBinderHits = InvocationSlotBinder.BindHits;
            var warmBinderRejected = InvocationSlotBinder.BindRejected;
            Run(34).Should().Equal(10);
            Run(35).Should().Equal(10);
            (_context.BatchReadTemplateHits + _context.BatchScopedReadTemplateHits).Should().Be(warmReadHits,
                "warm U must not look up the read template");
            _context.BatchDeleteTemplateHits.Should().Be(warmDeleteHits, "warm U must not look up the delete template");
            _context.BatchExecutableCacheHits.Should().Be(warmExecutableHits, "warm U must not check out the batch executable");
            InvocationSlotBinder.BindHits.Should().Be(warmBinderHits, "warm U must not bind");
            InvocationSlotBinder.BindRejected.Should().Be(warmBinderRejected, "warm U must not reach binder validation");
            Obs($"BATCHREAD warmUncached readHits={_context.BatchReadTemplateHits + _context.BatchScopedReadTemplateHits}");
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }

        var resumedReadHits = _context.BatchReadTemplateHits + _context.BatchScopedReadTemplateHits;
        Run(36).Should().Equal(10);
        (_context.BatchReadTemplateHits + _context.BatchScopedReadTemplateHits).Should().BeGreaterThan(resumedReadHits,
            "the read template hit resumes once the cache is re-enabled");
        Obs($"BATCHREAD cached binderHitsTotal={InvocationSlotBinder.BindHits}");
    }

    // LOB single-column: the sequential terminal prepares per call and never
    // publishes a plan (sequential contract); content is identical across calls
    // and preparation is observable exactly once per call.
    [Fact]
    public void LobSingleColumn_PreparesPerCallWithoutPublish()
    {
        string ReadBody()
        {
            var stages = new List<QueryIrDiagnostics.Stage>();
            using var scope = QueryIrDiagnostics.Observe(e => stages.Add(e.Stage));
            var command = _context.From<Row>().Where(x => x.Id == 1).Select(x => x.Body!);
            using var reader = command.ToTextReader();
            var text = reader.ReadToEnd();
            Obs($"LOBPROBE stages=[{string.Join(",", stages)}]");
            stages.Count(s => s == QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0,
                "the sequential LOB terminal publishes no plan");
            stages.Count(s => s == QueryIrDiagnostics.Stage.IrReady).Should().BeGreaterThanOrEqualTo(1,
                "preparation still happens for the LOB call");
            return text;
        }

        ReadBody().Should().Be("lob-one");
        ReadBody().Should().Be("lob-one", "the second call prepares again under the same sequential contract");
    }

    [Table("b03_shard_row")]
    [ShardKey(nameof(Tenant))]
    private sealed class ShardRow
    {
        public int Id { get; set; }
        public string? Tenant { get; set; }
        public string? Name { get; set; }
    }

    // Sharding read U: bucket fan-out reads honour the cache switch per bucket —
    // no plan lookup/publish in U, results identical to M/H.
    [Fact]
    public void ShardingRead_Uncached_NoPlanLookupOrPublish()
    {
        var directory = Path.Combine(Path.GetTempPath(), "nextorm-b03-shard-" + Guid.NewGuid().ToString("N"));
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
                    .Select(bucket => $"CREATE TABLE b03_shard_row_{bucket} (Id INTEGER PRIMARY KEY, Tenant TEXT NOT NULL, Name TEXT NOT NULL)")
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

            List<string?[]> ReadNames(SqliteDataContext ctx, List<QueryIrDiagnostics.Stage> stages)
            {
                using var scope = QueryIrDiagnostics.Observe(e => stages.Add(e.Stage));
                return ctx.From<ShardRow>().AcrossBuckets(parallelism: 1)
                    .Where(row => row.Id > 0).OrderBy(row => row.Id).Select(row => row.Name)
                    .ToList().Select(bucket => bucket.ToArray()).ToList();
            }

            static long Builds() => RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds;
            static long MapperHits() => RowMaterializerCounters.Hits;

            List<string?[]> miss;
            using (var ctx = CreateContext(true))
            {
                var missStages = new List<QueryIrDiagnostics.Stage>();
                var builds0 = Builds();
                var hits0 = MapperHits();
                miss = ReadNames(ctx, missStages);
                var missBuilds = Builds() - builds0;
                Obs($"SHARDPROBE miss mapperHitsDelta={MapperHits() - hits0}");
                miss.Should().HaveCount(bucketCount);
                for (var bucket = 0; bucket < bucketCount; bucket++)
                    miss[bucket].Should().Equal($"bucket-{bucket}");
                missBuilds.Should().BeGreaterThan(0, "the miss builds a program per bucket");
                Obs($"SHARDPROBE miss buildsDelta={missBuilds} publishes={missStages.Count(s => s == QueryIrDiagnostics.Stage.PlanPublish)} lookups={missStages.Count(s => s == QueryIrDiagnostics.Stage.PlanLookup)} execHits={ctx.BatchExecutableCacheHits} readTemplateHits={ctx.BatchReadTemplateHits + ctx.BatchScopedReadTemplateHits}");

                var hitStages = new List<QueryIrDiagnostics.Stage>();
                var builds1 = Builds();
                var hits1 = MapperHits();
                ReadNames(ctx, hitStages).Should().BeEquivalentTo(miss);
                (Builds() - builds1).Should().Be(0, "the cached read reuses the per-bucket programs without rebuild");
                (MapperHits() - hits1).Should().BeGreaterThanOrEqualTo(1,
                    "the cached read hits the per-bucket mapper programs (one lookup per bucket variant)");
                Obs($"SHARDPROBE hit mapperHitsDelta={MapperHits() - hits1}");
                Obs($"SHARDPROBE hit buildsDelta={Builds() - builds1} publishes={hitStages.Count(s => s == QueryIrDiagnostics.Stage.PlanPublish)} lookups={hitStages.Count(s => s == QueryIrDiagnostics.Stage.PlanLookup)} execHits={ctx.BatchExecutableCacheHits} readTemplateHits={ctx.BatchReadTemplateHits + ctx.BatchScopedReadTemplateHits}");
            }

            using (var ctx = CreateContext(false))
            {
                var uncachedStages = new List<QueryIrDiagnostics.Stage>();
                var builds2 = Builds();
                var hits2 = MapperHits();
                var uncached = ReadNames(ctx, uncachedStages);
                var uncachedBuilds = Builds() - builds2;
                (MapperHits() - hits2).Should().Be(0,
                    "the uncached sharded read bypasses the mapper cache per bucket (rebuilds instead of hits)");
                Obs($"SHARDPROBE uncached mapperHitsDelta={MapperHits() - hits2}");
                uncached.Should().HaveCount(bucketCount);
                for (var bucket = 0; bucket < bucketCount; bucket++)
                    uncached[bucket].Should().Equal($"bucket-{bucket}");
                uncached.Should().BeEquivalentTo(miss, "the uncached sharded read returns the same rows as M");
                uncachedBuilds.Should().BeGreaterThan(0,
                    "the uncached sharded read re-prepares per bucket instead of reusing cached programs");
                Obs($"SHARDPROBE uncached buildsDelta={uncachedBuilds} publishes={uncachedStages.Count(s => s == QueryIrDiagnostics.Stage.PlanPublish)} lookups={uncachedStages.Count(s => s == QueryIrDiagnostics.Stage.PlanLookup)} execHits={ctx.BatchExecutableCacheHits} readTemplateHits={ctx.BatchReadTemplateHits + ctx.BatchScopedReadTemplateHits}");

                // Second U read on the same uncached context: distinguishes bypass
                // (rebuilds again) from lookup-miss+publish (second read would hit).
                // Observed (436): hits Δ=8, builds Δ=0 — the first U read CONSULTED
                // the mapper cache (miss), built, and PUBLISHED; the second U read
                // hits it. STOP trace for the sharding U path (see map r6).
                var builds3 = Builds();
                var hits3 = MapperHits();
                ReadNames(ctx, new List<QueryIrDiagnostics.Stage>()).Should().BeEquivalentTo(miss);
                (Builds() - builds3).Should().BeGreaterThan(0, "the second uncached read rebuilds locally (nothing was published by the first)");
                (MapperHits() - hits3).Should().Be(0,
                    "uncached sharded reads bypass the mapper cache entirely (B-03 round 7 corrective)");
                Obs($"SHARDPROBE uncached2 buildsDelta={Builds() - builds3} mapperHitsDelta={MapperHits() - hits3}");
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // InValuesCache trace (B03 evidence): does the public accessor-delegate cache
    // participate in preparation of an IN-list query, and does U consult/publish it?
    // Captured-collection form: counts must not move in either mode. Inline new-array
    // form: registration (positive control) is observed on the mode that compiles first.
    [Fact]
    public void InValuesCache_TraceInUncachedInListPreparation()
    {
        var names = new[] { "a", "c" };
        var threshold = 5;

        List<int> RunCaptured(bool uncached)
        {
            var command = _context.From<Row>()
                .Where(row => names.Contains(row.Name!) && row.Value >= threshold)
                .OrderBy(row => row.Id)
                .Select(row => row.Id);
            if (uncached)
                command.Cache = false;
            return command.ToList();
        }

        var before = DataContextCache.InValuesCache.Count;
        var uncached = RunCaptured(uncached: true);
        var afterU = DataContextCache.InValuesCache.Count;
        var cached = RunCaptured(uncached: false);
        var afterM = DataContextCache.InValuesCache.Count;
        Obs($"INVALUESPROBE captured before={before} afterU={afterU} afterM={afterM}");
        cached.Should().Equal(uncached, "M and U IN-list results must agree");
        cached.Should().Equal(1, 3);
        afterU.Should().Be(before, "the captured-collection form never registers an InValuesCache accessor");
        afterM.Should().Be(before);

        // Inline new-array collection: InValuesEvaluator compiles and registers an
        // accessor for this shape on first evaluation (positive control, cf.
        // ExpressionCacheShapeTests). U first: if the count moves, registration —
        // a subordinate publish — happens inside uncached preparation too.
        List<int> RunInline(bool uncached)
        {
            var command = _context.From<Row>()
                .Where(row => new[] { 1, 3, 5 }.Contains(row.Id))
                .OrderBy(row => row.Id)
                .Select(row => row.Id);
            if (uncached)
                command.Cache = false;
            return command.ToList();
        }

        var beforeInline = DataContextCache.InValuesCache.Count;
        var inlineUncached = RunInline(uncached: true);
        var afterInlineU = DataContextCache.InValuesCache.Count;
        var inlineCached = RunInline(uncached: false);
        var afterInlineM = DataContextCache.InValuesCache.Count;
        Obs($"INVALUESPROBE inline before={beforeInline} afterU={afterInlineU} afterM={afterInlineM}");
        inlineCached.Should().Equal(inlineUncached);
        inlineCached.Should().Equal(1, 3);
    }

    // #559 B-03 round 3: binder-found reject reachability. A nullable-lifted capture
    // predicate never enters the template route (publish-time eligibility/descriptor
    // gates keep null-branching shapes off L1, cf. the existing
    // NullableAndComputedDecimalReadPredicatesStayOffL1 suite fact): repeated calls
    // render ordinarily with correct outcomes and zero template hits — there is no
    // found template whose binder could reject, hence no reject-then-reprepare path
    // reachable from this public input.
    [Fact]
    public void BatchDelete_NullableCapture_StaysOffTemplateRoute()
    {
        int? captured = 999;
        List<int> Run() => _context.CreateBatchBuilder()
            .Delete(_context.CreateDeleteBuilder<Row>().Where(row => row.Id == captured))
            .Query(_context.From<Row>().Where(row => row.Id == 999).Select(row => row.Id))
            .ToList();

        var hits0 = _context.BatchDeleteTemplateHits;
        Run().Should().BeEmpty();

        captured = null;
        Run().Should().BeEmpty("the null capture matches no row through the ordinary render");

        captured = 998;
        Run().Should().BeEmpty();
        _context.BatchDeleteTemplateHits.Should().Be(hits0,
            "nullable-lifted capture shapes never publish a delete template, so no binder reject can occur on them");
        Obs($"BATCHREJECT hitsDelta={_context.BatchDeleteTemplateHits - hits0}");
    }

    // #559 B-03 round 3 (B03-RAW-ROUTE): ExecuteRaw typed-program trace on SQLite —
    // mapper program compile on first read, cache hit afterwards, results stable.
    // ExecuteRaw has no cache-mode switch: with the context cache off the warm
    // mapper program is still consulted (recorded delta), which is the factual
    // U outcome for this entry (no local-build bypass knob exists on it).
    [Fact]
    public void ExecuteRaw_TypedProgramMissHitAndCacheOffTrace()
    {
        static long Builds() => RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds;
        static long Hits() => RowMaterializerCounters.Hits;

        List<Row> ReadEntities()
        {
            using var result = _context.ExecuteRaw("select id, value, name from b03_row order by id");
            return result.Read<Row>().ToList();
        }

        var builds0 = Builds();
        var hits0 = Hits();
        var miss = ReadEntities();
        miss.Select(r => r.Id).Should().Equal(1, 2, 3);
        var missBuilds = Builds() - builds0;
        var missHits = Hits() - hits0;
        Obs($"RAWPROBE miss buildsDelta={missBuilds} mapperHitsDelta={missHits}");
        missBuilds.Should().BeGreaterThanOrEqualTo(1, "the first typed read compiles the mapper program");

        var builds1 = Builds();
        var hits1 = Hits();
        ReadEntities().Select(r => r.Id).Should().Equal(1, 2, 3);
        (Builds() - builds1).Should().Be(0, "the second typed read reuses the compiled program");
        (Hits() - hits1).Should().BeGreaterThanOrEqualTo(1, "the second typed read hits the mapper cache");

        _context.QueryCacheEnabled = false;
        try
        {
            var builds2 = Builds();
            var hits2 = Hits();
            ReadEntities().Select(r => r.Id).Should().Equal(1, 2, 3);
            Obs($"RAWPROBE cacheOff buildsDelta={Builds() - builds2} mapperHitsDelta={Hits() - hits2}");
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }

        using var scalar = _context.ExecuteRaw("select value from b03_row where id = 2");
        scalar.Read<int>().Should().Equal(20);
    }

    // #559 B-03 round 3 (T243 restoration): the deleted warm-scalar suite's remaining
    // public promises — per-context data isolation and cache-disable fallback without
    // sticky residue — re-asserted through the canonical route.
    [Fact]
    public void ScalarTerminals_ContextIsolationAndCacheToggle()
    {
        _context.From<Row>().Sum(x => x.Value).Should().Be(60);

        using (var otherConnection = new SqliteConnection("Data Source=:memory:"))
        {
            otherConnection.Open();
            using (var setup = otherConnection.CreateCommand())
            {
                setup.CommandText =
                    "create table b03_row (id integer primary key, value integer, name text, blob blob, body text); " +
                    "insert into b03_row (id, value, name, blob, body) values (7, 70, 'z', null, null);";
                setup.ExecuteNonQuery();
            }

            using var other = new SqliteDataContext(otherConnection, new DataContextBuilder());
            other.From<Row>().Sum(x => x.Value).Should().Be(70,
                "each context executes against its own data (no cross-context scalar reuse)");
            other.From<Row>().Count().Should().Be(1);
        }

        _context.QueryCacheEnabled = false;
        try
        {
            _context.From<Row>().Sum(x => x.Value).Should().Be(60,
                "the cache-off call falls back to ordinary preparation with correct results");
            _context.From<Row>().Count().Should().Be(3);
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }

        _context.From<Row>().Sum(x => x.Value).Should().Be(60,
            "re-enabling the cache restores the ordinary cached route with no sticky residue");
        _context.From<Row>().Count().Should().Be(3);

        // T243 public promises restored on the canonical route (round 4):
        // nullable conditional sum, inline-vs-cached lambda sharing one plan, purge rebuild.
        _context.From<Row>().Sum(x => x.Name == null ? (int?)x.Value : null).Should().Be(20,
            "a nullable conditional sum skips null branches like the deleted suite asserted");
        var cachedPredicate = (System.Linq.Expressions.Expression<Func<Row, bool>>)(x => x.Value > 20);
        var inlinePrep = _context.GetPreparedQueryCommand(
            _context.From<Row>().Where(x => x.Value > 20).Select(x => x.Id), false, true, CancellationToken.None);
        var cachedPrep = _context.GetPreparedQueryCommand(
            _context.From<Row>().Where(cachedPredicate).Select(x => x.Id), false, true, CancellationToken.None);
        BoundQueryInvocation<int>.GetPlan(cachedPrep).Should().BeSameAs(BoundQueryInvocation<int>.GetPlan(inlinePrep),
            "inline and cached lambda forms share one canonical plan");
        _context.PurgeQueryCache();
        _context.From<Row>().Sum(x => x.Value).Should().Be(60,
            "after a purge the canonical route rebuilds and stays correct");

        // Query-filter promise of the deleted suite: a registered filter applies to
        // scalar terminals and IgnoreFilters bypasses it, on the canonical route.
        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText =
                "create table if not exists b03_filter_row (id integer primary key, value integer, tenant_id integer); " +
                "delete from b03_filter_row; " +
                "insert into b03_filter_row values (1, 10, 1), (2, 20, 2), (3, 30, 2);";
            setup.ExecuteNonQuery();
        }
        _ = _context.From<FilterRow>(cfg => cfg.HasQueryFilter(x => x.Value >= 20));
        _context.From<FilterRow>().Count().Should().Be(2);
        _context.From<FilterRow>().Sum(x => x.Value).Should().Be(50);
        _context.From<FilterRow>().IgnoreFilters().Count().Should().Be(3);

        // Temp-table source stays on the ordinary (storeInCache:false) path.
        var tempSource = _context.From<Row>().Select(x => new { x.Id }).AsTempTable();
        _context.From(tempSource).Count().Should().Be(3);
        _context.From(tempSource).LongCount().Should().Be(3L);

        // Context-dependent filter isolation (deleted suite promise): the filter
        // reads the executing context's Properties, so both contexts share the
        // registered filter and plan but resolve different tenant values.
        using (var tenantA = new SqliteDataContext(_connection, new DataContextBuilder()))
        using (var tenantB = new SqliteDataContext(_connection, new DataContextBuilder()))
        {
            _ = tenantA.From<TenantRow>(cfg => cfg.HasQueryFilter((e, c) => e.TenantId == (int)c.Properties["tenant"]));
            tenantA.Properties["tenant"] = 1;
            tenantB.Properties["tenant"] = 2;
            tenantA.From<TenantRow>().Count().Should().Be(1);
            tenantB.From<TenantRow>().Count().Should().Be(2);
            tenantA.From<TenantRow>().Count().Should().Be(1,
                "repeated calls keep resolving the filter against the calling context");
            tenantA.From<TenantRow>().Sum(x => x.Value).Should().Be(10);
            tenantB.From<TenantRow>().Sum(x => x.Value).Should().Be(50);
        }

        // JoinInto builder shape stays on the ordinary path for scalar terminals.
        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText =
                "create table if not exists b03_parent (id integer primary key); " +
                "create table if not exists b03_child (id integer primary key, parent_id integer); " +
                "delete from b03_parent; delete from b03_child; " +
                "insert into b03_parent values (1), (2), (3); " +
                "insert into b03_child values (1, 1), (2, 1), (3, 2);";
            setup.ExecuteNonQuery();
        }
        EntityBuilder<ParentRow> Parents() => _context.From<ParentRow>(b => b.HasMany(p => p.Children, c => c.ParentId));
        Parents().JoinInto(_context.From<ChildRow>(), (p, c) => p.Id == c.ParentId, p => p.Children)
            .Count().Should().Be(3, "non-list terminals evaluate the parent only");
        Parents().JoinInto(_context.From<ChildRow>(), (p, c) => p.Id == c.ParentId, p => p.Children)
            .Sum(x => x.Id).Should().Be(6);
    }

    [Table("b03_filter_row")]
    private sealed class FilterRow
    {
        public int Id { get; set; }
        public int Value { get; set; }
    }

    [Table("b03_filter_row")]
    private sealed class TenantRow
    {
        public int Id { get; set; }
        public int Value { get; set; }
        [Column("tenant_id")]
        public int TenantId { get; set; }
    }

    [Table("b03_parent")]
    private sealed class ParentRow
    {
        public int Id { get; set; }
        public List<ChildRow> Children { get; set; } = [];
    }

    [Table("b03_child")]
    private sealed class ChildRow
    {
        public int Id { get; set; }
        public int ParentId { get; set; }
    }

    // #559 B-03 round 4: reject enumeration endpoint. A string-equality capture
    // predicate never publishes a delete template at all (Describe/eligibility gate
    // upstream of Template.TryCreateCore — no B04DIAG slot/binder trace fires), so
    // no found template exists whose binder could reject: every call renders
    // ordinarily with correct outcomes and zero template hits.
    [Fact]
    public void BatchDelete_StringCapture_NeverPublishesTemplate()
    {
        string? captured = "zz-absent";
        List<int> Run() => _context.CreateBatchBuilder()
            .Delete(_context.CreateDeleteBuilder<Row>().Where(row => row.Name == captured))
            .Query(_context.From<Row>().OrderBy(row => row.Id).Select(row => row.Id))
            .ToList();

        var hits0 = _context.BatchDeleteTemplateHits;
        Run().Should().Equal(1, 2, 3);

        captured = null;
        // The ordinary render binds IS NULL and deletes the null-name row (id 2).
        Run().Should().Equal(1, 3);

        captured = "zz-absent";
        Run().Should().Equal(1, 3);
        _context.BatchDeleteTemplateHits.Should().Be(hits0,
            "string-equality capture predicates never publish a delete template on any call");
        Obs($"BATCHREJECT2 hitsDelta={_context.BatchDeleteTemplateHits - hits0}");
    }

    // #559 B-03 round 5 (B03-RAW-SOURCE-DUPLICATE-CANONICAL-VARIANT corrective):
    // acceptance oracle — one publication across the whole equivalent-description
    // sequence, repeats hit the same plan (BeSameAs) binding current values, a
    // different SQL is its own variant, U neither looks up nor publishes.
    // (Pre-fix diagnostic evidence: logs 392/407 — duplicate publication.)
    [Fact]
    public void RawSourceFluent_OnePublicationAcrossEquivalentRepeats()
    {
        QueryCommand<int> Command(string sql, int threshold) => _context.FromSql(sql)
            .BindEntity<Row>(new[] { "id", "value", "name" })
            .Where(row => row.Value >= threshold)
            .OrderBy(row => row.Id)
            .Select(x => x.Id);

        const string sql = "select id, value, name from b03_row";
        var publishes = 0;

        (object Plan, List<int> Rows) Prepare(string s, int threshold, bool uncached = false)
        {
            var stages = new List<QueryIrDiagnostics.Stage>();
            using var scope = QueryIrDiagnostics.Observe(e => stages.Add(e.Stage));
            var command = Command(s, threshold);
            if (uncached)
                command.Cache = false;
            var prep = _context.GetPreparedQueryCommand(command, false, true, CancellationToken.None);
            publishes += stages.Count(st => st == QueryIrDiagnostics.Stage.PlanPublish);
            return (BoundQueryInvocation<int>.GetPlan(prep)!, prep.ToList(_context, new object[0]));
        }

        var (planA, rowsA) = Prepare(sql, 20);
        rowsA.Should().Equal(2, 3);
        publishes.Should().Be(1, "the first raw-source preparation publishes once");

        var (planB, rowsB) = Prepare(sql, 30);
        rowsB.Should().Equal(3); // the repeat binds the current threshold value
        planB.Should().BeSameAs(planA, "the equivalent raw-source repeat hits the one canonical plan");
        publishes.Should().Be(1, "no second publication across the equivalent sequence");

        var (planA2, rowsA2) = Prepare(sql, 20);
        rowsA2.Should().Equal(2, 3);
        planA2.Should().BeSameAs(planA);
        publishes.Should().Be(1);

        var (planOther, rowsOther) = Prepare("select id, value, name from b03_row where value >= 0", 20);
        rowsOther.Should().Equal(2, 3);
        planOther.Should().NotBeSameAs(planA, "a different SQL description is its own variant");
        publishes.Should().Be(2, "the different SQL published its own variant exactly once");

        var (planU, rowsU) = Prepare(sql, 20, uncached: true);
        rowsU.Should().Equal(2, 3);
        publishes.Should().Be(2, "the applicable fluent U publishes nothing");
        Obs($"RAWSRCFIX publishesTotal={publishes} samePlan={ReferenceEquals(planB, planA)}");
    }

    [Table("b03_shard2_row")]
    [ShardKey(nameof(Tenant))]
    private sealed class Shard2Row
    {
        public int Id { get; set; }
        public string? Tenant { get; set; }
        public string? Name { get; set; }
    }

    // #559 B-03 round 7 (B03-SHARDING-U-MAPPER-CACHE corrective proof): two cold U
    // reads (no lookup, no publish), first M after them (miss+publish), warm U
    // (local builds, no hits), then H (hits, no builds). Results identical throughout.
    [Fact]
    public void ShardingRead_CacheModes_ColdWarmUSequences()
    {
        var directory = Path.Combine(Path.GetTempPath(), "nextorm-b03-shard2-" + Guid.NewGuid().ToString("N"));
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
                    .Select(bucket => $"CREATE TABLE b03_shard2_row_{bucket} (Id INTEGER PRIMARY KEY, Tenant TEXT NOT NULL, Name TEXT NOT NULL)")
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

            using var ctx = new SqliteDataContext(new DataContextBuilder()
                .UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:")));
            ctx.EnsureConnectionOpen();
            ctx.TryGetShardRouter(out var shardRouter).Should().BeTrue();
            var seedRows = new Shard2Row?[bucketCount];
            for (var index = 0; index < 100_000 && seedRows.Any(r => r is null); index++)
            {
                var candidate = new Shard2Row { Id = index + 1, Tenant = $"tenant-{index}", Name = string.Empty };
                var bucket = shardRouter!.GetBucket(candidate);
                seedRows[bucket] ??= new Shard2Row { Id = bucket + 1, Tenant = candidate.Tenant, Name = $"bucket-{bucket}" };
            }
            foreach (var row in seedRows)
                ctx.CreateInsertBuilder<Shard2Row>().Values(row!).Insert().Should().Be(1);

            static long Builds() => RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds;
            static long MapperHits() => RowMaterializerCounters.Hits;

            (List<string?[]> Rows, long BuildsDelta, long HitsDelta) Read()
            {
                var builds0 = Builds();
                var hits0 = MapperHits();
                var rows = ctx.From<Shard2Row>().AcrossBuckets(parallelism: 1)
                    .Where(row => row.Id > 0).OrderBy(row => row.Id).Select(row => row.Name)
                    .ToList().Select(bucket => bucket.ToArray()).ToList();
                return (rows, Builds() - builds0, MapperHits() - hits0);
            }

            List<string?[]>? expected = null;
            void Check(string label, long minBuilds, long minHits, long maxHits)
            {
                var (rows, buildsDelta, hitsDelta) = Read();
                Obs($"SHARDSEQ {label} buildsDelta={buildsDelta} mapperHitsDelta={hitsDelta}");
                buildsDelta.Should().BeGreaterThanOrEqualTo(minBuilds, label);
                hitsDelta.Should().BeGreaterThanOrEqualTo(minHits, label);
                hitsDelta.Should().BeLessThanOrEqualTo(maxHits, label);
                expected ??= rows;
                rows.Should().BeEquivalentTo(expected, "results identical across all cache modes");
            }

            ctx.QueryCacheEnabled = false;
            Check("coldU1", 1, 0, 0);
            Check("coldU2", 1, 0, 0);

            ctx.QueryCacheEnabled = true;
            Check("firstM", 1, 0, 0);

            ctx.QueryCacheEnabled = false;
            Check("warmU", 1, 0, 0);

            ctx.QueryCacheEnabled = true;
            var (hitRows, hitBuilds, hitHits) = Read();
            Obs($"SHARDSEQ hit buildsDelta={hitBuilds} mapperHitsDelta={hitHits}");
            hitBuilds.Should().Be(0, "the cached read reuses the published mapper programs");
            hitHits.Should().BeGreaterThanOrEqualTo(1, "the cached read hits the mapper cache per bucket variant");
            hitRows.Should().BeEquivalentTo(expected);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class RawParams
    {
        public int Min { get; set; }
    }

    // #559 B-03 round 7 (B03-RAW-SOURCE-DUPLICATE-CANONICAL-VARIANT parametric case):
    // acceptance oracle — equivalent parameterized descriptions share ONE canonical
    // plan; values are re-read from the current call's parameters object on every hit.
    [Fact]
    public void RawSourceParametric_OnePublicationAcrossInstances()
    {
        QueryCommand<int> Command(RawParams p, string sql = "select id, value, name from b03_row where value >= @Min") => _context.FromSql(sql, p)
            .BindEntity<Row>(new[] { "id", "value", "name" })
            .OrderBy(x => x.Id)
            .Select(x => x.Id);

        (object Plan, List<int> Rows, int Publishes) Run(RawParams p, string sql = "select id, value, name from b03_row where value >= @Min", bool uncached = false)
        {
            var stages = new List<QueryIrDiagnostics.Stage>();
            using var scope = QueryIrDiagnostics.Observe(e => stages.Add(e.Stage));
            var command = Command(p, sql);
            if (uncached)
                command.Cache = false;
            var prep = _context.GetPreparedQueryCommand(command, false, true, CancellationToken.None);
            return (BoundQueryInvocation<int>.GetPlan(prep)!, prep.ToList(_context, new object[0]),
                stages.Count(s => s == QueryIrDiagnostics.Stage.PlanPublish));
        }

        var p1 = new RawParams { Min = 20 };
        var (planA1, rowsA1, pubA1) = Run(p1);
        rowsA1.Should().Equal(2, 3);
        pubA1.Should().Be(1, "the first parameterized preparation publishes once");

        var (planA2, rowsA2, pubA2) = Run(p1);
        rowsA2.Should().Equal(2, 3);
        planA2.Should().BeSameAs(planA1, "the same instance again hits the one canonical plan");
        pubA2.Should().Be(0);

        p1.Min = 30;
        var (planA3, rowsA3, pubA3) = Run(p1);
        rowsA3.Should().Equal(3); // the hit re-reads the mutated value from the live parameters object
        planA3.Should().BeSameAs(planA1);
        pubA3.Should().Be(0);

        var p2 = new RawParams { Min = 20 };
        var (planB, rowsB, pubB) = Run(p2);
        rowsB.Should().Equal(2, 3);
        planB.Should().BeSameAs(planA1, "a fresh instance with equivalent descriptors hits the same plan");
        pubB.Should().Be(0);

        var p3 = new RawParams { Min = 30 };
        var (planC, rowsC, pubC) = Run(p3);
        rowsC.Should().Equal(3); // a fresh instance binds its own current values on the shared plan
        planC.Should().BeSameAs(planA1);
        pubC.Should().Be(0);

        var (planOther, rowsOther, pubOther) = Run(p1, "select id, value, name from b03_row where value > @Min");
        rowsOther.Should().BeEmpty("value > 30 matches no seeded row (strict inequality variant)");
        planOther.Should().NotBeSameAs(planA1, "a different SQL description is its own variant");
        pubOther.Should().Be(1);

        var (planU, rowsU, pubU) = Run(p1, uncached: true);
        rowsU.Should().Equal(3);
        pubU.Should().Be(0, "the applicable fluent U publishes nothing");
        Obs($"RAWPARM7 publishesTotal={pubA1 + pubA2 + pubA3 + pubB + pubC + pubOther} samePlan={ReferenceEquals(planC, planA1)}");
    }
}
