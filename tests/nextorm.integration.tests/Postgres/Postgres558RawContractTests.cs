using System.Data;
using System.Data.Common;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;
using Xunit;

namespace NextORM.Integration.Tests;

// #558 B3 raw contract probes use CancellationToken.None where the token is not the variable
// under test, so xUnit1051's TestContext-token rule is not applicable in these files.
#pragma warning disable xUnit1051

/// <summary>
/// #558 B3 permanent raw contract coverage on live PostgreSQL: the typed
/// materializer program for a raw result set is prepared from the shape captured at opening /
/// positioning, before the first row is read. The tape reader records every metadata read
/// (GetName/GetDataTypeName/GetFieldType) and snapshots the build counter at the first row
/// read, so the phase boundary ---- shape capture and compilation strictly before first row
/// read, zero metadata reads inside the typed read window ---- is directly observable.
/// </summary>
public sealed class Postgres558RawContractTests : IDisposable
{
    [System.ComponentModel.DataAnnotations.Schema.Table("b558raw_pg_row")]
    private sealed class RawConvEntity
    {
        [ValueConverter(typeof(CountingOffsetConverter))]
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    [System.ComponentModel.DataAnnotations.Schema.Table("b558raw_iso")]
    private sealed class IsoEntity
    {
        public int Id { get; set; }
        public string? FooBar { get; set; }
    }

    private sealed class CountingOffsetConverter : IPropertyValueConverter
    {
        public static int Calls;
        public Type ProviderType => typeof(int);
        public bool ConvertsNulls => false;
        public object? ConvertToProvider(object? model) => model;
        public object? ConvertFromProvider(object? provider)
        {
            Calls++;
            return (object)(int)(Convert.ToInt64(provider) + 1000);
        }
    }

    private sealed class TapeReader(DbDataReader inner, List<string> tape) : DbDataReader
    {
        private bool _read1;

        private long BuildsNow() => RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds;

        private void MarkRead1()
        {
            if (!_read1)
            {
                _read1 = true;
                tape.Add($"read1 builds={BuildsNow()}");
            }
        }

        public override int FieldCount => inner.FieldCount;
        public override bool HasRows => inner.HasRows;
        public override System.Collections.IEnumerator GetEnumerator() => inner.GetEnumerator();
        public override object GetValue(int i) => inner.GetValue(i);
        public override int GetValues(object[] values) => inner.GetValues(values);
        public override bool GetBoolean(int i) => inner.GetBoolean(i);
        public override byte GetByte(int i) => inner.GetByte(i);
        public override long GetBytes(int i, long fieldOffset, byte[]? buffer, int bufferOffset, int length) => inner.GetBytes(i, fieldOffset, buffer, bufferOffset, length);
        public override char GetChar(int i) => inner.GetChar(i);
        public override long GetChars(int i, long fieldOffset, char[]? buffer, int bufferOffset, int length) => inner.GetChars(i, fieldOffset, buffer, bufferOffset, length);
        public override string GetDataTypeName(int i)
        {
            if (Postgres558RawContractTests.FaultMeta)
                throw new InvalidCastException("injected metadata fault (round 6)");
            tape.Add("meta:dtname");
            return inner.GetDataTypeName(i);
        }
        public override DateTime GetDateTime(int i) => inner.GetDateTime(i);
        public override decimal GetDecimal(int i) => inner.GetDecimal(i);
        public override double GetDouble(int i) => inner.GetDouble(i);
        public override Type GetFieldType(int i)
        {
            if (Postgres558RawContractTests.FaultMeta)
                throw new InvalidCastException("injected metadata fault (round 6)");
            tape.Add("meta:ftype");
            return inner.GetFieldType(i);
        }
        public override float GetFloat(int i) => inner.GetFloat(i);
        public override Guid GetGuid(int i) => inner.GetGuid(i);
        public override short GetInt16(int i) => inner.GetInt16(i);
        public override int GetInt32(int i) => inner.GetInt32(i);
        public override long GetInt64(int i) => inner.GetInt64(i);
        public override string GetName(int i)
        {
            if (Postgres558RawContractTests.FaultMeta)
                throw new InvalidCastException("injected metadata fault (round 6)");
            tape.Add("meta:name");
            return inner.GetName(i);
        }
        public override int GetOrdinal(string name) => inner.GetOrdinal(name);
        public override string GetString(int i) => inner.GetString(i);
        public override T GetFieldValue<T>(int i) => inner.GetFieldValue<T>(i);
        public override bool IsDBNull(int i) => inner.IsDBNull(i);
        public override int Depth => inner.Depth;
        public override bool IsClosed => inner.IsClosed;
        public override int RecordsAffected => inner.RecordsAffected;
        public override object this[int i] => inner[i];
        public override object this[string name] => inner[name];
        public override bool NextResult()
        {
            var moved = inner.NextResult();
            if (moved)
                _read1 = false;
            return moved;
        }
        public override bool Read()
        {
            MarkRead1();
            return inner.Read();
        }
        public override DataTable? GetSchemaTable() => inner.GetSchemaTable();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                inner.Dispose();
            base.Dispose(disposing);
        }
    }

    // NpgsqlConnection is sealed: the tape is a forwarding DbConnection/DbCommand decorator.
#pragma warning disable CS8765 // forwarding setters: nullability of the abstract ADO.NET setters differs by design here
    private sealed class TapeCommand(DbCommand inner, TapeConnection owner, List<string> tape) : DbCommand
    {
        public override string CommandText { get => inner.CommandText; set => inner.CommandText = value; }
        public override int CommandTimeout { get => inner.CommandTimeout; set => inner.CommandTimeout = value; }
        public override CommandType CommandType { get => inner.CommandType; set => inner.CommandType = value; }
        public override UpdateRowSource UpdatedRowSource { get => inner.UpdatedRowSource; set => inner.UpdatedRowSource = value; }
        protected override DbConnection DbConnection
        {
            get => owner;
            set
            {
                if (value is TapeConnection tapeConnection)
                    inner.Connection = tapeConnection._inner;
            }
        }
        protected override DbParameterCollection DbParameterCollection => inner.Parameters;
        protected override DbTransaction DbTransaction { get => inner.Transaction!; set => inner.Transaction = value; }
        public override bool DesignTimeVisible { get => inner.DesignTimeVisible; set => inner.DesignTimeVisible = value; }
        public override void Cancel() => inner.Cancel();
        protected override DbParameter CreateDbParameter() => inner.CreateParameter();
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
            => new TapeReader(inner.ExecuteReader(behavior), tape);
        public override int ExecuteNonQuery() => inner.ExecuteNonQuery();
        public override object? ExecuteScalar() => inner.ExecuteScalar();
        public override void Prepare() => inner.Prepare();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                inner.Dispose();
            base.Dispose(disposing);
        }
    }

    private sealed class TapeConnection : DbConnection
    {
        internal readonly NpgsqlConnection _inner;
        private readonly List<string> _tape;

        public TapeConnection(string connectionString, List<string> tape)
        {
            _inner = new NpgsqlConnection(connectionString);
            _tape = tape;
        }

        public TapeConnection(NpgsqlConnection inner, List<string> tape)
        {
            _inner = inner;
            _tape = tape;
        }

        public override string ConnectionString { get => _inner.ConnectionString; set => _inner.ConnectionString = value; }
        public override string Database => _inner.Database;
        public override string DataSource => _inner.DataSource;
        public override string ServerVersion => _inner.ServerVersion;
        public override ConnectionState State => _inner.State;
        public override void Open() => _inner.Open();
        public override void Close() => _inner.Close();
        public override void ChangeDatabase(string databaseName) => _inner.ChangeDatabase(databaseName);
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => _inner.BeginTransaction(isolationLevel);
        protected override DbCommand CreateDbCommand() => new TapeCommand(_inner.CreateCommand(), this, _tape);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _inner.Dispose();
            base.Dispose(disposing);
        }
    }
