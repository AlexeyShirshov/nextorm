using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// Preparation output owned by the live command. The structural stream and slot descriptors can
/// be shared; the receivers must never be published, even when a stored key is reused by reference.
/// </summary>
internal sealed class QueryAnalysis
{
    internal readonly struct Builder : IDisposable
    {
        internal ShapeTokenWriter Writer { get; }
        public Builder() => Writer = ShapeTokenWriter.RentAnalysis();
        public void Dispose() => Writer.ReturnAnalysis();
    }

    private readonly struct OptionsSnapshot(QueryCommand command)
    {
        private readonly Type? _entityType = command.EntityType;
        private readonly Type? _routeEntityType = command.RouteEntityType;
        private readonly MappingVariant _mappingVariant = command.MappingVariant;
        private readonly bool _groupByWithTotals = command.GroupByWithTotals;
        private readonly bool _defaultOnEmpty = command.DefaultOnEmpty;
        private readonly bool _singleScalar = command.SingleScalar;
        private readonly bool _documentMode = command.DocumentMode;
        private readonly bool _final = command.Final;
        private readonly double? _sampleRatio = command.SampleRatio;
        private readonly double _sampleOffset = command.SampleOffset;
        private readonly IReadOnlyList<KeyValuePair<string, string>>? _settings = command.Settings;
        private readonly TableSampleClause? _tableSample = command.TableSample;
        private readonly TemporalClause? _temporal = command.Temporal;
        private readonly LockClause? _rowLock = command.RowLock;
        private readonly GroupingType _groupingType = command.GroupingType;
        private readonly IReadOnlyList<int[]>? _groupingSets = command.GroupingSets;
        private readonly IReadOnlyList<string>? _tableHints = command.TableHints;
        private readonly IReadOnlyList<string>? _indexHints = command.IndexHints;
        private readonly IndexHintKind _indexHintKind = command.IndexHintKind;
        private readonly IReadOnlyList<string>? _tablesInScopeHints = command.TablesInScopeHints;
        private readonly ForJsonClause? _forJsonClause = command.ForJsonClause;
        private readonly ForXmlClause? _forXmlClause = command.ForXmlClause;
        private readonly IReadOnlyList<string>? _hints = command.Hints;
        private readonly string? _tag = command.Tag;
        private readonly bool? _quoteIdentifiers = command.QuoteIdentifiers;
        private readonly INamingConvention? _namingConvention = command.NamingConvention;
        private readonly KeywordCase? _keywordCase = command.KeywordCase;
        private readonly int? _commandTimeout = command.CommandTimeout;
        private readonly bool _resolvedQuoteIdentifiers = command.ResolvedQuoteIdentifiers;
        private readonly INamingConvention? _resolvedNamingConvention = command.ResolvedNamingConvention;
        private readonly KeywordCase _resolvedKeywordCase = command.ResolvedKeywordCase;
        private readonly int? _resolvedCommandTimeout = command.ResolvedCommandTimeout;
        private readonly EagerLoadMode _resolvedEagerLoadMode = command.ResolvedEagerLoadMode;
        private readonly EagerLoadMode? _eagerLoadMode = command.EagerLoadMode;
        private readonly EagerLoadShape _eagerLoadShape = command.EagerLoadShape;
        private readonly CollectionSlotShape _collectionSlotShape = command.CollectionSlotShape;
        private readonly int _inValuesShapeHash = command.InValuesShapeHash;
        private readonly int _preWhereShapeHash = command.PreWhereShapeHash;
        private readonly IReadOnlyList<QueryCommand>? _referencedQueries = command.ReferencedQueries;
        private readonly IReadOnlyList<Expression>? _outerReferences = command.OuterReferences;

        internal bool Matches(QueryCommand command)
            => _entityType == command.EntityType
                && _routeEntityType == command.RouteEntityType
                && _mappingVariant == command.MappingVariant
                && _groupByWithTotals == command.GroupByWithTotals
                && _defaultOnEmpty == command.DefaultOnEmpty
                && _singleScalar == command.SingleScalar
                && _documentMode == command.DocumentMode
                && _final == command.Final
                && _sampleRatio == command.SampleRatio
                && _sampleOffset == command.SampleOffset
                && ReferenceEquals(_settings, command.Settings)
                && ReferenceEquals(_tableSample, command.TableSample)
                && ReferenceEquals(_temporal, command.Temporal)
                && ReferenceEquals(_rowLock, command.RowLock)
                && _groupingType == command.GroupingType
                && ReferenceEquals(_groupingSets, command.GroupingSets)
                && ReferenceEquals(_tableHints, command.TableHints)
                && ReferenceEquals(_indexHints, command.IndexHints)
                && _indexHintKind == command.IndexHintKind
                && ReferenceEquals(_tablesInScopeHints, command.TablesInScopeHints)
                && Equals(_forJsonClause, command.ForJsonClause)
                && Equals(_forXmlClause, command.ForXmlClause)
                && ReferenceEquals(_hints, command.Hints)
                && string.Equals(_tag, command.Tag, StringComparison.Ordinal)
                && _quoteIdentifiers == command.QuoteIdentifiers
                && ReferenceEquals(_namingConvention, command.NamingConvention)
                && _keywordCase == command.KeywordCase
                && _commandTimeout == command.CommandTimeout
                && _resolvedQuoteIdentifiers == command.ResolvedQuoteIdentifiers
                && ReferenceEquals(_resolvedNamingConvention, command.ResolvedNamingConvention)
                && _resolvedKeywordCase == command.ResolvedKeywordCase
                && _resolvedCommandTimeout == command.ResolvedCommandTimeout
                && _resolvedEagerLoadMode == command.ResolvedEagerLoadMode
                && _eagerLoadMode == command.EagerLoadMode
                && _eagerLoadShape.Equals(command.EagerLoadShape)
                && _collectionSlotShape.Equals(command.CollectionSlotShape)
                && _inValuesShapeHash == command.InValuesShapeHash
                && _preWhereShapeHash == command.PreWhereShapeHash
                && ReferenceEquals(_referencedQueries, command.ReferencedQueries)
                && ReferenceEquals(_outerReferences, command.OuterReferences);
    }

