using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

public partial class QueryCommand
{
    internal sealed partial class RawShape
    {
        /// <summary>
        /// The canonical token stream of this descriptor, materialised on publication. A warm probe
        /// compares a rented buffer against this array or streams the graph if the buffer expired.
        /// </summary>
        internal RawShapeToken[]? Tokens;

        /// <summary>
        /// The live closure instances of <see cref="Closures"/>, in the same occurrence order. Only a
        /// probe walk populates it; publication clears it before the shape enters the store, so the
        /// cached identity never roots a caller closure.
        /// </summary>
        internal object?[]? Handles;

        /// <summary>
        /// The publication capture slots: the closure type, member path and parameter name of every
        /// captured read, in <see cref="Closures"/> order. Types, members and names only — never a
        /// closure instance.
        /// </summary>
        internal ShapeCapture[]? Captures;

        /// <summary>The publishability gates observed by the capture walk.</summary>
        internal RawScanFlags ScanFlags;

        /// <summary>
        /// Generation of the materialised probe token stream this descriptor's fingerprint walk
        /// published on the capturing thread. Zero for shapes not produced by a probe walk. A
        /// following <see cref="MatchesStored"/> may read that buffer only while it is still the
        /// current generation; any later probe walk supersedes it and the compare streams again.
        /// </summary>
        internal int ProbeGeneration;

        /// <summary>
        /// When set (isolated planner probe-view path and the matching publication alias only), the
        /// closure-identity block emits the closure <see cref="Type"/> instead of the instance token.
        /// Every other identity path keeps exact instance tokens; a structural stream can only be
        /// consumed by the direct binder path and never by staged adoption.
        /// </summary>
        internal bool StructuralClosureMarkers;

        /// <summary>
        /// Set only on the leased probe view of a widened raw-direct shape (flat join, ordering/
        /// paging or a simple grouping — issue #459 E3): the direct holder may serve it only when
        /// the probe carries no closures at all. The strict plain shapes keep the exact-identity
        /// and single-field structural binders exactly as before.
        /// </summary>
        internal bool DirectClosureFreeOnly;

        // Generation of this thread's last materialised raw probe stream (see ComputeFingerprint).
        [ThreadStatic] private static int _currentProbeGeneration;

        /// <summary>
        /// Invalidates this thread's materialised raw probe buffer and releases its token payloads.
        /// Called when the owning preparation releases its probe handles.
        /// </summary>
        internal static void InvalidateProbeBuffer()
        {
            _currentProbeGeneration = 0;
            ShapeTokenWriter.ReleaseRawMaterialized();
        }

        /// <summary>
        /// Builds the canonical token stream for this descriptor, including its nested union/CTE bodies.
        /// Returns <see langword="false"/> for a graph the stream cannot prove; the caller must then keep
        /// the command on the legacy route.
        /// </summary>
        /// <param name="captureClosures">
        /// Whether this build is the initial capture walk (it collects the closure identities, handles
        /// and capture slots). A replay rewrite reuses the inherited closure identities.
        /// </param>
        internal bool TryBuildTokens(bool captureClosures = false)
        {
            var writer = ShapeTokenWriter.CreateBuild(captureClosures);
            if (!WriteTokens(writer, captureClosures))
            {
                Tokens = null;
                return false;
            }

            Tokens = writer.ToArray();
            Fingerprint = writer.Hash;
            if (captureClosures)
                ScanFlags = writer.ScanFlags;
            return true;
        }

        /// <summary>
        /// Whether this published snapshot may also be indexed under its structural stream. Requires
        /// the full capture binder for exactly one scalar field capture, plus proof the WHERE clause
        /// was not replay-transformed for naming (UseCurrentNaming) or rebound for grouping: when the
        /// snapshot passed through comparison-clause replay, that path already verified the authored
        /// WHERE against the prepared form unchanged (HasUnchangedClause) before producing it.
        /// </summary>
        internal bool IsStructurallyPublishable(InvocationSlotBinder? binder)
            => UseCurrentWhere && !UseCurrentScalarProjection && !UseCurrentSorting && !UseCurrentWindows
               && binder is not null
               && binder.HandleCount == 1
               && Captures is { Length: 1 } captures
               && captures[0].Path is { Length: 1 } path
               && path[0] is FieldInfo { IsStatic: false } field
               && IsScalarCaptureType(field.FieldType)
               && !UseCurrentNaming
               && !RebindGrouping
               && !HasCtesToStage
               && Union is null
               && Ctes is null
               && _componentShapes is null
               && Components.IsEmpty;

