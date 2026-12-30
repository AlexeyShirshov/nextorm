using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

/// <summary>
/// Pins the ADO.NET reader the PgInline context executes through, without an engine: a buffered
/// <c>PgResult</c> built by hand (text cells plus field metadata) is read through the typed
/// accessors, ordinal lookup, <c>GetValue</c> boxing and SQL NULL rules the Nextorm materialisers
/// rely on. Live round-trips through a real engine live in the integration suite.
/// </summary>
public class PgInlineDbDataReaderTests
{
    private enum ReaderState { Ready = 7 }

    [Fact]
    public void Read_DynamicText_ShouldUseOidMetadataNotTheTextShape()
    {
        const uint vector = 51001, half = 51002, sparse = 51003, state = 51004;
        var result = new global::PgInline.PgResult(["v", "h", "s", "e", "text"],
            [["[1,2]", "[3,4]", "{1:2}/2", "Ready", "Ready"], ["[5,6]", "[3,4]", "{1:2}/2", "7", "7"]])
        {
            Fields = [Field("v", vector), Field("h", half), Field("s", sparse), Field("e", state), Field("text", 25)],
        };
        var lookups = new List<uint>();
        using var reader = new PgInlineDbDataReader(result, connection: null, closeConnectionOnDispose: false, oid =>
        {
            lookups.Add(oid);
            var name = oid switch { vector => "vector", half => "halfvec", sparse => "sparsevec", state => "s4_state", _ => "text" };
            var kind = oid == state ? global::PgInline.PgTypeKind.Enum : global::PgInline.PgTypeKind.Base;
            return new global::PgInline.PgTypeInfo(oid, "public", name, kind, 0, 0, 0, ',', 0, 0, 0, 0);
        });
        reader.GetFieldType(0).Should().Be(typeof(PgVector));
        reader.GetFieldType(3).Should().Be(typeof(string));
        reader.Read().Should().BeTrue();
        reader.GetFieldValue<PgVector>(0).ToString().Should().Be("[1,2]");
        reader.GetFieldValue<PgHalfVector>(1).ToString().Should().Be("[3,4]");
        reader.GetFieldValue<PgSparseVector>(2).ToString().Should().Be("{1:2}/2");
        reader.GetFieldValue<ReaderState>(3).Should().Be(ReaderState.Ready);
        FluentActions.Invoking(() => reader.GetFieldValue<ReaderState>(4)).Should().Throw<InvalidCastException>();
        reader.Read().Should().BeTrue();
        reader.GetFieldValue<PgVector>(0).ToString().Should().Be("[5,6]");
        reader.GetFieldValue<ReaderState?>(3).Should().Be(ReaderState.Ready);
        lookups.Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EmbeddedReader_ShouldUseSessionOidsForVectorAndEnum(bool enlisted)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-s4-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName).CreateDataSession();
            context.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
            context.Engine.Execute("create extension vector");
            using var connection = new PgInlineDbConnection(context.Executor);
            connection.Open();
            using var transaction = enlisted ? connection.BeginTransaction() : null;
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "create type s4_state as enum ('Ready', '7')";
            command.ExecuteNonQuery();
            command.CommandText = """
                select pg_typeof(null::s4_state)::oid::bigint, '[1,2]'::vector, '[3,4]'::halfvec,
                       '{1:2}/2'::sparsevec, B'101', B'110'::varbit, 'Ready'::s4_state, '7'::s4_state
                """;
            using var reader = command.ExecuteReader();
            reader.Read().Should().BeTrue();
            var type = context.Engine.GetTypeInfo((uint)reader.GetInt64(0));
            type.Name.Should().Be("s4_state");
            type.Kind.Should().Be(global::PgInline.PgTypeKind.Enum);
            reader.GetValue(1).Should().BeOfType<PgVector>().Which.ToString().Should().Be("[1,2]");
            reader.GetFieldValue<PgHalfVector>(2).ToString().Should().Be("[3,4]");
            reader.GetFieldValue<PgSparseVector>(3).ToString().Should().Be("{1:2}/2");
            reader.GetFieldValue<PgBit>(4).ToString().Should().Be("101");
            reader.GetFieldValue<PgBit>(5).ToString().Should().Be("110");
            reader.GetString(6).Should().Be("Ready");
            reader.GetFieldValue<ReaderState>(6).Should().Be(ReaderState.Ready);
            new EnumToStringConverter<ReaderState>().ConvertFromProvider(reader.GetString(6)).Should().Be(ReaderState.Ready);
            reader.GetString(7).Should().Be("7");
            reader.GetFieldValue<ReaderState?>(7).Should().Be(ReaderState.Ready);
            reader.Close();

