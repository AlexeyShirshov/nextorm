using System.Collections;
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
/// A captured scalar is one parameter; a value list is one capture slot expanded back into its
/// parameter group (a scalar <c>in</c> list, a tuple list, a provider membership array or a
/// captured-collection lookup). A stable value fixed by the shape and a runtime placeholder are bound
/// from fixed slots. Anything else returns <see langword="null"/>, and the hit keeps the existing
/// <c>ParamRefreshRecipe</c>/<c>ExtractParams</c> fallback.
/// </para>
/// </remarks>
internal sealed class InvocationSlotBinder
{
    /// <summary>
    /// One compiled parameter slot that does not come from a captured closure: a stable value fixed by
    /// the query shape, or a runtime placeholder whose value the invocation supplies.
    /// </summary>
    internal readonly record struct FixedSlot(bool IsFixed, object? Value);

    /// <summary>
    /// The closure-free description of one value-list parameter group, built on the miss from the
    /// ordered parameter descriptors. The binder resolves its source to a capture slot on the first hit.
    /// </summary>
    internal sealed class ValueListPlan
    {
        internal ValueListPlan(ValueListBinding binding, int[] parameterIndices)
        {
            Binding = binding;
            ParameterIndices = parameterIndices;
        }

        /// <summary>The value-list form and its captured source.</summary>
        internal ValueListBinding Binding { get; }

        /// <summary>The compiled parameter positions the group produces, in canonical order.</summary>
        internal int[] ParameterIndices { get; }
    }

    private readonly Group[] _groups;
    private readonly ValueListGroup[] _valueListGroups;
    private readonly FixedValue[] _fixedValues;
    private readonly ParameterNormalization?[]? _normalizers;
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

    private InvocationSlotBinder(
        Group[] groups,
        ValueListGroup[] valueListGroups,
        FixedValue[] fixedValues,
        ParameterNormalization?[]? normalizers,
        int handleCount,
        int parameterCount)
    {
        _groups = groups;
        _valueListGroups = valueListGroups;
        _fixedValues = fixedValues;
        _normalizers = normalizers;
        _handleCount = handleCount;
        _parameterCount = parameterCount;
    }