        /// <summary>Whether <paramref name="type"/> is a scalar value a single captured field may hold.</summary>
        internal static bool IsScalarCaptureType(Type type)
            => type.IsPrimitive
               || type.IsEnum
               || type == typeof(string)
               || type == typeof(decimal)
               || type == typeof(DateTime)
               || type == typeof(DateOnly)
               || type == typeof(TimeOnly)
               || type == typeof(DateTimeOffset)
               || type == typeof(TimeSpan)
               || type == typeof(Guid);

        /// <summary>
        /// Computes the bucket fingerprint from one stream walk. The probe form also retains the
        /// emitted tokens in the rented writer's reused list (no token array is allocated), so the
        /// warm bucket comparison reads that buffer instead of walking the graph a second time.
        /// </summary>
        /// <param name="captureClosures">
        /// Whether this walk is the initial probe of a fresh command (it also collects the live closure
        /// handles for invocation binding). Publication rebuilds reuse the inherited identities instead.
        /// </param>
        /// <returns>The fingerprint, or <see langword="null"/> when the graph is not representable.</returns>
        internal int? ComputeFingerprint(bool captureClosures = true)
        {
            if (captureClosures)
                _currentProbeGeneration = 0;
            var writer = captureClosures ? ShapeTokenWriter.RentRawMaterialize(StructuralClosureMarkers) : ShapeTokenWriter.RentHash();
            try
            {
                if (!WriteTokens(writer, captureClosures, captureNested: captureClosures))
                    return null;

                if (captureClosures)
                {
                    ScanFlags = writer.ScanFlags;
                    ProbeGeneration = PreparedShape.NextProbeGeneration();
                    _currentProbeGeneration = ProbeGeneration;
                }

                return writer.Hash;
            }
            finally
            {
                writer.End();
                if (captureClosures && _currentProbeGeneration == 0)
                    ShapeTokenWriter.ReleaseRawMaterialized();
            }
        }

        /// <summary>
        /// Drops the live closure handles before the shape enters the plan store. Nested union/CTE
        /// bodies are part of the published graph and must release theirs too.
        /// </summary>
        internal void ReleaseHandles()
        {
            Handles = null;
            Union?.ReleaseHandles();
            if (Ctes is { Length: > 0 } ctes)
            {
                for (var i = 0; i < ctes.Length; i++)
                    ctes[i].Body.ReleaseHandles();
            }
        }

        /// <summary>
        /// Records the publication capture slots of this descriptor, including a replay snapshot whose
        /// receivers were rewritten to comparison constants (the member paths are unchanged). The call
        /// runs once on the miss, after the stream and the closure identities are already fixed, and
        /// never touches either.
        /// </summary>
        /// <returns><see langword="false"/> for a graph whose slots cannot be captured.</returns>
        internal bool TryBuildCaptures()
        {
            var writer = ShapeTokenWriter.CreateCaptureScan();
            var start = writer.CaptureCount;
            if (!WriteTokens(writer, captureClosures: false))
            {
                Captures = null;
                return false;
            }

            Captures = writer.TakeCaptures(start);
            return true;
        }

        /// <summary>
        /// Streams this descriptor's canonical token sequence and compares it with a stored stream,
        /// without materialising a fresh array. Used on the warm raw lookup.
        /// </summary>
        internal bool MatchesStored(RawShape stored)
        {
            var expected = stored.Tokens;
            if (expected is null)
                return false;

            // The fingerprint walk that produced this descriptor materialised its stream on this
            // thread; while that buffer is still this probe's, exact token equality against it
            // proves the match without a second walk of the graph. A superseded buffer (any later
            // probe walk) falls through to the streaming compare below.
            if (ProbeGeneration != 0
                && ProbeGeneration == _currentProbeGeneration
                && ShapeTokenWriter.TryMatchMaterialized(expected, out var buffered)
                && buffered)
                return true;

            var writer = ShapeTokenWriter.RentCompare(expected);
            try
            {
                return WriteTokens(writer, captureClosures: false) && writer.Matches;
            }
            finally
            {
                writer.End();
            }
        }