    internal readonly QueryIrCommand Roots;
    internal PackedShapeTokens? Shape { get; }
    internal PackedShapeTokens? Body { get; }

    /// <summary>
    /// The self-contained preparation result (issue #542 RES): packed IR, structural fingerprint and
    /// slot descriptors captured from this analysis at preparation time. Post-preparation routes on
    /// the (а) paths source IR, hash and slots from here instead of SlotSources or command fields.
    /// </summary>
    internal PreparationResult Result { get; }
    internal int BodySlots { get; }
    /// <summary>
    /// Whether a tuple-valued <c>IN</c>/<c>Contains</c> appears outside this command's keyed
    /// WHERE/PREWHERE predicate (including folded children and conservatively-unknown
    /// non-emitted edges), recorded during emission. The preparer materialises it onto the
    /// command's <c>HasUnkeyedTupleInValues</c> field; a parent folds it in via
    /// <c>ShapeTokenWriter.ObserveChildAnalysis</c>.
    /// </summary>
    internal bool HasUnkeyedTupleInValues { get; }
    /// <summary>
    /// Whether SQL or its validation depends on an invocation value absent from this
    /// command's plan key, with this command as root (its own keyed-predicate scalar value
    /// lists are shape-keyed there and excluded), recorded during emission.
    /// </summary>
    internal bool HasUnkeyedSqlShape { get; }
    /// <summary>
    /// Whether a scalar value list was observed inside this command's keyed predicate. It
    /// does not set <see cref="HasUnkeyedSqlShape"/> for this command as root, but it does
    /// set a parent command's flag when this command is folded in as a descendant.
    /// </summary>
    internal bool HasScalarInValuesInKeyedPredicate { get; }
    /// <summary>The SQL-shape flag with descendant semantics: <see cref="HasUnkeyedSqlShape"/> plus the keyed-predicate scalar fact.</summary>
    internal bool HasDescendantUnkeyedSqlShape => HasUnkeyedSqlShape || HasScalarInValuesInKeyedPredicate;
    internal ShapeCapture[] Captures { get; }
    internal object?[] Handles { get; }
    internal MemberExpression[] SlotSources { get; }
    private readonly ShapeTokenWriter.ExpressionRoot[] _expressions;

    // The command whose preparation built this analysis. Carried as analysis context (issue
    // #549) so the compiler never needs a QueryProvider-as-QueryCommand cast for emission
    // inputs; diagnostics and slot-source evaluation read execution context from here.
    internal QueryCommand CommandRef { get; }

