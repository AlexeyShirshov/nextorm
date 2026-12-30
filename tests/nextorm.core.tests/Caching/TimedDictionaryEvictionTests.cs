using System.Linq.Expressions;
using System.Reflection;
using FluentAssertions;

namespace NextORM.Core.Tests;

/// <summary>
/// Deterministic tests for the test-only sliding-expiration hook. They mutate the process-wide
/// <see cref="DataSessionCache.CacheSlidingExpiration"/>, so they join the "Query cache controls"
/// collection that serializes every test touching the cache controls.
/// </summary>
[Collection("Query cache controls")]
public class TimedDictionaryEvictionTests
{
    private sealed class EvictionMarker;

    private static TimeSpan WithWindow()
    {
        var previous = DataSessionCache.CacheSlidingExpiration;
        DataSessionCache.CacheSlidingExpiration = TimeSpan.FromMilliseconds(1000);
        return previous;
    }

    /// <summary>
    /// Entity type private to the five-cache scenario. Keying the scenario on a type no other test
    /// mentions is what makes the fact order-independent: a seeder that populates a shared entity while
    /// the sliding window is disabled can no longer hand this scenario an untimed entry it reuses.
    /// </summary>
    private sealed class EvictionWindowEntity
    {
        public int Id { get; set; }
    }

    /// <summary>Key marker for the untimed-semantics control; used by no other scenario.</summary>
    private sealed class UntimedEntryMarker;

    private sealed class FluentShardKeyRow
    {
        public int TenantId { get; set; }
    }

    [Fact]
    public void Expiration_ShouldNotDropAFluentShardKey()
    {
        var previous = WithWindow();
        try
        {
            var router = new ShardRouter(new ShardTopology(8));
            using var context = new InMemoryDataSession();
            context.From<FluentShardKeyRow>(map => map.HasShardKey(x => x.TenantId));

            DataSessionCache.ExpireTimedEntriesForTesting();

            router.IsSharded(typeof(FluentShardKeyRow)).Should().BeTrue();
            router.GetShardKey(typeof(FluentShardKeyRow)).Select(property => property.Name)
                .Should().Equal(nameof(FluentShardKeyRow.TenantId));
        }
        finally
        {
            DataSessionCache.Metadata.Remove(typeof(FluentShardKeyRow));
            DataSessionCache.CacheSlidingExpiration = previous;
        }
    }

    private sealed record FiveCacheKeys(
        Type MetadataKey,
        Type TvpKey,
        Type SelectKey,
        ExpressionKey ExpressionsKey,
        ExpressionKey InValuesKey);

    /// <summary>
    /// The five keys the hermetic scenario owns. Both expression identities mention the private entity,
    /// so no unrelated <c>x =&gt; x + 1</c> cache entry can collide with them.
    /// </summary>
    private static FiveCacheKeys CreateFiveCacheKeys() => new(
        typeof(EvictionWindowEntity),
        typeof(EvictionWindowEntity),
        typeof(EvictionWindowEntity),
        new ExpressionKey((Expression<Func<EvictionWindowEntity, int>>)(x => x.Id), new QueryProvider()),
        new ExpressionKey((Expression<Func<EvictionWindowEntity, int>>)(x => x.Id + 1), new QueryProvider()));

