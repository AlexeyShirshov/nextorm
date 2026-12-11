using FluentAssertions;

namespace NextORM.Core.Tests;

/// <summary>
/// Phase 4a ownership contract: the captured-value cache is scoped to one render on the current
/// thread. A nested render that opts out must not inherit the outer cache, and the outer cache must be
/// restored when the nested scope ends.
/// </summary>
public class CapturedValueCacheScopeTests
{
    [Fact]
    public void NestedScope_ShouldRestoreTheOuterCache()
    {
        var outer = new CapturedValueCache();
        CapturedValueCache.Current.Should().BeNull("no render is active");

        using (CapturedValueCache.Enter(outer))
        {
            CapturedValueCache.Current.Should().BeSameAs(outer);

            using (CapturedValueCache.Enter(null))
            {
                CapturedValueCache.Current.Should().BeNull("a nested opt-out render must not inherit the outer cache");
            }

            CapturedValueCache.Current.Should().BeSameAs(outer, "the outer render resumes with its own cache");
        }

        CapturedValueCache.Current.Should().BeNull("the outer scope restores the previous state");
    }
}
