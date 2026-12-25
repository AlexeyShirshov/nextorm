using System.Collections.Concurrent;
using System.Data;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// Internal hit-path observability for the row-read program (issue #553, OQ-553-2). The counters
/// distinguish the three outcomes at the mapper-cache points without any public API surface:
/// a first build compiles the read program from the layout descriptors, a hit reuses the compiled
/// delegate, and a rebuild compiles again for a shape key that was already built before (for
/// example after <see cref="MapperCache.Clear"/>). Keys are the cache keys' own string forms, so
/// the seen-set grows only with distinct built shapes.
/// </summary>
internal static class RowMaterializerCounters
{
    private static readonly ConcurrentDictionary<string, byte> SeenBuildKeys = new();

    internal static long Builds;
    internal static long Hits;
    internal static long Rebuilds;

    /// <summary>
    /// Number of times a plan row materializer delegate built through the planner was invoked
    /// (#558): incremented by the counting wrapper the planner installs around every delegate it
    /// hands to a prepared command, so a read slice can be bound to the delegate actually being
    /// called per row rather than to its compilation alone.
    /// </summary>
    internal static long Invocations;

    internal static void RecordInvocation() => Interlocked.Increment(ref Invocations);

    private static readonly ConditionalWeakTable<Delegate, Delegate> CountedWrappers = new();

    /// <summary>
    /// Returns the invocation-counting wrapper for <paramref name="inner"/>, memoized per inner
    /// delegate instance so a cache hit that re-resolves the same compiled delegate yields the
    /// same wrapper instance (delegate identity on hits is part of the existing contract).
    /// </summary>
    internal static Func<IDataRecord, TResult> WrapCounted<TResult>(Func<IDataRecord, TResult> inner)
        => (Func<IDataRecord, TResult>)CountedWrappers.GetValue(inner, static key =>
        {
            var typed = (Func<IDataRecord, TResult>)key;
            return new Func<IDataRecord, TResult>(record =>
            {
                RecordInvocation();
                return typed(record);
            });
        });

    internal static void RecordBuild(object key)
    {
        var id = key.ToString() ?? key.GetType().FullName ?? "?";
        if (!SeenBuildKeys.TryAdd(id, 0))
        {
            Interlocked.Increment(ref Rebuilds);
            return;
        }

        Interlocked.Increment(ref Builds);
    }

    internal static void RecordHit(object key)
    {
        _ = key;
        Interlocked.Increment(ref Hits);
    }
}
