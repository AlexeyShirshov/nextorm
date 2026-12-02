namespace NextORM.Core;

/// <summary>Describes an event from query preparation without SQL or parameter values.</summary>
/// <param name="Event">The kind of observation.</param>
/// <param name="Outcome">The logical result or physical probe outcome, when applicable.</param>
/// <param name="Elapsed">Elapsed time when requested; otherwise null.</param>
public readonly record struct QueryPreparationObservation(
    QueryPreparationEvents Event, QueryPreparationOutcome? Outcome, TimeSpan? Elapsed);

/// <summary>Describes how a preparation or cache probe resolved.</summary>
public enum QueryPreparationOutcome
{
    /// <summary>An existing cached result was used or found.</summary>
    Hit,
    /// <summary>No usable cached result was found.</summary>
    Miss,
    /// <summary>Preparation did not use the plan cache.</summary>
    Bypass,
}
