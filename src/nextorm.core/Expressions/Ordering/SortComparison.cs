namespace NextORM.Core;

/// <summary>
/// The string comparison an <c>ORDER BY</c> key sorts by, independent of the mapped column's
/// collation.
/// </summary>
/// <remarks>
/// <see cref="Default"/> keeps the provider/column default ordering and emits no clause, so it is
/// the value produced by ordering calls that pass no comparison. <see cref="Ordinal"/> and
/// <see cref="OrdinalIgnoreCase"/> render the key through the dialect's ordinal machinery
/// (<see cref="ISqlDialect.MakeOrdinal"/>): a provider without ordinal comparison support rejects
/// the request with <see cref="NotSupportedException"/> instead of silently ignoring it. The
/// comparison is per key: keys without an explicit comparison keep their existing collation
/// behaviour, including when mixed with explicit keys.
/// </remarks>
public enum SortComparison
{
    /// <summary>The provider/column default ordering; no clause is emitted.</summary>
    Default = 0,
    /// <summary>Binary (code-point) string ordering, regardless of the column collation.</summary>
    Ordinal = 1,
    /// <summary>Case-folded binary string ordering, regardless of the column collation.</summary>
    OrdinalIgnoreCase = 2
}