            command.CommandText = "select '[5,6]'::vector";
            command.ExecuteScalar().Should().BeOfType<PgVector>().Which.ToString().Should().Be("[5,6]");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(1560u)]
    [InlineData(1562u)]
    public void Read_Bit_ShouldReturnTypedValue(uint oid)
    {
        var result = new global::PgInline.PgResult(["bits"], [["10110"]])
        {
            Fields = [Field("bits", oid)],
        };
        using var reader = new PgInlineDbDataReader(result, connection: null, closeConnectionOnDispose: false);
        reader.Read().Should().BeTrue();
        reader.GetFieldValue<PgBit>(0).ToString().Should().Be("10110");
        reader.GetValue(0).Should().BeOfType<PgBit>().Which.ToString().Should().Be("10110");
    }

    private static PgInlineDbDataReader CreateReader()
    {
        var result = new global::PgInline.PgResult(
            ["id", "name", "price", "active", "note"],
            [
                ["42", "alpha", "12.5", "t", null!],
                ["43", "beta", "7.25", "f", "x"],
            ])
        {
            Fields =
            [
                Field("id", 23),
                Field("name", 25),
                Field("price", 1700),
                Field("active", 16),
                Field("note", 1043),
            ],
        };
        return new PgInlineDbDataReader(result, connection: null, closeConnectionOnDispose: false);
    }

    private static global::PgInline.PgField Field(string name, uint typeOid)
        => new(name, typeOid, TableOid: 0, AttributeNumber: 0, TypeSize: -1, TypeModifier: -1, global::PgInline.PgFormat.Text);

    private static PgInlineDbDataReader CreateIntervalReader(string? text)
    {
        var result = new global::PgInline.PgResult(["duration"], [[text!]])
        {
            Fields = [Field("duration", 1186)],
        };
        return new PgInlineDbDataReader(result, connection: null, closeConnectionOnDispose: false);
    }

    [Theory]
    [InlineData("-1 day -02:03:04.123456", -937841234560L)]
    [InlineData("-1 2:03:04.123456", -937841234560L)]
    [InlineData("@ 1 day 2 hours 3 mins 4.123456 secs ago", -937841234560L)]
    [InlineData("P-1DT-2H-3M-4.123456S", -937841234560L)]
    [InlineData("-1 day +02:03:04.123456", -790158765440L)]
    [InlineData("+0-0 -1 +2:03:04.123456", -790158765440L)]
    [InlineData("27:00:00", 972000000000L)]
    [InlineData("00:00:00", 0L)]
    [InlineData("@ 0", 0L)]
    [InlineData("PT0S", 0L)]
    public void Read_Interval_ShouldReturnFixedDuration(string text, long ticks)
    {
        using var reader = CreateIntervalReader(text);
        reader.Read().Should().BeTrue();
        reader.GetFieldType(0).Should().Be(typeof(TimeSpan));
        reader.GetValue(0).Should().BeOfType<TimeSpan>().Which.Ticks.Should().Be(ticks);
        reader.GetFieldValue<TimeSpan>(0).Ticks.Should().Be(ticks);
    }

    [Theory]
    [InlineData("not an interval")]
    [InlineData("1 mon")]
    [InlineData("P1M")]
    [InlineData("1-2")]
    [InlineData("@ 1 mon")]
    [InlineData("20000000 days")]
    public void Read_IntervalWithoutRepresentableDuration_ShouldThrow(string text)
    {
        using var reader = CreateIntervalReader(text);
        reader.Read().Should().BeTrue();
        FluentActions.Invoking(() => reader.GetFieldValue<TimeSpan>(0)).Should().Throw<Exception>()
            .Which.Should().Match<Exception>(e => e is FormatException || e is OverflowException);
    }

    [Fact]
    public void Read_IntervalSqlNull_ShouldThrowForNonNullableTarget()
    {
        using var reader = CreateIntervalReader(null);
        reader.Read().Should().BeTrue();
        reader.IsDBNull(0).Should().BeTrue();
        reader.GetValue(0).Should().Be(DBNull.Value);
        FluentActions.Invoking(() => reader.GetFieldValue<TimeSpan>(0)).Should().Throw<InvalidCastException>();
    }

    [Fact]
    public void Read_TypedAccessors_ShouldReturnBufferedValuesPerRow()
    {
        using var reader = CreateReader();

        reader.Read().Should().BeTrue();
        reader.GetInt32(0).Should().Be(42);
        reader.GetString(1).Should().Be("alpha");
        reader.GetDecimal(2).Should().Be(12.5m);
        reader.GetBoolean(3).Should().BeTrue();

        reader.Read().Should().BeTrue();
        reader.GetInt32(0).Should().Be(43);
        reader.GetString(1).Should().Be("beta");
        reader.GetBoolean(3).Should().BeFalse();

        reader.Read().Should().BeFalse();
    }

    [Fact]
    public void Read_SqlNull_ShouldReportDbNullAndBoxDbNullValue()
    {
        using var reader = CreateReader();

        reader.Read().Should().BeTrue();
        reader.IsDBNull(4).Should().BeTrue();
        reader.GetValue(4).Should().Be(DBNull.Value);

        reader.Read().Should().BeTrue();
        reader.IsDBNull(4).Should().BeFalse();
        reader.GetValue(4).Should().Be("x");
    }

    [Fact]
    public void Metadata_ShouldExposeFieldNamesTypesAndBoxedValues()
    {
        using var reader = CreateReader();

        reader.FieldCount.Should().Be(5);
        reader.HasRows.Should().BeTrue();
        reader.RecordsAffected.Should().Be(-1);
        reader.GetName(1).Should().Be("name");
        reader.GetOrdinal("NAME").Should().Be(1);
        reader.GetFieldType(0).Should().Be(typeof(int));
        reader.GetFieldType(2).Should().Be(typeof(decimal));
        reader.GetDataTypeName(0).Should().Be("int4");
        reader.GetDataTypeName(3).Should().Be("bool");

        reader.Read().Should().BeTrue();
        reader.GetValue(0).Should().Be(42);
        reader.GetValue(0).Should().BeOfType<int>();
        reader[1].Should().Be("alpha");
        reader["price"].Should().Be(12.5m);
    }

    [Fact]
    public void GetValue_ArrayColumn_ShouldParsePostgreSqlArrayText()
    {
        var result = new global::PgInline.PgResult(
            ["scores", "tags"],
            [
                ["{7,8,-5}", "{\"a,b\",plain}"],
                ["{}", "{}"],
            ])
        {
            Fields =
            [
                Field("scores", 1007),
                Field("tags", 1009),
            ],
        };
        using var reader = new PgInlineDbDataReader(result, connection: null, closeConnectionOnDispose: false);

        reader.Read().Should().BeTrue();
        reader.GetValue(0).Should().BeEquivalentTo(new[] { 7, 8, -5 });
        reader.GetValue(1).Should().BeEquivalentTo(new[] { "a,b", "plain" });

        reader.Read().Should().BeTrue();
        reader.GetValue(0).Should().BeEquivalentTo(Array.Empty<int>());
    }

    [Fact]
    public void GetFieldValue_NullableArray_ShouldPreserveNullPositions()
    {
        using var reader = CreateArrayReader(1007, "{0,NULL,-7}");
        reader.Read().Should().BeTrue();
        reader.GetFieldValue<int?[]>(0).Should().Equal(new int?[] { 0, null, -7 });
    }

    [Fact]
    public void GetValue_BoundedArray_ShouldRetainPgDimensionsAndNulls()
    {
        using var reader = CreateArrayReader(1016, "[-2:-2][0:1]={{4294967296,NULL}}");
        reader.Read().Should().BeTrue();
        var array = reader.GetValue(0).Should().BeOfType<global::PgInline.PgArray<long>>().Which;
        array.Dimensions.Should().Equal(new global::PgInline.PgArrayDimension(1, -2), new global::PgInline.PgArrayDimension(2, 0));
        array.GetValue(-2, 0).Value.Should().Be(4294967296);
        array.GetValue(-2, 1).HasValue.Should().BeFalse();
        FluentActions.Invoking(() => reader.GetFieldValue<long[,]>(0)).Should().Throw<InvalidCastException>().WithMessage("*bound*");
    }

    [Fact]
    public void GetFieldValue_SqlNull_ShouldRejectNonNullableValueType()
    {
        using var reader = CreateArrayReader(1007, null);
        reader.Read().Should().BeTrue();
        reader.IsDBNull(0).Should().BeTrue();
        FluentActions.Invoking(() => reader.GetFieldValue<int>(0)).Should().Throw<InvalidCastException>();
    }

    [Theory]
    [InlineData(1115u, "{\"2024-06-01 12:34:56.123456\",NULL}", DateTimeKind.Unspecified, 12)]
    [InlineData(1185u, "{\"2024-06-01 12:34:56.123456+02\",NULL}", DateTimeKind.Utc, 10)]
    public void GetFieldValue_TimestampArrays_ShouldPreserveKindAndNull(
        uint oid, string cell, DateTimeKind kind, int hour)
    {
        using var reader = CreateArrayReader(oid, cell);
        reader.Read().Should().BeTrue();
        var values = reader.GetFieldValue<DateTime?[]>(0);
        values.Should().HaveCount(2);
        values[0].Should().Be(new DateTime(2024, 6, 1, hour, 34, 56, kind).AddTicks(1234560));
        values[0]!.Value.Kind.Should().Be(kind);
        values[1].Should().BeNull();
    }

    [Fact]
    public void GetValue_NumericArray_ShouldReturnDecimalValues() => CheckArray(1231, "{1.25,-2.5}", 1.25m, -2.5m);

    [Fact]
    public void GetValue_ByteaArray_ShouldDecodeEscapedHexAndPreserveNull() =>
        CheckArray<byte[]?>(1001, """{"\\x00ff",NULL,"\\x"}""", [0, 255], null, []);

    [Fact]
    public void GetValue_ByteaArray_ShouldDecodeEscapeOutput() =>
        CheckArray<byte[]>(1001, """{"\\000A\\\\\\377"}""", [0, 65, 92, 255]);

    [Fact]
    public void GetValue_TimeArray_ShouldReturnTimeOnlyValues() =>
        CheckArray(1183, "{08:09:10.123456,00:00:00}", new TimeOnly(8, 9, 10).Add(TimeSpan.FromTicks(1234560)), TimeOnly.MinValue);

    [Fact]
    public void GetValue_OidArray_ShouldReturnUnsignedValues() => CheckArray(1028, "{0,4294967295}", 0u, uint.MaxValue);

    [Fact]
    public void GetValue_TimeTzArray_ShouldPreserveTimeAndOffset() =>
        CheckArray(1270, "{08:09:10+05:30,12:34:56-04}",
            new DateTimeOffset(1, 1, 2, 8, 9, 10, TimeSpan.FromMinutes(330)),
            new DateTimeOffset(1, 1, 2, 12, 34, 56, TimeSpan.FromHours(-4)));

    [Fact]
    public void GetValue_MoneyArray_ShouldParseGroupedAndNegativeAmounts() =>
        CheckArray(791, """{"$1,234.50",-$0.25}""", 1234.50m, -0.25m);

    [Fact]
    public void EmbeddedReader_ShouldMaterializeArrayColumnsWithTheirNativeOids()
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-reader-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName).CreateDataSession();
            context.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
            var result = context.Engine.Query("""
                select array[1.25::numeric, null, -2.5] as n,
                       array[decode('00ff', 'hex'), null, decode('', 'hex')] as b,
                       array[time '08:09:10.123456'] as t,
                       array['4294967295'::oid] as o,
                       array[timetz '08:09:10+05:30'] as z,
                       array[1234.50::money, (-0.25)::money] as m,
                       array[timestamp '2024-06-01 12:34:56', null] as ts,
                       array[timestamptz '2024-06-01 12:34:56+02', null] as tz,
                       null::int[] as absent
                """);
            result.Fields.Select(field => field.TypeOid).Should()
                .Equal(1231u, 1001u, 1183u, 1028u, 1270u, 791u, 1115u, 1185u, 1007u);
            using var reader = new PgInlineDbDataReader(result, connection: null, closeConnectionOnDispose: false);
            reader.Read().Should().BeTrue();
            reader.GetFieldValue<decimal?[]>(0).Should().Equal(1.25m, null, -2.5m);
            var bytes = reader.GetFieldValue<byte[]?[]>(1);
            bytes.Should().HaveCount(3);
            bytes[0].Should().Equal(0, 255);
            bytes[1].Should().BeNull();
            bytes[2].Should().BeEmpty();
            reader.GetFieldValue<TimeOnly[]>(2).Should().Equal(new TimeOnly(8, 9, 10).Add(TimeSpan.FromTicks(1234560)));
            reader.GetFieldValue<uint[]>(3).Should().Equal(uint.MaxValue);
            var time = reader.GetFieldValue<DateTimeOffset[]>(4).Should().ContainSingle().Which;
            time.TimeOfDay.Should().Be(new TimeSpan(8, 9, 10));
            time.Offset.Should().Be(TimeSpan.FromMinutes(330));
            reader.GetFieldType(5).Should().Be(typeof(decimal[]));
            reader.GetValue(5).Should().BeOfType<decimal[]>().Which.Should().Equal(1234.50m, -0.25m);
            reader.GetFieldValue<decimal[]>(5).Should().Equal(1234.50m, -0.25m);
            var timestamp = reader.GetFieldValue<DateTime?[]>(6);
            timestamp.Should().Equal(new DateTime(2024, 6, 1, 12, 34, 56), null);
            timestamp[0]!.Value.Kind.Should().Be(DateTimeKind.Unspecified);
            var zoned = reader.GetFieldValue<DateTime?[]>(7);
            zoned.Should().Equal(new DateTime(2024, 6, 1, 10, 34, 56, DateTimeKind.Utc), null);
            zoned[0]!.Value.Kind.Should().Be(DateTimeKind.Utc);
            FluentActions.Invoking(() => reader.GetFieldValue<int[]>(8)).Should().Throw<InvalidCastException>();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static PgInlineDbDataReader CreateArrayReader(uint oid, string? cell)
    {
        var result = new global::PgInline.PgResult(["value"], [[cell!]])
        {
            Fields = [Field("value", oid)],
        };
        return new PgInlineDbDataReader(result, connection: null, closeConnectionOnDispose: false);
    }

    private static void CheckArray<T>(uint oid, string cell, params T[] expected)
    {
        using var reader = CreateArrayReader(oid, cell);
        reader.GetFieldType(0).Should().Be(typeof(T[]));
        reader.Read().Should().BeTrue();
        reader.GetValue(0).Should().BeOfType<T[]>().Which.Should()
            .BeEquivalentTo(expected, options => options.WithStrictOrdering());
        reader.GetFieldValue<T[]>(0).Should().BeEquivalentTo(expected, options => options.WithStrictOrdering());
    }

    [Fact]
    public void TypedAccessBeforeRead_ShouldThrowByName()
    {
        using var reader = CreateReader();

        var act = () => reader.GetInt32(0);

        act.Should().Throw<InvalidOperationException>().WithMessage("*No current row*");
    }

    [Fact]
    public void GetOrdinal_UnknownName_ShouldThrowByName()
    {
        using var reader = CreateReader();

        var act = () => reader.GetOrdinal("missing");

        act.Should().Throw<IndexOutOfRangeException>().WithMessage("*missing*");
    }
}

/// <summary>
/// Pins the command parameter collection behind the PgInline ADO.NET facade: binding-order storage
/// with case-insensitive name lookup, which the positional translator consumes by name.
/// </summary>
public class PgInlineDbParameterCollectionTests
{
    [Fact]
    public void Add_IndexerAndIndexOf_ShouldBindByNameIgnoringCase()
    {
        var parameters = new PgInlineDbParameterCollection();
        parameters.Add(new PgInlineDbParameter("p0", 42));
        parameters.Add(new PgInlineDbParameter("p1", "alpha"));

        parameters.Count.Should().Be(2);
        parameters.IndexOf("P1").Should().Be(1);
        parameters["p0"].Value.Should().Be(42);
        parameters.Contains("P0").Should().BeTrue();
        parameters.Contains("missing").Should().BeFalse();
    }
}
