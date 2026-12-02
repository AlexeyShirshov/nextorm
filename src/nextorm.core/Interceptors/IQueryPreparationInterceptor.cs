namespace NextORM.Core;

/// <summary>Receives opt-in preparation metrics from one SQL data context.</summary>
public interface IQueryPreparationInterceptor
{
    /// <summary>Gets the events for which this interceptor requests elapsed time.</summary>
    QueryPreparationEvents TimedEvents => QueryPreparationEvents.None;

    /// <summary>Gets the events this interceptor receives.</summary>
    QueryPreparationEvents Events => QueryPreparationEvents.All;

    /// <summary>Receives one observation at the end of its preparation invocation.</summary>
    /// <param name="observation">The observed event.</param>
    void OnPreparation(in QueryPreparationObservation observation);
}

/// <summary>Selects query preparation observations.</summary>
[Flags]
public enum QueryPreparationEvents
{
    /// <summary>No observations.</summary>
    None = 0,
    /// <summary>The successful logical preparation result.</summary>
    Result = 1,
    /// <summary>A completed physical cache probe.</summary>
    CacheProbe = 2,
    /// <summary>A completed cache insertion.</summary>
    Publication = 4,
    /// <summary>Completion of cache key construction.</summary>
    CacheKey = 8,
    /// <summary>Completion of SQL generation.</summary>
    SqlRender = 16,
    /// <summary>All observations.</summary>
    All = Result | CacheProbe | Publication | CacheKey | SqlRender,
}
