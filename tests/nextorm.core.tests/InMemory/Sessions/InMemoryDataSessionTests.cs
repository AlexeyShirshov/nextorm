using FluentAssertions;
using NextORM.Core.Repositories;

namespace NextORM.Core.Tests;

public sealed class InMemoryDataSessionTests
{
    [Fact]
    public void DirectAndRepositoryQueriesUseTheSuppliedSession()
    {
        using var provider = new InMemoryDataSession();
        using var other = new InMemoryDataSession();
        IDataSession session = provider;
        provider.Data[typeof(Row)] = new List<Row> { new() { Id = 1 }, new() { Id = 2 } };
        other.Data[typeof(Row)] = new List<Row> { new() { Id = 99 } };
        var facade = new ApplicationContext(session);

        facade.Session.Should().BeSameAs(session);
        facade.Rows.Session.Should().BeSameAs(session);
        facade.Rows.DataContext.Should().BeSameAs(provider);
        session.From<Row>().Where(row => row.Id > 1).Select(row => row.Id).ToList().Should().Equal(2);
        facade.Rows.ToList().Select(row => row.Id).Should().Equal(1, 2);
        other.From<Row>().Single().Id.Should().Be(99);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExplicitUpsertAndDisposalKeepTheExistingBehavior(bool useSession)
    {
        InMemoryDataContext provider = useSession ? new InMemoryDataSession() : new LegacyContext();
        IDataSession session = provider;
        await using (session)
        {
            var original = new Row { Id = 1, Label = "old" };
            provider.Data[typeof(Row)] = new List<Row> { original };
            var facade = new ApplicationContext(session);
            facade.Rows.ToList().Should().ContainSingle().Which.Should().BeSameAs(original);

            var upsert = facade.Rows.DataContext.CreateMergeBuilder<Row>()
                .Using(new Row { Id = 1, Label = "new" })
                .OnKeys().WhenMatchedUpdate().WhenNotMatchedInsert();

            session.From<Row>().Single().Label.Should().Be("old");
            upsert.Merge().Should().Be(1);
            facade.Rows.ToList().Should().ContainSingle().Which.Label.Should().Be("new");
            provider.IsDisposed.Should().BeFalse();
        }
        provider.IsDisposed.Should().BeTrue();
    }

    private sealed class ApplicationContext(IDataSession session) : RepositoryContext(session: session)
    {
        public IRepository<Row> Rows => Repository<Row>();
    }

    private sealed class LegacyContext : InMemoryDataContext;

    public sealed class Row
    {
        public int Id { get; set; }
        public string Label { get; set; } = "";
    }
}
