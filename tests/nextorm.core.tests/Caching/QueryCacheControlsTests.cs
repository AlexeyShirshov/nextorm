using FluentAssertions;

namespace NextORM.Core.Tests;

/// <summary>
/// Serializes the tests that mutate the process-wide <see cref="DataSessionCache"/> state (clearing it
/// or changing its sliding expiration) with the rest of the suite.
/// </summary>
[CollectionDefinition("Query cache controls", DisableParallelization = true)]
public sealed class QueryCacheControlsCollection;

/// <summary>
/// Tests for the first-class cache controls: process-wide <see cref="DataSessionCache.Clear"/>,
/// context-level disabling through <see cref="DataSessionBuilder.UseQueryCache"/> /
/// <see cref="InMemoryDataSession.QueryCacheEnabled"/>, and sliding expiration. The disabling path must
/// never mutate the sticky <see cref="QueryCommand.Cache"/> flag (see AGENTS.md).
/// </summary>
[Collection("Query cache controls")]
public class QueryCacheControlsTests : IDisposable
{
    private sealed class ClearMarker;
    private sealed class SlidingExpirationMarker;
    private sealed class RefreshMarker;

    private static InMemoryDataSession CreateContext()
    {
        var ctx = new InMemoryDataSession();
        ctx.Data[typeof(SimpleEntity)] = new SimpleEntity[] { new() { Id = 1 } };
        return ctx;
    }

    [Fact]
    public void Clear_Should_Empty_ProcessWide_Caches()
    {
        using var ctx = CreateContext();
        ctx.From<SimpleEntity>();

        DataSessionCache.SelectListCache[typeof(ClearMarker)] = [];
        DataSessionCache.Metadata.ContainsKey(typeof(SimpleEntity)).Should().BeTrue();

        DataSessionCache.Clear();

        DataSessionCache.SelectListCache.ContainsKey(typeof(ClearMarker)).Should().BeFalse();
        DataSessionCache.Metadata.ContainsKey(typeof(SimpleEntity)).Should().BeFalse();
    }

    [Fact]
    public void Enabled_QueryCache_Should_Reuse_Prepared_Command()
    {
        using var ctx = CreateContext();
        var command = ctx.From<SimpleEntity>().Select(x => x.Id);

        var first = ctx.GetPreparedQueryCommand(command, createEnumerator: false, storeInCache: true, TestContext.Current.CancellationToken);
        var second = ctx.GetPreparedQueryCommand(command, createEnumerator: false, storeInCache: true, TestContext.Current.CancellationToken);

        second.Should().BeSameAs(first);
    }

    [Fact]
    public void Disabled_QueryCache_Should_Rebuild_Without_Mutating_Command_Cache_Flag()
    {
        using var ctx = CreateContext();
        ctx.QueryCacheEnabled = false;
        var command = ctx.From<SimpleEntity>().Select(x => x.Id);
        command.Cache.Should().BeTrue();

        var first = ctx.GetPreparedQueryCommand(command, createEnumerator: false, storeInCache: true, TestContext.Current.CancellationToken);
        var second = ctx.GetPreparedQueryCommand(command, createEnumerator: false, storeInCache: true, TestContext.Current.CancellationToken);

        second.Should().NotBeSameAs(first);
        command.Cache.Should().BeTrue();
    }

    [Fact]
    public void StoreInCache_False_Should_Not_Mutate_Command_Cache_Flag()
    {
        using var ctx = CreateContext();
        var command = ctx.From<SimpleEntity>().Select(x => x.Id);

        ctx.GetPreparedQueryCommand(command, createEnumerator: false, storeInCache: false, TestContext.Current.CancellationToken);

        command.Cache.Should().BeTrue();
    }

    // A captured scalar Contains must not mutate the persistent command policy when the call is prepared
    // without caching (the InMemory fixture cannot establish the SQL regression; the SQLite D199 suite
    // does that).
    [Fact]
    public void CapturedScalarContains_PrepareWithoutCaching_ShouldPreserveCommandPolicy()
    {
        using var ctx = CreateContext();
        var values = new List<int> { 1 };
        var command = ctx.From<SimpleEntity>().Where(x => values.Contains(x.Id)).Select(x => x.Id);

        ctx.GetPreparedQueryCommand(command, createEnumerator: false, storeInCache: false, TestContext.Current.CancellationToken);

        command.Cache.Should().BeTrue(
            "preparing a captured scalar Contains without caching must not mutate the persistent command policy");
        values[0] = 2;
        ctx.GetPreparedQueryCommand(command, createEnumerator: false, storeInCache: false, TestContext.Current.CancellationToken);
        command.Cache.Should().BeTrue();
    }