    // Role-resolved root cursors (issue #549): computed once at preparation by matching the
    // clause expressions of Roots against the registered expression roots, so compilation
    // positions itself by cursor index/role without authored-expression keys.
    internal PackedShapeTokens.Cursor? WhereCursor { get; private set; }
    internal PackedShapeTokens.Cursor? PreWhereCursor { get; private set; }
    internal PackedShapeTokens.Cursor? TopKCursor { get; private set; }
    internal PackedShapeTokens.Cursor? XmlNodesCursor { get; private set; }
    internal PackedShapeTokens.Cursor?[] SortingCursors { get; private set; } = [];
    internal PackedShapeTokens.Cursor?[] ArrayJoinCursors { get; private set; } = [];
    internal PackedShapeTokens.Cursor?[] TableFunctionArgCursors { get; private set; } = [];
    // Joined table-function argument cursors aligned by Roots.Joins index (issue #583):
    // a null entry marks a non-table-function join; otherwise the entry holds that
    // join source's per-argument cursors, so a joined argument never resolves to the
    // root source's cursor at the same position.
    internal PackedShapeTokens.Cursor?[]?[] JoinedTableFunctionArgCursors { get; private set; } = [];
    internal PackedShapeTokens.Cursor?[] JoinConditionCursors { get; private set; } = [];
    internal PackedShapeTokens.Cursor? PivotAggregateCursor { get; private set; }
    internal PackedShapeTokens.Cursor? PivotForCursor { get; private set; }
    internal PackedShapeTokens.Cursor?[] GroupingKeyCursors { get; private set; } = [];
    internal PackedShapeTokens.Cursor? HavingCursor { get; private set; }
    private readonly Dictionary<int, ParameterSource>? _computedSources;
    internal Dictionary<int, int[]> ComputedBindingSlots { get; } = [];
    private readonly Dictionary<int, ParameterSource>? _convertedBranchSources;
    private readonly Dictionary<int, LambdaParameterInfo[]>? _lambdaDeclarations;
    private readonly Dictionary<int, int>? _lambdaReferences;

    // #559 B-02 round 5: memoized placeholder layout (stamp + occurrence groups + slot
    // values read for grouping), computed once per analysis and shared by the plan key,
    // the store probe filter and the binder occurrence map. Null until first demanded.
    internal (int Stamp, int[] Groups, object?[] Values, bool[] HasValue)? LayoutCache;

    // #559 B-02 round 11: slot values already evaluated by the renderer for this
    // analysis (CapturedValueCache.ReadSlot), so layout grouping/stamp never re-reads a
    // getter the render already evaluated in this preparation.
    internal Dictionary<int, object?>? SlotReadValues;

    internal ParameterSource? FindComputedSource(int instruction)
        => _computedSources?.GetValueOrDefault(instruction);

    internal ParameterSource? FindConvertedBranchSource(int instruction)
        => _convertedBranchSources?.GetValueOrDefault(instruction);

    internal LambdaParameterInfo[]? FindLambdaParameters(int instruction)
        => _lambdaDeclarations?.GetValueOrDefault(instruction);

    internal int? FindLambdaParameterId(int instruction)
        => _lambdaReferences is { } references && references.TryGetValue(instruction, out var id) ? id : null;
    // Every command reachable from this one through command-graph edges (source/join subqueries and
    // projection shapes, the set-operation operand, CTE bodies and registered referenced queries),
    // paired with the analysis that command's slot held when this analysis folded its stream in.
    // Null for a leaf. Comparing these references detects a nested re-preparation (or invalidation)
    // that the parent's own root references cannot see, because the nested command object is unchanged.
    private readonly (QueryCommand Command, QueryAnalysis Analysis)[]? _children;
    private readonly OptionsSnapshot _options;

    internal (QueryCommand Command, QueryAnalysis Analysis)[]? Children => _children;

    internal bool TryGetExpression(Expression source, out PackedShapeTokens.Cursor cursor)
    {
        foreach (ref readonly var root in _expressions.AsSpan())
        {
            if (ReferenceEquals(root.Source, source))
            {
                cursor = root.Start;
                return true;
            }
        }
        cursor = default;
        return false;
    }

    private PackedShapeTokens.Cursor? CursorOf(Expression? source)
    {
        if (source is null)
            return null;
        foreach (ref readonly var root in _expressions.AsSpan())
        {
            if (ReferenceEquals(root.Source, source))
                return root.Start;
        }
        return null;
    }

    internal bool TryGetSortingCursor(Expression sorting, out PackedShapeTokens.Cursor cursor)
    {
        if (Roots.Sorting is { } items)
        {
            for (var i = 0; i < items.Length; i++)
            {
                if (ReferenceEquals(items[i].PreparedExpression, sorting) && i < SortingCursors.Length && SortingCursors[i] is { } found)
                {
                    cursor = found;
                    return true;
                }
            }
        }
        return TryGetExpression(sorting, out cursor);
    }

    internal bool TryGetArrayJoinCursor(Expression expression, out PackedShapeTokens.Cursor cursor)
    {
        if (Roots.ArrayJoinExpressions is { } items)
        {
            for (var i = 0; i < items.Count; i++)
            {
                if (ReferenceEquals(items[i], expression) && i < ArrayJoinCursors.Length && ArrayJoinCursors[i] is { } found)
                {
                    cursor = found;
                    return true;
                }
            }
        }
        return TryGetExpression(expression, out cursor);
    }

