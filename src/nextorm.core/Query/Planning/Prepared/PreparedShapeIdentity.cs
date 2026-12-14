using System.Linq.Expressions;

namespace NextORM.Core;

public partial class QueryCommand
{
    /// <summary>
    /// Canonical prepared-command IR: one token stream for the dimensions the plan key compares on the
    /// normal SQL route, stored as the packed plan key since phase 3b.
    /// </summary>
    /// <remarks>
    /// The encoder is the sole plan identity (issue #459, phase 4c): <see cref="PreparedPlanComparer"/>
    /// is a thin wrapper over this walk, so there is no second structural comparison to mirror. It reuses
    /// <see cref="ShapeTokenWriter"/> for every expression field. A captured
    /// <see cref="QueryCommand"/> is serialised recursively through the same walk, a non-immutable
    /// constant keeps the legacy constant equality, and a prepared component carries its descriptor
    /// contract as one token. The only shape the encoder cannot prove is an opaque
    /// <see cref="System.Linq.Expressions.ExpressionType.Extension"/> node (which the renderer itself
    /// rejects); such a shape returns <see langword="false"/> and the plan is not cached.
    /// <para>
    /// <see cref="QueryCommand.RouteEntityType"/> is emitted because the routed type selects the host that
    /// executes the statement: two types mapped to the same table must not share a cached plan. The IR
    /// folds that partition into equality so its own hash stays consistent with it.
    /// </para>
    /// </remarks>
    internal sealed partial class PreparedShape
    {
        /// <summary>The compact stored token stream, or <see langword="null"/> for a probe shape.</summary>
        internal PackedShapeTokens? Packed;

        /// <summary>The bucket fingerprint computed from the same walk.</summary>
        internal int Fingerprint;

        /// <summary>
        /// The publication capture slots (closure type, member path and parameter name) recorded by a
        /// capture build, or <see langword="null"/> for a key-only build. They describe the plan, never a
        /// closure instance, and the miss path turns them into the invocation binder.
        /// </summary>
        internal ShapeCapture[]? Captures;

        private const RawScanFlags RejectedGates = RawScanFlags.OpaqueExtension;

        // The live receivers of the last prepared probe on this thread, in occurrence order. They are
        // copied out of the rented writer before its walk ends, so the invocation binder can read the
        // current closures without a second tree traversal. The process-wide unique probe generation
        // (stored on the probe plan key) lets a hit prove the buffer still belongs to its own probe; a
        // mismatch keeps the fallback recipe. The buffer is thread-static, so a generation published on
        // another thread can never address it.
        [ThreadStatic] private static object?[]? _probeHandleBuffer;
        [ThreadStatic] private static int _probeHandleCount;
        [ThreadStatic] private static int _probeHandleGeneration;
        // Generation of this thread's materialised probe token stream (see RentPreparedMaterialize).
        // Published together with the handles by the same walk; cleared on release so a remembered
        // probe generation can never address another probe's tokens.
        [ThreadStatic] private static int _probeTokenGeneration;
        private static int _probeGenerationCounter;

        /// <summary>Captures the prepared shape of <paramref name="cmd"/>, or <see langword="null"/> when a form is not representable.</summary>
        /// <param name="cmd">The prepared command to capture.</param>
        /// <param name="recordCaptures">
        /// Whether the same packed-stream walk records the publication capture slots for the hit binder.
        /// </param>
        internal static PreparedShape? Capture(QueryCommand cmd, bool recordCaptures = false)
            => Capture(cmd, includeCtes: true, recordCaptures);

        /// <summary>Captures the prepared shape, optionally ignoring the command's own CTE declarations.</summary>
        internal static PreparedShape? Capture(QueryCommand cmd, bool includeCtes, bool recordCaptures)
        {
            var writer = ShapeTokenWriter.CreatePackedBuild(recordCaptures);
            if (!WriteCommand(writer, cmd, includeCtes, depth: 0)
                || (writer.ScanFlags & RejectedGates) != 0)
                return null;

            var packed = writer.ToPacked();
            var captures = recordCaptures ? writer.TakeCaptures(0) : null;
            return new PreparedShape { Packed = packed, Fingerprint = packed.Fingerprint, Captures = captures };
        }

        /// <summary>
        /// Captures the probe form: the fingerprint is computed in one allocation-free walk and no token
        /// stream is materialised. A hit streams the fresh command against the stored packed stream.
        /// </summary>
        internal static PreparedShape? CaptureForProbe(QueryCommand cmd)
            => TryComputeProbeFingerprint(cmd, out var fingerprint)
                ? new PreparedShape { Fingerprint = fingerprint }
                : null;

