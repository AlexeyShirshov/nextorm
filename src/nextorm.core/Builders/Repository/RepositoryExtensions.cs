using System.Linq.Expressions;
using NextORM.Core.Repositories;

namespace NextORM.Core;

/// <summary>Starts queries and mutations from a typed repository.</summary>
public static partial class RepositoryExtensions
{
    /// <summary>Starts a query against the repository's mapped table.</summary>
    public static EntityBuilder<TEntity> From<TEntity>(this IDataContext context, IRepository<TEntity> repository)
    {
        RequireSameContext(context, repository);
        return context.From<TEntity>();
    }

    /// <summary>Starts a query against the repository's mapped table.</summary>
    public static EntityBuilder<TEntity> From<TEntity>(this RepositoryContext context, IRepository<TEntity> repository) =>
        context.DataContext.From(repository);

    /// <summary>Starts a query with the specified predicate.</summary>
    /// <remarks>
    /// Retained as an ordinary static forwarder for explicit and previously compiled calls. New source
    /// calls <c>repository.Where(...)</c> with <c>System.Linq</c> in scope bind to
    /// <see cref="System.Linq.Queryable.Where{TSource}(System.Linq.IQueryable{TSource}, System.Linq.Expressions.Expression{System.Func{TSource, bool}})"/>
    /// over the repository's native queryable root; use <c>repository.Query().Where(...)</c> for the fluent chain.
    /// </remarks>
    public static EntityBuilder<TEntity> Where<TEntity>(IRepository<TEntity> repository, Expression<Func<TEntity, bool>> predicate) =>
        repository.Query().Where(predicate);

    /// <summary>Starts a query in ascending sort order.</summary>
    /// <remarks>
    /// Retained as an ordinary static forwarder for explicit and previously compiled calls. New source
    /// calls <c>repository.OrderBy(...)</c> with <c>System.Linq</c> in scope bind to
    /// <see cref="System.Linq.Queryable.OrderBy{TSource, TKey}(System.Linq.IQueryable{TSource}, System.Linq.Expressions.Expression{System.Func{TSource, TKey}})"/>
    /// over the repository's native queryable root; use <c>repository.Query().OrderBy(...)</c> for the fluent chain.
    /// </remarks>
    public static EntityBuilder<TEntity> OrderBy<TEntity>(IRepository<TEntity> repository, Expression<Func<TEntity, object?>> key) =>
        repository.Query().OrderBy(key);

    /// <summary>Starts a query in descending sort order.</summary>
    /// <remarks>
    /// Retained as an ordinary static forwarder for explicit and previously compiled calls. New source
    /// calls <c>repository.OrderByDescending(...)</c> with <c>System.Linq</c> in scope bind to
    /// <see cref="System.Linq.Queryable.OrderByDescending{TSource, TKey}(System.Linq.IQueryable{TSource}, System.Linq.Expressions.Expression{System.Func{TSource, TKey}})"/>
    /// over the repository's native queryable root; use <c>repository.Query().OrderByDescending(...)</c> for the fluent chain.
    /// </remarks>
    public static EntityBuilder<TEntity> OrderByDescending<TEntity>(IRepository<TEntity> repository, Expression<Func<TEntity, object?>> key) =>
        repository.Query().OrderByDescending(key);

    /// <summary>Starts a query in ascending sort order with the given string comparison.</summary>
    public static EntityBuilder<TEntity> OrderBy<TEntity>(this IRepository<TEntity> repository, Expression<Func<TEntity, object?>> key, SortComparison comparison) =>
        repository.Query().OrderBy(key, comparison);

    /// <summary>Starts a query in descending sort order with the given string comparison.</summary>
    public static EntityBuilder<TEntity> OrderByDescending<TEntity>(this IRepository<TEntity> repository, Expression<Func<TEntity, object?>> key, SortComparison comparison) =>
        repository.Query().OrderByDescending(key, comparison);

