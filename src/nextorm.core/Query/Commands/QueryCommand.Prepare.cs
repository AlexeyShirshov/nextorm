namespace NextORM.Core;

public partial class QueryCommand
{
    /// <summary>
    /// Builds the prepared pieces (from/joins/columns/where/grouping/sorting, CTEs, set operations) for
    /// this command. The pipeline itself lives in <see cref="QueryPreparer"/>; the generic command
    /// records its result type after the shared preparation.
    /// </summary>
    public void PrepareCommand(CancellationToken cancellationToken) => PrepareCommand(false, cancellationToken);
    /// <summary>
    /// Builds the prepared pieces for this command, optionally skipping the plan-key value-list scan
    /// when the shape is already known.
    /// </summary>
    /// <param name="dontCalculateHash">Whether to skip the plan-key value-list scan and nested preparation.</param>
    /// <param name="cancellationToken">A token that cancels preparation.</param>
    public virtual void PrepareCommand(bool dontCalculateHash, CancellationToken cancellationToken)
        => QueryPreparer.Prepare(this, dontCalculateHash, cancellationToken);
}