        /// <summary>Computes the probe fingerprint without allocating a shape.</summary>
        internal static bool TryComputeProbeFingerprint(QueryCommand cmd, out int fingerprint)
            => TryComputeProbeFingerprint(cmd, includeCtes: true, out fingerprint);

        /// <summary>Computes the probe fingerprint, optionally ignoring the command's own CTE declarations.</summary>
        internal static bool TryComputeProbeFingerprint(QueryCommand cmd, bool includeCtes, out int fingerprint)
        {
            fingerprint = 0;
            if (!cmd.IsPrepared)
                return false;

            var writer = ShapeTokenWriter.RentPreparedHash();
            try
            {
                if (!WriteCommand(writer, cmd, includeCtes, depth: 0)
                    || (writer.ScanFlags & RejectedGates) != 0)
                    return false;

                fingerprint = writer.Hash;
                return true;
            }
            finally
            {
                writer.End();
            }
        }

        /// <summary>
        /// Computes the probe fingerprint and records the live captured receivers of the same walk for
        /// the invocation binder. The handles are published to this thread's probe buffer and the
        /// returned generation is stored on the probe plan key, so only that probe can read them.
        /// </summary>
        /// <param name="cmd">The prepared command to probe.</param>
        /// <param name="fingerprint">The bucket fingerprint computed by the walk.</param>
        /// <param name="handleGeneration">The published probe generation, or <c>0</c> for no handles.</param>
        /// <returns><see langword="true"/> when the command is representable.</returns>
        internal static bool TryCaptureProbe(
            QueryCommand cmd, out int fingerprint, out int handleGeneration)
            => TryCaptureProbe(cmd, includeCtes: true, out fingerprint, out handleGeneration);

        /// <summary>Probe capture with an explicit CTE-inclusion flag.</summary>
        internal static bool TryCaptureProbe(
            QueryCommand cmd, bool includeCtes, out int fingerprint, out int handleGeneration)
        {
            fingerprint = 0;
            handleGeneration = 0;
            if (!cmd.IsPrepared)
                return false;

            _probeTokenGeneration = 0;
            var writer = ShapeTokenWriter.RentPreparedMaterialize(recordHandles: true);
            var captured = false;
            try
            {
                if (!WriteCommand(writer, cmd, includeCtes, depth: 0)
                    || (writer.ScanFlags & RejectedGates) != 0)
                    return false;

                fingerprint = writer.Hash;
                var count = writer.HandleCount;
                // One generation owns both published buffers of this walk: the live handles and the
                // materialised token stream the following structural comparison reads instead of
                // re-walking the graph. A zero-handle probe still publishes its token stream.
                var generation = NextProbeGeneration();
                _probeTokenGeneration = generation;
                handleGeneration = generation;
                if (count > 0)
                {
                    var buffer = _probeHandleBuffer;
                    if (buffer is null || buffer.Length < count)
                    {
                        buffer = new object?[Math.Max(8, count)];
                        _probeHandleBuffer = buffer;
                    }

                    writer.CopyHandlesTo(buffer);
                    _probeHandleCount = count;
                    _probeHandleGeneration = generation;
                }
                else
                {
                    // A probe without slots still supersedes an older buffered probe on this thread;
                    // only the handle buffer is invalidated, the token stream stays this probe's.
                    ClearProbeHandleBuffer();
                }

                captured = true;
                return true;
            }
            finally
            {
                writer.End();
                if (!captured)
                    ReleaseProbeHandles();
            }
        }

        /// <summary>
        /// Reads this thread's probe handles when they still belong to the given generation. A probe
        /// that was superseded, or that ran on another thread, returns <see langword="false"/> so the
        /// hit keeps the guarded refresh recipe.
        /// </summary>
        internal static bool TryReadProbeHandles(int generation, int count, out ReadOnlySpan<object?> handles)
        {
            if (generation != 0
                && _probeHandleGeneration == generation
                && _probeHandleCount == count
                && _probeHandleBuffer is { } buffer)
            {
                handles = buffer.AsSpan(0, count);
                return true;
            }

            handles = default;
            return false;
        }

        /// <summary>
        /// Drops the last probe's live receivers. Every value is cleared so the thread-static buffer
        /// never keeps a caller closure alive, and the generation is cleared so a plan key that still
        /// remembers the released probe cannot read the buffer.
        /// </summary>
        internal static void ReleaseProbeHandles()
        {
            ClearProbeHandleBuffer();
            // The materialised token stream retains token payloads (captured receivers included)
            // only for the structural comparison of the owning preparation; releasing it keeps no
            // caller closure alive on this thread, and the zero generation stops a remembered
            // probe generation from addressing another probe's tokens.
            _probeTokenGeneration = 0;
            ShapeTokenWriter.ReleaseMaterialized();
            RawShape.InvalidateProbeBuffer();
        }

