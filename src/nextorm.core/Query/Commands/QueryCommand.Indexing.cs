using System.Linq.Expressions;

namespace NextORM.Core;

public sealed partial class QueryCommand<TResult>
{
    /// <summary>
    /// Adds positional numbering to this command's result sequence: each row is paired with its
    /// 1-based position over the command's final ordering. The command must already be ordered; the
    /// numbering point is the position in the logical sequence represented by this command, so paging
    /// and set operations already applied by the command are part of the numbered sequence.
    /// </summary>
    /// <returns>A command producing <see cref="IndexedRow{T}"/> rows.</returns>
    /// <exception cref="InvalidOperationException">The command has no data context.</exception>
    /// <exception cref="NotSupportedException">The source is unordered, not a mapped entity command, or its shape is not expressible by the numbering step.</exception>
    public QueryCommand<IndexedRow<TResult>> Index() => RequireIndexedBuilder().Index();

    /// <summary>
    /// Projects each row of this command with an indexed selector: the entity row and its 1-based
    /// position over the command's final ordering.
    /// </summary>
    /// <typeparam name="TNew">The projected result type.</typeparam>
    /// <param name="selector">The indexed projection; the second parameter is the 1-based position.</param>
    /// <returns>The command producing the projected rows.</returns>
    /// <exception cref="InvalidOperationException">The command has no data context.</exception>
    /// <exception cref="NotSupportedException">The source is unordered, not a mapped entity command, or its shape is not expressible by the numbering step.</exception>
    public QueryCommand<TNew> SelectIndexed<TNew>(Expression<Func<TResult, int, TNew>> selector) =>
        RequireIndexedBuilder().SelectIndexed(selector);

    /// <summary>
    /// Filters the numbered source of this command: the predicate may use the entity row and its
    /// 1-based position over the command's final ordering.
    /// </summary>
    /// <param name="predicate">The indexed predicate; the second parameter is the 1-based position.</param>
    /// <returns>The command producing the surviving entity rows.</returns>
    /// <exception cref="InvalidOperationException">The command has no data context.</exception>
    /// <exception cref="NotSupportedException">The source is unordered, not a mapped entity command, or its shape is not expressible by the numbering step.</exception>
    public QueryCommand<TResult> WhereIndexed(Expression<Func<TResult, int, bool>> predicate) =>
        RequireIndexedBuilder().WhereIndexed(predicate);

    private EntityBuilder<TResult> RequireIndexedBuilder()
    {
        var context = DataContext
            ?? throw new InvalidOperationException("The NextORM query has no data context.");
        if (context is InMemoryDataContext)
            throw new NotSupportedException(
                "Positional numbering requires a relational provider; the in-memory provider is not supported.");
        if (!DataContextCache.Metadata.TryGetValue(typeof(TResult), out _))
            throw new NotSupportedException(
                $"Positional numbering requires a mapped entity command; '{typeof(TResult)}' is a projection without a registered mapping.");
        if (ProjectionExpression is { Body: not ParameterExpression })
            throw new NotSupportedException(
                "Positional numbering on a command requires an entity result; project the entity first or use the builder's indexed operators.");

        var source = this;
        if (Paging.IsEmpty && Sorting is { Length: > 0 })
        {
            // The ordering already defines the numbered sequence. An unpaged ORDER BY cannot stay in
            // the derived table (SQL Server rejects it without TOP/OFFSET), so the outer query owns the
            // presentation order and the numbering window reads the order keys from the command.
            source = (QueryCommand<TResult>)Clone();
            source.SetSorting(null);
        }

        var builder = context.From(source);
        builder.Sorting = Sorting?.ToList();
        return builder;
    }
}
