using System.Data.Common;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;

namespace NextORM.Core;

/// <summary>
/// Binds the invocation values of a raw-plan hit from the closure handles the analysis captured,
/// without walking the staged prepared expressions again.
/// </summary>
/// <remarks>
/// <para>
/// The published raw shape carries only capture slots (closure type, member path and parameter name),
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
internal sealed class RawInvocationBinder
{
    private readonly Group[] _groups;
    private readonly int _handleCount;
    private readonly int _parameterCount;

    // Cached-path diagnostic counters. Process-wide but updated with Interlocked and read with
    // Volatile, so the bind path is lock-free and allocation-free.
    private static int _bindHits;
    private static int _bindRejected;

    /// <summary>Number of raw hits whose values were bound from the analysis handles.</summary>
    internal static int BindHits => Volatile.Read(ref _bindHits);

    /// <summary>Number of raw hits the binder rejected (each falls back to the legacy refresh).</summary>
    internal static int BindRejected => Volatile.Read(ref _bindRejected);

    /// <summary>Resets the binder diagnostic counters. Test seam.</summary>
    internal static void ResetCounters()
    {
        Volatile.Write(ref _bindHits, 0);
        Volatile.Write(ref _bindRejected, 0);
    }

    private RawInvocationBinder(Group[] groups, int handleCount, int parameterCount)
    {
        _groups = groups;
        _handleCount = handleCount;
        _parameterCount = parameterCount;
    }

    /// <summary>
    /// Builds the binder for a published shape and the compiled statement's parameter set, or returns
    /// <see langword="null"/> when any slot is not provable.
    /// </summary>
    /// <param name="shape">The published raw shape (capture slots are required).</param>
    /// <param name="parameters">The ordered miss-time parameter descriptors.</param>
    /// <param name="dbCommandParams">The compiled statement's parameter collection, in binding order.</param>
    internal static RawInvocationBinder? TryCreate(
        QueryCommand.RawShape shape,
        IReadOnlyList<Parameter>? parameters,
        DbParameterCollection? dbCommandParams)
    {
        if (dbCommandParams is null || parameters is null)
            return null;

        if (shape.Captures is not { Length: > 0 } captures)
            return dbCommandParams.Count == 0 ? new RawInvocationBinder([], 0, 0) : null;

        if (parameters.Count != dbCommandParams.Count)
            return null;

        // The compiled layout and the miss-time descriptor list are the same statement in the same
        // order; a mismatch means the binder cannot prove which descriptor a placeholder came from.
        for (var i = 0; i < parameters.Count; i++)
        {
            if (!string.Equals(parameters[i].Name, dbCommandParams[i].ParameterName, StringComparison.Ordinal))
                return null;
        }

        var parameterIndex = new Dictionary<string, int>(parameters.Count, StringComparer.Ordinal);
        for (var i = 0; i < parameters.Count; i++)
        {
            var parameter = parameters[i];
            // The same subset the guarded refresh recipe supports: a plain captured scalar. A stable
            // value, a converter, a runtime placeholder or an unkeyed value is not re-read here.
            if (parameter.Stable
                || parameter.HasConversion
                || parameter.CapturedKey is null
                || NormParam.IsName(parameter.Name))
            {
                return null;
            }

            if (!parameterIndex.TryAdd(parameter.Name, i))
                return null;
        }

        var groups = new List<Group>(Math.Min(captures.Length, parameters.Count));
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
        if (groups.Count != parameters.Count)
            return null;

        var used = new bool[parameters.Count];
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

        return new RawInvocationBinder(groups.ToArray(), captures.Length, parameters.Count);
    }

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

        // Validate the whole slot set before writing a single value: every occurrence of a captured
        // name must resolve to the same live closure instance (the raw match already proved that).
        foreach (var group in _groups)
        {
            var closure = handles[group.HandleIndices[0]];
            for (var i = 1; i < group.HandleIndices.Count; i++)
            {
                if (!ReferenceEquals(closure, handles[group.HandleIndices[i]]))
                {
                    Interlocked.Increment(ref _bindRejected);
                    return false;
                }
            }
        }

        foreach (var group in _groups)
            values[group.ParameterIndex] = group.Reader!(handles[group.HandleIndices[0]]) ?? DBNull.Value;

        Interlocked.Increment(ref _bindHits);
        ParamRefreshRecipe.RecordPreparedFastBind();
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
