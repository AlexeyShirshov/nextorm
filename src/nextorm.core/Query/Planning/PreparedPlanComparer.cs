using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// Compares whole query plans by the canonical prepared IR (issue #459, phase 4c). The legacy
/// structural comparer is gone: equality streams one command against the other's packed shape, and the
/// hash is the allocation-free probe fingerprint.
/// </summary>
/// <remarks>
/// A command the IR cannot represent (an opaque extension the renderer rejects) hashes by reference and
/// never equals another command, so an unrepresentable shape is never reused. The plan store does not
/// cache such a command at all (see <c>QueryPlan.HasPreparedKey</c>).
/// </remarks>
public sealed class PreparedPlanComparer : IEqualityComparer<QueryCommand?>
{
    /// <summary>The stateless comparer instance.</summary>
    internal static readonly PreparedPlanComparer Instance = new();

    private PreparedPlanComparer()
    {
    }

    /// <summary>Determines whether two commands describe the same plan, including their own CTEs.</summary>
    /// <param name="x">The first command, or <see langword="null"/>.</param>
    /// <param name="y">The second command, or <see langword="null"/>.</param>
    /// <returns><c>true</c> when both commands are plan-equivalent.</returns>
    public bool Equals(QueryCommand? x, QueryCommand? y)
        => CommandEquals(x, y, includeCtes: true);

    /// <summary>
    /// Compares two CTE bodies for the plan key. A body built as a nested <c>With(...).From(...)</c>
    /// carries the declarations of its own <c>WITH</c>, but those are hoisted into the enclosing
    /// statement's top-level list (<see cref="CteHoister"/>) and are compared there, so they are ignored
    /// here; otherwise the nested form and the equivalent flat <c>With(...).With(...)</c> chain would key
    /// different plans.
    /// </summary>
    internal bool CteBodiesEqual(QueryCommand? x, QueryCommand? y)
        => CommandEquals(x, y, includeCtes: false);

    /// <summary>Returns the IR fingerprint of <paramref name="obj"/>, or <c>0</c> when it is <see langword="null"/>.</summary>
    /// <param name="obj">The command to hash.</param>
    /// <returns>The plan hash.</returns>
    public int GetHashCode(QueryCommand? obj)
        => obj is null ? 0 : Fingerprint(obj, includeCtes: true);

    /// <summary>
    /// Hash of a CTE body that ignores the body's own nested declarations; see
    /// <see cref="CteBodiesEqual"/>. Must stay consistent with its equality counterpart.
    /// </summary>
    internal int GetCteBodyHashCode(QueryCommand? obj)
        => obj is null ? 0 : Fingerprint(obj, includeCtes: false);

    private static bool CommandEquals(QueryCommand? x, QueryCommand? y, bool includeCtes)
    {
        if (ReferenceEquals(x, y)) return true;
        if (x is null || y is null) return false;

        var shape = QueryCommand.PreparedShape.Capture(x, includeCtes, recordCaptures: false);
        return shape?.Packed is { } packed
            && QueryCommand.PreparedShape.MatchesCommand(packed, y, includeCtes);
    }

    private static int Fingerprint(QueryCommand command, bool includeCtes)
        => QueryCommand.PreparedShape.TryComputeProbeFingerprint(command, includeCtes, out var fingerprint)
            ? fingerprint
            : RuntimeHelpers.GetHashCode(command);
}
