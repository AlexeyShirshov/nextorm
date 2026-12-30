using Microsoft.Extensions.DependencyInjection;

namespace NextORM.Core;

/// <summary>
/// Registers nextorm contexts with scoped lifetimes. For type-based registrations, resolving the concrete
/// context and <see cref="IDataSession"/> returns the same instance. Factory-based registrations require a
/// non-null options delegate.
/// </summary>
public static partial class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers an unkeyed <see cref="IDataSession"/> (and its scoped <see cref="DataSessionBuilder"/>)
    /// configured by <paramref name="optionsBuilder"/>, which may resolve services from the provider.
    /// </summary>
    /// <param name="services">The service collection to register into.</param>
    /// <param name="optionsBuilder">Delegate that configures the builder using the current <see cref="IServiceProvider"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="optionsBuilder"/> is <see langword="null"/>.</exception>
    public static void AddNextOrmContext(this IServiceCollection services, Action<IServiceProvider, DataSessionBuilder> optionsBuilder)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(optionsBuilder);

        services.RegisterContextFactory(null, optionsBuilder);
    }

    /// <summary>
    /// Registers a keyed <see cref="IDataSession"/> (and its scoped <see cref="DataSessionBuilder"/>)
    /// configured by <paramref name="optionsBuilder"/>, which may resolve services from the provider.
    /// </summary>
    /// <param name="services">The service collection to register into.</param>
    /// <param name="optionsBuilder">Delegate that configures the builder using the current <see cref="IServiceProvider"/>.</param>
    /// <param name="serviceKey">The key under which the context is registered.</param>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="optionsBuilder"/> is <see langword="null"/>.</exception>
    public static void AddKeyedNextOrmContext(this IServiceCollection services, Action<IServiceProvider, DataSessionBuilder> optionsBuilder, object? serviceKey)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(optionsBuilder);

        services.RegisterContextFactory(serviceKey, optionsBuilder);
    }

    /// <summary>
    /// Registers an unkeyed <see cref="IDataSession"/> (and its scoped <see cref="DataSessionBuilder"/>)
    /// configured by <paramref name="optionsBuilder"/>.
    /// </summary>
    /// <param name="services">The service collection to register into.</param>
    /// <param name="optionsBuilder">Delegate that configures the builder.</param>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="optionsBuilder"/> is <see langword="null"/>.</exception>
    public static void AddNextOrmContext(this IServiceCollection services, Action<DataSessionBuilder> optionsBuilder)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(optionsBuilder);

        services.RegisterContextFactory(null, (_, builder) => optionsBuilder(builder));
    }

    /// <summary>
    /// Registers a keyed <see cref="IDataSession"/> (and its scoped <see cref="DataSessionBuilder"/>)
    /// configured by <paramref name="optionsBuilder"/>.
    /// </summary>
    /// <param name="services">The service collection to register into.</param>
    /// <param name="optionsBuilder">Delegate that configures the builder.</param>
    /// <param name="serviceKey">The key under which the context is registered.</param>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="optionsBuilder"/> is <see langword="null"/>.</exception>
    public static void AddKeyedNextOrmContext(this IServiceCollection services, Action<DataSessionBuilder> optionsBuilder, object? serviceKey)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(optionsBuilder);

        services.RegisterContextFactory(serviceKey, (_, builder) => optionsBuilder(builder));
    }

    /// <summary>
    /// Registers the concrete context type <typeparamref name="T"/> once per scope and forwards
    /// <see cref="IDataSession"/> to it, so both resolve to the same instance.
    /// </summary>
    /// <typeparam name="T">The concrete context type to register.</typeparam>
    /// <param name="services">The service collection to register into.</param>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static void AddNextOrmContext<T>(this IServiceCollection services)
        where T : class, IDataSession
    {
        ArgumentNullException.ThrowIfNull(services);

        services.RegisterContextType<T>(null);
    }

    /// <summary>
    /// Registers the concrete context type <typeparamref name="T"/> under a key once per scope and
    /// forwards the keyed <see cref="IDataSession"/> to it, so both resolve to the same instance.
    /// </summary>
    /// <typeparam name="T">The concrete context type to register.</typeparam>
    /// <param name="services">The service collection to register into.</param>
    /// <param name="serviceKey">The key under which the context is registered.</param>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static void AddKeyedNextOrmContext<T>(this IServiceCollection services, object? serviceKey)
        where T : class, IDataSession
    {
        ArgumentNullException.ThrowIfNull(services);

        services.RegisterContextType<T>(serviceKey);
    }

    /// <summary>
    /// Options-driven path: registers a scoped <see cref="DataSessionBuilder"/> built by
    /// <paramref name="optionsBuilder"/> plus an <see cref="IDataSession"/> factory that turns it into a
    /// context.
    /// </summary>
    private static void RegisterContextFactory(this IServiceCollection services, object? serviceKey, Action<IServiceProvider, DataSessionBuilder> optionsBuilder)
    {
        if (serviceKey is null)
        {
            services.AddScoped(sp =>
            {
                var builder = new DataSessionBuilder(sp);
                optionsBuilder(sp, builder);
                return builder;
            });

            services.AddScoped(sp => sp.GetRequiredService<DataSessionBuilder>().CreateDataSession());
        }
        else
        {
            services.AddKeyedScoped(serviceKey, (sp, _) =>
            {
                var builder = new DataSessionBuilder(sp);
                optionsBuilder(sp, builder);
                return builder;
            });

            services.AddKeyedScoped(serviceKey, (sp, k) => sp.GetRequiredKeyedService<DataSessionBuilder>(k).CreateDataSession());
        }
    }

    /// <summary>
    /// Type-driven path: registers the concrete context once per scope and forwards
    /// <see cref="IDataSession"/> to it, so both resolve to the same instance.
    /// </summary>
    private static void RegisterContextType<T>(this IServiceCollection services, object? serviceKey)
        where T : class, IDataSession
    {
        if (serviceKey is null)
        {
            services.AddScoped<T>();
            services.AddScoped<IDataSession>(sp => sp.GetRequiredService<T>());
        }
        else
        {
            services.AddKeyedScoped<T>(serviceKey);
            services.AddKeyedScoped<IDataSession>(serviceKey, (sp, k) => sp.GetRequiredKeyedService<T>(k));
        }
    }
}
