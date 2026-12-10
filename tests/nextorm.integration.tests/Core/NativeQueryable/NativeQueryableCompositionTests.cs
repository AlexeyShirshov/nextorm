using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

public sealed class NativeQueryableCompositionTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void WhereThenSelectExecutesOneEquivalentNativeCommand(int count)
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
                    "insert into simple_entity (id) values (40), (41), (42), (43);";
                setup.ExecuteNonQuery();
            }

            using var context = new SqliteDataContext(connectionString, new DataContextBuilder().AddInterceptor(observer));
            var source = context.From<ISimpleEntity>().Where(row => row.Id > 40);
            var root = source.AsQueryable();
            var filtered = Queryable.Where(root, row => row.Id <= 40 + count);
            var query = Queryable.Select(filtered, row => new { row.Id, Doubled = row.Id * 2 });
            var recreatedFilter = (IQueryable<ISimpleEntity>)root.Provider.CreateQuery(filtered.Expression);
            var recreated = recreatedFilter.Provider.CreateQuery(query.Expression);
            recreated.ElementType.Should().Be(query.ElementType);
            observer.Commands.Should().BeEmpty();

            var actual = query.ToArray();
            var sql = observer.Commands.Should().ContainSingle().Which;
            sql.ToUpperInvariant().Should().Contain("WHERE").And.Contain("*");

            observer.Commands.Clear();
            var expected = source.Where(row => row.Id <= 40 + count)
                .Select(row => new { row.Id, Doubled = row.Id * 2 }).ToArray();
            expected.Should().HaveCount(count);
            actual.Should().BeEquivalentTo(expected);
            observer.Commands.Should().Equal(sql);

            observer.Commands.Clear();
            Enumerable.Cast<object>(recreated).ToArray().Should().BeEquivalentTo(expected.Cast<object>());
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
}
