using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>
/// The canonical render roots of one prepared command: the source and join tree, the projection, the
/// <c>WHERE</c>/<c>PREWHERE</c> predicates, the grouping list, the <c>HAVING</c> resolution roots, the
/// ordering/window/union/CTE clauses, paging and the provider-specific expression roots. This is the
/// command-level view of the single prepared-command IR (issue #459): the identity writer serialises
/// these same roots and every SQL renderer entry point — including the query roots embedded in a DML
/// statement — translates them, so identity and render cannot diverge on which nodes they read.
/// </summary>
/// <remarks>
/// The view is a value snapshot: capturing it copies the root references only, so it allocates nothing
/// and the renderer keeps rendering after the command's own fields are replaced (the detached-view
/// differential tests rely on this). The nodes themselves are the canonical prepared expression graph,
/// not a second render tree; <c>PackedShapeTokens</c> is that graph's compact serialization.
/// </remarks>
internal readonly struct QueryIrCommand
{
    private QueryIrCommand(
        FromExpression? from,
        JoinExpression[]? joins,
        SelectExpression[]? projection,
        bool ignoreColumns,
        LambdaExpression? projectionExpression,
        Expression? where,
        Expression? preWhere,
        SelectExpression[]? groupingList,
        Expression? having,
        Expression? preparedHaving,
        LambdaExpression? effectiveHaving,
        QueryPreparationHavingMode effectiveHavingMode,
        IReadOnlyList<LambdaExpression>? effectiveGroupingKeys,
        Sorting[]? sorting,
        IReadOnlyList<WindowDefinition>? windows,
        QueryCommand? unionQuery,
        UnionType unionType,
        IReadOnlyList<CteDefinition>? ctes,
        Paging paging,
        bool perParentPaging,
        bool perParentPagingEmbedded,
        LambdaExpression? perParentPartition,
        SelectExpression[]? perParentPartitionColumns,
        LimitByClause? limitBy,
        SelectExpression[]? limitByColumns,
        DistinctOnClause? distinctOn,
        SelectExpression[]? distinctOnColumns,
        bool isDistinct,
        bool effectiveRequireDistinct,
        IReadOnlyList<Expression>? arrayJoinExpressions,
        ArrayJoinKind arrayJoinKind,
        bool bindArrayJoinElement)
    {
        From = from;
        Joins = joins;
        Projection = projection;
        IgnoreColumns = ignoreColumns;
        ProjectionExpression = projectionExpression;
        Where = where;
        PreWhere = preWhere;
        GroupingList = groupingList;
        Having = having;
        PreparedHaving = preparedHaving;
        EffectiveHaving = effectiveHaving;
        EffectiveHavingMode = effectiveHavingMode;
        EffectiveGroupingKeys = effectiveGroupingKeys;
        Sorting = sorting;
        Windows = windows;
        UnionQuery = unionQuery;
        UnionType = unionType;
        Ctes = ctes;
        Paging = paging;
        PerParentPaging = perParentPaging;
        PerParentPagingEmbedded = perParentPagingEmbedded;
        PerParentPartition = perParentPartition;
        PerParentPartitionColumns = perParentPartitionColumns;
        LimitBy = limitBy;
        LimitByColumns = limitByColumns;
        DistinctOn = distinctOn;
        DistinctOnColumns = distinctOnColumns;
        IsDistinct = isDistinct;
        EffectiveRequireDistinct = effectiveRequireDistinct;
        ArrayJoinExpressions = arrayJoinExpressions;
        ArrayJoinKind = arrayJoinKind;
        BindArrayJoinElement = bindArrayJoinElement;
    }

    /// <summary>The prepared <c>FROM</c> source, including its derived/raw/table-function forms.</summary>
    internal FromExpression? From { get; }

    /// <summary>The prepared join clauses, or <see langword="null"/> when the command has none.</summary>
    internal JoinExpression[]? Joins { get; }

    /// <summary>The prepared select list, or <see langword="null"/> for the wildcard projection.</summary>
    internal SelectExpression[]? Projection { get; }

    /// <summary>Whether the projection is the wildcard <c>*</c> regardless of the prepared list.</summary>
    internal bool IgnoreColumns { get; }

    /// <summary>The authored projection lambda, read only by the empty-select-list diagnostic.</summary>
    internal LambdaExpression? ProjectionExpression { get; }

    /// <summary>The prepared <c>WHERE</c> predicate, or <see langword="null"/>.</summary>
    internal Expression? Where { get; }

    /// <summary>The prepared <c>PREWHERE</c> predicate, or <see langword="null"/>.</summary>
    internal Expression? PreWhere { get; }

    /// <summary>The prepared <c>GROUP BY</c> columns, or <see langword="null"/> without grouping.</summary>
    internal SelectExpression[]? GroupingList { get; }

    /// <summary>
    /// The authored <c>HAVING</c> lambda the identity writer serialises. The renderer prefers
    /// <see cref="PreparedHaving"/> (its deterministic prepared form) exactly as it did before the view.
    /// </summary>
    internal Expression? Having { get; }

    /// <summary>The prepared <c>HAVING</c> predicate, or <see langword="null"/>.</summary>
    internal Expression? PreparedHaving { get; }

    /// <summary>The replacement <c>HAVING</c> contributed by a preparation descriptor, or <see langword="null"/>.</summary>
    internal LambdaExpression? EffectiveHaving { get; }

    /// <summary>How the effective <c>HAVING</c> is handled by the grouping contribution.</summary>
    internal QueryPreparationHavingMode EffectiveHavingMode { get; }

    /// <summary>
    /// The effective grouping keys contributed by a preparation descriptor. A non-null empty list is an
    /// explicit global aggregation; <see langword="null"/> means no grouping contribution.
    /// </summary>
    internal IReadOnlyList<LambdaExpression>? EffectiveGroupingKeys { get; }

    /// <summary>The prepared <c>ORDER BY</c> entries, or <see langword="null"/> when there are none.</summary>
    internal Sorting[]? Sorting { get; }

    /// <summary>The named <c>WINDOW</c> declarations, or <see langword="null"/> when there are none.</summary>
    internal IReadOnlyList<WindowDefinition>? Windows { get; }

    /// <summary>The second operand of the set operation, or <see langword="null"/>.</summary>
    internal QueryCommand? UnionQuery { get; }

    /// <summary>The kind of set operation applied to <see cref="UnionQuery"/>.</summary>
    internal UnionType UnionType { get; }

    /// <summary>The common table expressions declared by the command, or <see langword="null"/>.</summary>
    internal IReadOnlyList<CteDefinition>? Ctes { get; }

    /// <summary>The page request applied to the statement.</summary>
    internal Paging Paging { get; }

    /// <summary>Whether the child statement is lowered to a per-parent ranked derived table.</summary>
    internal bool PerParentPaging { get; }

    /// <summary>Whether the per-parent child is embedded into the parent statement's derived source.</summary>
    internal bool PerParentPagingEmbedded { get; }

    /// <summary>The authored per-parent partition lambda, or <see langword="null"/>.</summary>
    internal LambdaExpression? PerParentPartition { get; }

    /// <summary>The prepared per-parent partition columns, or <see langword="null"/>.</summary>
    internal SelectExpression[]? PerParentPartitionColumns { get; }

    /// <summary>The <c>LIMIT BY</c> clause, or <see langword="null"/> when absent.</summary>
    internal LimitByClause? LimitBy { get; }

    /// <summary>The prepared <c>LIMIT BY</c> columns, or <see langword="null"/>.</summary>
    internal SelectExpression[]? LimitByColumns { get; }

    /// <summary>The <c>DISTINCT ON</c> clause, or <see langword="null"/> when absent.</summary>
    internal DistinctOnClause? DistinctOn { get; }

    /// <summary>The prepared <c>DISTINCT ON</c> columns, or <see langword="null"/>.</summary>
    internal SelectExpression[]? DistinctOnColumns { get; }

    /// <summary>Whether the projection is rendered as <c>SELECT DISTINCT</c>.</summary>
    internal bool IsDistinct { get; }

    /// <summary>Whether a preparation contribution requires <c>DISTINCT</c>.</summary>
    internal bool EffectiveRequireDistinct { get; }

    /// <summary>The prepared <c>ARRAY JOIN</c> expressions, or <see langword="null"/> when absent.</summary>
    internal IReadOnlyList<Expression>? ArrayJoinExpressions { get; }

    /// <summary>The <c>ARRAY JOIN</c> kind (plain or <c>LEFT</c>).</summary>
    internal ArrayJoinKind ArrayJoinKind { get; }

    /// <summary>Whether the last <c>ARRAY JOIN</c> expression is aliased as the bound element.</summary>
    internal bool BindArrayJoinElement { get; }

    /// <summary>Captures the canonical roots of <paramref name="command"/> without allocating.</summary>
    /// <param name="command">The prepared command whose roots are captured.</param>
    /// <returns>The value snapshot the identity writer and the renderer both consume.</returns>
    internal static QueryIrCommand Capture(QueryCommand command)
        => new(
            command.From,
            command.Joins,
            command.SelectList,
            command.IgnoreColumns,
            command.ProjectionExpression,
            command.PreparedCondition,
            command.PreparedPreWhere,
            command.GroupingList,
            command.Having,
            command.PreparedHaving,
            command.EffectiveHaving,
            command.EffectiveHavingMode,
            command.EffectiveGroupingKeys,
            command.Sorting,
            command.Windows,
            command.UnionQuery,
            command.UnionType,
            command.Ctes,
            command.Paging,
            command.PerParentPaging,
            command.PerParentPagingEmbedded,
            command.PerParentPartition,
            command.PerParentPartitionColumns,
            command.LimitBy,
            command.LimitByColumns,
            command.DistinctOn,
            command.DistinctOnColumns,
            command.IsDistinct,
            command.EffectiveRequireDistinct,
            command.ArrayJoinExpressions,
            command.ArrayJoinKind,
            command.BindArrayJoinElement);
}
