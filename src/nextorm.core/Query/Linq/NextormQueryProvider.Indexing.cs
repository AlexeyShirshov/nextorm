using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace NextORM.Core;

internal sealed partial class NextormQueryProvider<TEntity>
{
    private static readonly MethodInfo IndexDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<(int Index, TEntity Item)>>>)
            (rows => Queryable.Index(rows))).Body).Method.GetGenericMethodDefinition();

    private static readonly MethodInfo SelectIndexedDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.Select(rows, (row, index) => row))).Body).Method.GetGenericMethodDefinition();

    private static readonly MethodInfo WhereIndexedDefinition =
        ((MethodCallExpression)((Expression<Func<IQueryable<TEntity>, IQueryable<TEntity>>>)
            (rows => Queryable.Where(rows, (row, index) => true))).Body).Method.GetGenericMethodDefinition();

    private static bool IsIndexCall(Expression expression) =>
        expression is MethodCallExpression call && IsOperator(call, IndexDefinition);

    private static LambdaExpression? GetLambda(Expression expression) =>
        expression is UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression lambda }
            ? lambda
            : null;

    private IQueryable<TResult> CreateIndexQuery<TResult>(MethodCallExpression call)
    {
        var sourceType = call.Method.GetGenericArguments()[0];
        var expected = typeof(ValueTuple<,>).MakeGenericType(typeof(int), sourceType);
        if (typeof(TResult) != expected)
            throw UnsupportedShape();

        var create = typeof(NextormQueryProvider<TEntity>)
            .GetMethod(nameof(CreateIndexQueryCore), BindingFlags.NonPublic | BindingFlags.Instance)!
            .MakeGenericMethod(sourceType);
        return (IQueryable<TResult>)InvokeTranslation(create, [call])!;
    }

    private IQueryable CreateIndexQueryBoxed(MethodCallExpression call)
    {
        var sourceType = call.Method.GetGenericArguments()[0];
        var create = typeof(NextormQueryProvider<TEntity>)
            .GetMethod(nameof(CreateIndexQueryCore), BindingFlags.NonPublic | BindingFlags.Instance)!
            .MakeGenericMethod(sourceType);
        return (IQueryable)InvokeTranslation(create, [call])!;
    }

    private IndexQuery<TSource> CreateIndexQueryCore<TSource>(MethodCallExpression call) => new(this, call);

    /// <summary>
    /// Invokes a closed translation method and lets its typed refusal (for example the engine's
    /// unsupported-shape <see cref="NotSupportedException"/>) reach the caller as itself instead of a
    /// reflection wrapper.
    /// </summary>
    private object? InvokeTranslation(MethodInfo method, object?[] args)
    {
        try
        {
            return method.Invoke(this, args);
        }
        catch (TargetInvocationException invocation) when (invocation.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(invocation.InnerException).Throw();
            throw;
        }
    }

    private QueryCommand<IndexedRow<TSource>> TranslateIndexCommand<TSource>(MethodCallExpression call)
    {
        var source = TranslateCommandSource<TSource>(call.Arguments[0], out _);
        return source.Index();
    }

    /// <summary>
    /// Translates an indexed <c>Queryable.Select</c>: the LINQ index is 0-based, the engine index is
    /// 1-based, so the provider maps <c>i</c> to <c>engineIndex - 1</c>. When the source is the
    /// provider's <c>Queryable.Index()</c> shape, the tuple members are bound directly to the engine
    /// entity/index values so no carrier is materialized between the two operators.
    /// </summary>
    private QueryCommand<TResult> TranslateIndexedProjection<TResult>(
        MethodCallExpression call, LambdaExpression selector, out bool isEmpty)
    {
        var sourceType = call.Method.GetGenericArguments()[0];
        var translate = typeof(NextormQueryProvider<TEntity>)
            .GetMethod(nameof(TranslateIndexedProjectionCore), BindingFlags.NonPublic | BindingFlags.Instance)!
            .MakeGenericMethod(sourceType, typeof(TResult));
        var args = new object?[] { call, selector, false };
        var command = (QueryCommand<TResult>)InvokeTranslation(translate, args)!;
        isEmpty = (bool)args[2]!;
        return command;
    }

    private QueryCommand<TResult> TranslateIndexedProjectionCore<TSource, TResult>(
        MethodCallExpression call, LambdaExpression selector, out bool isEmpty)
    {
        var sourceExpression = call.Arguments[0];
        if (IsIndexCall(sourceExpression) && sourceExpression is MethodCallExpression indexCall)
            return TranslateIndexedProjectionOverIndex<TSource, TResult>(indexCall, selector, tupleSource: true, out isEmpty);

        var source = TranslateCommandSource<TSource>(sourceExpression, out isEmpty);
        if (isEmpty)
            return EmptyProjection<TSource, TResult>(source);

        var entity = Expression.Parameter(typeof(TSource), "x");
        var engineIndex = Expression.Parameter(typeof(int), "i");
        var body = BindIndexedBody(selector, tupleSource: false, entity, engineIndex);
        var engineSelector = Expression.Lambda<Func<TSource, int, TResult>>(body, entity, engineIndex);
        return source.SelectIndexed(engineSelector);
    }

    private QueryCommand<TResult> TranslateIndexedProjectionOverIndex<TSource, TResult>(
        MethodCallExpression indexCall, LambdaExpression selector, bool tupleSource, out bool isEmpty)
    {
        var source = TranslateCommandSource<TSource>(indexCall.Arguments[0], out isEmpty);
        if (isEmpty)
            return EmptyProjection<TSource, TResult>(source);

        var entity = Expression.Parameter(typeof(TSource), "x");
        var engineIndex = Expression.Parameter(typeof(int), "i");
        var body = BindIndexedBody(selector, tupleSource, entity, engineIndex);
        var engineSelector = Expression.Lambda<Func<TSource, int, TResult>>(body, entity, engineIndex);
        return source.SelectIndexed(engineSelector);
    }

    private QueryCommand<TResult> TranslateIndexedProjectionOverIndex<TResult>(
        MethodCallExpression call, MethodCallExpression indexCall, out bool isEmpty)
    {
        var selector = GetLambda(call.Arguments[1]) ?? throw UnsupportedShape();
        var sourceType = indexCall.Method.GetGenericArguments()[0];
        var translate = typeof(NextormQueryProvider<TEntity>)
            .GetMethod(nameof(TranslateIndexedProjectionOverIndexCore), BindingFlags.NonPublic | BindingFlags.Instance)!
            .MakeGenericMethod(sourceType, typeof(TResult));
        var args = new object?[] { indexCall, selector, false };
        var command = (QueryCommand<TResult>)InvokeTranslation(translate, args)!;
        isEmpty = (bool)args[2]!;
        return command;
    }

    private QueryCommand<TResult> TranslateIndexedProjectionOverIndexCore<TSource, TResult>(
        MethodCallExpression indexCall, LambdaExpression selector, out bool isEmpty)
        => TranslateIndexedProjectionOverIndex<TSource, TResult>(indexCall, selector, tupleSource: true, out isEmpty);

    private QueryCommand<TResult> TranslateIndexedFilter<TResult>(
        MethodCallExpression call, LambdaExpression predicate, out bool isEmpty)
    {
        var sourceType = call.Method.GetGenericArguments()[0];
        var translate = typeof(NextormQueryProvider<TEntity>)
            .GetMethod(nameof(TranslateIndexedFilterCore), BindingFlags.NonPublic | BindingFlags.Instance)!
            .MakeGenericMethod(sourceType, typeof(TResult));
        var args = new object?[] { call, predicate, false };
        var command = (QueryCommand<TResult>)InvokeTranslation(translate, args)!;
        isEmpty = (bool)args[2]!;
        return command;
    }

    private QueryCommand<TResult> TranslateIndexedFilterCore<TSource, TResult>(
        MethodCallExpression call, LambdaExpression predicate, out bool isEmpty)
    {
        var sourceExpression = call.Arguments[0];
        if (IsIndexCall(sourceExpression) && sourceExpression is MethodCallExpression indexCall)
            return TranslateIndexedFilterOverIndex<TSource, TResult>(indexCall, predicate, tupleSource: true, out isEmpty);

        var source = TranslateCommandSource<TSource>(sourceExpression, out isEmpty);
        if (isEmpty)
            return EmptyRows<TSource, TResult>(source);

        var entity = Expression.Parameter(typeof(TSource), "x");
        var engineIndex = Expression.Parameter(typeof(int), "i");
        var body = BindIndexedBody(predicate, tupleSource: false, entity, engineIndex);
        var enginePredicate = Expression.Lambda<Func<TSource, int, bool>>(body, entity, engineIndex);
        return (QueryCommand<TResult>)(object)source.WhereIndexed(enginePredicate);
    }

    private QueryCommand<TResult> TranslateIndexedFilterOverIndex<TSource, TResult>(
        MethodCallExpression indexCall, LambdaExpression predicate, bool tupleSource, out bool isEmpty)
    {
        var source = TranslateCommandSource<TSource>(indexCall.Arguments[0], out isEmpty);
        if (isEmpty)
            return EmptyRows<TSource, TResult>(source);

        var entity = Expression.Parameter(typeof(TSource), "x");
        var engineIndex = Expression.Parameter(typeof(int), "i");
        var body = BindIndexedBody(predicate, tupleSource, entity, engineIndex);
        var enginePredicate = Expression.Lambda<Func<TSource, int, bool>>(body, entity, engineIndex);
        return (QueryCommand<TResult>)(object)source.WhereIndexed(enginePredicate);
    }

    private QueryCommand<TResult> TranslateIndexedFilterOverIndex<TSource, TResult>(
        MethodCallExpression indexCall, LambdaExpression predicate, out bool isEmpty)
        => TranslateIndexedFilterOverIndex<TSource, TResult>(indexCall, predicate, tupleSource: true, out isEmpty);

    private static Expression BindIndexedBody(
        LambdaExpression selector, bool tupleSource, ParameterExpression entity, ParameterExpression engineIndex)
    {
        if (selector.Parameters.Count == 0)
            throw UnsupportedShape();

        if (selector.Parameters.Count == 1)
        {
            return new IndexedBodyBinder(
                tupleSource ? selector.Parameters[0] : null,
                tupleSource ? null : selector.Parameters[0],
                indexParameter: null,
                entity,
                engineIndex).Visit(selector.Body)!;
        }

        if (selector.Parameters.Count == 2 && selector.Parameters[1].Type == typeof(int))
        {
            return new IndexedBodyBinder(
                tupleSource ? selector.Parameters[0] : null,
                tupleSource ? null : selector.Parameters[0],
                selector.Parameters[1],
                entity,
                engineIndex).Visit(selector.Body)!;
        }

        throw UnsupportedShape();
    }

    private static QueryCommand<TResult> EmptyProjection<TSource, TResult>(QueryCommand<TSource> source)
    {
        var context = source.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
        return context.From(source).Where(static _ => false)
            .Select(Expression.Lambda<Func<TSource, TResult>>(Expression.Default(typeof(TResult)),
                Expression.Parameter(typeof(TSource), "x")));
    }

    private static QueryCommand<TResult> EmptyRows<TSource, TResult>(QueryCommand<TSource> source)
    {
        var context = source.DataContext ?? throw new InvalidOperationException("The NextORM query has no data context.");
        var empty = context.From(source).Where(static _ => false).Select(static x => x);
        return (QueryCommand<TResult>)(object)empty;
    }

    /// <summary>
    /// Binds the LINQ lambda parameters to the engine numbering inputs. For a direct indexed overload
    /// the source parameter becomes the entity and the index parameter becomes
    /// <c>engineIndex - 1</c> (the CLR index base). For the <c>Queryable.Index()</c> tuple source the
    /// tuple members <c>Item1</c>/<c>Item2</c> bind to the engine index and entity instead.
    /// </summary>
    private sealed class IndexedBodyBinder(
        ParameterExpression? tupleParameter,
        ParameterExpression? entityParameter,
        ParameterExpression? indexParameter,
        ParameterExpression engineEntity,
        ParameterExpression engineIndex) : ExpressionVisitor
    {
        protected override Expression VisitMember(MemberExpression node)
        {
            if (tupleParameter is not null && ReferenceEquals(node.Expression, tupleParameter))
            {
                return node.Member.Name switch
                {
                    "Item1" or "Index" => Expression.Subtract(engineIndex, Expression.Constant(1)),
                    "Item2" or "Item" => engineEntity,
                    _ => throw UnsupportedShape(),
                };
            }

            return base.VisitMember(node);
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            if (ReferenceEquals(node, tupleParameter))
                throw UnsupportedShape();
            if (ReferenceEquals(node, indexParameter))
                return Expression.Subtract(engineIndex, Expression.Constant(1));
            if (ReferenceEquals(node, entityParameter))
                return engineEntity;
            return base.VisitParameter(node);
        }
    }

    private sealed class IndexQuery<TSource> : IQueryable<(int Index, TSource Item)>, INextormLinqQuery
    {
        private readonly NextormQueryProvider<TEntity> _provider;
        private readonly MethodCallExpression _indexCall;

        internal IndexQuery(NextormQueryProvider<TEntity> provider, MethodCallExpression indexCall)
        {
            _provider = provider;
            _indexCall = indexCall;
        }

        public Type ElementType => typeof(ValueTuple<int, TSource>);
        public Expression Expression => _indexCall;
        public IQueryProvider Provider => _provider;

        public IEnumerator<(int Index, TSource Item)> GetEnumerator()
        {
            var command = _provider.TranslateIndexCommand<TSource>(_indexCall);
            foreach (var row in command.ToEnumerable())
                yield return (row.Index - 1, row.Item);
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