    // Hybrid clause-cursor resolution (issue #549): role cursors precomputed at preparation
    // are authoritative; identity fallback covers clause expressions rewritten during
    // preparation (navigation expansion) whose registered root instance differs.
    internal bool TryGetWhereCursor(System.Linq.Expressions.Expression condition, out PackedShapeTokens.Cursor cursor)
    {
        if (ReferenceEquals(condition, Roots.Where) && WhereCursor is { } where)
        {
            cursor = where;
            return true;
        }
        if (ReferenceEquals(condition, Roots.PreWhere) && PreWhereCursor is { } preWhere)
        {
            cursor = preWhere;
            return true;
        }
        return TryGetExpression(condition, out cursor);
    }

    internal bool TryGetJoinConditionCursor(System.Linq.Expressions.Expression conditionBody, out PackedShapeTokens.Cursor cursor)
    {
        if (Roots.Joins is { } joins)
        {
            for (var i = 0; i < joins.Length; i++)
            {
                if (ReferenceEquals(joins[i].JoinCondition?.Body, conditionBody)
                    && i < JoinConditionCursors.Length && JoinConditionCursors[i] is { } found)
                {
                    cursor = found;
                    return true;
                }
            }
        }
        return TryGetExpression(conditionBody, out cursor);
    }

    // Owner-bound table-function argument resolution (issue #583): the cursor for an
    // argument must belong to the source that owns that argument. The root source and
    // each joined source are matched by owner identity first; the argument-identity
    // fallback covers a cloned source wrapper whose argument instances carry over, and
    // the registered-root fallback follows the sorting/array-join resolvers above. A
    // positional lookup into the root array alone would silently emit the root
    // argument's cursor for a joined source whose argument happens to share its index.
    internal bool TryGetTableFunctionArgCursor(
        FromExpression from,
        int index,
        System.Linq.Expressions.Expression argument,
        out PackedShapeTokens.Cursor cursor)
    {
        if (ReferenceEquals(from, Roots.From)
            && (uint)index < (uint)TableFunctionArgCursors.Length
            && Roots.From?.TableFunction?.Arguments is { } rootArguments
            && (uint)index < (uint)rootArguments.Count
            && ReferenceEquals(rootArguments[index], argument)
            && TableFunctionArgCursors[index] is { } rootCursor)
        {
            cursor = rootCursor;
            return true;
        }

        if (Roots.Joins is { } joins)
        {
            for (var j = 0; j < joins.Length; j++)
            {
                if (!ReferenceEquals(from, joins[j].From)
                    || !(j < JoinedTableFunctionArgCursors.Length && JoinedTableFunctionArgCursors[j] is { } joinedCursors)
                    || !(joins[j].From.TableFunction?.Arguments is { } joinedArguments)
                    || (uint)index >= (uint)joinedArguments.Count
                    || !ReferenceEquals(joinedArguments[index], argument)
                    || !(index < joinedCursors.Length && joinedCursors[index] is { } joinedCursor))
                    continue;
                cursor = joinedCursor;
                return true;
            }
        }

        if (Roots.From?.TableFunction?.Arguments is { } identityRootArguments)
        {
            for (var i = 0; i < identityRootArguments.Count; i++)
            {
                if (ReferenceEquals(identityRootArguments[i], argument)
                    && i < TableFunctionArgCursors.Length
                    && TableFunctionArgCursors[i] is { } identityRootCursor)
                {
                    cursor = identityRootCursor;
                    return true;
                }
            }
        }

        if (Roots.Joins is { } identityJoins)
        {
            for (var j = 0; j < identityJoins.Length; j++)
            {
                if (!(j < JoinedTableFunctionArgCursors.Length && JoinedTableFunctionArgCursors[j] is { } identityCursors)
                    || !(identityJoins[j].From.TableFunction?.Arguments is { } identityArguments))
                    continue;
                for (var i = 0; i < identityArguments.Count; i++)
                {
                    if (ReferenceEquals(identityArguments[i], argument)
                        && i < identityCursors.Length
                        && identityCursors[i] is { } identityCursor)
                    {
                        cursor = identityCursor;
                        return true;
                    }
                }
            }
        }

        return TryGetExpression(argument, out cursor);
    }

    internal bool TryGetPivotCursor(System.Linq.Expressions.Expression expression, out PackedShapeTokens.Cursor cursor)
    {
        if (ReferenceEquals(expression, Roots.From?.Pivot?.AggregateColumn) && PivotAggregateCursor is { } aggregate)
        {
            cursor = aggregate;
            return true;
        }
        if (ReferenceEquals(expression, Roots.From?.Pivot?.ForColumn) && PivotForCursor is { } forColumn)
        {
            cursor = forColumn;
            return true;
        }
        return TryGetExpression(expression, out cursor);
    }

