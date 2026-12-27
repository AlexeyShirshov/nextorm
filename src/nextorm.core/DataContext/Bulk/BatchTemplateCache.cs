using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

// A batch step template owns only shape tokens, SQL spans between placeholders, and logical slots.
// Neither the current command/closure nor the real parameter names belong to the static cache.
internal static class BatchTemplateCache
{
    private const int Capacity = 256;
    private static readonly Lock _gate = new();
    private static readonly Dictionary<EntryKey, Template> _entries = [];
    private static readonly ConditionalWeakTable<object, object> _stamps = new();

    internal static object? Stamp(object? value) => value is null ? null : _stamps.GetValue(value, static _ => new object());

    internal static bool TryGet(EntryKey key, [NotNullWhen(true)] out Template? template)
    {
        lock (_gate)
            return _entries.TryGetValue(key, out template);
    }

    internal static void Set(EntryKey key, Template template)
    {
        lock (_gate)
        {
            if (_entries.Count >= Capacity)
                _entries.Clear();
            _entries.TryAdd(key, template);
        }
    }

    internal static void Clear()
    {
        lock (_gate)
            _entries.Clear();
    }

    // ContextType is set by batch reads and by batch predicate mutations: it keeps the
    // context partition the old raw ShapeHeader carried, which the prepared packed
    // shape does not encode. Insert templates leave it null, as their old default
    // header did.
    internal readonly record struct Settings(
        object? Dialect, object? Metadata, bool SnakeCase, string? Table, string? Schema,
        bool AutoMapped, bool QuoteIdentifiers, KeywordCase KeywordCase, SqlStatementType Statement = SqlStatementType.Select,
        Type? ContextType = null);

    internal readonly record struct EntryKey(Key Step, BatchReadScope? Scope, int ScopePosition);

    // Every batch step (read, insert, update, delete) keys on its prepared packed
    // shape alone; there is no secondary raw ShapeKey form.
    internal readonly struct Key : IEquatable<Key>
    {
        private readonly Settings _settings;
        private readonly PackedShapeTokens? _packed;

        internal Key(Settings settings, PackedShapeTokens packed)
        {
            _settings = settings;
            _packed = packed;
        }

        internal PackedShapeTokens? PackedShape => _packed;

        // A plain mapped table cannot refer to a batch's @variable. A schema-qualified name
        // can also be isolated from temporary tables and views, if the dialect can prove it.
        internal bool IsIndependentOfBatchProducers(bool tableVariablesOnly, ISqlDialect dialect, HashSet<string>? comparableTempNames)
        {
            if (_settings.Metadata is null || _settings.Table is not { Length: > 0 } table
                || !BatchReadExpression.IsPlainIdentifier(table.AsSpan(table[0] == '#' ? 1 : 0)))
            {
                return false;
            }

            if (_settings.Schema is { } schema)
            {
                return BatchReadExpression.IsPlainIdentifier(schema)
                    && (tableVariablesOnly || dialect is SqlDialectBase sql
                        && sql.IsBatchReadSchemaIsolatedFromTemporarySources(schema));
            }

            // An auto-mapped name can still be changed by the naming convention during rendering.
            return tableVariablesOnly || (comparableTempNames is not null && table[0] != '#'
                && !(_settings.AutoMapped && _settings.SnakeCase) && !comparableTempNames.Contains(table));
        }

        public bool Equals(Key other)
        {
            if (_settings != other._settings)
                return false;
            if (_packed is null || other._packed is null)
                return _packed is null && other._packed is null;

            return _packed.Matches(other._packed);
        }

        public override bool Equals(object? obj) => obj is Key other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(_settings, _packed?.Fingerprint ?? 0);
    }

    internal sealed class Template
    {
        private readonly string[] _text;
        private readonly int[] _occurrences;
        private readonly Slot[] _slots;
        private readonly CaptureDescriptor?[] _captureDescriptors;
        private readonly int _generatedCount;
        // #559 B-03 round 2: the canonical slot binder compiled at publication from the
        // miss-time captures/parameters and the preparation's occurrence map. A hit binds
        // exclusively through it — the template never reads a capture itself.
        private readonly InvocationSlotBinder? _binder;

        private Template(string[] text, int[] occurrences, Slot[] slots, CaptureDescriptor?[] captureDescriptors, int generatedCount, InvocationSlotBinder? binder)
        {
            _text = text;
            _occurrences = occurrences;
            _slots = slots;
            _captureDescriptors = captureDescriptors;
            _generatedCount = generatedCount;
            _binder = binder;
        }

        internal int SlotCount => _slots.Length;

