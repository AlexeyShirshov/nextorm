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

    internal readonly QueryIrCommand Roots;
    internal PackedShapeTokens? Shape { get; }
    internal PackedShapeTokens? Body { get; }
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
    // Every command reachable from this one through command-graph edges (source/join subqueries and
    // projection shapes, the set-operation operand, CTE bodies and registered referenced queries),
    // paired with the analysis that command's slot held when this analysis folded its stream in.
    // Null for a leaf. Comparing these references detects a nested re-preparation (or invalidation)
    // that the parent's own root references cannot see, because the nested command object is unchanged.
    private readonly (QueryCommand Command, QueryAnalysis Analysis)[]? _children;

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

    internal bool TryGetSlot(MemberExpression node, out int slot)
    {
        for (slot = 0; slot < SlotSources.Length; slot++)
            if (ReferenceEquals(SlotSources[slot], node))
                return true;
        return false;
    }

    internal static QueryAnalysis Rebuild(QueryCommand command)
    {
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
            complete = writer.WriteExpressionRoot(command.PreparedCondition)
                && writer.WriteExpressionRoot(command.PreparedPreWhere);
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
        Roots = new QueryIrCommand(command);
        _singleRow = command.SingleRow;
        _resultType = command.ResultType;
        _context = command.DataContext;
        _components = command.PreparedComponents;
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
        // Captured after the options and CTE emission above, so folded children and the
        // targeted missing-clause observations are included. An incomplete emission (no
        // shape: an aborted walk, an opaque extension, or a failed CTE write) is marked
        // conservatively: the legacy scans read clauses this walk may not have reached.
        HasUnkeyedTupleInValues = writer.HasUnkeyedTupleInValues || Shape is null;
        HasUnkeyedSqlShape = writer.HasUnkeyedSqlShape || Shape is null;
        HasScalarInValuesInKeyedPredicate = writer.HasScalarInValuesInKeyedPredicate;
        Captures = writer.TakeCaptures(0) ?? [];
        _expressions = writer.Roots?.ToArray() ?? [];
        SlotSources = writer.SlotSources.ToArray();
        Handles = writer.HandleCount == 0 ? [] : new object?[writer.HandleCount];
        writer.CopyHandlesTo(Handles);
        if (writer.Children is { Count: > 0 } children)
            _children = children.ToArray();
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
        && ColumnsUnchanged()
        && Equals(_whereShape, command.Prep?.WhereValueListShape)
        && Equals(_preWhereShape, command.Prep?.PreWhereValueListShape)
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
