namespace NextORM.Core;

using System.Linq.Expressions;

internal sealed record InsertConflictSelect(
    IReadOnlyList<IPropertyMetadata> Keys,
    ConflictSelectLock Lock,
    LambdaExpression? Predicate);

/// <summary>Row locking on the PostgreSQL conflict-select branch.</summary>
public enum ConflictSelectLock
{
    /// <summary>Do not request an explicit row lock.</summary>
    None,
    /// <summary>Use <c>FOR UPDATE</c>.</summary>
    Update,
    /// <summary>Use <c>FOR NO KEY UPDATE</c>.</summary>
    NoKeyUpdate,
    /// <summary>Use <c>FOR SHARE</c>.</summary>
    Share,
    /// <summary>Use <c>FOR KEY SHARE</c>.</summary>
    KeyShare
}
