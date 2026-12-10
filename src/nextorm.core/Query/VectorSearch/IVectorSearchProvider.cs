using System.Linq.Expressions;

namespace NextORM.Core;

internal interface IVectorSearchProvider
{
    (Expression Predicate, Expression Distance) CreateVectorSearch(
        LambdaExpression vectorSelector, IVectorValue queryVector,
        VectorDistanceMetric metric, int topK, VectorSearchMode mode);
}
