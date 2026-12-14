using System.Linq.Expressions;

namespace NextORM.Core;

public partial class EntityBuilder<TEntity>
{
    /// <summary>
    /// Adds positional numbering to the query: each row of the current source sequence is paired with
    /// its 1-based position over the source's final ordering. The numbering point is the position in
    /// the logical source sequence the caller wrote: <c>OrderBy</c> must already be applied, ordering
    /// applied before this call defines the positions, and <c>Skip</c>/<c>Take</c> (or any set
    /// operation) applied before this call is part of the numbered sequence. Paging applied after this
    /// call keeps the assigned positions.
    /// <para>
    /// A query without <c>OrderBy</c> is refused with a <see cref="NotSupportedException"/>: an
    /// unordered source has no defined row positions. An empty source yields no rows; the first row of
    /// a non-empty source has position 1.
    /// </para>
    /// </summary>
    /// <returns>A command producing <see cref="IndexedRow{T}"/> rows.</returns>
    /// <exception cref="NotSupportedException">The source is unordered or the shape is not expressible by the numbering step.</exception>
    public QueryCommand<IndexedRow<TEntity>> Index()
    {
        EnsureNoJoinIntos(nameof(Index));
        EnsureNoEagerLoadState(nameof(Index));

        var entity = Expression.Parameter(typeof(TEntity), "x");
        var body = Expression.New(
            typeof(IndexedRow<TEntity>).GetConstructor([typeof(TEntity), typeof(int)])!,
            entity,
            RowNumberComponent<TEntity>.CreateIndexAccessor(entity));
        var command = WithComponent(new RowNumberComponent<TEntity>(preNumberingPaging: Paging))
            .Select(Expression.Lambda<Func<TEntity, IndexedRow<TEntity>>>(body, entity));
        command.Paging = default;
        return command;
    }

    /// <summary>
    /// Projects each row with an indexed selector: <paramref name="selector"/> receives the entity row
    /// and its 1-based position over the source's final ordering. The numbering point and the ordered
    /// source requirement are the same as for <see cref="Index"/>.
    /// </summary>
    /// <typeparam name="TResult">The projected result type.</typeparam>
    /// <param name="selector">The indexed projection; the second parameter is the 1-based position.</param>
    /// <returns>The command producing the projected rows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="selector"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The selector is not a two-parameter lambda over the entity and an <see cref="int"/>.</exception>
    /// <exception cref="NotSupportedException">The source is unordered or the shape is not expressible by the numbering step.</exception>
    public QueryCommand<TResult> SelectIndexed<TResult>(Expression<Func<TEntity, int, TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        EnsureIndexedSelector(selector, nameof(selector));
        EnsureNoJoinIntos(nameof(SelectIndexed));
        EnsureNoEagerLoadState(nameof(SelectIndexed));

        var entity = Expression.Parameter(typeof(TEntity), "x");
        var body = ReplaceIndexedParameters(selector, entity);
        var command = WithComponent(new RowNumberComponent<TEntity>(preNumberingPaging: Paging))
            .Select(Expression.Lambda<Func<TEntity, TResult>>(body, entity));
        command.Paging = default;
        return command;
    }

    /// <summary>
    /// Filters the numbered source: <paramref name="predicate"/> receives the entity row and its
    /// 1-based position over the source's final ordering and may use the position in the predicate.
    /// The numbering point and the ordered source requirement are the same as for <see cref="Index"/>.
    /// </summary>
    /// <param name="predicate">The indexed predicate; the second parameter is the 1-based position.</param>
    /// <returns>The command producing the surviving entity rows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="predicate"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The predicate is not a two-parameter lambda over the entity and an <see cref="int"/>.</exception>
    /// <exception cref="NotSupportedException">The source is unordered or the shape is not expressible by the numbering step.</exception>
    public QueryCommand<TEntity> WhereIndexed(Expression<Func<TEntity, int, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        EnsureIndexedSelector(predicate, nameof(predicate));
        EnsureNoJoinIntos(nameof(WhereIndexed));
        EnsureNoEagerLoadState(nameof(WhereIndexed));

        var entity = Expression.Parameter(typeof(TEntity), "x");
        var body = ReplaceIndexedParameters(predicate, entity);
        var outer = Expression.Lambda(body, entity);
        var command = WithComponent(new RowNumberComponent<TEntity>(outer, Paging))
            .Select(Expression.Lambda<Func<TEntity, TEntity>>(entity, entity));
        command.Paging = default;
        return command;
    }

    private static void EnsureIndexedSelector(LambdaExpression selector, string parameterName)
    {
        if (selector.Parameters.Count != 2
            || selector.Parameters[0].Type != typeof(TEntity)
            || selector.Parameters[1].Type != typeof(int))
        {
            throw new ArgumentException(
                $"The selector must be a two-parameter lambda over {typeof(TEntity).FullName} and System.Int32.",
                parameterName);
        }
    }

    private static Expression ReplaceIndexedParameters(LambdaExpression selector, ParameterExpression entity)
    {
        var index = RowNumberComponent<TEntity>.CreateIndexAccessor(entity);
        var body = new IndexedParameterReplacer(selector.Parameters[0], entity).Visit(selector.Body)!;
        return new IndexedParameterReplacer(selector.Parameters[1], index).Visit(body)!;
    }

    private sealed class IndexedParameterReplacer(ParameterExpression oldParameter, Expression newExpression)
        : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            ReferenceEquals(node, oldParameter) ? newExpression : base.VisitParameter(node);
    }
}