        // A capture-only template (batch reads and predicate-only batch deletes): every
        // rendered parameter binds from one prepared capture slot.
        internal static Template? TryCreate(SqlParameterTemplate source, List<Parameter> parameters, ShapeCapture[] captures, string prefix, int position, int[]? occurrenceMap = null)
            => TryCreateCore(source, parameters, captures, prefix, position, leadingGeneratedSlots: 0, occurrenceMap);

        // A template whose first parameters are caller-known generated bindings (the
        // SET list of a batch update, or every VALUES cell of a batch insert) and
        // whose remaining parameters are prepared capture slots.
        internal static Template? TryCreate(SqlParameterTemplate source, List<Parameter> parameters, ShapeCapture[] captures, string prefix, int position, int leadingGeneratedSlots, int[]? occurrenceMap = null)
            => TryCreateCore(source, parameters, captures, prefix, position, leadingGeneratedSlots, occurrenceMap);

        private static Template? TryCreateCore(SqlParameterTemplate source, List<Parameter> parameters, ShapeCapture[] captures, string prefix, int position, int leadingGeneratedSlots, int[]? occurrenceMap)
        {
            if (leadingGeneratedSlots < 0 || leadingGeneratedSlots > parameters.Count)
                return null;

            var slots = new Slot[parameters.Count];
            var captureDescriptors = new CaptureDescriptor?[parameters.Count];
            for (var i = 0; i < slots.Length; i++)
            {
                if (Slot.Describe(parameters[i], prefix, position) is not { } slot)
                    return null;

                if (i < leadingGeneratedSlots)
                {
                    // Generated slots lead the binding list in allocation order: the
                    // miss render allocated p{position}, p{position + 1}, ... in order.
                    if (slot.Capture is not null || slot.GeneratedOffset != i)
                        return null;
                }
                else
                {
                    if (slot.Capture is not { } captureName
                        || !TryResolveCaptureDescriptor(captureName, captures, out var descriptor)
                        || !RuntimeTypeMatches(slot.ValueType, descriptor.DeclaredValueType))
                    {
                        return null;
                    }

                    captureDescriptors[i] = descriptor;
                }

                slots[i] = slot;
            }

            // Every live field the shape excluded from identity must have a binder. If a renderer
            // evaluated a field away or inlined it into SQL, that shape is not a reusable template.
            foreach (var capture in captures)
            {
                var found = false;
                foreach (var slot in slots)
                    found |= slot.Capture == capture.Name;
                if (!found)
                    return null;
            }

            var seen = new bool[slots.Length];
            var occurrences = new int[source.OccurrenceCount];
            var text = new string[occurrences.Length + 1];
            var offset = 0;
            for (var i = 0; i < occurrences.Length; i++)
            {
                var occurrence = source.Occurrences[i];
                text[i] = source.StatementText[offset..occurrence.Start];
                occurrences[i] = occurrence.BindingId;
                seen[occurrence.BindingId] = true;
                offset = occurrence.Start + occurrence.Length;
            }
            text[^1] = source.StatementText[offset..];
            foreach (var exists in seen)
                if (!exists)
                    return null;

            // #559 B-03 round 2: a capture template is publishable only with its canonical
            // binder compiled from the miss-time captures, parameter descriptors and the
            // preparation's occurrence map (the same TryBuild path prepared hits use). The
            // binder reads names/counts from a parameter collection view of the miss-time
            // descriptors; generated leading slots stay caller-bound at hit time.
            InvocationSlotBinder? binder = null;
            if (captures.Length > 0)
            {
                var templateParameters = new List<System.Data.Common.DbParameter>(parameters.Count);
                foreach (var parameter in parameters)
                    templateParameters.Add(new PlanParameter(parameter.Name, null));
                // Generated leading parameters are caller-bound at hit time; mark them
                // fixed here so the binder's parameter accounting is complete (their
                // bound values are overwritten from the caller's generated arrays).
                var fixedSlots = InvocationSlotBinder.BuildFixedSlots(parameters);
                if (leadingGeneratedSlots > 0)
                {
                    fixedSlots ??= new InvocationSlotBinder.FixedSlot[parameters.Count];
                    for (var i = 0; i < leadingGeneratedSlots; i++)
                        fixedSlots[i] = new InvocationSlotBinder.FixedSlot(true, parameters[i].Value ?? DBNull.Value);
                }

                binder = InvocationSlotBinder.TryCreate(captures,
                    new PlanParameterCollection(templateParameters),
                    fixedSlots,
                    InvocationSlotBinder.BuildNormalizers(parameters),
                    InvocationSlotBinder.BuildValueLists(parameters),
                    InvocationSlotBinder.BuildCaptureNames(parameters),
                    InvocationSlotBinder.BuildSources(parameters),
                    occurrenceMap);
                if (binder is null)
                    return null;
            }

            return new Template(text, occurrences, slots, captureDescriptors, leadingGeneratedSlots, binder);
        }

