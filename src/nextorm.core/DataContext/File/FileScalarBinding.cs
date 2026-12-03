using System.Linq.Expressions;

namespace NextORM.Core;

internal sealed class FileScalarBinding(bool evaluate, CancellationToken cancellationToken) : ExpressionVisitor
{
    internal static void Validate(LambdaExpression expression) => new FileScalarBinding(false, default).Visit(expression);

    internal static Expression<TDelegate> Bind<TDelegate>(Expression<TDelegate> expression, CancellationToken token) =>
        (Expression<TDelegate>)new FileScalarBinding(true, token).Visit(expression);

    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (node.Object is null || !node.Object.Type.IsGenericType ||
            node.Object.Type.GetGenericTypeDefinition() != typeof(FileQuery<>))
            return base.VisitMethodCall(node);

        if (node.Method.Name != nameof(FileQuery<object>.Average) || node.Arguments.Count != 1 ||
            node.Arguments[0] is not UnaryExpression { Operand: LambdaExpression selector })
            throw new NotSupportedException("Only independent scalar file averages are supported inside file expressions.");

        var scope = new FreeParameterDetector();
        scope.Visit(node.Object);
        scope.Visit(selector);
        if (scope.HasFreeParameter)
            throw new NotSupportedException("Correlated file subqueries are not supported.");
        Validate(selector);
        if (!evaluate)
            return node;

        cancellationToken.ThrowIfCancellationRequested();
        var parameters = node.Method.GetParameters();
        var overload = node.Object.Type.GetMethod(node.Method.Name, [parameters[0].ParameterType, typeof(CancellationToken)])!;
        var call = Expression.Call(node.Object, overload, node.Arguments[0], Expression.Constant(cancellationToken));
        decimal result = Expression.Lambda<Func<decimal>>(call).Compile()();
        return Expression.Constant(result);
    }

    private sealed class FreeParameterDetector : ExpressionVisitor
    {
        private readonly HashSet<ParameterExpression> _bound = [];
        internal bool HasFreeParameter { get; private set; }

        protected override Expression VisitLambda<TDelegate>(Expression<TDelegate> node)
        {
            foreach (var parameter in node.Parameters)
                _bound.Add(parameter);
            Visit(node.Body);
            foreach (var parameter in node.Parameters)
                _bound.Remove(parameter);
            return node;
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            HasFreeParameter |= !_bound.Contains(node);
            return node;
        }
    }
}
