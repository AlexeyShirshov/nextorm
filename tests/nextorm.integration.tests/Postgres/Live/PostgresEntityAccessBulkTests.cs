using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

public sealed class PostgresEntityAccessBulkTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeBulkInsert_DenialLeavesTheTargetEmpty(bool asynchronous)
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL endpoint.");
        var token = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TEMP TABLE access_bulk_rows (id integer NOT NULL)";
        await command.ExecuteNonQueryAsync(token);

        var interceptor = new InsertPolicy();
        using var context = new PostgresDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        var bulk = context.CreateBulkInsertBuilder<AccessBulkRow>(new BulkInsertOptions { Mode = BulkInsertMode.Native })
            .Values([new AccessBulkRow { Id = 42 }, new AccessBulkRow { Id = 43 }]);
        async Task<int> Write() => asynchronous ? await bulk.BulkInsertAsync(token) : bulk.BulkInsert();

        await FluentActions.Awaiting(() => Write()).Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Insert on '*{nameof(AccessBulkRow)}'*");
        command.CommandText = "SELECT COUNT(*) FROM access_bulk_rows";
        (await command.ExecuteScalarAsync(token)).Should().Be(0L);

        interceptor.Allowed = true;
        (await Write()).Should().Be(2);
        (await command.ExecuteScalarAsync(token)).Should().Be(2L);
        interceptor.Requests.Should().Equal(
            (typeof(AccessBulkRow), EntityOperation.Insert, context),
            (typeof(AccessBulkRow), EntityOperation.Insert, context));
    }

    [SqlTable("access_bulk_rows")]
    private sealed class AccessBulkRow
    {
        [Column("id")]
        public int Id { get; set; }
    }

    private sealed class InsertPolicy : IEntityAccessInterceptor
    {
        public bool Allowed { get; set; }
        public List<(Type, EntityOperation, IDataContext)> Requests { get; } = [];

        public bool IsAllowed(Type entityType, EntityOperation operation, IDataContext dataContext)
        {
            Requests.Add((entityType, operation, dataContext));
            return Allowed;
        }
    }
}