    /// <summary>
    /// The five-cache aging scenario. Ownership of every key is asserted <b>before</b> anything is
    /// inserted: a pre-existing entry is a leaked seeder and fails loudly, it is never cleared to pass.
    /// The window is armed before creation, the real <c>From&lt;T&gt;()</c> metadata path seeds the
    /// metadata key, the four remaining keys are inserted through the production cache surface, all five
    /// are asserted present, aged, and asserted absent. The window is restored and the process-wide
    /// caches are cleared in the <c>finally</c>; <paramref name="observeAfterAging"/> runs after the
    /// absence assertions and before that cleanup so a control can inspect the surviving entries.
    /// </summary>
    private static void RunFiveCacheScenario(Action<FiveCacheKeys>? observeAfterAging = null)
    {
        var previous = DataSessionCache.CacheSlidingExpiration;
        try
        {
            var keys = CreateFiveCacheKeys();

            DataSessionCache.Metadata.ContainsKey(keys.MetadataKey).Should().BeFalse(
                "Metadata[EvictionWindowEntity] must be owned by this scenario; a previous test left it cached");
            DataSessionCache.TvpMetadata.ContainsKey(keys.TvpKey).Should().BeFalse(
                "TvpMetadata[EvictionWindowEntity] must be owned by this scenario; a previous test left it cached");
            DataSessionCache.SelectListCache.ContainsKey(keys.SelectKey).Should().BeFalse(
                "SelectListCache[EvictionWindowEntity] must be owned by this scenario; a previous test left it cached");
            DataSessionCache.ExpressionsCache.ContainsKey(keys.ExpressionsKey).Should().BeFalse(
                "ExpressionsCache[EvictionWindowEntity.Id] must be owned by this scenario; a previous test left it cached");
            DataSessionCache.InValuesCache.ContainsKey(keys.InValuesKey).Should().BeFalse(
                "InValuesCache[EvictionWindowEntity.Id + 1] must be owned by this scenario; a previous test left it cached");

            DataSessionCache.CacheSlidingExpiration = TimeSpan.FromMilliseconds(1000);

            using var ctx = new InMemoryDataSession();
            ctx.Data[typeof(EvictionWindowEntity)] = new EvictionWindowEntity[] { new() { Id = 1 } };
            ctx.From<EvictionWindowEntity>();

            DataSessionCache.Metadata.ContainsKey(keys.MetadataKey).Should().BeTrue(
                "the real From<EvictionWindowEntity>() metadata path seeds the metadata cache");
            DataSessionCache.TvpMetadata[keys.TvpKey] = DataSessionCache.Metadata[keys.MetadataKey];
            DataSessionCache.SelectListCache[keys.SelectKey] = [];
            DataSessionCache.ExpressionsCache[keys.ExpressionsKey] = (Func<EvictionWindowEntity, int>)(x => x.Id);
            DataSessionCache.InValuesCache[keys.InValuesKey] = _ => null;

            DataSessionCache.Metadata.ContainsKey(keys.MetadataKey).Should().BeTrue(
                "metadata is present before aging");
            DataSessionCache.TvpMetadata.ContainsKey(keys.TvpKey).Should().BeTrue(
                "TVP metadata is present before aging");
            DataSessionCache.SelectListCache.ContainsKey(keys.SelectKey).Should().BeTrue(
                "the select list is present before aging");
            DataSessionCache.ExpressionsCache.ContainsKey(keys.ExpressionsKey).Should().BeTrue(
                "the compiled expression delegate is present before aging");
            DataSessionCache.InValuesCache.ContainsKey(keys.InValuesKey).Should().BeTrue(
                "the in-values accessor is present before aging");

            DataSessionCache.ExpireTimedEntriesForTesting();

            DataSessionCache.Metadata.ContainsKey(keys.MetadataKey).Should().BeFalse();
            DataSessionCache.TvpMetadata.ContainsKey(keys.TvpKey).Should().BeFalse();
            DataSessionCache.SelectListCache.ContainsKey(keys.SelectKey).Should().BeFalse();
            DataSessionCache.ExpressionsCache.ContainsKey(keys.ExpressionsKey).Should().BeFalse();
            DataSessionCache.InValuesCache.ContainsKey(keys.InValuesKey).Should().BeFalse();

            observeAfterAging?.Invoke(keys);
        }
        finally
        {
            DataSessionCache.CacheSlidingExpiration = previous;
            DataSessionCache.Clear();
        }
    }

    [Fact]
    public void ExpireEntriesForTesting_Should_Age_Timed_Entry_For_Next_Read()
    {
        var previous = WithWindow();
        try
        {
            var dict = new TimedDictionary<int, string>();
            dict[1] = "one";
            dict.ContainsKey(1).Should().BeTrue();

            dict.ExpireEntriesForTesting();

            dict.ContainsKey(1).Should().BeFalse();
            dict.TryGetValue(1, out _).Should().BeFalse();
        }
        finally
        {
            DataSessionCache.CacheSlidingExpiration = previous;
        }
    }

