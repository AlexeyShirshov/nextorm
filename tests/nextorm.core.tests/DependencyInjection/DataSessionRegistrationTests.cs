using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NextORM.Core.Repositories;

namespace NextORM.Core.Tests;

public sealed class DataSessionRegistrationTests
{
    [Fact]
    public void ABuilderCanConfigureBothFactorySlotsWithoutReplacingEither()
    {
        var builder = new DataSessionBuilder().UseInMemoryContext().UseInMemorySession();
        using var legacy = builder.CreateDataSession();
        using var session = builder.CreateDataSession();
        legacy.Should().BeOfType<InMemoryDataSession>();
        session.Should().BeOfType<InMemoryDataSession>();
        session.Should().NotBeSameAs(legacy);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 2)]
    public async Task RegistrationResolvesTheSessionAlongsideTheLegacyContext(bool keyed, int mode)
    {
        const string key = "session";
        var services = new ServiceCollection();
        services.AddScoped<Marker>();
        services.AddKeyedNextOrmSession(b => b.UseInMemorySession(), "other");
        if (keyed)
            services.AddKeyedNextOrmContext(b => b.UseInMemoryContext(), key);
        else
            services.AddNextOrmContext(b => b.UseInMemoryContext());

        Marker? configured = null;
        switch (mode)
        {
            case 0 when keyed: services.AddKeyedNextOrmSession<InMemoryDataSession>(key); break;
            case 0: services.AddNextOrmSession<InMemoryDataSession>(); break;
            case 1 when keyed: services.AddKeyedNextOrmSession(b => b.UseInMemorySession(), key); break;
            case 1: services.AddNextOrmSession(b => b.UseInMemorySession()); break;
            case 2 when keyed:
                services.AddKeyedNextOrmSession((sp, b) =>
                {
                    configured = sp.GetRequiredService<Marker>();
                    b.UseInMemorySession();
                }, key);
                break;
            default:
                services.AddNextOrmSession((sp, b) =>
                {
                    configured = sp.GetRequiredService<Marker>();
                    b.UseInMemorySession();
                });
                break;
        }

        InMemoryDataSession actual;
        await using (var root = services.BuildServiceProvider())
        {
            await using (var scope = root.CreateAsyncScope())
            {
                var sp = scope.ServiceProvider;
                var session = Resolve<IDataSession>(sp);
                actual = session.Should().BeOfType<InMemoryDataSession>().Subject;
                Resolve<IDataSession>(sp).Should().BeSameAs(session);
                if (mode == 0)
                    Resolve<InMemoryDataSession>(sp).Should().BeSameAs(session);
                if (mode == 2)
                    configured.Should().BeSameAs(sp.GetRequiredService<Marker>());

                var legacy = Resolve<IDataSession>(sp);
                legacy.Should().BeOfType<InMemoryDataSession>();
                Resolve<IDataSession>(sp).Should().BeSameAs(legacy);

                actual.Data[typeof(Row)] = new List<Row> { new() { Id = 42 } };
                var facade = new Facade(session);
                facade.Session.Should().BeSameAs(session);
                facade.Rows.Session.Should().BeSameAs(session);
                facade.Rows.Single().Id.Should().Be(42);
                var other = sp.GetRequiredKeyedService<IDataSession>("other").Should().BeOfType<InMemoryDataSession>().Subject;
                other.Should().NotBeSameAs(session);
                other.Data[typeof(Row)] = new List<Row> { new() { Id = 7 } };
                other.From<Row>().Single().Id.Should().Be(7);
                using var another = root.CreateScope();
                Resolve<IDataSession>(another.ServiceProvider).Should().NotBeSameAs(session);
            }

            actual.IsDisposed.Should().BeTrue();
        }
        actual.IsDisposed.Should().BeTrue();

        T Resolve<T>(IServiceProvider sp) where T : notnull
            => keyed ? sp.GetRequiredKeyedService<T>(key) : sp.GetRequiredService<T>();
    }

    private sealed class Marker;
    private sealed class Facade(IDataSession session) : RepositoryContext(session: session)
    {
        public IRepository<Row> Rows => Repository<Row>();
    }

    public sealed class Row
    {
        public int Id { get; set; }
    }
}
