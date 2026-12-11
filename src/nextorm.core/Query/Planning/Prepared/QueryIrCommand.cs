using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// The canonical render roots of one prepared command: the projection and the <c>WHERE</c> predicate.
/// This is the command-level view of the single prepared-command IR (issue #459): the identity writer
/// serialises these same roots and the SQL renderer translates them, so identity and render cannot
/// diverge on which nodes they read. Later slices extend the view with the remaining clause roots.
/// </summary>
/// <remarks>
/// The view is a value snapshot: capturing it copies the root references only, so it allocates nothing
/// and the renderer keeps rendering after the command's own fields are replaced (the detached-view
/// differential test relies on this). The nodes themselves are the canonical prepared expression graph,
/// not a second render tree; <c>PackedShapeTokens</c> is that graph's compact serialization.
/// </remarks>
internal readonly struct QueryIrCommand
{
    private QueryIrCommand(
        SelectExpression[]? projection,
        bool ignoreColumns,
        LambdaExpression? projectionExpression,
        Expression? where)
    {
        Projection = projection;
        IgnoreColumns = ignoreColumns;
        ProjectionExpression = projectionExpression;
        Where = where;
    }

    /// <summary>The prepared select list, or <see langword="null"/> for the wildcard projection.</summary>
    internal SelectExpression[]? Projection { get; }

    /// <summary>Whether the projection is the wildcard <c>*</c> regardless of the prepared list.</summary>
    internal bool IgnoreColumns { get; }

    /// <summary>The authored projection lambda, read only by the empty-select-list diagnostic.</summary>
    internal LambdaExpression? ProjectionExpression { get; }

    /// <summary>The prepared <c>WHERE</c> predicate, or <see langword="null"/>.</summary>
    internal Expression? Where { get; }

    /// <summary>Captures the canonical roots of <paramref name="command"/> without allocating.</summary>
    /// <param name="command">The prepared command whose roots are captured.</param>
    /// <returns>The value snapshot the identity writer and the renderer both consume.</returns>
    internal static QueryIrCommand Capture(QueryCommand command)
        => new(
            command.SelectList,
            command.IgnoreColumns,
            command.ProjectionExpression,
            command.PreparedCondition);
}
