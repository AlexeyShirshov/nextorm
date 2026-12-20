using System.Linq.Expressions;

namespace NextORM.Core;

internal sealed partial class ShapeTokenWriter
{
    private LoweringVisitor? _lowering;
    private bool _unifiedTraversalActive;
    private HashSet<Expression>? _traversedRoots;
    internal string TraversalClause { get; set; } = "expression";
    internal NavigationExpansion.ExpansionState? Navigation { get; set; }
    private List<ParameterExpression>? _installedAliases;

    internal void RegisterInstalledAliases(JoinExpression[]? joins)
    {
        if (!BuildingAnalysis || joins is null)
            return;
        foreach (var join in joins)
            if (join.SourceParameter is { } parameter)
                (_installedAliases ??= []).Add(parameter);
    }

    // A free reference to a joined source must identify its occurrence. The CLR type
    // alone cannot distinguish two different references to the same entity.
    private int NavigationAliasOrdinal(ParameterExpression parameter)
    {
        var installed = _installedAliases?.IndexOf(parameter) ?? -1;
        if (installed >= 0)
            return installed;
        var added = Navigation?.NewAliasOrdinal(parameter) ?? -1;
        return added < 0 ? -1 : added + (_installedAliases?.Count ?? 0);
    }

    internal Expression BindEntityItem(Expression item) => _lowering!.BindEntityItem(item);
    internal void CompleteProjectionColumn(SelectExpression column) => _lowering!.CompleteProjectionColumn(column);

    /// <summary>
    /// The command whose preparation visits are recorded for an applied parent (#535 cycle2 n=2),
    /// set only for applied children prepared inside <c>PrepareJoin</c>; null on every other writer.
    /// </summary>
    internal QueryCommand? RecordingCommand;

    private void RecordTraversalRoot(Expression node)
        => (_traversedRoots ??= new HashSet<Expression>(ReferenceEqualityComparer.Instance)).Add(node);

    /// <summary>Records one lowering visit (instance + clause) for the applied parent's segment state.</summary>
    internal void RecordAppliedVisit(string clause, Expression node)
    {
        if (RecordingCommand?.Prep is not { RecordAppliedChildVisits: true } prep)
            return;

        prep.RecordedSegmentCounts ??= new Dictionary<string, Dictionary<Expression, int>>(StringComparer.Ordinal);
        if (!prep.RecordedSegmentCounts.TryGetValue(clause, out var byNode))
            prep.RecordedSegmentCounts[clause] = byNode = new Dictionary<Expression, int>(ReferenceEqualityComparer.Instance);
        byNode[node] = byNode.GetValueOrDefault(node) + 1;
        prep.RecordedSegmentInstances ??= new Dictionary<string, List<Expression>>(StringComparer.Ordinal);
        if (!prep.RecordedSegmentInstances.TryGetValue(clause, out var instances))
            prep.RecordedSegmentInstances[clause] = instances = [];
        if (!instances.Contains(node))
            instances.Add(node);
    }

    // Token slices for registered outer-reference expressions, captured during the unified walk of
    // their producing occurrence so the OuterReferences emission can replay the recorded slice
    // instead of recursively visiting the registered expression again (#535 rg3). Only the packed
    // build stream is tracked; every other writer mode falls back to the ordinary walk.
    private HashSet<Expression>? _sliceTracked;
    private Dictionary<Expression, TokenSlice>? _slices;

    private readonly record struct TokenSlice(
        PackedShapeTokens.Cursor Start,
        PackedShapeTokens.Cursor End,
        int CapturesStart,
        int CapturesEnd,
        int SlotsStart,
        int SlotsEnd);

    private readonly record struct SliceMark(PackedShapeTokens.Cursor Cursor, int Captures, int Slots);

    internal void TrackOuterSlices(IReadOnlyList<Expression>? nodes)
    {
        if (nodes is null || nodes.Count == 0 || _packedKinds is null)
            return;

        _sliceTracked ??= new HashSet<Expression>(ReferenceEqualityComparer.Instance);
        foreach (var node in nodes)
            _sliceTracked.Add(node);
    }

    internal void ClearOuterSlices()
    {
        _sliceTracked?.Clear();
        _slices?.Clear();
        _projectionSlices = null;
    }

    private Dictionary<SelectExpression, TokenSlice>? _projectionSlices;

    internal void RecordProjectionColumn(SelectExpression column)
    {
        if (_projectionSlices is null || column.Expression is null || Roots is not { Count: > 0 })
            return;

        var start = Roots[^1].Start;
        // A scalar lambda carries the declaration in its prefix. ORDER BY supplies
        // its own lambda, so replay just the already lowered body in that scope.
        if (column.Expression is LambdaExpression lambda)
        {
            start.Index += 2 + lambda.Parameters.Count;
            start.Ints += 2;
            start.Payloads += 1 + lambda.Parameters.Count;
        }
        var end = BeginSlice().Cursor;
        end.Index--; // ExpressionEnd
        _projectionSlices[column] = new TokenSlice(start, end, start.Slot, end.Slot, start.Slot, end.Slot);
    }

    private SliceMark BeginSlice()
        => new(new PackedShapeTokens.Cursor(_packedKinds!.Count, _packedInts!.Count,
            _packedLongs!.Count, _packedPayloadIndices!.Count, _handles.Count),
            _captures.Count, _slotSources?.Count ?? 0);

    private void EndSlice(Expression node, SliceMark start)
    {
        // The first producing occurrence owns the slice; later walks of the same instance keep it.
        (_slices ??= new Dictionary<Expression, TokenSlice>(ReferenceEqualityComparer.Instance)).TryAdd(node,
            new TokenSlice(start.Cursor,
                new PackedShapeTokens.Cursor(_packedKinds!.Count, _packedInts!.Count,
                    _packedLongs!.Count, _packedPayloadIndices!.Count, _handles.Count),
                start.Captures, _captures.Count, start.Slots, _slotSources?.Count ?? 0));
    }

    /// <summary>
    /// Replays the recorded token slice of a previously visited outer-reference expression into the
    /// current stream (same tokens, captures, handles and slot sources the recursive walk would
    /// have appended) without visiting the expression tree again. Returns false when no slice was
    /// recorded in this writer, in which case the caller walks the expression as its first visit.
    /// </summary>
    internal bool TryWriteOuterSlice(Expression node)
    {
        if (_slices is null || !_slices.TryGetValue(node, out var slice)
            || _packedKinds is null || _expected is not null || _packedExpected is not null || _scanOnly)
            return false;

        Add(RawShapeTokenKind.ExpressionStart);
        Replay(slice);
        Add(RawShapeTokenKind.ExpressionEnd);
        return true;
    }

    private void Replay(TokenSlice slice)
    {
        var intCursor = slice.Start.Ints;
        var longCursor = slice.Start.Longs;
        var payloadCursor = slice.Start.Payloads;
        for (var i = slice.Start.Index; i < slice.End.Index; i++)
        {
            var kind = (RawShapeTokenKind)_packedKinds![i];
            long bits = 0;
            if (PackedShapeTokens.KindHasInt(kind))
                bits = _packedInts![intCursor++];
            else if (PackedShapeTokens.KindHasLong(kind))
                bits = _packedLongs![longCursor++];

            object? payload = null;
            if (PackedShapeTokens.KindHasPayload(kind))
                payload = _packedPayloads![_packedPayloadIndices![payloadCursor++]];

            Add(new RawShapeToken(kind, payload, bits));
        }

        if (slice.CapturesEnd > slice.CapturesStart)
            _captures.AddRange(_captures.GetRange(slice.CapturesStart, slice.CapturesEnd - slice.CapturesStart));
        if (slice.End.Slot > slice.Start.Slot)
            _handles.AddRange(_handles.GetRange(slice.Start.Slot, slice.End.Slot - slice.Start.Slot));
        if (slice.SlotsEnd > slice.SlotsStart && _slotSources is not null)
            SlotSources.AddRange(_slotSources.GetRange(slice.SlotsStart, slice.SlotsEnd - slice.SlotsStart));

    }

