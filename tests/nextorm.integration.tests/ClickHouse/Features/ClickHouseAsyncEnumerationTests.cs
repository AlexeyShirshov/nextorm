using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using ClickHouse.Driver.ADO;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// QEX-003-CH (issue #624): asynchronous enumeration with <c>ToAsyncEnumerable</c> against a real
/// ClickHouse server. ClickHouse does not derive <see cref="CommonTestSuite"/> (only its dedicated
/// prepared-command suite runs there), so the streaming shape from
/// CommonTestSuite.SqlCommand.cs is re-pinned here over its own Memory-engine table.
/// </summary>
[Collection("ClickHouse")]
public sealed class ClickHouseAsyncEnumerationTests : IDisposable
{
    private readonly IDataContext _ctx;

    public ClickHouseAsyncEnumerationTests()
    {
        Assert.SkipUnless(ClickHouseContainer.IsAvailable, ClickHouseContainer.Failure ?? "ClickHouse is not available.");

        _ctx = new ClickHouseDataContext(ClickHouseContainer.ConnectionString, new DataContextBuilder());
        Seed();
    }

    public void Dispose() => _ctx.Dispose();

    [Fact]
    public async Task ToAsyncEnumerable_ShouldStreamEveryRowInOrder()
    {
        // Deterministic streaming observation: the real ClickHouse connection is wrapped so
        // every DbDataReader.Read the engine performs is counted. A fully buffered source
        // would have read all 3 rows (plus the terminating false read) before the first row
        // reaches the consumer; a streaming source yields row 1 after the first read(s) only,
        // while the reader is not yet exhausted.
        var state = new CountingReaderState();
        using var inner = new ClickHouseConnection(ClickHouseContainer.ConnectionString);
        using var counting = new CountingConnection(inner, state);
        using var context = new ClickHouseDataContext(counting, new DataContextBuilder());

        var query = context.From<Ch624StreamRow>()
            .OrderBy(x => x.Id)
            .Select(x => new { x.Id });
        var ids = new List<int>();
        var enumerator = query.ToAsyncEnumerable(TestContext.Current.CancellationToken)
            .GetAsyncEnumerator(TestContext.Current.CancellationToken);
        try
        {
            (await enumerator.MoveNextAsync()).Should().BeTrue();
            ids.Add(enumerator.Current.Id);

            var readsAtFirstYield = Volatile.Read(ref state.Reads);
            readsAtFirstYield.Should().BeGreaterThan(0,
                "the first yielded row must come from an actual reader read");
            readsAtFirstYield.Should().BeLessThan(3,
                "the first row must be yielded before the 3-row source is exhausted");

            while (await enumerator.MoveNextAsync())
                ids.Add(enumerator.Current.Id);
        }
        finally
        {
            await enumerator.DisposeAsync();
        }

        ids.Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task ToAsyncEnumerableCount_ShouldCountEveryRow()
    {
        var count = await _ctx.From<Ch624StreamRow>()
            .Select(x => new { x.Id })
            .ToAsyncEnumerable(TestContext.Current.CancellationToken)
            .CountAsync(TestContext.Current.CancellationToken);

        count.Should().Be(3);
    }

    private void Seed()
    {
        Execute("drop table if exists ch624_stream");
        Execute("create table ch624_stream (id Int32, name Nullable(String)) engine = Memory");
        Execute("insert into ch624_stream (id, name) values (1, 'one'), (2, 'two'), (3, 'three')");
    }

    private void Execute(string sql)
    {
        ((DataContext)_ctx).EnsureConnectionOpen();
        using var cmd = ((DataContext)_ctx).CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Shared counter incremented by every <see cref="CountingReader"/> read.</summary>
    private sealed class CountingReaderState
    {
        public int Reads;
    }

    /// <summary>
    /// Forwarding <see cref="DbConnection"/> over the real ClickHouse connection; only the
    /// command factory is intercepted so executed commands return counting readers. The inner
    /// connection is owned by the test (this wrapper does not dispose it).
    /// </summary>
    private sealed class CountingConnection(DbConnection inner, CountingReaderState state) : DbConnection
    {
        internal DbConnection Inner => inner;

        [AllowNull]
        public override string ConnectionString { get => inner.ConnectionString; set => inner.ConnectionString = value; }

        public override string Database => inner.Database;

        public override string DataSource => inner.DataSource;

        public override string ServerVersion => inner.ServerVersion;

        public override ConnectionState State => inner.State;

        public override void ChangeDatabase(string databaseName) => inner.ChangeDatabase(databaseName);

        public override void Close() => inner.Close();

        public override void Open() => inner.Open();

        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => inner.BeginTransaction(isolationLevel);

        protected override DbCommand CreateDbCommand() => new CountingCommand(inner.CreateCommand(), state, this);
    }

    /// <summary>Forwarding <see cref="DbCommand"/> whose readers are counting readers.</summary>
    private sealed class CountingCommand(DbCommand inner, CountingReaderState state, CountingConnection owner) : DbCommand
    {
        [AllowNull]
        public override string CommandText { get => inner.CommandText; set => inner.CommandText = value; }

        public override int CommandTimeout { get => inner.CommandTimeout; set => inner.CommandTimeout = value; }

        public override CommandType CommandType { get => inner.CommandType; set => inner.CommandType = value; }

        public override bool DesignTimeVisible { get => inner.DesignTimeVisible; set => inner.DesignTimeVisible = value; }

        public override UpdateRowSource UpdatedRowSource { get => inner.UpdatedRowSource; set => inner.UpdatedRowSource = value; }

        // The inner ClickHouseCommand's DbConnection setter casts its value to
        // ClickHouseConnection, so unwrap this counting connection to the real one on set.
        [AllowNull]
        protected override DbConnection DbConnection
        {
            get => owner;
            set => inner.Connection = value is CountingConnection counting ? counting.Inner : value;
        }

        protected override DbParameterCollection DbParameterCollection => inner.Parameters;

        [AllowNull]
        protected override DbTransaction DbTransaction { get => inner.Transaction!; set => inner.Transaction = value; }

        public override void Cancel() => inner.Cancel();

        public override void Prepare() => inner.Prepare();

        protected override DbParameter CreateDbParameter() => inner.CreateParameter();

        public override int ExecuteNonQuery() => inner.ExecuteNonQuery();

        public override object? ExecuteScalar() => inner.ExecuteScalar();

        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
            => new CountingReader(inner.ExecuteReader(behavior), state);

        protected override async Task<DbDataReader> ExecuteDbDataReaderAsync(CommandBehavior behavior, CancellationToken cancellationToken)
            => new CountingReader(await inner.ExecuteReaderAsync(behavior, cancellationToken), state);
    }

    /// <summary>Delegating <see cref="DbDataReader"/> that counts every read attempt.</summary>
    private sealed class CountingReader(DbDataReader inner, CountingReaderState state) : DbDataReader
    {
        public override object this[int ordinal] => inner[ordinal];

        public override object this[string name] => inner[name];

        public override int Depth => inner.Depth;

        public override int FieldCount => inner.FieldCount;

        public override bool HasRows => inner.HasRows;

        public override bool IsClosed => inner.IsClosed;

        public override int RecordsAffected => inner.RecordsAffected;

        public override bool Read()
        {
            Interlocked.Increment(ref state.Reads);
            return inner.Read();
        }

        public override async Task<bool> ReadAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref state.Reads);
            return await inner.ReadAsync(cancellationToken);
        }

        public override bool NextResult() => inner.NextResult();

        public override Task<bool> NextResultAsync(CancellationToken cancellationToken) => inner.NextResultAsync(cancellationToken);

        public override string GetName(int ordinal) => inner.GetName(ordinal);

        public override int GetOrdinal(string name) => inner.GetOrdinal(name);

        public override Type GetFieldType(int ordinal) => inner.GetFieldType(ordinal);

        public override string GetDataTypeName(int ordinal) => inner.GetDataTypeName(ordinal);

        public override object GetValue(int ordinal) => inner.GetValue(ordinal);

        public override int GetValues(object[] values) => inner.GetValues(values);

        public override bool IsDBNull(int ordinal) => inner.IsDBNull(ordinal);

        public override bool GetBoolean(int ordinal) => inner.GetBoolean(ordinal);

        public override byte GetByte(int ordinal) => inner.GetByte(ordinal);

        public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length)
            => inner.GetBytes(ordinal, dataOffset, buffer, bufferOffset, length);

        public override char GetChar(int ordinal) => inner.GetChar(ordinal);

        public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length)
            => inner.GetChars(ordinal, dataOffset, buffer, bufferOffset, length);

        public override DateTime GetDateTime(int ordinal) => inner.GetDateTime(ordinal);

        public override decimal GetDecimal(int ordinal) => inner.GetDecimal(ordinal);

        public override double GetDouble(int ordinal) => inner.GetDouble(ordinal);

        public override float GetFloat(int ordinal) => inner.GetFloat(ordinal);

        public override Guid GetGuid(int ordinal) => inner.GetGuid(ordinal);

        public override short GetInt16(int ordinal) => inner.GetInt16(ordinal);

        public override int GetInt32(int ordinal) => inner.GetInt32(ordinal);

        public override long GetInt64(int ordinal) => inner.GetInt64(ordinal);

        public override string GetString(int ordinal) => inner.GetString(ordinal);

        public override IEnumerator GetEnumerator() => ((IEnumerable)inner).GetEnumerator();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                inner.Dispose();

            base.Dispose(disposing);
        }

        public override ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}

[SqlTable("ch624_stream")]
internal sealed class Ch624StreamRow
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("name")]
    public string? Name { get; set; }
}