        private static void ClearProbeHandleBuffer()
        {
            _probeHandleGeneration = 0;
            if (_probeHandleCount > 0 && _probeHandleBuffer is { } buffer)
            {
                Array.Clear(buffer, 0, _probeHandleCount);
                _probeHandleCount = 0;
            }
        }

        // A process-wide monotonic generation: a value published on one thread can never equal another
        // thread's current generation, so a memoized key cannot read a foreign thread's buffer.
        internal static int NextProbeGeneration()
        {
            var next = Interlocked.Increment(ref _probeGenerationCounter);
            return next == 0 ? Interlocked.Increment(ref _probeGenerationCounter) : next;
        }

        /// <summary>Compares two stored (packed) shapes.</summary>
        internal bool Matches(PreparedShape? other)
            => other is not null
                && Packed is not null
                && other.Packed is not null
                && Packed.Matches(other.Packed);

        /// <summary>Streams <paramref name="cmd"/> against this stored packed stream.</summary>
        internal bool MatchesCommand(QueryCommand cmd) => Packed is not null && MatchesCommand(Packed, cmd);

        /// <summary>Streams <paramref name="cmd"/> against a stored packed stream.</summary>
        internal static bool MatchesCommand(PackedShapeTokens packed, QueryCommand cmd)
            => MatchesCommand(packed, cmd, includeCtes: true);

        /// <summary>Streams <paramref name="cmd"/> against a stored packed stream with an explicit CTE-inclusion flag.</summary>
        internal static bool MatchesCommand(PackedShapeTokens packed, QueryCommand cmd, bool includeCtes)
        {
            var writer = ShapeTokenWriter.RentCompare(packed);
            try
            {
                return WriteCommand(writer, cmd, includeCtes, depth: 0)
                    && (writer.ScanFlags & RejectedGates) == 0 && writer.Matches;
            }
            finally
            {
                writer.End();
            }
        }

        /// <summary>
        /// Compares a stored packed stream with the probe that owns <paramref name="probeGeneration"/>:
        /// when this thread's materialised token buffer still belongs to that probe, the comparison
        /// reads the buffer instead of walking the command again; otherwise it streams as usual.
        /// </summary>
        internal static bool MatchesCommand(PackedShapeTokens packed, QueryCommand cmd, int probeGeneration)
            => TryMatchProbeBuffer(packed, probeGeneration, out var matches)
                ? matches
                : MatchesCommand(packed, cmd);

        /// <summary>
        /// Matches a stored packed stream against this thread's materialised probe tokens when they
        /// still belong to <paramref name="generation"/>. Returns <see langword="false"/> (and
        /// <paramref name="matches"/> is meaningless) when the buffer is not this probe's.
        /// </summary>
        internal static bool TryMatchProbeBuffer(PackedShapeTokens stored, int generation, out bool matches)
        {
            matches = false;
            if (generation == 0 || _probeTokenGeneration != generation)
                return false;

            return ShapeTokenWriter.TryMatchMaterialized(stored, out matches);
        }

