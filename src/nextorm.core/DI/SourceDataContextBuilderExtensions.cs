namespace NextORM.Core;

/// <summary>Configures read-only CSV, XLSX, and OData providers for Nextorm.</summary>
public static class SourceDataContextBuilderExtensions
{
    /// <summary>Uses a local CSV file with a header row as the source of typed queries.</summary>
    /// <param name="builder">The context builder.</param>
    /// <param name="path">The local CSV path.</param>
    /// <returns>The same context builder.</returns>
    public static DataContextBuilder UseCsv(this DataContextBuilder builder, string path)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var source = FileContext.Csv(path);
        builder.Factory = options => new FileDataContext(options, source);
        return builder;
    }

    /// <summary>Uses the named worksheet in a local XLSX workbook as the source of typed queries.</summary>
    /// <param name="builder">The context builder.</param>
    /// <param name="path">The local XLSX path.</param>
    /// <param name="worksheet">The exact worksheet name.</param>
    /// <returns>The same context builder.</returns>
    public static DataContextBuilder UseXlsx(this DataContextBuilder builder, string path, string worksheet)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var source = FileContext.Xlsx(path, worksheet);
        builder.Factory = options => new FileDataContext(options, source);
        return builder;
    }

    /// <summary>Uses a trusted OData v4 service for typed read-only queries.</summary>
    /// <param name="builder">The context builder.</param>
    /// <param name="serviceRoot">The root URL of the OData service.</param>
    /// <param name="configure">Registers the entity sets available to the context.</param>
    /// <returns>The same context builder.</returns>
    public static DataContextBuilder UseOData(this DataContextBuilder builder, Uri serviceRoot, Action<ODataOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(serviceRoot);
        ArgumentNullException.ThrowIfNull(configure);
        var mappings = new ODataOptions();
        configure(mappings);
        var entitySets = mappings.EntitySets.ToArray();
        builder.Factory = options =>
        {
            var source = new WebContext(serviceRoot);
            try
            {
                foreach (var (type, set) in entitySets)
                    source.Map(type, set);
                return new WebDataContext(options, source);
            }
            catch
            {
                source.Dispose();
                throw;
            }
        };
        return builder;
    }
}

/// <summary>Entity set mappings for an OData provider.</summary>
public sealed class ODataOptions
{
    internal ODataOptions() { }

    internal Dictionary<Type, string> EntitySets { get; } = [];

    /// <summary>Maps a model to an entity set. Mark its mapped members with <c>JsonPropertyName</c>.</summary>
    /// <typeparam name="TEntity">The model for the entity set.</typeparam>
    /// <param name="entitySet">The OData entity set name.</param>
    public void Map<TEntity>(string entitySet) where TEntity : class, new()
        => EntitySets.Add(typeof(TEntity), WebMapping.ValidateName(entitySet));
}
