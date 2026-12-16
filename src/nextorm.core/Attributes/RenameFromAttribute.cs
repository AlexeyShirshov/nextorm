namespace NextORM.Core;

/// <summary>
/// Explicitly identifies the previous database column name for a mapped property during a
/// supported provider migration.
/// </summary>
/// <remarks>
/// This declaration is a migration hint, not a query-mapping override. The property continues to
/// map to its current column name; a provider may consume the previous name when generating a
/// migration from a matching snapshot.
/// </remarks>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class RenameFromAttribute : Attribute
{
    /// <summary>Creates a migration hint from the existing database column name.</summary>
    /// <param name="oldName">The exact previous database column name.</param>
    /// <exception cref="ArgumentException"><paramref name="oldName"/> is null, empty or whitespace.</exception>
    public RenameFromAttribute(string oldName)
    {
        OldName = string.IsNullOrWhiteSpace(oldName)
            ? throw new ArgumentException("The previous column name is required.", nameof(oldName))
            : oldName;
    }

    /// <summary>The exact previous database column name.</summary>
    public string OldName { get; }
}