    private void ResolveRoleCursors()
    {
        WhereCursor = CursorOf(Roots.Where);
        PreWhereCursor = CursorOf(Roots.PreWhere);
        TopKCursor = CursorOf(Roots.From?.TableFunction?.ApproximateTopK);
        PivotAggregateCursor = CursorOf(Roots.From?.Pivot?.AggregateColumn);
        PivotForCursor = CursorOf(Roots.From?.Pivot?.ForColumn);
        XmlNodesCursor = CursorOf(Roots.From?.XmlNodes?.Operand);
        if (Roots.Sorting is { Length: > 0 } sorting)
        {
            SortingCursors = new PackedShapeTokens.Cursor?[sorting.Length];
            for (var i = 0; i < sorting.Length; i++)
                SortingCursors[i] = CursorOf(sorting[i].PreparedExpression);
        }
        if (Roots.ArrayJoinExpressions is { Count: > 0 } arrayJoins)
        {
            ArrayJoinCursors = new PackedShapeTokens.Cursor?[arrayJoins.Count];
            for (var i = 0; i < arrayJoins.Count; i++)
                ArrayJoinCursors[i] = CursorOf(arrayJoins[i]);
        }
        if (Roots.From?.TableFunction?.Arguments is { Count: > 0 } arguments)
        {
            TableFunctionArgCursors = new PackedShapeTokens.Cursor?[arguments.Count];
            for (var i = 0; i < arguments.Count; i++)
                TableFunctionArgCursors[i] = CursorOf(arguments[i]);
        }
        if (Roots.Joins is { Length: > 0 } joins)
        {
            JoinConditionCursors = new PackedShapeTokens.Cursor?[joins.Length];
            for (var i = 0; i < joins.Length; i++)
                JoinConditionCursors[i] = CursorOf(joins[i].JoinCondition);
            JoinedTableFunctionArgCursors = new PackedShapeTokens.Cursor?[]?[joins.Length];
            for (var j = 0; j < joins.Length; j++)
            {
                if (joins[j].From?.TableFunction?.Arguments is { Count: > 0 } joinedArguments)
                {
                    var cursors = new PackedShapeTokens.Cursor?[joinedArguments.Count];
                    for (var i = 0; i < joinedArguments.Count; i++)
                        cursors[i] = CursorOf(joinedArguments[i]);
                    JoinedTableFunctionArgCursors[j] = cursors;
                }
            }
        }
        if (Roots.GroupingList is { Length: > 0 } grouping)
        {
            GroupingKeyCursors = new PackedShapeTokens.Cursor?[grouping.Length];
            for (var i = 0; i < grouping.Length; i++)
                GroupingKeyCursors[i] = CursorOf(grouping[i].Expression);
        }
        HavingCursor = CursorOf(Roots.EffectiveHaving ?? Roots.PreparedHaving ?? Roots.Having);
    }

    internal bool TryGetSlot(MemberExpression node, out int slot)
    {
        for (slot = 0; slot < SlotSources.Length; slot++)
            if (ReferenceEquals(SlotSources[slot], node))
                return true;

        // RES fallback (issue #542): match by descriptor path and live receiver identity when the
        // authored slot-source node itself is not the registered instance (or sources were stripped).
        var path = BuildMemberPath(node, out var rootValue);
        if (path is not null)
        {
            var slots = Result.Slots;
            for (slot = 0; slot < slots.Length; slot++)
            {
                var descriptor = slots[slot];
                if (descriptor.IsStatic)
                    continue;

                if (slot < Handles.Length
                    && ReferenceEquals(Handles[slot], rootValue)
                    && PathsEqual(descriptor.Capture.Path, path))
                    return true;
            }
        }

        slot = 0;
        return false;
    }

    /// <summary>
    /// The closure-down member path of <paramref name="node"/> plus its root constant value, or
    /// <see langword="null"/> when the chain does not end at a constant closure root.
    /// </summary>
    private static System.Reflection.MemberInfo[]? BuildMemberPath(MemberExpression node, out object? rootValue)
    {
        rootValue = null;
        var count = 0;
        for (Expression? current = node; current is MemberExpression; current = ((MemberExpression)current).Expression)
            count++;

        var path = new System.Reflection.MemberInfo[count];
        var index = count;
        Expression? currentNode = node;
        while (currentNode is MemberExpression member)
        {
            path[--index] = member.Member;
            currentNode = member.Expression;
        }

        if (currentNode is not ConstantExpression constant)
            return null;

        rootValue = constant.Value;
        return path;
    }

    private static bool PathsEqual(System.Reflection.MemberInfo[] left, System.Reflection.MemberInfo[] right)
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

