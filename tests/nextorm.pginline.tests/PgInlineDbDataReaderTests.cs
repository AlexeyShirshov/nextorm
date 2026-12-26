using FluentAssertions;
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
