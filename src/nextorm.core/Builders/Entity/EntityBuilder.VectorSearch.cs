using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

/// <content>Provider-independent nearest-neighbor query entry point.</content>
public partial class EntityBuilder<TEntity>
{
    private static readonly MethodInfo VectorDistanceMethod =
        typeof(SqlFunctions).GetMethod(nameof(SqlFunctions.VectorDistance))!;
    private static readonly MethodInfo VectorSearchDistanceMethod =
        typeof(SqlFunctions).GetMethod(nameof(SqlFunctions.VectorSearchDistance), BindingFlags.Static | BindingFlags.NonPublic)!;
    private static readonly MethodInfo ColumnMethod =
        typeof(SqlFunctions).GetMethod(nameof(SqlFunctions.Column))!;
    private static readonly MethodInfo VectorSearchEuclideanProjectionMethod =
        typeof(SqlFunctions).GetMethod(
            nameof(SqlFunctions.VectorSearchEuclideanProjection), BindingFlags.Static | BindingFlags.NonPublic)!;

    /// <summary>Searches for the nearest rows using exact distance.</summary>
    /// <typeparam name="TVector">The vector property type.</typeparam>
    /// <param name="vectorSelector">Selects the vector property on each entity.</param>
    /// <param name="queryVector">The vector to search near.</param>
    /// <param name="metric">The distance metric. Lower distances are nearer.</param>
    /// <param name="topK">The positive maximum number of neighbors to return.</param>
    /// <returns>A query of entities paired with their computed distance.</returns>
    public QueryCommand<VectorSearchResult<TEntity>> VectorSearch<TVector>(
        Expression<Func<TEntity, TVector>> vectorSelector, TVector queryVector,
        VectorDistanceMetric metric, int topK)
        where TVector : IVectorValue =>
        VectorSearch(vectorSelector, queryVector, metric, topK, VectorSearchMode.Exact);

    /// <summary>
    /// Searches this entity query for its <paramref name="topK"/> nearest rows, ordered by the
    /// selected vector-distance metric.
    /// </summary>
    /// <typeparam name="TVector">The vector property type.</typeparam>
    /// <param name="vectorSelector">Selects the vector property on each entity.</param>
    /// <param name="queryVector">The vector to search near.</param>
    /// <param name="metric">The distance metric. Lower distances are nearer.</param>
    /// <param name="topK">The positive maximum number of neighbors to return.</param>
    /// <param name="mode">The requested exact or approximate search mode.</param>
    /// <returns>A query of entities paired with their computed distance.</returns>
    /// <remarks>
    /// The source query's filtering and source modifiers are preserved, while its prior ordering and
    /// paging are replaced by distance ascending and <paramref name="topK"/>. PostgreSQL uses pgvector's
    /// distance functions for <see cref="VectorSearchMode.Exact"/>, which cannot use HNSW/IVFFlat
    /// distance-operator indexes, and distance operators for <see cref="VectorSearchMode.Approximate"/>,
    /// which are eligible for those indexes. SQL Server emits <paramref name="topK"/> as a literal and
    /// uses <c>VECTOR_DISTANCE</c> for exact search or the context's explicitly selected
    /// <c>VECTOR_SEARCH</c> grammar for approximate search.
    /// Valkey uses the indexed field's metric and algorithm and requires them to match the request.
    /// ClickHouse uses <c>cosineDistance</c>/<c>L2Distance</c>/negated <c>dotProduct</c>; exact search
    /// wraps the native call so it cannot engage a <c>vector_similarity</c> index, approximate search
    /// keeps the bare call for an unfiltered direct-table query with a matching index, and a filtered
    /// or <c>DotProduct</c> approximate request is refused by metric and mode. For an approximate
    /// Euclidean custom selector referencing only key columns, the projection (never the ORDER BY)
    /// recomputes the true distance in Float64 so it is correct whether or not the L2 index
    /// substitutes its internal squared distance.
    /// The mode does not rewrite the query into a different metric or result semantics.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="vectorSelector"/> or <paramref name="queryVector"/> is null.</exception>
    /// <exception cref="ArgumentException">The query vector has no dimensions, or an enum value is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="topK"/> is not positive in exact mode; approximate mode reports this condition as <see cref="InvalidOperationException"/>.</exception>
    public QueryCommand<VectorSearchResult<TEntity>> VectorSearch<TVector>(
        Expression<Func<TEntity, TVector>> vectorSelector,
        TVector queryVector,
        VectorDistanceMetric metric,
        int topK,
        VectorSearchMode mode)
        where TVector : IVectorValue =>
        VectorSearch(vectorSelector, queryVector, metric, topK,
            (entity, distance) => new VectorSearchResult<TEntity>(entity, distance), mode);

