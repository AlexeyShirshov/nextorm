using System.Collections;
using System.Data.Common;
using System.Linq.Expressions;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Postgres.Tests;

/// <summary>
/// DB-free coverage of the single-range null wrappers in
/// <see cref="PostgresDataContext.MapColumnExpression"/> (S07): a SQL NULL must become
/// <see langword="null"/> for a nullable <see cref="Range{T}"/> target and
/// <see langword="default"/> for a <c>DefaultOnNull</c> target, in both cases without
/// reading a range value from the reader. Present-value reads are covered live by the
/// integration suite and the published Native AOT probe.
/// </summary>
public class RangeMaterializationTests
{
    private static readonly ParameterExpression Record = Expression.Parameter(typeof(System.Data.IDataRecord), "record");

    [Fact]
    public void NullableRangeOnSqlNull_ReturnsNullWithoutReadingValue()
    {
        var reader = new NullRangeReader();
        var value = Invoke(Map(typeof(Range<int>?)), reader);
        value.Should().BeNull();
        reader.RangeReads.Should().Be(0, "SQL NULL must not be read as a range value");
    }

    [Fact]
    public void DefaultOnNullRangeOnSqlNull_ReturnsDefaultWithoutReadingValue()
    {
        var reader = new NullRangeReader();
        var value = Invoke(Map(typeof(Range<int>), defaultOnNull: true), reader);
        value.Should().Be(default(Range<int>));
        reader.RangeReads.Should().Be(0, "SQL NULL must not be read as a range value");
    }

    private static Expression Map(Type dest, bool defaultOnNull = false)
    {
        var column = new SelectExpression(dest)
        {
            Index = 0,
            PropertyName = "V",
        };

        if (defaultOnNull)
        {
            // DefaultOnNull is set internally by the *OrDefault scalar terminals; the property setter is
            // internal to nextorm.core, so drive it from the test via reflection.
            typeof(SelectExpression).GetProperty(nameof(SelectExpression.DefaultOnNull))!.SetValue(column, true);
        }

        return PostgresTestContext.CreatePostgres().MapColumnExpression(column, Record);
    }

    private static object? Invoke(Expression body, System.Data.IDataRecord reader)
        => Expression.Lambda(body, Record).Compile().DynamicInvoke(reader);

    /// <summary>
    /// A one-column reader that always reports SQL NULL and counts any typed range read, so a
    /// wrapper that reads before checking null is visible.
    /// </summary>
    private sealed class NullRangeReader : DbDataReader
    {
        public int RangeReads { get; private set; }

        public override int FieldCount => 1;

        public override bool HasRows => true;

        public override bool IsClosed => false;

        public override int RecordsAffected => -1;

        public override int Depth => 0;

        public override int VisibleFieldCount => 1;

        public override object this[int ordinal] => throw new NotSupportedException();

        public override object this[string name] => throw new NotSupportedException();

        public override string GetDataTypeName(int ordinal) => "int4range";

        public override Type GetFieldType(int ordinal) => typeof(object);

        public override bool IsDBNull(int ordinal) => true;

        public override object GetValue(int ordinal) => DBNull.Value;

        public override T GetFieldValue<T>(int ordinal)
        {
            RangeReads++;
            throw new InvalidOperationException("A SQL NULL range must not be read as a value.");
        }

        public override string GetName(int ordinal) => "V";

        public override int GetOrdinal(string name) => 0;

        public override bool Read() => throw new NotSupportedException();

        public override bool NextResult() => throw new NotSupportedException();

        public override IEnumerator GetEnumerator() => throw new NotSupportedException();

        public override int GetValues(object[] values) => throw new NotSupportedException();

        public override bool GetBoolean(int ordinal) => throw new InvalidOperationException();

        public override byte GetByte(int ordinal) => throw new InvalidOperationException();

        public override short GetInt16(int ordinal) => throw new InvalidOperationException();

        public override int GetInt32(int ordinal) => throw new InvalidOperationException();

        public override long GetInt64(int ordinal) => throw new InvalidOperationException();

        public override float GetFloat(int ordinal) => throw new InvalidOperationException();

        public override double GetDouble(int ordinal) => throw new InvalidOperationException();

        public override decimal GetDecimal(int ordinal) => throw new InvalidOperationException();

        public override string GetString(int ordinal) => throw new InvalidOperationException();

        public override Guid GetGuid(int ordinal) => throw new InvalidOperationException();

        public override DateTime GetDateTime(int ordinal) => throw new InvalidOperationException();

        public override char GetChar(int ordinal) => throw new InvalidOperationException();

        public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length)
            => throw new NotSupportedException();

        public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length)
            => throw new NotSupportedException();
    }
}