        internal static bool WriteCommand(ShapeTokenWriter writer, QueryCommand cmd, bool includeCtes, int depth)
        {
            // The same canonical root view the SQL renderer consumes: identity and render cannot read
            // different source/join/projection/WHERE/grouping/HAVING nodes (issue #459, phases 4b.2–4b.3).
            var ir = new QueryIrCommand(cmd);

            writer.AddType(cmd.EntityType);
            writer.AddType(cmd.RouteEntityType);
            writer.AddText(cmd.MappingVariant.Key);
            writer.AddType(cmd.ResultType);
            var paged = ir.Paging.Limit != 0 || ir.Paging.Offset != 0;
            writer.AddInt((cmd.SingleRow ? 1 : 0)
                | (ir.IsDistinct ? 1 << 1 : 0)
                | (cmd.GroupByWithTotals ? 1 << 2 : 0)
                | (paged ? 1 << 3 : 0)
                | (ir.Paging.HasWithTies ? 1 << 4 : 0)
                | (ir.PerParentPaging ? 1 << 5 : 0)
                | (ir.PerParentPaging && ir.PerParentPagingEmbedded ? 1 << 6 : 0)
                | (cmd.DefaultOnEmpty ? 1 << 7 : 0)
                | (cmd.SingleScalar ? 1 << 8 : 0));

            // One marker replaces the entire absent clause group. Empty collections
            // still use the full encoding, distinct from null.
            var hasClauses = ir.LimitBy is not null || ir.DistinctOn is not null || ir.Windows is not null
                || cmd.TableSample is not null || cmd.Temporal is not null || cmd.RowLock is not null
                || cmd.Final || cmd.SampleRatio.HasValue || cmd.SampleOffset != 0 || cmd.Settings is not null
                || ir.PreWhere is not null || cmd.PreWhereShapeHash != 0 || cmd.Prep?.PreWhereValueListShape is not null
                || ir.ArrayJoinKind != default || ir.BindArrayJoinElement || ir.ArrayJoinExpressions is not null
                || cmd.GroupingType != default || cmd.GroupingSets is not null || cmd.TableHints is not null
                || cmd.IndexHints is not null || cmd.IndexHintKind != default || cmd.TablesInScopeHints is not null
                || cmd.ForJsonClause.HasValue || cmd.ForXmlClause.HasValue || cmd.DocumentMode;
            writer.AddBool(hasClauses);
            if (hasClauses)
            {
                if (!WriteLimitBy(writer, ir.LimitBy)
                    || !WriteDistinctOn(writer, ir.DistinctOn)
                    || !WriteWindows(writer, ir.Windows))
                    return false;

                writer.AddObject(cmd.TableSample);
                writer.AddObject(cmd.Temporal);
                writer.AddObject(cmd.RowLock);
                writer.AddBool(cmd.Final);
                if (!WriteNullableDouble(writer, cmd.SampleRatio)
                    || !WriteDouble(writer, cmd.SampleOffset)
                    || !WriteSettings(writer, cmd.Settings)
                    || !writer.WriteExpressionRoot(ir.PreWhere))
                    return false;

                writer.AddInt(cmd.PreWhereShapeHash);
                writer.AddObject(cmd.Prep?.PreWhereValueListShape);
                writer.AddEnum(ir.ArrayJoinKind);
                writer.AddBool(ir.BindArrayJoinElement);
                if (!WriteExpressionList(writer, ir.ArrayJoinExpressions))
                    return false;

                writer.AddEnum(cmd.GroupingType);
                if (!WriteGroupingSets(writer, cmd.GroupingSets)
                    || !WriteStringList(writer, cmd.TableHints)
                    || !WriteStringList(writer, cmd.IndexHints))
                    return false;

                writer.AddEnum(cmd.IndexHintKind);
                if (!WriteStringList(writer, cmd.TablesInScopeHints))
                    return false;

                WriteForJson(writer, cmd.ForJsonClause);
                WriteForXml(writer, cmd.ForXmlClause);
                writer.AddBool(cmd.DocumentMode);
            }

            if (paged)
            {
                writer.AddInt(ir.Paging.Limit);
                writer.AddInt(ir.Paging.Offset);
            }
            if (ir.PerParentPaging && !writer.WriteExpressionRoot(ir.PerParentPartition))
                return false;

            writer.AddEnum(ir.UnionType);

            if (!WriteFrom(writer, ir.From, depth)
                || !WriteSelectList(writer, ir.Projection)
                || !writer.WriteExpressionRoot(ir.Where))
                return false;

            // Omit only absent fields. Empty arrays and lists still have their own frames.
            var values = cmd.Prep?.WhereValueListShape;
            var ctes = includeCtes ? ir.Ctes : null;
            var hints = cmd.Hints;
            var tag = cmd.Tag;
            // Snapshot options once so the presence bits and their payloads agree.
            var quoteIdentifiers = cmd.ResolvedQuoteIdentifiers;
            var namingIdentity = cmd.PlanNamingIdentity;
            var keywordCase = cmd.ResolvedKeywordCase;
            var eagerLoadMode = cmd.ResolvedEagerLoadMode;
            var commandTimeout = cmd.ResolvedCommandTimeout;
            var eagerShape = cmd.EagerLoadShape;
            var slotShape = cmd.CollectionSlotShape;
            var referenced = cmd.ReferencedQueries;
            var outerRefs = cmd.OuterReferences;
            var hasValues = cmd.InValuesShapeHash != 0 || values is not null;
            writer.AddInt((hasValues ? 1 : 0)
                | (ir.Joins is not null ? 1 << 1 : 0)
                | (ir.Sorting is not null ? 1 << 2 : 0)
                | (ir.GroupingList is not null ? 1 << 3 : 0)
                | (ir.Having is not null ? 1 << 4 : 0)
                | (ir.UnionQuery is not null ? 1 << 5 : 0)
                | (ctes is not null ? 1 << 6 : 0)
                | (hints is not null ? 1 << 7 : 0)
                | (tag is not null ? 1 << 8 : 0)
                | (quoteIdentifiers ? 1 << 9 : 0)
                | (namingIdentity is not null ? 1 << 10 : 0)
                | (keywordCase != default ? 1 << 11 : 0)
                | (eagerLoadMode != default ? 1 << 12 : 0)
                | (commandTimeout.HasValue ? 1 << 13 : 0)
                | (!eagerShape.IsEmpty ? 1 << 14 : 0)
                | (!slotShape.IsEmpty ? 1 << 15 : 0)
                | (referenced is not null ? 1 << 16 : 0)
                | (outerRefs is not null ? 1 << 17 : 0));
            if (hasValues)
            {
                writer.AddInt(cmd.InValuesShapeHash);
                writer.AddObject(values);
            }

            if ((ir.Joins is not null && !WriteJoins(writer, ir.Joins, depth))
                || (ir.Sorting is not null && !WriteSorting(writer, ir.Sorting))
                || (ir.GroupingList is not null && !WriteSelectList(writer, ir.GroupingList))
                || (ir.Having is not null && !writer.WriteExpressionRoot(ir.Having)))
                return false;

            // The set-operation operand is a full plan key of its own: the legacy comparison calls
            // Equals (with CTEs included) for it regardless of the enclosing includeCtes flag.
            if (ir.UnionQuery is { } union && !WriteCommand(writer, union, includeCtes: true, depth + 1))
                return false;

            if (ctes is not null && !WriteCtes(writer, ctes, depth))
                return false;

            if (hints is not null && !WriteStringList(writer, hints))
                return false;

            if (tag is not null)
                writer.AddText(tag);

            if (namingIdentity is not null)
                writer.AddReference(namingIdentity);
            if (keywordCase != default)
                writer.AddEnum(keywordCase);
            if (commandTimeout.HasValue)
                writer.AddInt(commandTimeout.GetValueOrDefault());
            if (eagerLoadMode != default)
                writer.AddEnum(eagerLoadMode);
            if (!eagerShape.IsEmpty)
                WriteParts(writer, eagerShape.Parts);
            if (!slotShape.IsEmpty)
                WriteParts(writer, slotShape.Parts);

            if (!WriteComponents(writer, cmd)
                || (referenced is not null && !WriteReferencedQueries(writer, referenced, depth))
                || (outerRefs is not null && !WriteExpressionItems(writer, outerRefs)))
                return false;

            return true;
        }

