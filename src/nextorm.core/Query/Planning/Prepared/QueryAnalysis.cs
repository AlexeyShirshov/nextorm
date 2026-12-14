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
            && QueryCommand.PreparedShape.WriteSelectList(writer, command.SelectList)
            && writer.WriteExpressionRoot(command.PreparedCondition)
            && writer.WriteExpressionRoot(command.PreparedPreWhere)
            && QueryCommand.PreparedShape.WriteSelectList(writer, command.GroupingList)
            && QueryCommand.PreparedShape.WriteSorting(writer, command.Sorting);
        return new QueryAnalysis(command, writer, complete);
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
            Body = writer.ToPacked();
            if (Roots.Ctes is null)
                Shape = Body;
            else
            {
                writer.AddObject(Body);
                if (QueryCommand.PreparedShape.WriteCtes(writer, Roots.Ctes, depth: 0)
                    && (writer.ScanFlags & RawScanFlags.OpaqueExtension) == 0)
                    Shape = writer.ToPacked();
            }
        }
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