        /// <summary>
        /// Full raw structural differential between two descriptors. A fresh probe carries no array
        /// (only its fingerprint), so it is streamed against the stored side; two stored descriptors
        /// compare their arrays directly.
        /// </summary>
        internal bool Matches(RawShape other, QueryCommand comparerSource)
        {
            if (ReferenceEquals(this, other))
                return true;
            if (other is null)
                return false;

            _ = comparerSource;
            var left = Tokens;
            var right = other.Tokens;
            if (left is not null && right is not null)
                return left.AsSpan().SequenceEqual(right);
            if (left is null && right is not null)
                return MatchesStored(other);
            if (left is not null)
                return other.MatchesStored(this);

            return false;
        }

        private bool WriteTokens(ShapeTokenWriter writer, bool captureClosures, bool captureNested = false)
        {
            var closureStart = writer.ClosureCount;
            // A context-free raw graph has always been partitioned from a context-bound one even when
            // every effective setting coincides. Put the flag in the stream itself so nested CTE/union
            // bodies keep that partition too (the root-only fingerprint no longer sees them).
            writer.AddType(EntityType);
            writer.AddType(ResultType);
            writer.AddType(ProjectionType);
            // PlanMappingIdentity is a record struct of two object references whose equality is reference
            // equality; emitting the references avoids boxing it on every probe.
            writer.AddReference(Mapping.MetadataProvider);
            writer.AddReference(Mapping.VariantResolver);
            writer.AddObject(Dialect);
            // Each independent flag has a distinct bit, including the effective context settings.
            // The section-presence bits share the same word: an absent section (the common simple
            // shape) costs no token at all, and a present section is gated by its bit below instead
            // of a standalone boolean token. The encoding stays injective because every section
            // follows in a fixed order and a set bit always emits that section's full field
            // sequence, including the null-vs-empty distinctions inside it.
            var paged = Paging.Limit != 0 || Paging.Offset != 0 || Paging.HasWithTies;
            var hasSqlClauses = GroupingType != default || GroupingSets is not null
                || ArrayJoinKind != default || BindArrayJoinElement
                || SampleRatio.HasValue || SampleOffset != 0 || Settings is not null
                || Tag is not null || Hints is not null || TableHints is not null
                || IndexHints is not null || TablesInScopeHints is not null || IndexHintKind != default
                || ForJsonClause is not null
                || ForXmlClause is not null
                || TableSample is not null
                || Temporal is not null
                || RowLock is not null
                || SourceLockClause is not null
                || LimitBy is not null
                || DistinctOn is not null;
            var overrides = FilterScope is not null || QuoteIdentifiers.HasValue || NamingConventionIdentity is not null
                || KeywordCase.HasValue || CommandTimeout.HasValue || EagerLoadMode.HasValue
                || !EagerLoadShape.Parts.IsEmpty || !CollectionSlotShape.Parts.IsEmpty;
            var hasEffectiveSettings = EffectiveNamingConventionIdentity is not null
                || EffectiveKeywordCase != default || EffectiveCommandTimeout.HasValue
                || ContextEagerLoadMode.HasValue;
            var extraRoots = Group is not null || Having is not null || PreWhere is not null || PerParentPartition is not null;
            // Empty sorting and joins still encode a count. An empty window list opens
            // the source section as before, but has no entries within that section.
            var sources = (ArrayJoins is { Length: > 0 } ? 1 : 0)
                | (Sorting is not null ? 1 << 1 : 0)
                | (Joins is not null ? 1 << 2 : 0)
                | (From is not null ? 1 << 3 : 0)
                | (FromTable is not null ? 1 << 4 : 0)
                | (FromBinding is not null ? 1 << 5 : 0)
                | (Windows is { Count: > 0 } ? 1 << 6 : 0)
                | ((_componentShapes?.Length ?? Components.Count) != 0 ? 1 << 7 : 0);
            var hasSources = sources != 0 || Windows is not null || LimitBy is not null || DistinctOn is not null;
            var nested = UnionType != default || Union is not null || Ctes is not null;
            writer.AddInt(
                (IdentitySlotAliases ? 1 : 0)
                | (SingleRow ? 1 << 1 : 0)
                | (IsDistinct ? 1 << 2 : 0)
                | (GroupByWithTotals ? 1 << 3 : 0)
                | (Final ? 1 << 4 : 0)
                | (DocumentMode ? 1 << 5 : 0)
                | (IgnoreColumns ? 1 << 6 : 0)
                | (PerParentPaging ? 1 << 7 : 0)
                | (PerParentPagingEmbedded ? 1 << 8 : 0)
                | (DefaultOnEmpty ? 1 << 9 : 0)
                | (SingleScalar ? 1 << 10 : 0)
                | (HasPerParentEagerTopN ? 1 << 11 : 0)
                | (HasContext ? 1 << 12 : 0)
                | (EffectiveQuoteIdentifiers ? 1 << 13 : 0)
                | (paged ? 1 << 14 : 0)
                | (hasSqlClauses ? 1 << 15 : 0)
                | (overrides ? 1 << 16 : 0)
                | (hasEffectiveSettings ? 1 << 17 : 0)
                | (extraRoots ? 1 << 18 : 0)
                | (hasSources ? 1 << 19 : 0)
                | (nested ? 1 << 20 : 0)
                | (Exp is not null ? 1 << 21 : 0)
                | (Condition is not null ? 1 << 22 : 0)
                | (sources << 23));
            if (paged)
            {
                writer.AddInt(Paging.Limit);
                writer.AddInt(Paging.Offset);
                writer.AddBool(Paging.HasWithTies);
            }
            if (hasSqlClauses)
            {
                writer.AddEnum(GroupingType);
                if (!WriteGroupingSets(writer, GroupingSets))
                    return false;
                writer.AddEnum(ArrayJoinKind);
                writer.AddBool(BindArrayJoinElement);
                if (!WriteNullableDouble(writer, SampleRatio) || !WriteDouble(writer, SampleOffset)
                    || !WriteSettings(writer, Settings))
                    return false;
                writer.AddText(Tag);
                if (!WriteStringList(writer, Hints)
                    || !WriteStringList(writer, TableHints)
                    || !WriteStringList(writer, IndexHints)
                    || !WriteStringList(writer, TablesInScopeHints))
                    return false;
                writer.AddEnum(IndexHintKind);
                writer.AddObject(ForJsonClause);
                writer.AddObject(ForXmlClause);
                writer.AddObject(TableSample);
                writer.AddObject(Temporal);
                writer.AddObject(RowLock);
                writer.AddObject(SourceLockClause);
                writer.AddObject(LimitBy);
                writer.AddObject(DistinctOn);
            }

            if (overrides)
            {
                writer.AddObject(FilterScope);
                writer.AddNullableBool(QuoteIdentifiers);
                writer.AddReference(NamingConventionIdentity);
                writer.AddNullableEnum(KeywordCase);
                writer.AddNullableInt(CommandTimeout);
                writer.AddNullableEnum(EagerLoadMode);
                WriteParts(writer, EagerLoadShape.Parts);
                WriteParts(writer, CollectionSlotShape.Parts);
            }
            if (hasEffectiveSettings)
            {
                writer.AddReference(EffectiveNamingConventionIdentity);
                writer.AddEnum(EffectiveKeywordCase);
                writer.AddNullableInt(EffectiveCommandTimeout);
                writer.AddNullableEnum(ContextEagerLoadMode);
            }

            writer.SetField(RawExpressionField.Projection);
            var written = Exp is null || writer.WriteExpressionRoot(Exp);
            writer.SetField(RawExpressionField.Condition);
            written = written && (Condition is null || writer.WriteExpressionRoot(Condition));
            if (!written)
                return false;
            if (extraRoots)
            {
                writer.SetField(RawExpressionField.Group);
                if (!writer.WriteExpressionRoot(Group))
                    return false;
            }
            writer.SetField(RawExpressionField.Other);
            if (extraRoots && (!writer.WriteExpressionRoot(Having)
                || !writer.WriteExpressionRoot(PreWhere)
                || !writer.WriteExpressionRoot(PerParentPartition)))
                return false;

            if (hasSources && !WriteSources(writer))
                return false;

            if (captureClosures)
            {
                // A reentrant probe owns a different descriptor and cannot touch these slots.
                var borrow = StructuralClosureMarkers && ProbeViewActive && ReferenceEquals(this, _probeView);
                writer.TakeClosures(closureStart, out Closures, out Handles, out Captures,
                    borrow ? _probeSingleClosures ??= new object?[1] : null,
                    borrow ? _probeSingleHandles ??= new object?[1] : null);
            }

            // A zero closure count emits no token: the next token is the nested section's enum, the
            // parent's NestedEnd, or the end of the stream — never a Count — so an absent count is
            // unambiguous against a present one.
            var closures = Closures;
            if (closures is { Length: > 0 })
            {
                writer.AddCount(closures.Length);
                if (StructuralClosureMarkers)
                {
                    if (closures.Length != 1 || closures[0] is not Type receiverType)
                        return false;
                    writer.AddOwnerType(receiverType);
                }
                else
                {
                    for (var i = 0; i < closures.Length; i++)
                        writer.AddReference(closures[i]);
                }
            }

            if (!nested)
                return true;
            writer.AddEnum(UnionType);
            // A probe needs only the root fingerprint. Each node has already taken its
            // own closure slice before descending; scan flags accumulate across all bodies.
            // Publication and comparison instead replay the identities captured earlier.
            if (captureNested)
                return WriteNested(writer, Union, true) && WriteCtes(writer, Ctes, true);

            var scope = writer.SuppressCaptures();
            try
            {
                return WriteNested(writer, Union, false) && WriteCtes(writer, Ctes, false);
            }
            finally
            {
                writer.RestoreCaptures(scope);
            }
        }

