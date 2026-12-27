using System.Collections;
using System.Data;
using System.Data.Common;
using System.Linq.Expressions;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.ClickHouse.Tests;

/// <summary>
/// Regression coverage for the ClickHouse approximate vector-distance materialization (#631 cycle 2,
/// defect 631-ANN-FLOAT32-MATERIALIZATION): the bare <c>cosineDistance</c>/<c>L2Distance</c> forms
/// return <c>Float32</c>, while the shared distance projection is <c>double?</c>. The mapping must
/// widen the Float32 driver value to double on the reader side (keeping the bare, index-eligible
/// SQL), pass Float64 through, and preserve the nullable semantics. The fake reader refuses
/// <c>GetDouble</c>/<c>GetFieldValue&lt;double&gt;</c> for a Float32 value exactly as the
/// ClickHouse driver does, so the pre-fix typed-getter path fails here.
/// </summary>
public sealed class ClickHouseVectorFloat32MaterializationTests
{
    private static readonly ParameterExpression Record = Expression.Parameter(typeof(IDataRecord), "record");

    [Fact]
    public void NullableDoubleProjection_Float32Value_ShouldWidenToDouble()
    {
        var result = InvokeNullableDouble(0.2f);

        result.Should().Be((double)0.2f, "the Float32 approximate distance widens exactly to the double? contract");
    }

    [Fact]
    public void DoubleProjection_Float32Value_ShouldWidenToDouble()
    {
        var result = InvokeDouble(0.2f);

        result.Should().Be((double)0.2f, "the Float32 approximate distance widens exactly to the double contract");
    }

    [Fact]
    public void NullableDoubleProjection_Float64Value_ShouldPassThrough()
    {
        var result = InvokeNullableDouble(0.2d);

        result.Should().Be(0.2d, "the Float64 exact-form distance is unchanged");
    }

    [Fact]
    public void NullableDoubleProjection_SqlNull_ShouldMaterializeNull()
    {
        var result = InvokeNullableDouble(DBNull.Value);

        result.Should().BeNull("nullable distance semantics are preserved");
    }

    [Fact]
    public void DoubleProjection_NonNumericValue_ShouldRefuseInvalidCast()
    {
        var act = () => InvokeDouble("not-a-number");

        act.Should().ThrowExactly<InvalidCastException>()
            .WithMessage("*Cannot materialize a ClickHouse value of type 'String' as Double.*");
    }

    private static double? InvokeNullableDouble(object? value)
    {
        var column = new SelectExpression(typeof(double?)) { Index = 0, PropertyName = "__distance" };
        var body = ClickHouseTestContext.CreateClickHouse().MapColumnExpression(column, Record);
        body.Type.Should().Be(typeof(double?));

        return Expression.Lambda<Func<IDataRecord, double?>>(body, Record)
            .Compile()(new SingleColumnReader(value));
    }

    private static double InvokeDouble(object? value)
    {
        var column = new SelectExpression(typeof(double)) { Index = 0, PropertyName = "__distance" };
        var body = ClickHouseTestContext.CreateClickHouse().MapColumnExpression(column, Record);
        body.Type.Should().Be(typeof(double));

        return Expression.Lambda<Func<IDataRecord, double>>(body, Record)
            .Compile()(new SingleColumnReader(value));
    }

    /// <summary>
    /// A one-column reader mirroring the ClickHouse driver contract for a Float32 slot: the boxed
    /// value is a <see cref="float"/>, and the typed double accessors refuse it with
    /// <see cref="InvalidCastException"/> (the live RED shape).
    /// </summary>
    private sealed class SingleColumnReader(object? value) : DbDataReader
    {
        public override int FieldCount => 1;

        public override bool HasRows => true;

        public override bool IsClosed => false;

        public override int RecordsAffected => -1;

        public override int Depth => 0;

        public override int VisibleFieldCount => 1;

        public override object this[int ordinal] => value!;

        public override object this[string name] => throw new NotSupportedException();

        public override object GetValue(int ordinal) => value!;

        public override bool IsDBNull(int ordinal) => value is null or DBNull;

        public override Type GetFieldType(int ordinal) => value?.GetType() ?? typeof(object);

        public override string GetDataTypeName(int ordinal) => GetFieldType(ordinal).Name;

        public override string GetName(int ordinal) => "__distance";

        public override int GetOrdinal(string name) => 0;

        public override bool Read() => throw new NotSupportedException();

        public override bool NextResult() => throw new NotSupportedException();

        public override IEnumerator GetEnumerator() => throw new NotSupportedException();

        public override int GetValues(object[] values) => throw new NotSupportedException();

        public override T GetFieldValue<T>(int ordinal)
            => value is T typed ? typed : throw new InvalidCastException($"GetFieldValue<{typeof(T).Name}> called for {value?.GetType().Name ?? "null"}.");

        public override bool GetBoolean(int ordinal) => Require<bool>(ordinal);

        public override byte GetByte(int ordinal) => Require<byte>(ordinal);

        public override short GetInt16(int ordinal) => Require<short>(ordinal);

        public override int GetInt32(int ordinal) => Require<int>(ordinal);

        public override long GetInt64(int ordinal) => Require<long>(ordinal);

        public override float GetFloat(int ordinal) => Require<float>(ordinal);

        public override double GetDouble(int ordinal) => Require<double>(ordinal);

        public override decimal GetDecimal(int ordinal) => Require<decimal>(ordinal);

        public override string GetString(int ordinal) => Require<string>(ordinal);

        public override Guid GetGuid(int ordinal) => Require<Guid>(ordinal);

        public override DateTime GetDateTime(int ordinal) => Require<DateTime>(ordinal);

        public override char GetChar(int ordinal) => Require<char>(ordinal);

        public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) => throw new NotSupportedException();

        public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length) => throw new NotSupportedException();

        private T Require<T>(int ordinal)
        {
            if (ordinal != 0)
                throw new IndexOutOfRangeException();

            if (value is not T typed)
                throw new InvalidCastException($"Get{typeof(T).Name} called for {value?.GetType().Name ?? "null"}.");

            return typed;
        }
    }
}
