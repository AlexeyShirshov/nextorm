namespace NextORM.Core;

internal sealed class FileSortMetrics
{
    internal long PeakBatchBytes { get; set; }
    internal long Spills { get; set; }
    internal long Merges { get; set; }
}
