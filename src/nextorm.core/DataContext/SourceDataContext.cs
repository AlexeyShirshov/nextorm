using System.Data.Common;
using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

internal abstract class SourceDataContext(DataContextBuilder options) : DataContext(options)
{
    private static readonly MethodInfo PrepareMethod = typeof(SourceDataContext)
        .GetMethod(nameof(PrepareRows), BindingFlags.NonPublic | BindingFlags.Instance)!;

    public sealed override ISqlDialect Dialect => throw Unsupported();
    protected sealed override DbConnection CreateDbConnection(string? connectionString) => throw Unsupported();
    public sealed override DbParameter CreateParam(string name, object? value) => throw Unsupported();

    internal IPreparedQueryCommand<TResult> PrepareSource<TResult>(
        QueryCommand command, bool streaming, CancellationToken token, bool exists = false)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        token.ThrowIfCancellationRequested();
        // A grouping-capable source provider lowers an inferred-grouping component into the effective
        // grouping state before validation, so the translator consumes the same state an explicit
        // GroupBy carries. Lowering runs component preparation (and its rejections) before validation
        // and long before any dispatch; providers without grouping support keep rejecting components.
        if (SupportsGrouping)
            command.TryLowerGroupingComponentsForSource();
        var type = ValidateSource(command);
        if (DisallowRawSql && command.ContainsRawSql())
            CheckRawSqlAllowed();
        return (IPreparedQueryCommand<TResult>)PrepareMethod.MakeGenericMethod(type, typeof(TResult))
            .Invoke(this, BindingFlags.DoNotWrapExceptions, binder: null, [command, streaming, exists], culture: null)!;
    }

    protected abstract IPreparedQueryCommand<TResult> PrepareRows<TEntity, TResult>(
        QueryCommand command, bool streaming, bool exists) where TEntity : class, new();

    internal virtual object AddExpansion<TChild>(object? options, LambdaExpression navigation,
        bool collection, Func<IDataContext, EntityBuilder<TChild>>? childQuery) => throw Unsupported();

    protected virtual bool SupportsGrouping => false;

    protected Type ValidateSource(QueryCommand command)
    {
        var type = command.EntityType ?? command.ProjectionExpression?.Parameters.FirstOrDefault()?.Type;
        if (type is null || !type.IsClass || type.IsAbstract || type.GetConstructor(Type.EmptyTypes) is null
            || !ReferenceEquals(command.DataContext, this) || command.From is not null
            || command.Joins is { Length: > 0 } || command.UnionQuery is not null
            || (!SupportsGrouping && (command.GroupBy is not null || command.Having is not null))
            || command.IsDistinct || command.GroupByWithTotals || command.GroupingSets is not null
            || command.GroupingType != GroupingType.None || command.DistinctOn is not null || command.LimitBy is not null
            || command.Paging.HasWithTies || command.ArrayJoins is { Length: > 0 }
            || command.ArrayJoinExpressions is { Count: > 0 } || command.Windows is { Count: > 0 }
            || command.ForJsonClause is not null || command.ForXmlClause is not null || command.DocumentMode
            || !command.EagerLoadShape.IsEmpty || command.EagerLoadMode is not null
            // Components are rejected unless a grouping-capable provider lowered them into the
            // effective grouping state above (an empty key list is a global aggregation, still lowered).
            || command.Ctes is { Count: > 0 } || (command.Components is { Count: > 0 } && command.EffectiveGroupingKeys is null)
            || command.OuterReferences is { Count: > 0 } || command.NavigationChain is not null
            || command.NavigationPaths is { Count: > 0 } || command.Temporal is not null || command.TableSample is not null
            || command.RowLock is not null || command.SourceLockClause is not null || command.PreWhere is not null
            || command.Final || command.SampleRatio is not null || command.Settings is { Count: > 0 }
            || command.Hints is { Count: > 0 } || command.TableHints is { Count: > 0 } || command.IndexHints is { Count: > 0 }
            || command.TablesInScopeHints is { Count: > 0 } || command.CommandTimeout is not null
            || command.MappingVariant != MappingVariant.Default || command.NamingConvention is not null
            || command.IgnoreColumns || command.PerParentPaging || command.HasTopLevelInValues)
            throw Unsupported();

        // SQL filter injection is not used by these providers. Never run a query with a filter missing.
        if (QueryFilterResolver.GetFilters(type, command.FilterScope, this).Count != 0)
            throw new NotSupportedException("This provider does not support configured query filters. Use Where explicitly.");
        return type;
    }

    protected static bool IsCount(MethodCallExpression? call) =>
        call is { Method.DeclaringType: var type, Method.Name: "count" or "count_big", Arguments.Count: 1 }
        && type == typeof(CommonFunctions)
        && (call.Arguments[0] is NewArrayExpression { NodeType: ExpressionType.NewArrayInit, Expressions.Count: 0 }
            || call.Arguments[0] is ConstantExpression { Value: object?[] { Length: 0 } });

    internal static NotSupportedException Unsupported()
        => new("This read-only provider does not support the requested query shape or SQL operation.");
}
