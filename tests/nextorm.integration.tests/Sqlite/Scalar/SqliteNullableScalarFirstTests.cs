using System.ComponentModel.DataAnnotations;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

public sealed class SqliteNullableScalarFirstTests
{
    [SqlTable("nullable_scalar_first")]
    public sealed class Row
    {
        [Key]
        public int Id { get; set; }
        public int? Value { get; set; }
    }

    [Fact]
    public async Task CardinalityTerminalsDistinguishNullValueFromNoRowOnReusedShape()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var setup = connection.CreateCommand();
        setup.CommandText = "create table nullable_scalar_first (Id integer primary key, Value integer null); insert into nullable_scalar_first values (1, 7), (2, null);";
        await setup.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        using var context = new SqliteDataContext(connection, new DataContextBuilder());

        var id = 1;
        var selected = context.From<Row>().Where(row => row.Id == id).Select(row => row.Value);
        selected.First().Should().Be(7);
        (await selected.FirstAsync()).Should().Be(7);
        id = 2;
        selected.First().Should().BeNull();
        (await selected.FirstAsync()).Should().BeNull();

        var boxed = context.From<Row>().Where(row => row.Id == id).Select(row => (object?)row.Value);
        var prepared = (DbPreparedQueryCommand<object?>)context.GetPreparedQueryCommand(
            boxed, false, false, TestContext.Current.CancellationToken);
        prepared.DbCommand.CommandText.Should().StartWith("select Value");
        boxed.First().Should().BeNull();
        (await boxed.FirstAsync()).Should().BeNull();
        context.From<Row>().OrderBy(row => row.Id).Select(row => row.Value).Last().Should().BeNull();
        (await context.From<Row>().OrderBy(row => row.Id).Select(row => row.Value).LastAsync()).Should().BeNull();

        id = 3;
        selected.ToList().Should().BeEmpty();
        FluentActions.Invoking(() => selected.First()).Should().Throw<InvalidOperationException>();
        await FluentActions.Awaiting(async () => { await selected.FirstAsync(); }).Should().ThrowAsync<InvalidOperationException>();
        selected.FirstOrDefault().Should().BeNull();
    }
}
