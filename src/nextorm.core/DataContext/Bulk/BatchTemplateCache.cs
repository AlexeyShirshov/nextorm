using System.Diagnostics.CodeAnalysis;
using System.Globalization;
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

    internal readonly record struct Settings(
        object? Dialect, object? Metadata, bool SnakeCase, string? Table, string? Schema,
        bool AutoMapped, bool QuoteIdentifiers, KeywordCase KeywordCase, SqlStatementType Statement = SqlStatementType.Select);

    internal readonly record struct EntryKey(Key Step, BatchReadScope? Scope, int ScopePosition);

    internal readonly struct Key(Settings settings, ShapeKey shape) : IEquatable<Key>
    {
        private readonly Settings _settings = settings;
        private readonly ShapeKey _shape = shape;
        internal ShapeKey Shape => _shape;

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

        public bool Equals(Key other) => _settings == other._settings && _shape.Hash == other._shape.Hash
            && _shape.Header == other._shape.Header
            && _shape.Tokens.AsSpan().SequenceEqual(other._shape.Tokens);

        public override bool Equals(object? obj) => obj is Key other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(_settings, _shape.Hash);
    }

    internal sealed class Template
    {
        private readonly string[] _text;
        private readonly int[] _occurrences;
        private readonly Slot[] _slots;

        private Template(string[] text, int[] occurrences, Slot[] slots)
        {
            _text = text;
            _occurrences = occurrences;
            _slots = slots;
        }

        internal int SlotCount => _slots.Length;

        internal static Template? TryCreate(SqlParameterTemplate source, List<Parameter> parameters, ShapeKey shape, string prefix, int position)
        {
            var slots = new Slot[parameters.Count];
            for (var i = 0; i < slots.Length; i++)
            {
                if (Slot.Describe(parameters[i], prefix, position) is not { } slot)
                    return null;
                slots[i] = slot;
            }

            // Every live field the shape excluded from identity must have a binder. If a renderer
            // evaluated a field away or inlined it into SQL, that shape is not a reusable template.
            foreach (var capture in shape.Captures)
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

            return new Template(text, occurrences, slots);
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
                if (parameter.CapturedKey is not null && parameter.Name.StartsWith(prefix, StringComparison.Ordinal))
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
