using System.Collections.Concurrent;
using System.Data.Common;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// Process-wide store of compatible implicit SQL plans. The context type and normalized structural
/// key determine compatibility; each holder manages execution state by exact connection.
/// </summary>
/// <remarks>
/// Lookups compare immutable bucket snapshots. A publication retries if another writer changed its
/// bucket, so no structural equality callback runs inside a dictionary lock. Clear replaces both
/// indices together.
/// </remarks>
internal static class QueryPlanStore
{
    private static Store _store = new();

    private sealed class Store
    {
        internal readonly ConcurrentDictionary<(Type ContextType, int Hash), Bucket<CandidateReference<Entry>>> Plans = new();
        internal readonly ConcurrentDictionary<int, Bucket<CandidateReference<RawCandidate>>> Raw = new();
        // Only the live command's memoized key owns the opaque entry, and only that entry owns
        // its raw candidate. Neither hash index roots a caller-owned graph.
        internal readonly ConditionalWeakTable<QueryPlan, Entry> WeakOwners = new();
    }

    private sealed class Bucket<T>
    {
        private T[] _entries = [];

        internal T[] Entries => Volatile.Read(ref _entries);

        internal bool TryReplace(T[] previous, T[] next)
            => ReferenceEquals(Interlocked.CompareExchange(ref _entries, next, previous), previous);
    }

    // A repeated command can memoize the stored key and skip structural comparison.
    internal sealed class Entry(Type contextType, QueryPlan plan, IDbCommandHolder holder)
    {
        internal Type ContextType { get; } = contextType;
        internal QueryPlan Plan { get; } = plan;
        internal IDbCommandHolder Holder { get; } = holder;
        internal RawCandidate? Raw;
    }

    private readonly struct CandidateReference<T> where T : class
    {
        private readonly T? _strong;
        private readonly WeakReference<T>? _weak;

        internal CandidateReference(T candidate, bool weak)
        {
            if (weak)
                _weak = new WeakReference<T>(candidate);
            else
                _strong = candidate;
        }

        internal T? Get()
            => _weak is null ? _strong : _weak.TryGetTarget(out var candidate) ? candidate : null;
    }

    /// <summary>
    /// One published pre-preparation candidate: the raw descriptor captured before ordinary
    /// preparation, the normalized plan key, the holder, and the prepared graph to stage. The graph
    /// must be separate when the normalized key uses comparison-only expressions.
    /// </summary>
    internal sealed class RawCandidate(Type contextType, QueryPlan plan, IDbCommandHolder holder, QueryCommand.RawShape shape, QueryCommand recipe, InvocationSlotBinder? binder)
    {
        internal Type ContextType { get; } = contextType;
        internal QueryPlan Plan { get; } = plan;
        internal IDbCommandHolder Holder { get; } = holder;
        internal QueryCommand.RawShape Shape { get; } = shape;
        internal QueryCommand Recipe { get; } = recipe;

        /// <summary>
        /// The invocation-slot binder of this candidate, or <see langword="null"/> when the parameter
        /// set is not the provable captured-scalar subset (the hit keeps the guarded refresh recipe).
        /// </summary>
        internal InvocationSlotBinder? Binder { get; } = binder;

        internal void ApplyTo(QueryCommand command) =>
            command.ApplyPreparationFrom(Recipe, Shape);
    }

    // The single logical plan search (issue #546): exactly one bucket snapshot is read per
    // admitted call. The fingerprint probe (core/streaming-requested cells) accepts the first
    // entry whose stored program can be shared with the candidate shape, falling back within
    // the same snapshot to plan equality (weak-owner sharing via RetainMatch). The plan-hash
    // probe (raw-SQL / rendered-shape cells) matches by candidate equality in its hash bucket.
    // The caller has already completed the command's IR, so this is the first factual plan
    // search of the preparation, never an analysis-time probe.
    internal static bool Search(Type contextType, QueryCommand command, PackedShapeTokens? shape, QueryPlan candidate,
        bool fingerprintProbe, out IDbCommandHolder? holder, out QueryPlan? storedPlan)
    {
        holder = null;
        storedPlan = null;
        var store = Volatile.Read(ref _store);
        var key = fingerprintProbe ? shape!.Fingerprint : candidate.GetHashCode();
        if (!store.Plans.TryGetValue((contextType, key), out var bucket))
            return false;

        if (fingerprintProbe)
        {
            foreach (var reference in bucket.Entries)
            {
                if (reference.Get() is { } entry && entry.Plan.CanShareProgram(command, shape!))
                {
                    holder = entry.Holder;
                    storedPlan = entry.Plan;
                    return true;
                }

            }

            // #559 B-02 round 11: a flagged render-first variant in this bucket is the
            // same canonical variant as the fingerprint candidate (stamp + fingerprint
            // determine its SQL); share it instead of publishing a duplicate cell.
            foreach (var reference in bucket.Entries)
            {
                var entry = reference.Get();
                if (entry is null)
                    continue;
                if (entry.Plan.SharesCanonicalVariantWith(candidate))
                {
                    holder = entry.Holder;
                    storedPlan = entry.Plan;
                    return true;
                }
            }
        }

        if (Find(bucket.Entries, candidate) is { } existing)
        {
            var match = RetainMatch(store, bucket, candidate, existing);
            holder = match.Holder;
            storedPlan = match.Plan;
            return true;
        }

        return false;
    }