    [Fact]
    public void ExpireEntriesForTesting_Zero_Ttl_Should_Not_Age()
    {
        var previous = WithWindow();
        try
        {
            var dict = new TimedDictionary<int, string>();
            dict[1] = "one";

            DataSessionCache.CacheSlidingExpiration = TimeSpan.Zero;
            dict.ExpireEntriesForTesting();
            DataSessionCache.CacheSlidingExpiration = TimeSpan.FromMilliseconds(1000);

            // If the hook aged the entry anyway, the next read would now cross the re-armed window.
            dict.ContainsKey(1).Should().BeTrue();
        }
        finally
        {
            DataSessionCache.CacheSlidingExpiration = previous;
        }
    }

    [Fact]
    public void ExpireEntriesForTesting_Empty_Dictionary_Is_NoOp()
    {
        var previous = WithWindow();
        try
        {
            var dict = new TimedDictionary<int, string>();

            dict.ExpireEntriesForTesting();

            dict.Count.Should().Be(0);
        }
        finally
        {
            DataSessionCache.CacheSlidingExpiration = previous;
        }
    }

    [Fact]
    public void ExpireEntriesForTesting_Ages_All_Timed_Entries()
    {
        var previous = WithWindow();
        try
        {
            var dict = new TimedDictionary<int, string>();
            dict[1] = "a";
            dict[2] = "b";
            dict[3] = "c";

            dict.ExpireEntriesForTesting();

            dict.ContainsKey(1).Should().BeFalse();
            dict.ContainsKey(2).Should().BeFalse();
            dict.ContainsKey(3).Should().BeFalse();
        }
        finally
        {
            DataSessionCache.CacheSlidingExpiration = previous;
        }
    }

    [Fact]
    public void ExpireEntriesForTesting_Should_Age_Without_Removing()
    {
        var previous = WithWindow();
        try
        {
            var dict = new TimedDictionary<int, string>();
            dict[1] = "one";

            dict.ExpireEntriesForTesting();

            // Age-only: the raw entry is still present; the next read performs the removal.
            dict.Remove(1).Should().BeTrue();
            dict.ContainsKey(1).Should().BeFalse();
        }
        finally
        {
            DataSessionCache.CacheSlidingExpiration = previous;
        }
    }

    [Fact]
    public void ExpireEntriesForTesting_Should_Expire_Value_And_Nullable_Payloads()
    {
        var previous = WithWindow();
        try
        {
            var values = new TimedDictionary<int, int>();
            values[7] = 42;
            var nullable = new TimedDictionary<int, int?>();
            nullable[7] = null;

            values.ExpireEntriesForTesting();
            nullable.ExpireEntriesForTesting();

            values.TryGetValue(7, out _).Should().BeFalse();
            nullable.TryGetValue(7, out _).Should().BeFalse();
        }
        finally
        {
            DataSessionCache.CacheSlidingExpiration = previous;
        }
    }

    [Fact]
    public void ExpireTimedEntriesForTesting_Should_Age_All_Five_ProcessWide_Caches()
        => RunFiveCacheScenario();