    internal bool HasTraversedRoot(Expression node) => _traversedRoots is not null && _traversedRoots.Contains(node);

    internal void ReportNodeVisit(string clause, Expression node)
    {
        RecordAppliedVisit(clause, node);
        QueryIrDiagnostics.OnExpressionVisit(clause, node);
    }

    internal void ObserveTraversalRoot(string clause, Expression node, bool sqlOnly = false)
    {
        RecordAppliedVisit(clause, node);
        QueryIrDiagnostics.OnExpressionVisit(clause, node);
        var previous = SuppressTupleObservation;
        if (sqlOnly)
            SuppressTupleObservation = true;
        try
        {
            ObservePlanNode(node);
        }
        finally
        {
            SuppressTupleObservation = previous;
        }
        RecordTraversalRoot(node);
    }

    internal void VisitOnly(Expression? node, string clause, bool sqlOnly)
    {
        if (node is null)
            return;

        new VisitOnlyWalker(this, clause, sqlOnly).Visit(node);
    }

    private sealed class VisitOnlyWalker(ShapeTokenWriter writer, string clause, bool sqlOnly) : ExpressionVisitor
    {
        public override Expression? Visit(Expression? node)
        {
            if (node is null)
                return null;

            QueryIrDiagnostics.OnExpressionVisit(clause, node);
            if (node is MethodCallExpression call)
            {
                var previous = writer.SuppressTupleObservation;
                if (sqlOnly)
                    writer.SuppressTupleObservation = true;
                try
                {
                    writer.ObservePlanNode(call);
                }
                finally
                {
                    writer.SuppressTupleObservation = previous;
                }
            }

            return base.Visit(node);
        }
    }

    internal void BeginLowering(QueryCommand command, CancellationToken token)
    {
        _unifiedTraversalActive = true;
        TraversalClause = "expression";
        (_lowering ??= new LoweringVisitor(this)).Begin(command, token);
        RecordingCommand = command.Prep is { RecordAppliedChildVisits: true } ? command : null;
        if (command.ProjectionExpression is { Parameters.Count: 1 } projection && command.Sorting is { } sorts)
        {
            foreach (var sort in sorts)
            {
                if (sort.SortExpression is LambdaExpression { Parameters.Count: 1 } lambda
                    && lambda.Parameters[0].Type != projection.Parameters[0].Type)
                {
                    _projectionSlices = [];
                    break;
                }
            }
        }
    }

    internal bool WritePreparedRoot(Expression source, out Expression normalized, bool projection = false,
        ParameterExpression? outer = null)
    {
        Add(RawShapeTokenKind.ExpressionStart);
        var start = new PackedShapeTokens.Cursor(_packedKinds!.Count, _packedInts!.Count,
            _packedLongs!.Count, _packedPayloadIndices!.Count, _handles.Count);
        var lowering = _lowering!;
        normalized = lowering.Lower(source, projection, outer, normalize: true, TraversalClause);
        RecordTraversalRoot(source);
        RecordTraversalRoot(normalized);
        (Roots ??= []).Add(new ExpressionRoot(normalized, start));
        Add(RawShapeTokenKind.ExpressionEnd);
        return lowering.Complete;
    }

    /// <summary>
    /// Fresh ORDER BY preparation: the projection-sort rewrite is a hook of the same recursive
    /// traversal that normalises and emits the key, so each source node of the sort lambda is visited
    /// once (no separate ProjectionSortRewriter walk).
    /// </summary>
    internal bool WriteSortPreparedRoot(QueryCommand command, SelectExpression[]? selectList,
        Expression source, out Expression normalized)
    {
        Add(RawShapeTokenKind.ExpressionStart);
        var start = new PackedShapeTokens.Cursor(_packedKinds!.Count, _packedInts!.Count,
            _packedLongs!.Count, _packedPayloadIndices!.Count, _handles.Count);
        var lowering = _lowering!;
        normalized = lowering.LowerSort(command, selectList, source, TraversalClause);
        RecordTraversalRoot(source);
        RecordTraversalRoot(normalized);
        (Roots ??= []).Add(new ExpressionRoot(normalized, start));
        Add(RawShapeTokenKind.ExpressionEnd);
        return lowering.Complete;
    }

    // Visit children once, writing the instruction prefix before descending. Update
    // preserves the input node when no correlated or navigation rewrite was needed.
    private sealed class LoweringVisitor(ShapeTokenWriter writer) : ExpressionVisitor
    {
        private QueryCommand? _command;
        private NavigationExpansion.Binding? _navigation;
        private NavigationExpansion.Binding? _outerNavigation;
        private int _nullableDepth;
        private (string Path, string Name)? _unliftedMember;
        private bool _wideCount;
        private CancellationToken _token;
        private CorrelatedQueryExpressionVisitor? _normalizer;
        private bool _inMemory;
        private bool _projection;
        private ParameterExpression? _outer;
        private bool _normalize = true;
        private string _clause = "expression";
        private bool _suppressNextVisit;
        private ParameterExpression? _sortSourceParam;
        private SelectExpression[]? _sortSelectList;
        // Segment-recorded ownership from applied children (#535 cycle2 n=2): clause-root frames
        // recorded during the child's own single traversal. The parent emission consumes an edge
        // only inside the frame of the child clause root that contains it, matched against the
        // child's recorded per-clause visit counts — no separate alignment/ordinal walks.
        private HashSet<Expression>? _applySourceRoots;
        private int _applySourceDepth;
        private Dictionary<(string Clause, Expression Node), int>? _segmentUsed;
        private Dictionary<Expression, string>? _segmentRoots;
        private List<(Expression Root, string Clause)>? _rootFrames;
        private Dictionary<string, Dictionary<Expression, int>>? _segmentCounts;
        private Dictionary<string, List<Expression>>? _segmentInstances;
        // Deferred slot recognition for an applied child (#535 cycle2 n=2, fused recognizer).
        private LambdaExpression? _deferredProjection;
        private ParameterExpression? _deferredParam;
        private Type? _deferredEntityType;
        private bool _deferredGroupingComposed;
        private ParameterExpression[]? _appliedOuterParameters;
        internal bool Complete { get; private set; }

        private bool TryConsumeInSegment(Expression node, out string clause)
        {
            clause = "";
            if (_applySourceDepth == 0 || _segmentCounts is null)
                return false;

            _segmentUsed ??= new Dictionary<(string, Expression), int>(new SegmentUsedComparer());
            foreach (var (candidateClause, recorded) in _segmentCounts)
            {
                var used = _segmentUsed.GetValueOrDefault((candidateClause, node));
                if (recorded.GetValueOrDefault(node) <= used)
                    continue;

                _segmentUsed[(candidateClause, node)] = used + 1;
                clause = candidateClause;
                return true;
            }

            return false;
        }

        private sealed class SegmentUsedComparer : IEqualityComparer<(string Clause, Expression Node)>
        {
            public bool Equals((string Clause, Expression Node) x, (string Clause, Expression Node) y)
                => string.Equals(x.Clause, y.Clause, StringComparison.Ordinal)
                    && ReferenceEquals(x.Node, y.Node);

