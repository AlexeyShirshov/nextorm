using System.Diagnostics;

namespace NextORM.Core;

internal sealed class PreparationMetrics : IDisposable
{
    private readonly List<(IQueryPreparationInterceptor Handler, QueryPreparationEvents Events, QueryPreparationEvents Timed)> _handlers = [];
    private readonly List<QueryPreparationObservation> _observations = [];
    private readonly QueryPreparationEvents _events;
    private readonly QueryPreparationEvents _timed;
    private readonly long? _started;
    private QueryPreparationObservation? _result;

    internal PreparationMetrics(IQueryPreparationInterceptor[] interceptors)
    {
        foreach (var interceptor in interceptors)
        {
            try
            {
                var events = interceptor.Events;
                var timed = interceptor.TimedEvents & events;
                _handlers.Add((interceptor, events, timed));
                _events |= events;
                _timed |= timed;
            }
            catch (Exception ex) when (!IsFatal(ex))
            {
                // An invalid subscriber does not prevent preparation or other observations.
            }
        }

        _started = Start(QueryPreparationEvents.Result);
    }

    internal long? Start(QueryPreparationEvents kind)
        => (_timed & kind) != 0 ? Stopwatch.GetTimestamp() : null;

    internal readonly struct Stage(PreparationMetrics? owner, QueryPreparationEvents kind) : IDisposable
    {
        private readonly long? _started = owner?.Start(kind);

        public void Dispose() => owner?.Record(kind, null, _started);
    }

    internal void Record(QueryPreparationEvents kind, QueryPreparationOutcome? outcome, long? started)
    {
        if ((_events & kind) != 0)
            _observations.Add(new(kind, outcome, started is long timestamp ? Stopwatch.GetElapsedTime(timestamp) : null));
    }

    internal T Complete<T>(T result, QueryPreparationOutcome outcome)
    {
        if ((_events & QueryPreparationEvents.Result) != 0)
            _result = new(QueryPreparationEvents.Result, outcome,
                _started is long timestamp ? Stopwatch.GetElapsedTime(timestamp) : null);
        return result;
    }

    internal void SuppressResult() => _result = null;

    public void Dispose()
    {
        if (_result is { } result)
            _observations.Add(result);

        foreach (var observation in _observations)
        {
            foreach (var (handler, events, timed) in _handlers)
            {
                if ((events & observation.Event) == 0)
                    continue;

                try
                {
                    handler.OnPreparation((timed & observation.Event) != 0 ? observation : observation with { Elapsed = null });
                }
                catch (Exception ex) when (!IsFatal(ex))
                {
                    // The query's result (or original exception) remains authoritative.
                }
            }
        }
    }

    private static bool IsFatal(Exception error) => error is OutOfMemoryException or StackOverflowException or AccessViolationException;
}
