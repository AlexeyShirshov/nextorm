using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NextORM.Core;
using NextORM.Core.Repositories;
using NextORM.Linq;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

public sealed class NativeQueryableAsyncBindingTests
{
    [Fact]
    public async Task ExplicitNextormCallWithBothImportsAndRepositoryOverloadPreserveBindings()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var setup = connection.CreateCommand();
        setup.CommandText = "create table async_probe (Id integer primary key); insert into async_probe values (1), (2);";
        setup.ExecuteNonQuery();
        var observer = new CancelAtExecution();
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(observer));
        var repository = new App(context).Rows;
        IQueryable<Row> rows = repository;
        var query = rows.OrderBy(row => row.Id).Select(row => row.Id);
        var token = TestContext.Current.CancellationToken;

        // Both namespaces are in scope; the repository overload remains more specific.
        (await repository.FirstAsync(token)).Id.Should().BePositive();
        (await NextormQueryableAsyncExtensions.ToListAsync(query, token)).Should().Equal(1, 2);

        using var cancellation = new CancellationTokenSource();
        observer.Cancel = cancellation;
        var prior = observer.Executions;
        Func<Task> cancelWhileExecuting = () => NextormQueryableAsyncExtensions.ToListAsync(query, cancellation.Token);
        await cancelWhileExecuting.Should().ThrowAsync<OperationCanceledException>();
        observer.Executions.Should().Be(prior + 1);
        observer.Cancel = null;
        (await NextormQueryableAsyncExtensions.ToListAsync(query, token)).Should().Equal(1, 2);
        observer.Executions.Should().Be(prior + 2);
    }

    private sealed class CancelAtExecution : IQueryInterceptor
    {
        public int Executions { get; private set; }
        public CancellationTokenSource? Cancel { get; set; }

        public void CommandExecuting(CommandEventData eventData, DbCommand command)
        {
            Executions++;
            Cancel?.Cancel();
        }
    }

    private sealed class App(IDataContext context) : RepositoryContext(context)
    {
        public IRepository<Row> Rows => Repository<Row>();
    }

    [Table("async_probe")]
    private sealed class Row
    {
        public int Id { get; set; }
    }
}
