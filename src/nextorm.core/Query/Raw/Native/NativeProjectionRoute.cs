namespace NextORM.Core;

/// <summary>
/// Plain-projection eligibility helpers used by the raw probe primitives in
/// <c>QueryCommand.QueryPreparer</c>.
/// </summary>
internal static class NativeProjectionRoute
{
    /// <summary>
    /// Whether the command carries exactly the state the raw probe shape models: a plain table
    /// source, an optional filter, an optional grouping key and a projection.
    /// </summary>
    internal static bool IsPlainProjection(QueryCommand command, bool preparedBatchRead = false, bool allowDeferredBatchSource = false)
        // The strict-only exclusions are plain property reads and come first, so a widened shape (join,
        // sort, paging, CTE, set operation) skips the shared core's expression visitors entirely.
        => command.Joins is not { Length: > 0 }
            && command.Sorting is not { Length: > 0 }
            && command.Paging.Limit == 0
            && command.Paging.Offset == 0
            && !command.Paging.HasWithTies
            && command.Ctes is not { Count: > 0 }
            && command.UnionType == UnionType.None
            && HasPlainProjectionCore(command, preparedBatchRead, allowDeferredBatchSource);

    /// <summary>
    /// Whether a fresh command may lease the raw probe view for a direct holder hit (issue #459 E3):
    /// the strict plain guard widened by flat joins, ordering/paging and a simple grouping (the
    /// grouping shape itself is already restricted by the shared core — no totals, grouping sets or
    /// HAVING). The caller additionally requires a closure-free probe for this widened shape, so the
    /// receiver-type structural binder is never extended to joins, sorting or grouping.
    /// </summary>
    internal static bool IsPlainProjectionForRawDirect(QueryCommand command)
        => HasPlainProjectionCore(command, preparedBatchRead: false, allowDeferredBatchSource: false)
            && command.Ctes is not { Count: > 0 }
            && command.UnionType == UnionType.None
            && HasPlainJoins(command.Joins);

    /// <summary>
    /// Whether every join is a flat table join the raw token stream proves exactly: an APPLY source
    /// is compared by expression shape alone (its captures are suppressed in the stream), so a
    /// closure-free proof could never cover it, and a JoinInto identity carries eager state the
    /// direct holder does not replay. Join headers, conditions and plain sources are tokenised.
    /// </summary>
    private static bool HasPlainJoins(JoinExpression[]? joins)
    {
        if (joins is null)
            return true;

        for (var i = 0; i < joins.Length; i++)
        {
            if (joins[i].ApplySource is not null || joins[i].JoinIntoIdentity is not null)
                return false;
        }

        return true;
    }

    /// <summary>
    /// The state every plain-projection consumer shares: a plain table source, an optional filter,
    /// an optional simple grouping key and a projection — and nothing else (no DISTINCT, tagged,
    /// component, scalar/aggregate terminal, eager/collection, naming or mutable clause state).
    /// Sorting, joins, set operations, paging and CTE presence are gated by each caller on top of
    /// this core.
    /// </summary>
    private static bool HasPlainProjectionCore(QueryCommand command, bool preparedBatchRead, bool allowDeferredBatchSource)
        => command.ProjectionExpression is not null
            && ResolveEntityType(command) is not null
            && !command.IsDistinct
            && !command.Final
            && command.SampleRatio is null
            && command.SampleOffset == 0
            && !command.GroupByWithTotals
            && command.GroupingType == GroupingType.None
            && command.GroupingSets is not { Count: > 0 }
            && command.Settings is not { Count: > 0 }
            && command.Hints is null
            && command.Tag is null
            && command.TableHints is null
            && command.IndexHints is null
            && command.TablesInScopeHints is null
            && command.LimitBy is null
            && command.DistinctOn is null
            && command.TableSample is null
            && command.Temporal is null
            && command.RowLock is null
            && command.SourceLockClause is null
            && command.Having is null
            && command.PreWhere is null
            && command.ArrayJoins is not { Length: > 0 }
            && command.Windows is not { Count: > 0 }
            && command.NavigationPaths is null or { Count: 0 }
            && !command.PerParentPaging
            && !command.PerParentPagingEmbedded
            && !command.HasPerParentEagerTopN
            && !command.DocumentMode
            && !command.IgnoreColumns
            && !command.SingleRow
            && (!command.OneColumn || preparedBatchRead)
            && !command.DefaultOnEmpty
            && !command.SingleScalar
            && !command.IdentitySlotAliases
            && command.EagerLoadMode is null
            && command.PerParentPartition is null
            && command.CollectionSlotShape.IsEmpty
            && command.EagerLoadShape.IsEmpty
            && command.CollectionSlotCarrier is null
            && command.ComponentsState.IsEmpty
            && command.QuoteIdentifiers is null
            && command.NamingConvention is null
            && command.KeywordCase is null
            && command.CommandTimeout is null
            && IsPlainSource(command.From, allowDeferredBatchSource);

    /// <summary>Whether a source is a plain table/CTE-name source the raw descriptor can describe.</summary>
    private static bool IsPlainSource(FromExpression? from, bool allowDeferredBatchSource)
        => from is null
            || (from.SubQuery is null
                && from.ColumnShape is null
                && from.Pivot is null
                && from.XmlNodes is null
                && from.RawSqlSource is null
                && (from.TemporarySource is null || allowDeferredBatchSource)
                && from.TableFunction is null
                && from.TableExpressionOverride is null);

    /// <summary>
    /// The entity type the command reads from. A projection command created through <c>Select</c> does
    /// not carry it (the source type is only filled for a derived root), so the projection's own
    /// parameter is the authoritative source — the same resolution the filter probe uses.
    /// </summary>
    private static Type? ResolveEntityType(QueryCommand command)
        => command.EntityType ?? LambdaParameterReader.FirstType(command.ProjectionExpression);
}
