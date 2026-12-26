using System.Collections;
using System.Linq.Expressions;

namespace NextORM.Core.Repositories;

/// <summary>Provides typed repositories over a borrowed data context.</summary>
public abstract class RepositoryContext
{
    private readonly Dictionary<Type, object> _repositories = [];

    /// <summary>Initializes the facade without taking ownership of the provider.</summary>
    protected RepositoryContext(IDataContext dataContext)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        DataContext = dataContext;
        Session = dataContext;
    }

    /// <summary>Initializes the facade without taking ownership of the session.</summary>
    /// <param name="session">The provider session borrowed by the facade.</param>
    protected RepositoryContext(IDataSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        Session = session;
        DataContext = session.QueryContext;
    }

    /// <summary>Gets the exact provider context supplied to the facade.</summary>
    public IDataContext DataContext { get; }

    /// <summary>Gets the provider session borrowed by the facade.</summary>
    public IDataSession Session { get; }

    /// <summary>Starts a typed query from a common table expression.</summary>
    /// <typeparam name="TResult">The CTE's projection shape.</typeparam>
    /// <param name="cte">The CTE descriptor to query.</param>
    /// <returns>A builder for composing the query over the CTE.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cte"/> is <see langword="null"/>.</exception>
    public EntityBuilder<TResult> From<TResult>(Cte<TResult> cte) => DataContext.From(cte);

    /// <summary>Gets the mapped repository for this entity type.</summary>
    protected IRepository<TEntity> Repository<TEntity>() => GetRepository<TEntity>(null);

    /// <summary>Gets the repository, using the supplied configuration on first mapping registration.</summary>
    protected IRepository<TEntity> Repository<TEntity>(Action<EntityMetadataBuilder<TEntity>> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        return GetRepository(configure);
    }

    private IRepository<TEntity> GetRepository<TEntity>(Action<EntityMetadataBuilder<TEntity>>? configure)
    {
        if (!_repositories.TryGetValue(typeof(TEntity), out var repository))
        {
            if (configure is not null)
                _ = DataContext.From(configure);

            repository = new MappedRepository<TEntity>(DataContext, Session);
            _repositories.Add(typeof(TEntity), repository);
        }

        return (IRepository<TEntity>)repository;
    }

    private sealed class MappedRepository<TEntity>(IDataContext dataContext, IDataSession session)
        : IRepository<TEntity>, INextormCommandQuery<TEntity>
    {
        private readonly object _rootLock = new();
        private IQueryable<TEntity>? _root;

        public IDataContext DataContext => dataContext;

        public IDataSession Session => session;

        public EntityBuilder<TEntity> Query() => dataContext.From<TEntity>();

        // One lazy native root, delegating to Query().AsQueryable(). The provider/expression identity
        // pair of that root is kept together (see NextormQueryProvider). A failed creation is not
        // cached: startup or metadata-resolution failures leave _root null so the next access retries.
        private IQueryable<TEntity> Root
        {
            get
            {
                lock (_rootLock)
                {
                    if (_root is null)
                        _root = Query().AsQueryable();
                    return _root;
                }
            }
        }

        Type IQueryable.ElementType => Root.ElementType;

        Expression IQueryable.Expression => Root.Expression;

        System.Linq.IQueryProvider IQueryable.Provider => Root.Provider;

        IEnumerator<TEntity> IEnumerable<TEntity>.GetEnumerator() => Root.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable)Root).GetEnumerator();

        QueryCommand<TEntity> INextormCommandQuery<TEntity>.GetCommand() =>
            ((INextormCommandQuery<TEntity>)Root).GetCommand();
    }
}