    [Fact]
    public void ExpireTimedEntriesForTesting_Should_Not_Touch_Plain_Stores_Or_PlanStore()
    {
        const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;

        var plainMetadata = (IDictionary<Type, byte>)typeof(DataSessionCache)
            .GetField("_autoPublishedJunctionMetadata", PrivateStatic)!
            .GetValue(null)!;
        var filterAccessors = (IDictionary<string, Func<IDataSession, object>>)typeof(DataSessionCache)
            .GetField("_queryFilterContextAccessors", PrivateStatic)!
            .GetValue(null)!;
        var storeField = typeof(QueryPlanStore).GetField("_store", PrivateStatic)!;

        var accessor = (Func<IDataSession, object>)(_ => new object());
        plainMetadata.Clear();
        filterAccessors.Clear();
        plainMetadata[typeof(TimedDictionaryEvictionTests)] = 0;
        filterAccessors["sentinel"] = accessor;

        var plainMetadataCount = plainMetadata.Count;
        var filterAccessorsCount = filterAccessors.Count;
        var storeBefore = storeField.GetValue(null);

        var previous = WithWindow();
        try
        {
            DataSessionCache.SelectListCache[typeof(EvictionMarker)] = [];
            DataSessionCache.SelectListCache.ContainsKey(typeof(EvictionMarker)).Should().BeTrue();

            DataSessionCache.ExpireTimedEntriesForTesting();

            // Timed store IS aged/evicted by the hook (contrast row).
            DataSessionCache.SelectListCache.ContainsKey(typeof(EvictionMarker)).Should().BeFalse();

            // The two plain (non-timed) ConcurrentDictionary stores are not cleared nor aged.
            plainMetadata.Count.Should().Be(plainMetadataCount);
            plainMetadata[typeof(TimedDictionaryEvictionTests)].Should().Be(0);
            filterAccessors.Count.Should().Be(filterAccessorsCount);
            filterAccessors["sentinel"].Should().BeSameAs(accessor);

            // QueryPlanStore is not invalidated by the hook.
            storeField.GetValue(null).Should().BeSameAs(storeBefore);

            // The hook delegates only to the five timed stores (DataSessionCache.cs:151-155).
        }
        finally
        {
            DataSessionCache.CacheSlidingExpiration = previous;
            plainMetadata.Clear();
            filterAccessors.Clear();
            DataSessionCache.Clear();
        }
    }

    /// <summary>
    /// A2 control: a real retained seeder (the shared <see cref="SimpleEntity"/> entry, created while the
    /// window is disabled) stays live and the private scenario still ages all five of its own keys. This
    /// pins the amplifier as intended product behaviour rather than concealing it.
    /// </summary>
    [Fact]
    public void T342_RetainedSeeder_Should_Not_AffectPrivateScenario()
    {
        var previous = DataSessionCache.CacheSlidingExpiration;
        CachedPreparationRecipeTests? seeder = null;
        try
        {
            DataSessionCache.CacheSlidingExpiration = TimeSpan.Zero;
            seeder = new CachedPreparationRecipeTests();
            seeder.Recipe_BareEntitySelect_IsNotProbed();

            DataSessionCache.Metadata.ContainsKey(typeof(SimpleEntity)).Should().BeTrue(
                "the retained real seeder stores an untimed SimpleEntity entry while the window is disabled");

            RunFiveCacheScenario(keys =>
            {
                DataSessionCache.Metadata.ContainsKey(typeof(SimpleEntity)).Should().BeTrue(
                    "an entry created under a zero window is untimed and must survive the scenario's aging");
                DataSessionCache.Metadata.ContainsKey(keys.MetadataKey).Should().BeFalse(
                    "the scenario's own key is still aged even while the unrelated untimed entry survives");
            });
        }
        finally
        {
            if (seeder is not null)
                ((object)seeder as IDisposable)?.Dispose();
            DataSessionCache.CacheSlidingExpiration = previous;
            DataSessionCache.Clear();
        }
    }

    /// <summary>
    /// A2 control: an entry inserted while the window is <see cref="TimeSpan.Zero"/> stays untimed after
    /// the window is enabled. The insertion-time timing rule is the documented behaviour; this test pins
    /// it so the scenario's repair is never mistaken for a product change.
    /// </summary>
    [Fact]
    public void T342_UntimedEntry_Should_StayLive_AfterWindowEnabled()
    {
        var previous = DataSessionCache.CacheSlidingExpiration;
        try
        {
            DataSessionCache.CacheSlidingExpiration = TimeSpan.Zero;
            var marker = typeof(UntimedEntryMarker);
            DataSessionCache.SelectListCache[marker] = [];
            DataSessionCache.SelectListCache.ContainsKey(marker).Should().BeTrue(
                "the entry is inserted through the production cache surface while the window is zero");

            DataSessionCache.CacheSlidingExpiration = TimeSpan.FromMilliseconds(1000);
            DataSessionCache.ExpireTimedEntriesForTesting();

            DataSessionCache.SelectListCache.ContainsKey(marker).Should().BeTrue(
                "an entry created under a zero window is untimed by design; enabling the window does not retroactively time it");
        }
        finally
        {
            DataSessionCache.CacheSlidingExpiration = previous;
            DataSessionCache.Clear();
        }
    }

