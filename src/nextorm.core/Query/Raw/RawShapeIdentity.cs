using System.Linq.Expressions;

namespace NextORM.Core;

public partial class QueryCommand
{
    internal sealed partial class RawShape
    {
        /// <summary>
        /// The canonical token stream of this descriptor, materialised on publication. A warm probe
        /// carries only <see cref="Fingerprint"/> and streams the fresh graph against this array; it
        /// never allocates or retains a second token stream.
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
        /// Computes the bucket fingerprint from one allocation-free stream walk. The probe path uses
        /// this instead of materialising tokens: a hit must not allocate a token array.
        /// </summary>
        /// <param name="captureClosures">
        /// Whether this walk is the initial probe of a fresh command (it also collects the live closure
        /// handles for invocation binding). Publication rebuilds reuse the inherited identities instead.
        /// </param>
        /// <returns>The fingerprint, or <see langword="null"/> when the graph is not representable.</returns>
        internal int? ComputeFingerprint(bool captureClosures = true)
        {
            var writer = ShapeTokenWriter.RentHash();
            try
            {
                if (!WriteTokens(writer, captureClosures))
                    return null;

                if (captureClosures)
                    ScanFlags = writer.ScanFlags;
                return writer.Hash;
            }
            finally
            {
                writer.End();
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

        private bool WriteTokens(ShapeTokenWriter writer, bool captureClosures)
        {
            var closureStart = writer.ClosureCount;
            // A context-free raw graph has always been partitioned from a context-bound one even when
            // every effective setting coincides. Put the flag in the stream itself so nested CTE/union
            // bodies keep that partition too (the root-only fingerprint no longer sees them).
            writer.AddBool(HasContext);
            writer.AddType(EntityType);
            writer.AddType(ResultType);
            writer.AddType(ProjectionType);
            // PlanMappingIdentity is a record struct of two object references whose equality is reference
            // equality; emitting the references avoids boxing it on every probe.
            writer.AddReference(Mapping.MetadataProvider);
            writer.AddReference(Mapping.VariantResolver);
            writer.AddObject(Dialect);
            writer.AddBool(IdentitySlotAliases);
            writer.AddBool(SingleRow);
            writer.AddBool(IsDistinct);
            writer.AddBool(GroupByWithTotals);
            writer.AddBool(Final);
            writer.AddBool(DocumentMode);
            writer.AddBool(IgnoreColumns);
            writer.AddBool(PerParentPaging);
            writer.AddBool(PerParentPagingEmbedded);
            writer.AddBool(DefaultOnEmpty);
            writer.AddBool(SingleScalar);
            writer.AddBool(HasPerParentEagerTopN);
            writer.AddEnum(GroupingType);
            if (!WriteGroupingSets(writer, GroupingSets))
                return false;

            writer.AddInt(Paging.Limit);
            writer.AddInt(Paging.Offset);
            writer.AddBool(Paging.HasWithTies);
            writer.AddEnum(ArrayJoinKind);
            writer.AddBool(BindArrayJoinElement);
            if (!WriteNullableDouble(writer, SampleRatio) || !WriteDouble(writer, SampleOffset))
                return false;

            if (!WriteSettings(writer, Settings))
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

            writer.AddObject(FilterScope);
            writer.AddNullableBool(QuoteIdentifiers);
            writer.AddReference(NamingConventionIdentity);
            writer.AddNullableEnum(KeywordCase);
            writer.AddNullableInt(CommandTimeout);
            writer.AddNullableEnum(EagerLoadMode);
            WriteParts(writer, EagerLoadShape.Parts);
            WriteParts(writer, CollectionSlotShape.Parts);
            writer.AddBool(EffectiveQuoteIdentifiers);
            writer.AddReference(EffectiveNamingConventionIdentity);
            writer.AddEnum(EffectiveKeywordCase);
            writer.AddNullableInt(EffectiveCommandTimeout);
            writer.AddNullableEnum(ContextEagerLoadMode);

            writer.SetField(RawExpressionField.Projection);
            var written = writer.WriteExpressionRoot(Exp);
            writer.SetField(RawExpressionField.Condition);
            written = written && writer.WriteExpressionRoot(Condition);
            writer.SetField(RawExpressionField.Group);
            written = written && writer.WriteExpressionRoot(Group);
            writer.SetField(RawExpressionField.Other);
            written = written
                && writer.WriteExpressionRoot(Having)
                && writer.WriteExpressionRoot(PreWhere)
                && writer.WriteExpressionRoot(PerParentPartition);
            if (!written)
                return false;

            // The canonical stream compares these clauses as whole objects; their captured receivers
            // still belong to the shape partition, so they are scanned without emitting tokens.
            if (!writer.ScanOnly(LimitBy?.Expression) || !writer.ScanOnly(DistinctOn?.Expression))
                return false;

            var arrayJoins = ArrayJoins;
            writer.AddCount(arrayJoins?.Length ?? 0);
            if (arrayJoins is { Length: > 0 })
            {
                for (var i = 0; i < arrayJoins.Length; i++)
                {
                    if (!writer.WriteExpressionRoot(arrayJoins[i]))
                        return false;
                }
            }

            if (!WriteSorting(writer, Sorting)
                || !WriteJoins(writer, Joins)
                || !WriteFrom(writer, From))
                return false;

            writer.AddText(FromTable);
            writer.AddReference(FromBinding);
            if (!WriteWindows(writer, Windows))
                return false;

            if (!WriteComponents(writer))
                return false;

            if (captureClosures)
                writer.TakeClosures(closureStart, out Closures, out Handles, out Captures);

            // Closure identities are exact instances: a descriptor captured from one closure instance
            // must never match (or publish over) another instance's recipe. Null and empty arrays are
            // equivalent, exactly as the legacy comparison treated them. The block follows every own
            // expression of this shape (components included) and precedes the nested bodies, whose
            // shapes carry their own identities.
            var closures = Closures;
            writer.AddCount(closures?.Length ?? 0);
            if (closures is { Length: > 0 })
            {
                for (var i = 0; i < closures.Length; i++)
                    writer.AddReference(closures[i]);
            }

            writer.AddEnum(UnionType);
            var scope = writer.SuppressCaptures();
            try
            {
                written = written && WriteNested(writer, Union) && WriteCtes(writer, Ctes);
            }
            finally
            {
                writer.RestoreCaptures(scope);
            }

            return written;
        }

        private static bool WriteNested(ShapeTokenWriter writer, RawShape? nested)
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
            if (!nested.WriteTokens(writer, captureClosures: false))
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
            writer.AddEnum(join.JoinType);
            writer.AddEnum(join.Strictness);
            writer.AddBool(join.IsGlobal);
            writer.AddText(join.JoinHint);

            // JoinExpressionPlanEqualityComparer treats a null hint list and an empty one as equal.
            var tableHints = join.TableHints;
            writer.AddCount(tableHints?.Count ?? 0);
            if (tableHints is { Count: > 0 })
            {
                for (var i = 0; i < tableHints.Count; i++)
                    writer.AddText(tableHints[i]);
            }

            writer.AddObject(join.JoinIntoIdentity);
            var written = writer.WriteExpressionRoot(join.JoinCondition);
            // The legacy closure scan reads only the join condition; the apply source is compared by
            // its expression shape alone, so a capture in it must not change the bucket partition.
            var scope = writer.SuppressCaptures();
            try
            {
                written = written
                    && writer.WriteExpressionRoot(join.ApplySource)
                    && WriteFrom(writer, join.From);
            }
            finally
            {
                writer.RestoreCaptures(scope);
            }

            return written;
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

            writer.AddText(from.TableNameOverride);
            writer.AddText(from.SchemaOverride);
            writer.AddText(from.DatabaseOverride);
            writer.AddText(from.ServerOverride);
            writer.AddText(from.TableExpressionOverride);
            writer.AddText(from.SubQueryHint);
            writer.AddObject(from.SourceLock);

            var hasTable = !string.IsNullOrEmpty(from.Table);
            writer.AddBool(hasTable);
            if (hasTable)
            {
                writer.AddText(from.Table);
                writer.AddText(from.Schema);
                writer.AddBool(from.IsAutoMapped);
                writer.AddBool(from.SourceIsInterface);
                writer.AddBool(from.HasColumnShape);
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

        private static bool WriteCtes(ShapeTokenWriter writer, CteShape[]? ctes)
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
                if (!WriteNested(writer, declaration.Body))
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
