namespace NextORM.Core;

/// <summary>A typed source for queries and data modifications on a mapped entity.</summary>
/// <remarks>
/// A repository is also a native LINQ source: it inherits <see cref="System.Linq.IQueryable{T}"/>
/// (and therefore <see cref="System.Collections.Generic.IEnumerable{T}"/>) over the mapped entity, so a
/// repository can be used directly everywhere <c>repository.Query().AsQueryable()</c> could be used before.
/// This is a breaking source change for existing implementations of this interface, which must now supply
/// the <see cref="System.Linq.IQueryable{T}"/> members; see the migration guidance in the public documentation.
/// <see cref="Query()"/> remains the explicit fluent entry point with the full builder surface.
/// </remarks>
public interface IRepository<TEntity> : IQueryable<TEntity>
{
    /// <summary>Gets the underlying provider context.</summary>
    IDataContext DataContext { get; }

    /// <summary>Gets the provider session borrowed by the repository.</summary>
    IDataSession Session => DataContext;

    /// <summary>Starts an independent query over the mapped entity.</summary>
    EntityBuilder<TEntity> Query();
}