#pragma warning restore CS8765
    // Round 6: when armed (after shape capture), tape metadata reads throw instead of
    // delegating, making any live metadata probe inside the typed read window observable.
    internal static bool FaultMeta;

    private readonly List<string> _tape = [];
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private readonly TapeConnection _connection;
    private readonly PostgresDataContext _context;

    public Postgres558RawContractTests()
    {
        var route = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(route),
            "Requires the external NEXTORM_POSTGRES_CONNECTION route (wslc live PostgreSQL).");
        Gate.Wait();
        try
        {
            _connection = new TapeConnection(route, _tape);
            _connection.Open();
            _context = new PostgresDataContext(_connection, new DataContextBuilder());
            ExecuteSetup("drop table if exists b558raw_pg_row");
            ExecuteSetup("create table b558raw_pg_row (id integer primary key, value integer, name text, big bigint)");
            ExecuteSetup("insert into b558raw_pg_row (id, value, name, big) values "
                + "(1, 10, 'a', 10000000000), (2, 20, null, 20000000000), (3, 30, 'c', null), "
                + "(4, 40, 'd', 40000000000), (5, 50, 'e', 50000000000)");
            ExecuteSetup("drop table if exists b558raw_iso");
            ExecuteSetup("create table b558raw_iso (id integer primary key, foo_bar text)");
            ExecuteSetup("insert into b558raw_iso (id, foo_bar) values (1, 'snake'), (2, 'case')");
            MapperCache.Clear();
            _tape.Clear();
        }
        catch
        {
            // xUnit does not call Dispose when the constructor throws: release the gate
            // here, otherwise every later instance blocks forever in Gate.Wait().
            _connection?.Dispose();
            Gate.Release();
            throw;
        }
    }

    private void ExecuteSetup(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static void RawMapperFactoryClear()
    {
        // The raw mapper cache lives in MapperCache (raw section); clearing it forces miss cells.
        MapperCache.Clear();
    }

    public void Dispose()
    {
        try
        {
            ExecuteSetup("drop table if exists b558raw_pg_row");
            ExecuteSetup("drop table if exists b558raw_iso");
        }
        finally
        {
            _context.Dispose();
            _connection.Dispose();
            Gate.Release();
        }
    }

    private static long BuildsNow() => RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds;

    private int TapeCount(string prefix, int from = 0)
        => _tape.Skip(from).Count(t => t.StartsWith(prefix, StringComparison.Ordinal));

    private string TapeSegment(int from) => string.Join(" ", _tape.Skip(from));

    [Fact]
    public void Scalar_MissHit_ShapeCapturedAtOpenBeforeTypedRead()
    {
        MapperCache.Clear();
        _tape.Clear();
        var builds0 = BuildsNow();

        using var result = _context.ExecuteRaw("select value from b558raw_pg_row order by id");
        var namesAtOpen = TapeCount("meta:name");
        var buildsAtOpen = BuildsNow() - builds0;
        namesAtOpen.Should().Be(1, "the single column name is captured at opening, before any typed read");
        buildsAtOpen.Should().Be(0, "no typed program exists before T is known");

        var mark = _tape.Count;
        var rows = result.Read<int>();
        rows.Should().Equal(10, 20, 30, 40, 50);
        TapeCount("meta:name", mark).Should().Be(0, "typed preparation reads no_live metadata inside the read window");
        (BuildsNow() - builds0).Should().Be(1, "the miss program compiled before the first row read");
        TapeSegment(mark).Should().Contain("read1");

        result.Dispose();
        _tape.Clear();
        var builds1 = BuildsNow();
        using var result2 = _context.ExecuteRaw("select value from b558raw_pg_row order by id");
        TapeCount("meta:name").Should().Be(1, "shape is captured at opening again");
        var mark2 = _tape.Count;
        result2.Read<int>().Should().Equal(10, 20, 30, 40, 50);
        TapeCount("meta:name", mark2).Should().Be(0);
        (BuildsNow() - builds1).Should().Be(0, "second read of the same shape is a cache hit with no build");
    }

    [Fact]
    public void Entity_MissHit_ConverterOriginAndPhase()
    {
        MapperCache.Clear();
        _tape.Clear();
        CountingOffsetConverter.Calls = 0;
        var builds0 = BuildsNow();

        using var result = _context.ExecuteRaw("select id, name from b558raw_pg_row order by id");
        TapeCount("meta:name").Should().Be(2, "both column names are captured at opening");
        (BuildsNow() - builds0).Should().Be(0);

        var mark = _tape.Count;
        var rows = result.Read<RawConvEntity>();
        rows.Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
        TapeCount("meta:name", mark).Should().Be(0, "entity preparation binds from the captured shape, not the live reader");
        (BuildsNow() - builds0).Should().Be(1, "the entity program compiled before the first row read");
        CountingOffsetConverter.Calls.Should().Be(5, "the consumer receives the delegate's converted output per row");

        result.Dispose();
        _tape.Clear();
        var builds1 = BuildsNow();
        using var result2 = _context.ExecuteRaw("select id, name from b558raw_pg_row order by id");
        var mark2 = _tape.Count;
        result2.Read<RawConvEntity>().Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
        TapeCount("meta:name", mark2).Should().Be(0);
        (BuildsNow() - builds1).Should().Be(0, "second entity read of the same shape is a hit");
    }

    [Fact]
    public async Task LazyReadAsync_PreparationAtEnumerationStart()
    {
        MapperCache.Clear();
        _tape.Clear();
        var builds0 = BuildsNow();

        using var result = _context.ExecuteRaw("select value from b558raw_pg_row order by id");
        TapeCount("meta:name").Should().Be(1, "shape captured at opening (sync ExecuteRaw)");

        var enumerable = result.ReadAsync<int>();
        (BuildsNow() - builds0).Should().Be(0, "obtaining the lazy enumerable builds nothing");

        var mark = _tape.Count;
        var rows = new List<int>();
        await foreach (var value in enumerable)
            rows.Add(value);
        rows.Should().Equal(10, 20, 30, 40, 50);
        TapeCount("meta:name", mark).Should().Be(0, "lazy preparation at enumeration start reads no live metadata");
        (BuildsNow() - builds0).Should().Be(1, "the miss program compiled at enumeration start, before the first row");
        TapeSegment(_tape.FindIndex(t => t.StartsWith("read1", StringComparison.Ordinal))).Should().Contain("read1");
    }

    [Fact]
    public void Cursor_ReadCurrentSet_ShapeAtYieldNotAtRead()
    {
        MapperCache.Clear();
        _tape.Clear();
        var builds0 = BuildsNow();

        using var result = _context.ExecuteRaw("select value from b558raw_pg_row order by id");
        foreach (var set in result)
        {
            TapeCount("meta:name").Should().Be(1, "cursor yield captures the set shape at positioning, before the cursor read");
            var mark = _tape.Count;
            set.Read<int>().Should().Equal(10, 20, 30, 40, 50);
            TapeCount("meta:name", mark).Should().Be(0, "cursor typed preparation uses the captured shape");
            (BuildsNow() - builds0).Should().Be(1, "cursor miss program compiled before its first row read");
        }
    }

    [Fact]
    public void MultiSet_ShapeRecapturedPerSet()
    {
        MapperCache.Clear();
        _tape.Clear();
        CountingOffsetConverter.Calls = 0;
        var builds0 = BuildsNow();

        using var result = _context.ExecuteRaw(
            "select value from b558raw_pg_row order by id; select id, name from b558raw_pg_row order by id");
        result.Read<int>().Should().Equal(10, 20, 30, 40, 50);

        var mark = _tape.Count;
        var rows = result.Read<RawConvEntity>();
        rows.Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
        CountingOffsetConverter.Calls.Should().Be(5);
        // Names of the second set are captured during its positioning (inside the second Read
        // call, before its typed preparation) -- exactly the 2 names of the second shape, and
        // no name is read after the second set's first row read.
        var read1Second = _tape.FindIndex(mark, t => t.StartsWith("read1", StringComparison.Ordinal));
        read1Second.Should().BeGreaterThan(mark);
        _tape.Skip(mark).Take(read1Second - mark).Count(t => t.StartsWith("meta:name", StringComparison.Ordinal))
            .Should().Be(2, "second set shape captured at its positioning, before its first row");
        _tape.Skip(read1Second).Count(t => t.StartsWith("meta:name", StringComparison.Ordinal))
            .Should().Be(0, "no live metadata reads after the second set's first row");
        (BuildsNow() - builds0).Should().Be(2, "one miss build per distinct shape");
    }

    // B3 U-state: bypass neither reads from nor publishes to the reusable raw mapper cache.
    [Fact]
    public void Scalar_UncachedBypass_NeitherReadsNorPublishes()
    {
        MapperCache.Clear();
        _tape.Clear();
        var builds0 = BuildsNow();

        using (var bypassed = _context.ExecuteRaw("select value from b558raw_pg_row order by id"))
        {
            bypassed.BypassRawMapperCache = true;
            bypassed.Read<int>().Should().Equal(10, 20, 30, 40, 50);
            (BuildsNow() - builds0).Should().Be(1, "the bypassed read still prepares (and counts) its program before reading");
        }

        // Not published: the next ordinary read of the same shape is still a miss.
        var builds1 = BuildsNow();
        using (var normal = _context.ExecuteRaw("select value from b558raw_pg_row order by id"))
        {
            normal.Read<int>().Should().Equal(10, 20, 30, 40, 50);
            (BuildsNow() - builds1).Should().Be(1, "the bypassed preparation did not publish to the cache");
        }

        // Not read from cache: with the program now cached, a bypassed read rebuilds anyway.
        var builds2 = BuildsNow();
        using (var bypassed2 = _context.ExecuteRaw("select value from b558raw_pg_row order by id"))
        {
            bypassed2.BypassRawMapperCache = true;
            bypassed2.Read<int>().Should().Equal(10, 20, 30, 40, 50);
            (BuildsNow() - builds2).Should().Be(1, "the bypassed read does not reuse the cached program");
        }
    }

    [Fact]
    public void Entity_UncachedBypass_ConverterOriginStillBound()
    {
        MapperCache.Clear();
        _tape.Clear();
        CountingOffsetConverter.Calls = 0;
        var builds0 = BuildsNow();

        using var result = _context.ExecuteRaw("select id, name from b558raw_pg_row order by id");
        result.BypassRawMapperCache = true;
        var rows = result.Read<RawConvEntity>();
        rows.Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
        CountingOffsetConverter.Calls.Should().Be(5);
        (BuildsNow() - builds0).Should().Be(1);
    }

    // Round 1: entity lazy (LA) and cursor sync/async (CS/CA) with the same phase tape.
    [Fact]
    public async Task Entity_LazyAndCursor_PhaseTape()
    {
        MapperCache.Clear();
        _tape.Clear();
        CountingOffsetConverter.Calls = 0;
        var builds0 = BuildsNow();

        using (var result = _context.ExecuteRaw("select id, name from b558raw_pg_row order by id"))
        {
            TapeCount("meta:name").Should().Be(2, "entity shape captured at opening");
            var enumerable = result.ReadAsync<RawConvEntity>();
            (BuildsNow() - builds0).Should().Be(0, "obtaining the lazy entity enumerable builds nothing");

            var mark = _tape.Count;
            var rows = new List<RawConvEntity>();
            await foreach (var row in enumerable)
                rows.Add(row);
            rows.Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
            TapeCount("meta:name", mark).Should().Be(0, "lazy entity preparation at enumeration start reads no live metadata");
            (BuildsNow() - builds0).Should().Be(1, "entity program compiled at enumeration start, before the first row");
            CountingOffsetConverter.Calls.Should().Be(5);
        }

        _tape.Clear();
        var builds1 = BuildsNow();
        using (var result = _context.ExecuteRaw("select id, name from b558raw_pg_row order by id"))
        {
            foreach (var set in result)
            {
                TapeCount("meta:name").Should().Be(2, "cursor yield captured the entity shape at positioning");
                var mark = _tape.Count;
                set.Read<RawConvEntity>().Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
                TapeCount("meta:name", mark).Should().Be(0, "cursor entity preparation uses the captured shape");
                (BuildsNow() - builds1).Should().Be(0, "cursor entity read of the cached shape builds nothing (hit)");
            }
        }

        _tape.Clear();
        var builds2 = BuildsNow();
        using (var result = _context.ExecuteRaw("select id, name from b558raw_pg_row order by id"))
        {
            await foreach (var set in result)
            {
                var rows = new List<RawConvEntity>();
                await foreach (var row in set.ReadAsync<RawConvEntity>())
                    rows.Add(row);
                rows.Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
                (BuildsNow() - builds2).Should().Be(0, "async cursor entity read reuses the cached program");
            }
        }
    }

    // Round 1: R05 traversal in LA and CA shapes with changing form/T, empty and last sets.
    [Fact]
    public async Task MultiSet_LazyAndAsyncCursor_ShapeChanges()
    {
        MapperCache.Clear();
        _tape.Clear();
        CountingOffsetConverter.Calls = 0;
        var builds0 = BuildsNow();

        // Legacy lazy: first set scalar, second set entity (different shape and T).
        using (var result = _context.ExecuteRaw(
            "select value from b558raw_pg_row order by id; select id, name from b558raw_pg_row order by id"))
        {
            var first = new List<int>();
            await foreach (var v in result.ReadAsync<int>())
                first.Add(v);
            first.Should().Equal(10, 20, 30, 40, 50);

            var second = new List<RawConvEntity>();
            await foreach (var row in result.ReadAsync<RawConvEntity>())
                second.Add(row);
            second.Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
            CountingOffsetConverter.Calls.Should().Be(5);
        }

        // Async cursor traversal over both sets (CS/CA share the yield-captured shape).
        _tape.Clear();
        var builds1 = BuildsNow();
        using (var result = _context.ExecuteRaw(
            "select value from b558raw_pg_row order by id; select id, name from b558raw_pg_row order by id"))
        {
            var seen = new List<string>();
            await foreach (var set in result)
            {
                if (set.Index == 0)
                {
                    var values = new List<int>();
                    await foreach (var v in set.ReadAsync<int>())
                        values.Add(v);
                    values.Should().Equal(10, 20, 30, 40, 50);
                    seen.Add("scalar");
                }
                else
                {
                    var rows = new List<RawConvEntity>();
                    await foreach (var row in set.ReadAsync<RawConvEntity>())
                        rows.Add(row);
                    rows.Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
                    seen.Add("entity");
                }
            }

            seen.Should().Equal("scalar", "entity");
            (BuildsNow() - builds1).Should().Be(0, "async cursor traversal reuses both cached programs by shape");
        }

        builds0.Should().NotBe(BuildsNow(), "sanity: builds happened during the round");
    }

    // Round 1 (cache isolation): a cached program is never aliased to an incompatible shape
    // or effective mapping/convention on the same T.
    [Fact]
    public void CacheIsolation_ShapeOrderAndNamingConvention()
    {
        MapperCache.Clear();
        _tape.Clear();
        CountingOffsetConverter.Calls = 0;
        var builds0 = BuildsNow();

        using (var first = _context.ExecuteRaw("select id, name from b558raw_pg_row order by id"))
            first.Read<RawConvEntity>().Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
        (BuildsNow() - builds0).Should().Be(1);

        var builds1 = BuildsNow();
        using (var reversed = _context.ExecuteRaw("select name, id from b558raw_pg_row order by id"))
        {
            var rows = reversed.Read<RawConvEntity>();
            rows.Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
            rows.Select(r => r.Name).Should().Equal(new string?[] { "a", null, "c", "d", "e" });
            (BuildsNow() - builds1).Should().Be(1, "reversed column order is a different shape key, not an alias of the cached program");
        }

        var builds2 = BuildsNow();
        using (var plain = _context.ExecuteRaw("select id, foo_bar from b558raw_iso order by id"))
        {
            var rows = plain.Read<IsoEntity>();
            rows.Select(r => r.FooBar).Should().Equal(new string?[] { null, null },
                "without a snake-case convention foo_bar does not bind FooBar");
            (BuildsNow() - builds2).Should().Be(1);
        }

        var builds3 = BuildsNow();
        var snakeContext = new PostgresDataContext(_connection,
            new DataContextBuilder().UseNamingConvention(SnakeCaseNamingConvention.Instance));
        using (var snaked = snakeContext.ExecuteRaw("select id, foo_bar from b558raw_iso order by id"))
        {
            var rows = snaked.Read<IsoEntity>();
            rows.Select(r => r.FooBar).Should().Equal(new string?[] { "snake", "case" },
                "the snake-case convention binds foo_bar to FooBar");
            (BuildsNow() - builds3).Should().Be(1, "a different effective convention is a different cache key");
        }

        var builds4 = BuildsNow();
        using (var plainAgain = _context.ExecuteRaw("select id, foo_bar from b558raw_iso order by id"))
        {
            plainAgain.Read<IsoEntity>().Select(r => r.FooBar).Should().Equal(new string?[] { null, null },
                "the default-convention program was not aliased by the snake-case read");
            (BuildsNow() - builds4).Should().Be(0, "the default-convention program is reused (hit)");
        }
    }

    [Fact]
    public void EmptyAndNull_ScalarForms()
    {
        MapperCache.Clear();
        _tape.Clear();

        using (var empty = _context.ExecuteRaw("select value from b558raw_pg_row where id > 99"))
        {
            TapeCount("meta:name").Should().Be(1);
            empty.Read<int>().Should().BeEmpty();
        }

        _tape.Clear();
        using var nullResult = _context.ExecuteRaw("select name from b558raw_pg_row where id = 2");
        var rows = nullResult.Read<string?>();
        rows.Should().ContainSingle().Which.Should().BeNull();
    }

    // Round 2: scalar cursor async (CA) as its own cell on PG.
    [Fact]
    public async Task Scalar_CursorAsync_PhaseTape()
    {
        MapperCache.Clear();
        _tape.Clear();
        var builds0 = BuildsNow();

        using var result = _context.ExecuteRaw("select value from b558raw_pg_row order by id");
        await foreach (var set in result)
        {
            TapeCount("meta:name").Should().Be(1, "cursor yield captured the scalar shape at positioning");
            var mark = _tape.Count;
            var rows = new List<int>();
            await foreach (var v in set.ReadAsync<int>())
                rows.Add(v);
            rows.Should().Equal(10, 20, 30, 40, 50);
            TapeCount("meta:name", mark).Should().Be(0, "async cursor preparation uses the captured shape");
            (BuildsNow() - builds0).Should().Be(1, "scalar cursor program compiled before its first row read");
        }
    }

    // R03 anonymous ROW: shape (record metadata) captured at opening; typed program prepared
    // before first row read; whole-record NULL and R194 field contract preserved.
    [Fact]
    public void AnonymousRow_MissHitUncachedAndNullContract()
    {
        MapperCache.Clear();
        _tape.Clear();
        var builds0 = BuildsNow();

        using (var result = _context.ExecuteRaw("select row(1::integer, 'a'::text) as v"))
        {
            TapeCount("meta:dtname").Should().Be(1, "the record data-type probe is captured at opening");
            TapeCount("meta:name").Should().Be(1);
            (BuildsNow() - builds0).Should().Be(0, "no typed program before T is known");
            var mark = _tape.Count;
            result.Read<Tuple<int, string>>().Should().ContainSingle().Which.Should().Be(Tuple.Create(1, "a"));
            TapeCount("meta:dtname", mark).Should().Be(0, "typed preparation uses the captured record metadata");
            TapeCount("meta:name", mark).Should().Be(0);
            (BuildsNow() - builds0).Should().Be(1, "the miss program compiled before the first row read");
        }

        var builds1 = BuildsNow();
        using (var hit = _context.ExecuteRaw("select row(1::integer, 'a'::text) as v"))
        {
            hit.Read<Tuple<int, string>>().Should().ContainSingle().Which.Should().Be(Tuple.Create(1, "a"));
            (BuildsNow() - builds1).Should().Be(0, "second read of the same record shape is a hit");
        }

        var builds2 = BuildsNow();
        using (var bypassed = _context.ExecuteRaw("select row(1::integer, 'a'::text) as v"))
        {
            bypassed.BypassRawMapperCache = true;
            bypassed.Read<Tuple<int, string>>().Should().ContainSingle().Which.Should().Be(Tuple.Create(1, "a"));
            (BuildsNow() - builds2).Should().Be(1, "uncached preparation builds without reading the cache");
        }

        using (var nullRecord = _context.ExecuteRaw("select null::record as v"))
        {
            nullRecord.Read<Tuple<int?, string?>>().Should().ContainSingle().Which.Should().BeNull();
        }

        using (var bad = _context.ExecuteRaw("select row(null::integer, null::text) as v"))
        {
            FluentActions.Invoking(() => bad.Read<Tuple<int, string>>())
                .Should().Throw<InvalidOperationException>()
                .WithMessage("PostgreSQL raw-row materialization failed:*");
        }
    }

    // R03 lazy/cursor consumers of the anonymous ROW shape (round 1): same captured shape,
    // typed preparation before first row of the consumed set.
    [Fact]
    public async Task AnonymousRow_LazyAndCursor_PhaseTape()
    {
        MapperCache.Clear();
        _tape.Clear();
        var builds0 = BuildsNow();

        using (var result = _context.ExecuteRaw("select row(1::integer, 'a'::text) as v"))
        {
            TapeCount("meta:dtname").Should().Be(1, "record probe captured at opening");
            var enumerable = result.ReadAsync<Tuple<int, string>>();
            (BuildsNow() - builds0).Should().Be(0, "obtaining the lazy record enumerable builds nothing");
            var rows = new List<Tuple<int, string>>();
            await foreach (var row in enumerable)
                rows.Add(row);
            rows.Should().ContainSingle().Which.Should().Be(Tuple.Create(1, "a"));
            (BuildsNow() - builds0).Should().Be(1, "lazy record program compiled at enumeration start, before the first row");
        }

        _tape.Clear();
        var builds1 = BuildsNow();
        using (var result = _context.ExecuteRaw("select row(1::integer, 'a'::text) as v"))
        {
            foreach (var set in result)
            {
                TapeCount("meta:dtname").Should().Be(1, "cursor yield captured the record metadata at positioning");
                var mark = _tape.Count;
                set.Read<Tuple<int, string>>().Should().ContainSingle().Which.Should().Be(Tuple.Create(1, "a"));
                TapeCount("meta:dtname", mark).Should().Be(0, "cursor record preparation uses the captured metadata");
                TapeCount("meta:name", mark).Should().Be(0);
                (BuildsNow() - builds1).Should().Be(0, "cursor record read of the cached shape builds nothing (hit)");
            }
        }

        _tape.Clear();
        using (var result = _context.ExecuteRaw("select row(1::integer, 'a'::text) as v"))
        {
            await foreach (var set in result)
            {
                var rows = new List<Tuple<int, string>>();
                await foreach (var row in set.ReadAsync<Tuple<int, string>>())
                    rows.Add(row);
                rows.Should().ContainSingle().Which.Should().Be(Tuple.Create(1, "a"));
            }
        }
    }

    // R04 named composite through a caller-registered data source.
    private const string CompositeSchema = "b558raw3";

    private sealed class NamedPt
    {
        public int A { get; set; }
        public string? B { get; set; }
    }

    [Fact]
    public void NamedComposite_ValuesWholeNullAndCacheStates()
    {
        var route = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(route),
            "Requires the external NEXTORM_POSTGRES_CONNECTION route (wslc live PostgreSQL).");
        ExecuteSetup($"drop schema if exists {CompositeSchema} cascade");
        ExecuteSetup($"create schema {CompositeSchema}");
        ExecuteSetup($"create type {CompositeSchema}.pt3 as (a integer, b text)");
        try
        {
            MapperCache.Clear();
            var builds0 = BuildsNow();
            using var dataSource = new NpgsqlDataSourceBuilder(route)
                .MapComposite<NamedPt>($"{CompositeSchema}.pt3")
                .Build();
            using var connection = dataSource.CreateConnection();
            using var ctx = new PostgresDataContext(connection, new DataContextBuilder());

            using (var result = ctx.ExecuteRaw($"select row(2::integer, 'b'::text)::{CompositeSchema}.pt3 as v"))
            {
                var rows = result.Read<NamedPt>();
                rows.Should().ContainSingle();
                rows[0].A.Should().Be(2);
                rows[0].B.Should().Be("b");
                (BuildsNow() - builds0).Should().Be(1, "the named-composite program compiled in preparation, before row consumption");
            }

            var builds1 = BuildsNow();
            using (var hit = ctx.ExecuteRaw($"select row(2::integer, 'b'::text)::{CompositeSchema}.pt3 as v"))
            {
                hit.Read<NamedPt>().Should().ContainSingle();
                (BuildsNow() - builds1).Should().Be(0, "second read of the same composite shape is a hit");
            }

            using (var nullResult = ctx.ExecuteRaw($"select null::{CompositeSchema}.pt3 as v"))
            {
                nullResult.Read<NamedPt>().Should().ContainSingle().Which.Should().BeNull();
            }

            var builds2 = BuildsNow();
            using (var bypassed = ctx.ExecuteRaw($"select row(3::integer, 'c'::text)::{CompositeSchema}.pt3 as v"))
            {
                bypassed.BypassRawMapperCache = true;
                var rows = bypassed.Read<NamedPt>();
                rows.Should().ContainSingle();
                rows[0].A.Should().Be(3);
                (BuildsNow() - builds2).Should().Be(1, "uncached named-composite preparation builds without the cache");
            }
        }
        finally
        {
            ExecuteSetup($"drop schema if exists {CompositeSchema} cascade");
        }
    }

    // Round 7 STOP-1 phase carrier (C09 remainder): a DbCommand-level recorder that returns
    // the CONCRETE NpgsqlDataReader unwrapped. It snapshots the builds counter at reader
    // opening (the last site before the product owns the reader) and records the reader's
    // concrete type. First-provider-Read moments are distinguished by construction: every
    // consumer path calls RawMapperFactory.GetOrBuild (preparation) strictly before its
    // reader.Read loop (ProcedureResult.Read/ReadAsync/ReadCurrentSet/ReadCurrentSetAsync),
    // so builds==0 at opening/yield plus builds==1 by the first delivered row, stable to
    // the end, separates capture / preparation completion / full consumption.
