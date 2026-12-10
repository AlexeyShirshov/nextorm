using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.MariaDb;

namespace NextORM.Integration.Tests;

/// <summary>
/// Runs the MySQL/MariaDB-only native functions against a real MariaDB server (a MariaDB
/// Testcontainers instance unless <c>NEXTORM_MARIADB_CONNECTION</c> points at an existing server).
/// MariaDB inherits the MySQL dialect, so this verifies the inherited native renderings execute.
/// </summary>
public sealed class MariaDbFunctionsIntegrationTests : IDisposable
{
    private const string Doc = "{\"a\":1}";

    private readonly IDataContext _ctx;

    public MariaDbFunctionsIntegrationTests()
    {
        Assert.SkipUnless(MariaDbContainer.IsAvailable, MariaDbContainer.Failure ?? "MariaDB is not available.");

        _ctx = new MariaDbDataContext(MariaDbContainer.ConnectionString, new DataContextBuilder());
        Seed();
    }

    public void Dispose() => _ctx.Dispose();

    private EntityBuilder<IFnProbe> Probe => _ctx.From<IFnProbe>();

    [Fact]
    public void FindInSet_ShouldReturnPosition()
    {
        Probe
            .Select(_ => SqlFunctions.MySql.find_in_set("b", "a,b,c"))
            .First()
            .Should().Be(2);

        Probe
            .Where(x => x.Id == 1)
            .Select(x => SqlFunctions.MySql.find_in_set("dadfasd", "xxx,dadfasd"))
            .First()
            .Should().Be(2);
    }

    [Fact]
    public void FieldEltSubstringIndexFormat_ShouldEvaluate()
    {
        var r = Probe
            .Select(_ => new
            {
                F = SqlFunctions.MySql.field("b", "a", "b"),
                E = SqlFunctions.MySql.elt(2, "a", "b"),
                S = SqlFunctions.MySql.substring_index("a.b.c", ".", 2),
                N = SqlFunctions.MySql.format(1234.5m, 2)
            })
            .First();

        r.F.Should().Be(2);
        r.E.Should().Be("b");
        r.S.Should().Be("a.b");
        r.N.Should().Be("1,234.50");
    }

    [Fact]
    public void DateFunctions_ShouldUsePercentTemplates()
    {
        var r = Probe
            .Where(x => x.Id == 1)
            .Select(x => new
            {
                Parsed = SqlFunctions.MySql.str_to_date("2023-01-02", "%Y-%m-%d"),
                Formatted = SqlFunctions.MySql.date_format(x.Dt, "%Y-%m-%d")
            })
            .First();

        r.Parsed.Should().Be(new DateTime(2023, 1, 2));
        r.Formatted.Should().Be("2023-01-01");

        Probe
            .Select(_ => SqlFunctions.MySql.unix_timestamp(SqlFunctions.MySql.from_unixtime(1672617600L)))
            .First()
            .Should().Be(1672617600L);
    }

