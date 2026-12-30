using Microsoft.Extensions.DependencyInjection;

namespace NextORM.Core;

public static partial class ServiceCollectionExtensions
{
    /// <summary>Registers a scoped session configured using the current service provider.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="optionsBuilder">Configures the session builder using services from the current scope.</param>
    public static void AddNextOrmSession(this IServiceCollection services, Action<IServiceProvider, DataSessionBuilder> optionsBuilder)
        => AddKeyedNextOrmSession(services, optionsBuilder, null);

    /// <summary>Registers a keyed scoped session configured using the current service provider.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="optionsBuilder">Configures the session builder using services from the current scope.</param>
    /// <param name="serviceKey">The session key, or <see langword="null"/> for an unkeyed registration.</param>
    public static void AddKeyedNextOrmSession(this IServiceCollection services, Action<IServiceProvider, DataSessionBuilder> optionsBuilder, object? serviceKey)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(optionsBuilder);

        // Each descriptor owns its configuration; do not resolve the legacy scoped builder.
        if (serviceKey is null)
            services.AddScoped<IDataSession>(sp => CreateSession(sp, optionsBuilder));
        else
            services.AddKeyedScoped<IDataSession>(serviceKey, (sp, _) => CreateSession(sp, optionsBuilder));
    }

    /// <summary>Registers a scoped session configured by a builder delegate.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="optionsBuilder">Configures the session builder.</param>
    public static void AddNextOrmSession(this IServiceCollection services, Action<DataSessionBuilder> optionsBuilder)
        => AddKeyedNextOrmSession(services, optionsBuilder, null);

    /// <summary>Registers a keyed scoped session configured by a builder delegate.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="optionsBuilder">Configures the session builder.</param>
    /// <param name="serviceKey">The session key, or <see langword="null"/> for an unkeyed registration.</param>
    public static void AddKeyedNextOrmSession(this IServiceCollection services, Action<DataSessionBuilder> optionsBuilder, object? serviceKey)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);
        AddKeyedNextOrmSession(services, (_, builder) => optionsBuilder(builder), serviceKey);
    }

    /// <summary>Registers a concrete session and its <see cref="IDataSession"/> alias in the same scope.</summary>
    /// <typeparam name="T">The session type. Its disposal methods must be idempotent.</typeparam>
    /// <param name="services">The service collection.</param>
    public static void AddNextOrmSession<T>(this IServiceCollection services)
        where T : class, IDataSession
        => AddKeyedNextOrmSession<T>(services, null);

    /// <summary>Registers a concrete session and its <see cref="IDataSession"/> alias under the same key.</summary>
    /// <typeparam name="T">The session type. Its disposal methods must be idempotent.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="serviceKey">The session key, or <see langword="null"/> for an unkeyed registration.</param>
    public static void AddKeyedNextOrmSession<T>(this IServiceCollection services, object? serviceKey)
        where T : class, IDataSession
    {
        ArgumentNullException.ThrowIfNull(services);
        if (serviceKey is null)
        {
            services.AddScoped<T>();
            services.AddScoped<IDataSession>(sp => sp.GetRequiredService<T>());
        }
        else
        {
            services.AddKeyedScoped<T>(serviceKey);
            services.AddKeyedScoped<IDataSession>(serviceKey, (sp, key) => sp.GetRequiredKeyedService<T>(key));
        }
    }

    private static IDataSession CreateSession(IServiceProvider services, Action<IServiceProvider, DataSessionBuilder> configure)
    {
        var builder = new DataSessionBuilder(services);
        configure(services, builder);
        return builder.CreateDataSession();
    }
}