    internal static QueryAnalysis Rebuild(QueryCommand command)
    {
        QueryCommand.QueryPreparer.EnsureDependenciesPrepared(command);
        using var program = new Builder();
        var writer = program.Writer;
        var complete = QueryCommand.PreparedShape.WriteSources(writer, command.From, command.Joins, depth: 0)
            && QueryCommand.PreparedShape.WriteSelectList(writer, command.SelectList);
        if (complete)
        {
            // The command's own WHERE/PREWHERE shape is folded into the plan key, so value
            // lists there are observed in keyed-predicate scope (the fresh-preparation
            // path sets the same scope around its condition writes).
            writer.InKeyedPredicateScope = true;
            QueryCommand.QueryPreparer.ArmRebuildValueSites(writer, command);
            try
            {
                complete = writer.WriteExpressionRoot(command.PreparedCondition);
            }
            finally
            {
                QueryCommand.QueryPreparer.FinishRebuildValueSites(writer, command, where: true);
            }
            if (complete)
            {
                QueryCommand.QueryPreparer.ArmRebuildValueSites(writer, command);
                try
                {
                    complete = writer.WriteExpressionRoot(command.PreparedPreWhere);
                }
                finally
                {
                    QueryCommand.QueryPreparer.FinishRebuildValueSites(writer, command, where: false);
                }
            }
            writer.InKeyedPredicateScope = false;
        }
        complete = complete
            && QueryCommand.PreparedShape.WriteExpressionList(writer, command.ArrayJoinExpressions)
            && QueryCommand.PreparedShape.WriteSelectList(writer, command.GroupingList)
            && writer.WriteExpressionRoot(command.PreparedHaving ?? command.Having)
            && QueryCommand.PreparedShape.WriteSorting(writer, command.Sorting);
        var analysis = new QueryAnalysis(command, writer, complete);
        command.HasUnkeyedTupleInValues = analysis.HasUnkeyedTupleInValues;
        command.HasUnkeyedSqlShape = analysis.HasUnkeyedSqlShape;
        QueryIrDiagnostics.OnIrReady(command, analysis);
        return analysis;
    }

    internal QueryAnalysis(QueryCommand command, ShapeTokenWriter writer, bool complete)
    {
        CommandRef = command;
        Roots = new QueryIrCommand(command);
        _singleRow = command.SingleRow;
        _resultType = command.ResultType;
        _context = command.DataContext;
        _components = command.PreparedComponents;
        _options = new OptionsSnapshot(command);
        if (Roots.Projection is { Length: > 0 } columns)
        {
            _firstColumn = (columns[0], columns[0]?.Revision ?? 0);
            if (columns.Length > 1)
            {
                _otherColumns = new (SelectExpression?, int)[columns.Length - 1];
                for (var i = 1; i < columns.Length; i++)
                    _otherColumns[i - 1] = (columns[i], columns[i]?.Revision ?? 0);
            }
        }
        _whereShape = command.Prep?.WhereValueListShape;
        _preWhereShape = command.Prep?.PreWhereValueListShape;
        // A reference to a hoisted body has the same identity whether its WITH was
        // nested or already flat. Keep the body and its slots independently addressable.
        complete &= QueryCommand.PreparedShape.WriteOptions(writer, command, in Roots, includeCtes: false, depth: 0);
        BodySlots = writer.CaptureCount;
        if (complete && (writer.ScanFlags & RawScanFlags.OpaqueExtension) == 0)
        {
            // ToPacked resets the writer for the next stream. Keep this table
            // with Body, not with the subsequent CTE-inclusive shape.
            _computedSources = writer.ComputedSources;
            _convertedBranchSources = writer.ConvertedBranchSources;
            _lambdaDeclarations = writer.LambdaDeclarations;
            _lambdaReferences = writer.LambdaReferences;
            // The complete instruction stream is still in borrowed storage. Packing it is the
            // last step of IR emission: hash, captures, handles and slots are completed from the
            // same writer before the analysis becomes ready. No plan search may run here.
            if (Roots.Ctes is null)
                Shape = Body = writer.ToPacked();
            else
            {
                Body = writer.ToPacked();
                writer.AddObject(Body);
                if (QueryCommand.PreparedShape.WriteCtes(writer, Roots.Ctes, depth: 0)
                    && (writer.ScanFlags & RawScanFlags.OpaqueExtension) == 0)
                    Shape = writer.ToPacked();
            }
        }
        command.Prep?.WhereValueRuntime?.BindLookupProgram(Body);
        command.Prep?.PreWhereValueRuntime?.BindLookupProgram(Body);
        // Captured after the options and CTE emission above, so folded children and the
        // targeted missing-clause observations are included. An incomplete emission (no
        // shape: an aborted walk, an opaque extension, or a failed CTE write) is marked
        // conservatively: the legacy scans read clauses this walk may not have reached.
        HasUnkeyedTupleInValues = writer.HasUnkeyedTupleInValues || Shape is null;
        HasUnkeyedSqlShape = writer.HasUnkeyedSqlShape || Shape is null;
        HasScalarInValuesInKeyedPredicate = writer.HasScalarInValuesInKeyedPredicate;
        Captures = writer.TakeCaptures(0) ?? [];
        _expressions = writer.Roots?.ToArray() ?? [];
        ResolveRoleCursors();
        BuildComputedBindingSlots();
        SlotSources = writer.SlotSources.ToArray();
        Handles = writer.HandleCount == 0 ? [] : new object?[writer.HandleCount];
        writer.CopyHandlesTo(Handles);
        Result = PreparationResult.FromAnalysis(this, command.SelectList, command.Prep?.Result);
        command.Prepared.Result = Result;
        if (writer.Children is { Count: > 0 } children)
            _children = children.ToArray();
    }

