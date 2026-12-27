using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace NextORM.Core.Tests;

/// <summary>
/// F8: DI registration must produce a single context instance per scope and must fail fast when the
/// options delegate is missing.
/// </summary>
public class DependencyInjectionTests
{
    [Fact]
    public void AddNextOrmContext_Generic_ShouldResolveTheSameInstanceForInterfaceAndConcreteType()
    {
        var services = new ServiceCollection();
        services.AddNextOrmContext<InMemoryDataSession>();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var viaInterface = scope.ServiceProvider.GetRequiredService<IDataSession>();
        var viaConcrete = scope.ServiceProvider.GetRequiredService<InMemoryDataSession>();

        viaInterface.Should().BeSameAs(viaConcrete);
    }

    [Fact]
    public void AddKeyedNextOrmContext_Generic_ShouldResolveTheSameInstanceForInterfaceAndConcreteType()
    {
        var services = new ServiceCollection();
        services.AddKeyedNextOrmContext<InMemoryDataSession>("key");

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var viaInterface = scope.ServiceProvider.GetRequiredKeyedService<IDataSession>("key");
        var viaConcrete = scope.ServiceProvider.GetRequiredKeyedService<InMemoryDataSession>("key");

        viaInterface.Should().BeSameAs(viaConcrete);
    }

    [Fact]
    public void AddNextOrmContext_ShouldReuseTheScopedBuilder()
    {
        var services = new ServiceCollection();
        services.AddNextOrmContext(builder => builder.SessionFactory = _ => new InMemoryDataSession());

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var first = scope.ServiceProvider.GetRequiredService<IDataSession>();
        var second = scope.ServiceProvider.GetRequiredService<IDataSession>();

        first.Should().BeSameAs(second);
    }

    [Fact]
    public void AddKeyedNextOrmContext_ShouldResolveTheKeyedContext()
    {
        var services = new ServiceCollection();
        services.AddKeyedNextOrmContext(builder => builder.SessionFactory = _ => new InMemoryDataSession(), "key");

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredKeyedService<IDataSession>("key")
            .Should().BeOfType<InMemoryDataSession>();
    }

    [Fact]
    public void AddNextOrmContext_NullOptions_ShouldFailFast()
    {
        var services = new ServiceCollection();

        var act = () => services.AddNextOrmContext((Action<DataSessionBuilder>)null!);

        act.Should().Throw<ArgumentNullException>();
    }

    // The remaining public overloads' argument guards. Their only other coverage lives in
    // nextorm.integration.tests, which is outside the Stryker test-project set, so they are pinned in
    // the core project to keep the DI/ServiceCollectionExtensions.cs mutation surface fully accounted
    // for.

    [Fact]
    [Trait("Category", "T221")]
    public void AddNextOrmContext_ProviderOverload_NullArguments_ShouldFailFast()
    {
        var services = new ServiceCollection();

        var nullServices = () => ((IServiceCollection)null!).AddNextOrmContext((_, _) => { });
        nullServices.Should().Throw<ArgumentNullException>();

        var nullOptions = () => services.AddNextOrmContext((Action<IServiceProvider, DataSessionBuilder>)null!);
        nullOptions.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    [Trait("Category", "T221")]
    public void AddKeyedNextOrmContext_ProviderOverload_NullArguments_ShouldFailFast()
    {
        var services = new ServiceCollection();

        var nullServices = () => ((IServiceCollection)null!).AddKeyedNextOrmContext((_, _) => { }, "key");
        nullServices.Should().Throw<ArgumentNullException>();

        var nullOptions = () => services.AddKeyedNextOrmContext((Action<IServiceProvider, DataSessionBuilder>)null!, "key");
        nullOptions.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    [Trait("Category", "T221")]
    public void AddNextOrmContext_ActionOverload_NullServices_ShouldFailFast()
    {
        var nullServices = () => ((IServiceCollection)null!).AddNextOrmContext((Action<DataSessionBuilder>)(_ => { }));

        nullServices.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    [Trait("Category", "T221")]
    public void AddKeyedNextOrmContext_ActionOverload_NullArguments_ShouldFailFast()
    {
        var services = new ServiceCollection();

        var nullServices = () => ((IServiceCollection)null!).AddKeyedNextOrmContext((Action<DataSessionBuilder>)(_ => { }), "key");
        nullServices.Should().Throw<ArgumentNullException>();

        var nullOptions = () => services.AddKeyedNextOrmContext((Action<DataSessionBuilder>)null!, "key");
        nullOptions.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    [Trait("Category", "T221")]
    public void AddNextOrmContext_Generic_NullServices_ShouldFailFast()
    {
        var nullServices = () => ((IServiceCollection)null!).AddNextOrmContext<InMemoryDataSession>();

        nullServices.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    [Trait("Category", "T221")]
    public void AddKeyedNextOrmContext_Generic_NullServices_ShouldFailFast()
    {
        var nullServices = () => ((IServiceCollection)null!).AddKeyedNextOrmContext<InMemoryDataSession>("key");

        nullServices.Should().Throw<ArgumentNullException>();
    }
}
