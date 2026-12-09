using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using NextORM.Core;

namespace NextORM.Valkey;

public sealed partial class ValkeyDataContext
{
    private readonly ConcurrentDictionary<string, ValkeyIndexSchema> _schemas = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<(BoundValkeyMapping Mapping, Type Result, ExpressionKey? Shape), object> _projections = new();

    partial void ClearValkeyPlans()
    {
        _schemas.Clear();
        _projections.Clear();
    }

    private partial IPreparedQueryCommand<TResult> Prepare<TResult>(
        QueryCommand<TResult> query, bool storeInCache, CancellationToken cancellationToken)
    {
        query.PrepareCommand(cancellationToken);
        var existsCall = query.ProjectionExpression?.Body as MethodCallExpression;
        var artifact = query.IsAnyTerminalArtifact && ReferenceEquals(query.DataContext, this) &&
            existsCall?.Method == CommonFunctions.ExistsMI && query.ReferencedQueries is { Count: 1 };
        QueryCommand sourceQuery = artifact ? query.ReferencedQueries[0] : query;
        if (sourceQuery.Joins is { Length: > 0 } || sourceQuery.UnionQuery is not null ||
            sourceQuery.Ctes is { Count: > 0 } || sourceQuery.IsDistinct || sourceQuery.Final ||
            sourceQuery.Paging.HasWithTies || sourceQuery.SampleRatio is not null ||
            sourceQuery.RowLock is not null || sourceQuery.SourceLockClause is not null ||
            sourceQuery.TableSample is not null || sourceQuery.Temporal is not null || sourceQuery.LimitBy is not null ||
            sourceQuery.ArrayJoins is { Length: > 0 } || sourceQuery.Windows is { Count: > 0 } ||
            sourceQuery.NavigationPaths is { Count: > 0 } || sourceQuery.DistinctOn is not null ||
            sourceQuery.GroupingType != GroupingType.None || sourceQuery.GroupingSets is { Count: > 0 } ||
            sourceQuery.GroupByWithTotals || sourceQuery.Settings is { Count: > 0 } || sourceQuery.Hints is not null ||
            sourceQuery.TableHints is not null || sourceQuery.IndexHints is not null ||
            sourceQuery.TablesInScopeHints is not null || sourceQuery.PreWhere is not null)
            throw new NotSupportedException("Valkey Search does not support joins, set operations, CTEs, distinct, locks, sampling or SQL paging modifiers.");

        var entity = sourceQuery.EntityType ?? sourceQuery.ProjectionExpression?.Parameters.FirstOrDefault()?.Type
            ?? throw new NotSupportedException("Valkey Search requires a mapped entity source.");
        if (sourceQuery.From is not { SourceType: not null } source || source.SubQuery is not null ||
            source.RawSqlSource is not null || source.HasQualificationOverride ||
            source.TemporarySource is not null || source.TableFunction is not null ||
            source.Pivot is not null || source.LinqSource is not null)
            throw new NotSupportedException("Valkey Search supports one mapped source and not raw SQL or subqueries.");
        var mapping = GetMapping(entity);
        var count = query.ProjectionExpression?.Body is MethodCallExpression scalar &&
            scalar.Method.DeclaringType == typeof(CommonFunctions) &&
            scalar.Method.Name is "count" or "count_big" &&
            scalar.Arguments is [{ NodeType: ExpressionType.NewArrayInit } arguments] &&
            arguments is NewArrayExpression { Expressions.Count: 0 };
        if (count && (!sourceQuery.Paging.IsEmpty || sourceQuery.GroupingList is { Length: > 0 }))
            throw new NotSupportedException("Valkey Search does not support scalar Count on a paged or grouped query.");

        var where = sourceQuery.PreparedCondition ?? sourceQuery.Condition;
        var condition = where is LambdaExpression lambda ? lambda.Body : where;
        var nearest = ExtractNearest(ref condition);
        var useAggregate = !artifact && !count && (nearest is null
            ? AggregateProjection.RequiresPipeline(sourceQuery)
            : sourceQuery.GroupingList is { Length: > 0 } || sourceQuery.Having is not null
                || sourceQuery.Sorting is { Length: > 1 });
        if (useAggregate)
        {
            if (nearest is not null)
                throw new NotSupportedException("Valkey KNN does not support grouping or an aggregate pipeline.");
            var (stages, project) = AggregateProjection.Bind<TResult>(sourceQuery, mapping);
            return new SearchPlan<TResult>(this, mapping,
                new SearchRequest(mapping.IndexName, "*", sourceQuery.Paging.Offset, 0, false, false),
                sourceQuery.Paging.Limit, condition, null, null, storeInCache, false, false, stages, project);
        }

        var projection = artifact || count ? null : BindProjection<TResult>(mapping, entity, query, storeInCache);
        if (nearest is not null && (count || projection?.Scores == true))
            throw new NotSupportedException("Valkey KNN does not support scalar Count or full-text score projection.");
        if (nearest is null && projection?.Distances == true)
            throw new NotSupportedException("A Valkey distance projection requires an active KNN query.");
        string? sort = null;
        var descending = false;
        if (nearest is not null)
        {
            if (sourceQuery.Sorting is [var distanceSort])
            {
                var body = distanceSort.SortExpression is { } sortExpression ? AggregateProjection.OrderKey(sortExpression) : null;
                if (body is not MethodCallExpression call || call.Method.DeclaringType != typeof(ValkeySearch) ||
                    call.Method.Name is not (nameof(ValkeySearch.Distance) or nameof(ValkeySearch.VectorDistance)))
                    throw new NotSupportedException("Valkey KNN supports ordering only by its native distance.");
                descending = distanceSort.Direction.ToString() is "Desc" or "Descending";
            }
            sort = "nextorm_distance";
        }
        else if (sourceQuery.Sorting is { Length: 1 } sorting)
        {
            var sortBody = sorting[0].SortExpression is { } sortExpression
                ? AggregateProjection.OrderKey(sortExpression) : null;
            if (sortBody is not MemberExpression { Expression: ParameterExpression } member ||
                mapping.Fields.FirstOrDefault(field => field.PropertyName == member.Member.Name) is not { Sortable: true } field)
                throw new NotSupportedException("Valkey Search ordering requires a mapped SORTABLE field.");
            sort = field.Alias;
            descending = sorting[0].Direction.ToString() is "Desc" or "Descending";
        }

        var returns = projection?.Returns ?? [];
        var jsonFields = mapping.StorageKind == ValkeyStorageKind.Json
            ? returns.Where(field => field.Path != "nextorm_distance").ToArray() : [];
        if (jsonFields.Length > 0)
        {
            JsonSearchFields.Validate(jsonFields);
            returns = returns.Where(field => field.Path == "nextorm_distance").ToArray();
        }
        var template = new SearchRequest(mapping.IndexName, "*", sourceQuery.Paging.Offset, 0,
            projection?.Scores == true, returns.Count == 0)
        {
            Sort = sort,
            Descending = descending,
            Returns = returns,
            JsonFields = jsonFields
        };
        return new SearchPlan<TResult>(this, mapping, template, artifact ? 1 : sourceQuery.Paging.Limit,
            condition, nearest, projection?.Materialize, storeInCache, artifact, count, null, null);
    }