    private readonly record struct FixedValue(int Index, object? Value);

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
    /// Whether the ordered miss-time descriptors are the subset the binder can re-read: same order and
    /// names as the compiled collection, no converter without a reproducible normalization, and every
    /// parameter either a capture, a value-list element, a stable value or a runtime placeholder.
    /// Allocation-free, so publication can decide without building the binder.
    /// </summary>
    internal static bool AreProvable(IReadOnlyList<Parameter> parameters, DbParameterCollection dbCommandParams)
    {
        if (parameters.Count != dbCommandParams.Count)
            return false;

        for (var i = 0; i < parameters.Count; i++)
        {
            var parameter = parameters[i];
            // A plain captured scalar, a value-list element, a stable value fixed by the shape, or a
            // runtime placeholder.
            if (!string.Equals(parameter.Name, dbCommandParams[i].ParameterName, StringComparison.Ordinal)
                || (parameter.HasConversion && parameter.Normalization is null)
                || (!parameter.Stable
                    && !NormParam.IsName(parameter.Name)
                    && parameter.CapturedKey is null
                    && parameter.ValueList is null))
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
    /// Builds the per-parameter fixed slots for a miss-time descriptor list: a stable parameter keeps
    /// its shape-determined value, a runtime placeholder is left for the invocation binder. Returns
    /// <see langword="null"/> when every parameter comes from a capture or a value list (the common
    /// path), so no array is allocated.
    /// </summary>
    internal static FixedSlot[]? BuildFixedSlots(IReadOnlyList<Parameter> parameters)
    {
        FixedSlot[]? slots = null;
        for (var i = 0; i < parameters.Count; i++)
        {
            var parameter = parameters[i];
            // A value-list parameter is produced from the captured collection on every bind, even when
            // its source is a shape-stable inline array (the group rebuilds its own provider array).
            if (parameter.ValueList is not null)
                continue;

            FixedSlot slot;
            if (NormParam.IsName(parameter.Name))
                slot = new FixedSlot(true, DBNull.Value);
            else if (parameter.Stable)
                slot = new FixedSlot(true, parameter.Value ?? DBNull.Value);
            else
                continue;

            slots ??= new FixedSlot[parameters.Count];
            slots[i] = slot;
        }

        return slots;
    }

    /// <summary>
    /// Builds the per-parameter normalization array for a miss-time descriptor list, or
    /// <see langword="null"/> when no parameter needs one.
    /// </summary>
    internal static ParameterNormalization?[]? BuildNormalizers(IReadOnlyList<Parameter> parameters)
    {
        ParameterNormalization?[]? normalizers = null;
        for (var i = 0; i < parameters.Count; i++)
        {
            if (parameters[i].Normalization is not { } normalization)
                continue;

            normalizers ??= new ParameterNormalization?[parameters.Count];
            normalizers[i] = normalization;
        }

        return normalizers;
    }

    /// <summary>
    /// Builds the per-parameter capture-slot names for a miss-time descriptor list, or
    /// <see langword="null"/> when every parameter name is already its slot name.
    /// </summary>
    internal static string?[]? BuildCaptureNames(IReadOnlyList<Parameter> parameters)
    {
        string?[]? names = null;
        for (var i = 0; i < parameters.Count; i++)
        {
            var captureName = parameters[i].CaptureName;
            if (captureName is null || string.Equals(captureName, parameters[i].Name, StringComparison.Ordinal))
                continue;

            names ??= new string?[parameters.Count];
            names[i] = captureName;
        }

        return names;
    }

    /// <summary>
    /// Builds the value-list groups of a miss-time descriptor list, or <see langword="null"/> when the
    /// render produced no value list. The descriptors of one rendered list share one binding instance,
    /// so the groups are recovered by reference without storing any render state.
    /// </summary>
    internal static ValueListPlan[]? BuildValueLists(IReadOnlyList<Parameter> parameters)
    {
        Dictionary<ValueListBinding, List<int>>? groups = null;
        for (var i = 0; i < parameters.Count; i++)
        {
            if (parameters[i].ValueList is not { } binding)
                continue;

            groups ??= new Dictionary<ValueListBinding, List<int>>(ReferenceEqualityComparer.Instance);
            if (!groups.TryGetValue(binding, out var indices))
            {
                indices = [];
                groups.Add(binding, indices);
            }

            indices.Add(i);
        }

        if (groups is null)
            return null;

        var plans = new ValueListPlan[groups.Count];
        var planIndex = 0;
        foreach (var pair in groups)
            plans[planIndex++] = new ValueListPlan(pair.Key, [.. pair.Value]);

        return plans;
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

        return TryBuild(
            captures,
            dbCommandParams,
            BuildFixedSlots(parameters),
            BuildNormalizers(parameters),
            BuildValueLists(parameters),
            BuildCaptureNames(parameters));
    }

    /// <summary>
    /// Builds the binder from capture slots whose parameter subset the caller already proved with
    /// <see cref="AreProvable"/>. The prepared hit uses this on its first bind, so a cold miss never
    /// compiles readers.
    /// </summary>
    internal static InvocationSlotBinder? TryCreate(
        ShapeCapture[] captures,
        DbParameterCollection dbCommandParams,
        FixedSlot[]? fixedSlots,
        ParameterNormalization?[]? normalizers,
        ValueListPlan[]? valueLists,
        string?[]? captureNames)
        => TryBuild(captures, dbCommandParams, fixedSlots, normalizers, valueLists, captureNames);

    private static InvocationSlotBinder? TryBuild(
        ShapeCapture[] captures,
        DbParameterCollection dbCommandParams,
        FixedSlot[]? fixedSlots,
        ParameterNormalization?[]? normalizers,
        ValueListPlan[]? valueListPlans,
        string?[]? captureNames)
    {
        var parameterCount = dbCommandParams.Count;
        if (fixedSlots is not null && fixedSlots.Length != parameterCount)
            return null;
        if (normalizers is not null && normalizers.Length != parameterCount)
            return null;
        if (captureNames is not null && captureNames.Length != parameterCount)
            return null;

        var parameterIndex = new Dictionary<string, int>(parameterCount, StringComparer.Ordinal);
        for (var i = 0; i < parameterCount; i++)
        {
            if (!parameterIndex.TryAdd(dbCommandParams[i].ParameterName, i))
                return null;
        }

        // The slot a parameter reads is its capture leaf name when the placeholder was renamed by a
        // mapping variant or a prefix; otherwise it is the placeholder name itself.
        var captureIndex = new Dictionary<string, int>(parameterCount, StringComparer.Ordinal);
        for (var i = 0; i < parameterCount; i++)
        {
            var slotName = captureNames?[i] ?? dbCommandParams[i].ParameterName;
            if (!captureIndex.TryAdd(slotName, i))
                return null;
        }

        // Resolve every value-list group to the capture slots that read its source collection. A group
        // with no source is a shape-stable inline list and needs no handle.
        ValueListGroup[] valueListGroups = [];
        if (valueListPlans is { Length: > 0 } plans)
        {
            var built = new List<ValueListGroup>(plans.Length);
            foreach (var plan in plans)
            {
                var indices = plan.ParameterIndices;
                if (indices.Length == 0)
                    return null;
                if (plan.Binding.Kind == ValueListBindingKind.Array && indices.Length != 1)
                    return null;
                if (plan.Binding.Kind == ValueListBindingKind.Lookup && (indices.Length & 1) != 0)
                    return null;
                if (plan.Binding.Kind == ValueListBindingKind.Tuple && plan.Binding.Arity <= 0)
                    return null;

                var group = new ValueListGroup(plan.Binding, indices);
                if (plan.Binding.Source is { } source)
                {
                    for (var slotIndex = 0; slotIndex < captures.Length; slotIndex++)
                    {
                        if (captures[slotIndex].ClosureType != source.ClosureType
                            || !SamePath(captures[slotIndex].Path, source.Path))
                            continue;

                        group.HandleIndices.Add(slotIndex);
                    }

                    if (group.HandleIndices.Count == 0)
                        return null;

                    group.Reader = CompileReader(source, normalization: null);
                    if (group.Reader is null)
                        return null;
                }
                else if (plan.Binding is not { StableElements: not null }
                    || plan.Binding.Kind is not (ValueListBindingKind.Array or ValueListBindingKind.Scalar))
                {
                    // Only a shape-stable inline list is bindable without a capture slot.
                    return null;
                }

                built.Add(group);
            }

            valueListGroups = [.. built];
        }

        // Claim every value-list position before the capture loop: a list element is not a named capture.
        var explained = new bool[parameterCount];
        foreach (var group in valueListGroups)
        {
            foreach (var index in group.ParameterIndices)
            {
                if ((uint)index >= (uint)parameterCount || explained[index])
                    return null;
                if (fixedSlots is not null && fixedSlots[index].IsFixed)
                    return null;

                explained[index] = true;
            }
        }

        var groups = new List<Group>(Math.Min(captures.Length, parameterCount));
        var byName = new Dictionary<string, int>(captures.Length, StringComparer.Ordinal);
        for (var slot = 0; slot < captures.Length; slot++)
        {
            var capture = captures[slot];
            if (!captureIndex.TryGetValue(capture.Name, out var index))
                continue;

            if (explained[index])
            {
                // A repeated occurrence of an already-grouped capture: it must read the same member
                // path from the same closure type and only adds another live handle to the group.
                if (!byName.TryGetValue(capture.Name, out var existingGroup))
                    return null;

                var existing = groups[existingGroup];
                if (existing.Capture.ClosureType != capture.ClosureType
                    || !SamePath(existing.Capture.Path, capture.Path))
                    return null;

                existing.HandleIndices.Add(slot);
                continue;
            }

            if (fixedSlots is not null && fixedSlots[index].IsFixed)
                return null;

            explained[index] = true;
            byName.Add(capture.Name, groups.Count);
            groups.Add(new Group(capture, slot));
        }

        // Every remaining parameter must be a fixed slot (stable value or runtime placeholder).
        var fixedValues = new List<FixedValue>();
        for (var i = 0; i < parameterCount; i++)
        {
            if (explained[i])
                continue;
            if (fixedSlots is null || !fixedSlots[i].IsFixed)
                return null;
            fixedValues.Add(new FixedValue(i, fixedSlots[i].Value));
        }

        foreach (var group in groups)
        {
            var index = captureIndex[group.Capture.Name];
            group.ParameterIndex = index;
            group.Reader = CompileReader(group.Capture, normalizers?[index]);
            if (group.Reader is null)
                return null;
        }

        return new InvocationSlotBinder(
            [.. groups], valueListGroups, [.. fixedValues], normalizers, captures.Length, parameterCount);
    }

    private static InvocationSlotBinder? CreateForNoCaptures(DbParameterCollection? dbCommandParams)
        => dbCommandParams is null
            ? null
            : dbCommandParams.Count == 0 ? new InvocationSlotBinder([], [], [], null, 0, 0) : null;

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
            if (!ValidateClosure(handles, group.HandleIndices[0], group.Capture.ClosureType))
            {
                Interlocked.Increment(ref _bindRejected);
                return false;
            }

            for (var i = 1; i < group.HandleIndices.Count; i++)
            {
                if (!ReferenceEquals(handles[group.HandleIndices[0]], handles[group.HandleIndices[i]]))
                {
                    Interlocked.Increment(ref _bindRejected);
                    return false;
                }
            }
        }

        foreach (var group in _valueListGroups)
        {
            if (group.Reader is null)
                continue;

            if (!ValidateClosure(handles, group.HandleIndices[0], group.SourceType!))
            {
                Interlocked.Increment(ref _bindRejected);
                return false;
            }

            for (var i = 1; i < group.HandleIndices.Count; i++)
            {
                if (!ReferenceEquals(handles[group.HandleIndices[0]], handles[group.HandleIndices[i]]))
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

        foreach (var group in _valueListGroups)
        {
            if (group.Reader is not null)
                values[group.ParameterIndices[0]] = handles[group.HandleIndices[0]];
        }

        foreach (var group in _groups)
            values[group.ParameterIndex] = group.Reader!(values[group.ParameterIndex]) ?? DBNull.Value;

        foreach (var group in _valueListGroups)
        {
            if (!TryBindValueList(group, values))
            {
                Interlocked.Increment(ref _bindRejected);
                return false;
            }
        }

        foreach (var fixedValue in _fixedValues)
            values[fixedValue.Index] = fixedValue.Value;

        Interlocked.Increment(ref _bindHits);
        ParamRefreshRecipe.RecordFastBind();
        return true;
    }

    private static bool ValidateClosure(ReadOnlySpan<object?> handles, int index, Type closureType)
        => handles[index] is { } closure && closureType.IsInstanceOfType(closure);

    private bool TryBindValueList(ValueListGroup group, object?[] values)
        => group.Binding.Kind switch
        {
            ValueListBindingKind.Scalar => TryBindScalar(
                group,
                group.Reader is null ? group.Binding.StableElements : group.Reader(values[group.ParameterIndices[0]]),
                values),
            ValueListBindingKind.Tuple => TryBindTuple(group, group.Reader!(values[group.ParameterIndices[0]]), values),
            ValueListBindingKind.Array => TryBindArray(group, group.Reader is null ? null : group.Reader(values[group.ParameterIndices[0]]), values),
            ValueListBindingKind.Lookup => TryBindLookup(group, group.Reader!(values[group.ParameterIndices[0]]), values),
            _ => false,
        };

    private bool TryBindScalar(ValueListGroup group, object? raw, object?[] values)
    {
        var indices = group.ParameterIndices;
        var position = 0;

        if (raw is IEnumerable enumerable)
        {
            foreach (var item in enumerable)
            {
                if (item is null)
                    continue;
                if (position == indices.Length)
                    return false;

                values[indices[position]] = Normalize(indices[position], item) ?? DBNull.Value;
                position++;
            }
        }
        else if (raw is not null)
        {
            if (indices.Length != 1)
                return false;

            values[indices[0]] = Normalize(indices[0], raw) ?? DBNull.Value;
            position = 1;
        }

        return position == indices.Length;
    }

    private bool TryBindTuple(ValueListGroup group, object? raw, object?[] values)
    {
        if (group.Binding.ElementType is not { } elementType)
            return false;

        // The miss-time render validated the collection shape and folded it into the plan key; a hit
        // re-evaluates the current rows in the same canonical arm order (non-null rows first, then rows
        // with a null component, cell order within a row, null cells skipped).
        var partition = InValues.PartitionTuple(raw, elementType).Tuple;
        if (partition is not { } tuple)
            return false;

        var indices = group.ParameterIndices;
        var position = 0;
        for (var pass = 0; pass < 2; pass++)
        {
            for (var r = 0; r < tuple.Rows.Count; r++)
            {
                var row = tuple.Rows[r];
                if ((pass == 0) == RowHasNull(row))
                    continue;

                for (var i = 0; i < row.Length; i++)
                {
                    if (row[i] is null)
                        continue;
                    if (position == indices.Length)
                        return false;

                    values[indices[position]] = Normalize(indices[position], row[i]) ?? DBNull.Value;
                    position++;
                }
            }
        }

        return position == indices.Length;
    }

    private bool TryBindArray(ValueListGroup group, object? raw, object?[] values)
    {
        var binding = group.Binding;
        var index = group.ParameterIndices[0];
        if (binding.ArrayElementType is not { } elementType)
            return false;

        if (binding.StableElements is { } stable)
        {
            var stableArray = Array.CreateInstance(elementType, stable.Length);
            for (var i = 0; i < stable.Length; i++)
                stableArray.SetValue(Normalize(index, stable[i]), i);

            values[index] = stableArray;
            return true;
        }

        var array = Array.CreateInstance(elementType, binding.ElementCount);
        var position = 0;
        if (raw is IEnumerable enumerable)
        {
            foreach (var item in enumerable)
            {
                if (item is null)
                    continue;
                if (position == binding.ElementCount)
                    return false;

                array.SetValue(Normalize(index, item), position++);
            }
        }
        else if (raw is not null)
        {
            if (binding.ElementCount != 1)
                return false;

            array.SetValue(Normalize(index, raw), 0);
            position = 1;
        }

        if (position != binding.ElementCount)
            return false;

        values[index] = array;
        return true;
    }

    private bool TryBindLookup(ValueListGroup group, object? raw, object?[] values)
    {
        var entries = DictionaryLookup.ToEntries(raw);
        var indices = group.ParameterIndices;
        if (entries.Count * 2 != indices.Length)
            return false;

        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            values[indices[2 * i]] = Normalize(indices[2 * i], entry.Key) ?? DBNull.Value;
            values[indices[2 * i + 1]] = Normalize(indices[2 * i + 1], entry.Value) ?? DBNull.Value;
        }

        return true;
    }

    private object? Normalize(int parameterIndex, object? value)
    {
        var normalization = _normalizers?[parameterIndex];
        return normalization is null ? value : normalization.Apply(value);
    }

    private static bool RowHasNull(object?[] row)
    {
        for (var i = 0; i < row.Length; i++)
        {
            if (row[i] is null)
                return true;
        }

        return false;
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

    private static readonly MethodInfo ApplyNormalizationMethod =
        typeof(InvocationSlotBinder).GetMethod(nameof(ApplyNormalization), BindingFlags.Static | BindingFlags.NonPublic)!;

    private static object? ApplyNormalization(object? value, ParameterNormalization normalization)
        => normalization.Apply(value);

    private static Func<object?, object?>? CompileReader(ShapeCapture capture, ParameterNormalization? normalization)
    {
        try
        {
            var closure = Expression.Parameter(typeof(object), "closure");
            Expression value = Expression.Convert(closure, capture.ClosureType);
            foreach (var member in capture.Path)
                value = Expression.MakeMemberAccess(value, member);

            Expression boxed = Expression.Convert(value, typeof(object));
            if (normalization is { } normalizationValue)
                boxed = Expression.Call(ApplyNormalizationMethod, boxed, Expression.Constant(normalizationValue));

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

    private sealed class ValueListGroup
    {
        internal ValueListGroup(ValueListBinding binding, int[] parameterIndices)
        {
            Binding = binding;
            ParameterIndices = parameterIndices;
        }

        internal ValueListBinding Binding { get; }

        /// <summary>The compiled parameter positions the group produces, in canonical order.</summary>
        internal int[] ParameterIndices { get; }

        /// <summary>The live handle positions that read this group's source collection.</summary>
        internal List<int> HandleIndices { get; } = [];

        /// <summary>The compiled collection reader, or <see langword="null"/> for a shape-stable inline array.</summary>
        internal Func<object?, object?>? Reader { get; set; }

        /// <summary>The declared closure type of the source slot (for handle validation).</summary>
        internal Type? SourceType => Binding.Source?.ClosureType;
    }
}
