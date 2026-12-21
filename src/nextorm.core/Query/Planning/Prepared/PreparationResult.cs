using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

/// <summary>
/// The self-contained result of query preparation (issue #542): the executable packed IR, its
/// structural fingerprint and the invocation-slot descriptors, captured at preparation time so the
/// post-preparation routes (comparison, compilation, binding, materialization, publication slots)
/// can source everything they need without the authored expression trees, without
/// <see cref="QueryAnalysis.SlotSources"/> and without re-deriving state from the prepared
/// command's fields. Slot descriptors carry member paths and closure types only — never values
/// captured at preparation — so a hit still reads live values through the invocation handles.
/// </summary>
internal sealed class PreparationResult
{
    private PreparationResult(
        PackedShapeTokens? shape,
        PackedShapeTokens? body,
        ShapeCapture[] captures,
        SlotDescriptor[] slots,
        PackedShapeTokens.Cursor?[] columnCursors,
        PackedShapeTokens? columnProgram)
    {
        Shape = shape;
        Body = body;
        Fingerprint = shape?.Fingerprint ?? 0;
        Captures = captures;
        Slots = slots;
        ColumnCursors = columnCursors;
        ColumnProgram = columnProgram;
    }

    /// <summary>The full packed identity/executable stream (body plus CTE declarations), or <see langword="null"/> for an unrepresentable shape.</summary>
    internal PackedShapeTokens? Shape { get; }

    /// <summary>The packed body stream without the command's own CTE declarations, or <see langword="null"/>.</summary>
    internal PackedShapeTokens? Body { get; }

    /// <summary>The structural fingerprint of <see cref="Shape"/> (intra-process identity).</summary>
    internal int Fingerprint { get; }

    /// <summary>The capture-slot descriptors in registration order (closure type, member path, leaf name).</summary>
    internal ShapeCapture[] Captures { get; }

    /// <summary>The per-slot binding descriptors parallel to <see cref="Captures"/>.</summary>
    internal SlotDescriptor[] Slots { get; }

    /// <summary>
    /// Per-select-column packed-IR cursors (by select-list index at preparation time), or
    /// <see langword="null"/> for a column whose expression root the analysis does not carry.
    /// Lets the select-list render emit a column without its authored expression.
    /// </summary>
    internal PackedShapeTokens.Cursor?[] ColumnCursors { get; }

    /// <summary>
    /// The packed program the <see cref="ColumnCursors"/> index into. Equal to <see cref="Body"/>
    /// when the cursors were resolved against the current analysis; the previous preparation's
    /// program when the cursors were carried over a re-preparation whose authored column
    /// expressions were already released.
    /// </summary>
    internal PackedShapeTokens? ColumnProgram { get; }

    /// <summary>One invocation slot's descriptor: leaf name, closure-down member path and static flag.</summary>
    internal sealed class SlotDescriptor(ShapeCapture capture, bool isStatic)
    {
        internal ShapeCapture Capture { get; } = capture;

        /// <summary>The leaf member name (the parameter name the miss-time render produced).</summary>
        internal string CaptureName => Capture.Name;

        /// <summary>Whether the slot reads a static member (no closure receiver).</summary>
        internal bool IsStatic { get; } = isStatic;
    }

    /// <summary>
    /// Builds the preparation result from a finished analysis. Slot descriptors are derived from the
    /// analysis captures and slot-source chains at preparation time; column cursors are resolved
    /// against the analysis expression roots while the authored expressions are still available.
    /// </summary>
    internal static PreparationResult FromAnalysis(QueryAnalysis analysis, SelectExpression[]? selectList)
        => FromAnalysis(analysis, selectList, existing: null);

    internal static PreparationResult FromAnalysis(QueryAnalysis analysis, SelectExpression[]? selectList,
        PreparationResult? existing)
    {
        var captures = analysis.Captures;
        var slots = new SlotDescriptor[captures.Length];
        for (var i = 0; i < captures.Length; i++)
        {
            var isStatic = i < analysis.SlotSources.Length && RootIsStatic(analysis.SlotSources[i]);
            slots[i] = new SlotDescriptor(captures[i], isStatic);
        }

        PackedShapeTokens.Cursor?[] columnCursors = [];
        var carried = false;
        if (selectList is { Length: > 0 })
        {
            columnCursors = new PackedShapeTokens.Cursor?[selectList.Length];
            for (var i = 0; i < selectList.Length; i++)
            {
                if (selectList[i].Expression is { } columnExpression
                    && analysis.TryGetExpression(columnExpression, out var cursor))
                {
                    columnCursors[i] = cursor;
                }
                else if (existing is not null && i < existing.ColumnCursors.Length && existing.ColumnCursors[i] is { } carriedCursor)
                {
                    // Re-preparation after the authored column expressions were released: carry
                    // the previously captured cursor (and its program) for this position forward.
                    columnCursors[i] = carriedCursor;
                    carried = true;
                }
            }
        }

        var columnProgram = carried && existing is not null
            ? existing.ColumnProgram ?? existing.Body
            : analysis.Body;
        return new PreparationResult(analysis.Shape, analysis.Body, captures, slots, columnCursors, columnProgram);
    }

    /// <summary>
    /// Builds a parameter source for one slot from its descriptor: the reader walks the descriptor
    /// path from the invocation handle (closure slots) or evaluates the static chain (static slots),
    /// without the authored slot-source expression.
    /// </summary>
    internal ParameterSource? TryCreateSlotSource(int slot)
        => (uint)slot < (uint)Slots.Length ? ParameterSource.FromCaptureSlot(Captures[slot], Slots[slot].IsStatic) : null;

    /// <summary>
    /// Builds the member-access expression identifying one slot over its live receiver, for use as
    /// the captured-parameter identity at emission time. This is an accessor built from the slot
    /// descriptor at render time; the slot value itself is read through the descriptor path, never
    /// by evaluating this node.
    /// </summary>
    internal MemberExpression? BuildSlotSourceExpression(int slot, object? receiver)
    {
        if ((uint)slot >= (uint)Slots.Length)
            return null;

        var descriptor = Slots[slot];
        var capture = Captures[slot];
        try
        {
            Expression expression;
            var path = capture.Path;
            var start = 0;
            if (descriptor.IsStatic)
            {
                if (path.Length == 0)
                    return null;

                expression = MemberAccess(null, path[0]);
                start = 1;
            }
            else
            {
                expression = Expression.Constant(receiver, capture.ClosureType);
            }

            for (var i = start; i < path.Length; i++)
                expression = MemberAccess(expression, path[i]);

            return expression as MemberExpression;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static Expression MemberAccess(Expression? root, MemberInfo member)
        => member is PropertyInfo property
            ? Expression.Property(root, property)
            : Expression.Field(root, (FieldInfo)member);

    private static bool RootIsStatic(MemberExpression source)
    {
        Expression? current = source;
        while (current is MemberExpression member)
            current = member.Expression;

        return current is null;
    }
}
