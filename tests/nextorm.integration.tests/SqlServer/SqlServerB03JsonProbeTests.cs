using System.ComponentModel.DataAnnotations.Schema;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using NextORM.Core;
using NextORM.SqlServer;
using Xunit;

namespace NextORM.Integration.Tests;

// #559 B-03 round 2 probes use CancellationToken.None where the token is not the
// variable under test, so xUnit1051's TestContext-token rule is not applicable.
#pragma warning disable xUnit1051

/// <summary>
/// #559 B-03 round 2 live SQL Server receipt distinguishing the two JSON-stream
/// transports: a flat entity projection is COPY-served by native FOR JSON (no
/// managed row writer is ever compiled or consulted, in any cache mode), while a
/// scalar projection always takes the managed writer (published on miss, reused
/// on hit, neither consulted nor published when uncached).
/// </summary>
public sealed class SqlServerB03JsonProbeTests : IDisposable
{
    [Table("b03_ms_json_row")]
    private sealed class Row
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public string? Name { get; set; }
    }

    private readonly SqlServerDataContext _context;
    private readonly ITestOutputHelper _output;

    public SqlServerB03JsonProbeTests(ITestOutputHelper output)
    {
        _output = output;
        var route = Environment.GetEnvironmentVariable("NEXTORM_SQLSERVER_CONNECTION");
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(route),
            "Requires the external NEXTORM_SQLSERVER_CONNECTION route.");
        _context = new SqlServerDataContext(route, new DataContextBuilder());
        ExecuteSetup("if object_id('b03_ms_json_row') is not null drop table b03_ms_json_row");
        ExecuteSetup("create table b03_ms_json_row (id int identity(1,1) primary key, value int, name nvarchar(100))");
        ExecuteSetup("insert into b03_ms_json_row (value, name) values (10, 'a'), (20, null), (30, 'c')");
        QueryPlanStore.Clear();
        _context.PurgeQueryCache();
        MapperCache.Clear();
        _context.TerminalPlanCacheForTesting.Clear();
    }

    public void Dispose()
    {
        ExecuteSetup("if object_id('b03_ms_json_row') is not null drop table b03_ms_json_row");
        _context.Dispose();
    }

    private void ExecuteSetup(string sql)
    {
        using var result = _context.ExecuteRaw(sql);
    }

    private void Obs(string line)
    {
        _output.WriteLine(line);
        Console.Out.WriteLine(line);
    }

    private string WriteEntityJson(bool uncached = false)
    {
        var command = _context.From<Row>().OrderBy(x => x.Id).Select(x => new { x.Id, x.Value, x.Name });
        if (uncached)
            command.Cache = false;
        using var buffer = new MemoryStream();
        command.WriteJson(buffer);
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private string WriteScalarJson(bool uncached = false)
    {
        var command = _context.From<Row>().OrderBy(x => x.Id).Select(x => x.Id);
        if (uncached)
            command.Cache = false;
        using var buffer = new MemoryStream();
        command.WriteJson(buffer);
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    [Fact]
    public void JsonNative_OnWrittenEntity_NeverTouchesManagedWriterCache()
    {
        var cache = _context.JsonRowWriterCacheForTesting;

        var payload = WriteEntityJson();
        Obs($"MSJSONPROBE native payload={payload} entries={cache.EntryCount} compilations={cache.CompilationCount}");
        using (var doc = JsonDocument.Parse(payload))
        {
            doc.RootElement.ValueKind.Should().Be(JsonValueKind.Array,
                "FOR JSON serves one server-produced document array");
            doc.RootElement.GetArrayLength().Should().Be(3);
            doc.RootElement[0].GetProperty("Id").GetInt32().Should().Be(1);
            doc.RootElement[0].GetProperty("Value").GetInt32().Should().Be(10);
            doc.RootElement[1].GetProperty("Name").ValueKind.Should().Be(JsonValueKind.Null);
        }
        cache.EntryCount.Should().Be(0, "the native FOR JSON path never compiles or publishes a managed row writer");
        cache.CompilationCount.Should().Be(0);

        // Hit and both U switches on the native path: still no managed writer.
        WriteEntityJson().Should().Be(payload);
        WriteEntityJson(uncached: true).Should().Be(payload);
        _context.QueryCacheEnabled = false;
        try
        {
            WriteEntityJson().Should().Be(payload);
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }
        cache.EntryCount.Should().Be(0);
        cache.CompilationCount.Should().Be(0);
    }

    [Fact]
    public void JsonManaged_OnScalarProjection_UsesWriterCacheModes()
    {
        var cache = _context.JsonRowWriterCacheForTesting;

        var uncachedFirst = WriteScalarJson(uncached: true);
        cache.EntryCount.Should().Be(0, "an uncached first call must not publish the managed writer");
        cache.CompilationCount.Should().Be(0);

        var miss = WriteScalarJson();
        miss.Should().Be(uncachedFirst);
        Obs($"MSJSONPROBE managed payload={miss} entries={cache.EntryCount} compilations={cache.CompilationCount}");
        cache.EntryCount.Should().Be(1, "the managed miss publishes the row writer");
        cache.CompilationCount.Should().Be(1);

        WriteScalarJson().Should().Be(miss);
        cache.CompilationCount.Should().Be(1, "the managed hit reuses the compiled writer");

        WriteScalarJson(uncached: true).Should().Be(miss);
        cache.EntryCount.Should().Be(1);
        cache.CompilationCount.Should().Be(1, "the uncached managed call neither looks up nor publishes");

        _context.QueryCacheEnabled = false;
        try
        {
            WriteScalarJson().Should().Be(miss);
            cache.EntryCount.Should().Be(1);
            cache.CompilationCount.Should().Be(1);
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }
    }
}
