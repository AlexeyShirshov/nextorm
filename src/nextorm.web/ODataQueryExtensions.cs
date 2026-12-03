namespace NextORM.Core;

/// <summary>Provides OData-specific query operators.</summary>
public static class ODataQueryExtensions
{
    /// <summary>Applies an OData v4 <c>$search</c> expression to an entity query.</summary>
    /// <typeparam name="TEntity">The mapped entity type.</typeparam>
    /// <param name="builder">The query over an OData entity set.</param>
    /// <param name="expression">The complete OData search expression.</param>
    /// <returns>A new query builder with the search applied.</returns>
    public static EntityBuilder<TEntity> Search<TEntity>(this EntityBuilder<TEntity> builder, string expression)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(expression);
        var options = builder.SourceQueryOptions as WebQueryOptions ?? WebQueryOptions.Empty;
        if (builder.DataProvider is not WebDataContext || options.Search is not null)
            throw new NotSupportedException("Search requires the OData provider and can only be specified once.");

        return builder.WithSourceQueryOptions(options with { Search = expression });
    }
}