        private static bool RuntimeTypeMatches(Type runtimeType, Type declaredType)
            => runtimeType == declaredType || Nullable.GetUnderlyingType(declaredType) == runtimeType;

        // Resolves the one proven descriptor behind a capture name. Every same-name
        // capture in the miss analysis must agree on the closure type, the declared
        // value type and the identical proven field; any disagreement is ambiguous
        // and no template is created.
        private static bool TryResolveCaptureDescriptor(string name, ShapeCapture[] captures, out CaptureDescriptor descriptor)
        {
            descriptor = null!;
            CaptureDescriptor? resolved = null;
            for (var i = 0; i < captures.Length; i++)
            {
                var capture = captures[i];
                if (!string.Equals(capture.Name, name, StringComparison.Ordinal))
                    continue;

                if (!IsProvenDirectField(capture, out var field))
                    return false;

                if (resolved is null)
                {
                    resolved = new CaptureDescriptor(capture.ClosureType, capture.ValueType, field);
                    continue;
                }

                if (resolved.ClosureType != capture.ClosureType
                    || resolved.DeclaredValueType != capture.ValueType
                    || !ReferenceEquals(resolved.Field, field))
                {
                    return false;
                }
            }

            if (resolved is null)
                return false;

            descriptor = resolved;
            return true;
        }

        // The only capture shape a template may reuse: one non-static field declared
        // directly on a compiler-generated closure (the direct-capture proof the
        // batch-read eligibility already requires). Reading it runs no user code, so
        // a hit never invokes a getter and a rejected hit never re-evaluates one.
        private static bool IsProvenDirectField(ShapeCapture capture, out FieldInfo field)
        {
            field = null!;
            if (capture.Path is not { Length: 1 } path
                || path[0] is not FieldInfo { IsStatic: false } candidate
                || candidate.DeclaringType != capture.ClosureType
                || candidate.FieldType != capture.ValueType
                || !capture.ClosureType.IsDefined(typeof(CompilerGeneratedAttribute)))
            {
                return false;
            }

            field = candidate;
            return true;
        }

        internal bool Matches(List<Parameter> parameters, string prefix, int position)
        {
            if (parameters.Count != _slots.Length)
                return false;
            for (var i = 0; i < _slots.Length; i++)
                if (_slots[i] != Slot.Describe(parameters[i], prefix, position))
                    return false;
            return true;
        }

        // Binds a capture-only hit from the prepared analysis. A template with
        // generated slots rejects here (its count does not match the empty caller
        // arrays); the caller renders normally.
        internal List<Parameter>? TryBind(ShapeCapture[] captures, object?[] handles, string prefix, object?[]? layoutValues = null, bool[]? layoutHasValue = null)
            => TryBindCore(captures, handles, prefix, [], [], layoutValues, layoutHasValue);

        // Binds a hit whose leading slots are caller-known generated parameters
        // (already converted, with names allocated from the caller's cursor in
        // generated-offset order) and whose remaining slots are capture slots.
        internal List<Parameter>? TryBind(ShapeCapture[] captures, object?[] handles, string prefix, string[] generatedNames, object?[] generatedValues, object?[]? layoutValues = null, bool[]? layoutHasValue = null)
            => TryBindCore(captures, handles, prefix, generatedNames, generatedValues, layoutValues, layoutHasValue);

