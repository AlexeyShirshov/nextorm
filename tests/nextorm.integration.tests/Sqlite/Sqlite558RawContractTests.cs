using System.Data;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

// #558 B3 raw contract probes use CancellationToken.None where the token is not the variable
// under test, so xUnit1051's TestContext-token rule is not applicable in these files.
#pragma warning disable xUnit1051

/// <summary>
/// #558 B3 permanent raw contract coverage on live SQLite (real file database): the typed
/// materializer program for a raw result set is prepared from the shape captured at opening /
/// positioning, before the first row is read. The tape reader records every metadata read
/// (GetName/GetDataTypeName/GetFieldType) and snapshots the build counter at the first row
/// read, so the phase boundary ---- shape capture and compilation strictly before first row
/// read, zero metadata reads inside the typed read window ---- is directly observable.
/// </summary>
[Collection("Query plan cache")]
public sealed class Sqlite558RawContractTests : IDisposable
{
    [System.ComponentModel.DataAnnotations.Schema.Table("b558raw_row")]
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
            tape.Add("meta:dtname");
            return inner.GetDataTypeName(i);
        }
        public override DateTime GetDateTime(int i) => inner.GetDateTime(i);
        public override decimal GetDecimal(int i) => inner.GetDecimal(i);
        public override double GetDouble(int i) => inner.GetDouble(i);
        public override Type GetFieldType(int i)
        {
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

    private sealed class TapeCommand(SqliteConnection owner, List<string> tape) : SqliteCommand(null, owner)
    {
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
            => new TapeReader((DbDataReader)base.ExecuteDbDataReader(behavior), tape);
    }

    private sealed class TapeConnection(string connectionString, List<string> tape) : SqliteConnection(connectionString)
    {
        protected override DbCommand CreateDbCommand() => new TapeCommand(this, tape);
    }

    private readonly string _path;
    private readonly List<string> _tape = [];
    private readonly TapeConnection _connection;
    private readonly SqliteDataContext _context;

    public Sqlite558RawContractTests()
    {
        _path = Path.Combine(Path.GetTempPath(), $"nextorm-558raw-{Guid.NewGuid():N}.db");
        _connection = new TapeConnection($"Data Source={_path};Pooling=False", _tape);
        _connection.Open();
        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText =
                "create table b558raw_row (id integer primary key, value integer, name text, big integer); " +
                "insert into b558raw_row (id, value, name, big) values " +
                "(1, 10, 'a', 10000000000), (2, 20, null, 20000000000), (3, 30, 'c', null), " +
                "(4, 40, 'd', 40000000000), (5, 50, 'e', 50000000000); " +
                "create table b558raw_iso (id integer primary key, foo_bar text); " +
                "insert into b558raw_iso (id, foo_bar) values (1, 'snake'), (2, 'case');";
            setup.ExecuteNonQuery();
        }

        _context = new SqliteDataContext(_connection, new DataContextBuilder());
        MapperCache.Clear();
        RawMapperFactoryClear();
        _tape.Clear();
    }

    private static void RawMapperFactoryClear()
    {
        // The raw mapper cache lives in MapperCache (raw section); clearing it forces miss cells.
        MapperCache.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
        File.Delete(_path);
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

        using var result = _context.ExecuteRaw("select value from b558raw_row order by id");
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

        _tape.Clear();
        var builds1 = BuildsNow();
        using var result2 = _context.ExecuteRaw("select value from b558raw_row order by id");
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

        using var result = _context.ExecuteRaw("select id, name from b558raw_row order by id");
        TapeCount("meta:name").Should().Be(2, "both column names are captured at opening");
        (BuildsNow() - builds0).Should().Be(0);

        var mark = _tape.Count;
        var rows = result.Read<RawConvEntity>();
        rows.Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
        TapeCount("meta:name", mark).Should().Be(0, "entity preparation binds from the captured shape, not the live reader");
        (BuildsNow() - builds0).Should().Be(1, "the entity program compiled before the first row read");
        CountingOffsetConverter.Calls.Should().Be(5, "the consumer receives the delegate's converted output per row");

        _tape.Clear();
        var builds1 = BuildsNow();
        using var result2 = _context.ExecuteRaw("select id, name from b558raw_row order by id");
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

        using var result = _context.ExecuteRaw("select value from b558raw_row order by id");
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

        using var result = _context.ExecuteRaw("select value from b558raw_row order by id");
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
            "select value from b558raw_row order by id; select id, name from b558raw_row order by id");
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

        using (var bypassed = _context.ExecuteRaw("select value from b558raw_row order by id"))
        {
            bypassed.BypassRawMapperCache = true;
            bypassed.Read<int>().Should().Equal(10, 20, 30, 40, 50);
            (BuildsNow() - builds0).Should().Be(1, "the bypassed read still prepares (and counts) its program before reading");
        }

        // Not published: the next ordinary read of the same shape is still a miss.
        var builds1 = BuildsNow();
        using (var normal = _context.ExecuteRaw("select value from b558raw_row order by id"))
        {
            normal.Read<int>().Should().Equal(10, 20, 30, 40, 50);
            (BuildsNow() - builds1).Should().Be(1, "the bypassed preparation did not publish to the cache");
        }

        // Not read from cache: with the program now cached, a bypassed read rebuilds anyway.
        var builds2 = BuildsNow();
        using (var bypassed2 = _context.ExecuteRaw("select value from b558raw_row order by id"))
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

        using var result = _context.ExecuteRaw("select id, name from b558raw_row order by id");
        result.BypassRawMapperCache = true;
        var rows = result.Read<RawConvEntity>();
        rows.Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
        CountingOffsetConverter.Calls.Should().Be(5);
        (BuildsNow() - builds0).Should().Be(1);
    }

    // Round 6: U-state (cache bypass) for the LA/CS/CA consumers separately. Each consumer
    // section clears the cache, bypass-builds exactly once, and the following ordinary
    // sync read builds again (nothing was published by the bypassed preparation).
    [Fact]
    public async Task Entity_UncachedBypass_LazyAndCursorConsumers()
    {
        // LA bypass.
        MapperCache.Clear();
        CountingOffsetConverter.Calls = 0;
        var builds0 = BuildsNow();
        await using (var result = _context.ExecuteRaw("select id, name from b558raw_row order by id"))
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
        using (var ordinary = _context.ExecuteRaw("select id, name from b558raw_row order by id"))
            ordinary.Read<RawConvEntity>().Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
        (BuildsNow() - builds1).Should().Be(1, "lazy bypass did not publish its program");

        // CS bypass.
        MapperCache.Clear();
        CountingOffsetConverter.Calls = 0;
        var builds2 = BuildsNow();
        using (var result = _context.ExecuteRaw("select id, name from b558raw_row order by id"))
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
        using (var ordinary = _context.ExecuteRaw("select id, name from b558raw_row order by id"))
            ordinary.Read<RawConvEntity>().Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
        (BuildsNow() - builds3).Should().Be(1, "cursor bypass did not publish its program");

        // CA bypass.
        MapperCache.Clear();
        CountingOffsetConverter.Calls = 0;
        var builds4 = BuildsNow();
        using (var result = _context.ExecuteRaw("select id, name from b558raw_row order by id"))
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
        using (var ordinary = _context.ExecuteRaw("select id, name from b558raw_row order by id"))
            ordinary.Read<RawConvEntity>().Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
        (BuildsNow() - builds5).Should().Be(1, "async cursor bypass did not publish its program");
    }

    // Round 1: entity lazy (LA) and cursor sync/async (CS/CA) with the same phase tape.
    [Fact]
    public async Task Entity_LazyAndCursor_PhaseTape()
    {
        MapperCache.Clear();
        _tape.Clear();
        CountingOffsetConverter.Calls = 0;
        var builds0 = BuildsNow();

        using (var result = _context.ExecuteRaw("select id, name from b558raw_row order by id"))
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
        using (var result = _context.ExecuteRaw("select id, name from b558raw_row order by id"))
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
        using (var result = _context.ExecuteRaw("select id, name from b558raw_row order by id"))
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
            "select value from b558raw_row order by id; select id, name from b558raw_row order by id"))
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
            "select value from b558raw_row order by id; select id, name from b558raw_row order by id"))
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

        using (var first = _context.ExecuteRaw("select id, name from b558raw_row order by id"))
            first.Read<RawConvEntity>().Select(r => r.Id).Should().Equal(1001, 1002, 1003, 1004, 1005);
        (BuildsNow() - builds0).Should().Be(1);

        var builds1 = BuildsNow();
        using (var reversed = _context.ExecuteRaw("select name, id from b558raw_row order by id"))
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
        var snakeContext = new SqliteDataContext(_connection,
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

    // Round 2: scalar cursor async (CA) as its own cell (not inferred from entity CA).
    [Fact]
    public async Task Scalar_CursorAsync_PhaseTape()
    {
        MapperCache.Clear();
        _tape.Clear();
        var builds0 = BuildsNow();

        using var result = _context.ExecuteRaw("select value from b558raw_row order by id");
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

    [Fact]
    public void EmptyAndNull_ScalarForms()
    {
        MapperCache.Clear();
        _tape.Clear();

        using (var empty = _context.ExecuteRaw("select value from b558raw_row where id > 99"))
        {
            TapeCount("meta:name").Should().Be(1);
            empty.Read<int>().Should().BeEmpty();
        }

        _tape.Clear();
        using var nullResult = _context.ExecuteRaw("select name from b558raw_row where id = 2");
        var rows = nullResult.Read<string?>();
        rows.Should().ContainSingle().Which.Should().BeNull();
    }
}
