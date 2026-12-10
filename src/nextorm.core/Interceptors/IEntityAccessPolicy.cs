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

/// <summary>
/// A process-wide authorization policy for SQL operations on mapped entities. Configure one or more
/// at startup with <see cref="DataContext.ConfigureEntityAccessPolicy"/>: they must not depend on
/// mutable request state and must be thread-safe, and the set is frozen by the first SQL context.
/// Per-request authorization stays with the dynamic policies registered on a context.
/// </summary>
public interface IEntityAccessPolicy
{
    /// <summary>Determines whether the requested operation must be denied.</summary>
    /// <param name="entityType">The mapped CLR entity type, not the result projection.</param>
    /// <param name="operation">The operation requiring access.</param>
    /// <param name="dataContext">The context executing this operation.</param>
    /// <returns><see langword="true"/> to deny access (veto the operation); otherwise <see langword="false"/>.</returns>
    bool IsDenied(Type entityType, EntityOperation operation, IDataContext dataContext);
}
