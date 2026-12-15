using System.Text.Json;
using FluentAssertions;
using NextORM.Core;
using Xunit;

namespace NextORM.Postgres.NativeDialect.Tests;

public sealed class DriverFreePostgresDialectTests
{
    [Fact]
    public void SharedDialectCompilesAndLoadsWithoutNpgsql()
    {
        var assembly = typeof(PostgresDialect).Assembly;
        assembly.GetName().Name.Should().Be("nextorm.postgres.native.dialect.tests");
        typeof(PostgresDialect).IsPublic.Should().BeFalse();
        assembly.GetReferencedAssemblies().Select(name => name.Name)
            .Should().NotContain(name => name == "Npgsql" || name == "nextorm.postgres");

        using var deps = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, assembly.GetName().Name + ".deps.json")));
        deps.RootElement.GetProperty("libraries").EnumerateObject()
            .Select(library => library.Name.Split('/')[0])
            .Should().NotContain(name => name.Equals("Npgsql", StringComparison.OrdinalIgnoreCase)
                || name.Equals("nextorm.postgres", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void SharedSqlRenderingRetainsPostgreSqlSyntax()
    {
        var dialect = new PostgresDialect(new Version(17, 5));

        dialect.MakeParam("norm_p0").Should().Be("@norm_p0");
        dialect.ConcatStringOperator.Should().Be("||");
        dialect.QuoteIdentifier("a\"b").Should().Be("\"a\"\"b\"");
        dialect.MakeAggregate("stdev").Should().Be("stddev");
        dialect.MakeAggregate("varp").Should().Be("var_pop");
        dialect.MakeBool(true).Should().Be("true");
        dialect.MakeCoalesce("a", "b").Should().Be("coalesce(a, b)");
        dialect.MakeDurationType(DurationUnit.Seconds, 3).Should().Be("interval(3)");
        dialect.SupportsReturning.Should().BeTrue();
        dialect.SupportsOnConflict.Should().BeTrue();
        dialect.SupportsSavepoints.Should().BeTrue();
        dialect.DistinctOn!.Render(["a", "b"]).Should().Be("distinct on (a, b) ");
    }

    [Theory]
    [InlineData(typeof(Range<int>), "int4range")]
    [InlineData(typeof(Range<long>), "int8range")]
    [InlineData(typeof(Range<decimal>), "numrange")]
    [InlineData(typeof(Range<DateTime>), "tsrange")]
    [InlineData(typeof(Range<DateTimeOffset>), "tstzrange")]
    [InlineData(typeof(Range<DateOnly>), "daterange")]
    [InlineData(typeof(Range<int>[]), "int4multirange")]
    [InlineData(typeof(Range<long>[]), "int8multirange")]
    [InlineData(typeof(Range<decimal>[]), "nummultirange")]
    [InlineData(typeof(Range<DateTime>[]), "tsmultirange")]
    [InlineData(typeof(Range<DateTimeOffset>[]), "tstzmultirange")]
    [InlineData(typeof(Range<DateOnly>[]), "datemultirange")]
    [InlineData(typeof(Vector), "vector")]
    [InlineData(typeof(Vector[]), "vector[]")]
    [InlineData(typeof(TimeSpan), "interval")]
    [InlineData(typeof(uint), "xid")]
    [InlineData(typeof(string), "text")]
    public void SqlTypeNamesDoNotRequireDriverTypes(Type type, string sql)
    {
        new PostgresDialect(new Version(17, 5)).MakeTypeName(type).Should().Be(sql);
    }

    [Fact]
    public void UnsupportedRangeBoundsFailClosed()
    {
        FluentActions.Invoking(() => PostgresSqlTypeNames.RangeNameFor(typeof(float)))
            .Should().Throw<NotSupportedException>().WithMessage("*no PostgreSQL range type*");
        FluentActions.Invoking(() => PostgresSqlTypeNames.MultirangeNameFor(typeof(float)))
            .Should().Throw<NotSupportedException>().WithMessage("*no PostgreSQL multirange type*");
    }

    [Fact]
    public void EngineVersionGatesRemainIndependentOfDriver()
    {
        var pg17 = new PostgresDialect(new Version(17, 5));
        var pg18 = new PostgresDialect(new Version(18, 0));
        var pg19 = new PostgresDialect(new Version(19, 0));

        pg17.SupportsArrayFunction("array_sort").Should().BeFalse();
        pg17.UuidGenerators!.Supports("uuidv7").Should().BeFalse();
        pg17.SupportsWindowNullTreatment.Should().BeFalse();
        pg17.SupportsOnConflictDoSelect.Should().BeFalse();
        pg18.SupportsArrayFunction("array_sort").Should().BeTrue();
        pg18.UuidGenerators!.Supports("uuidv7").Should().BeTrue();
        pg18.SupportsWindowNullTreatment.Should().BeFalse();
        pg19.SupportsWindowNullTreatment.Should().BeTrue();
        pg19.SupportsOnConflictDoSelect.Should().BeTrue();
    }

    [Fact]
    public void NativeVariantDoesNotAdvertiseUnimplementedExecutionOrExtensions()
    {
        var dialect = new PostgresDialect(new Version(17, 5));

        dialect.RecreateParameterizedBatchCommandsOnReuse.Should().BeFalse();
        dialect.SupportsSequentialAccess.Should().BeFalse();
        dialect.SupportsBulkCopy.Should().BeFalse();
        dialect.SupportsBatch.Should().BeFalse();
        dialect.SupportsStoredProcedures.Should().BeFalse();
        dialect.SupportsTableValuedParameters.Should().BeFalse();
        dialect.SupportsVectorSearch.Should().BeFalse();
        dialect.SupportsQueryHints.Should().BeFalse();
        dialect.SupportsInlineHints.Should().BeFalse();
        dialect.SupportsSubQueryHints.Should().BeFalse();
        dialect.SupportsCryptoFunctions.Should().BeFalse();
        dialect.SupportsCryptGenRandom.Should().BeFalse();
        FluentActions.Invoking(() => dialect.MakeCryptGenRandom("16"))
            .Should().Throw<NotSupportedException>();
    }
}
