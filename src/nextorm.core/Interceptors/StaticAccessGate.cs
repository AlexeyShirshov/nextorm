namespace NextORM.Core;

/// <summary>
/// Memoizes the process-wide static access decision for one prepared plan. The static policy is
/// immutable for the process lifetime, so the first decision covers every later execution of the
/// same plan and a cache hit never asks it again.
/// </summary>
internal sealed class StaticAccessGate
{
    private int _granted;

    /// <summary>Whether the static policy already allowed this plan.</summary>
    internal bool IsGranted => Volatile.Read(ref _granted) == 1;

    /// <summary>Demands the static policy once for this plan.</summary>
    /// <param name="context">The context executing the plan.</param>
    /// <param name="requirements">The plan's immutable access requirements.</param>
    internal void Demand(IDataContext context, EntityAccessRequirements? requirements)
    {
        if (DataContext.StaticEntityAccessPolicies is not { Length: > 0 })
            return;
        if (Volatile.Read(ref _granted) == 1)
            return;

        lock (this)
        {
            if (_granted == 1)
                return;
            EntityAccessRequirements.DemandStatic(context, requirements);
            Volatile.Write(ref _granted, 1);
        }
    }

    /// <summary>Marks this plan as already checked by the static policy.</summary>
    internal void Grant() => Volatile.Write(ref _granted, 1);
}