    /// <summary>Starts a query with a row limit.</summary>
    public static EntityBuilder<TEntity> Limit<TEntity>(this IRepository<TEntity> repository, int count) =>
        repository.Query().Limit(count);

    /// <summary>Executes a query and reads the matching rows.</summary>
    public static List<TEntity> ToList<TEntity>(this IRepository<TEntity> repository) =>
        repository.Query().ToList();

    /// <summary>Asynchronously executes a query and reads the matching rows.</summary>
    public static Task<List<TEntity>> ToListAsync<TEntity>(this IRepository<TEntity> repository, CancellationToken cancellationToken = default) =>
        repository.Query().ToListAsync(cancellationToken);

    /// <summary>Counts the matching rows.</summary>
    /// <remarks>Retained as an ordinary static forwarder; new source calls bind to <c>Queryable.Count</c> over the native root.</remarks>
    public static int Count<TEntity>(IRepository<TEntity> repository) =>
        repository.Query().Count();

    /// <summary>Asynchronously counts the matching rows.</summary>
    public static Task<int> CountAsync<TEntity>(this IRepository<TEntity> repository, CancellationToken cancellationToken = default) =>
        repository.Query().CountAsync(cancellationToken);

    /// <summary>Starts an independent insert.</summary>
    public static InsertBuilder<TEntity> MakeInsert<TEntity>(this IRepository<TEntity> repository) =>
        repository.DataContext.CreateInsertBuilder<TEntity>();

    /// <summary>Starts an independent update.</summary>
    public static UpdateBuilder<TEntity> MakeUpdate<TEntity>(this IRepository<TEntity> repository) =>
        repository.DataContext.CreateUpdateBuilder<TEntity>();

    /// <summary>Starts an independent delete.</summary>
    public static DeleteBuilder<TEntity> MakeDelete<TEntity>(this IRepository<TEntity> repository) =>
        repository.DataContext.CreateDeleteBuilder<TEntity>();

    /// <summary>Executes the provider's native <c>TRUNCATE TABLE</c> for the repository's mapped table.</summary>
    /// <returns>The driver's non-query result, which may not indicate how many rows were removed.</returns>
    /// <exception cref="NotSupportedException">The provider does not support <c>TRUNCATE</c>.</exception>
    public static int Truncate<TEntity>(this IRepository<TEntity> repository) =>
        repository.DataContext.CreateTruncateBuilder<TEntity>().Execute();

    /// <summary>Asynchronously executes the provider's native <c>TRUNCATE TABLE</c> for the repository's mapped table.</summary>
    /// <param name="repository">The repository whose mapped table is truncated.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the driver's non-query result, which may not indicate how many rows were removed.</returns>
    /// <exception cref="NotSupportedException">The provider does not support <c>TRUNCATE</c>.</exception>
    public static Task<int> TruncateAsync<TEntity>(this IRepository<TEntity> repository, CancellationToken cancellationToken = default) =>
        repository.DataContext.CreateTruncateBuilder<TEntity>().ExecuteAsync(cancellationToken);

    /// <summary>Joins the repository's mapped table to the query.</summary>
    public static JoinedEntityBuilder<TEntity, TJoinEntity> Join<TEntity, TJoinEntity>(
        this IRepository<TEntity> repository, IRepository<TJoinEntity> source, Expression<Func<TEntity, TJoinEntity, bool>> predicate) =>
        repository.Query().Join(source, predicate);

    /// <summary>Joins the repository's mapped table to the query.</summary>
    public static JoinedEntityBuilder<TEntity, TJoinEntity> Join<TEntity, TJoinEntity>(
        this EntityBuilder<TEntity> builder, IRepository<TJoinEntity> source, Expression<Func<TEntity, TJoinEntity, bool>> predicate) =>
        builder.JoinRepository(source, predicate);

    internal static void RequireSameContext<TEntity>(IDataContext context, IRepository<TEntity> repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        if (!ReferenceEquals(context, repository.DataContext))
            throw new ArgumentException("The repository belongs to a different data context.", nameof(repository));
    }
}