#pragma warning disable CS8765 // forwarding setters: nullability differs by design (as TapeCommand)
    private sealed class ProbeCommand(DbCommand inner, List<(long BuildsAtOpen, string ReaderType)> recorder) : DbCommand
    {
        public override string CommandText { get => inner.CommandText; set => inner.CommandText = value; }
        public override int CommandTimeout { get => inner.CommandTimeout; set => inner.CommandTimeout = value; }
        public override CommandType CommandType { get => inner.CommandType; set => inner.CommandType = value; }
        public override UpdateRowSource UpdatedRowSource { get => inner.UpdatedRowSource; set => inner.UpdatedRowSource = value; }
        protected override DbConnection? DbConnection { get => inner.Connection; set => inner.Connection = value; }
        protected override DbParameterCollection DbParameterCollection => inner.Parameters;
        protected override DbTransaction? DbTransaction { get => inner.Transaction; set => inner.Transaction = value; }
        public override bool DesignTimeVisible { get => inner.DesignTimeVisible; set => inner.DesignTimeVisible = value; }
        public override void Cancel() => inner.Cancel();
        protected override DbParameter CreateDbParameter() => inner.CreateParameter();
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
        {
            var reader = inner.ExecuteReader(behavior);
            recorder.Add((RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds, reader.GetType().FullName!));
            return reader;
        }
        public override int ExecuteNonQuery() => inner.ExecuteNonQuery();
        public override object? ExecuteScalar() => inner.ExecuteScalar();
        public override void Prepare() => inner.Prepare();
    }

    private sealed class ProbeConnection(NpgsqlConnection inner, List<(long BuildsAtOpen, string ReaderType)> recorder) : DbConnection
    {
        public override string ConnectionString { get => inner.ConnectionString; set => inner.ConnectionString = value; }
        public override string Database => inner.Database;
        public override string DataSource => inner.DataSource;
        public override string ServerVersion => inner.ServerVersion;
        public override ConnectionState State => inner.State;
        public override void Open() => inner.Open();
        public override void Close() => inner.Close();
        public override void ChangeDatabase(string databaseName) => inner.ChangeDatabase(databaseName);
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => inner.BeginTransaction(isolationLevel);
        protected override DbCommand CreateDbCommand() => new ProbeCommand(inner.CreateCommand(), recorder);
    }
