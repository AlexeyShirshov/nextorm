namespace NextORM.Core;

// Optional: contexts that do not implement this retain their existing eager-loading behavior.
internal interface IEagerLoadingCapability
{
    bool SupportsEagerLoading { get; }
}
