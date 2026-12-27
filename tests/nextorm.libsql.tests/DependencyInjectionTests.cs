using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NextORM.Core;
using Xunit;

namespace NextORM.LibSql.Tests;

/// <summary>
/// DCX-002-LIBSQL: the libSQL context resolves through dependency injection. Registration is lazy,
/// so a placeholder endpoint is enough here; the live DI-interceptor observation runs in the
/// opt-in libSQL integration lane through the shared <c>DiProviderConfigurator</c> branch.
/// </summary>
public sealed class DependencyInjectionTests
{
    private const string Placeholder = "Data Source=http://localhost:1";

    [Fact]
    public void AddNextOrmContext_LibSqlBuilder_ShouldResolveTheSameLibSqlContextWithinAScope()
    {
        var services = new ServiceCollection();
        services.AddNextOrmContext(builder => builder.UseLibSql(Placeholder));

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var first = scope.ServiceProvider.GetRequiredService<IDataSession>();
        var second = scope.ServiceProvider.GetRequiredService<IDataSession>();

        first.Should().BeOfType<LibSqlDataSession>();
        first.Should().BeSameAs(second, "the context is scoped, so one scope reuses one instance");
    }

    [Fact]
    public void AddKeyedNextOrmContext_LibSqlBuilder_ShouldResolveTheKeyedLibSqlContext()
    {
        var services = new ServiceCollection();
        services.AddKeyedNextOrmContext(builder => builder.UseLibSql(Placeholder), "libsql");

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredKeyedService<IDataSession>("libsql")
            .Should().BeOfType<LibSqlDataSession>();
    }
}