    internal static bool TryGet(Type contextType, QueryPlan plan, out IDbCommandHolder? holder, out QueryPlan? storedPlan)
    {
        using var probe = QueryActivities.Source.StartActivity(QueryActivities.CacheProbe);
        return TryGetCore(contextType, plan, out holder, out storedPlan);
    }

    // This verifies ownership for an artifact written after execution, not a preparation probe.
    internal static bool TryGetForArtifactPublication(Type contextType, QueryPlan plan)
        => TryGetCore(contextType, plan, out _, out _);

    private static bool TryGetCore(Type contextType, QueryPlan plan, out IDbCommandHolder? holder, out QueryPlan? storedPlan)
    {
        var store = Volatile.Read(ref _store);
        if (plan.RequiresWeakOwner && store.WeakOwners.TryGetValue(plan, out var registered)
            && registered.ContextType == contextType)
        {
            holder = registered.Holder;
            storedPlan = registered.Plan;
            return true;
        }

        if (store.Plans.TryGetValue((contextType, plan.BucketKey), out var bucket)
            && Find(bucket.Entries, plan) is { } existing)
        {
            var match = RetainMatch(store, bucket, plan, existing);
            holder = match.Holder;
            storedPlan = match.Plan;
            return true;
        }

        holder = null;
        storedPlan = null;
        return false;
    }

    internal static (QueryPlan Plan, IDbCommandHolder Holder) Set(Type contextType, QueryPlan plan, IDbCommandHolder holder)
        => Set(contextType, plan, holder, out _);

    internal static (QueryPlan Plan, IDbCommandHolder Holder) Set(Type contextType, QueryPlan plan, IDbCommandHolder holder, out bool published)
    {
        published = false;
        var store = Volatile.Read(ref _store);
        var bucket = store.Plans.GetOrAdd((contextType, plan.BucketKey),
            static _ => new Bucket<CandidateReference<Entry>>());
        var candidate = new Entry(contextType, plan, holder);
        while (true)
        {
            var entries = bucket.Entries;
            if (Find(entries, plan) is { } existing)
            {
                var match = RetainMatch(store, bucket, plan, existing);
                return (match.Plan, match.Holder);
            }

            // Another writer may publish after this scan. In that case compare against the new
            // bucket rather than replacing the winner and leaving its aliases pointing elsewhere.
            if (TryPublish(store, bucket, entries, candidate))
            {
                published = true;
                return (plan, holder);
            }
        }
    }

    private static Entry? Find(CandidateReference<Entry>[] entries, QueryPlan plan, bool identityOnly = false)
    {
        foreach (var reference in entries)
        {
            if (reference.Get() is { } entry
                && (ReferenceEquals(entry.Plan, plan)
                    || !identityOnly && (entry.Plan.Equals(plan) || entry.Plan.SharesCanonicalVariantWith(plan))))
                return entry;
        }

        return null;
    }

    private static Entry RetainMatch(Store store, Bucket<CandidateReference<Entry>> bucket, QueryPlan plan, Entry match)
    {
        if (!match.Plan.RequiresWeakOwner || ReferenceEquals(plan, match.Plan))
            return match;

        // Memoizing the winning weak key would retain the previous command's opaque state. Attach
        // the current command's own comparison snapshot to the same holder instead.
        var current = new Entry(match.ContextType, plan.GetSqlCacheVersion(), match.Holder);
        Entry retained;
        while (true)
        {
            var entries = bucket.Entries;
            if (Find(entries, current.Plan, identityOnly: true) is { } existing)
            {
                retained = existing;
                break;
            }
            if (TryPublish(store, bucket, entries, current))
            {
                retained = current;
                break;
            }
        }
        GC.KeepAlive(match);
        return retained;
    }

    private static bool TryPublish(Store store, Bucket<CandidateReference<Entry>> bucket, CandidateReference<Entry>[] previous, Entry entry)
    {
        var next = new List<CandidateReference<Entry>>(previous.Length + 1);
        foreach (var reference in previous)
        {
            if (reference.Get() is not null)
                next.Add(reference);
        }

        var weak = entry.Plan.RequiresWeakOwner;
        next.Add(new CandidateReference<Entry>(entry, weak));
        if (!bucket.TryReplace(previous, next.ToArray()))
            return false;

        if (weak)
            store.WeakOwners.TryAdd(entry.Plan, entry);
        return true;
    }

