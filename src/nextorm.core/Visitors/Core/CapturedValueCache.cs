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
/// </remarks>
internal sealed class CapturedValueCache
{
    // The cache of the render currently executing on this thread. A render enters its scope in
    // MakeSelect and restores the previous value on exit, so a nested render (a getter that executes a
    // query) never inherits an unrelated cache. Thread-static keeps the contract allocation-free: no
    // per-visitor field is added and an uncached render pays nothing.
    [ThreadStatic] private static CapturedValueCache? _current;

    private List<Entry>? _entries;

    // After the entry count passes the threshold, lookups switch from the linear list to a
    // closure-keyed index: a render with many distinct closures (each used once) otherwise pays
    // an O(n^2) scan for values that are never reused. Below the threshold the plain list keeps
    // the cache allocation-shaped exactly as before.
    private const int IndexThreshold = 32;

    private Dictionary<object, List<Entry>>? _byClosure;

    /// <summary>The cache of the render currently executing on this thread, or <see langword="null"/>.</summary>
    internal static CapturedValueCache? Current => _current;

    /// <summary>
    /// Makes <paramref name="cache"/> current for the duration of the returned scope and restores the
    /// previous cache on disposal. Passing <see langword="null"/> explicitly disables the cache for a
    /// nested render (parameter extraction, a raw override or a no-cache render).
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
    /// render. Falls back to the existing accessor for a member that has no closure root.
    /// </summary>
    /// <param name="node">The captured member access the visitor is about to fold into a parameter.</param>
    /// <param name="registry">The query registry used by the existing value accessor.</param>
    /// <param name="logger">The render logger, or <see langword="null"/>.</param>
    internal object? GetOrEvaluate(MemberExpression node, IQueryRegistry registry, ILogger? logger)
    {
        if (!TryGetClosure(node, out var closure) || closure is null)
            return ValueExpressionAccessor.Evaluate(node, registry, logger);

        if (_byClosure is not null)
        {
            if (_byClosure.TryGetValue(closure, out var bucket))
            {
                for (var i = 0; i < bucket.Count; i++)
                {
                    var entry = bucket[i];
                    if (ReferenceEquals(entry.Source, node) || entry.MatchesPath(node))
                        return entry.Value;
                }
            }
        }
        else if (_entries is { } entries)
        {
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (ReferenceEquals(entry.Source, node)
                    || (ReferenceEquals(entry.Closure, closure) && entry.MatchesPath(node)))
                {
                    return entry.Value;
                }
            }
        }

        var value = ValueExpressionAccessor.Evaluate(node, registry, logger);
        var created = new Entry(node, closure, BuildPath(node), value);
        if (_byClosure is not null)
        {
            if (!_byClosure.TryGetValue(closure, out var bucket))
                _byClosure[closure] = bucket = new List<Entry>();
            bucket.Add(created);
        }
        else
        {
            _entries ??= new List<Entry>(4);
            _entries.Add(created);
            if (_entries.Count > IndexThreshold)
                BuildIndex();
        }

        return value;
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

    // Outermost member first. MatchesPath walks the fresh node in the same order, so no allocation is
    // needed to compare a repeated occurrence.
    private static MemberInfo[] BuildPath(MemberExpression node)
    {
        var count = 0;
        for (Expression? current = node; current is MemberExpression; current = ((MemberExpression)current).Expression)
            count++;

        var path = new MemberInfo[count];
        var index = 0;
        for (Expression? current = node; current is MemberExpression member; current = member.Expression)
            path[index++] = member.Member;

        return path;
    }

    private sealed class Entry(Expression source, object? closure, MemberInfo[] path, object? value)
    {
        internal Expression Source { get; } = source;
        internal object? Closure { get; } = closure;
        internal object? Value { get; } = value;
        private MemberInfo[] Path { get; } = path;

        internal bool MatchesPath(MemberExpression node)
        {
            var index = 0;
            for (Expression? current = node; current is MemberExpression member; current = member.Expression)
            {
                if (index >= Path.Length || !ReferenceEquals(Path[index], member.Member))
                    return false;
                index++;
            }

            return index == Path.Length;
        }
    }
}
