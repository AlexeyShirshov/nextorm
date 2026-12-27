using System.Linq.Expressions;
using System.Reflection;
using Microsoft.Extensions.Logging;

namespace NextORM.Core;

/// <summary>
/// Per-render cache of captured scalar members. The first occurrence of a captured member evaluates it
/// once; every later occurrence of the same closure member reuses that value, so one execution reads
/// each captured expression at most once. This is the evaluation contract the cache-hit binder already
/// follows, applied to the miss-time SQL render.
/// </summary>
/// <remarks>
/// The cache is render-local: it is created by one preparation call, shared by the visitors of that
/// render (including nested statements), and never enters a plan, a command or a cache. It holds the
/// source expressions and their evaluated values only for the duration of the render, so a closure is
/// never retained after preparation.
/// <para>
/// A member is identified by its live closure instance plus the member path from that instance. The
/// closure instance is compared by reference: two different closures of the same compiler-generated
/// type that expose the same member path are distinct captures and keep distinct values, matching the
/// parameter identity the renderer already uses. A member without a constant closure root is evaluated
/// as before and is not cached.
/// </para>
/// <para>
/// When the cache carries a <see cref="QueryAnalysis"/>, a node that matches an IR capture slot is
/// read from that slot's receiver through a cached, receiver-independent accessor.
/// The read stays lazy — it happens only when the visitor reaches the node — so occurrences a render
/// never reaches (short-circuited branches included) are never read, and no unrelated getter runs.
/// </para>
/// </remarks>
internal sealed class CapturedValueCache
{
    // The cache of the render currently executing on this thread. A render enters its scope in
    // MakeSelect and restores the previous value on exit, so a nested render (a getter that executes a
    // query) never inherits an unrelated cache.
    [ThreadStatic] private static CapturedValueCache? _current;

    // The IR capture slots of the command being rendered, or null for a direct render without an
    // analysis (the parameterless cache). Slot index i addresses Captures[i] and Handles[i] of the
    // same analysis; the receivers are the exact closure instances the identity walk recorded.
    private readonly QueryAnalysis? _analysis;

    // #556 (a11): values already captured for this prepared execution, keyed by slot
    // descriptor. A deferred batch re-renders its steps per execution, but its captured
    // inputs were frozen at Prepare() time; a slot present here is served from the frozen
    // value instead of reading the live getter again (the render then overwrites nothing —
    // the frozen value IS the value this execution must bind).
    private readonly IReadOnlyDictionary<ParameterSlotKey, object?>? _frozenCaptures;

    private List<Entry>? _entries;

    // After the entry count passes the threshold, lookups switch from the linear list to a
    // closure-keyed index: a render with many distinct closures (each used once) otherwise pays
    // an O(n^2) scan for values that are never reused. Below the threshold the plain list keeps
    // the cache allocation-shaped exactly as before.
    private const int IndexThreshold = 32;

    private Dictionary<object, List<Entry>>? _byClosure;

    /// <summary>Creates a cache without IR capture slots: every member keeps the legacy evaluation.</summary>
    internal CapturedValueCache()
    {
    }

    /// <summary>
    /// Creates a cache that reads captured members through the IR capture slots of
    /// <paramref name="analysis"/>. A <see langword="null"/> analysis behaves exactly like the
    /// parameterless cache.
    /// </summary>
    /// <param name="analysis">The analysis of the command being rendered, or <see langword="null"/>.</param>
    internal CapturedValueCache(QueryAnalysis? analysis) => _analysis = analysis;

    internal CapturedValueCache(QueryAnalysis? analysis, IReadOnlyDictionary<ParameterSlotKey, object?>? frozenCaptures)
    {
        _analysis = analysis;
        _frozenCaptures = frozenCaptures;
    }

    /// <summary>The cache of the render currently executing on this thread, or <see langword="null"/>.</summary>
    internal static CapturedValueCache? Current => _current;

    /// <summary>
    /// Makes <paramref name="cache"/> current for the duration of the returned scope and restores the
    /// previous cache on disposal. Passing <see langword="null"/> explicitly disables the cache for a
    /// nested render.
    /// </summary>
    internal static Scope Enter(CapturedValueCache? cache) => new(cache);

    internal readonly struct Scope : IDisposable
    {
        private readonly CapturedValueCache? _previous;

        internal Scope(CapturedValueCache? cache)
        {
            _previous = _current;
            _current = cache;
        }

        public void Dispose() => _current = _previous;
    }

    /// <summary>
    /// Returns the value of a captured member, evaluating it only on its first occurrence in this
    /// render. A node matching an IR capture slot is read from the slot's receiver along the slot's
    /// member path (see the class remarks); every other member falls back to the existing accessor.
    /// </summary>
    /// <param name="node">The captured member access the visitor is about to fold into a parameter.</param>
    /// <param name="registry">The query registry used by the existing value accessor.</param>
    /// <param name="logger">The render logger, or <see langword="null"/>.</param>
    internal object? GetOrEvaluate(MemberExpression node, IQueryRegistry registry, ILogger? logger)
    {
        if (_analysis is { } analysis
            && analysis.TryGetSlot(node, out var slot))
            return ReadSlot(analysis, slot, registry);

        if (_frozenCaptures is not null
            && ParameterSlotKey.TryCreate(node) is { } frozenKey
            && _frozenCaptures.TryGetValue(frozenKey, out var frozenValue))
            return frozenValue;

        // A translator can still synthesize members that have no authored capture slot.
        if (!TryGetClosure(node, out var closure) || closure is null)
            return ValueExpressionAccessor.Evaluate(node, registry, logger);

        if (FindEntry(closure, node, irPath: null) is { } cached)
            return cached.Value;