    /// <summary>Projects the nearest rows and their distances without loading the entire entity.</summary>
    /// <typeparam name="TVector">The vector property type.</typeparam>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="vectorSelector">Selects the vector property on each entity.</param>
    /// <param name="queryVector">The vector to search near.</param>
    /// <param name="metric">The distance metric. Lower distances are nearer.</param>
    /// <param name="topK">The positive maximum number of neighbors to return.</param>
    /// <param name="resultSelector">Projects each matching entity and its distance.</param>
    /// <param name="mode">The requested exact or approximate search mode.</param>
    /// <returns>A query ordered by ascending distance, with at most <paramref name="topK"/> results.</returns>
    public QueryCommand<TResult> VectorSearch<TVector, TResult>(
        Expression<Func<TEntity, TVector>> vectorSelector,
        TVector queryVector,
        VectorDistanceMetric metric,
        int topK,
        Expression<Func<TEntity, double?, TResult>> resultSelector,
        VectorSearchMode mode)
        where TVector : IVectorValue
    {
        if (DataProvider is InMemoryDataContext)
            throw new NotSupportedException(
                "Vector distance and nearest-neighbor search are not supported by the InMemoryDialect provider.");

        ArgumentNullException.ThrowIfNull(vectorSelector);
        ArgumentNullException.ThrowIfNull(queryVector);
        ArgumentNullException.ThrowIfNull(resultSelector);
        if (queryVector.Dimensions <= 0)
            throw new ArgumentException("The query vector must have at least one dimension.", nameof(queryVector));
        if (topK <= 0 && mode == VectorSearchMode.Approximate)
            throw new InvalidOperationException("The approximate vector-search top-k value must be positive.");
        if (topK <= 0)
            throw new ArgumentOutOfRangeException(nameof(topK), topK, "The nearest-neighbor top-k value must be positive.");
        if (metric is not (VectorDistanceMetric.Cosine or VectorDistanceMetric.Euclidean or VectorDistanceMetric.DotProduct))
            throw new ArgumentException("The vector distance metric is not supported by the unified vector-search API.", nameof(metric));
        if (mode is not (VectorSearchMode.Exact or VectorSearchMode.Approximate))
            throw new ArgumentException("The vector search mode must be Exact or Approximate.", nameof(mode));

        var dialect = (DataProvider as DataContext)?.Dialect;
        var sqlServerApproximate = mode == VectorSearchMode.Approximate
            && dialect?.SqlServerFunctions is not null;
        var clickHouseApproximate = mode == VectorSearchMode.Approximate
            && dialect is not null
            && SqlSourceRenderer.IsClickHouseDialect(dialect);

        if (clickHouseApproximate)
        {
            if (metric == VectorDistanceMetric.DotProduct)
                throw new NotSupportedException(
                    $"ClickHouse vector search metric '{metric}' with mode '{mode}' is not supported: " +
                    "the ClickHouse 25.8 vector_similarity index supports only cosineDistance and L2Distance, " +
                    "so a dotProduct index search has no eligible ANN form on the pinned baseline. Use mode 'Exact' for DotProduct.");

            var hasSourceFilter = _condition is not null
                || _preWhere is not null
                || (_dataProvider is not null && QueryFilterResolver.GetFilters(typeof(TEntity), _filterScope, _dataProvider).Count > 0);
            var hasComplexSource = _query is not null
                || _joins is { Count: > 0 }
                || _group is not null
                || _having is not null
                || IsDistinct
                || (_from is not null && (_from.SubQuery is not null || _from.TableFunction is not null
                    || _from.RawSqlSource is not null || _from.Pivot is not null || _from.TableExpressionOverride is not null));
            if (hasSourceFilter || hasComplexSource)
                throw new NotSupportedException(
                    $"ClickHouse vector search metric '{metric}' with mode '{mode}' is not supported with source filters or a complex source: " +
                    "ClickHouse would post-filter the ANN candidates or fall back to a brute-force pre-filter scan, neither of which is " +
                    "approximate support with filters applied before topK. Use mode 'Exact' for a filtered search, or run the unfiltered " +
                    "approximate search against a table with a matching vector_similarity index.");
        }

        if (sqlServerApproximate)
        {
            if (_sorting is not null)
                throw new InvalidOperationException("SQL Server approximate VECTOR_SEARCH owns ORDER BY distance ascending; a user OrderBy cannot be combined with it.");
            if (Paging.Limit > 0 || Paging.Offset > 0)
                throw new InvalidOperationException("SQL Server approximate VECTOR_SEARCH owns TOP (@k); existing paging cannot be combined with it.");
            if (_query is not null || _joins is { Count: > 0 } || _group is not null || _having is not null || IsDistinct)
                throw new NotSupportedException("SQL Server approximate VECTOR_SEARCH requires a direct entity-table source without joins, grouping, DISTINCT, or a derived query.");
        }

        // k-NN owns its primary order and page. Preserve the source filters and shape.
        var search = Clone();
        search._sorting = null;
        search.Paging.Limit = topK;
        search.Paging.Offset = 0;
        var parameter = vectorSelector.Parameters[0];
        if (DataProvider is IVectorSearchProvider provider)
        {
            var (predicate, nativeDistance) = provider.CreateVectorSearch(vectorSelector, queryVector, metric, topK, mode);
            search = search.Where(Expression.Lambda<Func<TEntity, bool>>(predicate, parameter));
            return SelectVectorResults(search, parameter, nativeDistance, resultSelector);
        }

        Expression<Func<TVector>> queryVectorParameter = () => queryVector;
        var vectorDistance = Expression.Call(
            VectorDistanceMethod.MakeGenericMethod(typeof(TVector)),
            vectorSelector.Body,
            queryVectorParameter.Body,
            Expression.Constant(metric));
        var vectorSearchDistance = Expression.Call(
            VectorSearchDistanceMethod.MakeGenericMethod(typeof(TVector)),
            vectorSelector.Body,
            queryVectorParameter.Body,
            Expression.Constant(metric),
            Expression.Constant(mode));
        var distance = sqlServerApproximate
            ? Expression.Call(
                ColumnMethod.MakeGenericMethod(typeof(double?)),
                Expression.Convert(parameter, typeof(object)),
                Expression.Constant("distance"))
            : vectorSearchDistance;
        if (sqlServerApproximate)
        {
            var (tableName, columnName) = ResolveApproximateVectorSource(vectorSelector.Body);
            search._from = new FromExpression(TableFunctionExpression.CreateApproximateVectorSearch(
                tableName,
                columnName,
                (MethodCallExpression)vectorDistance,
                queryVectorParameter.Body,
                GetSqlServerMetric(metric),
                Expression.Constant(topK),
                typeof(TEntity)));
            search._table = null;
            search._tableNameOverride = null;
            search._schemaOverride = null;
            search._databaseOverride = null;
            search._serverOverride = null;
        }

        // ClickHouse approximate Euclidean correction (defects
        // 631-ANN-EUCLIDEAN-SELECTOR-DISTANCE / 631-ANN-EUCLIDEAN-SELECTOR-NOSUBSTITUTION):
        // when the vector_similarity L2 index serves an approximate query, an index-only
        // projection (custom selector referencing only key columns, plus the distance) returns
        // the index-internal SQUARED distance for the bare L2Distance projection. The earlier
        // sqrt(...) correction fixed that indexed shape but corrupted the same query when no
        // index substituted (plain table: sqrt(true L2)). The projection occurrence therefore
        // uses the exact Float64 form (VectorSearchEuclideanProjection marker, rendered as
        // L2Distance over toFloat64(arrayMap(...)) operands), which ClickHouse always evaluates
        // as true L2 — indexed or not. The ORDER BY occurrence stays the bare parameterized
        // call so the index still engages. The default result selector never takes this branch
        // (full entity projection recomputes true L2 already), and selectors touching non-key
        // columns likewise keep the bare projection, so correct values are never transformed.
        Expression? projectionDistance = null;
        if (clickHouseApproximate
            && metric == VectorDistanceMetric.Euclidean
            && !IsDefaultVectorSearchSelector(resultSelector)
            && SelectorReferencesOnlyKeyProperties(resultSelector))
        {
            projectionDistance = Expression.Call(
                VectorSearchEuclideanProjectionMethod.MakeGenericMethod(typeof(TVector)),
                vectorSelector.Body,
                queryVectorParameter.Body);
        }

        return SelectVectorResults(search, parameter, distance, resultSelector, projectionDistance);
    }

