using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;
using Xunit;

namespace NextORM.Integration.Tests;

// #559 B-02 B02-LIVE-IDENTITY-clickhouse: ClickHouse has no identity function by
// provider contract (SupportsIdentityFunction is false; EnsureIdentityFunctionSupported
// refuses ReturningIdentity<T>() before any SQL). The contractual outcome is the same
// NotSupportedException on f168f38f and the candidate — parity by refusal, not by value.
#pragma warning disable xUnit1051

public sealed class ClickHouse559IdentityTests : IDisposable
{
    [Table("b559_ch")]
    private sealed class Row
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public string? Name { get; set; }
    }

    private readonly ClickHouseDataContext _context;

    public ClickHouse559IdentityTests()
    {
        var route = Environment.GetEnvironmentVariable("NEXTORM_CLICKHOUSE_CONNECTION");
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(route),
            "Requires the external NEXTORM_CLICKHOUSE_CONNECTION route.");
        _context = new ClickHouseDataContext(route, new DataContextBuilder());
        ExecuteSetup("drop table if exists b559_ch");
        ExecuteSetup("create table b559_ch (id Int32, value Int32, name Nullable(String)) engine = Memory");
        MapperCache.Clear();
    }

    public void Dispose()
    {
        ExecuteSetup("drop table if exists b559_ch");
        _context.Dispose();
    }

    private void ExecuteSetup(string sql)
    {
        using var result = _context.ExecuteRaw(sql);
    }

    [Fact]
    public void IdentityFunctionInsert_RefusedByProviderContract()
    {
        FluentActions.Invoking(() => _context.CreateInsertBuilder<Row>()
                .Value(x => x.Value, 60)
                .ReturningIdentity<long>()
                .Single())
            .Should().Throw<NotSupportedException>(
                "ClickHouse provides no identity function; ReturningIdentity(x => x.Id) is the contractual form");
    }
}
