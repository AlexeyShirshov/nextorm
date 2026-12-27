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
/// captured-collection lookup); a folded/static/raw-source value is read from its closure-free source.
/// A stable value fixed by the shape and a runtime placeholder are bound from fixed slots. Anything
/// else rejects the hit, and the planner never publishes such a plan.
/// </para>
/// </remarks>
/// <summary>Outcome of <see cref="InvocationSlotBinder.TryBind"/> (#559 B-02).</summary>
internal enum BindOutcome
{
    /// <summary>Every slot matched and was written.</summary>
    Bound,
    /// <summary>The invocation's slots disagree with the plan layout in a way no re-preparation may mask.</summary>
    Rejected,
    /// <summary>
    /// A merged single-placeholder slot reads different values from its distinct live
    /// sources: this invocation's layout (distinct placeholders) is a different plan
    /// variant, so the planner continues as a miss for the current layout.
    /// </summary>
    LayoutConflict,
}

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
    private readonly SourcePlan[] _sourcePlans;
    private readonly ShapeCapture[] _captures;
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

    /// <summary>Number of hits the binder rejected (the invocation then runs an execution-local command).</summary>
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
        SourcePlan[] sourcePlans,
        ShapeCapture[] captures,
        FixedValue[] fixedValues,
        ParameterNormalization?[]? normalizers,
        int handleCount,
        int parameterCount)
    {
        _groups = groups;
        _valueListGroups = valueListGroups;
        _sourcePlans = sourcePlans;
        _captures = captures;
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
            // A plain captured scalar, a value-list element, a stable value fixed by the shape, a
            // closure-free computed source, or a runtime placeholder.
            if (!string.Equals(parameter.Name, dbCommandParams[i].ParameterName, StringComparison.Ordinal)
                || (parameter.HasConversion && parameter.Normalization is null)
                || (!parameter.Stable
                    && !NormParam.IsName(parameter.Name)
                    && parameter.CapturedSlotKey is null
                    && parameter.ValueList is null
                    && parameter.Source is null))
            {
                return false;
            }

            // A duplicate name cannot be mapped back to one compiled placeholder.
            for (var j = 0; j < i; j++)
            {
                if (string.Equals(parameters[j].Name, parameter.Name, StringComparison.Ordinal))
                {
                    ParameterBindingCounters.RecordUnprovableDuplicateBindingName();
                    return false;
                }
            }

            // Two distinct captures can share one leaf name (parent and folded child slots, or
            // same-named locals of distinct closures). Their parameters carry uniquified names
            // after registration. #559 B-02 corrective: such slots resolve by origin occurrence
            // (canonical capture order against canonical parameter order) when both descriptors
            // carry their slot identity, so the plan is publishable and each occurrence binds
            // its own source. Without slot identity the name is the only origin evidence, so
            // the plan stays unprovable and every invocation takes the miss path with the
            // uniquified names and correct values.
            if (parameter.CaptureName is { } captureName && parameter.CapturedSlotKey is null)
            {
                for (var j = 0; j < i; j++)
                {
                    if (string.Equals(parameters[j].CaptureName, captureName, StringComparison.Ordinal)
                        && parameters[j].CapturedSlotKey is null)
                    {
                        // DIAG-CAPTURE (#552): the miss semantics are unchanged (no exception to the
                        // caller), but the reason is observable through the counter instead of silent.
                        ParameterBindingCounters.RecordUnprovableDuplicateCaptureName();
                        return false;
                    }
                }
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

            // A computed source is evaluated from the live handles on every bind.
            if (parameter.Source is not null)
                continue;

            FixedSlot slot;
            if (NormParam.IsName(parameter.Name))
                slot = new FixedSlot(true, DBNull.Value);
            else if (parameter.Stable)
                slot = new FixedSlot(true, parameter.Value ?? DBNull.Value);
            else
            {
                // Guard (OQ-552-2): a captured runtime parameter must never be fixed from its
                // miss-time value; the counter records if that invariant is ever broken. Stable
                // fixed slots are plan-level by design and are not baked runtime.
                if (parameter.CapturedSlotKey is not null)
                    ParameterBindingCounters.RecordBakedRuntime();
                continue;
            }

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
            BuildCaptureNames(parameters),
            BuildSources(parameters),
            occurrenceMap: null);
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
        string?[]? captureNames,
        ParameterSource?[]? sources,
        int[]? occurrenceMap = null)
        => TryBuild(captures, dbCommandParams, fixedSlots, normalizers, valueLists, captureNames, sources, occurrenceMap);

    /// <summary>
    /// The actual occurrence → parameter assignment of one preparation (#559 B-02 round 5):
    /// occurrences sharing a layout group (slot + equal value, as the renderer de-duplicated
    /// them) map to the one parameter that group rendered into. Computed once at publication
    /// from the miss-time descriptors and handed to the binder, so hit-time binding never
    /// reconstructs the map by name/claim order. Entries that cannot be matched (no slot
    /// descriptor on the parameter, or a normalized value that does not compare equal to the
    /// raw slot read) stay -1 and fall back to the legacy claim reconstruction for that slot.
    /// </summary>
    internal static int[]? BuildOccurrenceMap(
        ShapeCapture[] captures,
        object?[] handles,
        IReadOnlyList<Parameter> parameters,
        int[] groups,
        object?[] values,
        bool[] hasValue,
        IQueryRegistry registry)
    {
        if (groups.Length != captures.Length || parameters.Count == 0)
            return null;

        var map = new int[captures.Length];
        Array.Fill(map, -1);
        var groupParam = new Dictionary<int, int>();
        for (var i = 0; i < captures.Length; i++)
        {
            if (groupParam.TryGetValue(groups[i], out var assigned))
            {
                map[i] = assigned;
                continue;
            }

            var slotKey = new ParameterSlotKey(captures[i].ClosureType, captures[i].Path);
            var candidates = new List<int>(1);
            for (var p = 0; p < parameters.Count; p++)
            {
                if (parameters[p].CapturedSlotKey is { } key && key.Equals(slotKey))
                    candidates.Add(p);
            }

            int? chosen = null;
            if (candidates.Count == 1)
            {
                chosen = candidates[0];
            }
            else if (candidates.Count > 1)
            {
                object? occurrenceValue = hasValue[i] ? values[i] : null;
                var haveValue = hasValue[i];
                if (!haveValue && i < handles.Length)
                {
                    try
                    {
                        occurrenceValue = ValueExpressionAccessor.ReadSlot(captures[i], handles[i]!, registry);
                        haveValue = true;
                    }
                    catch (Exception)
                    {
                        // Unreadable slot: leave unassigned; the legacy reconstruction (or a
                        // contractual reject) owns this occurrence, as before the map existed.
                    }
                }

                if (haveValue)
                {
                    foreach (var p in candidates)
                    {
                        if (Equals(parameters[p].Value, occurrenceValue))
                        {
                            chosen = p;
                            break;
                        }
                    }
                }
            }

            if (chosen is { } paramIndex)
            {
                groupParam[groups[i]] = paramIndex;
                map[i] = paramIndex;
            }
        }

        return map;
    }

    /// <summary>
    /// Whether any refreshed parameter reads a live capture handle. A plan that needs one cannot be
    /// published without the prepared key's capture slots, even when every descriptor is otherwise
    /// provable.
    /// </summary>
    internal static bool RequiresCaptures(IReadOnlyList<Parameter> parameters)
    {
        for (var i = 0; i < parameters.Count; i++)
        {
            var parameter = parameters[i];
            if (parameter.ValueList is { } list)
            {
                if (list.Source is not null || list.ComputedSource is { Slots.Length: > 0 })
                    return true;
                continue;
            }

            if (parameter.Source is { } source)
            {
                if (source.Slots.Length > 0)
                    return true;
                continue;
            }

            if (parameter.CapturedSlotKey is not null && !parameter.Stable)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Builds the per-parameter computed sources of a miss-time descriptor list, or <see langword="null"/>
    /// when no parameter needs one.
    /// </summary>
    internal static ParameterSource?[]? BuildSources(IReadOnlyList<Parameter> parameters)
    {
        ParameterSource?[]? sources = null;
        for (var i = 0; i < parameters.Count; i++)
        {
            if (parameters[i].Source is not { } source)
                continue;

            sources ??= new ParameterSource?[parameters.Count];
            sources[i] = source;
        }

        return sources;
    }

    private static InvocationSlotBinder? TryBuild(
        ShapeCapture[] captures,
        DbParameterCollection dbCommandParams,
        FixedSlot[]? fixedSlots,
        ParameterNormalization?[]? normalizers,
        ValueListPlan[]? valueListPlans,
        string?[]? captureNames,
        ParameterSource?[]? sources,
        int[]? occurrenceMap)
    {
        var parameterCount = dbCommandParams.Count;
        if (fixedSlots is not null && fixedSlots.Length != parameterCount)
            return null;
        if (normalizers is not null && normalizers.Length != parameterCount)
            return null;
        if (captureNames is not null && captureNames.Length != parameterCount)
            return null;
        if (sources is not null && sources.Length != parameterCount)
            return null;

        var parameterIndex = new Dictionary<string, int>(parameterCount, StringComparer.Ordinal);
        for (var i = 0; i < parameterCount; i++)
        {
            if (!parameterIndex.TryAdd(dbCommandParams[i].ParameterName, i))
                return null;
        }

        // The slot a parameter reads is its capture leaf name when the placeholder was renamed by a
        // mapping variant or a prefix; otherwise it is the placeholder name itself.
        // #559 B-02 corrective: several parameters may share one slot leaf name (distinct
        // captures with uniquified placeholders). They are claimed in canonical occurrence
        // order below, so each capture occurrence binds its own parameter by origin position
        // rather than by name alone.
        var captureIndex = new Dictionary<string, List<int>>(parameterCount, StringComparer.Ordinal);
        for (var i = 0; i < parameterCount; i++)
        {
            var slotName = captureNames?[i] ?? dbCommandParams[i].ParameterName;
            if (!captureIndex.TryGetValue(slotName, out var indices))
            {
                indices = [];
                captureIndex.Add(slotName, indices);
            }
            indices.Add(i);
        }
        var captureCursors = new Dictionary<string, int>(StringComparer.Ordinal);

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
                if (plan.Binding.ComputedSource is { } computed)
                {
                    if (!TryResolveSource(computed, captures, out var resolvedComputed) || resolvedComputed is null)
                        return null;
                    group.Source = resolvedComputed;
                }
                else if (plan.Binding.Source is { } source)
                {
                    if (!TryResolveSource(ParameterSource.FromCapture(source), captures, out var resolvedCapture) || resolvedCapture is null)
                        return null;
                    group.Source = resolvedCapture;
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
        var sourceOwned = new bool[parameterCount];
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

        // A computed parameter owns its position: it is evaluated from the source expression, not from
        // a same-named capture slot.
        var sourcePlans = new List<SourcePlan>();
        if (sources is not null)
        {
            for (var index = 0; index < parameterCount; index++)
            {
                if (sources[index] is not { } source)
                    continue;
                if (explained[index])
                    return null;
                if (fixedSlots is not null && fixedSlots[index].IsFixed)
                    return null;
                if (!TryResolveSource(source, captures, out var resolved) || resolved is null)
                    return null;

                explained[index] = true;
                sourceOwned[index] = true;
                sourcePlans.Add(new SourcePlan(index, resolved));
            }
        }

        var groups = new List<Group>(Math.Min(captures.Length, parameterCount));
        var byParameter = new Dictionary<int, int>(captures.Length);
        for (var slot = 0; slot < captures.Length; slot++)
        {
            var capture = captures[slot];
            if (!captureIndex.TryGetValue(capture.Name, out var indices))
                continue;

            // #559 B-02 corrective: claim this occurrence's own parameter by origin order.
            // Publications and invocations both enumerate captures and parameters in
            // canonical occurrence order, so the k-th capture of a leaf name binds the k-th
            // parameter of that name; a further occurrence of an exhausted name is a repeat
            // of the first slot (merged below). Distinct closures sharing a leaf name and
            // slot path therefore bind their own values into their own placeholders.
            int index;
            if (occurrenceMap is not null && slot < occurrenceMap.Length && occurrenceMap[slot] >= 0)
            {
                // #559 B-02 round 5: the preparation's actual occurrence → parameter map
                // (renderer de-duplication) wins over name/claim reconstruction; an
                // overflow occurrence can therefore never land on the first parameter.
                index = occurrenceMap[slot];
            }
            else
            {
                var cursor = captureCursors.GetValueOrDefault(capture.Name);
                if (cursor < indices.Count)
                {
                    index = indices[cursor];
                    captureCursors[capture.Name] = cursor + 1;
                }
                else
                {
                    index = indices[0];
                }
            }

            if (explained[index])
            {
                if (sourceOwned[index])
                    continue;

                // A repeated occurrence of an already-grouped capture: it must read the same member
                // path from the same closure type and only adds another live handle to the group.
                if (!byParameter.TryGetValue(index, out var existingGroup))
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
            var group = new Group(capture, slot) { ParameterIndex = index };
            byParameter.Add(index, groups.Count);
            groups.Add(group);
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
            group.Reader = CompileReader(group.Capture, normalizers?[group.ParameterIndex]);
            if (group.Reader is null)
                return null;
        }

        return new InvocationSlotBinder(
            [.. groups], valueListGroups, [.. sourcePlans], captures, [.. fixedValues], normalizers, captures.Length, parameterCount);
    }

    private static InvocationSlotBinder? CreateForNoCaptures(DbParameterCollection? dbCommandParams)
        => dbCommandParams is null
            ? null
            : dbCommandParams.Count == 0 ? new InvocationSlotBinder([], [], [], [], [], null, 0, 0) : null;

    /// <summary>
    /// Resolves the capture slots of one computed source against the publication slots. Each source
    /// slot selects the first matching capture occurrence; every other occurrence of the same slot is
    /// validated to be the same live instance at bind time.
    /// </summary>
    private static bool TryResolveSource(
        ParameterSource source, ShapeCapture[] captures, out ResolvedSource? resolved)
    {
        resolved = null;
        if (source.Slots.Length == 0)
        {
            resolved = new ResolvedSource(source, [], []);
            return true;
        }

        var first = new int[source.Slots.Length];
        var all = new int[source.Slots.Length][];
        for (var s = 0; s < source.Slots.Length; s++)
        {
            var slot = source.Slots[s];
            List<int>? matches = null;
            for (var i = 0; i < captures.Length; i++)
            {
                if (captures[i].ClosureType != slot.ClosureType
                    || !SamePath(captures[i].Path, slot.Path))
                    continue;
                (matches ??= []).Add(i);
            }

            if (matches is null)
                return false;

            first[s] = matches[0];
            all[s] = [.. matches];
        }

        resolved = new ResolvedSource(source, first, all);
        return true;
    }

    /// <summary>
    /// Reads every capture slot exactly once from its live closure and writes the values into the
    /// invocation-owned array at the compiled statement's positions.
    /// </summary>
    /// <param name="handles">The live handles captured by the probe, in slot order.</param>
    /// <param name="values">The invocation-owned array in placeholder order.</param>
    /// <param name="command">
    /// The fresh command being executed, or <see langword="null"/> when only capture-backed sources are
    /// present. External sources (a raw-source parameter bag) read their current value from it.
    /// </param>
    /// <param name="evaluatedPartitions">
    /// The value-list partitions this call's shape evaluation already produced, keyed by capture
    /// slot, or <see langword="null"/> when the caller evaluated none.
    /// </param>
    /// <param name="evaluatedLookups">
    /// The lookup entries this call's shape evaluation already produced, keyed by capture slot,
    /// or <see langword="null"/> when the caller evaluated none.
    /// </param>
    /// <param name="preReadValues">
    /// Slot values already read for layout grouping in this same preparation, aligned by capture
    /// occurrence, or <see langword="null"/> when none were read (#559 B-02 round 5).
    /// </param>
    /// <param name="preReadHasValue">
    /// Which entries of <paramref name="preReadValues"/> were actually read.
    /// </param>
    /// <returns><see langword="true"/> when the slots matched and every value was written.</returns>
    internal BindOutcome TryBind(ReadOnlySpan<object?> handles, object?[] values, QueryCommand? command = null,
        IReadOnlyDictionary<EvaluatedPartitionKey, InValuesPartition>? evaluatedPartitions = null,
        IReadOnlyDictionary<EvaluatedPartitionKey, List<LookupEntry>>? evaluatedLookups = null,
        object?[]? preReadValues = null,
        bool[]? preReadHasValue = null)
    {
        // #559 B-02 round 5: slot values already read for layout grouping in this same
        // preparation are reused at bind (see ReadGroupValueCore), so a repeated-slot
        // getter is evaluated once per preparation, not again at bind.
        if (handles.Length != _handleCount || values.Length != _parameterCount)
        {
            Interlocked.Increment(ref _bindRejected);
            return BindOutcome.Rejected;
        }

        // Validate the whole slot set before reading a single value: every occurrence of a captured
        // name must resolve to the same live closure instance and the expected declared type.
        foreach (var group in _groups)
        {
            if (!ValidateClosure(handles, group.HandleIndices[0], group.Capture.ClosureType))
            {
                Interlocked.Increment(ref _bindRejected);
                return BindOutcome.Rejected;
            }

            for (var i = 1; i < group.HandleIndices.Count; i++)
            {
                if (!ReferenceEquals(handles[group.HandleIndices[0]], handles[group.HandleIndices[i]]))
                {
                    // #559 B-02: distinct live sources merged into one placeholder (the
                    // publication invocation read them from one instance). Bindable iff
                    // the slot member reads equal values from every source; genuinely
                    // different values are a different layout (distinct placeholders),
                    // reported as a layout conflict for the planner's miss path.
                    var first = ReadGroupValueCore(group, handles, group.HandleIndices[0], preReadValues, preReadHasValue);
                    var other = ReadGroupValueCore(group, handles, group.HandleIndices[i], preReadValues, preReadHasValue);
                    if (!Equals(first, other))
                    {
                        Interlocked.Increment(ref _bindRejected);
                        return BindOutcome.LayoutConflict;
                    }
                }
            }
        }

        foreach (var group in _valueListGroups)
        {
            if (group.Source is { } source && !ValidateSource(source, handles))
            {
                Interlocked.Increment(ref _bindRejected);
                return BindOutcome.Rejected;
            }
        }

        foreach (var plan in _sourcePlans)
        {
            if (!ValidateSource(plan.Source, handles))
            {
                Interlocked.Increment(ref _bindRejected);
                return BindOutcome.Rejected;
            }
        }

        // Stage the closure references into the invocation-owned array before any reader runs. A
        // captured getter may execute a nested query, which reuses the thread-static probe buffer; the
        // staged references keep the outer bind independent of it. The group indices are unique.
        foreach (var group in _groups)
            values[group.ParameterIndex] = handles[group.HandleIndices[0]];

        foreach (var group in _valueListGroups)
        {
            if (group.Source is { FirstIndices.Length: > 0 } source)
                values[group.ParameterIndices[0]] = handles[source.FirstIndices[0]];
        }

        foreach (var group in _groups)
            values[group.ParameterIndex] = ReadGroupValueCore(group, handles, group.HandleIndices[0], preReadValues, preReadHasValue) ?? DBNull.Value;

        // Round 6: per-key occurrence counters in group order, matching the planner's
        // per-key occurrence assignment in site-evaluation order.
        Dictionary<EvaluatedPartitionKey, int>? occurrences = null;
        foreach (var group in _valueListGroups)
        {
            if (!TryBindValueList(group, handles, command, values, evaluatedPartitions, evaluatedLookups, ref occurrences))
            {
                Interlocked.Increment(ref _bindRejected);
                return BindOutcome.Rejected;
            }
        }

        foreach (var plan in _sourcePlans)
        {
            if (!TryReadSource(plan.Source, handles, command, out var value))
            {
                Interlocked.Increment(ref _bindRejected);
                return BindOutcome.Rejected;
            }

            values[plan.ParameterIndex] = Normalize(plan.ParameterIndex, value) ?? DBNull.Value;
        }

        foreach (var fixedValue in _fixedValues)
            values[fixedValue.Index] = fixedValue.Value;

        Interlocked.Increment(ref _bindHits);
        ParameterBindingCounters.RecordLayoutHit();
        return BindOutcome.Bound;
    }

    /// <summary>Validates every occurrence behind each source slot without reading a value.</summary>
    internal static bool TryResolveSourceHandles(ParameterSource source, ShapeCapture[] captures,
        object?[] handles, out object?[]? selected)
    {
        selected = null;
        if (!TryResolveSource(source, captures, out var resolved) || resolved is null
            || !ValidateSource(resolved, handles))
            return false;
        selected = SelectSourceHandles(resolved, handles);
        return true;
    }

    private static bool ValidateSource(ResolvedSource source, ReadOnlySpan<object?> handles)
    {
        for (var s = 0; s < source.FirstIndices.Length; s++)
        {
            var slotHandles = source.AllIndices[s];
            var first = source.FirstIndices[s];
            if (!ValidateClosure(handles, first, source.Source.Slots[s].ClosureType))
                return false;

            for (var i = 1; i < slotHandles.Length; i++)
            {
                if (!ReferenceEquals(handles[first], handles[slotHandles[i]]))
                    return false;
            }
        }

        return true;
    }

    private static bool TryReadSource(
        ResolvedSource source, ReadOnlySpan<object?> handles, QueryCommand? command, out object? value)
        => source.Source.TryEvaluate(command, SelectSourceHandles(source, handles), out value);

    private static object?[]? SelectSourceHandles(ResolvedSource source, ReadOnlySpan<object?> handles)
    {
        object?[]? slotHandles = null;
        if (source.FirstIndices.Length > 0)
        {
            slotHandles = new object?[source.FirstIndices.Length];
            for (var i = 0; i < slotHandles.Length; i++)
                slotHandles[i] = handles[source.FirstIndices[i]];
        }

        return slotHandles;
    }

    private static bool ValidateClosure(ReadOnlySpan<object?> handles, int index, Type closureType)
        => handles[index] is { } closure && closureType.IsInstanceOfType(closure);

    private bool TryBindValueList(
        ValueListGroup group, ReadOnlySpan<object?> handles, QueryCommand? command, object?[] values,
        IReadOnlyDictionary<EvaluatedPartitionKey, InValuesPartition>? evaluatedPartitions,
        IReadOnlyDictionary<EvaluatedPartitionKey, List<LookupEntry>>? evaluatedLookups,
        ref Dictionary<EvaluatedPartitionKey, int>? occurrences)
    {
        // #556 narrow-fix (a6): the shape evaluation of this very call already evaluated the
        // captured collection into a partition (that read is what folded its length into the
        // plan key). When the evaluated partition of this group is unambiguously available,
        // bind from it instead of evaluating the source expression a second time. Groups
        // without an evaluated partition (ambiguous slot lists, slot-free sources, callers
        // that pass none) keep the source-evaluation path unchanged.
        // Round 2 (556-A7-COMPUTED-COLLECTION-REREAD): a computed collection over exactly
        // one capture slot (e.g. holder.List.ToArray()) resolves to that slot's evaluated
        // partition the same way; its shape evaluation already produced the collection.
        // Round 3 (556-COMPUTED-MULTISLOT-HIT): a computed collection over several capture
        // slots (e.g. a.List.Concat(b.List)) resolves by its ordered slot list the same way;
        // its shape evaluation already read every source once to fold the total length into
        // the plan key, so the bind must not evaluate the expression a second time.
        // Round 4 (556-COMPUTED-AMBIGUOUS-PARTITION-HIT): the key also carries the computed
        // source's reader site identity, so two different computations over the same ordered
        // slots (Concat vs Union in one predicate) resolve to their own partitions instead of
        // both falling back to per-group evaluation.
        // Round 6 (556-DUPLICATE-PARTITION-BOUNDARIES): groups sharing one full key resolve
        // by per-key occurrence below, so identical computations and plain duplicates each
        // bind their own site's partition (no first-partition substitution, no fallback).
        EvaluatedPartitionKey? slotKey = null;
        if (group.Binding.ComputedSource is null
            && group.Binding.Source is { } sourceCapture)
        {
            slotKey = new EvaluatedPartitionKey(
                new ParameterSlotKey(sourceCapture.ClosureType, sourceCapture.Path));
        }
        else if (group.Binding.ComputedSource is { } computedSource
            && computedSource.Slots is { Length: > 0 } computedSlots
            && computedSource.ReaderSiteKey is { } site)
        {
            var keys = new ParameterSlotKey[computedSlots.Length];
            for (var i = 0; i < computedSlots.Length; i++)
                keys[i] = new ParameterSlotKey(computedSlots[i].ClosureType, computedSlots[i].Path);
            slotKey = new EvaluatedPartitionKey(keys, site);
        }

        // Round 6 (556-DUPLICATE-PARTITION-BOUNDARIES): groups sharing one full key bind
        // their own site's partition by per-key occurrence (groups are processed in
        // parameter order, sites were evaluated in predicate order).
        if (slotKey is { } baseKey)
        {
            occurrences ??= [];
            var occurrence = occurrences.GetValueOrDefault(baseKey);
            occurrences[baseKey] = occurrence + 1;
            var resolvedKey = baseKey.WithOccurrence(occurrence);
            if (group.Binding.Kind == ValueListBindingKind.Lookup
                && evaluatedLookups is not null
                && evaluatedLookups.TryGetValue(resolvedKey, out var entries))
            {
                return TryBindLookupEntries(group, entries, values);
            }

            if (group.Binding.Kind != ValueListBindingKind.Lookup
                && evaluatedPartitions is not null
                && evaluatedPartitions.TryGetValue(resolvedKey, out var evaluated))
            {
                if (evaluated.Tuple is { } tuplePartition)
                {
                    if (group.Binding.Kind == ValueListBindingKind.Tuple)
                        return TryBindTuplePartition(group, tuplePartition, values);
                }
                else if (group.Binding.Kind == ValueListBindingKind.Scalar)
                {
                    return TryBindScalar(group, evaluated.NonNull, values);
                }
                else if (group.Binding.Kind == ValueListBindingKind.Array)
                {
                    return TryBindArray(group, evaluated.NonNull, values);
                }
            }
        }

        object? raw = null;
        if (group.Source is { } source)
        {
            if (!TryReadSource(source, handles, command, out raw))
                return false;
        }

        return group.Binding.Kind switch
        {
            ValueListBindingKind.Scalar => TryBindScalar(
                group, group.Source is null ? group.Binding.StableElements : raw, values),
            ValueListBindingKind.Tuple => TryBindTuple(group, raw, values),
            ValueListBindingKind.Array => TryBindArray(group, group.Source is null ? null : raw, values),
            ValueListBindingKind.Lookup => TryBindLookup(group, raw, values),
            _ => false,
        };
    }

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

        return TryBindTuplePartition(group, tuple, values);
    }

    private bool TryBindTuplePartition(ValueListGroup group, InValuesTuplePartition tuple, object?[] values)
    {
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
        => TryBindLookupEntries(group, DictionaryLookup.ToEntries(raw), values);

    private bool TryBindLookupEntries(ValueListGroup group, List<LookupEntry> entries, object?[] values)
    {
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

    // #559 B-02 round 5: a group value from the layout's pre-read (normalized exactly as
    // the compiled reader would) when available, otherwise the compiled reader itself.
    private object? ReadGroupValueCore(Group group, ReadOnlySpan<object?> handles, int handleIndex,
        object?[]? preReadValues, bool[]? preReadHasValue)
    {
        if (preReadValues is not null && preReadHasValue is not null
            && handleIndex < preReadValues.Length && preReadHasValue[handleIndex])
            return Normalize(group.ParameterIndex, preReadValues[handleIndex]);

        return group.Reader!(handles[handleIndex]);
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
            // provable; a plan that would need it is not published.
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

        /// <summary>
        /// The resolved source collection (a captured collection or a closure-free computed source),
        /// or <see langword="null"/> for a shape-stable inline list.
        /// </summary>
        internal ResolvedSource? Source { get; set; }
    }

    /// <summary>One computed parameter and the live source it is evaluated from.</summary>
    private sealed class SourcePlan
    {
        internal SourcePlan(int parameterIndex, ResolvedSource source)
        {
            ParameterIndex = parameterIndex;
            Source = source;
        }

        internal int ParameterIndex { get; }

        internal ResolvedSource Source { get; }
    }

    /// <summary>
    /// A source resolved against the publication slots. One handle per source slot is read; every
    /// other occurrence of the same slot is validated to be the same live instance.
    /// </summary>
    private sealed class ResolvedSource
    {
        internal ResolvedSource(ParameterSource source, int[] firstIndices, int[][] allIndices)
        {
            Source = source;
            FirstIndices = firstIndices;
            AllIndices = allIndices;
        }

        internal ParameterSource Source { get; }

        /// <summary>The first live handle position for each source slot.</summary>
        internal int[] FirstIndices { get; }

        /// <summary>Every live handle position that reads each source slot, for instance validation.</summary>
        internal int[][] AllIndices { get; }
    }
}
