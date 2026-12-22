using FluentAssertions;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

/// <summary>
/// Pins the refcount behind shared PgInline engines: contexts for one data directory share a
/// single engine instance, the factory runs once per live key, and the engine is disposed when
/// the last acquisition for its key is released. The live engine round-trip is covered by the
/// integration suite; this pins the sharing arithmetic without an engine.
/// </summary>
public class PgInlineSharedEngineTests
{
    [Fact]
    public void Acquire_SameKeyTwice_ShouldOpenOnceAndReturnTheSameEngine()
    {
        var opens = 0;
        var registry = new EngineRefCount<FakeEngine>(key =>
        {
            opens++;
            return new FakeEngine(key);
        });

        var first = registry.Acquire("dir-a");
        var second = registry.Acquire("dir-a");

        opens.Should().Be(1);
        second.Should().BeSameAs(first);
    }

    [Fact]
    public void Acquire_DifferentKeys_ShouldOpenSeparateEngines()
    {
        var registry = new EngineRefCount<FakeEngine>(key => new FakeEngine(key));

        var a = registry.Acquire("dir-a");
        var b = registry.Acquire("dir-b");

        b.Should().NotBeSameAs(a);
    }

    [Fact]
    public void Release_ShouldDisposeTheEngineOnlyWhenTheLastReferenceIsReleased()
    {
        var registry = new EngineRefCount<FakeEngine>(key => new FakeEngine(key));
        var first = registry.Acquire("dir-a");
        registry.Acquire("dir-a");

        registry.Release("dir-a");
        first.DisposeCount.Should().Be(0);

        registry.Release("dir-a");
        first.DisposeCount.Should().Be(1);

        registry.Release("dir-a");
        first.DisposeCount.Should().Be(1);
    }

    [Fact]
    public void Acquire_AfterFullRelease_ShouldOpenAFreshEngine()
    {
        var opens = 0;
        var registry = new EngineRefCount<FakeEngine>(key =>
        {
            opens++;
            return new FakeEngine(key);
        });

        var first = registry.Acquire("dir-a");
        registry.Release("dir-a");
        var second = registry.Acquire("dir-a");

        opens.Should().Be(2);
        second.Should().NotBeSameAs(first);
    }

    private sealed class FakeEngine(string key) : IDisposable
    {
        public string Key { get; } = key;

        public int DisposeCount { get; private set; }

        public void Dispose() => DisposeCount++;
    }
}
