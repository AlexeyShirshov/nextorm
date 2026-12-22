namespace NextORM.Core;

/// <summary>
/// Internal hit-path observability for parameter binding (issue #552, OQ-552-2). The counters
/// distinguish the three hit outcomes without any public API surface and without depending on a
/// diagnostic <c>DbCommand</c> (a published hit carries none): a layout hit binds every captured
/// value from the live handles through the compiled slot layout, a lookup hit would resolve a
/// source by <see cref="ExpressionKey"/>, and a baked-runtime bind would reuse a value frozen at
/// plan time for a captured parameter. Successful slot binds increment
/// <see cref="LayoutHitBinds"/>; the lookup and baked counters are guard counters that stay zero
/// while binding is layout-based (stable fixed slots are plan-level by design and are not counted
/// as baked runtime). The unprovable counters record why a plan was refused publication
/// (DIAG-CAPTURE): a duplicate capture-slot leaf name keeps the miss semantics and is observable
/// here instead of silently.
/// </summary>
internal static class ParameterBindingCounters
{
    internal static long LayoutHitBinds;
    internal static long LookupHitBinds;
    internal static long BakedRuntimeBinds;
    internal static long UnprovableDuplicateCaptureName;
    internal static long UnprovableDuplicateBindingName;

    internal static void RecordLayoutHit() => Interlocked.Increment(ref LayoutHitBinds);

    internal static void RecordBakedRuntime() => Interlocked.Increment(ref BakedRuntimeBinds);

    internal static void RecordUnprovableDuplicateCaptureName() =>
        Interlocked.Increment(ref UnprovableDuplicateCaptureName);

    internal static void RecordUnprovableDuplicateBindingName() =>
        Interlocked.Increment(ref UnprovableDuplicateBindingName);
}