        private List<Parameter>? TryBindCore(
            ShapeCapture[] captures, object?[] handles, string prefix, string[] generatedNames, object?[] generatedValues, object?[]? layoutValues, bool[]? layoutHasValue)
        {
            if (captures.Length != handles.Length
                || generatedNames.Length != _generatedCount
                || generatedValues.Length != _generatedCount)
            {
                return null;
            }

            // Phase 1: resolve and validate every slot without reading a captured
            // value. A same-name capture is usable only when every occurrence has
            // the exact stored closure type, declared value type and proven field,
            // reads from the identical receiver instance, and that receiver is an
            // instance of the closure type. A generated slot is usable only when
            // the caller supplied its name and a non-null value of the miss-time
            // runtime type. Any failure rejects the hit before a single value is
            // read, so the caller's ordinary render stays the first evaluation.
            for (var i = 0; i < _slots.Length; i++)
            {
                var slot = _slots[i];
                if (slot.Capture is not { } captureName)
                {
                    if (slot.GeneratedOffset < 0
                        || slot.GeneratedOffset >= generatedValues.Length
                        || string.IsNullOrEmpty(generatedNames[slot.GeneratedOffset])
                        || generatedValues[slot.GeneratedOffset] is not { } generatedValue
                        || generatedValue.GetType() != slot.ValueType)
                    {
                        return null;
                    }

                    continue;
                }

                if (_captureDescriptors[i] is not { } descriptor)
                    return null;

                object? receiver = null;
                var found = false;
                for (var j = 0; j < captures.Length; j++)
                {
                    var capture = captures[j];
                    if (!string.Equals(capture.Name, captureName, StringComparison.Ordinal))
                        continue;

                    if (capture.ClosureType != descriptor.ClosureType
                        || capture.ValueType != descriptor.DeclaredValueType
                        || capture.Path is not { Length: 1 } path
                        || !ReferenceEquals(path[0], descriptor.Field)
                        || handles[j] is not { } handle
                        || !descriptor.ClosureType.IsInstanceOfType(handle))
                    {
                        return null;
                    }

                    if (!found)
                    {
                        receiver = handle;
                        found = true;
                        continue;
                    }

                    // Same-name occurrences on different receiver instances are an
                    // ambiguous capture: binding by name would guess a value.
                    if (!ReferenceEquals(receiver, handle))
                        return null;
                }

                if (!found)
                    return null;
            }

            // Phase 2 (#559 B-03 round 2): extraction and binding go through the canonical
            // InvocationSlotBinder compiled at publication — the template reads no capture
            // itself. Layout pre-reads from this preparation are handed over exactly like
            // the planner hit path, so a repeated-slot value is evaluated once. Any outcome
            // other than Bound rejects the hit and the caller renders normally.
            var boundValues = new object?[_slots.Length];
            var hasCaptureSlots = false;
            foreach (var slot in _slots)
                hasCaptureSlots |= slot.Capture is not null;
            if (hasCaptureSlots)
            {
                if (_binder is null)
                    return null;
                if (_binder.TryBind(handles, boundValues, command: null,
                        preReadValues: layoutValues, preReadHasValue: layoutHasValue) != BindOutcome.Bound)
                    return null;
            }

            var parameters = new List<Parameter>(_slots.Length);
            for (var i = 0; i < _slots.Length; i++)
            {
                var slot = _slots[i];
                if (slot.Capture is { } captureName)
                {
                    var value = boundValues[i];
                    if (value is null || value is DBNull || value.GetType() != slot.ValueType)
                        return null;

                    parameters.Add(new Parameter(string.Concat(prefix, captureName), value)
                    {
                        DbType = slot.DbType,
                        Precision = slot.Precision,
                        Scale = slot.Scale,
                        CaptureName = captureName,
                    });
                    continue;
                }

                parameters.Add(new Parameter(generatedNames[slot.GeneratedOffset], generatedValues[slot.GeneratedOffset]!)
                {
                    DbType = slot.DbType,
                    Precision = slot.Precision,
                    Scale = slot.Scale,
                });
            }

            return parameters;
        }

        private sealed record CaptureDescriptor(Type ClosureType, Type DeclaredValueType, FieldInfo Field);

        internal string Format(ISqlDialect dialect, IReadOnlyList<Parameter> parameters)
        {
            if (_occurrences.Length == 0)
                return _text[0];

            using var activity = QueryActivities.Source.StartActivity(QueryActivities.SqlRender);
            var placeholders = new string[parameters.Count];
            for (var i = 0; i < placeholders.Length; i++)
                placeholders[i] = dialect.MakeParam(parameters[i].Name);

            var length = _text[^1].Length;
            for (var i = 0; i < _occurrences.Length; i++)
                length += _text[i].Length + placeholders[_occurrences[i]].Length;

            return string.Create(length, (Template: this, Placeholders: placeholders), static (destination, state) =>
            {
                var position = 0;
                for (var i = 0; i < state.Template._occurrences.Length; i++)
                {
                    var text = state.Template._text[i];
                    text.AsSpan().CopyTo(destination[position..]);
                    position += text.Length;
                    var placeholder = state.Placeholders[state.Template._occurrences[i]];
                    placeholder.AsSpan().CopyTo(destination[position..]);
                    position += placeholder.Length;
                }
                state.Template._text[^1].AsSpan().CopyTo(destination[position..]);
            });
        }

        private readonly record struct Slot(string? Capture, int GeneratedOffset, Type ValueType, System.Data.DbType? DbType, byte? Precision, byte? Scale)
        {
            internal static Slot? Describe(Parameter parameter, string prefix, int position)
            {
                if (parameter.HasConversion || parameter.Value is null)
                    return null;

                var valueType = parameter.Value.GetType();
                if (parameter.CapturedSlotKey is not null && parameter.Name.StartsWith(prefix, StringComparison.Ordinal))
                    return new Slot(parameter.Name[prefix.Length..], -1, valueType, parameter.DbType, parameter.Precision, parameter.Scale);

                if (parameter.Name.StartsWith('p')
                    && int.TryParse(parameter.Name.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var ordinal)
                    && ordinal >= position)
                {
                    return new Slot(null, ordinal - position, valueType, parameter.DbType, parameter.Precision, parameter.Scale);
                }

                return null;
            }
        }

    }
}
