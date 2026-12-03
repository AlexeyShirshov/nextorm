using System.Linq.Expressions;

namespace NextORM.Core;

public partial class EntityBuilder<TEntity>
{
    private WebQueryOptions? _webOptions;

    internal EntityBuilder<TEntity> WithODataSearch(string expression)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expression);
        if (RequireContext is not WebDataContext || _webOptions?.Search is not null)
            throw new NotSupportedException("Search requires the OData provider and can only be specified once.");

        var builder = Clone();
        builder._webOptions = (_webOptions ?? WebQueryOptions.Empty) with { Search = expression };
        return builder;
    }

    private EntityBuilder<TEntity> AddWebExpansion<TChild>(SourceDataContext source, LambdaExpression navigation,
        bool collection, EagerLoadMode mode, Func<IDataContext, EntityBuilder<TChild>>? childQuery)
    {
        if (source is not WebDataContext web || mode != EagerLoadMode.Default)
            throw SourceDataContext.Unsupported();

        var child = childQuery is null ? null : (childQuery(source)
            ?? throw new InvalidOperationException("LoadWith child configuration returned no query.")).ToCommand();
        var expansion = web.Expansion<TChild>(navigation, collection, child);
        var options = _webOptions ?? WebQueryOptions.Empty;
        if (options.Expansions.Any(item => item.Name == expansion.Name))
            throw new InvalidOperationException($"OData expansion '{expansion.Name}' was already requested.");

        var builder = Clone();
        builder._webOptions = options with { Expansions = [.. options.Expansions, expansion] };
        return builder;
    }
}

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
        return builder.WithODataSearch(expression);
    }
}