    [Fact]
    public void Hashes_ShouldReturnHex()
    {
        var r = Probe
            .Select(_ => new
            {
                M = SqlFunctions.MySql.md5("abc"),
                S1 = SqlFunctions.MySql.sha1("abc"),
                S2 = SqlFunctions.MySql.sha2("abc", 256)
            })
            .First();

        r.M.Should().Be("900150983cd24fb0d6963f7d28e17f72");
        r.S1.Should().Be("a9993e364706816aba3e25717850c26c9cd0d89d");
        r.S2.Should().Be("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
    }

    [Fact]
    public void InetConversion_ShouldRoundTrip()
    {
        var r = Probe
            .Select(_ => new
            {
                N = SqlFunctions.MySql.inet_aton("127.0.0.1"),
                A = SqlFunctions.MySql.inet_ntoa(SqlFunctions.MySql.inet_aton("127.0.0.1"))
            })
            .First();

        r.N.Should().Be(2130706433L);
        r.A.Should().Be("127.0.0.1");
    }

    [Fact]
    public void JsonMutation_ShouldTransform()
    {
        Probe.Select(_ => SqlFunctions.MySql.json_set("{\"a\": 1}", "$.b", "2")).First()
            .Should().Contain("\"b\"");

        Probe.Select(_ => SqlFunctions.MySql.json_remove("{\"a\": 1, \"b\": 2}", "$.a")).First()
            .Should().NotContain("\"a\"");

        Probe.Select(_ => SqlFunctions.MySql.json_depth("{\"a\": [1, 2]}")).First()
            .Should().BeGreaterThanOrEqualTo(2);

        Probe.Select(_ => SqlFunctions.MySql.json_length("[1, 2, 3]")).First()
            .Should().Be(3);

        Probe.Select(_ => SqlFunctions.MySql.json_type("{\"a\": 1}")).First()
            .Should().Be("OBJECT");

        Probe.Select(_ => SqlFunctions.MySql.json_keys("{\"a\": 1}")).First()
            .Should().Contain("a");
    }

    [Fact]
    public void UuidFunctions_ShouldBeRejected()
    {
        var act = () => Probe
            .Select(_ => SqlFunctions.MySql.uuid_to_bin("6ccd780c-baba-1026-9564-5b8c656024db"))
            .First();

        act.Should().Throw<NotSupportedException>().WithMessage("*uuid_to_bin*not supported*");
    }

    [Fact]
    public void RegexpFunctions_ShouldEvaluate()
    {
        Probe.Select(_ => SqlFunctions.MySql.regexp_instr("abc", "b")).First().Should().Be(2);
        Probe.Select(_ => SqlFunctions.MySql.regexp_substr("ab12cd", "[0-9]+")).First().Should().Be("12");
        Probe.Select(_ => SqlFunctions.MySql.regexp_replace("ab12cd", "[0-9]", "")).First().Should().Be("abcd");
    }

    [Fact]
    public void NvlFunctions_ShouldEvaluate()
    {
        Probe.Select(_ => SqlFunctions.MySql.nvl<string>(null, "fallback")).First().Should().Be("fallback");
        Probe.Select(_ => SqlFunctions.MySql.nvl2<string>("x", "yes", "no")).First().Should().Be("yes");
    }

    [Fact]
    public void OracleDateFunctions_ShouldEvaluate()
    {
        var r = Probe
            .Where(x => x.Id == 1)
            .Select(x => new
            {
                Added = SqlFunctions.MySql.add_months(x.Dt, 2),
                Formatted = SqlFunctions.MySql.to_char(x.Dt, "YYYY-MM-DD")
            })
            .First();

        r.Added.Should().Be(new DateTime(2023, 3, 1, 10, 0, 0));
        r.Formatted.Should().Be("2023-01-01");
    }

    [Fact]
    public void Kdf_ShouldDeriveKey()
    {
        var key = Probe.Select(_ => SqlFunctions.MySql.kdf("foo", "bar", "info", "hkdf")).First();

        key.Should().NotBeNull();
        key!.Length.Should().BeGreaterThan(0);
    }

    [Fact]
    public void JsonDetailedCompact_ShouldFormat()
    {
        Probe.Select(_ => SqlFunctions.MySql.json_compact("{ \"a\" : 1 }")).First()
            .Should().Be("{\"a\":1}");

        Probe.Select(_ => SqlFunctions.MySql.json_detailed("{\"a\":1}")).First()
            .Should().Contain("\n");
    }

    [Fact]
    public void SequenceFunctions_ShouldEvaluate()
    {
        Probe.Select(_ => SqlFunctions.MySql.nextval("fn_seq")).First().Should().Be(100);
        Probe.Select(_ => SqlFunctions.MySql.next_value_for("fn_seq")).First().Should().Be(110);
        Probe.Select(_ => SqlFunctions.MySql.setval("fn_seq", 500)).First().Should().Be(500);
        Probe.Select(_ => SqlFunctions.MySql.nextval("fn_seq")).First().Should().Be(510);
        Probe.Select(_ => SqlFunctions.MySql.lastval("fn_seq")).First().Should().Be(510);
    }

    [Fact]
    public void T284_JsonEquals_ShouldEvaluate()
    {
        int? equal = Probe.Select(_ => SqlFunctions.MySql.json_equals("{\"a\":1}", "{\"a\":1}")).First();
        int? different = Probe.Select(_ => SqlFunctions.MySql.json_equals("{\"a\":1}", "{\"a\":2}")).First();
        int? reordered = Probe
            .Select(_ => SqlFunctions.MySql.json_equals("{\"a\":1,\"b\":2}", "{\"b\":2,\"a\":1}"))
            .First();
        int? boundEqual = Probe
            .Select(_ => SqlFunctions.MySql.json_equals(SqlFunctions.Parameter<string>(0), Doc))
            .First(Doc);

        equal.Should().Be(1);
        different.Should().Be(0);
        reordered.Should().Be(1, "object key order must not affect equality");
        boundEqual.Should().Be(1);
    }

    [Fact]
    public void T284_JsonEquals_NullArguments_ShouldReturnNull()
    {
        int? nullLeft = Probe.Select(_ => SqlFunctions.MySql.json_equals(null, "{\"a\":1}")).ExecuteScalar();
        int? nullRight = Probe.Select(_ => SqlFunctions.MySql.json_equals("{\"a\":1}", null)).ExecuteScalar();
        int? nullBoth = Probe.Select(_ => SqlFunctions.MySql.json_equals(null, null)).ExecuteScalar();
        int? jsonTextNull = Probe.Select(_ => SqlFunctions.MySql.json_equals("null", "null")).First();

        nullLeft.Should().BeNull();
        nullRight.Should().BeNull();
        nullBoth.Should().BeNull();
        jsonTextNull.Should().Be(1, "the JSON text null is a value, not SQL NULL");
    }

    [Fact]
    public void T284_JsonNormalize_ShouldEvaluate()
    {
        string? normalizedTrue = Probe.Select(_ => SqlFunctions.MySql.json_normalize("true")).First();
        string? normalizedObject = Probe
            .Select(_ => SqlFunctions.MySql.json_normalize("{ \"b\" : true, \"a\" : false }"))
            .First();
        string? renormalized = Probe
            .Select(_ => SqlFunctions.MySql.json_normalize(SqlFunctions.MySql.json_normalize("{ \"b\" : true, \"a\" : false }")))
            .First();
        string? captured = Probe.Select(_ => SqlFunctions.MySql.json_normalize(Doc)).First();

        normalizedTrue.Should().Be("true");
        normalizedObject.Should().Be("{\"a\":false,\"b\":true}");
        renormalized.Should().Be(normalizedObject, "normalisation must be idempotent");
        captured.Should().Be("{\"a\":1.0E0}");
    }

    [Fact]
    public void T284_JsonNormalize_NullArgument_ShouldMatchRawOracle()
    {
        string? normalizedNull = Probe.Select(_ => SqlFunctions.MySql.json_normalize(null)).ExecuteScalar();
        string? normalizedJsonNull = Probe.Select(_ => SqlFunctions.MySql.json_normalize("null")).ExecuteScalar();

        normalizedNull.Should().BeNull(
            "the raw ADO.NET observation on MariaDB 11.4.13 recorded SQL NULL for json_normalize(NULL) before this assertion (.pdca/T284/rv1/raw-oracle.log)");
        normalizedJsonNull.Should().Be("null", "the JSON text null is a value, not SQL NULL");
    }

    [Fact]
    public void T284_JsonFunctions_QuotedPayload_ShouldRemainData()
    {
        string? normalized = Probe
            .Select(_ => SqlFunctions.MySql.json_normalize("{\"quoted\":\"a b\"}"))
            .First();
        int? equal = Probe
            .Select(_ => SqlFunctions.MySql.json_equals("{\"quoted\":\"a b\"}", "{\"quoted\":\"a b\"}"))
            .First();

        normalized.Should().Be("{\"quoted\":\"a b\"}");
        equal.Should().Be(1);
    }

    private sealed class TvpEntity
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameter_Scalar_ShouldUseJsonTable()
    {
        using var result = _ctx.ExecuteRaw(
            "select sum(t.value) as s from JSON_TABLE(@ids, '$[*]' COLUMNS(value INT PATH '$')) as t",
            [ProcedureParameter.Table("ids", new[] { 1, 2, 3 })]);

        result.Read<long>().Should().Equal(6L);
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameter_Entity_ShouldUseJsonTable()
    {
        using var result = _ctx.ExecuteRaw(
            "select t.Id, t.Name from JSON_TABLE(@rows, '$[*]' COLUMNS(Id INT PATH '$.Id', Name varchar(100) PATH '$.Name')) as t order by t.Id",
            [ProcedureParameter.Table("rows", new[]
            {
                new TvpEntity { Id = 1, Name = "alpha" },
                new TvpEntity { Id = 2, Name = null },
            })]);

        var read = result.Read<TvpEntity>();

        read.Should().HaveCount(2);
        read[0].Id.Should().Be(1);
        read[0].Name.Should().Be("alpha");
        read[1].Id.Should().Be(2);
        read[1].Name.Should().BeNull();
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameter_EmptyScalar_ShouldReturnNoRows()
    {
        using var result = _ctx.ExecuteRaw(
            "select count(*) as c from JSON_TABLE(@ids, '$[*]' COLUMNS(value INT PATH '$')) as t",
            [ProcedureParameter.Table("ids", Array.Empty<int>())]);

        result.Read<long>().Should().Equal(0L);
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameter_EmptyEntity_ShouldReturnNoRows()
    {
        using var result = _ctx.ExecuteRaw(
            "select t.Id, t.Name from JSON_TABLE(@rows, '$[*]' COLUMNS(Id INT PATH '$.Id', Name varchar(100) PATH '$.Name')) as t",
            [ProcedureParameter.Table("rows", Array.Empty<TvpEntity>())]);

        result.Read<TvpEntity>().Should().BeEmpty();
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameterWithTypeName_ShouldThrowArgumentException()
    {
        var act = () => _ctx.ExecuteRaw("select 1", [ProcedureParameter.Table("p", "my_type", new[] { 1 })]);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void T280_GatedFunctions_UnversionedContext_ShouldRefuseBeforeSendingSql()
    {
        AssertGatedFunctionsRefused(_ctx);
    }

    [Fact]
    public void T280_GatedFunctions_V114Context_ShouldRefuseBeforeSendingSql()
    {
        using var ctx = new MariaDbDataContext(
            MariaDbContainer.ConnectionString, new DataContextBuilder(), new Version(11, 4));

        AssertGatedFunctionsRefused(ctx);
    }

    [Fact]
    public void T280_Controls_ShouldStillExecuteOnMariaDb114()
    {
        var r = Probe
            .Where(x => x.Id == 1)
            .Select(x => new
            {
                Added = SqlFunctions.MySql.add_months(x.Dt, 2),
                Formatted = SqlFunctions.MySql.to_char(x.Dt, "YYYY-MM-DD"),
                MonthDiff = SqlFunctions.Sql.date_diff("month", new DateTime(2024, 1, 15), new DateTime(2024, 2, 15)),
                Parsed = SqlFunctions.MySql.str_to_date("2023-01-02", "%Y-%m-%d")
            })
            .First();

        r.Added.Should().Be(new DateTime(2023, 3, 1, 10, 0, 0));
        r.Formatted.Should().Be("2023-01-01");
        r.MonthDiff.Should().Be(1);
        r.Parsed.Should().Be(new DateTime(2023, 1, 2));

        Convert.ToInt64(Scalar("select cast('42' as signed)")).Should().Be(42L);

        var v1 = (Guid)Scalar("select uuid()")!;
        v1.Version.Should().Be(1, "UUID() is the v1 generator and must not stand in for UUID_V4()");
    }

    [Fact]
    public void GatedFunctions_OnMariaDb122_ShouldExecute()
    {
        var versionText = Convert.ToString(Scalar("select version()"))!;
        var core = versionText.Split('-')[0];
        Assert.SkipUnless(
            Version.TryParse(core, out var serverVersion) && serverVersion >= new Version(12, 2, 1),
            "Requires MariaDB 12.2.1+.");

        using var ctx = new MariaDbDataContext(
            MariaDbContainer.ConnectionString, new DataContextBuilder(), new Version(12, 2, 1));
        var e = ctx.From<IFnProbe>();

        var r = e.Where(x => x.Id == 1)
            .Select(x => new
            {
                Months = SqlFunctions.MySql.months_between(new DateTime(2024, 3, 15), new DateTime(2024, 1, 15)),
                Number = SqlFunctions.MySql.to_number("100.00", "999.99")
            })
            .First();

        r.Months.Should().BeApproximately(2.0, 0.0001);
        r.Number.Should().BeApproximately(100.0, 0.0001);
    }

    [Fact]
    public void ToDate_OnMariaDb122_ShouldRefuseBeforeSendingSql()
    {
        var versionText = Convert.ToString(Scalar("select version()"))!;
        var core = versionText.Split('-')[0];
        Assert.SkipUnless(
            Version.TryParse(core, out var serverVersion) && serverVersion >= new Version(12, 2, 1),
            "Requires MariaDB 12.2.1+.");

        // to_date's floor is 12.3 (ToDateMinVersion): a 12.2-declared dialect refuses it.
        using var ctx = new MariaDbDataContext(
            MariaDbContainer.ConnectionString, new DataContextBuilder(), new Version(12, 2, 1));
        var e = ctx.From<IFnProbe>();

        var act = () => ctx.GetPreparedQueryCommand(
            e.Select(_ => SqlFunctions.MySql.to_date("2023-01-02", "YYYY-MM-DD")), false, false, CancellationToken.None);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*to_date*not supported*");
    }

    [Fact]
    public void Xxh3_OnMariaDb122_ShouldRefuseBeforeSendingSql()
    {
        var versionText = Convert.ToString(Scalar("select version()"))!;
        var core = versionText.Split('-')[0];
        Assert.SkipUnless(
            Version.TryParse(core, out var serverVersion) && serverVersion >= new Version(12, 2, 1),
            "Requires MariaDB 12.2.1+.");

        using var ctx = new MariaDbDataContext(
            MariaDbContainer.ConnectionString, new DataContextBuilder(), new Version(12, 2, 1));
        var e = ctx.From<IFnProbe>();

        var act = () => ctx.GetPreparedQueryCommand(
            e.Select(_ => SqlFunctions.MySql.xxh3("abc")), false, false, CancellationToken.None);

        act.Should().Throw<NotSupportedException>()
            .WithMessage("*xxh3*not supported*");
    }

    private static void AssertGatedFunctionsRefused(IDataContext ctx)
    {
        var e = ctx.From<IFnProbe>();

        Action months = () => ctx.GetPreparedQueryCommand(
            e.Select(x => SqlFunctions.MySql.months_between(x.Dt, x.Dt)), false, false, CancellationToken.None);
        Action date = () => ctx.GetPreparedQueryCommand(
            e.Select(_ => SqlFunctions.MySql.to_date("2023-01-02", "YYYY-MM-DD")), false, false, CancellationToken.None);
        Action number = () => ctx.GetPreparedQueryCommand(
            e.Select(_ => SqlFunctions.MySql.to_number("100.00", "999.99")), false, false, CancellationToken.None);
        Action v4 = () => ctx.GetPreparedQueryCommand(
            e.Select(_ => new { U = SqlFunctions.Sql.gen_random_uuid() }), false, false, CancellationToken.None);
        Action v7 = () => ctx.GetPreparedQueryCommand(
            e.Select(_ => new { V = SqlFunctions.Sql.uuidv7() }), false, false, CancellationToken.None);

        months.Should().Throw<NotSupportedException>().WithMessage("*months_between*not supported*");
        date.Should().Throw<NotSupportedException>().WithMessage("*to_date*not supported*");
        number.Should().Throw<NotSupportedException>().WithMessage("*to_number*not supported*");
        v4.Should().Throw<NotSupportedException>().WithMessage("*gen_random_uuid*not supported*");
        v7.Should().Throw<NotSupportedException>().WithMessage("*uuidv7*not supported*");
    }

    private object? Scalar(string sql)
    {
        ((DataContext)_ctx).EnsureConnectionOpen();
        using var cmd = ((DataContext)_ctx).CreateCommand(sql);
        return cmd.ExecuteScalar();
    }

    private void Seed()
    {
        Execute("drop table if exists fn_probe");
        Execute("create table fn_probe (id int not null primary key, s varchar(100), dt datetime)");
        Execute("insert into fn_probe (id, s, dt) values (1, 'dadfasd', '2023-01-01 10:00:00')");
        Execute("drop sequence if exists fn_seq");
        Execute("create sequence fn_seq start with 100 increment by 10");
    }

    private void Execute(string sql)
    {
        ((DataContext)_ctx).EnsureConnectionOpen();
        using var cmd = ((DataContext)_ctx).CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }

    [Fact]
    public void OracleCompatibleFunctions_ShouldExecute()
    {
        var r = Probe
            .Where(x => x.Id == 1)
            .Select(x => new
            {
                Sub = SqlFunctions.MySql.regexp_substr("abc123", "[0-9]+"),
                Instr = SqlFunctions.MySql.regexp_instr("abc123", "[0-9]+"),
                Replaced = SqlFunctions.MySql.regexp_replace("abc123", "[0-9]+", "x"),
                Nvl = SqlFunctions.MySql.nvl<string>(null, "fallback"),
                Nvl2 = SqlFunctions.MySql.nvl2<string>("a", "yes", "no"),
                Nvl2Null = SqlFunctions.MySql.nvl2<string>(null, "yes", "no"),
                AddMonths = SqlFunctions.MySql.add_months(new DateTime(2023, 1, 31), 1),
                ToChar = SqlFunctions.MySql.to_char(new DateTime(2023, 5, 17), "YYYY-MM-DD"),
                Detailed = SqlFunctions.MySql.json_detailed("{\"a\":1}"),
                Compact = SqlFunctions.MySql.json_compact("{ \"a\" : 1 }")
            })
            .First();

        r.Sub.Should().Be("123");
        r.Instr.Should().Be(4);
        r.Replaced.Should().Be("abcx");
        r.Nvl.Should().Be("fallback");
        r.Nvl2.Should().Be("yes");
        r.Nvl2Null.Should().Be("no");
        r.AddMonths.Should().Be(new DateTime(2023, 2, 28));
        r.ToChar.Should().Be("2023-05-17");
        r.Detailed.Should().Contain("\n");
        r.Compact.Should().NotContain(" ");
    }

    [Fact]
    public void Sequences_ShouldExecute()
    {
        Execute("drop sequence if exists nextorm_functions_seq");
        Execute("create sequence nextorm_functions_seq start with 10 increment by 1");

        Probe.Select(_ => SqlFunctions.MySql.next_value_for("nextorm_functions_seq")).First()
            .Should().BeGreaterThanOrEqualTo(10);

        Probe.Select(_ => SqlFunctions.MySql.nextval("nextorm_functions_seq")).First()
            .Should().BeGreaterThanOrEqualTo(11);

        Probe.Select(_ => SqlFunctions.MySql.setval("nextorm_functions_seq", 200)).First()
            .Should().Be(200);

        Probe.Select(_ => SqlFunctions.MySql.lastval("nextorm_functions_seq")).First()
            .Should().Be(11);
    }


}

[SqlTable("fn_probe")]
internal interface IFnProbe
{
    [Key]
    [Column("id")]
    int Id { get; set; }
    [Column("s")]
    string? S { get; set; }
    [Column("dt")]
    DateTime? Dt { get; set; }
}
