using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

namespace NextORM.Core;

// ExpressionVisitor visits the declared parameters by index without materializing
// lambda.Parameters. Ignore the body: a free parameter is not a declaration.
internal sealed class LambdaParameterReader : ExpressionVisitor
{
    [ThreadStatic] private static LambdaParameterReader? _reader;
    private ParameterExpression? _parameter;
    private int _count;

    internal static Type? FirstType(LambdaExpression? lambda)
    {
        if (lambda is null)
            return null;

        // Preserve the first declared parameter for multi-parameter projections.
        return Single(lambda)?.Type
            ?? (lambda.Parameters.Count > 0 ? lambda.Parameters[0].Type : null);
    }

    internal static ParameterExpression? Single(LambdaExpression lambda)
    {
        // A parameter body would be indistinguishable from a declaration in Visit.
        if (lambda.Body is ParameterExpression)
            return lambda.Parameters.Count == 1 ? lambda.Parameters[0] : null;

        var reader = _reader ??= new LambdaParameterReader();
        return reader.Read(lambda);
    }

    private ParameterExpression? Read(LambdaExpression lambda)
    {
        try
        {
            base.Visit(lambda);
            return _count == 1 ? _parameter : null;
        }
        finally
        {
            _parameter = null;
            _count = 0;
        }
    }

    [return: NotNullIfNotNull(nameof(node))]
    public override Expression? Visit(Expression? node)
    {
        if (node is ParameterExpression parameter)
        {
            _parameter = parameter;
            _count++;
        }

        return node;
    }
}
