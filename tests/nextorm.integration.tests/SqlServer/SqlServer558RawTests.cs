using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.SqlServer;
using Xunit;

// #558 B3 probes use CancellationToken.None where the token is not the variable
// under test, so xUnit1051's TestContext-token rule is not applicable here.
#pragma warning disable xUnit1051

namespace NextORM.Integration.Tests;

// #558 B3 round-3 narrow typed raw probes for the SQL Server provider branch
// (MapColumnExpression override). Compile-only while the wslc route is down; execution
// requires the authenticated NEXTORM_SQLSERVER_CONNECTION route.
public sealed class SqlServer558RawTests : IDisposable
{
    [Table("b558raw_ms")]
    private sealed class Row
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public string? Name { get; set; }
    }

    private readonly SqlServerDataContext _context;

    public SqlServer558RawTests()
    {
        var route = Environment.GetEnvironmentVariable("NEXTORM_SQLSERVER_CONNECTION");
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(route),
            "Requires the external NEXTORM_SQLSERVER_CONNECTION route.");
        _context = new SqlServerDataContext(route, new DataContextBuilder());
        ExecuteSetup("if object_id('b558raw_ms') is not null drop table b558raw_ms");
        ExecuteSetup("create table b558raw_ms (id int primary key, value int, name nvarchar(100))");
        ExecuteSetup("insert into b558raw_ms (id, value, name) values (1, 10, 'a'), (2, 20, null), (3, 30, 'c')");
        MapperCache.Clear();
    }

    public void Dispose()
    {
        ExecuteSetup("drop table b558raw_ms");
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
        using (var result = _context.ExecuteRaw("select value from b558raw_ms order by id"))
            result.Read<int>().Should().Equal(10, 20, 30);
        (BuildsNow() - builds0).Should().Be(1, "scalar miss compiles in typed preparation, before row consumption");

        var builds1 = BuildsNow();
        using (var result = _context.ExecuteRaw("select value from b558raw_ms order by id"))
        {
            result.Read<int>().Should().Equal(10, 20, 30);
            (BuildsNow() - builds1).Should().Be(0, "second scalar read of the same shape is a hit");
        }

        var builds2 = BuildsNow();
        using (var result = _context.ExecuteRaw("select value from b558raw_ms order by id"))
        {
            result.BypassRawMapperCache = true;
            result.Read<int>().Should().Equal(10, 20, 30);
            (BuildsNow() - builds2).Should().Be(1, "uncached scalar preparation builds without the cache");
        }

        var builds3 = BuildsNow();
        using (var result = _context.ExecuteRaw("select id, name from b558raw_ms order by id"))
        {
            var rows = result.Read<Row>();
            rows.Select(r => r.Id).Should().Equal(1, 2, 3);
            rows[1].Name.Should().BeNull();
            (BuildsNow() - builds3).Should().Be(1, "entity miss compiles in typed preparation");
        }

        var builds4 = BuildsNow();
        using (var result = _context.ExecuteRaw("select id, name from b558raw_ms order by id"))
        {
            result.BypassRawMapperCache = true;
            result.Read<Row>().Select(r => r.Id).Should().Equal(1, 2, 3);
            (BuildsNow() - builds4).Should().Be(1, "uncached entity preparation builds without the cache");
        }
    }

    // Round 6: LA/CS/CA scalar consumers on this provider (only the differing routes;
    // the S miss/hit/U cells above are not repeated).
    [Fact]
    public async Task LazyAndCursor_ScalarPhase()
    {
        var builds0 = BuildsNow();
        using (var result = _context.ExecuteRaw("select value from b558raw_ms order by id"))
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
        using (var result = _context.ExecuteRaw("select value from b558raw_ms order by id"))
        {
            foreach (var set in result)
            {
                (BuildsNow() - builds1).Should().Be(0, "cursor yield prepares nothing before the set read");
                set.Read<int>().Should().Equal(10, 20, 30);
                (BuildsNow() - builds1).Should().Be(0, "cursor scalar read is a hit");
            }
        }

        using (var result = _context.ExecuteRaw("select value from b558raw_ms order by id"))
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

    // Round 6: two result sets in one raw batch on this provider.
    [Fact]
    public void MultiSet_TwoSets_ScalarThenEntity()
    {
        using (var result = _context.ExecuteRaw(
            "select value from b558raw_ms order by id; select id, name from b558raw_ms order by id"))
        {
            result.Read<int>().Should().Equal(10, 20, 30);
            var rows = result.Read<Row>();
            rows.Select(r => r.Id).Should().Equal(1, 2, 3);
            rows[1].Name.Should().BeNull();
        }
    }

    // Round 7: entity LA/CS/CA consumers on this provider (entity S above covers the
    // provider column mapping; these sections cover the differing consumer routes).
    [Fact]
    public async Task EntityLazyAndCursor_Phase()
    {
        MapperCache.Clear();
        var builds0 = BuildsNow();
        using (var result = _context.ExecuteRaw("select id, name from b558raw_ms order by id"))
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
        using (var result = _context.ExecuteRaw("select id, name from b558raw_ms order by id"))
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
        using (var result = _context.ExecuteRaw("select id, name from b558raw_ms order by id"))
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

    // Round 7: multi-set cursor traversal (sync and async) on this provider.
    [Fact]
    public async Task MultiSet_CursorTraversal_SyncAndAsync()
    {
        using (var result = _context.ExecuteRaw(
            "select value from b558raw_ms order by id; select id, name from b558raw_ms order by id"))
        {
            var seen = new List<string>();
            foreach (var set in result)
            {
                if (seen.Count == 0)
                    set.Read<int>().Should().Equal(10, 20, 30);
                else
                    set.Read<Row>().Select(r => r.Id).Should().Equal(1, 2, 3);
                seen.Add("set");
            }

            seen.Should().HaveCount(2, "both sets traversed by the sync cursor");
        }

        using (var result = _context.ExecuteRaw(
            "select value from b558raw_ms order by id; select id, name from b558raw_ms order by id"))
        {
            var sets = 0;
            await foreach (var set in result)
            {
                if (sets == 0)
                {
                    var rows = new List<int>();
                    await foreach (var v in set.ReadAsync<int>())
                        rows.Add(v);
                    rows.Should().Equal(10, 20, 30);
                }
                else
                {
                    var rows = new List<Row>();
                    await foreach (var r in set.ReadAsync<Row>())
                        rows.Add(r);
                    rows.Select(r => r.Id).Should().Equal(1, 2, 3);
                }

                sets++;
            }

            sets.Should().Be(2, "both sets traversed by the async cursor");
        }
    }
}
