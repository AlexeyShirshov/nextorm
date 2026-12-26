namespace NextORM.Core;

/// <summary>
/// An in-memory data session that queries data supplied through <see cref="InMemoryDataContext.Data"/>.
/// </summary>
public sealed class InMemoryDataSession : InMemoryDataContext
{
    /// <summary>Creates an empty in-memory data session.</summary>
    public InMemoryDataSession()
    {
    }

    internal InMemoryDataSession(DataContextBuilder builder) : base(builder)
    {
    }
}
