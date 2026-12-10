using System.Data.Common;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;

namespace NextORM.Core;

/// <summary>
/// Binds the invocation values of a verified plan hit from the capture slots the analysis recorded,
/// without walking the staged prepared expressions again. Serves both the raw shape hit and the
/// prepared-IR hit of the normal route.
/// </summary>
/// <remarks>
/// <para>
/// The published shape carries only capture slots (closure type, member path and parameter name),
/// never a closure instance. The warm probe captures the live handles in the same canonical occurrence
/// order; once a candidate is verified, this binder reads every slot exactly once and writes the values
/// into the invocation-owned array at the compiled statement's parameter positions.
/// </para>
/// <para>
/// Only the provably-equivalent scalar subset is supported: every parameter of the compiled statement
/// must be a captured member access with a plain (unconverted, non-stable, non-runtime) parameter
/// descriptor, and no capture may be left unexplained. Anything else returns <see langword="null"/>,
/// and the hit keeps the existing <c>ParamRefreshRecipe</c>/<c>ExtractParams</c> fallback.
/// </para>
/// </remarks>
internal sealed class InvocationSlotBinder
{
    private readonly Group[] _groups;
    private readonly int _handleCount;
    private readonly int _parameterCount;

    // Cached-path diagnostic counters. Process-wide but updated with Interlocked and read with
    // Volatile, so the bind path is lock-free and allocation-free.
    private static int _bindHits;
    private static int _bindRejected;

    /// <summary>Number of hits whose values were bound from the analysis handles (raw or prepared).</summary>
    internal static int BindHits => Volatile.Read(ref _bindHits);

    /// <summary>Number of hits the binder rejected (each falls back to the guarded refresh).</summary>
    internal static int BindRejected => Volatile.Read(ref _bindRejected);

    /// <summary>Resets the binder diagnostic counters. Test seam.</summary>
    internal static void ResetCounters()
    {
        Volatile.Write(ref _bindHits, 0);
        Volatile.Write(ref _bindRejected, 0);
    }

    private InvocationSlotBinder(Group[] groups, int handleCount, int parameterCount)
    {
        _groups = groups;
        _handleCount = handleCount;
        _parameterCount = parameterCount;
    }

    /// <summary>The number of probe handles this binder consumes, in canonical occurrence order.</summary>
    internal int HandleCount => _handleCount;

    /// <summary>
    /// Builds the binder for a published raw shape and the compiled statement's parameter set. A shape
    /// whose publication slots could not be captured binds only an empty parameter set.
    /// </summary>
    internal static InvocationSlotBinder? TryCreate(
        QueryCommand.RawShape shape,
        IReadOnlyList<Parameter>? parameters,
        DbParameterCollection? dbCommandParams)
        => shape.Captures is { } captures
            ? TryCreate(captures, parameters, dbCommandParams)
            : CreateForNoCaptures(dbCommandParams);