    // An explicitly disabled caller policy is authoritative and must not be re-enabled by preparing a
    // captured scalar Contains.
    [Fact]
    public void CapturedScalarContains_ShouldRespectExplicitDisabledPolicy()
    {
        using var ctx = CreateContext();
        var values = new List<int> { 1 };
        var command = ctx.From<SimpleEntity>().Where(x => values.Contains(x.Id)).Select(x => x.Id);
        command.Cache = false;

        ctx.GetPreparedQueryCommand(command, createEnumerator: false, storeInCache: true, TestContext.Current.CancellationToken);

        command.Cache.Should().BeFalse(
            "an explicitly disabled cache policy must not be re-enabled by preparing a captured scalar Contains");
        values = [2, 3];
        ctx.GetPreparedQueryCommand(command, createEnumerator: false, storeInCache: true, TestContext.Current.CancellationToken);
        command.Cache.Should().BeFalse();
    }

    [Fact]
    public void UseQueryCache_False_Should_Disable_Plan_Cache()
    {
        new DataSessionBuilder().UseQueryCache(false).QueryCacheEnabled.Should().BeFalse();
        new DataSessionBuilder().UseQueryCache().QueryCacheEnabled.Should().BeTrue();
    }

    [Fact]
    public void UseCacheSlidingExpiration_Should_Set_Global_Window()
    {
        var previous = DataSessionCache.CacheSlidingExpiration;
        try
        {
            var ttl = TimeSpan.FromSeconds(5);

            new DataSessionBuilder().UseCacheSlidingExpiration(ttl);

            DataSessionCache.CacheSlidingExpiration.Should().Be(ttl);
        }
        finally
        {
            DataSessionCache.CacheSlidingExpiration = previous;
        }
    }

    [Fact]
    public void UseCacheSlidingExpiration_Negative_ShouldThrow()
    {
        var act = () => new DataSessionBuilder().UseCacheSlidingExpiration(TimeSpan.FromMilliseconds(-1));

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void SlidingExpiration_Should_Evict_After_Ttl()
    {
        DataSessionCache.CacheSlidingExpiration = TimeSpan.FromMilliseconds(200);
        try
        {
            var key = typeof(SlidingExpirationMarker);
            DataSessionCache.SelectListCache[key] = [];
            DataSessionCache.SelectListCache.ContainsKey(key).Should().BeTrue();

            Thread.Sleep(400);

            DataSessionCache.SelectListCache.ContainsKey(key).Should().BeFalse();
        }
        finally
        {
            DataSessionCache.CacheSlidingExpiration = TimeSpan.Zero;
            DataSessionCache.Clear();
        }
    }

    [Fact]
    public void SlidingExpiration_Should_Refresh_On_Read()
    {
        DataSessionCache.CacheSlidingExpiration = TimeSpan.FromMilliseconds(400);
        try
        {
            var key = typeof(RefreshMarker);
            DataSessionCache.SelectListCache[key] = [];

            Thread.Sleep(250);
            DataSessionCache.SelectListCache.ContainsKey(key).Should().BeTrue();
            Thread.Sleep(250);

            DataSessionCache.SelectListCache.ContainsKey(key).Should().BeTrue();
        }
        finally
        {
            DataSessionCache.CacheSlidingExpiration = TimeSpan.Zero;
            DataSessionCache.Clear();
        }
    }

    /// <summary>
    /// Every test here populates the process-wide <see cref="DataSessionCache"/> (metadata, select lists,
    /// expressions) under the default zero window, which marks the entries permanently untimed. xUnit
    /// disposes a fresh instance after each test, so clearing here hands the next test — and, in this
    /// collection, <see cref="TimedDictionaryEvictionTests"/> — an empty cache. Without it the eviction
    /// test's aging hook cannot age a leftover entry and the suite becomes order-dependent (#328, C02).
    /// </summary>
    public void Dispose() => DataSessionCache.Clear();
}