    /// <summary>
    /// A2 control: the scenario's private expression identities never touch the original
    /// <c>x =&gt; x + 1</c> entries. Sentinels installed under that identity must keep their exact
    /// delegate instances through the scenario's insert/age cycle.
    /// </summary>
    [Fact]
    public void T342_NoCollateralOverwrite_Should_KeepSentinelDelegates()
    {
        var previous = DataSessionCache.CacheSlidingExpiration;
        try
        {
            DataSessionCache.CacheSlidingExpiration = TimeSpan.Zero;
            var sentinelKey = new ExpressionKey((Expression<Func<int, int>>)(x => x + 1), new QueryProvider());
            Func<int, int> expressionSentinel = x => x + 41;
            Func<object?, object?> inValuesSentinel = _ => "t342-sentinel";
            DataSessionCache.ExpressionsCache[sentinelKey] = expressionSentinel;
            DataSessionCache.InValuesCache[sentinelKey] = inValuesSentinel;

            RunFiveCacheScenario(_ =>
            {
                DataSessionCache.ExpressionsCache[sentinelKey].Should().BeSameAs(
                    expressionSentinel,
                    "the scenario owns private entity identities and must never overwrite the original x => x + 1 delegate");
                DataSessionCache.InValuesCache[sentinelKey].Should().BeSameAs(
                    inValuesSentinel,
                    "the scenario owns private entity identities and must never overwrite the original x => x + 1 accessor");
            });
        }
        finally
        {
            DataSessionCache.CacheSlidingExpiration = previous;
            DataSessionCache.Clear();
        }
    }

    /// <summary>
    /// A2 control: contaminating each owned key in turn fails the scenario setup with that key's own
    /// ownership diagnostic - a named setup failure, never a silent clear or overwrite.
    /// </summary>
    [Fact]
    public void T342_OwnedKeyContamination_Should_FailWithNamedKey()
    {
        var previous = DataSessionCache.CacheSlidingExpiration;
        var staleMetadata = DataSessionExtensions.ResolveMetadata(null, typeof(UntimedEntryMarker));
        try
        {
            (string Cache, Action<FiveCacheKeys> Prepopulate, string Expected)[] probes =
            [
                ("Metadata",
                    keys => DataSessionCache.Metadata[keys.MetadataKey] = staleMetadata,
                    "Metadata[EvictionWindowEntity] must be owned by this scenario"),
                ("TvpMetadata",
                    keys => DataSessionCache.TvpMetadata[keys.TvpKey] = staleMetadata,
                    "TvpMetadata[EvictionWindowEntity] must be owned by this scenario"),
                ("SelectListCache",
                    keys => DataSessionCache.SelectListCache[keys.SelectKey] = [],
                    "SelectListCache[EvictionWindowEntity] must be owned by this scenario"),
                ("ExpressionsCache",
                    keys => DataSessionCache.ExpressionsCache[keys.ExpressionsKey] = (Func<EvictionWindowEntity, int>)(x => x.Id),
                    "ExpressionsCache[EvictionWindowEntity.Id] must be owned by this scenario"),
                ("InValuesCache",
                    keys => DataSessionCache.InValuesCache[keys.InValuesKey] = _ => null,
                    "InValuesCache[EvictionWindowEntity.Id + 1] must be owned by this scenario"),
            ];

            foreach (var (cache, prepopulate, expected) in probes)
            {
                DataSessionCache.Clear();
                prepopulate(CreateFiveCacheKeys());

                var thrown = FluentActions.Invoking(() => RunFiveCacheScenario())
                    .Should().Throw<Exception>(
                        $"a leftover {cache} entry must fail the scenario setup instead of being cleared")
                    .Which;

                thrown.Message.Should().Contain(
                    expected,
                    $"the setup failure names the contaminated {cache} cache");
            }
        }
        finally
        {
            DataSessionCache.CacheSlidingExpiration = previous;
            DataSessionCache.Clear();
        }
    }
}