    private void BuildComputedBindingSlots()
    {
        if (_expressions.Length == 0 || Body is null || _computedSources is null)
            return;
        foreach (var root in _expressions)
        {
            var cursor = root.Start;
            var token = cursor.Next(Body);
            if (token.Kind == RawShapeTokenKind.Node && token.Bits == (int)ExpressionType.Lambda)
            {
                if (cursor.Next(Body) is not { Kind: RawShapeTokenKind.Count } count)
                    continue;
                for (var i = 0; i < count.Bits; i++)
                    cursor.Next(Body);
                token = cursor.Next(Body);
            }
            var end = cursor;
            // The decoder consumes one subtree; skip to the next root boundary.
            if (!IrOperationDecoder.TryDecode(Body, ref end, Captures, out var operations))
                continue;
            foreach (var operation in operations)
            {
                var instruction = operation.InstructionIndex;
                if (!_computedSources.TryGetValue(instruction, out var source))
                    continue;
                var bindingSlots = new int[source.Slots.Length];
                var found = true;
                for (var i = 0; i < source.Slots.Length; i++)
                {
                    var slot = source.Slots[i];
                    var match = -1;
                    for (var c = 0; c < Captures.Length; c++)
                    {
                        if (Captures[c].ClosureType != slot.ClosureType || Captures[c].Path.Length != slot.Path.Length)
                            continue;
                        if (Captures[c].Path.Where((member, index) => !ReferenceEquals(member, slot.Path[index])).Any())
                            continue;
                        match = c;
                        break;
                    }
                    if (match < 0) { found = false; break; }
                    bindingSlots[i] = match;
                }
                if (found)
                    ComputedBindingSlots[instruction] = bindingSlots;
            }
            // Root cursors are unique and this table may contain several roots in
            // the same program; the decoder cursor is already at that root's end.
        }
    }

    internal static bool IsComputedBindingCandidate(Expression value)
    {
        if (value is NewExpression)
            return value.Type == typeof(DateTime) || value.Type == typeof(DateTimeOffset) || value.Type == typeof(TimeSpan);
        if (value is not MethodCallExpression call || call.Method.DeclaringType is not { } owner
            || owner.Assembly == typeof(CommonFunctions).Assembly)
            return false;

        // A captured string.Join is folded by the legacy visitor only when the
        // entire call is row-independent. ParameterSource.TryCreate below proves that.
        var capturedStringFold = owner == typeof(string) && call.Object is null
            && call.Method.Name is nameof(string.Join) or nameof(string.Concat);
        var attributed = ScalarFunctionTranslator.ResolveSqlFunctionAttribute(call.Method);
        var spatial = ScalarFunctionTranslator.ResolveSpatialMethod(call.Method);
        var capturedStringCall = call.Type == typeof(string)
            && owner.Assembly != typeof(CommonFunctions).Assembly
            && attributed is null && spatial is null;
        if (call.Type == typeof(string) && !capturedStringFold && !capturedStringCall)
            return false;

        if (call.Object is { Type: var receiver }
            && (typeof(QueryCommand).IsAssignableFrom(receiver) || typeof(System.Collections.IEnumerable).IsAssignableFrom(receiver)
                || receiver == typeof(TableAlias) || receiver == typeof(TableColumn)
                || (receiver.IsGenericType && receiver.GetGenericTypeDefinition() == typeof(WindowFunction<>))
                || call.Method.Name == nameof(ToString)))
            return false;

        // Exclude translator families before the legacy folded-value branch.
        // The source rewriter independently rejects row-dependent calls.
        return capturedStringFold || (owner != typeof(Math) && owner != typeof(Convert) && owner != typeof(string)
            && owner != typeof(DateTime) && owner != typeof(DateTimeOffset)
            && owner != typeof(System.Text.RegularExpressions.Regex) && owner != typeof(Tuple)
            && owner != typeof(Enumerable) && call.Method.Name is not ("Contains" or "get_Item")
            && attributed is null
            && spatial is null);
    }

