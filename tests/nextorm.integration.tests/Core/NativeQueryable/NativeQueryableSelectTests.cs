using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

public sealed class NativeQueryableSelectTests : ProviderTestSuite
{
    protected override ITestProvider Provider => SqliteTestProvider.Instance;

    [Fact]
    public void SelectStartsNativeSqliteCommandOnlyOnEnumeration()
    {
        var path = Path.Combine(Path.GetTempPath(), $"nextorm-queryable-{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={path};Pooling=False";
        var observer = new CommandObserver();
        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using var setup = connection.CreateCommand();
                setup.CommandText = "create table simple_entity (id integer primary key);" +
                    "insert into simple_entity (id) values (42), (43);";
                setup.ExecuteNonQuery();
            }

            using var context = new SqliteDataContext(connectionString, new DataContextBuilder().AddInterceptor(observer));
            var source = context.From<ISimpleEntity>().Where(row => row.Id == 42);
            var query = Queryable.Select(source.AsQueryable(), row => row.Id * 2);
            observer.Commands.Should().BeEmpty();

            query.ToArray().Should().Equal(84);
            var sql = observer.Commands.Should().ContainSingle().Which;
            sql.Should().Contain("simple_entity").And.Contain("*");

            observer.Commands.Clear();
            source.Select(row => row.Id * 2).ToArray().Should().Equal(84);
            observer.Commands.Should().Equal(sql);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private sealed class CommandObserver : IQueryInterceptor
    {
        internal List<string> Commands { get; } = [];

        public void CommandExecuting(CommandEventData eventData, DbCommand command)
            => Commands.Add(command.CommandText);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void SelectEnumeratesNativeRows(int limit)
    {
        var source = _sut.DataProvider.From<ISimpleEntity>().Where(row => row.Id <= limit);
        var root = source.AsQueryable();
        var query = Queryable.Select(root, row => new { row.Id, Doubled = row.Id * 2 });

        var command = source.Select(row => new { row.Id, Doubled = row.Id * 2 });
        var expected = command.ToList();
        expected.Should().HaveCount(limit);
        query.ToArray().Should().BeEquivalentTo(expected);
        var recreated = root.Provider.CreateQuery(query.Expression);
        recreated.ElementType.Should().Be(query.ElementType);
        Enumerable.Cast<object>(recreated).ToArray().Should().BeEquivalentTo(expected.Cast<object>());
        query.Count().Should().Be(_sut.DataProvider.From(command).Count()).And.Be(limit);
        root.ToArray().Select(row => row.Id).Should().BeEquivalentTo(expected.Select(row => row.Id));
        query.Select(row => row.Doubled + 1).ToArray()
            .Should().BeEquivalentTo(expected.Select(row => row.Doubled + 1));
    }

    [Fact]
    public void UnsupportedOperatorsRefuseRatherThanExecuteLocally()
    {
        var source = _sut.DataProvider.From<ISimpleEntity>();
        var root = source.AsQueryable();
        var projection = Queryable.Select(root, row => row.Id);

        // Issue-511: indexed Select is mapped onto the engine numbering step; an unordered source is
        // still refused with the typed ordered-source reason when the query is prepared.
        FluentActions.Invoking(() => Queryable.Select(root, (row, index) => row.Id + index).ToList())
            .Should().Throw<NotSupportedException>().WithMessage("*ordered source*");
        var otherRoot = source.AsQueryable();
        FluentActions.Invoking(() => otherRoot.Provider.CreateQuery(projection.Expression))
            .Should().Throw<NotSupportedException>().WithMessage("*directly on its own root*");
    }
}
