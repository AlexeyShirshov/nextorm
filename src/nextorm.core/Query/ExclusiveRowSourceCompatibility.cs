using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>Rejects modifiers that an exclusive row-source query component cannot preserve.</summary>
internal static class ExclusiveRowSourceCompatibility
{
    public static void EnsureModifiersCompatible(QueryCommand cmd)
    {
        if (cmd.Ctes is { Count: > 0 })
            throw NotCompatible("common table expressions (WITH)");

        if (cmd.Having is not null || cmd.PreparedHaving is not null)
            throw NotCompatible("HAVING");

        if (cmd.Windows is { Count: > 0 })
            throw NotCompatible("named windows");

        if (ContainsWindowFunction(cmd.SelectList))
            throw NotCompatible("window functions (OVER)");

        if (cmd.GroupingList is { Length: > 0 } || cmd.GroupBy is not null)
            throw NotCompatible("GROUP BY");

        if (cmd.Joins is { Length: > 0 })
            throw NotCompatible("joins");

        if (cmd.LimitBy is not null)
            throw NotCompatible("LIMIT BY");

        if (cmd.ArrayJoinExpressions is { Count: > 0 })
            throw NotCompatible("ARRAY JOIN");

        if (cmd.PreWhere is not null)
            throw NotCompatible("PREWHERE");

        if (!cmd.Paging.IsEmpty && !SupportsPaging(cmd))
            throw NotCompatible("paging");

        if (cmd.DistinctOn is not null)
            throw NotCompatible("DISTINCT ON");

        if (cmd.UnionQuery is not null)
            throw NotCompatible("a set operation");

        if (cmd.TableSample is not null)
            throw NotCompatible("TABLESAMPLE");

        if (cmd.Temporal is not null)
            throw NotCompatible("the FOR SYSTEM_TIME clause");

        if (cmd.RowLock is not null)
            throw NotCompatible("row locking (FOR UPDATE/FOR SHARE)");

        if (cmd.SourceLockClause is not null || HasJoinSourceLock(cmd))
            throw NotCompatible("source-level row locking (FOR UPDATE OF/FOR SHARE OF)");

        if (cmd.TableHints is { Count: > 0 })
            throw NotCompatible("table hints");

        if (cmd.IndexHints is { Count: > 0 })
            throw NotCompatible("index hints");

        if (cmd.TablesInScopeHints is { Count: > 0 })
            throw NotCompatible("tables-in-scope hints");

        if (cmd.Hints is { Count: > 0 })
            throw NotCompatible("query hints");

        if (cmd.Final)
            throw NotCompatible("FINAL");

        if (cmd.SampleRatio is not null)
            throw NotCompatible("SAMPLE");

        if (cmd.Settings is { Count: > 0 })
            throw NotCompatible("SETTINGS");

        if (cmd.ForJsonClause is not null || cmd.ForXmlClause is not null)
            throw NotCompatible("FOR JSON/FOR XML");
    }

    private static BuildSqlCommandException NotCompatible(string modifier)
        => new($"An exclusive row-source component cannot be combined with {modifier}.");

    /// <summary>
    /// True when every attached exclusive row-source component that owns the reshape declares it can
    /// preserve the command's paging (the row-numbering component applies the page inside its derived
    /// source before numbering). Unknown components keep the conservative rejection.
    /// </summary>
    private static bool SupportsPaging(QueryCommand cmd)
    {
        if (cmd.Components is not { Count: > 0 } components)
            return false;

        for (var i = 0; i < components.Count; i++)
        {
            if (components[i] is IExclusiveRowSourceSupportsPaging)
                return true;
        }

        return false;
    }

    /// <summary>
    /// True when any declared join carries a source-level row lock. Mirrors the primary-source
    /// <c>SourceLockClause</c> check so a source-only lock cannot bypass the row-source restriction
    /// through a null <c>RowLock</c>.
    /// </summary>
    private static bool HasJoinSourceLock(QueryCommand cmd)
    {
        if (cmd.Joins is not { Length: > 0 } joins)
            return false;

        for (var i = 0; i < joins.Length; i++)
        {
            if (joins[i].From.SourceLock is not null)
                return true;
        }

        return false;
    }

    /// <summary>
    /// True when any prepared select column projects a <see cref="WindowFunction{T}"/> call (an
    /// <c>OVER</c> clause). The component reshapes the source; a user window
    /// function would silently be evaluated over the already-filtered derived table instead, so it is
    /// rejected rather than moved.
    /// </summary>
    private static bool ContainsWindowFunction(SelectExpression[]? selectList)
    {
        if (selectList is null) return false;

        for (var i = 0; i < selectList.Length; i++)
        {
            if (selectList[i].Expression is { } expression && WindowFunctionDetector.Contains(expression))
                return true;
        }

        return false;
    }

    private sealed class WindowFunctionDetector : ExpressionVisitor
    {
        internal static bool Contains(Expression expression)
        {
            var visitor = new WindowFunctionDetector();
            visitor.Visit(expression);
            return visitor._found;
        }

        private bool _found;

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            var declaringType = node.Method.DeclaringType;
            if (declaringType is { IsGenericType: true }
                && declaringType.GetGenericTypeDefinition() == typeof(WindowFunction<>))
            {
                _found = true;
                return node;
            }

            return base.VisitMethodCall(node);
        }
    }
}