    private BoundProjection<TResult> BindProjection<TResult>(
        BoundValkeyMapping mapping, Type entity, QueryCommand command, bool cache)
    {
        var expression = command.ProjectionExpression;
        BoundProjection<TResult> Bind()
        {
            var projection = new SearchProjection(mapping);
            var materialize = projection.Bind<TResult>(entity, expression);
            return new(materialize, projection.Returns, projection.Scores, projection.Distances);
        }
        if (!cache || (expression is not null && !ConstantFree.Test(expression)))
            return Bind();

        var key = (mapping, typeof(TResult), expression is null ? null : new ExpressionKey(expression, command));
        if (_projections.TryGetValue(key, out var compiled))
            return (BoundProjection<TResult>)compiled;
        var bound = Bind();
        return _projections.Count < 1_024
            ? (BoundProjection<TResult>)_projections.GetOrAdd(key, bound)
            : bound;
    }

    private sealed class ConstantFree : ExpressionVisitor
    {
        private bool _hasConstant;

        internal static bool Test(Expression expression)
        {
            var probe = new ConstantFree();
            probe.Visit(expression);
            return !probe._hasConstant;
        }

        protected override Expression VisitConstant(ConstantExpression node)
        {
            _hasConstant = true;
            return node;
        }
    }

    private sealed record BoundProjection<TResult>(
        Func<SearchRow, TResult> Materialize, IReadOnlyList<(string Path, string Alias)> Returns, bool Scores, bool Distances);

