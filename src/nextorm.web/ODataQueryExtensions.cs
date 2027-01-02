using System.Linq.Expressions;

namespace NextORM.Core;

/// <summary>Provides OData-specific query operators.</summary>
public static class ODataQueryExtensions
{
    /// <summary>Sends this query's initial request as POST to /$query.</summary>
    public static EntityBuilder<TEntity> WithQueryBody<TEntity>(this EntityBuilder<TEntity> builder) =>
        builder.WithQueryBody(true);

    /// <summary>Overrides whether this OData query sends its initial request as POST to /$query.</summary>
    public static EntityBuilder<TEntity> WithQueryBody<TEntity>(this EntityBuilder<TEntity> builder, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (builder.DataProvider is not WebDataContext)
            throw new NotSupportedException("WithQueryBody requires the OData provider.");
        var options = builder.SourceQueryOptions as WebQueryOptions ?? WebQueryOptions.Empty;
        return builder.WithSourceQueryOptions(options with { UseQueryBody = enabled });
    }

    /// <summary>Copies the OData command so its initial request is POST to /$query.</summary>
    public static QueryCommand<TResult> WithQueryBody<TResult>(this QueryCommand<TResult> command) =>
        command.WithQueryBody(true);

    /// <summary>Copies the OData command with a per-request POST or GET override.</summary>
    public static QueryCommand<TResult> WithQueryBody<TResult>(this QueryCommand<TResult> command, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.DataContext is not WebDataContext || command.CustomData is not (null or WebQueryOptions))
            throw new NotSupportedException("WithQueryBody requires an OData query command.");
        var options = command.CustomData as WebQueryOptions ?? WebQueryOptions.Empty;
        var copy = (QueryCommand<TResult>)command.Clone();
        copy.CustomData = options with { UseQueryBody = enabled };
        return copy;
    }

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

    /// <summary>Reads the rows and total matching count in a single OData collection request.</summary>
    public static Task<(IReadOnlyList<TEntity> Rows, long TotalCount)> ToListWithCount<TEntity>(
        this EntityBuilder<TEntity> builder, CancellationToken cancellationToken = default) where TEntity : class, new()
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (builder.DataProvider is not WebDataContext web)
            throw new NotSupportedException("ToListWithCount requires the OData provider.");
        return web.ReadWithCount<TEntity>(builder.ToCommand(), cancellationToken);
    }

    /// <summary>Loads only the selected scalar properties into the entity, including inside LoadWith.</summary>
    public static EntityBuilder<TEntity> SelectFields<TEntity>(this EntityBuilder<TEntity> builder,
        params Expression<Func<TEntity, object?>>[] selectors)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(selectors);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(selectors.Length);
        if (builder.DataProvider is not WebDataContext)
            throw new NotSupportedException("SelectFields requires the OData provider.");
        var options = builder.SourceQueryOptions as WebQueryOptions ?? WebQueryOptions.Empty;
        return builder.WithSourceQueryOptions(options with { Fields = [.. selectors] });
    }
}

/// <summary>Represents service-specific scalar expressions in translated OData queries.</summary>
public static class ODataFunctions
{
    /// <summary>Uses a trusted OData expression in a Where, OrderBy, or Select lambda.</summary>
    /// <remarks>The expression uses service-side names and literal syntax. Do not interpolate untrusted values.</remarks>
    public static TResult Expression<TResult>(string expression) =>
        throw new InvalidOperationException("An OData expression can only be used in a translated query.");

    /// <summary>Calls a canonical or service-defined function with translated arguments.</summary>
    /// <remarks>Use a service-qualified name for a custom function and <see cref="Parameter{T}"/> for named arguments.</remarks>
    public static TResult Call<TResult>(string name, params object?[] arguments) =>
        throw new InvalidOperationException("An OData function can only be used in a translated query.");

    /// <summary>Calls a service function bound to the current entity or a mapped resource.</summary>
    public static TResult CallBound<TResult>(object receiver, string name, params object?[] arguments) =>
        throw new InvalidOperationException("An OData function can only be used in a translated query.");

    /// <summary>Names an argument passed to a service-defined OData function.</summary>
    public static object Parameter<T>(string name, T value) =>
        throw new InvalidOperationException("An OData function parameter can only be used in a translated query.");
}

/// <summary>Specifies the qualified EDM name of a mapped enum type.</summary>
[AttributeUsage(AttributeTargets.Enum)]
public sealed class ODataTypeNameAttribute(string name) : Attribute
{
    /// <summary>Gets the namespace-qualified EDM type name.</summary>
    public string Name { get; } = name;
}