        var legacyValue = ValueExpressionAccessor.Evaluate(node, registry, logger);
        AddEntry(new Entry(node, closure, BuildPath(node), legacyValue));
        return legacyValue;
    }

    internal object? ReadSlot(QueryAnalysis analysis, int slot, IQueryRegistry registry)
    {
        var capture = analysis.Captures[slot];
        if (_frozenCaptures is not null
            && _frozenCaptures.TryGetValue(new ParameterSlotKey(capture.ClosureType, capture.Path), out var frozenValue))
        {
            (analysis.SlotReadValues ??= [])[slot] = frozenValue;
            return frozenValue;
        }

        var receiver = analysis.Handles[slot] ?? throw new NullReferenceException();
        // The cache identity is the RES slot descriptor when the preparation result carries one
        // (issue #542), so slot reads do not touch analysis.SlotSources; the value itself always
        // comes from the descriptor path walk over the live receiver.
        object sourceKey = analysis.Result is { } result && (uint)slot < (uint)result.Slots.Length
            ? result.Slots[slot]
            : analysis.SlotSources[slot];
        if (FindEntry(receiver, sourceKey, capture.Path) is { } hit)
        {
            (analysis.SlotReadValues ??= [])[slot] = hit.Value;
            return hit.Value;
        }
        var value = ValueExpressionAccessor.ReadSlot(capture, receiver, registry);
        (analysis.SlotReadValues ??= [])[slot] = value;
        AddEntry(new Entry(sourceKey, receiver, capture.Path, value));
        return value;
    }

    // One lookup for both routes, so an IR entry dedups a later legacy occurrence (and vice versa):
    // the closure instance is the bucket/scan key by reference, then the source node itself or the
    // closure-down member path decides the hit. A null irPath means the caller's path comes from
    // the node, matched without allocating.
    private Entry? FindEntry(object closure, object node, MemberInfo[]? irPath)
    {
        if (_byClosure is not null)
        {
            if (!_byClosure.TryGetValue(closure, out var bucket))
                return null;

            for (var i = 0; i < bucket.Count; i++)
            {
                var entry = bucket[i];
                if (ReferenceEquals(entry.Source, node)
                    || (irPath is not null ? entry.MatchesPath(irPath) : node is MemberExpression memberNode && entry.Matches(memberNode)))
                    return entry;
            }

            return null;
        }

        if (_entries is not { } entries)
            return null;

        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (ReferenceEquals(entry.Source, node)
                || (ReferenceEquals(entry.Closure, closure)
                    && (irPath is not null ? entry.MatchesPath(irPath) : node is MemberExpression memberNode && entry.Matches(memberNode))))
            {
                return entry;
            }
        }

        return null;
    }

    private void AddEntry(Entry entry)
    {
        if (_byClosure is not null)
        {
            if (!_byClosure.TryGetValue(entry.Closure!, out var bucket))
                _byClosure[entry.Closure!] = bucket = new List<Entry>();
            bucket.Add(entry);
            return;
        }

        _entries ??= new List<Entry>(4);
        _entries.Add(entry);
        if (_entries.Count > IndexThreshold)
            BuildIndex();
    }

    private void BuildIndex()
    {
        _byClosure = new Dictionary<object, List<Entry>>(ReferenceEqualityComparer.Instance);
        foreach (var entry in _entries!)
        {
            if (!_byClosure.TryGetValue(entry.Closure!, out var bucket))
                _byClosure[entry.Closure!] = bucket = new List<Entry>();
            bucket.Add(entry);
        }

        _entries = null;
    }

    // A captured member always ends at a constant closure instance; a static/ambient member has no
    // such root and keeps the existing evaluation (and its existing repetition) unchanged.
    private static bool TryGetClosure(MemberExpression node, out object? closure)
    {
        Expression? current = node.Expression;
        while (current is MemberExpression member)
            current = member.Expression;

        if (current is ConstantExpression constant)
        {
            closure = constant.Value;
            return true;
        }

        closure = null;
        return false;
    }

    // Closure-down order — the innermost member (directly on the closure) first — the same order
    // ShapeCapture.Path records, so legacy and IR entries compare through one path representation.
    // Matches walks a fresh node outermost-first against the reversed tail of this array.
    private static MemberInfo[] BuildPath(MemberExpression node)
    {
        var count = 0;
        for (Expression? current = node; current is MemberExpression; current = ((MemberExpression)current).Expression)
            count++;

        var path = new MemberInfo[count];
        var index = count;
        for (Expression? current = node; current is MemberExpression member; current = member.Expression)
            path[--index] = member.Member;

        return path;
    }

    private sealed class Entry(object source, object? closure, MemberInfo[] path, object? value)
    {
        internal object Source { get; } = source;
        internal object? Closure { get; } = closure;
        internal object? Value { get; } = value;
        // Closure-down order: Path[0] is the member read directly from the closure instance.
        private MemberInfo[] Path { get; } = path;

        internal bool MatchesPath(MemberInfo[] closureDownPath)
        {
            if (closureDownPath.Length != Path.Length)
                return false;

            for (var i = 0; i < Path.Length; i++)
            {
                if (!ReferenceEquals(Path[i], closureDownPath[i]))
                    return false;
            }

            return true;
        }

        internal bool Matches(MemberExpression node)
        {
            var length = 0;
            for (Expression? current = node; current is MemberExpression; current = ((MemberExpression)current).Expression)
                length++;

            if (length != Path.Length)
                return false;

            var index = Path.Length;
            for (Expression? current = node; current is MemberExpression member; current = member.Expression)
            {
                if (!ReferenceEquals(Path[--index], member.Member))
                    return false;
            }

            return true;
        }
    }
}