        private bool WriteSources(ShapeTokenWriter writer)
        {
            // The canonical stream compares these clauses as whole objects; their captured receivers
            // still belong to the shape partition, so they are scanned without emitting tokens.
            if (!writer.ScanOnly(LimitBy?.Expression) || !writer.ScanOnly(DistinctOn?.Expression))
                return false;

            var arrayJoins = ArrayJoins;
            if (arrayJoins is { Length: > 0 })
            {
                writer.AddCount(arrayJoins.Length);
                for (var i = 0; i < arrayJoins.Length; i++)
                {
                    if (!writer.WriteExpressionRoot(arrayJoins[i]))
                        return false;
                }
            }

            if (Sorting is not null && !WriteSorting(writer, Sorting))
                return false;
            if (Joins is not null && !WriteJoins(writer, Joins))
                return false;
            if (From is not null && !WriteFrom(writer, From))
                return false;

            if (FromTable is not null)
                writer.AddText(FromTable);
            if (FromBinding is not null)
                writer.AddReference(FromBinding);
            return (Windows is not { Count: > 0 } || WriteWindows(writer, Windows))
                && ((_componentShapes?.Length ?? Components.Count) == 0 || WriteComponents(writer));
        }

        private static bool WriteNested(ShapeTokenWriter writer, RawShape? nested, bool captureNested)
        {
            if (nested is null)
            {
                writer.AddNull();
                return true;
            }

            // Recurse instead of appending a prebuilt array: the probe hashes or compares without
            // materialising nested token arrays, and the stream stays identical in every mode. The
            // boundary markers keep the nested stream distinct from the fields that follow it.
            writer.Add(RawShapeTokenKind.NestedStart);
            if (!nested.WriteTokens(writer, captureNested, captureNested))
                return false;
            writer.Add(RawShapeTokenKind.NestedEnd);
            return true;
        }