    internal bool IsCurrent(QueryCommand command) =>
        _singleRow == command.SingleRow && _resultType == command.ResultType
        && ReferenceEquals(_context, command.DataContext)
        && ReferenceEquals(_components, command.PreparedComponents)
        && ReferenceEquals(Roots.From, command.From)
        && ReferenceEquals(Roots.Where, command.PreparedCondition)
        && ReferenceEquals(Roots.PreWhere, command.PreparedPreWhere)
        && ReferenceEquals(Roots.Joins, command.Joins)
        && ReferenceEquals(Roots.GroupingList, command.GroupingList)
        && ReferenceEquals(Roots.Having, command.Having)
        && ReferenceEquals(Roots.PreparedHaving, command.PreparedHaving)
        && ReferenceEquals(Roots.Sorting, command.Sorting)
        && ReferenceEquals(Roots.Windows, command.Windows)
        && ReferenceEquals(Roots.Ctes, command.Ctes)
        && ReferenceEquals(Roots.UnionQuery, command.UnionQuery)
        && Roots.UnionType == command.UnionType
        && Roots.IsDistinct == command.IsDistinct
        && Roots.IgnoreColumns == command.IgnoreColumns
        && Roots.Paging.Limit == command.Paging.Limit
        && Roots.Paging.Offset == command.Paging.Offset
        && Roots.Paging.HasWithTies == command.Paging.HasWithTies
        && ReferenceEquals(Roots.Projection, command.SelectList)
        && ReferenceEquals(Roots.ProjectionExpression, command.ProjectionExpression)
        && ReferenceEquals(Roots.EffectiveHaving, command.EffectiveHaving)
        && Roots.EffectiveHavingMode == command.EffectiveHavingMode
        && ReferenceEquals(Roots.EffectiveGroupingKeys, command.EffectiveGroupingKeys)
        && Roots.PerParentPaging == command.PerParentPaging
        && Roots.PerParentPagingEmbedded == command.PerParentPagingEmbedded
        && ReferenceEquals(Roots.PerParentPartition, command.PerParentPartition)
        && ReferenceEquals(Roots.PerParentPartitionColumns, command.PerParentPartitionColumns)
        && ReferenceEquals(Roots.LimitBy, command.LimitBy)
        && ReferenceEquals(Roots.LimitByColumns, command.LimitByColumns)
        && ReferenceEquals(Roots.DistinctOn, command.DistinctOn)
        && ReferenceEquals(Roots.DistinctOnColumns, command.DistinctOnColumns)
        && Roots.EffectiveRequireDistinct == command.EffectiveRequireDistinct
        && ReferenceEquals(Roots.ArrayJoinExpressions, command.ArrayJoinExpressions)
        && Roots.ArrayJoinKind == command.ArrayJoinKind
        && Roots.BindArrayJoinElement == command.BindArrayJoinElement
        && ColumnsUnchanged()
        && Equals(_whereShape, command.Prep?.WhereValueListShape)
        && Equals(_preWhereShape, command.Prep?.PreWhereValueListShape)
        && _options.Matches(command)
        && ChildrenUnchanged();

    // Each program can embed only already-built child programs. Even a recursive CTE
    // therefore has an acyclic dependency graph; its self-reference is a source name.
    private bool ChildrenUnchanged()
    {
        if (_children is null)
            return true;

        foreach (var (command, analysis) in _children)
            if (!ReferenceEquals(command.Prep?.Analysis, analysis) || !analysis.IsCurrent(command))
                return false;

        return true;
    }

    private readonly InValuesShape? _whereShape;
    private readonly InValuesShape? _preWhereShape;
    private readonly object? _components;
    private readonly bool _singleRow;
    private readonly Type? _resultType;
    private readonly IDataContext? _context;
    private readonly (SelectExpression? Column, int Revision) _firstColumn;
    private readonly (SelectExpression? Column, int Revision)[]? _otherColumns;

    private bool ColumnsUnchanged()
    {
        if (Roots.Projection is not { Length: > 0 } columns)
            return true;
        for (var i = 0; i < columns.Length; i++)
        {
            var previous = i == 0 ? _firstColumn : _otherColumns![i - 1];
            if (!ReferenceEquals(previous.Column, columns[i]) || previous.Revision != (columns[i]?.Revision ?? 0))
                return false;
        }
        return true;
    }
}