            public int GetHashCode((string Clause, Expression Node) obj)
                => HashCode.Combine(StringComparer.Ordinal.GetHashCode(obj.Clause), System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj.Node));
        }

        private void EmitConsumedMarker(Expression node, string clause)
        {
            writer.Add(RawShapeTokenKind.AppliedChildConsumed, node.Type, (int)node.NodeType);
            // Tracked outer references recorded by the child in this clause keep their slices
            // without walking the skipped subtree (recorded instance list lookup only).
            if (_segmentInstances is not null
                && _segmentInstances.TryGetValue(clause, out var instances)
                && writer._sliceTracked is { } tracked)
            {
                foreach (var instance in instances)
                {
                    if (!tracked.Contains(instance) || writer._slices?.ContainsKey(instance) == true)
                        continue;

                    var mark = writer.BeginSlice();
                    writer.WriteExpression(instance);
                    writer.EndSlice(instance, mark);
                }
            }
        }

        private bool TryConsumeAppliedChildEdge(Expression node)
        {
            if (!TryConsumeInSegment(node, out var clause))
                return false;

            EmitConsumedMarker(node, clause);
            return true;
        }

        // Mark-only counterpart for parameter declarations: a consumed occurrence is counted in its
        // clause without a visit report and without a marker token — the parameter token already
        // rides on the enclosing lambda's header emission.
        private bool ContainsAppliedOuter(ParameterExpression candidate)
        {
            if (_appliedOuterParameters is null)
                return false;

            foreach (var appliedOuter in _appliedOuterParameters)
            {
                if (ReferenceEquals(appliedOuter, candidate))
                    return true;
            }

            return false;
        }

        private bool TryConsumeMarkOnly(Expression node)
        {
            if (_rootFrames is not { Count: > 0 } || _segmentCounts is null)
                return false;

            var clause = _rootFrames[^1].Clause;
            if (!_segmentCounts.TryGetValue(clause, out var recorded))
                return false;

            _segmentUsed ??= new Dictionary<(string, Expression), int>(new SegmentUsedComparer());
            var used = _segmentUsed.GetValueOrDefault((clause, node));
            if (recorded.GetValueOrDefault(node) <= used)
                return false;

            _segmentUsed[(clause, node)] = used + 1;
            return true;
        }

