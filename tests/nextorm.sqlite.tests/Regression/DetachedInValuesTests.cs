using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Sqlite.Tests;

public sealed class DetachedInValuesTests
{
    [Table("detached_in_row")]
    private sealed class Row
    {
        public int Id { get; set; }
    }

    [Fact]
    public void PublicReentry_BindsCurrentValuesAtSameAndDifferentListSizes()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var setup = connection.CreateCommand();
        setup.CommandText = """
            create table detached_in_row (id integer primary key);
            insert into detached_in_row (id) values (1), (2), (3);
            """;
        setup.ExecuteNonQuery();

        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        var cancellationToken = TestContext.Current.CancellationToken;
        var values = new List<int> { 1 };
        var original = context.From<Row>().Where(row => values.Contains(row.Id)).Select(row => row.Id);
        original.PrepareBuffered(cancellationToken: cancellationToken).ToList(context).Should().Equal(1);
        var detached = (QueryCommand<int>)original.CloneForCache();

        values[0] = 3;
        context.GetPreparedQueryCommand(detached, false, false, cancellationToken)
            .ToList(context).Should().Equal(3);

        values.Add(2);
        context.GetPreparedQueryCommand(detached, false, false, cancellationToken)
            .ToList(context).OrderBy(static id => id).Should().Equal(2, 3);
    }
}
