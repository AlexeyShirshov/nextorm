using System.Linq.Expressions;
using System.Reflection;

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

        // Process-wide monotonic probe generation, retained for the raw primitive only
        // (RawShape stamps its materialised probe buffer with it); the prepared path carries
        // no thread-static probe state.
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
            if (cmd.IsPrepared)
            {
                var analysis = cmd.EnsureAnalysis();
                var program = includeCtes ? analysis.Shape : analysis.Body;
                if (program is null)
                    return null;
                var count = includeCtes ? analysis.Captures.Length : analysis.BodySlots;
                return new PreparedShape
                {
                    Packed = program,
                    Fingerprint = program.Fingerprint,
                    Captures = recordCaptures && count > 0 ? analysis.Captures[..count] : null
                };
            }
            var writer = ShapeTokenWriter.CreatePackedBuild(recordCaptures);
            if (!WriteCommand(writer, cmd, includeCtes, depth: 0)
                || (writer.ScanFlags & RejectedGates) != 0)
                return null;

            var packed = writer.ToPacked();
            var captures = recordCaptures ? writer.TakeCaptures(0) : null;
            return new PreparedShape { Packed = packed, Fingerprint = packed.Fingerprint, Captures = captures };
        }

        // A process-wide monotonic generation for the raw primitive: a value published on one
        // thread can never equal another thread's current generation, so a raw probe descriptor
        // cannot read a foreign thread's materialised buffer.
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
            if (cmd.IsPrepared)
            {
                var analysis = cmd.EnsureAnalysis();
                return (includeCtes ? analysis.Shape : analysis.Body) is { } program && packed.Matches(program);
            }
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

        internal static bool WriteCommand(ShapeTokenWriter writer, QueryCommand cmd, bool includeCtes, int depth)
        {
            if (writer.BuildingAnalysis && cmd.IsPrepared)
            {
                var analysis = cmd.EnsureAnalysis();
                var child = includeCtes ? analysis.Shape : analysis.Body;
                if (child is null)
                    return false;
                writer.AddChild(cmd, child, analysis, includeCtes ? analysis.Captures.Length : analysis.BodySlots);
                return true;
            }

            var ir = new QueryIrCommand(cmd);
            return WriteRoot(writer, cmd, in ir, includeCtes, depth);
        }

        internal static bool WriteRoot(ShapeTokenWriter writer, QueryCommand cmd, in QueryIrCommand ir, bool includeCtes, int depth)
        {
            return WriteSources(writer, ir.From, ir.Joins, depth)
                && WriteSelectList(writer, ir.Projection)
                && writer.WriteExpressionRoot(ir.Where)
                && writer.WriteExpressionRoot(ir.PreWhere)
                && WriteExpressionList(writer, ir.ArrayJoinExpressions)
                && WriteSelectList(writer, ir.GroupingList)
                && writer.WriteExpressionRoot(ir.PreparedHaving ?? ir.Having)
                && WriteSorting(writer, ir.Sorting)
                && WriteOptions(writer, cmd, in ir, includeCtes, depth);
        }

        internal static bool WriteSources(ShapeTokenWriter writer, FromExpression? from, JoinExpression[]? joins, int depth)
        {
            writer.RegisterInstalledAliases(joins);
            return WriteFrom(writer, from, depth) && WriteJoins(writer, joins, depth);
        }

        internal static bool WriteOptions(ShapeTokenWriter writer, QueryCommand cmd, in QueryIrCommand ir, bool includeCtes, int depth)
        {
            // Navigation joins become known while lowering clauses. Emit this suffix here
            // for both fresh and rebuilt programs, never by rescanning the projection.
            var explicitCount = ExplicitJoinCount(ir.Joins);
            if (ir.Joins is { } joins && explicitCount < joins.Length)
            {
                writer.TraversalClause = "sources";
                writer.AddCount(joins.Length - explicitCount);
                for (var i = explicitCount; i < joins.Length; i++)
                    if (!WriteJoin(writer, joins[i], depth))
                        return false;
            }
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
                    || !WriteSettings(writer, cmd.Settings))
                    return false;

                writer.AddInt(cmd.PreWhereShapeHash);
                writer.AddObject(cmd.Prep?.PreWhereValueListShape);
                writer.AddEnum(ir.ArrayJoinKind);
                writer.AddBool(ir.BindArrayJoinElement);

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
            if (ir.PerParentPaging)
            {
                // Only the SQL-shape scan ever inspected this clause; keep the tuple
                // observation suppressed so the emitted flag stays exact.
                var suppressTuple = writer.SuppressTupleObservation;
                writer.SuppressTupleObservation = true;
                writer.TraversalClause = "perparent";
                var written = writer.WriteExpressionRoot(ir.PerParentPartition);
                writer.SuppressTupleObservation = suppressTuple;
                if (!written)
                    return false;
            }

            writer.AddEnum(ir.UnionType);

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

            writer.TraversalClause = "components";
            if (!WriteComponents(writer, cmd)
                || (referenced is not null && !WriteReferencedQueries(writer, referenced, depth)))
                return false;
            writer.TraversalClause = "outerrefs";
            if (outerRefs is not null)
            {
                // The registry keeps the producing occurrence itself (OuterRefMarker.Create registers
                // the original expression, then builds the typed marker). Replay that occurrence's
                // recorded token slice here instead of recursively visiting the registered
                // expression a second time; an expression never visited by this writer (no slice)
                // is walked here as its first visit. Section and index semantics are preserved.
                writer.AddCount(outerRefs.Count);
                foreach (var outerRef in outerRefs)
                {
                    if (writer.TryWriteOuterSlice(outerRef))
                        continue;
                    if (!writer.WriteExpressionRoot(outerRef))
                        return false;
                }
            }

            ObserveMissingOptions(writer, in ir);
            return true;
        }

        // Clauses and edges the canonical stream does not serialise are observed through the same
        // single traversal (#535): component HAVING/grouping contributions and the prepared HAVING
        // form, the per-parent partition when paging is off, data-modifying CTE sources
        // (WriteCtes emits the mutation by reference only), and the FROM edges WriteFrom serialises
        // by reference or not at all (column-shape / temporary-table / LINQ sources and the
        // table-function call). Nested commands are folded through their analysis; an unprepared
        // one is marked unknown by the writer instead of being walked here.
        private static void ObserveMissingOptions(ShapeTokenWriter writer, in QueryIrCommand ir)
        {
            if (!writer.BuildingAnalysis)
                return;

            if (ir.EffectiveHaving is { } effectiveHaving && !writer.HasTraversedRoot(effectiveHaving))
                writer.VisitOnly(effectiveHaving, "effectivehaving", sqlOnly: true);

            if (!ir.PerParentPaging && ir.PerParentPartition is { } partition && !writer.HasTraversedRoot(partition))
                writer.VisitOnly(partition, "perparent", sqlOnly: true);

            ObserveMissingFrom(writer, ir.From);

            if (ir.Joins is not null)
            {
                for (var i = 0; i < ir.Joins.Length; i++)
                    ObserveMissingFrom(writer, ir.Joins[i].From);
            }

            if (ir.Ctes is not null)
            {
                for (var i = 0; i < ir.Ctes.Count; i++)
                {
                    if (ir.Ctes[i].Mutation?.Source is { } mutationSource)
                        writer.ObservePlanChild(mutationSource);
                }
            }
        }

        private static void ObserveMissingFrom(ShapeTokenWriter writer, FromExpression? from)
        {
            // Only the pivot chain is walked: every other nested source is either emitted
            // as a child (derived table, pivot inner commands) or terminal here.
            while (from is not null)
            {
                if (from.ColumnShape is { } columnShape)
                    writer.ObservePlanChild(columnShape);

                if (from.TemporarySource is { } temporarySource)
                    writer.ObservePlanChild(temporarySource.Source);

                if (from.LinqSource is { } linqSource)
                {
                    writer.ObservePlanChild(linqSource.OuterCommand);
                    writer.ObservePlanChild(linqSource.InnerCommand);
                    if (linqSource.CollectionSelector is { } collectionSelector)
                        writer.VisitOnly(collectionSelector, "linqsource", sqlOnly: false);
                    if (linqSource.ResultSelector is { } resultSelector)
                        writer.VisitOnly(resultSelector, "linqsource", sqlOnly: false);
                    if (linqSource.OuterKeySelector is { } outerKeySelector)
                        writer.VisitOnly(outerKeySelector, "linqsource", sqlOnly: false);
                    if (linqSource.InnerKeySelector is { } innerKeySelector)
                        writer.VisitOnly(innerKeySelector, "linqsource", sqlOnly: false);
                }

                if (from.TableFunction is { } tableFunction
                    && tableFunction.ApproximateTopK is { } topK
                    && !writer.HasTraversedRoot(topK))
                {
                    writer.VisitOnly(topK, "sources", sqlOnly: false);
                }

                from = from.Pivot?.Inner;
            }
        }

        private static bool WriteLimitBy(ShapeTokenWriter writer, LimitByClause? limitBy)
        {
            writer.AddBool(limitBy is not null);
            if (limitBy is null)
                return true;

            writer.AddInt(limitBy.Limit);
            writer.AddInt(limitBy.Offset);
            writer.TraversalClause = "limitby";
            return writer.WriteExpressionRoot(limitBy.Expression);
        }

        private static bool WriteDistinctOn(ShapeTokenWriter writer, DistinctOnClause? distinctOn)
        {
            writer.AddBool(distinctOn is not null);
            if (distinctOn is null)
                return true;

            writer.TraversalClause = "distincton";
            return writer.WriteExpressionRoot(distinctOn.Expression);
        }

        private static bool WriteWindows(ShapeTokenWriter writer, IReadOnlyList<WindowDefinition>? windows)
        {
            // WindowsEqual treats null and a non-null empty list as different.
            writer.AddBool(windows is not null);
            if (windows is null)
                return true;

            writer.TraversalClause = "windows";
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

        internal static bool WriteExpressionList(ShapeTokenWriter writer, IReadOnlyList<Expression>? values)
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

        internal static bool WriteSelectList(ShapeTokenWriter writer, SelectExpression[]? selectList)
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

        internal static bool LowerColumns(ShapeTokenWriter writer, SelectExpression[] columns,
            ParameterExpression? outer, bool projection)
        {
            writer.AddBool(true);
            writer.AddCount(columns.Length);
            var complete = true;
            foreach (var column in columns)
            {
                writer.AddBool(true);
                if (column.Expression is { } source)
                {
                    complete &= writer.WritePreparedRoot(source, out var normalized, projection, outer);
                    if (normalized != source)
                        column.Expression = normalized;
                    if (projection)
                    {
                        writer.CompleteProjectionColumn(column);
                        writer.RecordProjectionColumn(column);
                    }
                }
                else
                    writer.AddNull();
                WriteColumnMetadata(writer, column);
            }
            return complete;
        }

        private static bool WriteSelectExpression(ShapeTokenWriter writer, SelectExpression? select)
        {
            writer.AddBool(select is not null);
            if (select is null)
                return true;

            if (!writer.WriteExpressionRoot(select.Expression))
                return false;
            if (writer.TraversalClause == "select")
                writer.RecordProjectionColumn(select);
            WriteColumnMetadata(writer, select);
            return true;
        }

        private static void WriteColumnMetadata(ShapeTokenWriter writer, SelectExpression select)
        {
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

        }

        private static bool WriteFrom(ShapeTokenWriter writer, FromExpression? from, int depth)
        {
            writer.AddBool(from is not null);
            if (from is null)
                return true;

            writer.WriteSourceOverrides(from);

            if (!WriteEntityBinding(writer, from.SourceBinding))
                return false;

            // #559 B-03 round 5/7: a raw fragment is one structural description — SQL text
            // plus the parameter descriptors (public property names/types of the parameters
            // object, in render order), never values and never the source instance. The
            // binder re-reads each parameter from the executing command's own bag via
            // ParameterSource.ForRawSourceParameter, so equivalent descriptions share one
            // canonical cell while current values still come from the current call.
            if (from.RawSqlSource is not null)
            {
                var raw = from.RawSqlSource;
                writer.AddInt(1);
                writer.AddText(raw.Sql);
                if (raw.Parameters is not null)
                {
                    foreach (var prop in raw.Parameters.GetType()
                                 .GetProperties(BindingFlags.Instance | BindingFlags.Public))
                    {
                        writer.AddText(prop.Name);
                        writer.AddType(prop.PropertyType);
                    }
                }
                return true;
            }

            if (from.DerivedFragment is not null)
            {
                writer.AddReference(from.DerivedFragment);
                return true;
            }

            var table = from.Table;
            if (!string.IsNullOrEmpty(table))
            {
                // A scalar marks a named table. Presence bits distinguish null from empty
                // and keep identical text in the schema and hint slots distinct.
                var schema = from.Schema;
                var hint = from.SubQueryHint;
                var sourceLock = from.SourceLock;
                writer.AddInt((schema is not null ? 1 : 0)
                    | (hint is not null ? 1 << 1 : 0)
                    | (sourceLock is not null ? 1 << 2 : 0)
                    | (from.IsAutoMapped ? 1 << 3 : 0)
                    | (from.SourceIsInterface ? 1 << 4 : 0)
                    | (from.HasColumnShape ? 1 << 5 : 0));
                writer.AddText(table);
                if (schema is not null)
                    writer.AddText(schema);
                if (hint is not null)
                    writer.AddText(hint);
                if (sourceLock is not null)
                    writer.AddObject(sourceLock);
                return true;
            }

            writer.AddText(from.SubQueryHint);
            writer.AddObject(from.SourceLock);
            writer.AddBool(false);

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
            if (writer.BuildingAnalysis)
            {
                // The factory call root and its receiver are source occurrences too; the argument
                // subtrees are visited by the same traversal in the loop below.
                writer.ObserveTraversalRoot("sources", function.Call, sqlOnly: false);
                if (function.Call.Object is { } receiver && !writer.HasTraversedRoot(receiver))
                    writer.VisitOnly(receiver, "sources", sqlOnly: false);
            }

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

        internal static void WriteSortHeader(ShapeTokenWriter writer, in Sorting sort)
        {
            writer.AddEnum(sort.Direction);
            writer.AddEnum(sort.NullsPosition);
            writer.AddNullableInt(sort.ColumnIndex);
        }

        internal static bool WriteSorting(ShapeTokenWriter writer, Sorting[]? sorting)
        {
            // The array comparer treats null and a non-null empty array as different.
            writer.AddBool(sorting is not null);
            if (sorting is null)
                return true;

            writer.AddCount(sorting.Length);
            for (var i = 0; i < sorting.Length; i++)
            {
                ref readonly var sort = ref sorting[i];
                WriteSortHeader(writer, in sort);
                if (!writer.WriteExpressionRoot(sort.PreparedExpression))
                    return false;
            }

            return true;
        }

        private static int ExplicitJoinCount(JoinExpression[]? joins)
        {
            var count = joins?.Length ?? 0;
            while (count > 0 && joins![count - 1].SourceParameter is not null)
                count--;
            return count;
        }

        private static bool WriteJoins(ShapeTokenWriter writer, JoinExpression[]? joins, int depth)
        {
            var count = ExplicitJoinCount(joins);
            var present = joins is not null && (joins.Length == 0 || count > 0);
            writer.AddBool(present);
            if (!present)
                return true;

            writer.AddCount(count);
            for (var i = 0; i < count; i++)
            {
                if (!WriteJoin(writer, joins![i], depth))
                    return false;
            }

            return true;
        }

        private static bool WriteJoin(ShapeTokenWriter writer, JoinExpression join, int depth)
        {
            writer.WriteJoinHeader(join);

            if (!writer.WriteExpressionRoot(join.JoinCondition)
                || !writer.WriteExpressionRoot(join.ApplySource))
                return false;

            return WriteFrom(writer, join.From, depth);
        }

        internal static bool WriteCtes(ShapeTokenWriter writer, IReadOnlyList<CteDefinition>? ctes, int depth)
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
