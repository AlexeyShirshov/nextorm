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
        interceptor.DeniedOperation = EntityOperation.Select;
        FluentActions.Invoking(() => prepared.ToSql()).Should().Throw<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Select on '*AccessBulkRow*");
        source.Enumerations.Should().Be(0);
        Count(connection).Should().Be(0);

        interceptor.Requests.Clear();
        interceptor.DeniedOperation = null;
        var inspectedSql = prepared.ToSql();
        inspectedSql.Should().Contain("prepared_cte");
        inspectedSql.Should().Contain("insert into access_bulk_rows");
        source.Enumerations.Should().Be(1);
        Count(connection).Should().Be(0);
        interceptor.Requests.Count(x => x.Operation == EntityOperation.Select).Should().Be(1);
        interceptor.Requests.Count(x => x.Operation == EntityOperation.Insert).Should().Be(1);
        interceptor.Requests.Clear();

        interceptor.DeniedOperation = EntityOperation.Select;
        FluentActions.Invoking(() => prepared.Execute()).Should().Throw<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Select on '*AccessBulkRow*");
        source.Enumerations.Should().Be(1);
        Count(connection).Should().Be(0);
        interceptor.Requests.Should().Contain(x => x.Operation == EntityOperation.Select && !x.Allowed);

        interceptor.Requests.Clear();
        interceptor.DeniedOperation = null;
        capturedId = 43;
        var allowed = prepared.Execute();
        allowed.Read<int>().Should().Equal(42, 43);
        allowed.Read<int>().Should().Equal(42);
        source.Enumerations.Should().Be(2);
        Count(connection).Should().Be(2);
        interceptor.Requests.Count(x => x.Operation == EntityOperation.Select).Should().Be(1);
        interceptor.Requests.Count(x => x.Operation == EntityOperation.Insert).Should().Be(1);

        await TruncateAsync(connection, token);
        interceptor.DeniedOperation = EntityOperation.Insert;
        FluentActions.Invoking(() => prepared.Execute()).Should().Throw<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Insert on '*AccessBulkRow*");
        source.Enumerations.Should().Be(2);
        Count(connection).Should().Be(0);

        interceptor.Requests.Clear();
        interceptor.DeniedOperation = null;
        var repeated = prepared.Execute();
        repeated.Read<int>().Should().Equal(42, 43);
        repeated.Read<int>().Should().Equal(42);
        source.Enumerations.Should().Be(3);
        Count(connection).Should().Be(2);
        interceptor.Requests.Count(x => x.Operation == EntityOperation.Select).Should().Be(1);
        interceptor.Requests.Count(x => x.Operation == EntityOperation.Insert).Should().Be(1);
    }

    [Fact]
    public async Task ExplicitMaxBatchSize_DoesNotReadUserCountBeforeAuthorization_AndRejectsTooLargeWhenAllowed()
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

        var interceptor = new OrderedPolicy { DeniedOperation = EntityOperation.Insert };
        using var context = new PostgresDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        var source = new CountingCollectionRows(
            new AccessBulkRow { Id = 101 },
            new AccessBulkRow { Id = 102 },
            new AccessBulkRow { Id = 103 });
        var bulk = context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable).MaxBatchSize(2))
            .Values(source).Returning(row => row.Id);
        var scope = context.With("max_batch_cte", bulk);
        var query = scope.From("max_batch_cte").Select(row => row);

        source.CountCalls.Should().Be(0);
        source.Enumerations.Should().Be(0);
        interceptor.Requests.Should().BeEmpty();

        FluentActions.Invoking(() => query.ToList())
            .Should().Throw<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Insert on '*AccessBulkRow*");
        source.CountCalls.Should().Be(0);
        source.Enumerations.Should().Be(0);
        Count(connection).Should().Be(0);

        interceptor.DeniedOperation = null;
        FluentActions.Invoking(() => query.ToList())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("*single CTE statement*");
        Count(connection).Should().Be(0);
    }

    [Fact]
    public async Task NoHandler_PrepareStreaming_CapturesSourceAtPreparationTime()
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

        using var context = new PostgresDataContext(connection, new DataContextBuilder());
        var currentRows = new[] { new AccessBulkRow { Id = 118 }, new AccessBulkRow { Id = 119 } };
        var bulk = context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable))
            .Values(new MutableRows(() => currentRows)).Returning(row => row.Id);
        var scope = context.With("no_handler_cte", bulk);
        var prepared = scope.From("no_handler_cte").Select(row => row).PrepareStreaming(cancellationToken: token);

        currentRows = [new AccessBulkRow { Id = 120 }, new AccessBulkRow { Id = 121 }];
        var results = new List<int>();
        await foreach (var id in prepared.ToAsyncEnumerable(context, token))
            results.Add(id);

        results.Should().Equal(118, 119);
        Count(connection).Should().Be(2);
    }

    [Fact]
    public async Task UnguardedPrepareStreaming_ThenGuardedExecute_AuthorizesAndBindsFiltersOnExecutingContext()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL endpoint.");
        var token = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        await connection.OpenAsync(token);
        await using (var setup = connection.CreateCommand())
        {
            setup.CommandText = "CREATE TEMP TABLE access_bulk_filtered_rows (id integer NOT NULL PRIMARY KEY, owner text NOT NULL)";
            await setup.ExecuteNonQueryAsync(token);
        }

        using var unguardedA = new PostgresDataContext(connection, new DataContextBuilder());
        unguardedA.FillInsertValuesFromQueryFilters = true;
        unguardedA.Properties["n4_owner"] = "A";
        unguardedA.From<FilteredAccessBulkRow>(cfg => cfg.HasQueryFilter("owner", (row, ctx) => row.Owner == (string)ctx.Properties["n4_owner"]!));

        var policyB = new OrderedPolicy { DeniedOperation = EntityOperation.Select };
        using var guardedB = new PostgresDataContext(connection, new DataContextBuilder().AddInterceptor(policyB));
        guardedB.FillInsertValuesFromQueryFilters = true;
        guardedB.Properties["n4_owner"] = "B";
        guardedB.From<FilteredAccessBulkRow>(cfg => cfg.HasQueryFilter("owner", (row, ctx) => row.Owner == (string)ctx.Properties["n4_owner"]!));

        var currentRows = new[] { new FilteredAccessBulkRow { Id = 206 }, new FilteredAccessBulkRow { Id = 207 } };
        var enumerations = 0;
        var source = new MutableFilteredRows(() =>
        {
            enumerations++;
            return currentRows;
        });

        var bulk = unguardedA.CreateBulkInsertBuilder<FilteredAccessBulkRow>(o => o.Mode(BulkInsertMode.Portable))
            .Values(source).Returning(row => row.Id);
        var prepared = unguardedA.With("mixed_cte", bulk).From("mixed_cte").Select(row => row).PrepareStreaming(cancellationToken: token);

        enumerations.Should().Be(1);
        currentRows = [new FilteredAccessBulkRow { Id = 208 }, new FilteredAccessBulkRow { Id = 209 }];

        var denied = async () =>
        {
            await foreach (var _ in prepared.ToAsyncEnumerable(guardedB, token))
            {
            }
        };
        await denied.Should().ThrowAsync<UnauthorizedAccessException>();
        enumerations.Should().Be(1);
        policyB.Requests.Should().ContainSingle(r => r.Operation == EntityOperation.Select && ReferenceEquals(r.Context, guardedB) && !r.Allowed);

        await using (var countCmd = connection.CreateCommand())
        {
            countCmd.CommandText = "SELECT COUNT(*) FROM access_bulk_filtered_rows";
            Convert.ToInt32(await countCmd.ExecuteScalarAsync(token)).Should().Be(0);
        }

        policyB.DeniedOperation = null;
        policyB.Requests.Clear();
        var results = new List<int>();
        await foreach (var id in prepared.ToAsyncEnumerable(guardedB, token))
            results.Add(id);

        results.Should().Equal(206, 207);
        enumerations.Should().Be(1);
        policyB.Requests.Should().HaveCount(2);
        policyB.Requests.Should().OnlyContain(r => ReferenceEquals(r.Context, guardedB) && r.Allowed);

        await using (var readCmd = connection.CreateCommand())
        {
            readCmd.CommandText = "SELECT id, owner FROM access_bulk_filtered_rows ORDER BY id";
            await using var reader = await readCmd.ExecuteReaderAsync(token);
            var stored = new List<(int Id, string Owner)>();
            while (await reader.ReadAsync(token))
                stored.Add((reader.GetInt32(0), reader.GetString(1)));
            stored.Should().Equal((206, "B"), (207, "B"));
        }
    }

    [Fact]
    public async Task BatchStream_ReauthorizesOnSameToAsyncEnumerableInstance()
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
        var scope = context.With("stream_cte", bulk);
        var cteQuery = scope.From("stream_cte").Select(row => row);

        var preparedStream = context.CreateBatchBuilder().Query(cteQuery).Prepare().ToAsyncEnumerable(token);
        var first = new List<int>();
        await foreach (var id in preparedStream)
            first.Add(id);
        first.Should().Equal(42, 43);
        source.Enumerations.Should().Be(1);
        Count(connection).Should().Be(2);

        await TruncateAsync(connection, token);
        interceptor.DeniedOperation = EntityOperation.Insert;
        await FluentActions.Awaiting(async () =>
        {
            await foreach (var _ in preparedStream) { }
        }).Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Insert on '*AccessBulkRow*");
        source.Enumerations.Should().Be(1);
        Count(connection).Should().Be(0);

        interceptor.DeniedOperation = null;
        var batchStream = context.CreateBatchBuilder().Query(cteQuery).ToAsyncEnumerable(token);
        var second = new List<int>();
        await foreach (var id in batchStream)
            second.Add(id);
        second.Should().Equal(42, 43);
        source.Enumerations.Should().Be(2);
        Count(connection).Should().Be(2);

        await TruncateAsync(connection, token);
        interceptor.DeniedOperation = EntityOperation.Insert;
        await FluentActions.Awaiting(async () =>
        {
            await foreach (var _ in batchStream) { }
        }).Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Insert on '*AccessBulkRow*");
        source.Enumerations.Should().Be(2);
        Count(connection).Should().Be(0);
    }

    [Fact]
    public async Task ExternalInsertSelect_And_ExplicitBatchCreateTableAs_DemandBeforeSourceRead()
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

        var interceptor = new OrderedPolicy { DeniedOperation = EntityOperation.Insert };
        using var context = new PostgresDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        var source = new CountingRows(new AccessBulkRow { Id = 201 }, new AccessBulkRow { Id = 202 });
        var bulk = context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable))
            .Values(source).Returning(row => new { row.Id });
        var scope = context.With("outer_cte", bulk);
        var cteSource = scope.From("outer_cte");
        var cteQuery = cteSource.Select(row => new { Id = row.Id + 10 });

        var externalInsert = context.CreateInsertBuilder<AccessBulkRow>()
            .Values(cteSource, row => new AccessBulkRow { Id = row.Id + 10 });

        FluentActions.Invoking(() => externalInsert.Insert())
            .Should().Throw<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Insert on '*AccessBulkRow*");
        source.Enumerations.Should().Be(0);
        Count(connection).Should().Be(0);

        await FluentActions.Awaiting(() => externalInsert.InsertAsync(token))
            .Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Insert on '*AccessBulkRow*");
        source.Enumerations.Should().Be(0);
        Count(connection).Should().Be(0);

        var ctasBatch = context.CreateBatchBuilder()
            .CreateTempTable("temp_ctas_bulk", cteQuery)
            .AddQuery(context.From<AccessBulkRow>().OrderBy(r => r.Id).Select(r => r.Id));

        FluentActions.Invoking(() => ctasBatch.Execute())
            .Should().Throw<UnauthorizedAccessException>()
            .WithMessage("*Entity access denied: Insert on '*AccessBulkRow*");
        source.Enumerations.Should().Be(0);
        Count(connection).Should().Be(0);

        interceptor.DeniedOperation = null;
        var written = await externalInsert.InsertAsync(token);
        written.Should().Be(2);
        source.Enumerations.Should().Be(1);
        Count(connection).Should().Be(4);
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

    private sealed class CountingCollectionRows(params AccessBulkRow[] rows) : IReadOnlyCollection<AccessBulkRow>
    {
        private readonly AccessBulkRow[] _rows = rows;
        public int CountCalls { get; private set; }
        public int Enumerations { get; private set; }

        public int Count
        {
            get
            {
                CountCalls++;
                return _rows.Length;
            }
        }

        public IEnumerator<AccessBulkRow> GetEnumerator()
        {
            Enumerations++;
            return ((IEnumerable<AccessBulkRow>)_rows).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class MutableRows(Func<AccessBulkRow[]> provider) : IEnumerable<AccessBulkRow>
    {
        public IEnumerator<AccessBulkRow> GetEnumerator() => ((IEnumerable<AccessBulkRow>)provider()).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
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

    private sealed class OrderedPolicy : IEntityAccessPolicy, IQueryInterceptor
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

    [SqlTable("access_bulk_filtered_rows")]
    private sealed class FilteredAccessBulkRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("owner")]
        public string? Owner { get; set; }
    }

    private sealed class MutableFilteredRows(Func<FilteredAccessBulkRow[]> provider) : IEnumerable<FilteredAccessBulkRow>
    {
        public IEnumerator<FilteredAccessBulkRow> GetEnumerator() => ((IEnumerable<FilteredAccessBulkRow>)provider()).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class InsertPolicy : IEntityAccessPolicy, IQueryInterceptor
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