#pragma warning restore CS8765

    [Fact]
    public async Task NamedComposite_PhaseTrace_CommandRecorder()
    {
        var route = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(route),
            "Requires the external NEXTORM_POSTGRES_CONNECTION route (wslc live PostgreSQL).");
        ExecuteSetup($"drop schema if exists {CompositeSchema} cascade");
        ExecuteSetup($"create schema {CompositeSchema}");
        ExecuteSetup($"create type {CompositeSchema}.pt3 as (a integer, b text)");
        try
        {
            using var dataSource = new NpgsqlDataSourceBuilder(route)
                .MapComposite<NamedPt>($"{CompositeSchema}.pt3")
                .Build();
            using var pooled = dataSource.CreateConnection();
            var recorder = new List<(long BuildsAtOpen, string ReaderType)>();
            using var probeConnection = new ProbeConnection(pooled, recorder);
            using var ctx = new PostgresDataContext(probeConnection, new DataContextBuilder());

            void AssertOpened(long builds0, int expectedEntries)
            {
                recorder.Should().HaveCount(expectedEntries, "one recorded opening per ExecuteRaw");
                recorder[^1].ReaderType.Should().Be("Npgsql.NpgsqlDataReader", "the concrete provider reader reaches preparation unwrapped");
                recorder[^1].BuildsAtOpen.Should().Be(builds0, "no typed program exists at opening (shape captured, preparation not started)");
            }

            // S
            MapperCache.Clear();
            var builds0 = BuildsNow();
            using (var result = ctx.ExecuteRaw($"select row(2::integer, 'b'::text)::{CompositeSchema}.pt3 as v"))
            {
                AssertOpened(builds0, 1);
                var rows = result.Read<NamedPt>();
                rows.Should().ContainSingle();
                rows[0].A.Should().Be(2);
                rows[0].B.Should().Be("b");
                (BuildsNow() - builds0).Should().Be(1, "sync preparation completed before the first row read (construction order)");
            }

            // LA
            MapperCache.Clear();
            var builds1 = BuildsNow();
            using (var result = ctx.ExecuteRaw($"select row(3::integer, 'c'::text)::{CompositeSchema}.pt3 as v"))
            {
                AssertOpened(builds1, 2);
                var enumerator = result.ReadAsync<NamedPt>().GetAsyncEnumerator();
                (BuildsNow() - builds1).Should().Be(0, "obtaining the lazy enumerable prepares nothing");
                (await enumerator.MoveNextAsync()).Should().BeTrue();
                (BuildsNow() - builds1).Should().Be(1, "lazy preparation completed inside the first MoveNext, before its row");
                enumerator.Current.A.Should().Be(3);
                enumerator.Current.B.Should().Be("c");
                (await enumerator.MoveNextAsync()).Should().BeFalse();
                (BuildsNow() - builds1).Should().Be(1, "no further preparation work until the end of consumption");
                await enumerator.DisposeAsync();
            }

            // CS
            MapperCache.Clear();
            var builds2 = BuildsNow();
            using (var result = ctx.ExecuteRaw($"select row(4::integer, 'd'::text)::{CompositeSchema}.pt3 as v"))
            {
                AssertOpened(builds2, 3);
                foreach (var set in result)
                {
                    (BuildsNow() - builds2).Should().Be(0, "cursor yield does not prepare");
                    var rows = set.Read<NamedPt>();
                    rows.Should().ContainSingle();
                    rows[0].A.Should().Be(4);
                    rows[0].B.Should().Be("d");
                    (BuildsNow() - builds2).Should().Be(1, "cursor preparation completed before the set's first row");
                }
            }

            // CA
            MapperCache.Clear();
            var builds3 = BuildsNow();
            using (var result = ctx.ExecuteRaw($"select row(5::integer, 'e'::text)::{CompositeSchema}.pt3 as v"))
            {
                AssertOpened(builds3, 4);
                await foreach (var set in result)
                {
                    (BuildsNow() - builds3).Should().Be(0, "async cursor yield does not prepare");
                    var enumerator = set.ReadAsync<NamedPt>().GetAsyncEnumerator();
                    (await enumerator.MoveNextAsync()).Should().BeTrue();
                    (BuildsNow() - builds3).Should().Be(1, "async cursor preparation completed before the set's first row");
                    enumerator.Current.A.Should().Be(5);
                    enumerator.Current.B.Should().Be("e");
                    (await enumerator.MoveNextAsync()).Should().BeFalse();
                    (BuildsNow() - builds3).Should().Be(1, "no preparation work until the end of consumption");
                    await enumerator.DisposeAsync();
                }
            }
        }
        finally
        {
            ExecuteSetup($"drop schema if exists {CompositeSchema} cascade");
        }
    }

    [System.ComponentModel.DataAnnotations.Schema.Table("b558char_pg")]
    private sealed class CharPgRow
    {
        public int Id { get; set; }
        public char Code { get; set; }
    }

    // Round 12: char scalar through the compiled program on PG (common core path
    // with SQLite; provider accessor failure is in core SelectExpression).
    [Fact]
    public void CharScalar_First_ProgramInvoked()
    {
        ExecuteSetup("drop table if exists b558char_pg");
        ExecuteSetup("create table b558char_pg (id integer primary key, code text)");
        ExecuteSetup("insert into b558char_pg (id, code) values (1, 'x'), (3, null)");
        try
        {
            MapperCache.Clear();
            var invocations0 = RowMaterializerCounters.Invocations;
            _context.From<CharPgRow>().OrderBy(x => x.Id).Select(x => x.Code).First().Should().Be('x');
            (RowMaterializerCounters.Invocations - invocations0).Should().Be(1,
                "the char scalar result comes through the compiled program on PG too");

            var invocations1 = RowMaterializerCounters.Invocations;
            _context.From<CharPgRow>().Where(x => x.Id == 3).Select(x => x.Code).FirstOrDefault().Should().Be('\0');
            (RowMaterializerCounters.Invocations - invocations1).Should().Be(1,
                "a NULL row passes through the program before the null policy");
        }
        finally
        {
            ExecuteSetup("drop table if exists b558char_pg");
        }
    }

    // Round 6 STOP-1 carrier: the driver's composite handler materializes CountedNamedPt
    // through its property setters, so the A setter is a per-row emission site on the
    // concrete NpgsqlDataReader path (no reader decoration). The builds snapshot taken
    // inside the first A-setter proves typed preparation completed before the first row
    // was materialized by the mapper; A-setter count == delivered rows binds this mapper
    // to this consumer's output. Code trace: capture at opening/yield (ProcedureResult),
    // GetOrBuild(shape) before the row loop, mapper(reader) per row afterwards.
    private sealed class CountedNamedPt
    {
        internal static int ASetterCalls;
        internal static long BuildsAtFirstA;

        private int _a;
        private string? _b;

        public int A
        {
            get => _a;
            set
            {
                if (++ASetterCalls == 1)
                    BuildsAtFirstA = RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds;
                _a = value;
            }
        }

        public string? B { get => _b; set => _b = value; }
    }

    private static void ResetCountedNamedPt()
    {
        CountedNamedPt.ASetterCalls = 0;
        CountedNamedPt.BuildsAtFirstA = -1;
    }

    [Fact]
    public async Task NamedComposite_OriginPhase_CountingSetters()
    {
        var route = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(route),
            "Requires the external NEXTORM_POSTGRES_CONNECTION route (wslc live PostgreSQL).");
        ExecuteSetup($"drop schema if exists {CompositeSchema} cascade");
        ExecuteSetup($"create schema {CompositeSchema}");
        ExecuteSetup($"create type {CompositeSchema}.pt4 as (a integer, b text)");
        try
        {
            using var dataSource = new NpgsqlDataSourceBuilder(route)
                .MapComposite<CountedNamedPt>($"{CompositeSchema}.pt4")
                .Build();
            using var pooled = dataSource.CreateConnection();
            using var ctx = new PostgresDataContext(pooled, new DataContextBuilder());

            // S: capture at opening (no build), prep before first setter, values bound.
            MapperCache.Clear();
            ResetCountedNamedPt();
            var builds0 = BuildsNow();
            using (var result = ctx.ExecuteRaw($"select row(4::integer, 'd'::text)::{CompositeSchema}.pt4 as v"))
            {
                (BuildsNow() - builds0).Should().Be(0, "shape captured at opening; no program before T is known");
                var rows = result.Read<CountedNamedPt>();
                rows.Should().ContainSingle();
                rows[0].A.Should().Be(4);
                rows[0].B.Should().Be("d");
                CountedNamedPt.ASetterCalls.Should().Be(1, "the single delivered composite passed the driver setter once");
                (CountedNamedPt.BuildsAtFirstA - builds0).Should().Be(1, "program compiled before the driver materialized the first row");
            }

            // Whole-record NULL: no construction, no setter.
            using (var nullResult = ctx.ExecuteRaw($"select null::{CompositeSchema}.pt4 as v"))
            {
                nullResult.Read<CountedNamedPt>().Should().ContainSingle().Which.Should().BeNull();
                CountedNamedPt.ASetterCalls.Should().Be(1, "whole-NULL delivers no constructed composite");
            }

            // LA: enumerable inert; miss build inside first MoveNext before first setter.
            MapperCache.Clear();
            ResetCountedNamedPt();
            var builds1 = BuildsNow();
            using (var result = ctx.ExecuteRaw($"select row(5::integer, 'e'::text)::{CompositeSchema}.pt4 as v"))
            {
                var enumerable = result.ReadAsync<CountedNamedPt>();
                (BuildsNow() - builds1).Should().Be(0, "obtaining the lazy enumerable builds nothing");
                await using var enumerator = enumerable.GetAsyncEnumerator();
                (await enumerator.MoveNextAsync()).Should().BeTrue();
                CountedNamedPt.ASetterCalls.Should().Be(1);
                (CountedNamedPt.BuildsAtFirstA - builds1).Should().Be(1, "lazy program compiled before the first row");
                enumerator.Current.A.Should().Be(5);
                enumerator.Current.B.Should().Be("e");
                (await enumerator.MoveNextAsync()).Should().BeFalse();
            }

            // CS: shape at yield (no build), prep at set read before first setter.
            MapperCache.Clear();
            ResetCountedNamedPt();
            var builds2 = BuildsNow();
            using (var result = ctx.ExecuteRaw($"select row(6::integer, 'f'::text)::{CompositeSchema}.pt4 as v"))
            {
                foreach (var set in result)
                {
                    (BuildsNow() - builds2).Should().Be(0, "cursor yield captures the shape; no program yet");
                    var rows = set.Read<CountedNamedPt>();
                    rows.Should().ContainSingle();
                    rows[0].A.Should().Be(6);
                    rows[0].B.Should().Be("f");
                    CountedNamedPt.ASetterCalls.Should().Be(1);
                    (CountedNamedPt.BuildsAtFirstA - builds2).Should().Be(1, "cursor program compiled before the first row");
                }
            }

            // CA: shape at async yield, prep inside first MoveNext of the set reader.
            MapperCache.Clear();
            ResetCountedNamedPt();
            var builds3 = BuildsNow();
            using (var result = ctx.ExecuteRaw($"select row(7::integer, 'g'::text)::{CompositeSchema}.pt4 as v"))
            {
                await foreach (var set in result)
                {
                    (BuildsNow() - builds3).Should().Be(0, "async cursor yield captures the shape; no program yet");
                    await using var enumerator = set.ReadAsync<CountedNamedPt>().GetAsyncEnumerator();
                    (await enumerator.MoveNextAsync()).Should().BeTrue();
                    CountedNamedPt.ASetterCalls.Should().Be(1);
                    (CountedNamedPt.BuildsAtFirstA - builds3).Should().Be(1, "async cursor program compiled before the first row");
                    enumerator.Current.A.Should().Be(7);
                    enumerator.Current.B.Should().Be("g");
                    (await enumerator.MoveNextAsync()).Should().BeFalse();
                }
            }
        }
        finally
        {
            ExecuteSetup($"drop schema if exists {CompositeSchema} cascade");
        }
    }

    // Round 6: PG error timing for LA/CS/CA — positioning never throws; a data error
    // surfaces only when the bad row is consumed (after read1, prep already built);
    // a metadata fault armed AFTER capture never surfaces inside the read window.
    [Fact]
    public async Task ErrorTiming_LazyAndCursor_DataAndMetadataPhases()
    {
        const string badSql = "select row(null::integer, null::text) as v";
        const string goodSql = "select row(1::integer, 'a'::text) as v";

        // LA data error: no throw at opening/obtaining; throw on first MoveNext after read1.
        MapperCache.Clear();
        _tape.Clear();
        var builds0 = BuildsNow();
        using (var result = _context.ExecuteRaw(badSql))
        {
            TapeCount("meta:dtname").Should().Be(1, "shape captured at opening, before any typed read");
            var enumerator = result.ReadAsync<Tuple<int, string>>().GetAsyncEnumerator();
            (BuildsNow() - builds0).Should().Be(0, "obtaining the enumerable does not prepare or throw");
            var act = async () => await enumerator.MoveNextAsync();
            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("PostgreSQL raw-row materialization failed:*");
            (BuildsNow() - builds0).Should().Be(1, "program compiled at enumeration start, before the failing row");
            _tape.Should().Contain(t => t.StartsWith("read1", StringComparison.Ordinal),
                "the data error surfaces only after the first row read was attempted");
            await enumerator.DisposeAsync();
        }

        // CS data error: no throw at yield; throw inside the set read after read1.
        MapperCache.Clear();
        _tape.Clear();
        var builds1 = BuildsNow();
        using (var result = _context.ExecuteRaw(badSql))
        {
            foreach (var set in result)
            {
                (BuildsNow() - builds1).Should().Be(0, "yield alone prepares nothing and throws nothing");
                FluentActions.Invoking(() => set.Read<Tuple<int, string>>())
                    .Should().Throw<InvalidOperationException>()
                    .WithMessage("PostgreSQL raw-row materialization failed:*");
                _tape.Should().Contain(t => t.StartsWith("read1", StringComparison.Ordinal));
            }
        }

        // CA data error: no throw at async yield; throw on first set MoveNext after read1.
        MapperCache.Clear();
        _tape.Clear();
        using (var result = _context.ExecuteRaw(badSql))
        {
            await foreach (var set in result)
            {
                var enumerator = set.ReadAsync<Tuple<int, string>>().GetAsyncEnumerator();
                var act = async () => await enumerator.MoveNextAsync();
                await act.Should().ThrowAsync<InvalidOperationException>()
                    .WithMessage("PostgreSQL raw-row materialization failed:*");
                _tape.Should().Contain(t => t.StartsWith("read1", StringComparison.Ordinal));
                await enumerator.DisposeAsync();
            }
        }

        // Metadata fault after capture (LA): armed tape throws on any live metadata read;
        // the lazy read must still succeed from the captured shape.
        MapperCache.Clear();
        _tape.Clear();
        var builds2 = BuildsNow();
        using (var result = _context.ExecuteRaw(goodSql))
        {
            TapeCount("meta:dtname").Should().Be(1, "capture already happened at opening");
            FaultMeta = true;
            try
            {
                var rows = new List<Tuple<int, string>>();
                await foreach (var row in result.ReadAsync<Tuple<int, string>>())
                    rows.Add(row);
                rows.Should().ContainSingle().Which.Should().Be(Tuple.Create(1, "a"));
                (BuildsNow() - builds2).Should().Be(1, "lazy preparation used the captured shape, not live metadata");
            }
            finally
            {
                FaultMeta = false;
            }
        }

        // Metadata fault after capture (CS): armed at yield; set read succeeds from captured shape.
        _tape.Clear();
        using (var result = _context.ExecuteRaw(goodSql))
        {
            foreach (var set in result)
            {
                FaultMeta = true;
                try
                {
                    set.Read<Tuple<int, string>>().Should().ContainSingle().Which.Should().Be(Tuple.Create(1, "a"));
                }
                finally
                {
                    FaultMeta = false;
                }
            }
        }
    }

    // Round 6: U-state (cache bypass) for the LA/CS/CA entity consumers (PG mirror of SQ).
    [Fact]
    public async Task Entity_UncachedBypass_LazyAndCursorConsumers()
    {
        MapperCache.Clear();
        CountingOffsetConverter.Calls = 0;
        var builds0 = BuildsNow();
        using (var result = _context.ExecuteRaw("select id, name from b558raw_pg_row order by id"))
        {
            result.BypassRawMapperCache = true;
            var rows = new List<RawConvEntity>();
            await foreach (var row in result.ReadAsync<RawConvEntity>())
                rows.Add(row);
            rows.Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
            CountingOffsetConverter.Calls.Should().Be(5);
            (BuildsNow() - builds0).Should().Be(1, "lazy bypass preparation builds without the cache");
        }

        var builds1 = BuildsNow();
        using (var ordinary = _context.ExecuteRaw("select id, name from b558raw_pg_row order by id"))
            ordinary.Read<RawConvEntity>().Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
        (BuildsNow() - builds1).Should().Be(1, "lazy bypass did not publish its program");

        MapperCache.Clear();
        CountingOffsetConverter.Calls = 0;
        var builds2 = BuildsNow();
        using (var result = _context.ExecuteRaw("select id, name from b558raw_pg_row order by id"))
        {
            result.BypassRawMapperCache = true;
            foreach (var set in result)
            {
                set.Read<RawConvEntity>().Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
                CountingOffsetConverter.Calls.Should().Be(5);
                (BuildsNow() - builds2).Should().Be(1, "cursor bypass preparation builds without the cache");
            }
        }

        var builds3 = BuildsNow();
        using (var ordinary = _context.ExecuteRaw("select id, name from b558raw_pg_row order by id"))
            ordinary.Read<RawConvEntity>().Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
        (BuildsNow() - builds3).Should().Be(1, "cursor bypass did not publish its program");

        MapperCache.Clear();
        CountingOffsetConverter.Calls = 0;
        var builds4 = BuildsNow();
        using (var result = _context.ExecuteRaw("select id, name from b558raw_pg_row order by id"))
        {
            result.BypassRawMapperCache = true;
            await foreach (var set in result)
            {
                var rows = new List<RawConvEntity>();
                await foreach (var row in set.ReadAsync<RawConvEntity>())
                    rows.Add(row);
                rows.Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
                CountingOffsetConverter.Calls.Should().Be(5);
                (BuildsNow() - builds4).Should().Be(1, "async cursor bypass preparation builds without the cache");
            }
        }

        var builds5 = BuildsNow();
        using (var ordinary = _context.ExecuteRaw("select id, name from b558raw_pg_row order by id"))
            ordinary.Read<RawConvEntity>().Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
        (BuildsNow() - builds5).Should().Be(1, "async cursor bypass did not publish its program");
    }

    // Round 2: named composite LA/CS/CA consumers on the pooled connection.
    // Round 5: the tape reader decorator cannot be used here — the provider predicate
    // IsGenuineCompositeColumn requires the concrete NpgsqlDataReader, so a decorated
    // reader falls to the entity path (STOP-flagged in the round-5 handoff). Phase evidence
    // here is therefore the builds window: no program at opening/enumerable-obtaining,
    // the miss build lands inside the first MoveNext (preparation before the first row is
    // materialized), later consumers are hits; values come from the driver's composite via
    // the typed accessor the prepared program invokes per row.
    [Fact]
    public async Task NamedComposite_LazyAndCursor_PhaseTape()
    {
        var route = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(route),
            "Requires the external NEXTORM_POSTGRES_CONNECTION route (wslc live PostgreSQL).");
        ExecuteSetup($"drop schema if exists {CompositeSchema} cascade");
        ExecuteSetup($"create schema {CompositeSchema}");
        ExecuteSetup($"create type {CompositeSchema}.pt3 as (a integer, b text)");
        try
        {
            MapperCache.Clear();
            _tape.Clear();
            using var dataSource = new NpgsqlDataSourceBuilder(route)
                .MapComposite<NamedPt>($"{CompositeSchema}.pt3")
                .Build();
            using var pooled = dataSource.CreateConnection();
            using var ctx = new PostgresDataContext(pooled, new DataContextBuilder());

            var builds0 = BuildsNow();
            using (var result = ctx.ExecuteRaw($"select row(4::integer, 'd'::text)::{CompositeSchema}.pt3 as v"))
            {
                (BuildsNow() - builds0).Should().Be(0, "no typed program exists before T is known (opening)");
                var enumerable = result.ReadAsync<NamedPt>();
                (BuildsNow() - builds0).Should().Be(0, "obtaining the lazy enumerable builds nothing");
                await using var enumerator = enumerable.GetAsyncEnumerator();
                (await enumerator.MoveNextAsync()).Should().BeTrue();
                (BuildsNow() - builds0).Should().Be(1, "named-composite program compiled inside the first MoveNext, before the first row");
                enumerator.Current.A.Should().Be(4);
                enumerator.Current.B.Should().Be("d");
                (await enumerator.MoveNextAsync()).Should().BeFalse();
            }

            var builds1 = BuildsNow();
            using (var result = ctx.ExecuteRaw($"select row(5::integer, 'e'::text)::{CompositeSchema}.pt3 as v"))
            {
                foreach (var set in result)
                {
                    var rows = set.Read<NamedPt>();
                    rows.Should().ContainSingle();
                    rows[0].A.Should().Be(5);
                    rows[0].B.Should().Be("e");
                    (BuildsNow() - builds1).Should().Be(0, "cursor named-composite read is a cache hit with no build");
                }
            }

            var builds2 = BuildsNow();
            using (var result = ctx.ExecuteRaw($"select row(6::integer, 'f'::text)::{CompositeSchema}.pt3 as v"))
            {
                await foreach (var set in result)
                {
                    var rows = new List<NamedPt>();
                    await foreach (var row in set.ReadAsync<NamedPt>())
                        rows.Add(row);
                    rows.Should().ContainSingle();
                    rows[0].A.Should().Be(6);
                    rows[0].B.Should().Be("f");
                    (BuildsNow() - builds2).Should().Be(0, "async-cursor named-composite read is a cache hit with no build");
                }
            }
        }
        finally
        {
            ExecuteSetup($"drop schema if exists {CompositeSchema} cascade");
        }
    }
}