    /// <summary>
    /// Whether the ordered miss-time descriptors are the plain captured scalar subset the binder can
    /// re-read: same order and names as the compiled collection, no stable/converter/runtime parameter,
    /// and no duplicate name. Allocation-free, so publication can decide without building the binder.
    /// </summary>
    internal static bool AreProvable(IReadOnlyList<Parameter> parameters, DbParameterCollection dbCommandParams)
    {
        if (parameters.Count != dbCommandParams.Count)
            return false;

        for (var i = 0; i < parameters.Count; i++)
        {
            var parameter = parameters[i];
            // The same subset the guarded refresh recipe supports: a plain captured scalar. A stable
            // value, a converter, a runtime placeholder or an unkeyed value is not re-read here.
            if (!string.Equals(parameter.Name, dbCommandParams[i].ParameterName, StringComparison.Ordinal)
                || parameter.Stable
                || parameter.HasConversion
                || parameter.CapturedKey is null
                || NormParam.IsName(parameter.Name))
            {
                return false;
            }

            // A duplicate name cannot be mapped back to one compiled placeholder.
            for (var j = 0; j < i; j++)
            {
                if (string.Equals(parameters[j].Name, parameter.Name, StringComparison.Ordinal))
                    return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Builds the binder for a capture-slot set and the compiled statement's parameter set, or returns
    /// <see langword="null"/> when any slot is not provable.
    /// </summary>
    /// <param name="captures">The publication capture slots, in canonical occurrence order.</param>
    /// <param name="parameters">The ordered miss-time parameter descriptors.</param>
    /// <param name="dbCommandParams">The compiled statement's parameter collection, in binding order.</param>
    internal static InvocationSlotBinder? TryCreate(
        ShapeCapture[] captures,
        IReadOnlyList<Parameter>? parameters,
        DbParameterCollection? dbCommandParams)
    {
        if (dbCommandParams is null || parameters is null || !AreProvable(parameters, dbCommandParams))
            return null;

        return TryBuild(captures, dbCommandParams);
    }

    /// <summary>
    /// Builds the binder from capture slots whose parameter subset the caller already proved with
    /// <see cref="AreProvable"/>. The prepared hit uses this on its first bind, so a cold miss never
    /// compiles readers.
    /// </summary>
    internal static InvocationSlotBinder? TryCreate(ShapeCapture[] captures, DbParameterCollection dbCommandParams)
        => TryBuild(captures, dbCommandParams);

    private static InvocationSlotBinder? TryBuild(ShapeCapture[] captures, DbParameterCollection dbCommandParams)
    {
        if (captures is not { Length: > 0 })
            return CreateForNoCaptures(dbCommandParams);

        var parameterCount = dbCommandParams.Count;
        var parameterIndex = new Dictionary<string, int>(parameterCount, StringComparer.Ordinal);
        for (var i = 0; i < parameterCount; i++)
        {
            if (!parameterIndex.TryAdd(dbCommandParams[i].ParameterName, i))
                return null;
        }

        var groups = new List<Group>(Math.Min(captures.Length, parameterCount));
        var byName = new Dictionary<string, int>(captures.Length, StringComparer.Ordinal);
        for (var captureIndex = 0; captureIndex < captures.Length; captureIndex++)
        {
            var capture = captures[captureIndex];
            if (byName.TryGetValue(capture.Name, out var groupIndex))
            {
                var group = groups[groupIndex];
                if (group.Capture.ClosureType != capture.ClosureType
                    || !SamePath(group.Capture.Path, capture.Path))
                    return null;

                group.HandleIndices.Add(captureIndex);
                continue;
            }

            byName.Add(capture.Name, groups.Count);
            groups.Add(new Group(capture, captureIndex));
        }

        // Every capture slot must name exactly one compiled parameter and every parameter must be
        // explained by exactly one slot (a duplicate name is ambiguous and keeps the fallback).
        if (groups.Count != parameterCount)
            return null;

        var used = new bool[parameterCount];
        foreach (var group in groups)
        {
            if (!parameterIndex.TryGetValue(group.Capture.Name, out var index) || used[index])
                return null;

            used[index] = true;
            group.ParameterIndex = index;
            group.Reader = CompileReader(group.Capture);
            if (group.Reader is null)
                return null;
        }

        return new InvocationSlotBinder(groups.ToArray(), captures.Length, parameterCount);
    }

    private static InvocationSlotBinder? CreateForNoCaptures(DbParameterCollection? dbCommandParams)
        => dbCommandParams is null
            ? null
            : dbCommandParams.Count == 0 ? new InvocationSlotBinder([], 0, 0) : null;

    /// <summary>
    /// Reads every capture slot exactly once from its live closure and writes the values into the
    /// invocation-owned array at the compiled statement's positions.
    /// </summary>
    /// <param name="handles">The live handles captured by the probe, in slot order.</param>
    /// <param name="values">The invocation-owned array in placeholder order.</param>
    /// <returns><see langword="true"/> when the slots matched and every value was written.</returns>
    internal bool TryBind(ReadOnlySpan<object?> handles, object?[] values)
    {
        if (handles.Length != _handleCount || values.Length != _parameterCount)
        {
            Interlocked.Increment(ref _bindRejected);
            return false;
        }

        // Validate the whole slot set before reading a single value: every occurrence of a captured
        // name must resolve to the same live closure instance and the expected declared type.
        foreach (var group in _groups)
        {
            var closure = handles[group.HandleIndices[0]];
            if (closure is null || !group.Capture.ClosureType.IsInstanceOfType(closure))
            {
                Interlocked.Increment(ref _bindRejected);
                return false;
            }

            for (var i = 1; i < group.HandleIndices.Count; i++)
            {
                if (!ReferenceEquals(closure, handles[group.HandleIndices[i]]))
                {
                    Interlocked.Increment(ref _bindRejected);
                    return false;
                }
            }
        }

        // Stage the closure references into the invocation-owned array before any reader runs. A
        // captured getter may execute a nested query, which reuses the thread-static probe buffer; the
        // staged references keep the outer bind independent of it. The group indices are unique.
        foreach (var group in _groups)
            values[group.ParameterIndex] = handles[group.HandleIndices[0]];

        foreach (var group in _groups)
            values[group.ParameterIndex] = group.Reader!(values[group.ParameterIndex]) ?? DBNull.Value;

        Interlocked.Increment(ref _bindHits);
        ParamRefreshRecipe.RecordFastBind();
        return true;
    }

    private static bool SamePath(MemberInfo[] left, MemberInfo[] right)
    {
        if (left.Length != right.Length)
            return false;

        for (var i = 0; i < left.Length; i++)
        {
            if (!ReferenceEquals(left[i], right[i]))
                return false;
        }

        return true;
    }

    private static Func<object?, object?>? CompileReader(ShapeCapture capture)
    {
        try
        {
            var closure = Expression.Parameter(typeof(object), "closure");
            Expression value = Expression.Convert(closure, capture.ClosureType);
            foreach (var member in capture.Path)
                value = Expression.MakeMemberAccess(value, member);

            var boxed = Expression.Convert(value, typeof(object));
            return Expression.Lambda<Func<object?, object?>>(boxed, closure).Compile();
        }
        catch (Exception)
        {
            // A path whose members are not readable (or a type shape the compiler rejects) is not
            // provable; the caller keeps the guarded refresh recipe.
            return null;
        }
    }

    private sealed class Group
    {
        internal Group(ShapeCapture capture, int firstHandle)
        {
            Capture = capture;
            HandleIndices = [firstHandle];
        }

        internal ShapeCapture Capture { get; }

        /// <summary>The live handle positions that read this captured member, in occurrence order.</summary>
        internal List<int> HandleIndices { get; }

        /// <summary>The compiled parameter position the value belongs to.</summary>
        internal int ParameterIndex { get; set; } = -1;

        /// <summary>The compiled member reader.</summary>
        internal Func<object?, object?>? Reader { get; set; }
    }
}