        private static bool WriteGroupingSets(ShapeTokenWriter writer, IReadOnlyList<int[]>? sets)
        {
            if (sets is null)
            {
                writer.AddNull();
                return true;
            }

            writer.AddCount(sets.Count);
            for (var i = 0; i < sets.Count; i++)
            {
                var set = sets[i];
                if (set is null)
                    return false;

                writer.AddCount(set.Length);
                for (var j = 0; j < set.Length; j++)
                    writer.AddInt(set[j]);
            }

            return true;
        }

        private static bool WriteSettings(ShapeTokenWriter writer, IReadOnlyList<KeyValuePair<string, string>>? settings)
        {
            if (settings is null)
            {
                writer.AddNull();
                return true;
            }

            writer.AddCount(settings.Count);
            for (var i = 0; i < settings.Count; i++)
            {
                writer.AddText(settings[i].Key);
                writer.AddText(settings[i].Value);
            }

            return true;
        }

        /// <summary>Null and empty are equivalent for these immutable fingerprint lists.</summary>
        private static void WriteParts(ShapeTokenWriter writer, ReadOnlySpan<string> parts)
        {
            writer.AddCount(parts.Length);
            for (var i = 0; i < parts.Length; i++)
                writer.AddText(parts[i]);
        }

        private static bool WriteStringList(ShapeTokenWriter writer, IReadOnlyList<string>? values)
        {
            if (values is null)
            {
                writer.AddNull();
                return true;
            }

            writer.AddCount(values.Count);
            for (var i = 0; i < values.Count; i++)
                writer.AddText(values[i]);

            return true;
        }

