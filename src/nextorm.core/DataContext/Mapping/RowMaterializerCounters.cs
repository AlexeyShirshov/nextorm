using System.Collections.Concurrent;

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
