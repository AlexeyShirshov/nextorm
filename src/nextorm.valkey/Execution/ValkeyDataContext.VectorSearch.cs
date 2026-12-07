using System.Linq.Expressions;
using System.Reflection;
using NextORM.Core;

namespace NextORM.Valkey;

public sealed partial class ValkeyDataContext : IVectorSearchProvider
{
    private static readonly MethodInfo NearestVectorMethod =
        typeof(ValkeySearch).GetMethod(nameof(ValkeySearch.NearestVector), BindingFlags.Static | BindingFlags.NonPublic)!;
    private static readonly MethodInfo VectorDistanceMethod =
        typeof(ValkeySearch).GetMethod(nameof(ValkeySearch.VectorDistance), BindingFlags.Static | BindingFlags.NonPublic)!;

    (Expression Predicate, Expression Distance) IVectorSearchProvider.CreateVectorSearch(
        LambdaExpression vectorSelector, IVectorValue queryVector,
        VectorDistanceMetric metric, int topK, VectorSearchMode mode)
    {
        if (queryVector is not Vector vector)
            throw new NotSupportedException("Valkey VectorSearch requires NextORM.Core.Vector.");
        if (topK > 10_000)
            throw new ArgumentOutOfRangeException(nameof(topK), topK, "Valkey KNN supports at most 10000 neighbors.");
        if (vectorSelector.Body is not MemberExpression
            { Expression: ParameterExpression owner, Member: PropertyInfo property }
            || owner != vectorSelector.Parameters[0])
            throw new NotSupportedException("Valkey VectorSearch requires a direct mapped vector property.");
        var mapping = GetMapping(owner.Type);
        if (mapping.Fields.FirstOrDefault(field => field.PropertyName == property.Name)?.Vector is not { } options)
            throw new NotSupportedException($"Valkey index '{mapping.IndexName}' does not map '{property.Name}' as a vector.");

        var indexMetric = metric switch
        {
            VectorDistanceMetric.Cosine => "COSINE",
            VectorDistanceMetric.Euclidean => "L2",
            VectorDistanceMetric.DotProduct => "IP",
            _ => throw new ArgumentOutOfRangeException(nameof(metric))
        };
        if (!string.Equals(options.Metric, indexMetric, StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException($"Valkey VectorSearch metric '{metric}' requires a {indexMetric} index field; '{property.Name}' uses {options.Metric}.");
        var algorithm = mode == VectorSearchMode.Exact ? "FLAT" : "HNSW";
        if (!string.Equals(options.Algorithm, algorithm, StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException($"Valkey VectorSearch mode '{mode}' requires a {algorithm} index field; '{property.Name}' uses {options.Algorithm}.");
        if (vector.Dimensions != options.Dimension)
            throw new ArgumentException($"Valkey vector field '{property.Name}' requires {options.Dimension} coordinates.", nameof(queryVector));

        var query = new ReadOnlyMemory<float>(vector.ToArray());
        return (Expression.Call(NearestVectorMethod, vectorSelector.Body, Expression.Constant(query), Expression.Constant(topK)),
            Expression.Call(VectorDistanceMethod, Expression.Constant(metric)));
    }
}