        [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(node))]
        public override Expression? Visit(Expression? node)
        {
            if (node is null)
                return null;

            var enteredApplySource = false;
            if (_applySourceRoots is not null && _applySourceRoots.Contains(node))
            {
                _applySourceDepth++;
                enteredApplySource = true;
            }

            var pushedRoot = false;
            if (_applySourceDepth > 0 && _segmentRoots is not null && _segmentRoots.TryGetValue(node, out var rootClause))
            {
                (_rootFrames ??= []).Add((node, rootClause));
                pushedRoot = true;
            }

            try
            {
                if (TryConsumeAppliedChildEdge(node))
                    return node;

                if (writer._sliceTracked is { } tracked && tracked.Contains(node) && writer._packedKinds is not null)
                {
                    var mark = writer.BeginSlice();
                    var result = base.Visit(node);
                    writer.EndSlice(node, mark);
                    return result;
                }

                return base.Visit(node);
            }
            finally
            {
                if (pushedRoot)
                    _rootFrames!.RemoveAt(_rootFrames.Count - 1);
                if (enteredApplySource)
                    _applySourceDepth--;
            }
        }

        private void ArmSegments()
        {
            var state = _command?.Prep;
            _segmentRoots = state?.AppliedChildSegmentRoots;
            _segmentCounts = state?.AppliedChildSegmentCounts;
            _segmentInstances = state?.AppliedChildSegmentInstances;
            _segmentUsed?.Clear();
            _rootFrames?.Clear();
            _applySourceDepth = 0;
            if (_applySourceRoots is null && _command?.Joins is { } joins)
            {
                _applySourceRoots = new HashSet<Expression>(ReferenceEqualityComparer.Instance);
                foreach (var join in joins)
                {
                    if (join.ApplySource is not null)
                        _applySourceRoots.Add(join.ApplySource);
                }
            }
        }

        internal void Begin(QueryCommand command, CancellationToken token)
        {
            _command = command;
            _token = token;
            _inMemory = command.DataContext is InMemoryDataContext;
            _deferredProjection = command.Prep?.DeferredSlotProjection;
            _deferredParam = _deferredProjection?.Parameters[0];
            _deferredEntityType = _deferredProjection?.Parameters[0].Type;
            _deferredGroupingComposed = command.Prep?.DeferredSlotGroupingComposed ?? false;
            _appliedOuterParameters = command.Prep?.AppliedOuterParameters;
            _outerNavigation = command.Prep?.OuterNavigation;
            if (_outerNavigation is not null)
                command.Prepared.OuterNavigation = null;
        }

        internal void Reset()
        {
            writer.Navigation = null;
            writer.RecordingCommand = null;
            _navigation = null;
            _outerNavigation = null;
            _unliftedMember = null;
            _nullableDepth = 0;
            _command = null;
            _token = default;
            _normalizer = null;
            _outer = null;
            _normalize = true;
            _clause = "expression";
            _suppressNextVisit = false;
            _segmentUsed?.Clear();
            _rootFrames?.Clear();
            _segmentRoots = null;
            _applySourceRoots = null;
            _applySourceDepth = 0;
            _segmentCounts = null;
            _segmentInstances = null;
            _deferredProjection = null;
            _deferredParam = null;
            _deferredEntityType = null;
            _deferredGroupingComposed = false;
            _appliedOuterParameters = null;
            _sortSourceParam = null;
            _sortSelectList = null;
        }

        // The lexical stack is already part of instruction emission. Materialize
        // the correlation context only when a node actually needs its services.
        private CorrelatedQueryExpressionVisitor Normalizer
        {
            get
            {
                if (_normalizer is not null)
                    return _normalizer;
                var context = _command!.DataContext!;
                var visitor = new CorrelatedQueryExpressionVisitor(context, _command, _token, context.Logger)
                    { ProjectionMode = _projection, Navigation = _navigation };
                if (_outer is not null)
                    visitor.EnterLambda(_outer);
                if (_appliedOuterParameters is not null)
                {
                    foreach (var appliedOuter in _appliedOuterParameters)
                    {
                        if (!ReferenceEquals(appliedOuter, _outer))
                            visitor.EnterLambda(appliedOuter);
                    }
                }
                foreach (var parameter in writer._parameters)
                    visitor.EnterLambda(parameter);
                return _normalizer = visitor;
            }
        }

        private void Mark(Expression node)
        {
            writer.RecordAppliedVisit(_clause, node);
            if (_suppressNextVisit)
            {
                _suppressNextVisit = false;
                return;
            }
            if (TryConsumeMarkOnly(node))
                return;
            QueryIrDiagnostics.OnExpressionVisit(_clause, node);
        }

        private Expression? MarkAndVisit(Expression? node)
            => node is null || TryConsumeAppliedChildEdge(node) ? node : Visit(node);

        internal Expression Lower(Expression source, bool projection, ParameterExpression? outer, bool normalize, string clause)
        {
            ArmSegments();
            _wideCount = false;
            _unliftedMember = null;
            _navigation = writer.Navigation?.Bind(outer ?? (source as LambdaExpression)?.Parameters.FirstOrDefault());
            _projection = projection;
            _outer = outer;
            _normalize = normalize;
            _clause = clause;
            _sortSourceParam = null;
            _sortSelectList = null;
            if (_normalize)
            {
                if (_normalizer is not null)
                {
                    _normalizer.ProjectionMode = projection;
                    _normalizer.Navigation = _navigation;
                    if (outer is not null)
                        _normalizer.EnterLambda(outer);
                }
            }
            Complete = true;
            try
            {
                return Visit(source);
            }
            finally
            {
                if (normalize && outer is not null)
                    _normalizer?.ExitLambda();
                _outer = null;
            }
        }

        internal Expression LowerRawRoot(Expression source, string clause)
        {
            ArmSegments();
            _navigation = null;
            _projection = false;
            _outer = null;
            _normalize = false;
            _clause = clause;
            _sortSourceParam = null;
            _sortSelectList = null;
            Complete = true;
            return Visit(source);
        }

        [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("AOT", "IL3050",
            Justification = "The projection-sort rewrite builds a LambdaExpression and its delegate type for the prepared IR stream, the same metadata construction the baseline RewriteProjectionSort used; the NativeAOT order-by-after-projection scenario asserts this branch is entered and returns the expected rows.")]
        internal Expression LowerSort(QueryCommand command, SelectExpression[]? selectList, Expression source, string clause)
        {
            _navigation = null;
            _segmentUsed?.Clear();
            _rootFrames?.Clear();
            _segmentRoots = null;
            _applySourceRoots = null;
            _applySourceDepth = 0;
            _segmentCounts = null;
            _segmentInstances = null;
            _deferredProjection = null;
            _deferredParam = null;
            _deferredEntityType = null;
            _deferredGroupingComposed = false;
            _appliedOuterParameters = null;
            _projection = false;
            _outer = null;
            _normalize = true;
            _clause = clause;
            _sortSourceParam = null;
            _sortSelectList = null;
            Complete = true;

            if (command.ProjectionExpression is not { Parameters.Count: 1 } projectionLambda
                || selectList is null
                || source is not LambdaExpression { Parameters.Count: 1 } lambda
                || lambda.Parameters[0].Type == projectionLambda.Parameters[0].Type)
            {
                return Lower(source, projection: false, outer: null, normalize: true, clause);
            }

            Mark(lambda);
            var targetParam = projectionLambda.Parameters[0];
            var syntheticType = lambda.Body.Type == typeof(void)
                ? typeof(Action<>).MakeGenericType(targetParam.Type)
                : typeof(Func<,>).MakeGenericType(targetParam.Type, lambda.Body.Type);
            writer.ObservePlanNode(lambda);
            writer.Add(RawShapeTokenKind.Node, syntheticType, (int)ExpressionType.Lambda);
            writer.AddCount(1);
            var start = writer._parameters.Count;
            if (writer._parameters.Contains(targetParam))
                Complete = false;
            writer._parameters.Add(targetParam);
            writer.Add(RawShapeTokenKind.Parameter, targetParam.Type);
            if (_normalizer is not null)
                _normalizer.EnterLambda(targetParam);

            var previousSource = _sortSourceParam;
            var previousList = _sortSelectList;
            _sortSourceParam = lambda.Parameters[0];
            _sortSelectList = selectList;
            try
            {
                var body = Operand(lambda.Body, predicate: true);
                Mark(lambda.Parameters[0]);
                var result = Expression.Lambda(body, targetParam);
                return result;
            }
            finally
            {
                _sortSourceParam = previousSource;
                _sortSelectList = previousList;
                if (_normalizer is not null)
                    _normalizer.ExitLambda();
                writer._parameters.RemoveRange(start, 1);
            }
        }

        private void Header(Expression node)
        {
            writer.ObservePlanNode(node);
            writer.Add(RawShapeTokenKind.Node, node.Type, (int)node.NodeType);
        }

        private Expression Emit(Expression normalized)
        {
            if (_projection && normalized is UnaryExpression { Type: var type, NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unary
                && type == typeof(int) && CorrelatedQueryExpressionVisitor.TryGetWideCountCommand(unary.Operand, _command!, out _))
                _wideCount = true;
            Complete &= writer.WriteExpression(normalized);
            return normalized;
        }

        internal void CompleteProjectionColumn(SelectExpression column)
        {
            column.IsWideCountNarrowed = column.PropertyType == typeof(int) && _wideCount;
            if (_unliftedMember is { } member && column.ProjectionItem is null && !column.Nullable
                && column.PropertyType.IsValueType && column.PropertyType != typeof(bool))
                throw new QueryPreparationException(
                    $"The navigation scalar '{member.Path}.{member.Name}' is projected as the non-nullable type " +
                    $"'{column.PropertyType}', but an absent principal yields SQL NULL, which cannot be stored in that type. " +
                    $"Project it as a nullable value (for example '(int?)navigation.{member.Name}') or provide an explicit " +
                    $"default (for example 'navigation.{member.Name} ?? 0').");
        }

        // A mapped item fans out into multiple generated columns. Bind its source once,
        // before creating those columns, so all of them address the very same alias.
        internal Expression BindEntityItem(Expression item)
        {
            if (writer.Navigation is { } navigation && _command!.ProjectionExpression is { Parameters.Count: > 0 } projection
                && item is MemberExpression member && navigation.Bind(projection.Parameters[0])!.BindMember(member) is ParameterExpression alias)
            {
                _clause = writer.TraversalClause;
                MarkPath(item);
                return alias;
            }
            return item;
        }

        private void MarkPath(Expression node)
        {
            while (true)
            {
                Mark(node);
                if (node is MemberExpression { Expression: { } owner })
                    node = owner;
                else if (node is UnaryExpression conversion)
                    node = conversion.Operand;
                else
                    return;
            }
        }

        private Expression EmitOuterMarker(Expression marker)
        {
            // Report the prepared marker node exactly as the lowering visit of the formerly
            // construction-rewritten condition tree reported it (created node, not a source read).
            if (marker is UnaryExpression { Operand: MemberExpression { Expression: { } markerNode } })
                writer.ReportNodeVisit(_clause, markerNode);

            return Emit(marker);
        }

        private Expression Operand(Expression operand, bool predicate)
        {
            if (operand is not MethodCallExpression call)
            {
                if (TryConsumeAppliedChildEdge(operand))
                    return operand;

                return Visit(operand);
            }

            if (TryConsumeAppliedChildEdge(call))
                return call;

            Mark(call);
            if (_navigation?.BindCall(call) is { } bound && bound != call)
            {
                if (bound is not MethodCallExpression terminal)
                    return Emit(bound);
                call = terminal;
            }
            if (_normalize)
            {
                if (Normalizer.LowerCall(call) is { } replacement && !ReferenceEquals(replacement, call))
                {
                    if (call != replacement)
                        writer.ObservePlanNode(call);
                    return Emit(predicate ? Normalizer.NormalizePredicateOperand(replacement) : replacement);
                }
            }
            Header(call);
            var computed = writer.ComputedInstructionIndex;
            var valueSite = writer.ObserveValueNode(call);
            writer.AddSymbolOrNull(call.Method);
            var instance = MarkAndVisit(call.Object);
            if (instance is null)
                writer.AddNull();
            var arguments = (IArgumentProvider)call;
            writer.AddCount(arguments.ArgumentCount);
            Expression[]? changed = null;
            for (var i = 0; i < arguments.ArgumentCount; i++)
            {
                var argument = arguments.GetArgument(i);
                var next = MarkAndVisit(argument)!;
                if (argument != next)
                    (changed ??= call.Arguments.ToArray())[i] = next;
            }
            var updated = changed is null && instance == call.Object ? call : call.Update(instance, changed ?? (IEnumerable<Expression>)call.Arguments);
            writer.CompleteValueNode(valueSite, updated);
            writer.RecordComputedSource(computed, updated);
            return updated;
        }

        protected override Expression VisitMethodCall(MethodCallExpression node) => Operand(node, false);

        protected override Expression VisitLambda<T>(Expression<T> node)
        {
            Mark(node);
            var parameters = node.Parameters;
            var single = parameters.Count == 1 ? parameters[0] : null;
            if (single?.Type == typeof(TableAlias))
            {
                var aliasBody = Visit(node.Body);
                Mark(single);
                return aliasBody;
            }
            Header(node);
            var lambdaInstruction = writer.ComputedInstructionIndex;
            writer.AddCount(parameters.Count);
            var start = writer._parameters.Count;
            for (var i = 0; i < parameters.Count; i++)
            {
                var parameter = parameters[i];
                if (writer._parameters.Contains(parameter))
                    Complete = false;
                writer._parameters.Add(parameter);
                writer.Add(RawShapeTokenKind.Parameter, parameter.Type);
            }
            var lambdaParameterCount = writer.BeginLambdaParameters(lambdaInstruction, parameters);
            if (_normalize && _normalizer is not null)
                for (var i = 0; i < parameters.Count; i++)
                    _normalizer.EnterLambda(parameters[i]);
            try
            {
                var body = Operand(node.Body, single is not null);
                for (var i = 0; i < parameters.Count; i++)
                {
                    if (!TryConsumeMarkOnly(parameters[i]))
                        Mark(parameters[i]);
                }
                if (body == node.Body)
                    return node;
                // Preserve the declared delegate (e.g. Func<T, object> returning a string).
                // Only registry placeholders can require a different result type.
                return single is not null && !node.ReturnType.IsAssignableFrom(body.Type)
                    ? Expression.Lambda(body, single) : node.Update(body, parameters);
            }
            finally
            {
                writer.EndLambdaParameters(lambdaParameterCount);
                if (_normalize && _normalizer is not null)
                    for (var i = 0; i < parameters.Count; i++)
                        _normalizer.ExitLambda();
                writer._parameters.RemoveRange(start, parameters.Count);
            }
        }

        protected override Expression VisitBinary(BinaryExpression node)
        {
            Mark(node);
            if (_normalize && node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual)
            {
                var presence = _navigation?.BindPresence(node, outerRegistry: null)
                    ?? _outerNavigation?.BindPresence(node, _command!.OuterRegistry ?? _command);
                if (presence is not null)
                {
                    MarkPath(node.Left);
                    MarkPath(node.Right);
                    return Emit(presence);
                }
                if (_navigation is not null && node.NodeType == ExpressionType.NotEqual && Compensate(node, negate: false) is { } compensated)
                    return compensated;
            }

            var leftSource = node.Left;
            var rightSource = node.Right;
            var alignedComparison = false;
            Type? alignedLeftType = null;
            Type? alignedRightType = null;
            if (_normalize)
            {
                if (_inMemory
                    && node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual
                    && Normalizer.TryGetInMemoryReferenceNullComparisonReplacement(node, out var inMemoryPresence))
                    return Emit(inMemoryPresence!);
                if (_inMemory
                    && Normalizer.TryPrepareInMemoryReferenceComparison(
                        node, out var preparedLeft, out var preparedRight, out var preparedLeftType, out var preparedRightType))
                {
                    leftSource = preparedLeft;
                    rightSource = preparedRight;
                    alignedLeftType = preparedLeftType;
                    alignedRightType = preparedRightType;
                    alignedComparison = true;
                }
                if (node.NodeType == ExpressionType.Add && node.Left.Type == typeof(string) && node.Right.Type == typeof(string))
                {
                    // The replacement StringConcat call is created by preparation and is not part of
                    // the source-occurrence metric; its original operands are visited below.
                    _suppressNextVisit = true;
                    try
                    {
                        return Visit(Expression.Call(CorrelatedQueryExpressionVisitor.StringConcat, node.Left, node.Right));
                    }
                    finally
                    {
                        _suppressNextVisit = false;
                    }
                }
                if (node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual
                    && (RequiresBox(node.Left) || RequiresBox(node.Right)))
                {
                    // A registry placeholder has a different CLR type from the scalar it
                    // represents. Write the normalized comparison, including both boxes,
                    // so a clone rebuilt from the normalized tree has exactly the same IR.
                    writer.Add(RawShapeTokenKind.Node, typeof(bool), (int)node.NodeType);
                    writer.WriteOperator(null, false, false, false);
                    return Expression.MakeBinary(node.NodeType, Box(node.Left), Box(node.Right));
                }
            }
            Header(node);
            var valueSite = writer.ObserveValueNode(node);
            if (alignedComparison)
            {
                var template = Expression.MakeBinary(node.NodeType,
                    Expression.Parameter(alignedLeftType!), Expression.Parameter(alignedRightType!));
                writer.WriteOperator(template.Method, template.IsLifted, template.IsLiftedToNull, template.Conversion is not null);
            }
            else
                writer.WriteOperator(node.Method, node.IsLifted, node.IsLiftedToNull, node.Conversion is not null);
            var logical = node.NodeType is ExpressionType.AndAlso or ExpressionType.OrElse;
            var compensate = _normalize && _inMemory && node.NodeType == ExpressionType.Coalesce;
            if (compensate)
                Normalizer.EnterCompensation();
            if (_projection && node.NodeType == ExpressionType.Coalesce)
                _nullableDepth++;
            var left = Operand(leftSource, logical);
            if (_projection && node.NodeType == ExpressionType.Coalesce)
                _nullableDepth--;
            if (compensate)
                Normalizer.ExitCompensation();
            var right = Operand(rightSource, logical);
            if (_normalize && node.NodeType is ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual
                or ExpressionType.LessThan or ExpressionType.LessThanOrEqual)
                CorrelatedQueryExpressionVisitor.ValidateComparison(node, left, right);
            var conversion = node.Conversion is null ? null : (LambdaExpression)MarkAndVisit(node.Conversion)!;
            var updatedBinary = alignedComparison
                ? Expression.MakeBinary(node.NodeType, left, right)
                : node.Update(left, conversion, right);
            writer.CompleteValueNode(valueSite, updatedBinary);
            return updatedBinary;
        }

        private Expression? Compensate(BinaryExpression comparison, bool negate)
        {
            var left = _navigation!.BindScalar(comparison.Left);
            var right = left is null ? _navigation.BindScalar(comparison.Right) : null;
            if ((left ?? right) is not { } bound)
                return null;

            if (negate)
                Mark(comparison);
            MarkPath(left is null ? comparison.Right : comparison.Left);
            var test = comparison.Update(left ?? comparison.Left, comparison.Conversion, right ?? comparison.Right);
            var guard = NavigationExpansion.Binding.CompensateAbsent(negate ? Expression.Not(test) : test, TypeFacts.UnwrapConvert(bound));
            return Visit(guard);
        }

        private static bool RequiresBox(Expression operand)
        {
            var target = TypeFacts.UnwrapConvert(operand);
            return target is MethodCallExpression { Object.Type: var type }
                && (typeof(CommonFunctions).IsAssignableFrom(type) || typeof(QueryCommand).IsAssignableFrom(type));
        }

        private Expression Box(Expression operand)
        {
            writer.Add(RawShapeTokenKind.Node, typeof(object), (int)ExpressionType.Convert);
            writer.WriteOperator(null, false, false, false);
            return Expression.Convert(Visit(operand), typeof(object));
        }

        protected override Expression VisitUnary(UnaryExpression node)
        {
            Mark(node);
            if (_navigation is not null && node.NodeType == ExpressionType.Not
                && node.Operand is BinaryExpression { NodeType: ExpressionType.Equal } comparison
                && Compensate(comparison, negate: true) is { } guarded)
                return guarded;
            var convert = node.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked;
            if (_normalize && convert && node.Operand is MethodCallExpression { Object.Type: var type } call
                && typeof(QueryCommand).IsAssignableFrom(type) && Normalizer.LowerCall(call) is { } lowered)
            {
                writer.ObservePlanNode(call);
                if (lowered is LambdaExpression query && query.Body.Type.IsAssignableTo(typeof(QueryCommand)))
                    return Emit(lowered);
                return Emit(node.Update(lowered));
            }
            Header(node);
            writer.WriteOperator(node.Method, node.IsLifted, node.IsLiftedToNull, false);
            var compensate = _normalize && convert && _inMemory && Nullable.GetUnderlyingType(node.Type) is not null;
            if (compensate)
                Normalizer.EnterCompensation();
            var lifted = _projection && node.NodeType == ExpressionType.Convert && Nullable.GetUnderlyingType(node.Type) is not null;
            if (lifted)
                _nullableDepth++;
            var operand = Operand(node.Operand, node.NodeType == ExpressionType.Not);
            if (lifted)
                _nullableDepth--;
            if (_projection && convert && node.Type == typeof(int)
                && CorrelatedQueryExpressionVisitor.TryGetWideCountCommand(operand, _command!, out _))
                _wideCount = true;
            if (compensate)
                Normalizer.ExitCompensation();
            if (convert && operand is LambdaExpression lambda && lambda.Body.Type.IsAssignableTo(typeof(QueryCommand)))
                return operand;
            return node.Update(operand);
        }

        protected override Expression VisitMember(MemberExpression node)
        {
            if (_normalize && _outerNavigation?.BindScalar(node) is { } outerMember)
            {
                MarkPath(node);
                return EmitOuterMarker(OuterReference.Create(_command!.OuterRegistry ?? _command, outerMember));
            }
            if (_navigation?.BindMember(node) is { } bound && bound != node)
            {
                MarkPath(node);
                if (bound is MemberExpression count && _normalize && Normalizer.LowerMember(count) is { } terminal)
                    return Emit(terminal);
                return Emit(bound);
            }
            // #535 cycle2 n=3 fused outer rewriting: a direct member of the applied source's outer
            // parameter becomes an outer-reference marker registered on the root registry, here
            // during the child's single lowering read (instead of the eliminated construction walk).
            if (_normalize && _appliedOuterParameters is not null
                && node.Expression is ParameterExpression outerParam
                && ContainsAppliedOuter(outerParam))
            {
                Mark(node);
                Mark(outerParam);
                var registry = _command!.OuterRegistry ?? _command;
                if (registry is QueryCommand rootCommand && rootCommand.TryGetApplyLeftSlotCount(outerParam, out var leftSlots))
                {
                    var slot = ProjectionAliasCache.GetMemberPosition(node.Member) + 1;
                    if (slot < 1 || slot > leftSlots)
                    {
                        throw new InvalidOperationException(
                            $"The correlated CROSS/OUTER APPLY source references slot {slot} of its left row, but only {leftSlots} preceding source(s) (the FROM source plus earlier joins) are in scope. The applied source and later joins cannot be referenced.");
                    }

                    return EmitOuterMarker(OuterReference.Create(rootCommand.AddBoundOuterReference(node, outerParam, slot), node.Type));
                }

                return EmitOuterMarker(OuterReference.Create(registry, node));
            }

            if (_normalize && (_inMemory || node.Member.Name == "Count")
                && Normalizer.LowerMember(node) is { } replacement)
            {
                Mark(node);
                return Emit(replacement);
            }

            if (_sortSourceParam is not null && ReferenceEquals(node.Expression, _sortSourceParam) && _sortSelectList is not null)
            {
                Mark(node);
                for (var i = 0; i < _sortSelectList.Length; i++)
                {
                    var item = _sortSelectList[i];
                    if (string.Equals(item.PropertyName, node.Member.Name, StringComparison.Ordinal) && item.Expression is not null)
                    {
                        Mark(_sortSourceParam);
                        writer.Replay(writer._projectionSlices![item]);
                        return item.Expression is LambdaExpression projection ? projection.Body : item.Expression;
                    }
                }

                throw new QueryPreparationException($"The ORDER BY member '{node.Member.Name}' is not part of the projection.");
            }

            Mark(node);
            if (node.Expression is ConstantExpression or null)
            {
                if (node.Expression is not null)
                    Mark(node.Expression);
                return Emit(node);
            }
            Header(node);
            writer.AddSymbolOrNull(node.Member);
            var chained = node.Expression is MemberExpression;
            if (chained)
                writer._chain.Add(node);
            try
            {
                var owner = Operand(node.Expression, false);
                if (_projection && _nullableDepth == 0 && _unliftedMember is null
                    && owner is ParameterExpression parameter && node.Type.IsValueType && Nullable.GetUnderlyingType(node.Type) is null
                    && _command!.NavigationPaths?.TryGetValue(parameter, out var path) == true)
                    _unliftedMember = (path, node.Member.Name);
                return node.Update(owner);
            }
            finally
            {
                if (chained)
                    writer._chain.RemoveAt(writer._chain.Count - 1);
            }
        }

        protected override Expression VisitIndex(IndexExpression node)
        {
            Mark(node);
            Header(node);
            var valueSite = writer.ObserveValueNode(node);
            writer.AddSymbolOrNull(node.Indexer);
            var receiver = Visit(node.Object);
            if (receiver is null)
                writer.AddNull();
            var arguments = (IArgumentProvider)node;
            writer.AddCount(arguments.ArgumentCount);
            Expression[]? changed = null;
            for (var i = 0; i < arguments.ArgumentCount; i++)
            {
                var argument = arguments.GetArgument(i);
                var next = Visit(argument);
                if (argument != next)
                    (changed ??= node.Arguments.ToArray())[i] = next;
            }
            var updatedIndex = changed is null ? node.Update(receiver!, node.Arguments) : node.Update(receiver!, changed);
            writer.CompleteValueNode(valueSite, updatedIndex);
            return updatedIndex;
        }

        protected override Expression VisitConditional(ConditionalExpression node)
        {
            Mark(node);
            Header(node);
            return node.Update(Visit(node.Test), VisitCaseBranch(node.IfTrue)!, VisitCaseBranch(node.IfFalse)!);
        }

        private Expression? VisitCaseBranch(Expression? node)
        {
            var instruction = writer.ComputedInstructionIndex + 1;
            var updated = Visit(node);
            if (writer.BuildingAnalysis)
                writer.RecordConvertedBranch(instruction, updated);
            return updated;
        }

        protected override Expression VisitNew(NewExpression node)
        {
            Mark(node);
            Header(node);
            var computed = writer.ComputedInstructionIndex;
            writer.AddSymbolOrNull(node.Constructor);
            writer.AddCount(node.Arguments.Count);
            var result = base.VisitNew(node);
            if (_deferredProjection is not null && _projection)
                FusedCheckNew(node);
            Complete &= writer.WriteMemberList(node.Members);
            writer.RecordComputedSource(computed, result);
            return result;
        }

        protected override Expression VisitNewArray(NewArrayExpression node)
        {
            Mark(node);
            Header(node);
            writer.AddCount(node.Expressions.Count);
            return base.VisitNewArray(node);
        }

        protected override Expression VisitListInit(ListInitExpression node)
        {
            Mark(node);
            Header(node);
            var constructor = (NewExpression)Visit(node.NewExpression)!;
            writer.AddCount(node.Initializers.Count);
            return node.Update(constructor, Visit(node.Initializers, VisitElementInit));
        }

        protected override ElementInit VisitElementInit(ElementInit node)
        {
            writer.AddSymbolOrNull(node.AddMethod);
            writer.AddCount(node.Arguments.Count);
            return base.VisitElementInit(node);
        }

        protected override Expression VisitMemberInit(MemberInitExpression node)
        {
            Mark(node);
            Header(node);
            var constructor = (NewExpression)Visit(node.NewExpression)!;
            writer.AddCount(node.Bindings.Count);
            var result = node.Update(constructor, Visit(node.Bindings, VisitMemberBinding));
            if (_deferredProjection is not null && _projection)
                FusedCheckMemberInit(node);
            return result;
        }

        // #535 cycle2 n=2 fused recognizer: runs only for an applied child's deferred projection,
        // post-order at each New/MemberInit the lowering itself visits. Candidate admission inspects
        // the already-visited argument (type, member chain links, adapter spine links) and metadata —
        // no recognizer traversal, no additional expression walk beyond this main visit.
        private void FusedCheckNew(NewExpression node)
        {
            var isRoot = ReferenceEquals(node, _deferredProjection!.Body);
            var parameters = node.Constructor?.GetParameters();
            for (var i = 0; i < node.Arguments.Count; i++)
            {
                var destType = parameters is not null && i < parameters.Length
                    ? parameters[i].ParameterType
                    : node.Arguments[i].Type;
                FusedCheckCandidate(node.Arguments[i], null, destType, isRoot);
            }
        }

        private void FusedCheckMemberInit(MemberInitExpression node)
        {
            var isRoot = ReferenceEquals(node, _deferredProjection!.Body);
            foreach (var binding in node.Bindings)
            {
                if (binding is not MemberAssignment assignment)
                    continue;

                var destType = assignment.Member switch
                {
                    System.Reflection.PropertyInfo property => property.PropertyType,
                    System.Reflection.FieldInfo field => field.FieldType,
                    _ => throw new NotSupportedException(
                        $"The projection binds the collection slot to '{assignment.Member.Name}', which is neither a property nor a field."),
                };
                FusedCheckCandidate(assignment.Expression, assignment.Member, destType, isRoot);
            }
        }

        private RelationshipKind? FusedRelationshipKindOf(System.Reflection.PropertyInfo property)
            => MetadataEagerLoadResolver.DeclaredRelationshipKind(
                _command!.DataContext!,
                property.DeclaringType ?? _deferredEntityType!,
                property);

        private bool FusedRootedNavigation(MemberExpression member, out System.Reflection.PropertyInfo? navigationProperty)
        {
            navigationProperty = null;
            Expression? innermost = member;
            System.Reflection.PropertyInfo? firstProperty = null;
            while (innermost is MemberExpression current)
            {
                if (current.Member is System.Reflection.PropertyInfo property)
                    firstProperty = property;
                innermost = current.Expression;
            }

            if (!ReferenceEquals(innermost, _deferredParam) || firstProperty is null)
                return false;

            navigationProperty = firstProperty;
            return true;
        }

        private void FusedCheckCandidate(Expression expression, System.Reflection.MemberInfo? destMember, Type destType, bool isRoot)
        {
            if (expression is MemberExpression member
                && FusedRootedNavigation(member, out var navigationProperty)
                && navigationProperty is not null
                && ReferenceEquals(member.Member, navigationProperty)
                && ReferenceEquals(member.Expression, _deferredParam)
                && FusedRelationshipKindOf(navigationProperty) is { } kind)
            {
                if (kind is RelationshipKind.OneToMany or RelationshipKind.ManyToMany
                    && CollectionSlotRecognizer.TryGetCollectionElement(expression.Type, out var elementType))
                {
                    AdmitFusedSlot(member, destMember, elementType, destType, isReference: false, isRoot);
                    return;
                }

                if (kind is RelationshipKind.ManyToOne or RelationshipKind.OneToOne)
                {
                    AdmitFusedSlot(member, destMember, member.Type, destType, isReference: true, isRoot);
                    return;
                }
            }

            if (!CollectionSlotRecognizer.TryGetCollectionElement(expression.Type, out var collectionElement))
                return;

            if (expression is MethodCallExpression call && TryGetFusedAdapterNavigation(call, out var adapterNav, out var adapterProperty, out var adapterElement))
            {
                if (FusedRelationshipKindOf(adapterProperty!) is RelationshipKind.OneToMany or RelationshipKind.ManyToMany)
                {
                    AdmitFusedSlot(adapterNav!, destMember, adapterElement, destType, isReference: false, isRoot);
                    return;
                }
            }

            if (FusedContainsRootedNavigation(expression))
            {
                throw new NotSupportedException(
                    $"The collection projection slot '{CollectionSlotRecognizer.Describe(destMember)}' is expressed as '{expression}', which is not a "
                    + "supported collection slot: declare it as a direct navigation member or as a navigation adapter "
                    + "(nav.AsEntityBuilder<T>() ... .ToList()/.ToArray()).");
            }

            _ = collectionElement;
        }

        private void AdmitFusedSlot(
            MemberExpression navigation,
            System.Reflection.MemberInfo? destMember,
            Type elementType,
            Type destType,
            bool isReference,
            bool isRoot)
        {
            if (!isRoot)
            {
                throw new NotSupportedException(
                    "The projection carries a collection slot inside an inline child projection: a nested slot must be "
                    + "declared inside an adapter Select(...) over the navigation element, so that it is rooted at the "
                    + "child entity. Project the child shape without a collection slot.");
            }

            if (_deferredGroupingComposed)
            {
                throw new NotSupportedException(
                    "A collection-valued projection slot cannot be combined with grouping: SelectGroup (or an explicit "
                    + "GroupBy) aggregates one row per key, so a per-parent collection has no owner. Project the parent "
                    + "entities first and group a scalar projection.");
            }

            var provider = _command!.DataContext!;
            if (!provider.NeedMapping)
            {
                throw new NotSupportedException(
                    "A collection-valued projection slot requires a SQL provider: the in-memory provider has no "
                    + "eager-loading mapping, so the per-parent collections cannot be materialized without silently "
                    + "falling back to a client-side join.");
            }

            if (!isReference && !CollectionSlotShapes.IsSupported(destType, elementType))
                throw CollectionSlotRecognizer.UnsupportedShape(CollectionSlotRecognizer.Describe(navigation.Member), destType);

            var descriptor = new CollectionSlotDescriptor
            {
                Member = destMember,
                IsReference = isReference,
                ParentType = _deferredEntityType!,
                SlotType = destType,
                ElementType = elementType,
                Navigation = navigation,
                Root = _deferredParam!,
                ChildType = elementType,
                Path = CollectionSlotRecognizer.Describe(navigation.Member),
            };
            CollectionSlotBinder.ValidateDeferredSlot(provider, descriptor);
        }

        private bool TryGetFusedAdapterNavigation(
            MethodCallExpression expression,
            out MemberExpression? navigation,
            out System.Reflection.PropertyInfo? navigationProperty,
            out Type elementType)
        {
            navigation = null;
            navigationProperty = null;
            elementType = null!;
            var method = expression.Method;
            var terminal = (method.DeclaringType == typeof(EntityBuilderExtensions) && method.Name is "ToList" or "ToArray" && expression.Arguments.Count == 1)
                || (expression.Object is not null && method.DeclaringType is { IsGenericType: true } declaring
                    && declaring.GetGenericTypeDefinition() == typeof(QueryCommand<>) && method.Name is "ToList" or "ToArray" && expression.Arguments.Count == 0);
            if (!terminal)
                return false;

            Expression? current = expression.Object ?? expression.Arguments[0];
            Type? selectResult = null;
            while (current is MethodCallExpression call)
            {
                if (call.Method.DeclaringType == typeof(EntityBuilderExtensions) && call.Method.Name == "AsEntityBuilder")
                {
                    if (call.Arguments[0] is not MemberExpression nav || nav.Member is not System.Reflection.PropertyInfo prop)
                        return false;

                    if (!FusedRootedNavigation(nav, out navigationProperty) || navigationProperty is null)
                        return false;

                    navigation = nav;
                    elementType = selectResult
                        ?? (CollectionSlotRecognizer.TryGetCollectionElement(nav.Type, out var navElement) ? navElement : nav.Type);
                    return true;
                }

                if (!IsFusedEntityBuilderMethod(call.Method))
                    throw CollectionSlotRecognizer.UnsupportedAdapterMethod(call.Method.Name);

                if (call.Method.Name == "Select")
                {
                    var arg = call.Arguments[0];
                    var lambda = arg is UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression quoted }
                        ? quoted
                        : arg as LambdaExpression;
                    selectResult = lambda?.ReturnType;
                }
                else if (call.Method.Name is not ("Where" or "OrderBy" or "OrderByDescending" or "ThenBy" or "ThenByDescending" or "Limit"))
                {
                    throw CollectionSlotRecognizer.UnsupportedAdapterMethod(call.Method.Name);
                }

                current = call.Object ?? call.Arguments[0];
            }

            return false;
        }

        private static bool IsFusedEntityBuilderMethod(System.Reflection.MethodInfo method)
            => method.DeclaringType is { IsGenericType: true } declaring
                && declaring.GetGenericTypeDefinition() == typeof(EntityBuilder<>);

        private bool FusedContainsRootedNavigation(Expression expression)
        {
            if (expression is MemberExpression member)
                return FusedRootedNavigation(member, out var property)
                    && property is not null
                    && FusedRelationshipKindOf(property) is not null;

            if (expression is MethodCallExpression call)
            {
                if (call.Object is MemberExpression objectMember && FusedContainsRootedNavigation(objectMember))
                    return true;

                foreach (var argument in call.Arguments)
                {
                    if (argument is MemberExpression argumentMember && FusedContainsRootedNavigation(argumentMember))
                        return true;
                }
            }

            return false;
        }

        protected override MemberBinding VisitMemberBinding(MemberBinding node)
        {
            writer.AddEnum(node.BindingType);
            writer.AddSymbolOrNull(node.Member);
            if (node is MemberListBinding list)
                writer.AddCount(list.Initializers.Count);
            else if (node is MemberMemberBinding nested)
                writer.AddCount(nested.Bindings.Count);
            return base.VisitMemberBinding(node);
        }

        protected override Expression VisitInvocation(InvocationExpression node)
        {
            Mark(node);
            Header(node);
            var target = Visit(node.Expression)!;
            var arguments = (IArgumentProvider)node;
            writer.AddCount(arguments.ArgumentCount);
            Expression[]? changed = null;
            for (var i = 0; i < arguments.ArgumentCount; i++)
            {
                var argument = arguments.GetArgument(i);
                var next = Visit(argument);
                if (argument != next)
                    (changed ??= node.Arguments.ToArray())[i] = next;
            }
            return changed is null ? node.Update(target, node.Arguments) : node.Update(target, changed);
        }

        protected override Expression VisitTypeBinary(TypeBinaryExpression node)
        {
            Mark(node);
            Header(node);
            writer.AddType(node.TypeOperand);
            return base.VisitTypeBinary(node);
        }

        protected override Expression VisitBlock(BlockExpression node)
        {
            Mark(node);
            Header(node);
            writer.AddCount(node.Variables.Count);
            foreach (var variable in node.Variables)
                MarkAndVisit(variable);
            writer.AddCount(node.Expressions.Count);
            return node.Update(node.Variables, Visit(node.Expressions));
        }

        private Expression? Optional(Expression? node)
        {
            if (node is null)
                writer.AddNull();
            return node is null ? null : Visit(node);
        }

        protected override Expression VisitGoto(GotoExpression node)
        {
            Mark(node);
            Header(node);
            writer.AddEnum(node.Kind);
            writer.AddReference(node.Target);
            return node.Update(node.Target, Optional(node.Value));
        }

        protected override Expression VisitLabel(LabelExpression node)
        {
            Mark(node);
            Header(node);
            writer.AddReference(node.Target);
            return node.Update(node.Target, Optional(node.DefaultValue));
        }

        protected override Expression VisitLoop(LoopExpression node)
        {
            Mark(node);
            Header(node);
            writer.AddReference(node.BreakLabel);
            writer.AddReference(node.ContinueLabel);
            return node.Update(node.BreakLabel, node.ContinueLabel, Visit(node.Body));
        }

        protected override Expression VisitSwitch(SwitchExpression node)
        {
            Mark(node);
            Header(node);
            writer.AddSymbolOrNull(node.Comparison);
            var value = Visit(node.SwitchValue)!;
            var fallbackIndex = writer.ComputedInstructionIndex + 1;
            var fallback = Optional(node.DefaultBody);
            if (writer.BuildingAnalysis)
                writer.RecordConvertedBranch(fallbackIndex, fallback);
            writer.AddCount(node.Cases.Count);
            return node.Update(value, Visit(node.Cases, VisitSwitchCase), fallback);
        }

        protected override SwitchCase VisitSwitchCase(SwitchCase node)
        {
            var body = VisitCaseBranch(node.Body)!;
            writer.AddCount(node.TestValues.Count);
            return node.Update(Visit(node.TestValues), body);
        }

        protected override Expression VisitTry(TryExpression node)
        {
            Mark(node);
            Header(node);
            var body = Visit(node.Body)!;
            var fault = Optional(node.Fault);
            var cleanup = Optional(node.Finally);
            writer.AddCount(node.Handlers.Count);
            return node.Update(body, Visit(node.Handlers, VisitCatchBlock), cleanup, fault);
        }

        protected override CatchBlock VisitCatchBlock(CatchBlock node)
        {
            var body = Visit(node.Body)!;
            Optional(node.Variable);
            var filter = Optional(node.Filter);
            writer.AddType(node.Test);
            return node.Update(node.Variable, filter, body);
        }

        protected override Expression VisitConstant(ConstantExpression node)
        {
            Mark(node);
            return Emit(node);
        }

        protected override Expression VisitDefault(DefaultExpression node)
        {
            Mark(node);
            return Emit(node);
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            Mark(node);
            return Emit(node);
        }

        protected override Expression VisitRuntimeVariables(RuntimeVariablesExpression node)
        {
            Mark(node);
            return Emit(node);
        }

        protected override Expression VisitExtension(Expression node)
        {
            Mark(node);
            return node.CanReduce ? Visit(node.ReduceAndCheck()) : Emit(node);
        }

        protected override Expression VisitDynamic(DynamicExpression node)
        {
            Mark(node);
            Complete = false;
            return base.VisitDynamic(node);
        }

        protected override Expression VisitDebugInfo(DebugInfoExpression node)
        {
            Mark(node);
            return Emit(node);
        }
    }
}
