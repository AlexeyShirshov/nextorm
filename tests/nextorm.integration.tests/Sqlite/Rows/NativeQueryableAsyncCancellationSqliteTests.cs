using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Linq;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

[Collection("Sqlite")]
public sealed class NativeQueryableAsyncCancellationSqliteTests
{
    [Fact]
    public async Task ToListAsyncCancelsDuringSqliteStatementExecution()
    {
        var testToken = TestContext.Current.CancellationToken;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(testToken);
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();

        var callbacks = 0;
        var tokenWasLive = false;
        var armed = true;
        connection.CreateFunction("cancel_inside_statement", () =>
        {
            if (armed && callbacks++ == 0)
            {
                tokenWasLive = !cancellation.IsCancellationRequested;
                cancellation.Cancel();
            }
            return 1;
        });

        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = """
                CREATE TABLE cancellation_seed (Id INTEGER NOT NULL);
                INSERT INTO cancellation_seed VALUES (1), (2);
                CREATE VIEW cancellation_rows AS
                    SELECT Id FROM cancellation_seed WHERE cancel_inside_statement() = 1;
                """;
            setup.ExecuteNonQuery();
        }

        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        var query = context.From<CancellationRow>().AsQueryable().OrderBy(row => row.Id).Select(row => row.Id);
        callbacks.Should().Be(0);

        // SQLite invokes the function only while stepping real SQL, not in a pre-execution interceptor.
        Func<Task> execute = () => query.ToListAsync(cancellation.Token);
        var failure = (await execute.Should().ThrowExactlyAsync<OperationCanceledException>()).Which;
        failure.CancellationToken.Should().Be(cancellation.Token);
        callbacks.Should().BePositive();
        tokenWasLive.Should().BeTrue();

        armed = false;
        (await query.ToListAsync(testToken)).Should().Equal(1, 2);
    }

    [Table("cancellation_rows")]
    private sealed class CancellationRow
    {
        public int Id { get; set; }
    }
}
