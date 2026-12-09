using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Globalization;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

/// <summary>
/// The portable bulk insert decides access once for the public invocation, before provider preparation
/// or row enumeration, including empty input. Multiple internal batches reuse that decision; the next
/// public invocation asks again. The no-handler path stays unchanged.
/// </summary>
public sealed class BulkInsertAccessOrderingTests
{
    [Fact]
    public void PortableBulkInsert_MultipleBatches_ShouldDecideOnceAndWriteAllRows()
    {
        using var connection = OpenDatabase();
        var policy = new RecordingPolicy(allowed: true);
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        context.AddInterceptor(policy);

        var written = context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable).MaxBatchSize(1))
            .Values([Row(1), Row(2), Row(3)])
            .BulkInsert();

        written.Should().Be(3);
        policy.Requests.Should().ContainSingle()
            .Which.Should().Be((typeof(AccessBulkRow), EntityOperation.Insert, (IDataContext)context));
        Count(connection).Should().Be(3);
    }

    [Fact]
    public async Task PortableBulkInsertAsync_MultipleBatches_ShouldDecideOnceAndWriteAllRows()
    {
        using var connection = OpenDatabase();
        var policy = new RecordingPolicy(allowed: true);
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        context.AddInterceptor(policy);

        var written = await context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable).MaxBatchSize(1))
            .Values([Row(1), Row(2), Row(3)])
            .BulkInsertAsync(TestContext.Current.CancellationToken);

        written.Should().Be(3);
        policy.Requests.Should().ContainSingle()
            .Which.Should().Be((typeof(AccessBulkRow), EntityOperation.Insert, (IDataContext)context));
        Count(connection).Should().Be(3);
    }

    [Fact]
    public void PortableBulkInsert_DecisionChange_ShouldAskAgainOnEachInvocation()
    {
        using var connection = OpenDatabase();
        var policy = new RecordingPolicy(allowed: true);
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        context.AddInterceptor(policy);

        BulkInsert(context, Row(1)).Should().Be(1);

        policy.Allowed = false;
        Action denied = () => BulkInsert(context, Row(2));
        denied.Should().Throw<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Insert on '*{nameof(AccessBulkRow)}'*");

        policy.Allowed = true;
        BulkInsert(context, Row(3)).Should().Be(1);

        policy.Requests.Count.Should().Be(3);
        Count(connection).Should().Be(2);
    }

    [Fact]
    public void PortableBulkInsert_Empty_Denied_ShouldStillDecide()
    {
        using var connection = OpenDatabase();
        var policy = new RecordingPolicy(allowed: false);
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        context.AddInterceptor(policy);

        Action act = () => context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable))
            .Values(Array.Empty<AccessBulkRow>())
            .BulkInsert();

        act.Should().Throw<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Insert on '*{nameof(AccessBulkRow)}'*");
        policy.Requests.Should().ContainSingle()
            .Which.Should().Be((typeof(AccessBulkRow), EntityOperation.Insert, (IDataContext)context));
        Count(connection).Should().Be(0);
    }

    [Fact]
    public void PortableBulkInsert_WithoutInterceptor_ShouldWrite()
    {
        using var connection = OpenDatabase();
        using var context = new SqliteDataContext(connection, new DataContextBuilder());

        var written = BulkInsert(context, Row(1), Row(2));

        written.Should().Be(2);
        Count(connection).Should().Be(2);
    }

    [Fact]
    public void PortableReturningBulkInsert_DeniedSelect_ShouldAskSelectAndStopBeforeExecution()
    {
        using var connection = OpenDatabase();
        var policy = new RecordingPolicy { Allowed = true, DeniedOperation = EntityOperation.Select };
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        context.AddInterceptor(policy);

        Action act = () => Returning(context, Row(1));

        act.Should().Throw<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Select on '*{nameof(AccessBulkRow)}'*");
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Insert, (IDataContext)context));
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Select, (IDataContext)context));
        Count(connection).Should().Be(0);
    }

    [Fact]
    public async Task PortableReturningBulkInsertAsync_DeniedSelect_ShouldAskSelectAndStopBeforeExecution()
    {
        using var connection = OpenDatabase();
        var policy = new RecordingPolicy { Allowed = true, DeniedOperation = EntityOperation.Select };
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        context.AddInterceptor(policy);

        Func<Task> act = async () => await ReturningAsync(context, Row(1));

        await act.Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Select on '*{nameof(AccessBulkRow)}'*");
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Insert, (IDataContext)context));
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Select, (IDataContext)context));
        Count(connection).Should().Be(0);
    }

    [Fact]
    public void PortableReturningBulkInsert_DeniedSelect_ShouldNotOpenTheProviderConnection()
    {
        var path = Path.Combine(Path.GetTempPath(), $"nextorm.returning.{Guid.NewGuid():N}.db");
        try
        {
            SeedFileDatabase(path);
            var policy = new RecordingPolicy { Allowed = true, DeniedOperation = EntityOperation.Select };
            using var context = new SqliteDataContext($"Data Source='{path}'", new DataContextBuilder());
            context.AddInterceptor(policy);

            Action act = () => Returning(context, Row(1));

            act.Should().Throw<UnauthorizedAccessException>()
                .WithMessage($"*Entity access denied: Select on '*{nameof(AccessBulkRow)}'*");
            ((DataContext)context).GetConnection().State.Should().Be(ConnectionState.Closed,
                "the decision must precede the first provider request of the operation");
            Count(path).Should().Be(0);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task PortableReturningBulkInsertAsync_DeniedSelect_ShouldNotOpenTheProviderConnection()
    {
        var path = Path.Combine(Path.GetTempPath(), $"nextorm.returning.{Guid.NewGuid():N}.db");
        try
        {
            SeedFileDatabase(path);
            var policy = new RecordingPolicy { Allowed = true, DeniedOperation = EntityOperation.Select };
            using var context = new SqliteDataContext($"Data Source='{path}'", new DataContextBuilder());
            context.AddInterceptor(policy);

            Func<Task> act = async () => await ReturningAsync(context, Row(1));

            await act.Should().ThrowAsync<UnauthorizedAccessException>()
                .WithMessage($"*Entity access denied: Select on '*{nameof(AccessBulkRow)}'*");
            ((DataContext)context).GetConnection().State.Should().Be(ConnectionState.Closed,
                "the decision must precede the first provider request of the operation");
            Count(path).Should().Be(0);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void PortableReturningBulkInsert_Allowed_ShouldAskBothPairsAndReturnRows()
    {
        using var connection = OpenDatabase();
        var policy = new RecordingPolicy();
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        context.AddInterceptor(policy);

        var result = Returning(context, Row(1));

        result.Should().ContainSingle().Which.Should().Be(1);
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Insert, (IDataContext)context));
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Select, (IDataContext)context));
        Count(connection).Should().Be(1);
    }

    [Fact]
    public async Task PortableReturningBulkInsertAsync_Allowed_ShouldAskBothPairsAndReturnRows()
    {
        using var connection = OpenDatabase();
        var policy = new RecordingPolicy();
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        context.AddInterceptor(policy);

        var result = await ReturningAsync(context, Row(1));

        result.Should().ContainSingle().Which.Should().Be(1);
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Insert, (IDataContext)context));
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Select, (IDataContext)context));
        Count(connection).Should().Be(1);
    }

    [Fact]
    public void PortableReturningBulkInsert_DeniedSelect_ShouldNotEnumerateTheSource()
    {
        using var connection = OpenDatabase();
        var policy = new RecordingPolicy { Allowed = true, DeniedOperation = EntityOperation.Select };
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        context.AddInterceptor(policy);
        var source = new CountingEnumerable(Row(1));

        Action act = () => context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable))
            .Values(source)
            .Returning(row => row.Id)
            .ToList();

        act.Should().Throw<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Select on '*{nameof(AccessBulkRow)}'*");
        source.GetEnumeratorCalls.Should().Be(0, "the access decision must precede the first source access");
        source.MoveNextCalls.Should().Be(0);
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Insert, (IDataContext)context));
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Select, (IDataContext)context));
        Count(connection).Should().Be(0);
    }

    [Fact]
    public async Task PortableReturningBulkInsertAsync_DeniedSelect_ShouldNotEnumerateTheSyncSource()
    {
        using var connection = OpenDatabase();
        var policy = new RecordingPolicy { Allowed = true, DeniedOperation = EntityOperation.Select };
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        context.AddInterceptor(policy);
        var source = new CountingEnumerable(Row(1));

        Func<Task> act = async () => await context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable))
            .Values(source)
            .Returning(row => row.Id)
            .ToListAsync(TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Select on '*{nameof(AccessBulkRow)}'*");
        source.GetEnumeratorCalls.Should().Be(0, "the access decision must precede the first source access");
        source.MoveNextCalls.Should().Be(0);
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Insert, (IDataContext)context));
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Select, (IDataContext)context));
        Count(connection).Should().Be(0);
    }

    [Fact]
    public async Task PortableReturningBulkInsertAsync_DeniedSelect_ShouldNotEnumerateTheAsyncSource()
    {
        using var connection = OpenDatabase();
        var policy = new RecordingPolicy { Allowed = true, DeniedOperation = EntityOperation.Select };
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        context.AddInterceptor(policy);
        var source = new CountingAsyncEnumerable(Row(1));

        Func<Task> act = async () => await context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable))
            .Values(source)
            .Returning(row => row.Id)
            .ToListAsync(TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Select on '*{nameof(AccessBulkRow)}'*");
        source.GetAsyncEnumeratorCalls.Should().Be(0, "the access decision must precede the first source access");
        source.MoveNextAsyncCalls.Should().Be(0);
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Insert, (IDataContext)context));
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Select, (IDataContext)context));
        Count(connection).Should().Be(0);
    }

    [Fact]
    public void PortableReturningBulkInsert_Allowed_ShouldEnumerateTheSourceAndReturnRows()
    {
        using var connection = OpenDatabase();
        var policy = new RecordingPolicy();
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        context.AddInterceptor(policy);
        var source = new CountingEnumerable(Row(1));

        var result = context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable))
            .Values(source)
            .Returning(row => row.Id)
            .ToList();

        result.Should().ContainSingle().Which.Should().Be(1);
        source.GetEnumeratorCalls.Should().Be(1);
        source.MoveNextCalls.Should().BeGreaterThan(0);
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Insert, (IDataContext)context));
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Select, (IDataContext)context));
        Count(connection).Should().Be(1);
    }

    [Fact]
    public async Task PortableReturningBulkInsertAsync_Allowed_ShouldEnumerateTheSyncSourceAndReturnRows()
    {
        using var connection = OpenDatabase();
        var policy = new RecordingPolicy();
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        context.AddInterceptor(policy);
        var source = new CountingEnumerable(Row(1));

        var result = await context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable))
            .Values(source)
            .Returning(row => row.Id)
            .ToListAsync(TestContext.Current.CancellationToken);

        result.Should().ContainSingle().Which.Should().Be(1);
        source.GetEnumeratorCalls.Should().Be(1);
        source.MoveNextCalls.Should().BeGreaterThan(0);
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Insert, (IDataContext)context));
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Select, (IDataContext)context));
        Count(connection).Should().Be(1);
    }

    [Fact]
    public async Task PortableReturningBulkInsertAsync_Allowed_ShouldEnumerateTheAsyncSourceAndReturnRows()
    {
        using var connection = OpenDatabase();
        var policy = new RecordingPolicy();
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        context.AddInterceptor(policy);
        var source = new CountingAsyncEnumerable(Row(1));

        var result = await context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable))
            .Values(source)
            .Returning(row => row.Id)
            .ToListAsync(TestContext.Current.CancellationToken);

        result.Should().ContainSingle().Which.Should().Be(1);
        source.GetAsyncEnumeratorCalls.Should().Be(1);
        source.MoveNextAsyncCalls.Should().BeGreaterThan(0);
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Insert, (IDataContext)context));
        policy.Requests.Should().Contain((typeof(AccessBulkRow), EntityOperation.Select, (IDataContext)context));
        Count(connection).Should().Be(1);
    }

    private static int BulkInsert(SqliteDataContext context, params AccessBulkRow[] rows)
        => context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable))
            .Values(rows)
            .BulkInsert();

    private static IReadOnlyList<int> Returning(SqliteDataContext context, params AccessBulkRow[] rows)
        => context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable))
            .Values(rows)
            .Returning(row => row.Id)
            .ToList();

    private static Task<IReadOnlyList<int>> ReturningAsync(SqliteDataContext context, params AccessBulkRow[] rows)
        => context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable))
            .Values(rows)
            .Returning(row => row.Id)
            .ToListAsync(TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(EntityOperation.Select, "*Entity access denied: Select on '*AccessBulkRow*")]
    [InlineData(EntityOperation.Insert, "*Entity access denied: Insert on '*AccessBulkRow*")]
    public void InsertFromQuery_SameEntity_DeniesEitherMissingPairAndRecovers(EntityOperation deniedOperation, string expectedMessage)
    {
        using var connection = OpenDatabase();
        var policy = new RecordingPolicy(allowed: true);
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(policy));
        context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable))
            .Values([Row(1)])
            .BulkInsert().Should().Be(1);
        policy.DeniedOperation = deniedOperation;
        policy.Requests.Clear();

        int Copy() => context.CreateInsertBuilder<AccessBulkRow>()
            .Values(context.From<AccessBulkRow>().Where(x => x.Id == 1),
                x => new AccessBulkRow { Id = x.Id + 1, Name = x.Name })
            .Insert();

        FluentActions.Invoking(() => Copy())
            .Should().Throw<UnauthorizedAccessException>()
            .WithMessage(expectedMessage);
        Count(connection).Should().Be(1);

        policy.DeniedOperation = null;
        policy.Requests.Clear();
        Copy().Should().Be(1);
        policy.Requests.Select(x => (x.Entity, x.Operation)).Should().BeEquivalentTo(
            new[] { (typeof(AccessBulkRow), EntityOperation.Select), (typeof(AccessBulkRow), EntityOperation.Insert) });
        Count(connection).Should().Be(2);
    }

    [Theory]
    [InlineData(EntityOperation.Select, "*Entity access denied: Select on '*AccessBulkRow*")]
    [InlineData(EntityOperation.Insert, "*Entity access denied: Insert on '*AccessBulkRow*")]
    public async Task InsertFromQueryAsync_SameEntity_DeniesEitherMissingPairAndRecovers(EntityOperation deniedOperation, string expectedMessage)
    {
        var token = TestContext.Current.CancellationToken;
        using var connection = OpenDatabase();
        var policy = new RecordingPolicy(allowed: true);
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(policy));
        await context.CreateBulkInsertBuilder<AccessBulkRow>(o => o.Mode(BulkInsertMode.Portable))
            .Values([Row(1)])
            .BulkInsertAsync(token);
        policy.DeniedOperation = deniedOperation;
        policy.Requests.Clear();

        Task<int> CopyAsync() => context.CreateInsertBuilder<AccessBulkRow>()
            .Values(context.From<AccessBulkRow>().Where(x => x.Id == 1),
                x => new AccessBulkRow { Id = x.Id + 1, Name = x.Name })
            .InsertAsync(token);

        await FluentActions.Awaiting(() => CopyAsync())
            .Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage(expectedMessage);
        Count(connection).Should().Be(1);

        policy.DeniedOperation = null;
        policy.Requests.Clear();
        (await CopyAsync()).Should().Be(1);
        policy.Requests.Select(x => (x.Entity, x.Operation)).Should().BeEquivalentTo(
            new[] { (typeof(AccessBulkRow), EntityOperation.Select), (typeof(AccessBulkRow), EntityOperation.Insert) });
        Count(connection).Should().Be(2);
    }

    private static SqliteConnection OpenDatabase()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "create table access_bulk_rows (id integer primary key, name text)";
        command.ExecuteNonQuery();
        return connection;
    }

    private static long Count(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "select count(*) from access_bulk_rows";
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static void SeedFileDatabase(string path)
    {
        using var connection = new SqliteConnection($"Data Source='{path}'");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "create table access_bulk_rows (id integer primary key, name text)";
        command.ExecuteNonQuery();
    }

    private static long Count(string path)
    {
        using var connection = new SqliteConnection($"Data Source='{path}'");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "select count(*) from access_bulk_rows";
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static AccessBulkRow Row(int id) => new() { Id = id, Name = $"row-{id}" };

    [SqlTable("access_bulk_rows")]
    public interface IAccessBulkRow
    {
        [Key]
        [Column("id")]
        int Id { get; set; }

        [Column("name")]
        string? Name { get; set; }
    }

    public sealed class AccessBulkRow : IAccessBulkRow
    {
        public int Id { get; set; }

        public string? Name { get; set; }
    }

    private sealed class CountingEnumerable(params AccessBulkRow[] rows) : IEnumerable<AccessBulkRow>
    {
        private readonly AccessBulkRow[] _rows = rows;

        public int GetEnumeratorCalls { get; private set; }

        public int MoveNextCalls { get; private set; }

        public IEnumerator<AccessBulkRow> GetEnumerator()
        {
            GetEnumeratorCalls++;
            return new Enumerator(this);
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private sealed class Enumerator(CountingEnumerable owner) : IEnumerator<AccessBulkRow>
        {
            private int _index = -1;

            public AccessBulkRow Current => owner._rows[_index];

            object IEnumerator.Current => Current;

            public bool MoveNext()
            {
                owner.MoveNextCalls++;
                _index++;
                return _index < owner._rows.Length;
            }

            public void Reset() => throw new NotSupportedException();

            public void Dispose()
            {
            }
        }
    }

    private sealed class CountingAsyncEnumerable(params AccessBulkRow[] rows) : IAsyncEnumerable<AccessBulkRow>
    {
        private readonly AccessBulkRow[] _rows = rows;

        public int GetAsyncEnumeratorCalls { get; private set; }

        public int MoveNextAsyncCalls { get; private set; }

        public IAsyncEnumerator<AccessBulkRow> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            GetAsyncEnumeratorCalls++;
            return new Enumerator(this, cancellationToken);
        }

        private sealed class Enumerator(CountingAsyncEnumerable owner, CancellationToken cancellationToken) : IAsyncEnumerator<AccessBulkRow>
        {
            private int _index = -1;

            public AccessBulkRow Current => owner._rows[_index];

            public ValueTask<bool> MoveNextAsync()
            {
                cancellationToken.ThrowIfCancellationRequested();
                owner.MoveNextAsyncCalls++;
                _index++;
                return ValueTask.FromResult(_index < owner._rows.Length);
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class RecordingPolicy(bool allowed = true) : IEntityAccessPolicy, IQueryInterceptor
    {
        public bool Allowed { get; set; } = allowed;

        public EntityOperation? DeniedOperation { get; set; }

        public List<(Type Entity, EntityOperation Operation, IDataContext Context)> Requests { get; } = [];

        public bool IsAllowed(Type entityType, EntityOperation operation, IDataContext dataContext)
        {
            Requests.Add((entityType, operation, dataContext));
            return Allowed && operation != DeniedOperation;
        }
    }
}