    // True when the selector is the library's own default `(entity, distance) => new
    // VectorSearchResult<TEntity>(entity, distance)` shape (see the overload without a
    // selector): the full entity is projected, so ClickHouse recomputes the distance from
    // the fetched row and no index-distance correction applies.
    private static bool IsDefaultVectorSearchSelector<TResult>(
        Expression<Func<TEntity, double?, TResult>> resultSelector)
        => resultSelector.Body is NewExpression
        {
            Type: var type,
            Arguments: [var entityArg, var distanceArg],
        }
        && type == typeof(VectorSearchResult<TEntity>)
        && entityArg == resultSelector.Parameters[0]
        && distanceArg == resultSelector.Parameters[1];

    // True when a custom selector references no entity property besides key properties (or
    // no entity property at all): the projection can then be served from the primary-key /
    // vector index without reading the embedding column, which is exactly the shape in
    // which ClickHouse returns the L2 index-internal squared distance. A selector touching
    // any non-key property (including the vector column) forces a row read and recomputation
    // of the true distance, so no correction applies. Unprovable shapes (missing metadata,
    // entity-rooted method calls) conservatively return false.
    private static bool SelectorReferencesOnlyKeyProperties<TResult>(
        Expression<Func<TEntity, double?, TResult>> resultSelector)
    {
        var collector = new EntityAccessCollector(resultSelector.Parameters[0]);
        collector.Visit(resultSelector.Body);
        if (collector.HasOtherAccess)
            return false;

        if (!DataContextCache.Metadata.TryGetValue(typeof(TEntity), out var metadata))
            return false;

        var keyProperties = metadata.Properties
            .Where(property => property.IsKey)
            .Select(property => property.PropertyInfo)
            .ToArray();
        return collector.Properties.All(property =>
            keyProperties.Any(key => MemberInfoExtensions.SameProperty(key, property)));
    }

