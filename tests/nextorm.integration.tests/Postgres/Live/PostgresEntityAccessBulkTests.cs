using System.Collections;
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

    [Fact]
    public async Task PreparedDeferredCteBatch_ReauthorizesAndKeepsCapturedValues()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL endpoint.");
        var token = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        await connection.OpenAsync(token);
        await using (var setup = connection.CreateCommand())
        {
            setup.CommandText = "CREATE TEMP TABLE access_bulk_rows (id integer NOT NULL PRIMARY KEY)";
            await setup.ExecuteNonQueryAsync(token);
        }

        var interceptor = new OrderedPolicy();
        using var context = new PostgresDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        var source = new CountingRows(new AccessBulkRow { Id = 42 }, new AccessBulkRow { Id = 43 });
        var bulk = context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable))
            .Values(source).Returning(row => row.Id);
        var scope = context.With("prepared_cte", bulk);
        var cteQuery = scope.From("prepared_cte").Select(row => row);
        var capturedId = 42;
        var capturedRead = context.From<AccessBulkRow>().Where(row => row.Id == capturedId).Select(row => row.Id);
        var prepared = context.CreateBatchBuilder().AddQuery(cteQuery).AddQuery(capturedRead).Prepare();

        source.Enumerations.Should().Be(0);
        interceptor.Requests.Should().BeEmpty();
        FluentActions.Invoking(() => prepared.ToSql()).Should().Throw<NotSupportedException>();

        interceptor.DeniedOperation = EntityOperation.Select;
        FluentActions.Invoking(() => prepared.Execute()).Should().Throw<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Select on '*AccessBulkRow*");
        source.Enumerations.Should().Be(0);
        Count(connection).Should().Be(0);
        interceptor.Requests.Should().Contain(x => x.Operation == EntityOperation.Select && !x.Allowed);

        interceptor.Requests.Clear();
        interceptor.DeniedOperation = null;
        capturedId = 43;
        var allowed = prepared.Execute();
        allowed.Read<int>().Should().Equal(42, 43);
        allowed.Read<int>().Should().Equal(42);
        source.Enumerations.Should().Be(1);
        Count(connection).Should().Be(2);
        interceptor.Requests.Count(x => x.Operation == EntityOperation.Select).Should().Be(1);
        interceptor.Requests.Count(x => x.Operation == EntityOperation.Insert).Should().Be(1);

        await TruncateAsync(connection, token);
        interceptor.DeniedOperation = EntityOperation.Insert;
        FluentActions.Invoking(() => prepared.Execute()).Should().Throw<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Insert on '*AccessBulkRow*");
        source.Enumerations.Should().Be(1);
        Count(connection).Should().Be(0);

        interceptor.Requests.Clear();
        interceptor.DeniedOperation = null;
        var repeated = prepared.Execute();
        repeated.Read<int>().Should().Equal(42, 43);
        repeated.Read<int>().Should().Equal(42);
        source.Enumerations.Should().Be(2);
        Count(connection).Should().Be(2);
        interceptor.Requests.Count(x => x.Operation == EntityOperation.Select).Should().Be(1);
        interceptor.Requests.Count(x => x.Operation == EntityOperation.Insert).Should().Be(1);
    }

    private static async Task TruncateAsync(NpgsqlConnection connection, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "TRUNCATE access_bulk_rows";
        await command.ExecuteNonQueryAsync(token);
    }

    private static long Count(NpgsqlConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM access_bulk_rows";
        return Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed class CountingRows(params AccessBulkRow[] rows) : IEnumerable<AccessBulkRow>
    {
        private readonly AccessBulkRow[] _rows = rows;
        public int Enumerations { get; private set; }

        public IEnumerator<AccessBulkRow> GetEnumerator()
        {
            Enumerations++;
            return ((IEnumerable<AccessBulkRow>)_rows).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class OrderedPolicy : IEntityAccessInterceptor
    {
        public EntityOperation? DeniedOperation { get; set; }
        public List<(Type Entity, EntityOperation Operation, IDataContext Context, bool Allowed)> Requests { get; } = [];

        public bool IsAllowed(Type entityType, EntityOperation operation, IDataContext dataContext)
        {
            var allowed = DeniedOperation != operation;
            Requests.Add((entityType, operation, dataContext, allowed));
            return allowed;
        }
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
