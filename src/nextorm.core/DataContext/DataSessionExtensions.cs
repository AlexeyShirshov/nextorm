namespace NextORM.Core;

/// <summary>Starts queries over a provider session.</summary>
public static class DataSessionExtensions
{
    /// <summary>Starts a query for the mapped entity type.</summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="session">The provider session.</param>
    /// <param name="configEntity">Optional mapping configuration.</param>
    /// <returns>A query builder over the same provider.</returns>
    public static EntityBuilder<T> From<T>(this IDataSession session, Action<EntityMetadataBuilder<T>>? configEntity = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.QueryContext.From(configEntity);
    }
}
