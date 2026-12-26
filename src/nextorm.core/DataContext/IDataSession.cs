namespace NextORM.Core;

/// <summary>Accesses provider data without taking ownership of repositories built over the session.</summary>
/// <remarks>Provider implementations share the query infrastructure exposed by <see cref="IDataContext"/>.</remarks>
public interface IDataSession : IDisposable, IAsyncDisposable
{
    // Retains the original query-builder and executor identity at the compatibility boundary.
    internal IDataContext QueryContext { get; }
}