        private static bool WriteLimitBy(ShapeTokenWriter writer, LimitByClause? limitBy)
        {
            writer.AddBool(limitBy is not null);
            if (limitBy is null)
                return true;

            writer.AddInt(limitBy.Limit);
            writer.AddInt(limitBy.Offset);
            return writer.WriteExpressionRoot(limitBy.Expression);
        }

        private static bool WriteDistinctOn(ShapeTokenWriter writer, DistinctOnClause? distinctOn)
        {
            writer.AddBool(distinctOn is not null);
            return distinctOn is null || writer.WriteExpressionRoot(distinctOn.Expression);
        }

        private static bool WriteWindows(ShapeTokenWriter writer, IReadOnlyList<WindowDefinition>? windows)
        {
            // WindowsEqual treats null and a non-null empty list as different.
            writer.AddBool(windows is not null);
            if (windows is null)
                return true;

            writer.AddCount(windows.Count);
            for (var i = 0; i < windows.Count; i++)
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

        private static bool WriteNullableDouble(ShapeTokenWriter writer, double? value)
        {
            if (value is null)
            {
                writer.AddNull();
                return true;
            }

            return WriteDouble(writer, value.GetValueOrDefault());
        }

        private static bool WriteDouble(ShapeTokenWriter writer, double value)
        {
            // The legacy comparison uses == / !=, so NaN never matches itself. The token stream encodes
            // that with a never-equal marker instead of falling back to the legacy route.
            if (double.IsNaN(value))
            {
                writer.AddNeverEqual();
                return true;
            }

            writer.AddDouble(value);
            return true;
        }

        private static void WriteForJson(ShapeTokenWriter writer, ForJsonClause? clause)
        {
            writer.AddBool(clause.HasValue);
            if (clause is not { } value)
                return;

            writer.AddEnum(value.Mode);
            writer.AddText(value.Root);
            writer.AddBool(value.IncludeNullValues);
        }

        private static void WriteForXml(ShapeTokenWriter writer, ForXmlClause? clause)
        {
            writer.AddBool(clause.HasValue);
            if (clause is not { } value)
                return;

            writer.AddEnum(value.Mode);
            writer.AddText(value.ElementName);
            writer.AddText(value.Root);
            writer.AddBool(value.Elements);
        }

        private static bool WriteSettings(ShapeTokenWriter writer, IReadOnlyList<KeyValuePair<string, string>>? settings)
        {
            writer.AddBool(settings is not null);
            if (settings is null)
                return true;

            writer.AddCount(settings.Count);
            for (var i = 0; i < settings.Count; i++)
            {
                writer.AddText(settings[i].Key);
                writer.AddText(settings[i].Value);
            }

            return true;
        }

        private static bool WriteGroupingSets(ShapeTokenWriter writer, IReadOnlyList<int[]>? sets)
        {
            writer.AddBool(sets is not null);
            if (sets is null)
                return true;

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

        private static bool WriteStringList(ShapeTokenWriter writer, IReadOnlyList<string>? values)
        {
            writer.AddBool(values is not null);
            if (values is null)
                return true;

            writer.AddCount(values.Count);
            for (var i = 0; i < values.Count; i++)
                writer.AddText(values[i]);

            return true;
        }

        private static bool WriteExpressionList(ShapeTokenWriter writer, IReadOnlyList<Expression>? values)
        {
            writer.AddBool(values is not null);
            return values is null || WriteExpressionItems(writer, values);
        }

        // The item frame without a presence marker, for callers that encode absence in a presence bit.
        private static bool WriteExpressionItems(ShapeTokenWriter writer, IReadOnlyList<Expression> values)
        {
            writer.AddCount(values.Count);
            for (var i = 0; i < values.Count; i++)
            {
                if (!writer.WriteExpressionRoot(values[i]))
                    return false;
            }

            return true;
        }

        private static void WriteParts(ShapeTokenWriter writer, ReadOnlySpan<string> parts)
        {
            // EagerLoadShape/CollectionSlotShape: null and empty are equal. The caller folds both into
            // its presence bit and only reaches here with a non-empty shape.
            writer.AddCount(parts.Length);
            for (var i = 0; i < parts.Length; i++)
                writer.AddText(parts[i]);

        }

        private static bool WriteSelectList(ShapeTokenWriter writer, SelectExpression[]? selectList)
        {
            // The array comparer treats null and a non-null empty array as different.
            writer.AddBool(selectList is not null);
            if (selectList is null)
                return true;

            writer.AddCount(selectList.Length);
            for (var i = 0; i < selectList.Length; i++)
            {
                if (!WriteSelectExpression(writer, selectList[i]))
                    return false;
            }

            return true;
        }

        private static bool WriteSelectExpression(ShapeTokenWriter writer, SelectExpression? select)
        {
            writer.AddBool(select is not null);
            if (select is null)
                return true;

            writer.AddInt(select.Index);
            writer.AddType(select.PropertyType);
            writer.AddText(select.PropertyName);
            // Each optional mapping field has its own bit, even when its value is zero.
            var physicalColumnName = select.PhysicalColumnName;
            var durationUnit = select.DurationUnit;
            var providerType = select.ProviderType;
            var readerType = select.ReaderType;
            var converter = select.PlanConverterIdentity;
            var item = select.ProjectionItem;
            writer.AddInt((select.IsDynamicColumnsStore ? 1 : 0)
                | (select.DefaultOnNull ? 2 : 0)
                | (select.IsWideCountNarrowed ? 4 : 0)
                | (physicalColumnName is not null ? 1 << 3 : 0)
                | (durationUnit.HasValue ? 1 << 4 : 0)
                | (providerType is not null ? 1 << 5 : 0)
                | (readerType is not null ? 1 << 6 : 0)
                | (converter is not null ? 1 << 7 : 0)
                | (item is not null ? 1 << 8 : 0));
            if (physicalColumnName is not null)
                writer.AddText(physicalColumnName);
            if (durationUnit.HasValue)
                writer.AddEnum(durationUnit.GetValueOrDefault());
            if (providerType is not null)
                writer.AddType(providerType);
            if (readerType is not null)
                writer.AddType(readerType);
            if (converter is not null)
                writer.AddEqualityReference(converter);
            if (item is not null)
            {
                writer.AddType(item.EntityType);
                writer.AddInt(item.Slot);
                writer.AddObject(item.Member);
            }

            return writer.WriteExpressionRoot(select.Expression);
        }

        private static bool WriteFrom(ShapeTokenWriter writer, FromExpression? from, int depth)
        {
            writer.AddBool(from is not null);
            if (from is null)
                return true;

            writer.WriteSourceOverrides(from);

            if (!WriteEntityBinding(writer, from.SourceBinding))
                return false;

            // Raw fragments are opaque to the comparer: identity is the plan identity object only.
            if (from.RawSqlSource is not null)
            {
                writer.AddReference(from.RawSqlSource.PlanIdentity);
                return true;
            }

            if (from.DerivedFragment is not null)
            {
                writer.AddReference(from.DerivedFragment);
                return true;
            }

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

            // Type-only sources are identified by their CLR source type; a named table never reaches
            // this branch (the named-table comparison above ignores SourceType).
            writer.AddType(from.SourceType);

            if (from.LinqSource is not null)
            {
                writer.AddReference(from.LinqSource);
                return true;
            }

            if (from.TableFunction is not null)
                return WriteTableFunction(writer, from.TableFunction);

            if (from.Pivot is not null)
                return WritePivot(writer, from.Pivot, depth);

            if (from.XmlNodes is not null)
            {
                writer.AddText(from.XmlNodes.XPath);
                return writer.WriteExpressionRoot(from.XmlNodes.Operand);
            }

            return WriteNestedCommand(writer, from.SubQuery, includeCtes: true, depth);
        }

        private static bool WriteEntityBinding(ShapeTokenWriter writer, FromExpression.EntityBinding? binding)
        {
            writer.AddBool(binding is not null);
            if (binding is null)
                return true;

            writer.AddType(binding.EntityType);
            writer.AddReference(EffectiveMetadata(binding.EntityType));

            var columns = binding.AvailableColumns;
            writer.AddCount(columns.Count);
            for (var i = 0; i < columns.Count; i++)
                writer.AddTextIgnoreCase(columns[i]);

            return true;
        }

        private static IEntityMetadata? EffectiveMetadata(Type entityType)
            => DataContextCache.Metadata.TryGetValue(entityType, out var metadata) ? metadata : null;

        private static bool WriteTableFunction(ShapeTokenWriter writer, TableFunctionExpression function)
        {
            writer.AddText(function.Name);
            writer.AddText(function.Schema);
            writer.AddText(function.WithClause);
            writer.AddText(function.CallClause);
            writer.AddBool(function.WithOrdinality);
            writer.AddEnum(function.ResultSchema);
            if (function.ResultSchema != TableFunctionSchema.None)
                writer.AddType(function.ResultType);
            writer.AddBool(IsBuiltInTableFunction(function));

            // VerbatimArgumentsEqual treats null and an empty list as equal.
            var verbatim = function.VerbatimArguments;
            writer.AddCount(verbatim?.Count ?? 0);
            if (verbatim is { Count: > 0 })
            {
                for (var i = 0; i < verbatim.Count; i++)
                    writer.AddInt(verbatim[i]);
            }

            var arguments = function.Arguments;
            writer.AddCount(arguments.Count);
            for (var i = 0; i < arguments.Count; i++)
            {
                if (!writer.WriteExpressionRoot(arguments[i]))
                    return false;
            }

            return true;
        }

        private static bool IsBuiltInTableFunction(TableFunctionExpression function)
            => typeof(CommonFunctions).IsAssignableFrom(function.Call.Method.DeclaringType);

        private static bool WritePivot(ShapeTokenWriter writer, PivotExpression pivot, int depth)
        {
            writer.AddBool(pivot.IsUnpivot);
            if (!WriteFrom(writer, pivot.Inner, depth))
                return false;

            if (pivot.IsUnpivot)
            {
                writer.AddText(pivot.UnpivotValueColumn);
                writer.AddText(pivot.UnpivotNameColumn);

                var columns = pivot.Columns;
                writer.AddCount(columns.Count);
                for (var i = 0; i < columns.Count; i++)
                    writer.AddText(columns[i].Column);
                return true;
            }

            writer.AddEnum(pivot.Aggregate);
            if (!writer.WriteExpressionRoot(pivot.AggregateColumn)
                || !writer.WriteExpressionRoot(pivot.ForColumn))
                return false;

            var values = pivot.Values;
            writer.AddCount(values.Count);
            for (var i = 0; i < values.Count; i++)
                writer.AddText(values[i].Value);

            return true;
        }

        private static bool WriteSorting(ShapeTokenWriter writer, Sorting[]? sorting)
        {
            // The array comparer treats null and a non-null empty array as different.
            writer.AddBool(sorting is not null);
            if (sorting is null)
                return true;

            writer.AddCount(sorting.Length);
            for (var i = 0; i < sorting.Length; i++)
            {
                ref readonly var sort = ref sorting[i];
                writer.AddEnum(sort.Direction);
                writer.AddEnum(sort.NullsPosition);
                writer.AddNullableInt(sort.ColumnIndex);
                if (!writer.WriteExpressionRoot(sort.PreparedExpression))
                    return false;
            }

            return true;
        }

        private static bool WriteJoins(ShapeTokenWriter writer, JoinExpression[]? joins, int depth)
        {
            writer.AddBool(joins is not null);
            if (joins is null)
                return true;

            writer.AddCount(joins.Length);
            for (var i = 0; i < joins.Length; i++)
            {
                if (!WriteJoin(writer, joins[i], depth))
                    return false;
            }

            return true;
        }

        private static bool WriteJoin(ShapeTokenWriter writer, JoinExpression join, int depth)
        {
            writer.WriteJoinHeader(join);

            return writer.WriteExpressionRoot(join.JoinCondition)
                && writer.WriteExpressionRoot(join.ApplySource)
                && WriteFrom(writer, join.From, depth);
        }

        private static bool WriteCtes(ShapeTokenWriter writer, IReadOnlyList<CteDefinition>? ctes, int depth)
        {
            writer.AddBool(ctes is not null);
            if (ctes is null)
                return true;

            writer.AddCount(ctes.Count);
            for (var i = 0; i < ctes.Count; i++)
            {
                var cte = ctes[i];
                writer.AddText(cte.Name);
                writer.AddBool(cte.Recursive);
                writer.AddNullableInt(cte.MaxRecursion);
                writer.AddBool(cte.TypedProjection);

                if (cte.IsDataModifying)
                {
                    // A data-modifying CTE is never cached; the comparer matches its mutation by
                    // reference and skips the body entirely.
                    writer.AddReference(cte.Mutation);
                    continue;
                }

                // A CTE body ignores its own nested declarations (they are hoisted into this list).
                if (!WriteCommand(writer, cte.Query, includeCtes: false, depth + 1))
                    return false;
            }

            return true;
        }

        private static bool WriteReferencedQueries(ShapeTokenWriter writer, IReadOnlyList<QueryCommand> referenced, int depth)
        {
            // The caller's presence bit distinguishes null from a (possibly empty) list.
            writer.AddCount(referenced.Count);
            for (var i = 0; i < referenced.Count; i++)
            {
                if (!WriteCommand(writer, referenced[i], includeCtes: true, depth + 1))
                    return false;
            }

            return true;
        }

        private static bool WriteNestedCommand(ShapeTokenWriter writer, QueryCommand? nested, bool includeCtes, int depth)
        {
            writer.AddBool(nested is not null);
            return nested is null || WriteCommand(writer, nested, includeCtes, depth + 1);
        }

        private static bool WriteComponents(ShapeTokenWriter writer, QueryCommand cmd)
        {
            // ComponentsEqual prefers the prepared descriptors whenever either side has them: the raw
            // component list is then ignored entirely. The first marker keeps the no-component stream
            // byte-identical to the pre-4b.1 layout; the second marker distinguishes prepared from raw
            // only when components exist, so a prepared command and a raw-only command can never
            // compare equal.
            var prepared = cmd.PreparedComponents;
            var components = cmd.Components;
            var hasPrepared = prepared is { Count: > 0 };
            writer.AddBool(hasPrepared || components is not null);
            if (!hasPrepared && components is null)
                return true;

            writer.AddBool(hasPrepared);
            if (hasPrepared)
            {
                writer.AddCount(prepared!.Count);
                for (var i = 0; i < prepared.Count; i++)
                {
                    var descriptor = prepared[i];
                    if (descriptor is null)
                        return false;

                    // The descriptor contract carries both dimensions: StructuralHash for the bucket
                    // and StructurallyEquals for the exact comparison, exactly as the legacy key does.
                    writer.AddDescriptor(descriptor);
                }

                // A component may own expressions the descriptor keeps opaque (the grouping component's
                // HAVING selector). Walk them into the same canonical stream so their captured values
                // become invocation slots: a hit then binds the current closure instead of re-rendering
                // the statement. The detached descriptor carries its selectors, so the projected cache
                // clone and the live probe stream produce the same tokens.
                for (var i = 0; i < prepared.Count; i++)
                {
                    if (prepared[i] is not ISqlPlanComponentDescriptor { ShapeSelectors: { Count: > 0 } selectors })
                    {
                        writer.AddBool(false);
                        continue;
                    }

                    writer.AddBool(true);
                    writer.AddCount(selectors.Count);
                    for (var s = 0; s < selectors.Count; s++)
                    {
                        if (!writer.WriteExpressionRoot(selectors[s]))
                            return false;
                    }
                }

                return true;
            }

            writer.AddCount(components!.Count);
            for (var i = 0; i < components.Count; i++)
            {
                var component = components[i];
                if (component is null)
                    return false;

                writer.AddType(component.Slot);
                writer.AddEnum(component.Contribution);
                writer.AddObject(component);
            }

            return true;
        }
    }
}