    /// <summary>
    /// Matches the raw structure within its hash bucket and verifies that the alias still names an
    /// owned normalized holder.
    /// </summary>
    internal static bool TryGetRaw(Type contextType, QueryCommand.RawShape shape, QueryCommand comparerSource, out RawCandidate? match)
    {
        using var probe = QueryActivities.Source.StartActivity(QueryActivities.CacheProbe);
        match = null;

        var store = Volatile.Read(ref _store);
        if (!store.Raw.TryGetValue(shape.Fingerprint, out var bucket))
            return false;

        foreach (var reference in bucket.Entries)
        {
            if (reference.Get() is not { } candidate || candidate.ContextType != contextType
                || !candidate.Shape.Matches(shape, comparerSource)
                || !Owns(store, contextType, candidate.Plan, candidate.Holder))
                continue;

            if (!ReferenceEquals(Volatile.Read(ref _store), store))
                return false;

            match = candidate;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Publishes a raw alias for the canonical normalized holder. The invocation binder is built from
    /// the published capture slots; its absence only keeps the hit on the guarded refresh recipe.
    /// </summary>
    internal static bool SetRaw(
        Type contextType,
        QueryPlan plan,
        IDbCommandHolder holder,
        QueryCommand.RawShape shape,
        QueryCommand comparerSource,
        IReadOnlyList<Parameter>? parameters,
        DbParameterCollection? dbCommandParams)
    {
        var store = Volatile.Read(ref _store);
        if (GetOwner(store, contextType, plan) is not { } owner || !ReferenceEquals(owner.Holder, holder)
            || shape.SnapshotForReplay(comparerSource) is not { } snapshot)
            return false;

        // The probe walk does not materialise the capture slots (they are a publication artefact).
        // Record them now, from the same canonical occurrence order the live handles used.
        if (snapshot.Captures is null)
            _ = snapshot.TryBuildCaptures();
        var binder = InvocationSlotBinder.TryCreate(snapshot, parameters, dbCommandParams);
        // A type-keyed receiver must be supplied by the current invocation.
        // Never publish a structural alias without a proven one-to-one binder.
        if (snapshot.StructuralClosureMarkers
            && (plan.RequiresWeakOwner || !snapshot.IsStructurallyPublishable(binder)))
            return false;
        // The store must never root a caller closure; the binder holds only types, members and names.
        snapshot.ReleaseHandles();

        var recipe = plan.NeedsSeparateRawRecipe || !ReferenceEquals(snapshot, shape)
            ? comparerSource.CloneForRawRecipe(snapshot) : plan.QueryCommand;
        var candidate = new RawCandidate(contextType, plan, holder, snapshot, recipe, binder);
        var indexed = new CandidateReference<RawCandidate>(candidate, plan.RequiresWeakOwner);
        var bucket = store.Raw.GetOrAdd(shape.Fingerprint, static _ => new Bucket<CandidateReference<RawCandidate>>());

        while (true)
        {
            var entries = bucket.Entries;
            var next = new List<CandidateReference<RawCandidate>>(entries.Length + 1);
            foreach (var reference in entries)
            {
                if (reference.Get() is not { } existing)
                    continue;
                if (existing.ContextType == contextType && existing.Shape.Matches(shape, comparerSource))
                    return false;
                next.Add(reference);
            }

            next.Add(indexed);
            if (bucket.TryReplace(entries, next.ToArray()))
            {
                if (plan.RequiresWeakOwner)
                    Volatile.Write(ref owner.Raw, candidate);
                return true;
            }
        }
    }

    /// <summary>
    /// Publishes a raw alias without an invocation binder. Test/diagnostic entry point; the production
    /// call passes the miss-time parameter set so the binder can be built.
    /// </summary>
    internal static bool SetRaw(
        Type contextType,
        QueryPlan plan,
        IDbCommandHolder holder,
        QueryCommand.RawShape shape,
        QueryCommand comparerSource)
        => SetRaw(contextType, plan, holder, shape, comparerSource, parameters: null, dbCommandParams: null);

    private static bool Owns(Store store, Type contextType, QueryPlan plan, IDbCommandHolder holder)
        => ReferenceEquals(GetOwner(store, contextType, plan)?.Holder, holder);

    private static Entry? GetOwner(Store store, Type contextType, QueryPlan plan)
        => store.Plans.TryGetValue((contextType, plan.GetHashCode()), out var bucket)
            ? Find(bucket.Entries, plan, identityOnly: true) : null;

    internal static void Clear() => Interlocked.Exchange(ref _store, new Store());

    internal static IEnumerable<IDbCommandHolder> Values
    {
        get
        {
            var seen = new HashSet<IDbCommandHolder>(ReferenceEqualityComparer.Instance);
            foreach (var bucket in Volatile.Read(ref _store).Plans.Values)
            {
                foreach (var reference in bucket.Entries)
                {
                    if (reference.Get() is { } entry && seen.Add(entry.Holder))
                        yield return entry.Holder;
                }
            }
        }
    }
}