        private static bool WriteSorting(ShapeTokenWriter writer, Sorting[]? sorting)
        {
            if (sorting is null)
            {
                writer.AddNull();
                return true;
            }

            writer.AddCount(sorting.Length);
            for (var i = 0; i < sorting.Length; i++)
            {
                ref readonly var sort = ref sorting[i];
                writer.AddEnum(sort.Direction);
                writer.AddEnum(sort.NullsPosition);
                writer.AddNullableInt(sort.ColumnIndex);
                if (!writer.WriteExpressionRoot(sort.SortExpression))
                    return false;
            }

            return true;
        }

        private static bool WriteJoins(ShapeTokenWriter writer, JoinExpression[]? joins)
        {
            if (joins is null)
            {
                writer.AddNull();
                return true;
            }

            writer.AddCount(joins.Length);
            for (var i = 0; i < joins.Length; i++)
            {
                if (!WriteJoin(writer, joins[i]))
                    return false;
            }

            return true;
        }

        private static bool WriteJoin(ShapeTokenWriter writer, JoinExpression join)
        {
            writer.WriteJoinHeader(join);
            if (!writer.WriteExpressionRoot(join.JoinCondition))
                return false;
            if (join.ApplySource is null)
            {
                writer.AddNull();
                return WriteFrom(writer, join.From);
            }
            // The legacy closure scan reads only the join condition; the apply source is compared by
            // its expression shape alone, so a capture in it must not change the bucket partition.
            var scope = writer.SuppressCaptures();
            try
            {
                return writer.WriteExpressionRoot(join.ApplySource) && WriteFrom(writer, join.From);
            }
            finally
            {
                writer.RestoreCaptures(scope);
            }
        }

        private static bool WriteFrom(ShapeTokenWriter writer, FromExpression? from)
        {
            if (from is null)
            {
                writer.AddNull();
                return true;
            }

            // Raw capture only admits plain table/CTE-name sources; fail closed if that gate ever
            // changes without this encoder learning the new source kind.
            if (from.SubQuery is not null || from.ColumnShape is not null || from.Pivot is not null
                || from.XmlNodes is not null || from.RawSqlSource is not null || from.TemporarySource is not null
                || from.TableFunction is not null || from.LinqSource is not null || from.DerivedFragment is not null)
                return false;

            writer.WriteSourceOverrides(from);
            var hasTable = !string.IsNullOrEmpty(from.Table);
            var hint = from.SubQueryHint;
            var sourceLock = from.SourceLock;
            writer.AddInt((hasTable ? 1 : 0)
                | (hint is not null ? 2 : 0)
                | (sourceLock is not null ? 4 : 0)
                | (hasTable && from.IsAutoMapped ? 8 : 0)
                | (hasTable && from.SourceIsInterface ? 16 : 0)
                | (hasTable && from.HasColumnShape ? 32 : 0));
            if (hint is not null)
                writer.AddText(hint);
            if (sourceLock is not null)
                writer.AddObject(sourceLock);
            if (hasTable)
            {
                writer.AddText(from.Table);
                writer.AddText(from.Schema);
                return true;
            }

            // A type-only source is identified by its CLR type; the comparer then falls through to its
            // null-subquery comparison (both null for every captured plain source).
            writer.AddType(from.SourceType);
            return true;
        }

