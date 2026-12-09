namespace NextORM.Core;

/// <summary>The operation for which a mapped entity requires access.</summary>
public enum EntityOperation
{
    /// <summary>Read rows or test for their existence.</summary>
    Select,
    /// <summary>Insert rows.</summary>
    Insert,
    /// <summary>Update rows.</summary>
    Update,
    /// <summary>Delete rows.</summary>
    Delete,
}

/// <summary>Authorizes SQL operations on mapped entities before execution.</summary>
/// <remarks>
/// Register this interceptor through the existing query interceptor registration. The executing
/// context supplies the application identity; NextORM does not cache decisions. Implementations
/// must be thread-safe and should use rights already available to the application.
/// </remarks>
public interface IEntityAccessInterceptor : IQueryInterceptor
{
    /// <summary>Determines whether to allow the requested operation.</summary>
    /// <param name="entityType">The mapped CLR entity type, not the result projection.</param>
    /// <param name="operation">The operation requiring access.</param>
    /// <param name="dataContext">The context executing this operation.</param>
    /// <returns><see langword="true"/> to allow access; otherwise <see langword="false"/>.</returns>
    bool IsAllowed(Type entityType, EntityOperation operation, IDataContext dataContext);
}
