namespace NextORM.Core;

/// <summary>
/// Explicitly identifies the previous database name for a mapped property or entity during a
/// supported provider migration.
/// </summary>
/// <remarks>
/// This declaration is a migration hint, not a query-mapping override. The property or entity continues to
/// map to its current name; a provider may consume the previous name when generating a
/// migration from a matching snapshot.
/// </remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface,
    AllowMultiple = false, Inherited = true)]
public sealed class RenameFromAttribute : Attribute
{
    /// <summary>Creates a migration hint from the existing database name.</summary>
    /// <param name="oldName">The exact previous column or table name, without schema qualification.</param>
    /// <exception cref="ArgumentException"><paramref name="oldName"/> is null, empty or whitespace.</exception>
    public RenameFromAttribute(string oldName)
    {
        OldName = string.IsNullOrWhiteSpace(oldName)
            ? throw new ArgumentException("The previous column name is required.", nameof(oldName))
            : oldName;
    }

    /// <summary>The exact previous column or table name.</summary>
    public string OldName { get; }
}