        private static bool WriteWindows(ShapeTokenWriter writer, IReadOnlyList<WindowDefinition>? windows)
        {
            // WindowsEqual treats null and an empty list as equivalent.
            var count = windows?.Count ?? 0;
            writer.AddCount(count);
            if (count == 0)
                return true;

            for (var i = 0; i < windows!.Count; i++)
            {
                var window = windows[i];
                writer.AddText(window.Name);

                var partitionBy = window.PartitionBy;
                writer.AddCount(partitionBy.Count);
                for (var p = 0; p < partitionBy.Count; p++)
                {
                    if (!writer.WriteExpressionRoot(partitionBy[p]))
                        return false;
                }

                var orderBy = window.OrderBy;
                writer.AddCount(orderBy.Count);
                for (var o = 0; o < orderBy.Count; o++)
                {
                    writer.AddEnum(orderBy[o].Direction);
                    if (!writer.WriteExpressionRoot(orderBy[o].Expression))
                        return false;
                }

                var frame = window.Frame;
                writer.AddBool(frame is not null);
                if (frame is not null)
                {
                    writer.AddEnum(frame.Type);
                    writer.AddEnum(frame.Start.Kind);
                    writer.AddInt(frame.Start.Offset);
                    writer.AddEnum(frame.End.Kind);
                    writer.AddInt(frame.End.Offset);
                    writer.AddNullableEnum(frame.Exclusion);
                }
            }

            return true;
        }

        private bool WriteComponents(ShapeTokenWriter writer)
        {
            var count = _componentShapes?.Length ?? Components.Count;
            writer.AddCount(count);
            for (var i = 0; i < count; i++)
            {
                var component = ReadComponentShape(i);
                writer.AddType(component.Type);
                writer.AddType(component.Slot);
                writer.AddEnum(component.Contribution);
                writer.AddObject(component.State);

                var selectors = component.Selectors;
                writer.AddCount(selectors.Length);
                for (var j = 0; j < selectors.Length; j++)
                {
                    if (!writer.WriteExpressionRoot(selectors[j]))
                        return false;
                }
            }

            return true;
        }

        private static bool WriteCtes(ShapeTokenWriter writer, CteShape[]? ctes, bool captureNested)
        {
            // CtesEqual pairs declarations by name, so the canonical stream is name-ordered. Valid SQL
            // requires unique CTE names; a duplicate cannot be represented positionally and is rejected.
            if (ctes is null || ctes.Length == 0)
            {
                writer.AddCount(0);
                return true;
            }

            // Sort declaration indices, not the array: the probe path runs this on every warm lookup
            // and must not allocate a CTE clone. The count is small; insertion order is exact.
            Span<int> order = ctes.Length <= 32
                ? stackalloc int[ctes.Length]
                : new int[ctes.Length];
            for (var i = 0; i < order.Length; i++)
                order[i] = i;

            for (var i = 1; i < order.Length; i++)
            {
                var index = order[i];
                var j = i - 1;
                while (j >= 0 && string.CompareOrdinal(ctes[order[j]].Name, ctes[index].Name) > 0)
                {
                    order[j + 1] = order[j];
                    j--;
                }

                order[j + 1] = index;
            }

            for (var i = 1; i < order.Length; i++)
            {
                if (string.Equals(ctes[order[i - 1]].Name, ctes[order[i]].Name, StringComparison.Ordinal))
                    return false;
            }

            writer.AddCount(order.Length);
            for (var i = 0; i < order.Length; i++)
            {
                var declaration = ctes[order[i]];
                writer.AddText(declaration.Name);
                writer.AddBool(declaration.Recursive);
                writer.AddNullableInt(declaration.MaxRecursion);
                writer.AddBool(declaration.TypedProjection);
                if (!WriteNested(writer, declaration.Body, captureNested))
                    return false;
            }

            return true;
        }

        private static bool WriteNullableDouble(ShapeTokenWriter writer, double? value)
        {
            if (!value.HasValue)
            {
                writer.AddNull();
                return true;
            }

            return WriteDouble(writer, value.GetValueOrDefault());
        }

        private static bool WriteDouble(ShapeTokenWriter writer, double value)
        {
            // The legacy descriptor compares doubles with == / !=; NaN can never match itself, so such
            // a graph has no reusable raw identity and stays on the legacy route.
            if (double.IsNaN(value))
                return false;

            writer.AddDouble(value);
            return true;
        }
    }
}
