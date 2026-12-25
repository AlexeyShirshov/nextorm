using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;
using Xunit;

// #558 B3 probes use CancellationToken.None where the token is not the variable
// under test, so xUnit1051's TestContext-token rule is not applicable here.
#pragma warning disable xUnit1051

namespace NextORM.Integration.Tests;

// #558 B3 round-3 narrow typed raw probe for ClickHouse (Memory table, tiny result sets):
// the direct typed ExecuteRaw entry into the changed preparation, avoiding the wide
// aggregate class whose server memory limits failed under host load in log 128.
public sealed class ClickHouse558RawTests : IDisposable
{
    [Table("b558raw_ch")]
    private sealed class Row
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public string? Name { get; set; }
    }

    private readonly ClickHouseDataContext _context;

    public ClickHouse558RawTests()
    {
        var route = Environment.GetEnvironmentVariable("NEXTORM_CLICKHOUSE_CONNECTION");
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(route),
            "Requires the external NEXTORM_CLICKHOUSE_CONNECTION route.");
        _context = new ClickHouseDataContext(route, new DataContextBuilder());
        ExecuteSetup("drop table if exists b558raw_ch");
        ExecuteSetup("create table b558raw_ch (id Int32, value Int32, name Nullable(String)) engine = Memory");
        ExecuteSetup("insert into b558raw_ch (id, value, name) values (1, 10, 'a'), (2, 20, null), (3, 30, 'c')");
        MapperCache.Clear();
    }

    public void Dispose()
    {
        ExecuteSetup("drop table if exists b558raw_ch");
        _context.Dispose();
    }

    private void ExecuteSetup(string sql)
    {
        using var result = _context.ExecuteRaw(sql);
    }

    private static long BuildsNow() => RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds;

    [Fact]
    public void ScalarAndEntity_MissHitUncached()
    {
        var builds0 = BuildsNow();
        using (var result = _context.ExecuteRaw("select value from b558raw_ch order by id"))
            result.Read<int>().Should().Equal(10, 20, 30);
        (BuildsNow() - builds0).Should().Be(1, "scalar miss compiles in typed preparation, before row consumption");

        var builds1 = BuildsNow();
        using (var result = _context.ExecuteRaw("select value from b558raw_ch order by id"))
        {
            result.Read<int>().Should().Equal(10, 20, 30);
            (BuildsNow() - builds1).Should().Be(0, "second scalar read of the same shape is a hit");
        }

        var builds2 = BuildsNow();
        using (var result = _context.ExecuteRaw("select id, name from b558raw_ch order by id"))
        {
            var rows = result.Read<Row>();
            rows.Select(r => r.Id).Should().Equal(1, 2, 3);
            rows[1].Name.Should().BeNull();
            (BuildsNow() - builds2).Should().Be(1, "entity miss compiles in typed preparation");
        }

        var builds3 = BuildsNow();
        using (var result = _context.ExecuteRaw("select id, name from b558raw_ch order by id"))
        {
            result.BypassRawMapperCache = true;
            result.Read<Row>().Select(r => r.Id).Should().Equal(1, 2, 3);
            (BuildsNow() - builds3).Should().Be(1, "uncached entity preparation builds without the cache");
        }
    }

    // Round 6: LA/CS/CA scalar consumers on this provider. Multi-set batches are not
    // probed here: the ClickHouse driver surfaces a single result set per query.
    [Fact]
    public async Task LazyAndCursor_ScalarPhase()
    {
        var builds0 = BuildsNow();
        using (var result = _context.ExecuteRaw("select value from b558raw_ch order by id"))
        {
            var enumerator = result.ReadAsync<int>().GetAsyncEnumerator();
            (BuildsNow() - builds0).Should().Be(0, "obtaining the lazy enumerable builds nothing");
            (await enumerator.MoveNextAsync()).Should().BeTrue();
            enumerator.Current.Should().Be(10);
            (BuildsNow() - builds0).Should().Be(1, "lazy program compiled at enumeration start, before the first row");
            var rest = new List<int>();
            while (await enumerator.MoveNextAsync())
                rest.Add(enumerator.Current);
            rest.Should().Equal(20, 30);
            await enumerator.DisposeAsync();
        }

        var builds1 = BuildsNow();
        using (var result = _context.ExecuteRaw("select value from b558raw_ch order by id"))
        {
            foreach (var set in result)
            {
                (BuildsNow() - builds1).Should().Be(0, "cursor yield prepares nothing before the set read");
                set.Read<int>().Should().Equal(10, 20, 30);
                (BuildsNow() - builds1).Should().Be(0, "cursor scalar read is a hit");
            }
        }

        using (var result = _context.ExecuteRaw("select value from b558raw_ch order by id"))
        {
            await foreach (var set in result)
            {
                var rows = new List<int>();
                await foreach (var v in set.ReadAsync<int>())
                    rows.Add(v);
                rows.Should().Equal(10, 20, 30);
            }
        }
    }

    // Round 7: entity LA/CS/CA consumers on this provider.
    [Fact]
    public async Task EntityLazyAndCursor_Phase()
    {
        MapperCache.Clear();
        var builds0 = BuildsNow();
        using (var result = _context.ExecuteRaw("select id, name from b558raw_ch order by id"))
        {
            var enumerator = result.ReadAsync<Row>().GetAsyncEnumerator();
            (BuildsNow() - builds0).Should().Be(0, "obtaining the lazy entity enumerable builds nothing");
            (await enumerator.MoveNextAsync()).Should().BeTrue();
            (BuildsNow() - builds0).Should().Be(1, "entity program compiled at enumeration start, before the first row");
            enumerator.Current.Id.Should().Be(1);
            await enumerator.DisposeAsync();
        }

        MapperCache.Clear();
        var builds1 = BuildsNow();
        using (var result = _context.ExecuteRaw("select id, name from b558raw_ch order by id"))
        {
            foreach (var set in result)
            {
                (BuildsNow() - builds1).Should().Be(0, "cursor yield prepares nothing");
                set.Read<Row>().Select(r => r.Id).Should().Equal(1, 2, 3);
                (BuildsNow() - builds1).Should().Be(1, "entity program compiled before the set's first row");
            }
        }

        MapperCache.Clear();
        var builds2 = BuildsNow();
        using (var result = _context.ExecuteRaw("select id, name from b558raw_ch order by id"))
        {
            await foreach (var set in result)
            {
                var rows = new List<Row>();
                await foreach (var row in set.ReadAsync<Row>())
                    rows.Add(row);
                rows.Select(r => r.Id).Should().Equal(1, 2, 3);
                rows[1].Name.Should().BeNull();
                (BuildsNow() - builds2).Should().Be(1, "async cursor entity program compiled once for the set");
            }
        }
    }

    // Round 7: R05 applicability probe. The ClickHouse server accepts a single query
    // per request, so a two-statement multi-set batch must be rejected at execution
    // (executed proof of inapplicability, not an assumption from the driver shape).
    [Fact]
    public void MultiSet_BatchRejectedByServer()
    {
        Exception? caught = null;
        try
        {
            _context.ExecuteRaw("select value from b558raw_ch order by id; select id from b558raw_ch order by id");
        }
        catch (Exception ex)
        {
            caught = ex;
        }

        caught.Should().NotBeNull("the server rejects multi-statement batches (single query per request)");
    }
}