    private sealed class EntityAccessCollector(ParameterExpression entity) : ExpressionVisitor
    {
        public HashSet<PropertyInfo> Properties { get; } = [];

        public bool HasOtherAccess { get; private set; }

        protected override Expression VisitMember(MemberExpression node)
        {
            if (RootIsEntity(node))
            {
                if (node.Member is PropertyInfo property)
                    Properties.Add(property);
                else
                    HasOtherAccess = true;
            }

            return base.VisitMember(node);
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Object is not null && RootIsEntity(node.Object))
                HasOtherAccess = true;

            return base.VisitMethodCall(node);
        }

        private bool RootIsEntity(Expression expression)
        {
            while (expression is MemberExpression member)
                expression = member.Expression!;

            while (expression is MethodCallExpression call && call.Object is not null)
                expression = call.Object;

            return expression == entity;
        }
    }

    private static QueryCommand<TResult> SelectVectorResults<TResult>(
        EntityBuilder<TEntity> search, ParameterExpression entity, Expression distance,
        Expression<Func<TEntity, double?, TResult>> resultSelector, Expression? projectionDistance = null)
    {
        var body = JoinIntoSpecHelpers.ReplaceParameter(resultSelector.Body, resultSelector.Parameters[0], entity);
        body = JoinIntoSpecHelpers.ReplaceParameter(body, resultSelector.Parameters[1], projectionDistance ?? distance);
        var order = Expression.Lambda<Func<TEntity, object?>>(Expression.Convert(distance, typeof(object)), entity);
        return search.OrderBy(order).Select(Expression.Lambda<Func<TEntity, TResult>>(body, entity));
    }

    private (string TableName, string ColumnName) ResolveApproximateVectorSource(Expression vectorSelector)
    {
        var dialect = (DataProvider as DataContext)?.Dialect
            ?? throw new NotSupportedException("SQL Server approximate VECTOR_SEARCH requires a provider backed by DataContext.");

        if (TypeFacts.UnwrapConvert(vectorSelector) is not MemberExpression { Member: PropertyInfo property })
            throw new NotSupportedException("SQL Server approximate VECTOR_SEARCH requires a direct mapped vector property.");

        var source = _from;
        if (source is not null
            && (source.Table is null || source.TableFunction is not null || source.SubQuery is not null
                || source.RawSqlSource is not null || source.TableExpressionOverride is not null))
            throw new NotSupportedException("SQL Server approximate VECTOR_SEARCH requires a physical entity-table source.");

        if (!DataContextCache.Metadata.TryGetValue(typeof(TEntity), out var metadata))
            throw new InvalidOperationException($"Entity metadata for '{typeof(TEntity).Name}' is unavailable for SQL Server approximate VECTOR_SEARCH.");

        var tableName = _table ?? source?.Table ?? metadata.TableName ?? typeof(TEntity).Name;
        var tableNameOverride = _tableNameOverride ?? source?.TableNameOverride;
        var schemaOverride = _schemaOverride ?? source?.SchemaOverride;
        var databaseOverride = _databaseOverride ?? source?.DatabaseOverride;
        var serverOverride = _serverOverride ?? source?.ServerOverride;

        if (tableNameOverride is not null)
            tableName = tableNameOverride;
        else if (_table is null && source?.Table is null && metadata.IsTableNameAuto && NamingConvention is { } namingConvention)
            tableName = namingConvention.TableName(tableName, typeof(TEntity).IsInterface);
        else if (source is { IsAutoMapped: true } && NamingConvention is { } sourceNamingConvention)
            tableName = sourceNamingConvention.TableName(tableName, source.SourceIsInterface);

        var isSqlServer = dialect.SqlServerFunctions is not null;
        var hasQualifiedTableName = tableName.Contains('.', StringComparison.Ordinal);
        var effectiveSchema = schemaOverride ?? (isSqlServer && !hasQualifiedTableName ? "dbo" : null);
        if (serverOverride is not null || databaseOverride is not null || effectiveSchema is not null)
            tableName = dialect.MakeQualifiedTableName(serverOverride, databaseOverride, effectiveSchema, tableName);

        var propertyMetadata = metadata.Properties.FirstOrDefault(item => item.PropertyInfo == property)
            ?? throw new NotSupportedException($"The vector property '{property.Name}' is not mapped for SQL Server approximate VECTOR_SEARCH.");
        var columnName = propertyMetadata.ColumnName;
        if (propertyMetadata.IsColumnNameAuto && NamingConvention is { } columnNamingConvention)
            columnName = columnNamingConvention.ColumnName(property.Name);
        columnName ??= property.Name;

        return (tableName, columnName);
    }

    private static string GetSqlServerMetric(VectorDistanceMetric metric)
        => metric switch
        {
            VectorDistanceMetric.Cosine => "cosine",
            VectorDistanceMetric.DotProduct => "dot",
            VectorDistanceMetric.Euclidean => "euclidean",
            _ => throw new NotSupportedException($"The vector distance metric '{metric}' is not supported by SQL Server.")
        };
}
