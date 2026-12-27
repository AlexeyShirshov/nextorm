namespace NextORM.Core;

public static partial class SqlFunctions
{
    /// <summary>
    /// Computes the distance between two vectors using the selected metric. This method is a marker
    /// intended for query expressions; the provider translates it to its native distance operation.
    /// </summary>
    /// <typeparam name="TVector">The provider-independent or provider-specific vector value type.</typeparam>
    /// <param name="left">The vector column or value being measured.</param>
    /// <param name="right">The query vector.</param>
    /// <param name="metric">The distance metric.</param>
    /// <returns>The distance, or SQL NULL when either operand is NULL.</returns>
    /// <remarks>
    /// PostgreSQL translates the metrics to pgvector's <c>&lt;=&gt;</c> cosine,
    /// <c>&lt;-&gt;</c> Euclidean, or <c>&lt;#&gt;</c> negative-inner-product operator. SQL Server 2025+
    /// translates them to <c>VECTOR_DISTANCE('cosine'|'euclidean'|'dot', ...)</c>; SQL Server's
    /// <c>dot</c> metric is the negative inner product, so smaller distances remain nearer.
    /// ClickHouse translates them to <c>cosineDistance</c>, <c>L2Distance</c> and negated
    /// <c>dotProduct</c>. Providers without vector-distance support reject the call during query preparation.
    /// </remarks>
    public static double? VectorDistance<TVector>(TVector left, TVector right, VectorDistanceMetric metric)
        where TVector : IVectorValue => default!;

    /// <summary>Translation marker used by the unified nearest-neighbor query to preserve its selected mode.</summary>
    /// <typeparam name="TVector">The provider-independent or provider-specific vector value type.</typeparam>
    /// <param name="left">The vector column being measured.</param>
    /// <param name="right">The query vector.</param>
    /// <param name="metric">The distance metric.</param>
    /// <param name="mode">The requested nearest-neighbor search mode.</param>
    /// <returns>The distance expression selected by the provider and search mode.</returns>
    internal static double? VectorSearchDistance<TVector>(
        TVector left,
        TVector right,
        VectorDistanceMetric metric,
        VectorSearchMode mode)
        where TVector : IVectorValue => default!;

    /// <summary>
    /// Translation marker for a ClickHouse approximate-Euclidean <c>VectorSearch</c> projection
    /// that must recompute the true Euclidean distance in Float64. Unlike the bare
    /// <c>L2Distance</c> call, the <c>arrayMap(x -&gt; toFloat64(x), ...)</c> operand form is never
    /// served the index-internal squared distance, so the value is correct whether or not a
    /// <c>vector_similarity</c> index substitutes its internal distance (defects
    /// 631-ANN-EUCLIDEAN-SELECTOR-DISTANCE / 631-ANN-EUCLIDEAN-SELECTOR-NOSUBSTITUTION).
    /// Constructed only by the VectorSearch builder for the discriminated custom-selector
    /// shape; the ORDER BY occurrence keeps the bare index-matching call.
    /// </summary>
    /// <typeparam name="TVector">The provider-independent or provider-specific vector value type.</typeparam>
    /// <param name="left">The vector column being measured.</param>
    /// <param name="right">The query vector.</param>
    /// <returns>The true Euclidean distance expression.</returns>
    internal static double? VectorSearchEuclideanProjection<TVector>(
        TVector left,
        TVector right)
        where TVector : IVectorValue => default!;
}