    private partial async IAsyncEnumerable<TResult> Read<TResult>(
        IPreparedQueryCommand<TResult> prepared, object?[]? args, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        cancellationToken.ThrowIfCancellationRequested();
        if (prepared is not SearchPlan<TResult> plan || !ReferenceEquals(plan.Owner, this))
            throw new InvalidOperationException("The prepared command does not belong to this Valkey context.");
        object? BindParameter(Expression expression) => ReadParameter(expression, args);
        var query = plan.Condition is null ? "*" : SearchPredicate.Render(
            plan.Condition, member => plan.Mapping.Fields.FirstOrDefault(f => f.PropertyName == member.Name)
                ?? throw new NotSupportedException($"Valkey index '{plan.Mapping.IndexName}' does not map '{member.Name}'."),
            BindParameter);
        var request = plan.Template with { Query = query };
        int? top = null;
        if (plan.Nearest is { } nearest)
        {
            if (nearest.Arguments[0] is not MemberExpression { Expression: ParameterExpression } vectorMember ||
                plan.Mapping.Fields.FirstOrDefault(field => field.PropertyName == vectorMember.Member.Name) is not
                     { Vector: { } options } field ||
                !string.Equals(options.ElementType, "FLOAT32", StringComparison.OrdinalIgnoreCase) ||
                BindParameter(nearest.Arguments[1]) is not ReadOnlyMemory<float> vector ||
                BindParameter(nearest.Arguments[2]) is not int k || k is < 1 or > 10_000)
                throw new NotSupportedException("Valkey KNN requires a mapped FLOAT32 field, vector and K in [1, 10000].");
            var fieldAlias = ValkeyGrammar.FieldName(field.Alias);
            top = k;
            request = request with
            {
                Query = FormattableString.Invariant($"({query})=>[KNN {k} @{fieldAlias} $nextorm_vector AS nextorm_distance]"),
                Vector = ValkeyGrammar.VectorBytes(vector.Span, options.Dimension)
            };
            if (request.Offset >= k)
            {
                if (plan.Exists)
                    yield return (TResult)(object)false;
                yield break;
            }
        }
        if (!plan.Cache || !_schemas.TryGetValue(plan.Mapping.IndexName, out var schema))
        {
            schema = await _transport.Schema(plan.Mapping.IndexName, cancellationToken).ConfigureAwait(false);
            plan.Mapping.ValidateSchema(schema);
            if (plan.Cache)
                _schemas.TryAdd(plan.Mapping.IndexName, schema);
        }
        else
            plan.Mapping.ValidateSchema(schema);

        if (plan.BindStages is { } bind)
        {
            var stages = bind(BindParameter);
            // Do not assume repeatable offset order for equal aggregate sort keys. Read one server
            // window and reserve a sentinel row for unbounded requests; never return a capped prefix.
            var size = plan.Limit == 0 ? 10_001 - request.Offset : plan.Limit;
            if (size <= 0 || (long)request.Offset + size > 10_001)
                throw new NotSupportedException("FT.AGGREGATE cannot complete the result inside the configured result window.");
            var page = await _transport.Aggregate(request.Index, query, stages, request.Offset, size, cancellationToken)
                .ConfigureAwait(false);
            if (plan.Limit == 0 && page.Count == size)
                throw new NotSupportedException("FT.AGGREGATE cannot complete the result inside the configured result window.");
            foreach (var row in page)
                yield return plan.MaterializeAggregate!(row);
            yield break;
        }
        if (plan.Count)
        {
            var page = await _transport.Search(request, cancellationToken).ConfigureAwait(false);
            yield return typeof(TResult) == typeof(int) ? (TResult)(object)checked((int)page.Total) : (TResult)(object)page.Total;
            yield break;
        }
        if (top is null && schema.SearchResultWindow == 0)
            throw new NotSupportedException("FT.SEARCH result retrieval is disabled by the Search server configuration.");
        var rows = await SearchWindows.Read(request, plan.Limit, 128,
            top is null ? schema.SearchResultWindow : 10_000, top,
            _transport.Search, cancellationToken).ConfigureAwait(false);
        if (plan.Exists)
        {
            yield return (TResult)(object)(rows.Count != 0);
            yield break;
        }
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return plan.Materialize!(row);
        }
    }

    private static object? ReadParameter(Expression expression, object?[]? args) => expression switch
    {
        ConstantExpression constant => constant.Value,
        NewArrayExpression { NodeType: ExpressionType.NewArrayInit } array =>
            array.Expressions.Select(item => ReadParameter(item, args)).ToArray(),
        MemberExpression { Member: FieldInfo field, Expression: { } owner } => field.GetValue(ReadParameter(owner, args)),
        MethodCallExpression call when call.Method.DeclaringType == typeof(SqlFunctions) &&
            call.Method.Name == nameof(SqlFunctions.Parameter) && call.Arguments is [ConstantExpression { Value: int index }]
            => args is not null && (uint)index < (uint)args.Length &&
                (args[index] is null ? !call.Type.IsValueType || Nullable.GetUnderlyingType(call.Type) is not null :
                    (Nullable.GetUnderlyingType(call.Type) ?? call.Type).IsInstanceOfType(args[index]))
                ? args[index] : throw new ArgumentException($"Missing or incorrectly typed Valkey positional parameter {index}."),
        _ => throw new NotSupportedException("Valkey Search supports literal values and captured fields in this predicate.")
    };

    private static MethodCallExpression? ExtractNearest(ref Expression? condition)
    {
        static bool IsNearest(Expression candidate) => candidate is MethodCallExpression call &&
            call.Method.DeclaringType == typeof(ValkeySearch) &&
            call.Method.Name is nameof(ValkeySearch.Nearest) or nameof(ValkeySearch.NearestVector);

        if (condition is null)
            return null;
        if (IsNearest(condition))
        {
            var only = (MethodCallExpression)condition;
            condition = null;
            return only;
        }
        if (condition is BinaryExpression { NodeType: ExpressionType.AndAlso } binary)
        {
            if (IsNearest(binary.Right))
            {
                condition = binary.Left;
                return (MethodCallExpression)binary.Right;
            }
            if (IsNearest(binary.Left))
            {
                condition = binary.Right;
                return (MethodCallExpression)binary.Left;
            }
        }
        return null;
    }

    private sealed record SearchPlan<TResult>(
        ValkeyDataContext Owner, BoundValkeyMapping Mapping, SearchRequest Template, int Limit,
        Expression? Condition, MethodCallExpression? Nearest, Func<SearchRow, TResult>? Materialize,
        bool Cache, bool Exists, bool Count,
        Func<Func<Expression, object?>, IReadOnlyList<string>>? BindStages,
        Func<IReadOnlyDictionary<string, object?>, TResult>? MaterializeAggregate) : IPreparedQueryCommand<TResult>;
}
