using System.Linq.Expressions;

namespace NextORM.Core;

internal sealed class FileScalarBinding(bool evaluate, CancellationToken cancellationToken) : ExpressionVisitor
{
    internal static void Validate(LambdaExpression expression) => new FileScalarBinding(false, default).Visit(expression);

    internal static Expression<TDelegate> Bind<TDelegate>(Expression<TDelegate> expression, CancellationToken token) =>
        (Expression<TDelegate>)new FileScalarBinding(true, token).Visit(expression);

    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (node.Method.DeclaringType == typeof(EntityBuilderExtensions)
            && node.Method.Name == nameof(EntityBuilderExtensions.Avg)
            && node.Arguments is [var source, UnaryExpression { Operand: LambdaExpression average }])
        {
            ValidateIndependent(source, average);
            if (!evaluate)
                return node;

            cancellationToken.ThrowIfCancellationRequested();
            var build = Expression.Lambda<Func<IAggregateProjectionHost>>(
                Expression.Convert(source, typeof(IAggregateProjectionHost))).Compile();
            var builder = build() ?? throw SourceDataContext.Unsupported();
            var aggregate = Expression.Call(CommonFunctions.SQLExpression,
                CommonFunctions.AverageMethodFor(average.ReturnType), average.Body);
            var command = builder.SelectAggregateProjection(Expression.Lambda(aggregate, average.Parameters), node.Type);
            if (command.DataContext is not FileDataContext context)
                throw new NotSupportedException("An independent file average must query a file provider.");

            var prepared = context.PrepareSource<object?>(command, streaming: false, cancellationToken);
            var value = context.ExecuteScalar(prepared, null, throwIfNull: false, cancellationToken).GetAwaiter().GetResult();
            return value is null ? Expression.Default(node.Type) : Expression.Convert(Expression.Constant(value), node.Type);
        }

        if (node.Method.DeclaringType == typeof(CommonFunctions) || node.Method.DeclaringType == typeof(EntityBuilderExtensions)
            || node.Object?.Type.IsGenericType == true && node.Object.Type.GetGenericTypeDefinition() == typeof(EntityBuilder<>))
            throw new NotSupportedException("Only independent scalar file averages are supported inside file expressions.");

        if (node.Object is null || !node.Object.Type.IsGenericType ||
            node.Object.Type.GetGenericTypeDefinition() != typeof(FileQuery<>))
            return base.VisitMethodCall(node);

        if (node.Method.Name != nameof(FileQuery<object>.Average) || node.Arguments.Count != 1 ||
            node.Arguments[0] is not UnaryExpression { Operand: LambdaExpression selector })
            throw new NotSupportedException("Only independent scalar file averages are supported inside file expressions.");

        ValidateIndependent(node.Object, selector);
        if (!evaluate)
            return node;

        cancellationToken.ThrowIfCancellationRequested();
        var parameters = node.Method.GetParameters();
        var overload = node.Object.Type.GetMethod(node.Method.Name, [parameters[0].ParameterType, typeof(CancellationToken)])!;
        var call = Expression.Call(node.Object, overload, node.Arguments[0], Expression.Constant(cancellationToken));
        decimal result = Expression.Lambda<Func<decimal>>(call).Compile()();
        return Expression.Constant(result);
    }

    private static void ValidateIndependent(Expression source, LambdaExpression selector)
    {
        var scope = new FreeParameterDetector();
        scope.Visit(source);
        scope.Visit(selector);
        if (scope.HasFreeParameter)
            throw new NotSupportedException("Correlated file subqueries are not supported.");
        Validate(selector);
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
