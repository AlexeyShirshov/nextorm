using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Data.Common;
using System.Data.SqlTypes;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using NextORM.ClickHouse;
using NextORM.Core;
using NextORM.Postgres;
using NextORM.SqlServer;

namespace NextORM.Integration.Tests;

/// <summary>
/// Tests that assert Microsoft SQL Server specific behaviour, backed by a Testcontainers instance
/// unless NEXTORM_SQLSERVER_CONNECTION points at an existing server.
/// </summary>
[Collection("SqlServer")]
public sealed class SqlServerSpecificTests : ProviderTestSuite
{
    protected override ITestProvider Provider => SqlServerTestProvider.Instance;

    [Fact]
    public void IifChoose_ShouldEvaluateCondition()
    {
        var r = _sut.SimpleEntity
            .Where(x => x.Id == 1)
            .Select(x => new
            {
                I = SqlFunctions.SqlServer.iif(x.Id > 5, "big", "small"),
                C = SqlFunctions.SqlServer.choose(x.Id, "a", "b", "c")
            })
            .First();

        r.I.Should().Be("small");
        r.C.Should().Be("a");
    }

    [Fact]
    public void Choose_OutOfRange_ShouldReturnNull()
    {
        _sut.SimpleEntity
            .Select(x => SqlFunctions.SqlServer.choose(99, "a", "b", "c"))
            .FirstOrDefault()
            .Should().BeNull();
    }

    [Fact]
    public void InfoFunctions_ShouldReturnServerValues()
    {
        var r = _sut.SimpleEntity
            .Select(x => new
            {
                User = SqlFunctions.Sql.current_user(),
                Session = SqlFunctions.Sql.session_user(),
                Schema = SqlFunctions.Sql.current_schema(),
                Db = SqlFunctions.Sql.current_database(),
                Ver = SqlFunctions.Sql.version(),
                U = SqlFunctions.Sql.gen_random_uuid()
            })
            .First();

        r.User.Should().NotBeNullOrEmpty();
        r.Session.Should().NotBeNullOrEmpty();
        r.Schema.Should().NotBeNullOrEmpty();
        r.Db.Should().NotBeNullOrEmpty();
        r.Ver.Should().NotBeNullOrEmpty();
        r.U.Should().NotBe(Guid.Empty);
    }

    [Fact]
    public void PercentileWindow_ShouldReturnValue()
    {
        var value = _sut.ComplexEntity
            .Where(x => x.Id == 1)
            .Select(x => new { V = SqlFunctions.Sql.percentile_cont(0.5, x.Id).Over() })
            .First();

        value.V.Should().Be(1);
    }

    [Fact]
    public void Stdev_ShouldMatchSampleStandardDeviation()
    {
        _sut.SimpleEntity
            .Select(x => SqlFunctions.Sql.stdev((double)x.Id))
            .First()
            .Should().BeApproximately(3.0276503540974917, 1e-12);
    }

    [Fact]
    public void OrderByDescending_NullsLast_ShouldSortData()
    {
        // SQL Server treats NULL as the smallest value, so DESC puts the NULL group last
        // (the opposite of PostgreSQL). The shared suite avoids depending on this.
        var r = _sut.ComplexEntity.OrderByDescending(it => it.Int).Select(it => new { it.Id }).ToList();

        r[^1].Id.Should().Be(1);
    }

    [Fact]
    public void Avg_OnIntColumn_ShouldWidenToFraction()
    {
        // T-SQL evaluates AVG over an integer column as an integer, so T291 widens the argument to
        // float inside the aggregate; the fractional mean reaches the CLR instead of being truncated.
        _sut.SimpleEntity.Select(x => SqlFunctions.Sql.avg(x.Id)).First().Should().Be(5.5);
    }

    [Fact]
    public void StringSplit_TableFunction_ShouldReturnFragments()
    {
        var csv = "a,b,c";
        var separator = ",";

        var values = _sut.DataProvider
            .From(() => SqlFunctions.SqlServer.string_split(csv, separator))
            .Select(r => new { r.Value })
            .ToList()
            .Select(r => r.Value)
            .OrderBy(v => v)
            .ToArray();

        values.Should().Equal("a", "b", "c");
    }

    [Fact]
    public void OpenJson_TableFunction_ShouldReturnEntries()
    {
        var json = """{"a":1,"b":2}""";

        var keys = _sut.DataProvider
            .From(() => SqlFunctions.SqlServer.openjson(json))
            .Select(r => new { r.Key })
            .ToList()
            .Select(r => r.Key)
            .OrderBy(k => k)
            .ToArray();

        keys.Should().Equal("a", "b");
    }

    public interface IOpenJsonTypedRow
    {
        [Column("name")]
        string? Name { get; set; }
        [Column("age")]
        int Age { get; set; }
    }

    private static class OpenJsonTvf
    {
        public static TvfEntityBuilder<IOpenJsonTypedRow> Typed(string json) => new("openjson", null, "name nvarchar(50) '$.name', age int '$.age'", null, Array.Empty<int>(), TableFunctionSchema.None);
    }

    [Fact]
    public void OpenJson_WithTypedSchema_ShouldReturnTypedColumns()
    {
        var json = """{"name":"Ada","age":36}""";

        var row = _sut.DataProvider
            .From(() => OpenJsonTvf.Typed(json))
            .Select(r => new { r.Name, r.Age })
            .First();

        row.Name.Should().Be("Ada");
        row.Age.Should().Be(36);
    }

    [Fact]
    public void DateAdd_ShouldShiftDate()
    {
        var r = _sut.ComplexEntity
            .Where(x => x.Id == 1)
            .Select(x => SqlFunctions.Sql.date_add("day", 1, x.Datetime))
            .First();

        r.Should().Be(new DateTime(2023, 1, 2, 10, 0, 0));
    }

    [Fact]
    public void DateDiff_ShouldCountDayBoundaries()
    {
        var r = _sut.ComplexEntity
            .Where(x => x.Id == 1)
            .Select(x => SqlFunctions.Sql.date_diff("day", x.Datetime, SqlFunctions.Sql.date_add("day", 3, x.Datetime)))
            .First();

        r.Should().Be(3);
    }

    [Fact]
    public void EndOfMonth_ShouldReturnLastDay()
    {
        var r = _sut.ComplexEntity
            .Where(x => x.Id == 1)
            .Select(x => SqlFunctions.Sql.end_of_month(x.Datetime))
            .First();

        r.Should().Be(new DateTime(2023, 1, 31));
    }

    [Fact]
    public void Page_WithoutOrderBy_ShouldUseInjectedEmptySort()
    {
        // SQL Server rejects OFFSET/FETCH without ORDER BY, so the provider injects one; the query
        // must not fail and must return just the requested page. The injected sort is a constant,
        // so only the page size is deterministic.
        var r = _sut.SimpleEntity.Page(2, 3).Select(it => it.Id).ToList();

        r.Should().HaveCount(2);
        r.Should().OnlyHaveUniqueItems();
        r.Should().OnlyContain(id => id >= 1 && id <= 10);
    }

    [Fact]
    public void LastIndexOf_ShouldReturnZeroBasedLastPosition()
    {
        // "dadfasd" has its last 'd' at index 6.
        _sut.ComplexEntity
            .Where(e => e.Id == 1)
            .Select(e => e.String!.LastIndexOf("d"))
            .First()
            .Should().Be(6);
    }

    [SqlTable("xml_entity")]
    public interface IXmlEntity
    {
        [Key]
        [Column("id")]
        int Id { get; set; }
        [Column("payload")]
        string? Payload { get; set; }
    }

    [Fact]
    public void XmlMethods_ShouldReturnValues()
    {
        var e = _sut.DataProvider.From<IXmlEntity>();

        var r = e.Where(x => x.Id == 1)
            .Select(x => new
            {
                Value = SqlFunctions.SqlServer.xml_value<string>(x.Payload, "(/root/item)[1]", "nvarchar(100)"),
                Query = SqlFunctions.SqlServer.xml_query(x.Payload, "/root/item[1]"),
                Exists = SqlFunctions.SqlServer.xml_exist(x.Payload, "/root/item[2]")
            })
            .First();

        r.Value.Should().Be("alpha");
        r.Query.Should().Contain("alpha");
        r.Exists.Should().BeTrue();
    }

    [Fact]
    public void XmlNodes_ShouldUnfoldNodesAndProjectValues()
    {
        var rows = _sut.DataProvider.From<IXmlEntity>()
            .CrossApply(x => SqlFunctions.SqlServer.xml_nodes(x.Payload, "/root/item"))
            .Select(p => new
            {
                Id = SqlFunctions.SqlServer.xml_value<int>(p.Item2.Value, "(.)[1]/@id", "int"),
                Value = SqlFunctions.SqlServer.xml_value<string>(p.Item2.Value, "(.)[1]", "nvarchar(100)")
            })
            .ToList();

        rows.Should().HaveCount(2);
        rows.Should().Contain(r => r.Id == 1 && r.Value == "alpha");
        rows.Should().Contain(r => r.Id == 2 && r.Value == "beta");
    }

    [SqlTable("pivot_entity")]
    private interface IPivotEntity
    {
        [Key]
        [Column("id")]
        int Id { get; set; }
        [Column("q1")]
        int? Q1 { get; set; }
        [Column("q2")]
        int? Q2 { get; set; }
    }

    [Fact]
    public void Pivot_ShouldReshapeRows()
    {
        var row = _sut.SimpleEntity
            .Pivot(PivotAggregate.Count, x => x.Id, x => x.Id, PivotValue.Create("1"), PivotValue.Create("2"))
            .Select(t => new { One = t.GetNullableInt32("[1]"), Two = t.GetNullableInt32("[2]") })
            .First();

        row.One.Should().Be(1);
        row.Two.Should().Be(1);
    }

    [Fact]
    public void Unpivot_ShouldStackColumns()
    {
        var rows = _sut.DataProvider.From<IPivotEntity>()
            .Unpivot("val", "qtr", UnpivotColumn.Create("q1"), UnpivotColumn.Create("q2"))
            .Select(t => new { Id = t.GetInt32("id"), Qtr = t.GetString("qtr"), Val = t.GetNullableInt32("val") })
            .ToList();

        rows.Should().HaveCount(4);
        rows.Should().Contain(r => r.Id == 1 && r.Qtr == "q1" && r.Val == 10);
        rows.Should().Contain(r => r.Id == 2 && r.Qtr == "q2" && r.Val == 40);
    }

    [Fact]
    public void Pivot_ShouldReshapeDerivedSource()
    {
        var derived = _sut.SimpleEntity
            .Where(x => x.Id <= 2)
            .Select(x => new { x.Id });

        var row = _sut.DataProvider.From(derived)
            .Pivot(PivotAggregate.Count, x => x.Id, x => x.Id, PivotValue.Create("1"), PivotValue.Create("2"))
            .Select(t => new { One = t.GetNullableInt32("[1]"), Two = t.GetNullableInt32("[2]") })
            .First();

        row.One.Should().Be(1);
        row.Two.Should().Be(1);
    }

    [Fact]
    public void Unpivot_ShouldStackDerivedColumns()
    {
        var derived = _sut.DataProvider.From<IPivotEntity>()
            .Where(x => x.Id > 0)
            .Select(x => new { x.Id, x.Q1, x.Q2 });

        var rows = _sut.DataProvider.From(derived)
            .Unpivot("val", "qtr", UnpivotColumn.Create("q1"), UnpivotColumn.Create("q2"))
            .Select(t => new { Id = t.GetInt32("id"), Qtr = t.GetString("qtr"), Val = t.GetNullableInt32("val") })
            .ToList();

        rows.Should().HaveCount(4);
        rows.Should().Contain(r => r.Id == 1 && r.Qtr == "q1" && r.Val == 10);
        rows.Should().Contain(r => r.Id == 2 && r.Qtr == "q2" && r.Val == 40);
    }

    /// <summary>
    /// The typed <c>PIVOT</c> over a derived source, whose grouping members come from the three
    /// projection kinds the derived output-name rule distinguishes: a plain member read through under
    /// its mapped column name (<c>category</c>), a plain member projected under a name that is not its
    /// column name (aliased to <c>Renamed</c>) and a computed expression (aliased to <c>Label</c>).
    /// The reshaped rows prove each grouping member resolves to an existing derived output column.
    /// </summary>
    [Fact]
    public void Pivot_TypedDerivedSource_ShouldResolveMappedRenamedAndComputedGroupingColumns()
    {
        var ctx = _sut.DataProvider;
        T232SqlServerFixture.EnsureSeeded(ctx);

        var derived = ctx.From<IT232Sales>()
            .Select(s => new { s.Category, Renamed = s.Category, Label = s.Category + "-x", s.Margin, s.Quarter });

        var rows = ctx.From(derived)
            .Pivot(PivotAggregate.Sum, s => s.Margin, s => s.Quarter,
                (m, pv) => new
                {
                    m.Category,
                    m.Renamed,
                    m.Label,
                    Q1 = pv.Value<decimal?>("1"),
                    Q2 = pv.Value<decimal?>("2")
                })
            .Select(x => new { x.Category, x.Renamed, x.Label, x.Q1, x.Q2 })
            .ToList()
            .OrderBy(r => r.Category)
            .ToList();

        rows.Should().HaveCount(2);
        rows[0].Should().BeEquivalentTo(
            new { Category = "North", Renamed = "North", Label = "North-x", Q1 = (decimal?)10m, Q2 = (decimal?)20m });
        rows[1].Should().BeEquivalentTo(
            new { Category = "South", Renamed = "South", Label = "South-x", Q1 = (decimal?)5m, Q2 = (decimal?)null });
    }

    /// <summary>
    /// The typed <c>UNPIVOT</c> over a derived source, with the same three grouping-member projection
    /// kinds; the stacked rows prove the derived output names resolve for the typed path too.
    /// </summary>
    [Fact]
    public void Unpivot_TypedDerivedSource_ShouldResolveMappedRenamedAndComputedGroupingColumns()
    {
        var ctx = _sut.DataProvider;
        T232SqlServerFixture.EnsureSeeded(ctx);

        var derived = ctx.From<IT232Quarterly>()
            .Select(q => new { q.Category, Renamed = q.Category, Label = q.Category + "-x", q.Q1, q.Q2 });

        var rows = ctx.From(derived)
            .Unpivot(
                (m, u) => new
                {
                    m.Category,
                    m.Renamed,
                    m.Label,
                    Quarter = u.Name<string>("qtr"),
                    Value = u.Value<decimal?>("val")
                },
                UnpivotColumn.Create("q1"),
                UnpivotColumn.Create("q2"))
            .Select(x => new { x.Category, x.Renamed, x.Label, x.Quarter, x.Value })
            .ToList();

        // SQL Server UNPIVOT drops the NULL source cell: North/q2 is present, South/q2 is not.
        rows.Should().HaveCount(3);
        rows.Should().Contain(r => r.Category == "North" && r.Renamed == "North" && r.Label == "North-x"
            && r.Quarter == "q1" && r.Value == 10m);
        rows.Should().Contain(r => r.Category == "North" && r.Quarter == "q2" && r.Value == 20m);
        rows.Should().Contain(r => r.Category == "South" && r.Renamed == "South" && r.Label == "South-x"
            && r.Quarter == "q1" && r.Value == 5m);
    }

    /// <summary>
    /// Every modifier the <c>PIVOT</c>/<c>UNPIVOT</c> source gate rejects on a plain table/entity
    /// source: the native operators apply to a table expression, so the modifier has to move to the
    /// reshaped result. The plain-source message is asserted for each one, so a different
    /// <see cref="NotSupportedException"/> (or an earlier validation error) cannot pass silently.
    /// </summary>
    [Fact]
    public void Pivot_ShouldRejectEveryModifierOnAPlainSource()
    {
        var ctx = _sut.DataProvider;
        T232SqlServerFixture.EnsureSeeded(ctx);

        void AssertRejected(Func<EntityBuilder<IT232Sales>, EntityBuilder<IT232Sales>> apply, string modifier)
        {
            FluentActions
                .Invoking(() => apply(ctx.From<IT232Sales>())
                    .Pivot(PivotAggregate.Sum, s => s.Margin, s => s.Quarter, PivotValue.Create("1")))
                .Should().Throw<NotSupportedException>(
                    "the {0} modifier belongs to the reshaped result on a plain source", modifier)
                .WithMessage("*plain table/entity source*");
        }

        AssertRejected(b => b.Where(s => s.Quarter == 1), "Where");
        AssertRejected(b => b.Having(s => s.Quarter == 1), "Having");
        AssertRejected(b => b.GroupBy(s => s.Quarter), "GroupBy");
        AssertRejected(b => b.Distinct(), "Distinct");
        AssertRejected(b => b.OrderBy(s => s.Quarter, OrderDirection.Asc), "OrderBy");
        AssertRejected(b => b.Limit(5), "Limit");
        AssertRejected(b => b.Offset(1), "Offset");
        AssertRejected(b => b.Page(5, 1), "Page");
        AssertRejected(b => b.ForUpdate(), "ForUpdate");
        AssertRejected(b => b.ForShare(), "ForShare");
        AssertRejected(b => b.ForSystemTime(TemporalClause.All()), "ForSystemTime");
        AssertRejected(b => b.Window("gate_window"), "Window");
        AssertRejected(b => b.Settings(("max_threads", "1")), "Settings");
        AssertRejected(b => b.PreWhere(s => s.Quarter == 1), "PreWhere");
        AssertRejected(b => b.LimitBy(1, s => s.Quarter), "LimitBy");
        AssertRejected(b => b.Final(), "Final");
        AssertRejected(b => b.DistinctOn(s => s.Quarter), "DistinctOn");

        void AssertFromOptionsRejected(Action<FromOptions> options, string modifier)
        {
            FluentActions
                .Invoking(() => ctx.From<IT232Sales>(options)
                    .Pivot(PivotAggregate.Sum, s => s.Margin, s => s.Quarter, PivotValue.Create("1")))
                .Should().Throw<NotSupportedException>(
                    "the {0} source option belongs to the reshaped result on a plain source", modifier)
                .WithMessage("*plain table/entity source*");
        }

        AssertFromOptionsRejected(o => o.TableSample(10), "TableSample");
        AssertFromOptionsRejected(o => o.WithTableHint("nolock"), "TableHint");
        AssertFromOptionsRejected(o => o.WithIndex("PK_t232_sales"), "IndexHint");
        AssertFromOptionsRejected(o => o.Sample(0.5), "Sample");

        // A typed CTE source carries its declaration but no derived query: the same plain-source arm.
        var cte = ctx.From<IT232Sales>()
            .Where(s => s.Quarter > 0)
            .Select(s => new { s.Category, s.Margin, s.Quarter })
            .AsCte("t232_gate_cte");

        FluentActions
            .Invoking(() => ctx.From(cte)
                .Pivot(PivotAggregate.Sum, s => s.Margin, s => s.Quarter, PivotValue.Create("1")))
            .Should().Throw<NotSupportedException>("the CTE declaration is a source modifier")
            .WithMessage("*plain table/entity source*");
    }

    /// <summary>
    /// The derived-source arm of the same gate: a modifier applied on the pivot builder over
    /// <c>From(query)</c> is rejected with the message that names the derived query.
    /// </summary>
    [Fact]
    public void Pivot_ShouldRejectModifiersOnADerivedSourceWithTheDerivedMessage()
    {
        var ctx = _sut.DataProvider;
        T232SqlServerFixture.EnsureSeeded(ctx);

        var derived = ctx.From<IT232Sales>().Select(s => new { s.Category, s.Margin, s.Quarter });

        FluentActions
            .Invoking(() => ctx.From(derived)
                .Where(x => x.Quarter == 1)
                .Pivot(PivotAggregate.Sum, x => x.Margin, x => x.Quarter, PivotValue.Create("1")))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*derived query accepts no modifiers*");

        FluentActions
            .Invoking(() => ctx.From(derived)
                .OrderBy(x => x.Quarter, OrderDirection.Asc)
                .Pivot(PivotAggregate.Sum, x => x.Margin, x => x.Quarter, PivotValue.Create("1")))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*derived query accepts no modifiers*");
    }

    private static int MergeTestKey() => Random.Shared.Next(1_000_000, int.MaxValue);

    [Fact]
    public void FullMerge_MatchedDelete_ShouldDeleteMatchedRow()
    {
        var ctx = _sut.DataProvider;
        var deleteId = MergeTestKey();

        ctx.CreateInsertBuilder<IMergeEntity>()
            .Values(new MergeEntity { Id = deleteId, Name = "old", Age = 1 })
            .Insert();

        ctx.CreateMergeBuilder<IMergeEntity>()
            .Using(new MergeEntity { Id = deleteId, Name = "ignored", Age = 0 })
            .OnKeys()
            .WhenMatched().ThenDelete()
            .WhenNotMatched().ThenInsert()
            .Merge();

        ctx.From<IMergeEntity>().Where(x => x.Id == deleteId).Select(x => x.Id).ToList().Should().BeEmpty();
    }

    [Fact]
    public void FullMerge_NotMatchedBySource_ShouldDeleteOrphan()
    {
        var ctx = _sut.DataProvider;
        var orphanId = MergeTestKey();
        var matchedId = orphanId + 1;

        ctx.CreateInsertBuilder<IMergeEntity>().Values(new MergeEntity { Id = orphanId, Name = "orphan", Age = 1 }).Insert();
        ctx.CreateInsertBuilder<IMergeEntity>().Values(new MergeEntity { Id = matchedId, Name = "keep", Age = 1 }).Insert();

        ctx.CreateMergeBuilder<IMergeEntity>()
            .Using(new MergeEntity { Id = matchedId, Name = "updated", Age = 9 })
            .OnKeys()
            .WhenMatched().ThenUpdate()
            .WhenNotMatchedBySource().ThenDelete()
            .Merge();

        ctx.From<IMergeEntity>().Where(x => x.Id == orphanId).Select(x => x.Id).ToList().Should().BeEmpty();
        ctx.From<IMergeEntity>().Where(x => x.Id == matchedId).Select(x => x.Age).ToList().Should().ContainSingle().Which.Should().Be(9);
    }

    [Fact]
    public void BulkInsert_InsideTransaction_ShouldRollBack()
    {
        var ctx = _sut.DataProvider;
        var marker = "bulktx_" + Guid.NewGuid().ToString("N");

        using (var transaction = ((ITransactionManager)ctx).BeginTransaction())
        {
            ctx.CreateBulkInsertBuilder<IInsertEntity>().Values([new InsertEntity { Name = marker, Age = 1 }]).BulkInsert();
            transaction.Rollback();
        }

        ctx.From<IInsertEntity>().Where(x => x.Name == marker).Select(x => x.Age).ToList().Should().BeEmpty();
    }

    [SqlTable("collation_probe")]
    internal interface ICollationProbe
    {
        [Key]
        [Column("id")]
        long Id { get; set; }
        [Column("name")]
        [Collation("Latin1_General_100_BIN2")]
        string? Name { get; set; }
    }

    [Fact]
    public void ColumnCollation_ShouldApplyDeclaredBinaryCollation()
    {
        var ctx = _sut.DataProvider;
        Execute(ctx, "drop table if exists collation_probe");
        Execute(ctx, "create table collation_probe (id bigint, name varchar(50))");

        try
        {
            Execute(ctx, "insert into collation_probe (id, name) values (1, 'abc')");
            Execute(ctx, "insert into collation_probe (id, name) values (2, 'ABC')");

            ctx.From<ICollationProbe>().Where(x => x.Name == "abc").Select(x => x.Id).ToList()
                .Should().Equal(1L);
        }
        finally
        {
            Execute(ctx, "drop table if exists collation_probe");
        }
    }

    [Fact]
    public void Batch_CreateTableAs_WithTempTableName_ShouldReadTheTableInTheSameBatch()
    {
        var name = "#batch_" + Guid.NewGuid().ToString("N");
        var ctx = _sut.DataProvider;

        var rows = ctx.CreateBatchBuilder()
            .CreateTable(name, _sut.SimpleEntity.Where(x => x.Id == 1).Select(x => new { x.Id }))
            .Query(ctx.From(name).Select(t => new { Id = t.GetInt32("id") }))
            .ToList();

        rows.Should().ContainSingle();
        rows[0].Id.Should().Be(1);
    }

    [Fact]
    public void Batch_RawCreateTableAndInsert_ShouldReadTempTableInTheSameBatch()
    {
        // Issue #119: a raw side-effecting step (DDL/DML with no command model) followed by a result
        // query in one batch, with no explicit transaction, must stay on the same session so the
        // #temp table created by the first step is visible to the last one.
        var name = "#raw_" + Guid.NewGuid().ToString("N");
        var ctx = _sut.DataProvider;

        var rows = ctx.CreateBatchBuilder()
            .Raw($"create table {name} (id int not null)")
            .Raw($"insert into {name} (id) select id from simple_entity where id <= 3")
            .Query(ctx.From(name).Select(t => new { Id = t.GetInt32("id") }))
            .ToList();

        rows.Should().HaveCount(3);
        rows.Select(r => r.Id).Should().Equal(1, 2, 3);
    }

    [Fact]
    public void Batch_RawInsertExecStoredProcedure_ShouldReadTempTableInTheSameBatch()
    {
        // Issue #119, exact scenario: a stored procedure's result is spooled through a session-scoped
        // #temp table by a verbatim INSERT ... EXEC step and read by the batch's result query — all in
        // one batch, with no explicit transaction. The proc is created and dropped outside the batch.
        var ctx = _sut.DataProvider;

        using (ctx.ExecuteRaw(
            "if object_id('dbo.nextorm_batch_raw_proc','P') is not null drop procedure dbo.nextorm_batch_raw_proc;"))
        {
        }

        try
        {
            using (ctx.ExecuteRaw(
                "create procedure dbo.nextorm_batch_raw_proc as select id from simple_entity where id <= 2"))
            {
            }

            var rows = ctx.CreateBatchBuilder()
                .Raw("create table #r (id int not null)")
                .Raw("insert into #r (id) exec dbo.nextorm_batch_raw_proc")
                .Query(ctx.From("#r").Select(t => new { Id = t.GetInt32("id") }))
                .ToList();

            rows.Should().HaveCount(2);
            rows.Select(r => r.Id).Should().Equal(1, 2);
        }
        finally
        {
            using (ctx.ExecuteRaw("drop procedure if exists dbo.nextorm_batch_raw_proc"))
            {
            }
        }
    }

    [Fact]
    public void Batch_RawWithParameterInsertExec_ShouldBindParameterAndReadTempTableInTheSameBatch()
    {
        // Issue #649: the parameterized Raw overload binds `@p` by name (the ExecuteRaw path) inside
        // one batch: INSERT ... EXEC consumes the bound value, and the typed read sees the #temp
        // table in the same session.
        var proc = "dbo.nextorm_batch_raw649_proc_" + Guid.NewGuid().ToString("N");
        var ctx = _sut.DataProvider;

        using (ctx.ExecuteRaw($"if object_id('{proc}','P') is not null drop procedure {proc};"))
        {
        }

        try
        {
            using (ctx.ExecuteRaw(
                $"create procedure {proc} @p int as select id from simple_entity where id <= @p"))
            {
            }

            var rows = ctx.CreateBatchBuilder()
                .Raw("create table #r649 (id int not null)")
                .Raw($"insert into #r649 (id) exec {proc} @p", [new ProcedureParameter("p", 2)])
                .Query(ctx.From("#r649").Select(t => new { Id = t.GetInt32("id") }))
                .ToList();

            rows.Should().HaveCount(2);
            rows.Select(r => r.Id).Should().Equal(1, 2);
        }
        finally
        {
            using (ctx.ExecuteRaw($"drop procedure if exists {proc}"))
            {
            }
        }
    }

    [Fact]
    public void SqlServerStringFunctions_ShouldCompute()
    {
        var r = _sut.SimpleEntity
            .Where(x => x.Id == 1)
            .Select(x => new
            {
                Pat = SqlFunctions.SqlServer.patindex("%b%", "abc"),
                Quo = SqlFunctions.SqlServer.quotename("abc"),
                Snd = SqlFunctions.SqlServer.soundex("Robert"),
                Dif = SqlFunctions.SqlServer.difference("Robert", "Rupert"),
                Esc = SqlFunctions.SqlServer.string_escape("a\nb", "json"),
                Uni = SqlFunctions.SqlServer.unicode("A"),
                Nch = SqlFunctions.SqlServer.nchar(65),
                Fmt = SqlFunctions.SqlServer.format(42, "D6")
            })
            .First();

        r.Pat.Should().Be(2);
        r.Quo.Should().Be("[abc]");
        r.Snd.Should().Be("R163");
        r.Dif.Should().Be(4);
        r.Esc.Should().Be("a\\nb");
        r.Uni.Should().Be(65);
        r.Nch.Should().Be("A");
        r.Fmt.Should().Be("000042");
    }

    [Fact]
    public void SqlServerTrigFunctions_ShouldCompute()
    {
        // The operand is a float column cast so T-SQL does not evaluate an integer literal (DEGREES(1)
        // truncates to 57); the seed makes Id == 1, so the angle is 0.5.
        var r = _sut.SimpleEntity
            .Where(x => x.Id == 1)
            .Select(x => new
            {
                Aco = SqlFunctions.SqlServer.acos((double)x.Id / 2),
                Asi = SqlFunctions.SqlServer.asin((double)x.Id / 2),
                Ata = SqlFunctions.SqlServer.atan((double)x.Id / 2),
                Atn = SqlFunctions.SqlServer.atn2((double)x.Id, 2.0),
                Cot = SqlFunctions.SqlServer.cot((double)x.Id / 2),
                Deg = SqlFunctions.SqlServer.degrees((double)x.Id),
                Rad = SqlFunctions.SqlServer.radians((double)x.Id * 180),
                Pi = SqlFunctions.SqlServer.pi(),
                Squ = SqlFunctions.SqlServer.square((double)x.Id * 4)
            })
            .First();

        r.Aco.Should().BeApproximately(Math.Acos(0.5), 1e-12);
        r.Asi.Should().BeApproximately(Math.Asin(0.5), 1e-12);
        r.Ata.Should().BeApproximately(Math.Atan(0.5), 1e-12);
        r.Atn.Should().BeApproximately(Math.Atan2(1.0, 2.0), 1e-12);
        r.Cot.Should().BeApproximately(1.0 / Math.Tan(0.5), 1e-12);
        r.Deg.Should().BeApproximately(180.0 / Math.PI, 1e-12);
        r.Rad.Should().BeApproximately(Math.PI, 1e-12);
        r.Pi.Should().BeApproximately(Math.PI, 1e-12);
        r.Squ.Should().Be(16.0);
    }

    [Fact]
    public void SqlServerDateFunctions_ShouldCompute()
    {
        var r = _sut.ComplexEntity
            .Where(x => x.Id == 1)
            .Select(x => new
            {
                Name = SqlFunctions.SqlServer.datename("year", x.Datetime),
                Bucket = SqlFunctions.SqlServer.date_bucket("day", 1, x.Datetime)
            })
            .First();

        r.Name.Should().Be("2023");
        r.Bucket.Should().Be(new DateTime(2023, 1, 1));
    }

    [Fact]
    public void SqlServerHashBytes_ShouldReturnDigest()
    {
        var data = Encoding.UTF8.GetBytes("abc");

        var r = _sut.SimpleEntity
            .Where(x => x.Id == 1)
            .Select(x => SqlFunctions.SqlServer.hashbytes("SHA2_256", data))
            .First();

        r.Should().Equal(SHA256.HashData(data));
    }

    [Fact]
    public void SqlServerJsonConstructors_ShouldBuildJson()
    {
        var r = _sut.SimpleEntity
            .Where(x => x.Id == 1)
            .Select(x => new
            {
                Arr = SqlFunctions.SqlServer.json_array("a", 1, "b"),
                Obj = SqlFunctions.SqlServer.json_object("k", 1),
                Exists = SqlFunctions.SqlServer.json_path_exists("{\"k\":1}", "$.k")
            })
            .First();

        r.Arr.Should().Be("[\"a\",1,\"b\"]");
        r.Obj.Should().Be("{\"k\":1}");
        r.Exists.Should().BeTrue();
    }

    [Fact]
    public void OutputInto_ShouldWriteModifiedRowsIntoTable()
    {
        var ctx = _sut.DataProvider;
        var id = MergeTestKey();
        var marker = "audit_" + Guid.NewGuid().ToString("N");

        Execute(ctx, "drop table if exists output_audit");
        Execute(ctx, "create table output_audit (id int, name nvarchar(100))");

        try
        {
            ctx.CreateInsertBuilder<IMergeEntity>()
                .Values(new MergeEntity { Id = id, Name = marker, Age = 1 })
                .Returning(x => new { x.Id, x.Name })
                .OutputInto("output_audit")
                .Execute()
                .Should().Be(1);

            var audited = ctx.From("output_audit")
                .Select(t => new { Id = t.GetInt32("id"), Name = t.GetString("name") })
                .ToList();

            audited.Should().ContainSingle();
            audited[0].Id.Should().Be(id);
            audited[0].Name.Should().Be(marker);
        }
        finally
        {
            Execute(ctx, "drop table if exists output_audit");
        }
    }

    [Fact]
    public void OutputIntoThenOutput_ShouldWriteAndReturnRows()
    {
        var ctx = _sut.DataProvider;
        var id = MergeTestKey();
        var marker = "audit_" + Guid.NewGuid().ToString("N");

        Execute(ctx, "drop table if exists output_audit");
        Execute(ctx, "create table output_audit (id int, name nvarchar(100))");

        try
        {
            var returned = ctx.CreateInsertBuilder<IMergeEntity>()
                .Values(new MergeEntity { Id = id, Name = marker, Age = 1 })
                .Returning(x => new { x.Id, x.Name })
                .OutputIntoThenOutput("output_audit")
                .ToList();

            returned.Should().ContainSingle();
            returned[0].Id.Should().Be(id);
            returned[0].Name.Should().Be(marker);

            ctx.From("output_audit")
                .Select(t => new { Id = t.GetInt32("id") })
                .ToList()
                .Should().ContainSingle()
                .Which.Id.Should().Be(id);
        }
        finally
        {
            Execute(ctx, "drop table if exists output_audit");
        }
    }

    // ---- T266 (#266): live SQL Server matrix for composable DML OUTPUT --------------------------
    // Every case below runs against the real server: the capture (DECLARE ... OUTPUT ... INTO @t) and
    // the composed query are one ;-joined command, so the assertions are made on the rows the server
    // produced, never on rendered SQL (the only textual assertion, in the AC2 case, pins the four
    // per-step parameter prefixes next to the live value proof).

    [Fact]
    public void T266_Insert_ComposesCapturedRows()
    {
        _ = _sut.DataProvider; // triggers the one-time container seeding
        var connection = new T266CountingConnection(SqlServerContainer.ConnectionString);
        using IDataContext ctx = new SqlServerDataContext(connection, new DataContextBuilder());

        var first = T266Key();
        var low = first;
        var high = first + 2;
        var names = new[]
        {
            "t266-c-" + Guid.NewGuid().ToString("N"),
            "t266-a-" + Guid.NewGuid().ToString("N"),
            "t266-b-" + Guid.NewGuid().ToString("N"),
        };

        MergeEntity[] Rows() =>
        [
            new MergeEntity { Id = first, Name = names[0], Age = 10 },
            new MergeEntity { Id = first + 1, Name = names[1], Age = 11 },
            new MergeEntity { Id = first + 2, Name = names[2], Age = 12 },
        ];

        var table = "t266_naive_" + Guid.NewGuid().ToString("N")[..8];

        try
        {
            var batch = ctx.CreateBatchBuilder();
            batch.OutputIntoTableVariable(
                ctx.CreateInsertBuilder<IMergeEntity>()
                    .Values(Rows())
                    .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                "@t",
                "id int, name nvarchar(100)");

            // Projection + filter + explicit ORDER BY. The rows were inserted in c, a, b order, so only
            // an ORDER BY can produce the a, b, c sequence; the second query drops the first id.
            batch.AddQuery(batch.FromOutput<T266CapturedRow>("@t")
                .Where(r => r.Id >= low && r.Id <= high)
                .OrderBy(r => r.Name)
                .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name }));
            batch.AddQuery(batch.FromOutput<T266CapturedRow>("@t")
                .Where(r => r.Id > low)
                .OrderBy(r => r.Name)
                .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name }));

            connection.Reset();
            var composed = batch.Execute();

            // One batch = one ;-joined command = exactly one server execution and one allocated command.
            connection.Executions.Should().Be(1, "the whole capture + read-back batch is one command text");
            connection.CommandsCreated.Should().Be(1);

            var all = composed.Read<T266CapturedRow>();
            all.Select(r => r.Name).Should().Equal(names[1], names[2], names[0]);
            all.Select(r => r.Id).Should().Equal(first + 1, first + 2, first);

            var filtered = composed.Read<T266CapturedRow>();
            filtered.Select(r => r.Id).Should().Equal(first + 1, first + 2);

            // The naive equivalent: the capture as one command, then the read as a second command.
            Execute(ctx, $"delete from merge_entity where id >= {low} and id <= {high}");
            Execute(ctx, $"create table {table} (id int, name nvarchar(100))");

            connection.Reset();
            var affected = ctx.CreateInsertBuilder<IMergeEntity>()
                .Values(Rows())
                .Returning(x => new { x.Id, x.Name })
                .OutputInto(table)
                .Execute();
            var naive = ctx.From(table)
                .Where(t => t.GetInt32("id") >= low && t.GetInt32("id") <= high)
                .OrderBy(t => t.GetString("name"))
                .Select(t => new T266CapturedRow { Id = t.GetInt32("id"), Name = t.GetString("name") })
                .ToList();

            affected.Should().Be(3);
            connection.Executions.Should().Be(2, "the naive two-statement equivalent needs a second round trip");
            naive.Should().BeEquivalentTo(all, o => o.WithStrictOrdering());
        }
        finally
        {
            Execute(ctx, $"delete from merge_entity where id >= {low} and id <= {high}");
            Execute(ctx, $"drop table if exists {table}");
        }
    }

    [Fact]
    public void T266_Update_ComposesCapturedRows()
    {
        var ctx = _sut.DataProvider;
        var id = T266Key();
        var low = id;
        var high = id + 1;
        var before = "t266-upd-before-" + Guid.NewGuid().ToString("N");
        var after = "t266-upd-after-" + Guid.NewGuid().ToString("N");

        ctx.CreateInsertBuilder<IMergeEntity>().Values([
            new MergeEntity { Id = low, Name = before, Age = 1 },
            new MergeEntity { Id = high, Name = before, Age = 2 },
        ]).Insert().Should().Be(2);

        try
        {
            var batch = ctx.CreateBatchBuilder();
            batch.OutputIntoTableVariable(
                ctx.CreateUpdateBuilder<IMergeEntity>()
                    .Set(x => x.Name, after)
                    .Where(x => x.Id >= low && x.Id <= high)
                    .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                "@t",
                "id int, name nvarchar(100)");

            var captured = batch.Query(batch.FromOutput<T266CapturedRow>("@t")
                    .OrderBy(r => r.Id)
                    .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name }))
                .ToList();

            captured.Select(r => r.Id).Should().Equal(low, high);
            captured.Should().OnlyContain(r => r.Name == after);

            // The same statement's effect on the table, read back independently of the capture.
            var state = ctx.From<IMergeEntity>()
                .Where(x => x.Id >= low && x.Id <= high)
                .OrderBy(x => x.Id)
                .Select(x => x.Name)
                .ToList();
            state.Should().Equal(after, after);
        }
        finally
        {
            Execute(ctx, $"delete from merge_entity where id >= {low} and id <= {high}");
        }
    }

    [Fact]
    public void T266_Delete_ComposesCapturedRows()
    {
        var ctx = _sut.DataProvider;
        var id = T266Key();
        var low = id;
        var high = id + 1;
        var names = new[]
        {
            "t266-del-a-" + Guid.NewGuid().ToString("N"),
            "t266-del-b-" + Guid.NewGuid().ToString("N"),
        };

        ctx.CreateInsertBuilder<IMergeEntity>().Values([
            new MergeEntity { Id = low, Name = names[0], Age = 1 },
            new MergeEntity { Id = high, Name = names[1], Age = 2 },
        ]).Insert().Should().Be(2);

        try
        {
            var batch = ctx.CreateBatchBuilder();
            batch.OutputIntoTableVariable(
                ctx.CreateDeleteBuilder<IMergeEntity>()
                    .Where(x => x.Id >= low && x.Id <= high)
                    .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                "@t",
                "id int, name nvarchar(100)");

            var removed = batch.Query(batch.FromOutput<T266CapturedRow>("@t")
                    .OrderBy(r => r.Id)
                    .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name }))
                .ToList();

            // The captured rows are exactly the removed rows, values included.
            removed.Select(r => r.Id).Should().Equal(low, high);
            removed.Select(r => r.Name).Should().Equal(names);

            // And the rows really are gone.
            ctx.From<IMergeEntity>().Where(x => x.Id == low).Any().Should().BeFalse();
            ctx.From<IMergeEntity>().Where(x => x.Id == high).Any().Should().BeFalse();
        }
        finally
        {
            Execute(ctx, $"delete from merge_entity where id >= {low} and id <= {high}");
        }
    }

    [Fact]
    public void T266_Merge_ComposesCapturedRowsAndAction()
    {
        var ctx = _sut.DataProvider;
        var matchedId = T266Key();
        var insertedId = matchedId + 7; // distinct, non-adjacent key
        var before = "t266-merge-before-" + Guid.NewGuid().ToString("N");
        var mergedName = "t266-merge-updated-" + Guid.NewGuid().ToString("N");
        var insertedName = "t266-merge-inserted-" + Guid.NewGuid().ToString("N");

        ctx.CreateInsertBuilder<IMergeEntity>().Values([
            new MergeEntity { Id = matchedId, Name = before, Age = 3 },
        ]).Insert().Should().Be(1);

        try
        {
            var batch = ctx.CreateBatchBuilder();
            // $action is the leading OUTPUT expression for MERGE captures, so it lands in the first
            // declared column; the two source rows take different branches with different values.
            batch.OutputIntoTableVariable(
                ctx.CreateMergeBuilder<IMergeEntity>()
                    .Using([
                        new MergeEntity { Id = matchedId, Name = mergedName, Age = 41 },
                        new MergeEntity { Id = insertedId, Name = insertedName, Age = 42 },
                    ])
                    .OnKeys()
                    .WhenMatchedUpdate()
                    .WhenNotMatchedInsert()
                    .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                "@t",
                "action nvarchar(10), id int, name nvarchar(100)");

            var rows = batch.Query(batch.FromOutputTable("@t")
                    .OrderBy(t => t["action"].AsString)
                    .Select(t => new T266MergeActionRow
                    {
                        Action = t["action"].AsString,
                        Id = t["id"].AsInt,
                        Name = t["name"].AsString,
                    }))
                .ToList();

            rows.Should().HaveCount(2);
            rows.Select(r => r.Action).Should().BeEquivalentTo(["INSERT", "UPDATE"]);

            // The values are distinct per branch, so an action swapped between the rows cannot pass.
            var updateRow = rows.Single(r => r.Action == "UPDATE");
            updateRow.Id.Should().Be(matchedId);
            updateRow.Name.Should().Be(mergedName);

            var insertRow = rows.Single(r => r.Action == "INSERT");
            insertRow.Id.Should().Be(insertedId);
            insertRow.Name.Should().Be(insertedName);

            mergedName.Should().NotBe(insertedName);
            mergedName.Should().NotBe(before);
            insertedName.Should().NotBe(before);

            // The merged table state matches both branches.
            ctx.From<IMergeEntity>().Where(x => x.Id == matchedId).Select(x => x.Name).First().Should().Be(mergedName);
            ctx.From<IMergeEntity>().Where(x => x.Id == insertedId).Select(x => x.Name).First().Should().Be(insertedName);
        }
        finally
        {
            Execute(ctx, $"delete from merge_entity where id = {matchedId} or id = {insertedId}");
        }
    }

    [Fact]
    public void T266_EmptyAndManyRows_AreMaterialized()
    {
        var ctx = _sut.DataProvider;
        var missing = T266Key();
        var key = T266Key();
        var manyFirstId = key + 1;
        var nullNameId = key + 2;
        var manyNames = new[]
        {
            "t266-many-a-" + Guid.NewGuid().ToString("N"),
            null,
            "t266-many-c-" + Guid.NewGuid().ToString("N"),
        };

        try
        {
            // Zero rows: the DML matches nothing, so the capture is empty and no phantom row appears.
            var emptyBatch = ctx.CreateBatchBuilder();
            emptyBatch.OutputIntoTableVariable(
                ctx.CreateUpdateBuilder<IMergeEntity>()
                    .Set(x => x.Name, "t266-empty")
                    .Where(x => x.Id == missing)
                    .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                "@t",
                "id int, name nvarchar(100)");
            emptyBatch.AddQuery(emptyBatch.FromOutput<T266CapturedRow>("@t")
                .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name }));

            var empty = emptyBatch.Execute();
            empty.Read<T266CapturedRow>().Should().BeEmpty("a zero-row capture must not materialise a phantom row");

            // One row.
            var singleBatch = ctx.CreateBatchBuilder();
            singleBatch.OutputIntoTableVariable(
                ctx.CreateInsertBuilder<IMergeEntity>()
                    .Values(new MergeEntity { Id = key, Name = "t266-single-" + Guid.NewGuid().ToString("N"), Age = 1 })
                    .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                "@t",
                "id int, name nvarchar(100)");

            var single = singleBatch.Query(singleBatch.FromOutput<T266CapturedRow>("@t")
                    .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name }))
                .ToList();

            single.Should().ContainSingle();
            single[0].Id.Should().Be(key);

            // Many rows (>= 3), one of them carrying a NULL in the nullable column.
            var manyBatch = ctx.CreateBatchBuilder();
            manyBatch.OutputIntoTableVariable(
                ctx.CreateInsertBuilder<IMergeEntity>()
                    .Values([
                        new MergeEntity { Id = manyFirstId, Name = manyNames[0], Age = 1 },
                        new MergeEntity { Id = nullNameId, Name = null, Age = 2 },
                        new MergeEntity { Id = key + 3, Name = manyNames[2], Age = 3 },
                    ])
                    .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                "@t",
                "id int, name nvarchar(100)");

            var many = manyBatch.Query(manyBatch.FromOutput<T266CapturedRow>("@t")
                    .OrderBy(r => r.Id)
                    .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name }))
                .ToList();

            many.Should().HaveCount(3);
            many.Select(r => r.Id).Should().Equal(manyFirstId, nullNameId, key + 3);
            many.Single(r => r.Id == nullNameId).Name.Should().BeNull("a captured SQL NULL stays null, not the default value");
            many.Count(r => r.Name is null).Should().Be(1);
        }
        finally
        {
            Execute(ctx, $"delete from merge_entity where id >= {key} and id <= {key + 3}");
        }
    }

    [Fact]
    public void T266_ParametersAndTwoCaptures_DoNotCollide()
    {
        var ctx = _sut.DataProvider;
        var firstName = "t266-param-one-" + Guid.NewGuid().ToString("N");
        var secondName = "t266-param-two-" + Guid.NewGuid().ToString("N");
        var seedName = "t266-param-seed-" + Guid.NewGuid().ToString("N");
        var sentinelName = "t346-sentinel-" + Guid.NewGuid().ToString("N");
        var (idA, idB, idC, sentinelId) = T346SeedOwnedRows(ctx, seedName, sentinelName);

        try
        {
            // Both captures and both reads bind a closure member with the SAME logical name ('min') and a
            // different value: idA (capture 1), idB (capture 2), idC (read 1), idC (read 2). The batch
            // gives every step its own @b{i}_ prefix, so the four bindings stay four distinct values.
            // Each CAPTURE is bounded by this test's own window top (idC): a row above the window is
            // neither captured into @t/@u nor mutated by the captures (#346). That capture bound is the
            // causal fix, so the reads stay open above: they filter @t/@u by their own value only, which
            // keeps them from masking an over-capture that the capture bound is supposed to prevent.
            void CaptureWithin(IDataContext database, BatchBuilder batch, string variable, int value, string newName)
            {
                var min = value;
                batch.OutputIntoTableVariable(
                    database.CreateUpdateBuilder<IMergeEntity>()
                        .Set(x => x.Name, newName)
                        .Where(x => x.Id >= min && x.Id <= idC)
                        .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                    variable,
                    "id int, name nvarchar(100)");
            }

            void ReadWithin(BatchBuilder batch, string variable, int value)
            {
                var min = value;
                batch.AddQuery(batch.FromOutput<T266CapturedRow>(variable)
                    .Where(r => r.Id >= min)
                    .OrderBy(r => r.Id)
                    .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name }));
            }

            var batch = ctx.CreateBatchBuilder();
            CaptureWithin(ctx, batch, "@t", idA, firstName);
            CaptureWithin(ctx, batch, "@u", idB, secondName);
            ReadWithin(batch, "@t", idC);
            ReadWithin(batch, "@u", idC);

            var sql = batch.ToSql();
            foreach (var prefix in new[] { "@b0_min", "@b1_min", "@b2_min", "@b3_min" })
                sql.Should().Contain(prefix);

            var result = batch.Execute();
            result.ResultSetCount.Should().Be(2);

            // Read 1 (@t, all three rows captured with firstName) filtered by its own idC binding.
            // A leaked value changes the row count: idA -> 3 rows, idB -> 2 rows, correct -> 1 row.
            var fromFirst = result.Read<T266CapturedRow>();
            fromFirst.Select(r => r.Id).Should().Equal(idC);
            fromFirst[0].Name.Should().Be(firstName);

            // Read 2 (@u, the two rows captured with secondName) with its own idC binding.
            var fromSecond = result.Read<T266CapturedRow>();
            fromSecond.Select(r => r.Id).Should().Equal(idC);
            fromSecond[0].Name.Should().Be(secondName);

            // The mutation filters used the per-step values too: capture 1 started at idA, capture 2 at
            // idB, so idA keeps firstName while idB/idC end on secondName.
            var state = ctx.From<IMergeEntity>()
                .Where(x => x.Id >= idA && x.Id <= idC)
                .OrderBy(x => x.Id)
                .Select(x => x.Name)
                .ToList();
            state.Should().Equal(firstName, secondName, secondName);

            // One owned sentinel strictly above the window: the bounded captures cannot reach it, so it
            // survives with its own name instead of being renamed by a capture (#346).
            T346AssertSentinelUntouched(ctx, sentinelId, sentinelName);
        }
        finally
        {
            T346CleanupOwnedRows(ctx, idA, idB, idC, sentinelId);
        }
    }

    /// <summary>
    /// A T346-local key: the scenario needs three consecutive ids plus a sentinel 5 000 above them, so the
    /// upper bound keeps that headroom instead of <c>T266Key</c>'s <see cref="int.MaxValue"/> - 64.
    /// </summary>
    private static int T346Key() => Random.Shared.Next(1_000_000, 2_000_000_000);

    /// <summary>
    /// Seeds the rows one T346 scenario owns — three consecutive ids inside the captured window plus one
    /// sentinel strictly above it — after clearing residue in the same ids, and returns their ids.
    /// </summary>
    private static (int IdA, int IdB, int IdC, int SentinelId) T346SeedOwnedRows(
        IDataContext ctx, string seedName, string sentinelName)
    {
        var idA = T346Key();
        var idB = idA + 1;
        var idC = idA + 2;
        var sentinelId = idC + 5_000;

        Execute(ctx, $"delete from merge_entity where id in ({idA}, {idB}, {idC}, {sentinelId})");
        ctx.CreateInsertBuilder<IMergeEntity>().Values([
            new MergeEntity { Id = idA, Name = seedName, Age = 1 },
            new MergeEntity { Id = idB, Name = seedName, Age = 2 },
            new MergeEntity { Id = idC, Name = seedName, Age = 3 },
            new MergeEntity { Id = sentinelId, Name = sentinelName, Age = 4 },
        ]).Insert().Should().Be(4);

        return (idA, idB, idC, sentinelId);
    }

    /// <summary>
    /// Asserts the out-of-range sentinel is still present under the name it was seeded with: a capture
    /// bounded by the scenario's own window cannot reach it, so nothing renames it.
    /// </summary>
    private static void T346AssertSentinelUntouched(IDataContext ctx, int sentinelId, string sentinelName)
    {
        var rows = ctx.From<IMergeEntity>()
            .Where(x => x.Id == sentinelId)
            .Select(x => new T266CapturedRow { Id = x.Id, Name = x.Name })
            .ToList();

        rows.Should().HaveCount(1, "the out-of-range sentinel row is still there");
        rows[0].Name.Should().Be(sentinelName, "the bounded captures never reach above the scenario's window");
    }

    /// <summary>Removes every row the scenario owns (sentinel included) and fails if any is left.</summary>
    private static void T346CleanupOwnedRows(IDataContext ctx, int idA, int idB, int idC, int sentinelId)
    {
        Execute(ctx, $"delete from merge_entity where id in ({idA}, {idB}, {idC}, {sentinelId})");

        var windowLeft = ctx.From<IMergeEntity>()
            .Where(x => x.Id >= idA && x.Id <= idC)
            .Select(x => x.Id)
            .ToList();
        var sentinelLeft = ctx.From<IMergeEntity>()
            .Where(x => x.Id == sentinelId)
            .Select(x => x.Id)
            .ToList();

        windowLeft.Should().BeEmpty("the scenario's own window rows are removed");
        sentinelLeft.Should().BeEmpty("the scenario's own sentinel row is removed");
    }

    private static BatchPlan T346RenderPlan(IDataContext ctx, BatchBuilder batch)
        => ((IBatchExecutor)ctx).RenderBatch((IReadOnlyList<BatchStepSpec>)typeof(BatchBuilder)
            .GetField("_steps", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(batch)!);

    private static long T346BoundValue(BatchStatement statement, string parameterName)
    {
        var parameter = statement.Parameters.SingleOrDefault(p => p.Name == parameterName);
        parameter.Should().NotBeNull("the rendered SQL binds '@{0}'", parameterName);
        return Convert.ToInt64(parameter!.Value);
    }

    private static void T346Dump(string message)
        => TestContext.Current.TestOutputHelper?.WriteLine(message);

    // ---- T346 (#346) ownership-bounded capture/read matrix ---------------------------------------
    //
    // Every scenario owns exactly four merge_entity rows: three consecutive ids inside the captured
    // window (idA, idB, idC) and one sentinel strictly above it. Every predicate — capture and read — is
    // bounded by the window's own top (idC), so a foreign row in the table can neither enter a captured
    // table variable nor be mutated by a capture, and the sentinel proves it. The binding question stays
    // observable: a read that leaked the previous capture's value sees 3 rows instead of 1 (idA) or 2
    // instead of 1 (idB), because the window holds exactly those rows.

    /// <summary>
    /// #346 matrix 2 (control): the same two-capture/two-read topology with DISTINCT closure names, so the
    /// per-step prefixes differ by construction. Correct bindings must still give one row per read.
    /// </summary>
    [Fact]
    public void T346_TwoCapturesTwoReads_DifferentClosureNames_DoNotCollide()
    {
        var ctx = _sut.DataProvider;
        var firstName = "t346-param-one-" + Guid.NewGuid().ToString("N");
        var secondName = "t346-param-two-" + Guid.NewGuid().ToString("N");
        var seedName = "t346-param-seed-" + Guid.NewGuid().ToString("N");
        var sentinelName = "t346-sentinel-" + Guid.NewGuid().ToString("N");
        var (idA, idB, idC, sentinelId) = T346SeedOwnedRows(ctx, seedName, sentinelName);

        try
        {
            var minA = idA;
            var minB = idB;
            var readMin1 = idC;
            var readMin2 = idC;

            var batch = ctx.CreateBatchBuilder();
            batch.OutputIntoTableVariable(
                ctx.CreateUpdateBuilder<IMergeEntity>()
                    .Set(x => x.Name, firstName)
                    .Where(x => x.Id >= minA && x.Id <= idC)
                    .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                "@t",
                "id int, name nvarchar(100)");
            batch.OutputIntoTableVariable(
                ctx.CreateUpdateBuilder<IMergeEntity>()
                    .Set(x => x.Name, secondName)
                    .Where(x => x.Id >= minB && x.Id <= idC)
                    .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                "@u",
                "id int, name nvarchar(100)");
            batch.AddQuery(batch.FromOutput<T266CapturedRow>("@t")
                .Where(r => r.Id >= readMin1 && r.Id <= idC)
                .OrderBy(r => r.Id)
                .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name }));
            batch.AddQuery(batch.FromOutput<T266CapturedRow>("@u")
                .Where(r => r.Id >= readMin2 && r.Id <= idC)
                .OrderBy(r => r.Id)
                .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name }));

            var sql = batch.ToSql();
            foreach (var prefix in new[] { "@b0_minA", "@b1_minB", "@b2_readMin1", "@b3_readMin2" })
                sql.Should().Contain(prefix);

            var result = batch.Execute();
            result.ResultSetCount.Should().Be(2);

            var fromFirst = result.Read<T266CapturedRow>();
            fromFirst.Select(r => r.Id).Should().Equal(idC);
            fromFirst[0].Name.Should().Be(firstName);

            var fromSecond = result.Read<T266CapturedRow>();
            fromSecond.Select(r => r.Id).Should().Equal(idC);
            fromSecond[0].Name.Should().Be(secondName);

            var state = ctx.From<IMergeEntity>()
                .Where(x => x.Id >= idA && x.Id <= idC)
                .OrderBy(x => x.Id)
                .Select(x => x.Name)
                .ToList();
            state.Should().Equal(firstName, secondName, secondName);

            T346AssertSentinelUntouched(ctx, sentinelId, sentinelName);
        }
        finally
        {
            T346CleanupOwnedRows(ctx, idA, idB, idC, sentinelId);
        }
    }

    /// <summary>
    /// #346 matrix 3: three captures and three reads, all with the SAME closure name and three distinct
    /// thresholds. Each read must see exactly the rows its own capture kept, with that capture's name.
    /// </summary>
    [Fact]
    public void T346_ThreeCapturesThreeReads_DoNotCollide()
    {
        var ctx = _sut.DataProvider;
        var firstName = "t346-param-one-" + Guid.NewGuid().ToString("N");
        var secondName = "t346-param-two-" + Guid.NewGuid().ToString("N");
        var thirdName = "t346-param-three-" + Guid.NewGuid().ToString("N");
        var seedName = "t346-param-seed-" + Guid.NewGuid().ToString("N");
        var sentinelName = "t346-sentinel-" + Guid.NewGuid().ToString("N");
        var (idA, idB, idC, sentinelId) = T346SeedOwnedRows(ctx, seedName, sentinelName);

        try
        {
            void CaptureWithin(IDataContext database, BatchBuilder batch, string variable, int value, string newName)
            {
                var min = value;
                batch.OutputIntoTableVariable(
                    database.CreateUpdateBuilder<IMergeEntity>()
                        .Set(x => x.Name, newName)
                        .Where(x => x.Id >= min && x.Id <= idC)
                        .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                    variable,
                    "id int, name nvarchar(100)");
            }

            void ReadWithin(BatchBuilder batch, string variable, int value)
            {
                var min = value;
                batch.AddQuery(batch.FromOutput<T266CapturedRow>(variable)
                    .Where(r => r.Id >= min && r.Id <= idC)
                    .OrderBy(r => r.Id)
                    .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name }));
            }

            var batch = ctx.CreateBatchBuilder();
            CaptureWithin(ctx, batch, "@t", idA, firstName);
            CaptureWithin(ctx, batch, "@u", idB, secondName);
            CaptureWithin(ctx, batch, "@v", idC, thirdName);
            ReadWithin(batch, "@t", idA);
            ReadWithin(batch, "@u", idB);
            ReadWithin(batch, "@v", idC);

            var sql = batch.ToSql();
            foreach (var prefix in new[] { "@b0_min", "@b1_min", "@b2_min", "@b3_min", "@b4_min", "@b5_min" })
                sql.Should().Contain(prefix);

            var result = batch.Execute();
            result.ResultSetCount.Should().Be(3);

            // @t holds the rows capture 1 renamed — all three, all with firstName.
            var fromT = result.Read<T266CapturedRow>();
            fromT.Select(r => r.Id).Should().Equal(idA, idB, idC);
            fromT.Select(r => r.Name).Should().Equal(firstName, firstName, firstName);

            // @u holds the rows capture 2 renamed — idB and idC, with secondName.
            var fromU = result.Read<T266CapturedRow>();
            fromU.Select(r => r.Id).Should().Equal(idB, idC);
            fromU.Select(r => r.Name).Should().Equal(secondName, secondName);

            // @v holds exactly one row: idC, with thirdName.
            var fromV = result.Read<T266CapturedRow>();
            fromV.Select(r => r.Id).Should().Equal(idC);
            fromV.Select(r => r.Name).Should().Equal(thirdName);

            T346AssertSentinelUntouched(ctx, sentinelId, sentinelName);
        }
        finally
        {
            T346CleanupOwnedRows(ctx, idA, idB, idC, sentinelId);
        }
    }

    /// <summary>
    /// #346 matrix 4: one capture with one captured value and one read whose predicate uses TWO distinct
    /// captured values. Both read parameters must carry their own value and appear exactly once.
    /// </summary>
    [Fact]
    public void T346_ReadWithTwoParameters_AndCaptureWithOne()
    {
        var ctx = _sut.DataProvider;
        var firstName = "t346-param-one-" + Guid.NewGuid().ToString("N");
        var seedName = "t346-param-seed-" + Guid.NewGuid().ToString("N");
        var sentinelName = "t346-sentinel-" + Guid.NewGuid().ToString("N");
        var (idA, idB, idC, sentinelId) = T346SeedOwnedRows(ctx, seedName, sentinelName);

        try
        {
            var min = idA;
            var lo = idB;
            var hi = idC;

            var batch = ctx.CreateBatchBuilder();
            batch.OutputIntoTableVariable(
                ctx.CreateUpdateBuilder<IMergeEntity>()
                    .Set(x => x.Name, firstName)
                    .Where(x => x.Id >= min && x.Id <= idC)
                    .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                "@t",
                "id int, name nvarchar(100)");
            batch.AddQuery(batch.FromOutput<T266CapturedRow>("@t")
                .Where(r => r.Id >= lo && r.Id <= hi)
                .OrderBy(r => r.Id)
                .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name }));

            var sql = batch.ToSql();
            foreach (var prefix in new[] { "@b0_min", "@b1_lo", "@b1_hi" })
                sql.Should().Contain(prefix);

            var plan = T346RenderPlan(ctx, batch);
            plan.Statements.Should().HaveCount(2);
            var readParameters = plan.Statements[1].Parameters;
            readParameters.Count(p => p.Name == "b1_lo").Should().Be(1, "the read binds 'lo' once");
            readParameters.Count(p => p.Name == "b1_hi").Should().Be(1, "the read binds 'hi' once");
            T346BoundValue(plan.Statements[1], "b1_lo").Should().Be((long)idB);
            T346BoundValue(plan.Statements[1], "b1_hi").Should().Be((long)idC);

            var result = batch.Execute();
            result.ResultSetCount.Should().Be(1);

            var rows = result.Read<T266CapturedRow>();
            rows.Select(r => r.Id).Should().Equal(idB, idC);
            rows.Select(r => r.Name).Should().Equal(firstName, firstName);

            T346AssertSentinelUntouched(ctx, sentinelId, sentinelName);
        }
        finally
        {
            T346CleanupOwnedRows(ctx, idA, idB, idC, sentinelId);
        }
    }

    /// <summary>
    /// #346 matrix 5: the reads run in the opposite order to their captures. The association must follow
    /// each read's own value and table variable, not its position: result set 1 is <c>@u</c>'s two rows
    /// (secondName), result set 2 is <c>@t</c>'s single row (firstName).
    /// </summary>
    [Fact]
    public void T346_ReadsInReverseOrder_DoNotCollide()
    {
        var ctx = _sut.DataProvider;
        var firstName = "t346-param-one-" + Guid.NewGuid().ToString("N");
        var secondName = "t346-param-two-" + Guid.NewGuid().ToString("N");
        var seedName = "t346-param-seed-" + Guid.NewGuid().ToString("N");
        var sentinelName = "t346-sentinel-" + Guid.NewGuid().ToString("N");
        var (idA, idB, idC, sentinelId) = T346SeedOwnedRows(ctx, seedName, sentinelName);

        try
        {
            void CaptureWithin(IDataContext database, BatchBuilder batch, string variable, int value, string newName)
            {
                var min = value;
                batch.OutputIntoTableVariable(
                    database.CreateUpdateBuilder<IMergeEntity>()
                        .Set(x => x.Name, newName)
                        .Where(x => x.Id >= min && x.Id <= idC)
                        .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                    variable,
                    "id int, name nvarchar(100)");
            }

            void ReadWithin(BatchBuilder batch, string variable, int value)
            {
                var min = value;
                batch.AddQuery(batch.FromOutput<T266CapturedRow>(variable)
                    .Where(r => r.Id >= min && r.Id <= idC)
                    .OrderBy(r => r.Id)
                    .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name }));
            }

            var batch = ctx.CreateBatchBuilder();
            CaptureWithin(ctx, batch, "@t", idA, firstName);
            CaptureWithin(ctx, batch, "@u", idB, secondName);
            ReadWithin(batch, "@u", idB);
            ReadWithin(batch, "@t", idC);

            var sql = batch.ToSql();
            foreach (var prefix in new[] { "@b0_min", "@b1_min", "@b2_min", "@b3_min" })
                sql.Should().Contain(prefix);

            var result = batch.Execute();
            result.ResultSetCount.Should().Be(2);

            // Result set 1 is the read of @u with its own idB: two rows captured with secondName.
            var fromU = result.Read<T266CapturedRow>();
            fromU.Select(r => r.Id).Should().Equal(idB, idC);
            fromU.Select(r => r.Name).Should().Equal(secondName, secondName);

            // Result set 2 is the read of @t with idC: exactly the last window row, captured by capture 1.
            var fromT = result.Read<T266CapturedRow>();
            fromT.Select(r => r.Id).Should().Equal(idC);
            fromT.Select(r => r.Name).Should().Equal(firstName);

            T346AssertSentinelUntouched(ctx, sentinelId, sentinelName);
        }
        finally
        {
            T346CleanupOwnedRows(ctx, idA, idB, idC, sentinelId);
        }
    }

    /// <summary>
    /// #346 matrix 6: one capture read twice with two different thresholds. The two reads of the same
    /// table variable must keep their own bindings (3 rows at idA, 2 rows at idB).
    /// </summary>
    [Fact]
    public void T346_OneCaptureTwoReads_DoNotCollide()
    {
        var ctx = _sut.DataProvider;
        var firstName = "t346-param-one-" + Guid.NewGuid().ToString("N");
        var seedName = "t346-param-seed-" + Guid.NewGuid().ToString("N");
        var sentinelName = "t346-sentinel-" + Guid.NewGuid().ToString("N");
        var (idA, idB, idC, sentinelId) = T346SeedOwnedRows(ctx, seedName, sentinelName);

        try
        {
            void CaptureWithin(IDataContext database, BatchBuilder batch, string variable, int value, string newName)
            {
                var min = value;
                batch.OutputIntoTableVariable(
                    database.CreateUpdateBuilder<IMergeEntity>()
                        .Set(x => x.Name, newName)
                        .Where(x => x.Id >= min && x.Id <= idC)
                        .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                    variable,
                    "id int, name nvarchar(100)");
            }

            var batch = ctx.CreateBatchBuilder();
            CaptureWithin(ctx, batch, "@t", idA, firstName);

            var firstMin = idA;
            var secondMin = idB;
            batch.AddQuery(batch.FromOutput<T266CapturedRow>("@t")
                .Where(r => r.Id >= firstMin && r.Id <= idC)
                .OrderBy(r => r.Id)
                .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name }));
            batch.AddQuery(batch.FromOutput<T266CapturedRow>("@t")
                .Where(r => r.Id >= secondMin && r.Id <= idC)
                .OrderBy(r => r.Id)
                .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name }));

            var sql = batch.ToSql();
            foreach (var prefix in new[] { "@b0_min", "@b1_firstMin", "@b2_secondMin" })
                sql.Should().Contain(prefix);

            var result = batch.Execute();
            result.ResultSetCount.Should().Be(2);

            // Read 1 at idA sees all three captured rows; read 2 at idB sees the last two.
            var fromFirst = result.Read<T266CapturedRow>();
            fromFirst.Select(r => r.Id).Should().Equal(idA, idB, idC);
            fromFirst.Select(r => r.Name).Should().Equal(firstName, firstName, firstName);

            var fromSecond = result.Read<T266CapturedRow>();
            fromSecond.Select(r => r.Id).Should().Equal(idB, idC);
            fromSecond.Select(r => r.Name).Should().Equal(firstName, firstName);

            T346AssertSentinelUntouched(ctx, sentinelId, sentinelName);
        }
        finally
        {
            T346CleanupOwnedRows(ctx, idA, idB, idC, sentinelId);
        }
    }

    /// <summary>
    /// #346 matrix 7: two captures and ONE read. The read must see <c>@t</c>'s rows through its own idC
    /// binding, and both capture mutations must land on their own ranges in the final entity state.
    /// </summary>
    [Fact]
    public void T346_TwoCapturesOneRead_DoNotCollide()
    {
        var ctx = _sut.DataProvider;
        var firstName = "t346-param-one-" + Guid.NewGuid().ToString("N");
        var secondName = "t346-param-two-" + Guid.NewGuid().ToString("N");
        var seedName = "t346-param-seed-" + Guid.NewGuid().ToString("N");
        var sentinelName = "t346-sentinel-" + Guid.NewGuid().ToString("N");
        var (idA, idB, idC, sentinelId) = T346SeedOwnedRows(ctx, seedName, sentinelName);

        try
        {
            void CaptureWithin(IDataContext database, BatchBuilder batch, string variable, int value, string newName)
            {
                var min = value;
                batch.OutputIntoTableVariable(
                    database.CreateUpdateBuilder<IMergeEntity>()
                        .Set(x => x.Name, newName)
                        .Where(x => x.Id >= min && x.Id <= idC)
                        .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                    variable,
                    "id int, name nvarchar(100)");
            }

            void ReadWithin(BatchBuilder batch, string variable, int value)
            {
                var min = value;
                batch.AddQuery(batch.FromOutput<T266CapturedRow>(variable)
                    .Where(r => r.Id >= min && r.Id <= idC)
                    .OrderBy(r => r.Id)
                    .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name }));
            }

            var batch = ctx.CreateBatchBuilder();
            CaptureWithin(ctx, batch, "@t", idA, firstName);
            CaptureWithin(ctx, batch, "@u", idB, secondName);
            ReadWithin(batch, "@t", idC);

            var sql = batch.ToSql();
            foreach (var prefix in new[] { "@b0_min", "@b1_min", "@b2_min" })
                sql.Should().Contain(prefix);

            var result = batch.Execute();
            result.ResultSetCount.Should().Be(1);

            var rows = result.Read<T266CapturedRow>();
            rows.Select(r => r.Id).Should().Equal(idC);
            rows.Select(r => r.Name).Should().Equal(firstName);

            var state = ctx.From<IMergeEntity>()
                .Where(x => x.Id >= idA && x.Id <= idC)
                .OrderBy(x => x.Id)
                .Select(x => x.Name)
                .ToList();
            state.Should().Equal(firstName, secondName, secondName);

            T346AssertSentinelUntouched(ctx, sentinelId, sentinelName);
        }
        finally
        {
            T346CleanupOwnedRows(ctx, idA, idB, idC, sentinelId);
        }
    }

    [Fact]
    public void T266_TableAliasAndTypedSources_Agree()
    {
        var ctx = _sut.DataProvider;
        // simple_entity is seeded with 1..10, so captured ids 1 and 2 really match the join target.
        var ids = new[] { 1, 2 };
        var names = new[]
        {
            "t266-source-a-" + Guid.NewGuid().ToString("N"),
            "t266-source-b-" + Guid.NewGuid().ToString("N"),
        };

        Execute(ctx, "delete from merge_entity where id in (1, 2)");

        try
        {
            var batch = ctx.CreateBatchBuilder();
            batch.OutputIntoTableVariable(
                ctx.CreateInsertBuilder<IMergeEntity>()
                    .Values([
                        new MergeEntity { Id = ids[0], Name = names[0], Age = 1 },
                        new MergeEntity { Id = ids[1], Name = names[1], Age = 2 },
                    ])
                    .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                "@t",
                "id int, name nvarchar(100)");

            var typed = batch.FromOutput<T266CapturedRow>("@t")
                .OrderBy(r => r.Id)
                .Select(r => new T266IdNameRow { Id = r.Id, Name = r.Name });
            var alias = batch.FromOutputTable("@t")
                .OrderBy(t => t["id"].AsInt)
                .Select(t => new T266IdNameRow { Id = t["id"].AsInt, Name = t.GetString("name") });
            var joined = batch.FromOutputTable("@t")
                .Join(ctx.From<ISimpleEntity>(), (t, s) => t["id"].AsInt == s.Id)
                .Select(p => new T266JoinRow { Id = p.Item1["id"].AsInt, SimpleId = p.Item2.Id });

            var result = batch.AddQuery(typed).AddQuery(alias).AddQuery(joined).Execute();

            var typedRows = result.Read<T266IdNameRow>();
            var aliasRows = result.Read<T266IdNameRow>();
            var joinRows = result.Read<T266JoinRow>();

            // Both sources describe the same captured rows, values included.
            typedRows.Select(r => (r.Id, r.Name)).Should().Equal(aliasRows.Select(r => (r.Id, r.Name)));
            typedRows.Select(r => r.Id).Should().Equal(ids);
            aliasRows.Select(r => r.Name).Should().Equal(names);

            // The join runs through the alias source and matches both captured ids against simple_entity.
            joinRows.Should().HaveCount(2);
            joinRows.Select(r => r.Id).Should().BeEquivalentTo(ids);
            joinRows.Should().OnlyContain(r => r.SimpleId == r.Id);
        }
        finally
        {
            Execute(ctx, "delete from merge_entity where id in (1, 2)");
        }
    }

    [Fact]
    public async Task T266_SyncAndAsync_Agree()
    {
        var ctx = _sut.DataProvider;
        var id = T266Key();
        var low = id;
        var high = id + 1;
        var name = "t266-sync-" + Guid.NewGuid().ToString("N");
        var rows = new[]
        {
            new MergeEntity { Id = low, Name = name, Age = 1 },
            new MergeEntity { Id = high, Name = name, Age = 2 },
        };

        BatchBuilder Capture()
        {
            var batch = ctx.CreateBatchBuilder();
            batch.OutputIntoTableVariable(
                ctx.CreateInsertBuilder<IMergeEntity>()
                    .Values(rows)
                    .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                "@t",
                "id int, name nvarchar(100)");
            return batch;
        }

        QueryCommand<T266CapturedRow> Read(BatchBuilder batch)
            => batch.FromOutput<T266CapturedRow>("@t")
                .OrderBy(r => r.Id)
                .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name });

        void Clean() => Execute(ctx, $"delete from merge_entity where id >= {low} and id <= {high}");

        try
        {
            // Arm 1/2: Execute() + Read (the materialised list) and ExecuteAsync() + Read, with the
            // driver's affected-row total observed on both.
            var syncBatch = Capture();
            syncBatch.AddQuery(Read(syncBatch));
            var syncResult = syncBatch.Execute();
            var syncRows = syncResult.Read<T266CapturedRow>().ToList();
            Clean();

            var asyncBatch = Capture();
            asyncBatch.AddQuery(Read(asyncBatch));
            var asyncResult = await asyncBatch.ExecuteAsync(TestContext.Current.CancellationToken);
            var asyncRows = asyncResult.Read<T266CapturedRow>().ToList();
            Clean();

            // Arm 3/4: the single-result terminal in both shapes, ToList() and ToListAsync().
            var syncTerminal = Capture();
            var syncListed = syncTerminal.Query(Read(syncTerminal)).ToList();
            Clean();

            var asyncTerminal = Capture();
            var asyncListed = await asyncTerminal.Query(Read(asyncTerminal))
                .ToListAsync(TestContext.Current.CancellationToken);
            Clean();

            var expected = new (int Id, string? Name)[] { (low, name), (high, name) };
            syncRows.Select(r => (r.Id, r.Name)).Should().Equal(expected);
            asyncRows.Select(r => (r.Id, r.Name)).Should().Equal(expected);
            syncListed.Select(r => (r.Id, r.Name)).Should().Equal(expected);
            asyncListed.Select(r => (r.Id, r.Name)).Should().Equal(expected);

            asyncResult.RecordsAffected.Should().Be(
                syncResult.RecordsAffected, "the sync and async forms report the same affected-row total");
        }
        finally
        {
            Clean();
        }
    }

    [Fact]
    public async Task T266_Cancellation_IsObserved()
    {
        var ctx = _sut.DataProvider;
        var id = T266Key();
        var name = "t266-cancel-" + Guid.NewGuid().ToString("N");

        // A capture-only batch, so both the multi-result terminal and the single-result terminal can be
        // built from the same shape.
        BatchBuilder Capture()
        {
            var batch = ctx.CreateBatchBuilder();
            batch.OutputIntoTableVariable(
                ctx.CreateInsertBuilder<IMergeEntity>()
                    .Values(new MergeEntity { Id = id, Name = name, Age = 1 })
                    .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name }),
                "@t",
                "id int, name nvarchar(100)");
            return batch;
        }

        static QueryCommand<T266CapturedRow> Read(BatchBuilder batch)
            => batch.FromOutput<T266CapturedRow>("@t")
                .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name });

        try
        {
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();

            // An already-cancelled token must surface as cancellation, never as a silent success.
            // TaskCanceledException derives from OperationCanceledException, so both are accepted.
            var multi = Capture();
            multi.AddQuery(Read(multi));
            await FluentActions.Invoking(() => multi.ExecuteAsync(cancelled.Token))
                .Should().ThrowAsync<OperationCanceledException>();

            var single = Capture();
            await FluentActions.Invoking(() => single.Query(Read(single)).ToListAsync(cancelled.Token))
                .Should().ThrowAsync<OperationCanceledException>();
        }
        finally
        {
            Execute(ctx, $"delete from merge_entity where id = {id}");
        }
    }

    [Fact]
    public async Task T266_StandaloneSource_IsRejectedBeforeExecution()
    {
        _ = _sut.DataProvider; // triggers the one-time container seeding
        var connection = new T266CountingConnection(SqlServerContainer.ConnectionString);
        using IDataContext ctx = new SqlServerDataContext(connection, new DataContextBuilder());

        var id = T266Key();

        InsertReturningBuilder<IMergeEntity, T266CapturedRow> Mutation() =>
            ctx.CreateInsertBuilder<IMergeEntity>()
                .Values(new MergeEntity { Id = id, Name = "t266-refused-" + Guid.NewGuid().ToString("N"), Age = 1 })
                .Returning(x => new T266CapturedRow { Id = x.Id, Name = x.Name });

        var batch = ctx.CreateBatchBuilder();
        batch.OutputIntoTableVariable(Mutation(), "@t", "id int, name nvarchar(100)");

        var typed = batch.FromOutput<T266CapturedRow>("@t")
            .Select(r => new T266CapturedRow { Id = r.Id, Name = r.Name });
        var alias = batch.FromOutputTable("@t")
            .Select(t => new T266IdNameRow { Id = t["id"].AsInt });

        try
        {
            connection.Reset();

            // Standalone: the table variable only exists inside its declaring batch, so a direct terminal
            // is refused at preparation, before any command is allocated or sent.
            FluentActions.Invoking(() => typed.ToList())
                .Should().Throw<NotSupportedException>().WithMessage("*batch output source*");
            await FluentActions.Invoking(() => typed.ToListAsync())
                .Should().ThrowAsync<NotSupportedException>().WithMessage("*batch output source*");
            FluentActions.Invoking(() => alias.ToList())
                .Should().Throw<NotSupportedException>().WithMessage("*batch output source*");

            // Unregistered / use-before-capture names are refused at builder time.
            var clean = ctx.CreateBatchBuilder();
            FluentActions.Invoking(() => clean.FromOutput<T266CapturedRow>("@nope"))
                .Should().Throw<InvalidOperationException>().WithMessage("*batch output source*");
            FluentActions.Invoking(() => clean.FromOutputTable("@nope"))
                .Should().Throw<InvalidOperationException>().WithMessage("*batch output source*");

            // Cross-batch: a source of this batch cannot be composed into another batch. The source is
            // batch-owned by name, so the receiving batch must not own '@t' for the foreign '@t' read to
            // be refused (a same-named capture of the receiving batch resolves to that batch's own rows).
            var foreign = ctx.CreateBatchBuilder();
            foreign.OutputIntoTableVariable(Mutation(), "@u", "id int, name nvarchar(100)");
            FluentActions.Invoking(() => foreign.Query(alias))
                .Should().Throw<InvalidOperationException>().WithMessage("*batch output source*");

            connection.Executions.Should().Be(0, "every refusal happens before a command reaches the server");
            connection.CommandsCreated.Should().Be(0, "no command is even allocated for a refused source");
        }
        finally
        {
            Execute(ctx, $"delete from merge_entity where id = {id}");
        }
    }

    [Fact]
    public void ExecuteRaw_OutputParameter_ShouldReturnServerValue()
    {
        var ctx = _sut.DataProvider;

        using var result = ctx.ExecuteRaw(
            "set @o = 42",
            [new ProcedureParameter("o", null, Direction: ParameterDirection.Output, DbType: DbType.Int32)]);

        var outputs = result.OutputParameters;

        outputs.Should().ContainSingle();
        outputs[0].Name.Should().Be("o");
        outputs[0].Direction.Should().Be(ParameterDirection.Output);
        outputs[0].Value.Should().Be(42);
    }

    [Fact]
    public void ExecuteRaw_InputOutputParameter_ShouldReturnUpdatedValue()
    {
        var ctx = _sut.DataProvider;

        using var result = ctx.ExecuteRaw(
            "set @io = @io + 1",
            [new ProcedureParameter("io", 41, Direction: ParameterDirection.InputOutput, DbType: DbType.Int32)]);

        var outputs = result.OutputParameters;

        outputs.Should().ContainSingle();
        outputs[0].Direction.Should().Be(ParameterDirection.InputOutput);
        outputs[0].Value.Should().Be(42);
    }

    [Fact]
    public void ExecuteProcedure_ReturnValue_ShouldCaptureProcedureReturn()
    {
        var ctx = _sut.DataProvider;
        var proc = "#raw_rv_" + Guid.NewGuid().ToString("N");

        Execute(ctx, $"create procedure {proc} as begin return 7; end;");

        try
        {
            // CommandType.StoredProcedure is what makes ADO.NET bind the ReturnValue parameter to the
            // procedure's own return status.
            using var result = ctx.ExecuteProcedure(
                proc,
                [new ProcedureParameter("rv", null, Direction: ParameterDirection.ReturnValue, DbType: DbType.Int32)]);

            result.ReturnValue.Should().Be(7);
        }
        finally
        {
            Execute(ctx, $"drop procedure if exists {proc};");
        }
    }

    [Fact]
    public void ExecuteProcedure_MultipleResultSets_ShouldReadSequentially()
    {
        var ctx = _sut.DataProvider;
        var proc = "#raw_mrs_" + Guid.NewGuid().ToString("N");

        Execute(ctx, $"create procedure {proc} as begin select 1 as a; select 2 as b; end;");

        try
        {
            using var result = ctx.ExecuteProcedure(proc, []);

            result.Read<int>().Should().Equal(1);
            result.Read<int>().Should().Equal(2);
        }
        finally
        {
            Execute(ctx, $"drop procedure if exists {proc};");
        }
    }

    [Fact]
    public void ExecuteProcedure_Dml_ShouldExposeTheDriverRecordsAffectedAfterRelease()
    {
        var ctx = _sut.DataProvider;
        var proc = "#raw_ra_" + Guid.NewGuid().ToString("N");
        var id = Random.Shared.Next(1_000_000, int.MaxValue);

        // The procedure inserts exactly one row; the id is embedded so the body needs no parameter.
        Execute(ctx, $"create procedure {proc} as begin insert into delete_entity (id, name, age) values ({id}, 'proc-ra', 1); end;");

        try
        {
            var result = ctx.ExecuteProcedure(proc, []);

            // A live reader is not a completed statement: the total is published on release.
            result.RecordsAffected.Should().Be(-1);

            result.Dispose();

            result.RecordsAffected.Should().Be(1);
        }
        finally
        {
            Execute(ctx, $"drop procedure if exists {proc};");
            Execute(ctx, $"delete from delete_entity where id = {id};");
        }
    }

    [Fact]
    public void Procedure_ReadSets_Heterogeneous_OutputsAfterExhaustion()
    {
        var ctx = _sut.DataProvider;
        var proc = "#raw_sets_" + Guid.NewGuid().ToString("N");

        Execute(ctx, $"create procedure {proc} @o int output as begin set @o = 5; select 1 as a; select 'two' as b; return 9; end;");

        try
        {
            using var result = ctx.ExecuteProcedure(
                proc,
                [
                    new ProcedureParameter("o", null, Direction: ParameterDirection.Output, DbType: DbType.Int32),
                    new ProcedureParameter("rv", null, Direction: ParameterDirection.ReturnValue, DbType: DbType.Int32),
                ]);

            var indices = new List<int>();
            var ints = new List<int>();
            var strings = new List<string>();
            foreach (var set in result)
            {
                indices.Add(set.Index);
                if (set.Index == 0)
                    ints.AddRange(set.Read<int>());
                else
                    strings.AddRange(set.Read<string>());
            }

            indices.Should().Equal(0, 1);
            ints.Should().Equal(1);
            strings.Should().Equal("two");

            // Outputs are still available once every set has been read to exhaustion.
            result.OutputParameters.Single().Value.Should().Be(5);
            result.ReturnValue.Should().Be(9);
        }
        finally
        {
            Execute(ctx, $"drop procedure if exists {proc};");
        }
    }

    [Fact]
    public void Procedure_OutputsFirst_ReadSetsThrows()
    {
        var ctx = _sut.DataProvider;
        var proc = "#raw_setsout_" + Guid.NewGuid().ToString("N");

        Execute(ctx, $"create procedure {proc} @o int output as begin set @o = 5; select 1 as a; end;");

        try
        {
            using var result = ctx.ExecuteProcedure(
                proc,
                [new ProcedureParameter("o", null, Direction: ParameterDirection.Output, DbType: DbType.Int32)]);

            result.OutputParameters.Single().Value.Should().Be(5);

            Action act = () => result.ToList();

            act.Should().Throw<InvalidOperationException>();
        }
        finally
        {
            Execute(ctx, $"drop procedure if exists {proc};");
        }
    }

    [Fact]
    public void ExecuteProcedure_OutputAndInputOutputParameters_ShouldReturnValues()
    {
        var ctx = _sut.DataProvider;
        var proc = "#raw_out_" + Guid.NewGuid().ToString("N");

        Execute(ctx, $"create procedure {proc} @io int output, @o int output as begin set @o = @io + 1; set @io = @io * 2; end;");

        try
        {
            using var result = ctx.ExecuteProcedure(
                proc,
                [
                    new ProcedureParameter("io", 10, Direction: ParameterDirection.InputOutput, DbType: DbType.Int32),
                    new ProcedureParameter("o", null, Direction: ParameterDirection.Output, DbType: DbType.Int32),
                ]);

            var outputs = result.OutputParameters;
            outputs.Should().HaveCount(2);
            outputs.Single(x => x.Name == "io").Value.Should().Be(20);
            outputs.Single(x => x.Name == "o").Value.Should().Be(11);
        }
        finally
        {
            Execute(ctx, $"drop procedure if exists {proc};");
        }
    }

    [Fact]
    public async Task ExecuteProcedureAsync_ShouldCaptureOutputAndReturnValue()
    {
        var ctx = _sut.DataProvider;
        var proc = "#raw_async_" + Guid.NewGuid().ToString("N");

        Execute(ctx, $"create procedure {proc} @o int output as begin set @o = 5; return 9; end;");

        try
        {
            await using var result = await ctx.ExecuteProcedureAsync(
                proc,
                [
                    new ProcedureParameter("o", null, Direction: ParameterDirection.Output, DbType: DbType.Int32),
                    new ProcedureParameter("rv", null, Direction: ParameterDirection.ReturnValue, DbType: DbType.Int32),
                ],
                TestContext.Current.CancellationToken);

            result.ReturnValue.Should().Be(9);
            result.OutputParameters.Single().Value.Should().Be(5);
        }
        finally
        {
            Execute(ctx, $"drop procedure if exists {proc};");
        }
    }

    [Fact]
    public void ExecuteRaw_ProcedureReturnValue_ShouldBeCapturedThroughOutputParameter()
    {
        var ctx = _sut.DataProvider;
        var proc = "#raw_out_" + Guid.NewGuid().ToString("N");

        using (ctx.ExecuteRaw($"create procedure {proc} as begin return 7; end;"))
        {
        }

        try
        {
            // The T-SQL variable captures EXEC's return status, which is then copied into the output
            // parameter so ProcedureResult.OutputParameters can expose it.
            using var result = ctx.ExecuteRaw(
                $"declare @rv int; exec @rv = {proc}; set @o = @rv;",
                [new ProcedureParameter("o", null, Direction: ParameterDirection.Output, DbType: DbType.Int32)]);

            result.OutputParameters.Should().ContainSingle();
            result.OutputParameters[0].Value.Should().Be(7);
        }
        finally
        {
            using (ctx.ExecuteRaw($"drop procedure if exists {proc};"))
            {
            }
        }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TypeName_ShouldExecuteStructuredParameter()
    {
        var ctx = _sut.DataProvider;
        Execute(ctx, "drop type if exists dbo.RawTvpType");
        Execute(ctx, "create type dbo.RawTvpType as table (id int not null)");

        try
        {
            var table = new DataTable();
            table.Columns.Add("id", typeof(int));
            table.Rows.Add(1);
            table.Rows.Add(2);
            table.Rows.Add(3);

            using var result = ctx.ExecuteRaw(
                "select count(*) as c from @p",
                [new ProcedureParameter("p", table, TypeName: "dbo.RawTvpType")]);

            result.Read<int>().Should().Equal(3);
        }
        finally
        {
            Execute(ctx, "drop type if exists dbo.RawTvpType");
        }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_StructuredOutputDirection_ThrowsArgumentException()
    {
        var ctx = _sut.DataProvider;

        // A table-valued parameter is input-only: an output/return direction is rejected before the
        // command is built.
        var act = () => ctx.ExecuteRaw(
            "select 1",
            [new ProcedureParameter("p", null, Direction: ParameterDirection.Output, TypeName: "dbo.RawTvpType")]);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ExecuteRaw_OutputParameterNull_ShouldNormalizeToNull()
    {
        var ctx = _sut.DataProvider;

        using var result = ctx.ExecuteRaw(
            "set @o = null",
            [new ProcedureParameter("o", null, Direction: ParameterDirection.Output, DbType: DbType.Int32)]);

        result.OutputParameters.Should().ContainSingle();
        result.OutputParameters[0].Value.Should().BeNull();
    }

    [Fact]
    public void ExecuteRaw_OutputStringWithSize_ShouldReturnValue()
    {
        var ctx = _sut.DataProvider;

        using var result = ctx.ExecuteRaw(
            "set @o = 'hello'",
            [new ProcedureParameter("o", null, Direction: ParameterDirection.Output, DbType: DbType.String, Size: 32)]);

        result.OutputParameters.Should().ContainSingle();
        result.OutputParameters[0].Value.Should().Be("hello");
    }

    [Fact]
    public void ExecuteRaw_OutputParametersWithUnreadResultSet_ShouldDiscardIt()
    {
        var ctx = _sut.DataProvider;

        // The batch returns a result set and also sets an output parameter. Accessing OutputParameters
        // closes the reader, discarding the unread set, so a later Read must throw.
        using var result = ctx.ExecuteRaw(
            "select 1 as a; set @o = 5",
            [new ProcedureParameter("o", null, Direction: ParameterDirection.Output, DbType: DbType.Int32)]);

        result.OutputParameters[0].Value.Should().Be(5);

        var act = () => result.Read<int>();
        act.Should().Throw<InvalidOperationException>();
    }

    private sealed class TvpEntity
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    [SqlTable("tvp_decimal_row")]
    private sealed class DecimalTvpRow
    {
        [Key]
        [Column("Id")]
        public int Id { get; set; }

        [Column("Amount")]
        [DecimalPrecision(12, 4)]
        public decimal Amount { get; set; }

        [Column("Optional")]
        [DecimalPrecision(12, 4)]
        public decimal? Optional { get; set; }
    }

    private sealed class DecimalProjection
    {
        public int Id { get; set; }
        public decimal Amount { get; set; }
        public decimal? Optional { get; set; }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameter_Scalar_ShouldStreamRows()
    {
        var ctx = _sut.DataProvider;
        var typeName = "dbo.TvpScalar_" + Guid.NewGuid().ToString("N");
        Execute(ctx, $"create type {typeName} as table (value int not null)");

        try
        {
            using (var result = ctx.ExecuteRaw(
                "select count(*) as c from @p",
                [ProcedureParameter.Table("p", typeName, new[] { 1, 2, 3 })]))
            {
                result.Read<int>().Should().Equal(3);
            }

            using (var result = ctx.ExecuteRaw(
                "select sum(value) as s from @p",
                [ProcedureParameter.Table("p", typeName, new[] { 1, 2, 3 })]))
            {
                result.Read<int>().Should().Equal(6);
            }
        }
        finally
        {
            Execute(ctx, $"drop type if exists {typeName}");
        }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameter_Entity_ShouldStreamMappedColumns()
    {
        var ctx = _sut.DataProvider;
        var typeName = "dbo.TvpEntity_" + Guid.NewGuid().ToString("N");
        Execute(ctx, $"create type {typeName} as table (Id int not null, Name nvarchar(max) null)");

        try
        {
            var rows = new[]
            {
                new TvpEntity { Id = 1, Name = "alpha" },
                new TvpEntity { Id = 2, Name = null },
            };

            using var result = ctx.ExecuteRaw(
                "select Id, Name from @p order by Id",
                [ProcedureParameter.Table("p", typeName, rows)]);

            var read = result.Read<TvpEntity>();

            read.Should().HaveCount(2);
            read[0].Id.Should().Be(1);
            read[0].Name.Should().Be("alpha");
            read[1].Id.Should().Be(2);
            read[1].Name.Should().BeNull();
        }
        finally
        {
            Execute(ctx, $"drop type if exists {typeName}");
        }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteProcedure_WithTableParameter_ShouldPassRows()
    {
        var ctx = _sut.DataProvider;
        var typeName = "dbo.TvpProc_" + Guid.NewGuid().ToString("N");
        var proc = "tvp_proc_" + Guid.NewGuid().ToString("N");
        Execute(ctx, $"create type {typeName} as table (value int not null)");
        Execute(ctx, $"create procedure {proc} @p {typeName} readonly as begin select count(*) as c from @p; end");

        try
        {
            using var result = ctx.ExecuteProcedure(proc, [ProcedureParameter.Table("p", typeName, new[] { 1, 2, 3, 4 })]);

            result.Read<int>().Should().Equal(4);
        }
        finally
        {
            Execute(ctx, $"drop procedure if exists {proc}");
            Execute(ctx, $"drop type if exists {typeName}");
        }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameter_EmptySet_ShouldReturnZero()
    {
        var ctx = _sut.DataProvider;
        var typeName = "dbo.TvpEmpty_" + Guid.NewGuid().ToString("N");
        Execute(ctx, $"create type {typeName} as table (value int not null)");

        try
        {
            using var result = ctx.ExecuteRaw(
                "select count(*) as c from @p",
                [ProcedureParameter.Table("p", typeName, Array.Empty<int>())]);

            result.Read<int>().Should().Equal(0);
        }
        finally
        {
            Execute(ctx, $"drop type if exists {typeName}");
        }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameterWithoutTypeName_ShouldThrowArgumentException()
    {
        var ctx = _sut.DataProvider;

        var act = () => ctx.ExecuteRaw(
            "select count(*) as c from @p",
            [ProcedureParameter.Table("p", new[] { 1 })]);

        act.Should().Throw<ArgumentException>();
    }

    private enum TvpLevel : short
    {
        One = 1,
        Two = 2,
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameter_EnumScalar_ShouldStreamUnderlyingNumber()
    {
        var ctx = _sut.DataProvider;
        var typeName = "dbo.TvpEnum_" + Guid.NewGuid().ToString("N");
        Execute(ctx, $"create type {typeName} as table (value smallint not null)");

        try
        {
            using var result = ctx.ExecuteRaw(
                "select sum(value) as s from @p",
                [ProcedureParameter.Table("p", typeName, new[] { TvpLevel.One, TvpLevel.Two })]);

            result.Read<int>().Should().Equal(3);
        }
        finally
        {
            Execute(ctx, $"drop type if exists {typeName}");
        }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameter_ReEnumerated_ShouldExecuteTwice()
    {
        var ctx = _sut.DataProvider;
        var typeName = "dbo.TvpRepeat_" + Guid.NewGuid().ToString("N");
        Execute(ctx, $"create type {typeName} as table (value int not null)");

        try
        {
            // The same descriptor is executed twice: the streamed records must be re-enumerable, not a
            // captured, already-drained enumerator.
            var parameter = ProcedureParameter.Table("p", typeName, new[] { 1, 2, 3 });

            using (var first = ctx.ExecuteRaw("select sum(value) as s from @p", [parameter]))
                first.Read<int>().Should().Equal(6);

            using (var second = ctx.ExecuteRaw("select sum(value) as s from @p", [parameter]))
                second.Read<int>().Should().Equal(6);
        }
        finally
        {
            Execute(ctx, $"drop type if exists {typeName}");
        }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameter_LazyNonEmptySet_ShouldStreamPeekedRow()
    {
        var ctx = _sut.DataProvider;
        var typeName = "dbo.TvpLazyRows_" + Guid.NewGuid().ToString("N");
        Execute(ctx, $"create type {typeName} as table (value int not null)");

        try
        {
            // A lazy, non-empty source with an unknown count: the provider peeks the first row and hands
            // the started enumerator to the command, which must still see every row (3, 4, 5).
            var rows = Enumerable.Range(1, 5).Where(x => x > 2);

            using (var count = ctx.ExecuteRaw("select count(*) as c from @p", [ProcedureParameter.Table("p", typeName, rows)]))
                count.Read<int>().Should().Equal(3);

            using (var sum = ctx.ExecuteRaw("select sum(value) as s from @p", [ProcedureParameter.Table("p", typeName, rows)]))
                sum.Read<int>().Should().Equal(12);
        }
        finally
        {
            Execute(ctx, $"drop type if exists {typeName}");
        }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameter_LazyEmptySet_ShouldReturnZero()
    {
        var ctx = _sut.DataProvider;
        var typeName = "dbo.TvpLazyEmpty_" + Guid.NewGuid().ToString("N");
        Execute(ctx, $"create type {typeName} as table (value int not null)");

        try
        {
            // A lazy sequence with an unknown count and no elements: SqlClient rejects an empty record
            // sequence, so the provider peeks and binds an unset (null) parameter.
            var rows = Enumerable.Range(1, 5).Where(x => x > 100);

            using var result = ctx.ExecuteRaw(
                "select count(*) as c from @p",
                [ProcedureParameter.Table("p", typeName, rows)]);

            result.Read<int>().Should().Equal(0);
        }
        finally
        {
            Execute(ctx, $"drop type if exists {typeName}");
        }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameter_EntityNullColumn_ShouldCountNulls()
    {
        var ctx = _sut.DataProvider;
        var typeName = "dbo.TvpNull_" + Guid.NewGuid().ToString("N");
        Execute(ctx, $"create type {typeName} as table (Id int not null, Name nvarchar(max) null)");

        try
        {
            var rows = new[]
            {
                new TvpEntity { Id = 1, Name = "alpha" },
                new TvpEntity { Id = 2, Name = null },
                new TvpEntity { Id = 3, Name = null },
            };

            using var result = ctx.ExecuteRaw(
                "select count(*) as c from @p where Name is null",
                [ProcedureParameter.Table("p", typeName, rows)]);

            result.Read<int>().Should().Equal(2);
        }
        finally
        {
            Execute(ctx, $"drop type if exists {typeName}");
        }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameter_DecimalPrecision_ShouldRoundtripAgainstRealUddt()
    {
        var ctx = _sut.DataProvider;
        var typeName = "dbo.TvpDecimal_" + Guid.NewGuid().ToString("N");
        Execute(ctx, $"create type {typeName} as table (Id int not null, Amount decimal(12,4) not null, Optional decimal(12,4) null)");

        try
        {
            var rows = new[]
            {
                new DecimalTvpRow { Id = 1, Amount = 12.3456m, Optional = null },
                new DecimalTvpRow { Id = 2, Amount = -0.0001m, Optional = 9876.5432m },
            };

            using var result = ctx.ExecuteRaw(
                "select Id, Amount, Optional from @p order by Id",
                [ProcedureParameter.Table("p", typeName, rows)]);

            var read = result.Read<DecimalProjection>();

            read.Should().HaveCount(2);
            read[0].Amount.Should().Be(12.3456m);
            read[0].Optional.Should().BeNull();
            read[1].Amount.Should().Be(-0.0001m);
            read[1].Optional.Should().Be(9876.5432m);
        }
        finally
        {
            Execute(ctx, $"drop type if exists {typeName}");
        }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameter_DecimalPrecisionOverflow_ShouldNotSilentlyCorrupt()
    {
        var ctx = _sut.DataProvider;
        var typeName = "dbo.TvpDecimalOverflow_" + Guid.NewGuid().ToString("N");
        Execute(ctx, $"create type {typeName} as table (Id int not null, Amount decimal(12,4) not null, Optional decimal(12,4) null)");

        try
        {
            // 123456789.1234 has 9 integer digits, more than decimal(12, 4) can hold (8); the declared
            // metadata must surface the overflow as a failure rather than binding a wrong value.
            var rows = new[] { new DecimalTvpRow { Id = 1, Amount = 123456789.1234m, Optional = null } };

            Action act = () =>
            {
                using var result = ctx.ExecuteRaw(
                    "select Id, Amount, Optional from @p",
                    [ProcedureParameter.Table("p", typeName, rows)]);
            };

            // The declared decimal(12, 4) metadata makes SqlClient reject the over-precise record with a
            // typed truncation failure ("Numeric arithmetic causes truncation."), not a generic server
            // error: asserting the exact type and message keeps an unrelated SqlException from being
            // accepted as evidence.
            act.Should().Throw<SqlTruncateException>().WithMessage("*truncation*");
        }
        finally
        {
            Execute(ctx, $"drop type if exists {typeName}");
        }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameter_DecimalScaleExcess_ShouldRoundToDeclaredScale()
    {
        var ctx = _sut.DataProvider;
        var typeName = "dbo.TvpDecimalScaleExcess_" + Guid.NewGuid().ToString("N");
        Execute(ctx, $"create type {typeName} as table (Id int not null, Amount decimal(12,4) not null, Optional decimal(12,4) null)");

        try
        {
            // 12.345678 carries two digits more than the declared scale 4; the client rounds it to the
            // declared scale (12.3457) rather than truncating or failing on the server.
            var rows = new[] { new DecimalTvpRow { Id = 1, Amount = 12.345678m, Optional = null } };

            using var result = ctx.ExecuteRaw(
                "select Id, Amount, Optional from @p",
                [ProcedureParameter.Table("p", typeName, rows)]);

            var read = result.Read<DecimalProjection>();

            read.Should().ContainSingle();
            read[0].Amount.Should().Be(12.3457m);
        }
        finally
        {
            Execute(ctx, $"drop type if exists {typeName}");
        }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public void ExecuteRaw_TableParameter_InsertSelect_ShouldInsertRows()
    {
        var ctx = _sut.DataProvider;
        var typeName = "dbo.TvpInsert_" + Guid.NewGuid().ToString("N");
        var table = "tvp_insert_" + Guid.NewGuid().ToString("N");
        Execute(ctx, $"create type {typeName} as table (Id int not null, Name nvarchar(max) null)");
        Execute(ctx, $"create table {table} (Id int not null, Name nvarchar(max) null)");

        try
        {
            var rows = new[]
            {
                new TvpEntity { Id = 1, Name = "alpha" },
                new TvpEntity { Id = 2, Name = null },
                new TvpEntity { Id = 3, Name = "gamma" },
            };

            // `INSERT ... SELECT ... FROM @tvp` is the primary TVP use case: one round trip writes the
            // whole set without an N-row command.
            using (ctx.ExecuteRaw(
                $"insert into {table} (Id, Name) select Id, Name from @p",
                [ProcedureParameter.Table("p", typeName, rows)]))
            {
            }

            using (var result = ctx.ExecuteRaw($"select count(*) as c from {table}"))
                result.Read<int>().Should().Equal(3);

            using (var result = ctx.ExecuteRaw($"select count(*) as c from {table} where Name is null"))
                result.Read<int>().Should().Equal(1);

            using (var result = ctx.ExecuteRaw(
                $"select count(*) as c from {table} where Name = @n",
                [new ProcedureParameter("n", "alpha")]))
                result.Read<int>().Should().Equal(1);
        }
        finally
        {
            Execute(ctx, $"drop table if exists {table}");
            Execute(ctx, $"drop type if exists {typeName}");
        }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public async Task ExecuteRawAsync_TableParameter_InsertSelect_ShouldInsertRows()
    {
        var ctx = _sut.DataProvider;
        var typeName = "dbo.TvpInsertAsync_" + Guid.NewGuid().ToString("N");
        var table = "tvp_insert_async_" + Guid.NewGuid().ToString("N");
        Execute(ctx, $"create type {typeName} as table (Id int not null, Name nvarchar(max) null)");
        Execute(ctx, $"create table {table} (Id int not null, Name nvarchar(max) null)");

        try
        {
            var rows = new[]
            {
                new TvpEntity { Id = 10, Name = "a" },
                new TvpEntity { Id = 11, Name = "b" },
            };

            await using (await ctx.ExecuteRawAsync(
                $"insert into {table} (Id, Name) select Id, Name from @p",
                [ProcedureParameter.Table("p", typeName, rows)],
                TestContext.Current.CancellationToken))
            {
            }

            using (var result = ctx.ExecuteRaw($"select count(*) as c from {table}"))
                result.Read<int>().Should().Equal(2);
        }
        finally
        {
            Execute(ctx, $"drop table if exists {table}");
            Execute(ctx, $"drop type if exists {typeName}");
        }
    }

    [Fact]
    [Trait("D162", "Conformance")]
    public async Task ExecuteProcedureAsync_WithTableParameter_ShouldPassRows()
    {
        var ctx = _sut.DataProvider;
        var typeName = "dbo.TvpProcAsync_" + Guid.NewGuid().ToString("N");
        var proc = "tvp_proc_async_" + Guid.NewGuid().ToString("N");
        Execute(ctx, $"create type {typeName} as table (value int not null)");
        Execute(ctx, $"create procedure {proc} @p {typeName} readonly as begin select count(*) as c from @p; end");

        try
        {
            await using var result = await ctx.ExecuteProcedureAsync(
                proc,
                [ProcedureParameter.Table("p", typeName, new[] { 1, 2, 3, 4, 5 })],
                TestContext.Current.CancellationToken);

            var read = new List<int>();
            await foreach (var value in result.ReadAsync<int>(TestContext.Current.CancellationToken))
                read.Add(value);

            read.Should().Equal(5);
        }
        finally
        {
            Execute(ctx, $"drop procedure if exists {proc}");
            Execute(ctx, $"drop type if exists {typeName}");
        }
    }

    [SqlTable("uint_bigint_probe")]
    internal interface IUintBigintProbe
    {
        [Key]
        [Column("id")]
        long Id { get; set; }
        [Column("value")]
        uint Value { get; set; }
    }

    // Probes whether a CLR uint property materializes from a SQL Server bigint column. uint is not in
    // the provider's IsNumeric widening list, so it falls through to the core GetFieldValue<uint> branch.
    [Fact]
    public void Uint_FromBigintColumn_ShouldMaterialize()
    {
        var ctx = _sut.DataProvider;
        Execute(ctx, "drop table if exists uint_bigint_probe");
        Execute(ctx, "create table uint_bigint_probe (id bigint not null primary key, value bigint not null)");

        try
        {
            Execute(ctx, "insert into uint_bigint_probe (id, value) values (1, 42)");

            ctx.From<IUintBigintProbe>().Where(x => x.Id == 1).Select(x => x.Value).First()
                .Should().Be(42u);
        }
        finally
        {
            Execute(ctx, "drop table if exists uint_bigint_probe");
        }
    }

    [SqlTable("ulong_bigint_probe")]
    internal interface IUlongBigintProbe
    {
        [Key]
        [Column("id")]
        long Id { get; set; }
        [Column("value")]
        ulong Value { get; set; }
    }

    // Companion probe: ulong is likewise absent from IsNumeric, so the comparison shows whether uint is
    // uniquely broken or shares the same GetFieldValue<T> path as the already-tolerated ulong type.
    [Fact]
    public void Ulong_FromBigintColumn_ShouldMaterialize()
    {
        var ctx = _sut.DataProvider;
        Execute(ctx, "drop table if exists ulong_bigint_probe");
        Execute(ctx, "create table ulong_bigint_probe (id bigint not null primary key, value bigint not null)");

        try
        {
            Execute(ctx, "insert into ulong_bigint_probe (id, value) values (1, 42)");

            ctx.From<IUlongBigintProbe>().Where(x => x.Id == 1).Select(x => x.Value).First()
                .Should().Be(42ul);
        }
        finally
        {
            Execute(ctx, "drop table if exists ulong_bigint_probe");
        }
    }

    [SqlTable("csv_widening_probe")]
    private interface ICsvWideningProbe
    {
        [Key]
        [Column("id")]
        long Id { get; set; }

        // The physical column is bigint while the projection is int, so the reader's storage type
        // (long) differs from the projected CLR type.
        [Column("big_value")]
        int BigValue { get; set; }

        // Likewise decimal(12,4) storage projected as int, so the typed CSV hook converts decimal -> int.
        [Column("dec_value")]
        int DecValue { get; set; }
    }

    // End-to-end cover for the CSV typed-column hook on a real server: the projected CLR type is int
    // while the storage types are bigint and decimal(12,4), so the exact bytes prove the storage-typed
    // getter + static Convert overload path runs without an exception or an object-based fallback.
    [Fact]
    public void Csv_NumericColumnWithWiderStorage_ShouldWriteConvertedBytes()
    {
        var ctx = _sut.DataProvider;
        Execute(ctx, "drop table if exists csv_widening_probe");
        Execute(ctx, "create table csv_widening_probe (id bigint not null primary key, big_value bigint not null, dec_value decimal(12,4) not null)");

        try
        {
            Execute(ctx, "insert into csv_widening_probe (id, big_value, dec_value) values (1, 42, 123.0000)");
            Execute(ctx, "insert into csv_widening_probe (id, big_value, dec_value) values (2, -7, -8.0000)");

            using var destination = new MemoryStream();
            ctx.From<ICsvWideningProbe>()
                .OrderBy(x => x.Id)
                .Select(x => new { x.BigValue, x.DecValue })
                .WriteCsv(destination, null, TestContext.Current.CancellationToken);

            Encoding.UTF8.GetString(destination.ToArray()).Should().Be(
                "BigValue,DecValue\r\n" +
                "42,123\r\n" +
                "-7,-8\r\n");
        }
        finally
        {
            Execute(ctx, "drop table if exists csv_widening_probe");
        }
    }

    // ---------------------------------------------------------------------------------------------
    // #146 slice B: T-SQL-specific recursion depth. The 2-arg overload omits `option (maxrecursion)`
    // and relies on the 100-level engine default; the 3-arg overload emits the explicit limit and both
    // must still materialize the bounded series.
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void Cte_TypedRecursive_DefaultMaxRecursion_ShouldMaterializeSeries()
    {
        var ctx = _sut.DataProvider;

        var nums = _sut.SimpleEntity
            .Where(s => s.Id == 1)
            .Select(s => new CommonTestSuite.CteNumberRow { n = s.Id })
            .AsRecursiveCte("typed_nums_default", self => ctx.From(self)
                .Where(r => r.n < 5)
                .Select(r => new CommonTestSuite.CteNumberRow { n = r.n + 1 }));

        var rows = ctx.From(nums).Limit(20).Select(r => r.n).ToList();

        rows.OrderBy(n => n).Should().Equal(1, 2, 3, 4, 5);
    }

    [Fact]
    public void Cte_TypedRecursive_BoundedMaxRecursion_ShouldMaterializeSeries()
    {
        var ctx = _sut.DataProvider;

        var nums = _sut.SimpleEntity
            .Where(s => s.Id == 1)
            .Select(s => new CommonTestSuite.CteNumberRow { n = s.Id })
            .AsRecursiveCte("typed_nums_bounded", self => ctx.From(self)
                .Where(r => r.n < 5)
                .Select(r => new CommonTestSuite.CteNumberRow { n = r.n + 1 }), 10);

        var rows = ctx.From(nums).Limit(20).Select(r => r.n).ToList();

        rows.OrderBy(n => n).Should().Equal(1, 2, 3, 4, 5);
    }

    [Fact]
    public void Cte_TypedRecursive_UnlimitedMaxRecursion_ShouldMaterializeSeries()
    {
        var ctx = _sut.DataProvider;

        // T-SQL `maxrecursion 0` means "no limit" (the option must be emitted, not folded away). The
        // explicit unlimited run must materialize the same bounded series as the default/finite runs.
        var nums = _sut.SimpleEntity
            .Where(s => s.Id == 1)
            .Select(s => new CommonTestSuite.CteNumberRow { n = s.Id })
            .AsRecursiveCte("typed_nums_unlimited", self => ctx.From(self)
                .Where(r => r.n < 5)
                .Select(r => new CommonTestSuite.CteNumberRow { n = r.n + 1 }), 0);

        var rows = ctx.From(nums).Limit(20).Select(r => r.n).ToList();

        rows.OrderBy(n => n).Should().Equal(1, 2, 3, 4, 5);
    }

    // ---------------------------------------------------------------------------------------------
    // Issue #182: SQL Server scalar-function native-semantics integration coverage. Every case runs
    // the ORM translation and the equivalent hand-written T-SQL over the same provider connection and
    // compares the values, so the renderer's spelling is proven against the real server rather than a
    // portable substitute. The negative cases compare the server error code raised by both paths.
    // ---------------------------------------------------------------------------------------------

    [Fact]
    [Trait("Issue", "182")]
    public void SysUtcDateTime_ShouldRoundTripNativeUtcClock()
    {
        var ctx = _sut.DataProvider;
        var native = NativeScalar<DateTime>(ctx, "select sysutcdatetime()");

        var orm = _sut.SimpleEntity.Where(x => x.Id == 1)
            .Select(x => SqlFunctions.SqlServer.sysutcdatetime())
            .First();

        orm.Should().NotBeNull();
        var ormUtc = DateTime.SpecifyKind(orm!.Value, DateTimeKind.Utc);
        var nativeUtc = DateTime.SpecifyKind(native, DateTimeKind.Utc);

        // datetime2 travels with Kind Unspecified, so pin both to UTC and check the clock semantics.
        ormUtc.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(5));
        ormUtc.Should().BeCloseTo(nativeUtc, TimeSpan.FromMinutes(1));
    }

    [Fact]
    [Trait("Issue", "182")]
    public void OffsetBuilders_ShouldMatchNative()
    {
        var ctx = _sut.DataProvider;

        var nativeOffset = NativeScalar<DateTimeOffset>(
            ctx, "select todatetimeoffset(cast('2023-01-01T10:00:00' as datetime2), '+02:00')");
        var ormOffset = _sut.ComplexEntity.Where(x => x.Id == 1)
            .Select(x => SqlFunctions.SqlServer.todatetimeoffset(x.Datetime, "+02:00"))
            .First();

        ormOffset.Should().Be(nativeOffset);
        ormOffset!.Value.Offset.Should().Be(TimeSpan.FromHours(2));
        ormOffset.Value.UtcDateTime.Should().Be(new DateTime(2023, 1, 1, 8, 0, 0, DateTimeKind.Utc));

        var nativeSwitch = NativeScalar<DateTimeOffset>(
            ctx, "select switchoffset(todatetimeoffset(cast('2023-01-01T10:00:00' as datetime2), '+02:00'), '-08:00')");
        var ormSwitch = _sut.ComplexEntity.Where(x => x.Id == 1)
            .Select(x => SqlFunctions.SqlServer.switchoffset(
                SqlFunctions.SqlServer.todatetimeoffset(x.Datetime, "+02:00"), "-08:00"))
            .First();

        // SWITCHOFFSET keeps the instant and only changes the offset: 10:00+02:00 is 00:00-08:00.
        ormSwitch.Should().Be(nativeSwitch);
        ormSwitch!.Value.Offset.Should().Be(TimeSpan.FromHours(-8));
        ormSwitch.Value.UtcDateTime.Should().Be(new DateTime(2023, 1, 1, 8, 0, 0, DateTimeKind.Utc));

        var ormMinutes = _sut.ComplexEntity.Where(x => x.Id == 1)
            .Select(x => SqlFunctions.SqlServer.todatetimeoffset(x.Datetime, -120))
            .First();
        var nativeMinutes = NativeScalar<DateTimeOffset>(
            ctx, "select todatetimeoffset(cast('2023-01-01T10:00:00' as datetime2), -120)");
        ormMinutes.Should().Be(nativeMinutes);
        ormMinutes!.Value.Offset.Should().Be(TimeSpan.FromHours(-2));
    }

    [Fact]
    [Trait("Issue", "182")]
    public void DateTime2FromParts_ShouldRoundTripParts()
    {
        var ctx = _sut.DataProvider;
        var native = NativeScalar<DateTime>(ctx, "select datetime2fromparts(2023, 5, 17, 12, 30, 45, 1234567, 7)");

        var orm = _sut.SimpleEntity.Where(x => x.Id == 1)
            .Select(x => SqlFunctions.SqlServer.datetime2fromparts(2023, 5, 17, 12, 30, 45, 1234567, 7))
            .First();

        // Fractions are units of 10^-precision seconds; precision 7 means 100 ns ticks.
        var expected = new DateTime(2023, 5, 17, 12, 30, 45).AddTicks(1234567);
        orm.Should().Be(expected);
        native.Should().Be(expected);
    }

    private sealed class ChecksumRow
    {
        [Column("id")]
        public long Id { get; set; }
        [Column("c")]
        public int? Checksum { get; set; }
        [Column("b")]
        public int? BinaryChecksum { get; set; }
    }

    [Fact]
    [Trait("Issue", "182")]
    public void ChecksumAndBinaryChecksum_ShouldMatchNative()
    {
        var ctx = _sut.DataProvider;

        var orm = _sut.ComplexEntity.OrderBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                C = SqlFunctions.SqlServer.checksum(x.Id, x.String),
                B = SqlFunctions.SqlServer.binary_checksum(x.Id, x.String)
            })
            .ToList();

        using var native = ctx.ExecuteRaw(
            "select id, checksum(id, somestring) as c, binary_checksum(id, somestring) as b " +
            "from complex_entity order by id");
        var nativeRows = native.Read<ChecksumRow>();

        orm.Select(r => (r.Id, r.C, r.B)).Should().Equal(nativeRows.Select(r => (r.Id, r.Checksum, r.BinaryChecksum)));
    }

    [Fact]
    [Trait("Issue", "182")]
    public void CompressDecompress_ShouldRoundTripBytesAndMatchNative()
    {
        var ctx = _sut.DataProvider;
        var data = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };

        var orm = _sut.SimpleEntity.Where(x => x.Id == 1)
            .Select(x => SqlFunctions.SqlServer.decompress(SqlFunctions.SqlServer.compress(data)))
            .First();

        orm.Should().Equal(data);

        using var native = ctx.ExecuteRaw("select decompress(compress(@p))", [new ProcedureParameter("p", data)]);
        native.Read<byte[]>().Single().Should().Equal(data);
    }

    [Fact]
    [Trait("Issue", "182")]
    public void Stuff_ShouldMatchNativeForString()
    {
        var ctx = _sut.DataProvider;

        var ormString = _sut.SimpleEntity.Where(x => x.Id == 1)
            .Select(x => SqlFunctions.SqlServer.stuff("abcdef", 2, 3, "XY"))
            .First();
        var nativeString = NativeScalar<string>(ctx, "select stuff('abcdef', 2, 3, 'XY')");
        ormString.Should().Be("aXYef");
        ormString.Should().Be(nativeString);
    }

    [Fact]
    [Trait("Issue", "182")]
    public void Rand_ShouldBeInRangeAndMatchNativeForSeed()
    {
        var ctx = _sut.DataProvider;

        var unseeded = _sut.SimpleEntity.Where(x => x.Id == 1)
            .Select(x => SqlFunctions.SqlServer.rand())
            .First();
        unseeded.Should().BeGreaterThanOrEqualTo(0.0).And.BeLessThan(1.0);

        // An integer seed makes RAND deterministic (the value, not the range, is pinned here).
        var ormA = _sut.SimpleEntity.Where(x => x.Id == 1)
            .Select(x => SqlFunctions.SqlServer.rand(5))
            .First();
        var ormB = _sut.SimpleEntity.Where(x => x.Id == 1)
            .Select(x => SqlFunctions.SqlServer.rand(5))
            .First();
        var native = NativeScalar<double>(ctx, "select rand(5)");

        ormA.Should().Be(ormB);
        ormA.Should().Be(native);
    }

    [Fact]
    [Trait("Issue", "182")]
    public void MetadataScalars_ShouldMatchNative()
    {
        var ctx = _sut.DataProvider;

        var orm = _sut.SimpleEntity.Where(x => x.Id == 1)
            .Select(x => new
            {
                ObjectId = SqlFunctions.SqlServer.object_id("complex_entity"),
                ObjectIdU = SqlFunctions.SqlServer.object_id("complex_entity", "U"),
                DbName = SqlFunctions.SqlServer.db_name(),
                IsNumericTrue = SqlFunctions.SqlServer.isnumeric("123"),
                IsNumericFalse = SqlFunctions.SqlServer.isnumeric("abc"),
                Str = SqlFunctions.SqlServer.str(123.456, 10, 2)
            })
            .First();

        var nativeObjectId = NativeScalar<int>(ctx, "select object_id('complex_entity')");
        var nativeObjectIdU = NativeScalar<int>(ctx, "select object_id('complex_entity', 'U')");
        var nativeDbName = NativeScalar<string>(ctx, "select db_name()");
        var nativeNumericTrue = NativeScalar<int>(ctx, "select isnumeric('123')");
        var nativeNumericFalse = NativeScalar<int>(ctx, "select isnumeric('abc')");
        var nativeStr = NativeScalar<string>(ctx, "select str(123.456, 10, 2)");

        orm.ObjectId.Should().Be(nativeObjectId);
        orm.ObjectIdU.Should().Be(nativeObjectIdU);
        orm.DbName.Should().Be(nativeDbName);
        orm.IsNumericTrue.Should().Be(1);
        orm.IsNumericTrue.Should().Be(nativeNumericTrue);
        orm.IsNumericFalse.Should().Be(0);
        orm.IsNumericFalse.Should().Be(nativeNumericFalse);
        orm.Str.Should().Be("    123.46");
        orm.Str.Should().Be(nativeStr);
    }

    [Fact]
    [Trait("Issue", "182")]
    public void Decompress_InvalidBytes_ShouldRaiseSameNativeErrorCode()
    {
        var ctx = _sut.DataProvider;
        var corrupted = new byte[] { 0x01, 0x02, 0x03, 0x04 };

        var nativeNumber = CatchSqlServerError(() =>
        {
            using var result = ctx.ExecuteRaw("select decompress(0x01020304)");
            result.Read<byte[]>();
        });

        var ormNumber = CatchSqlServerError(() =>
            _sut.SimpleEntity.Where(x => x.Id == 1)
                .Select(x => SqlFunctions.SqlServer.decompress(corrupted))
                .First());

        nativeNumber.Should().NotBeNull();
        ormNumber.Should().Be(nativeNumber);
    }

    [Fact]
    [Trait("Issue", "182")]
    public void Checksum_NonComparableXmlArgument_ShouldRaiseSameNativeErrorCode()
    {
        var ctx = _sut.DataProvider;

        var nativeNumber = CatchSqlServerError(() =>
        {
            using var result = ctx.ExecuteRaw("select checksum(payload) from xml_entity where id = 1");
            result.Read<int>();
        });

        var ormNumber = CatchSqlServerError(() =>
            _sut.DataProvider.From<IXmlEntity>().Where(x => x.Id == 1)
                .Select(x => SqlFunctions.SqlServer.checksum(x.Payload))
                .First());

        nativeNumber.Should().NotBeNull();
        ormNumber.Should().Be(nativeNumber);
    }

    private static T NativeScalar<T>(IDataContext ctx, string sql)
    {
        using var result = ctx.ExecuteRaw(sql);
        return result.Read<T>().Single();
    }

    private static int? CatchSqlServerError(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (SqlException exception)
        {
            return exception.Number;
        }
    }

    // --- OUTPUT ... INTO a table variable (issue #127) ---------------------------------------------
    //
    // A table variable lives only inside the batch (and connection) that declares it, so a single batch
    // runs DECLARE + DML(OUTPUT ... INTO @t) + SELECT ... FROM @t; the read-back below would fail with
    // "Must declare the table variable @t" if the statements were split across commands. The DECLARE text
    // is the caller-supplied trusted column definitions and declares ordinary storage columns: no
    // IDENTITY/computed marker is copied from the source, the generated identity value is simply stored
    // into the plain declared column.

    [Fact]
    public void OutputIntoTableVariable_Insert_ShouldDeclareStorageColumnsAndReadBackIdentity()
    {
        var ctx = _sut.DataProvider;
        var marker = "tvar_" + Guid.NewGuid().ToString("N");

        var builder = ctx.CreateInsertBuilder<IInsertEntity>()
            .Value(x => x.Name, marker)
            .Returning(x => new { x.Id, x.Name })
            .OutputIntoTableVariable("@t", "id bigint, name nvarchar(100)");

        var sql = builder.ToSql();

        sql.Should().StartWith("declare @t table (id bigint, name nvarchar(100));");
        sql.Should().Contain("output inserted.id, inserted.name into @t (id, name)");
        sql.Should().EndWith("; select id, name\n from @t");
        sql.Should().NotContainEquivalentOf("identity");

        var rows = ExecuteTableVariableBatch(ctx, sql, new ProcedureParameter("p0", marker));

        rows.Should().ContainSingle();
        rows[0].Id.Should().BeGreaterThan(0);
        rows[0].Name.Should().Be(marker);

        // a nullable reference value round-trips as SQL NULL through an ordinary declared column
        var nullSql = ctx.CreateInsertBuilder<IInsertEntity>()
            .Value(x => x.Name, (string?)null)
            .Returning(x => new { x.Id, x.Name })
            .OutputIntoTableVariable("@t", "id bigint, name nvarchar(100)")
            .ToSql();

        var nullRows = ExecuteTableVariableBatch(ctx, nullSql, new ProcedureParameter("p0", null, DbType: DbType.String));

        nullRows.Should().ContainSingle();
        nullRows[0].Id.Should().BeGreaterThan(0);
        nullRows[0].Name.Should().BeNull();
    }

    [Fact]
    public void OutputIntoTableVariable_Update_ShouldReadBackUpdatedRowsAndEmptySet()
    {
        var ctx = _sut.DataProvider;
        var id = MergeTestKey();
        var missingId = MergeTestKey();
        var marker = "tvar_" + Guid.NewGuid().ToString("N");

        ctx.CreateInsertBuilder<IMergeEntity>()
            .Values(new MergeEntity { Id = id, Name = "before", Age = 1 })
            .Insert();

        var sql = ctx.CreateUpdateBuilder<IMergeEntity>()
            .Set(x => x.Name, marker)
            .Where(x => x.Id == id)
            .Returning(x => new { x.Id, x.Name })
            .OutputIntoTableVariable("@t", "id int, name nvarchar(100)")
            .ToSql();

        sql.Should().StartWith("declare @t table (id int, name nvarchar(100));");
        sql.Should().Contain("output inserted.id, inserted.name into @t (id, name)");
        sql.Should().EndWith("; select id, name\n from @t");

        var rows = ExecuteTableVariableBatch(ctx, sql, new ProcedureParameter("p0", marker), new ProcedureParameter("id", id));

        rows.Should().ContainSingle();
        rows[0].Id.Should().Be(id);
        rows[0].Name.Should().Be(marker);

        // empty read-back: a DML whose predicate matches no row leaves the table variable empty
        var emptySql = ctx.CreateUpdateBuilder<IMergeEntity>()
            .Set(x => x.Name, marker)
            .Where(x => x.Id == missingId)
            .Returning(x => new { x.Id, x.Name })
            .OutputIntoTableVariable("@t2", "id int, name nvarchar(100)")
            .ToSql();

        ExecuteTableVariableBatch(ctx, emptySql, new ProcedureParameter("p0", marker), new ProcedureParameter("missingId", missingId))
            .Should().BeEmpty();

        ctx.From<IMergeEntity>().Where(x => x.Id == id).Select(x => x.Name).ToList()
            .Should().ContainSingle().Which.Should().Be(marker);
    }

    [Fact]
    public void OutputIntoTableVariable_Delete_ShouldReadBackRemovedRowsAndEmptySet()
    {
        var ctx = _sut.DataProvider;
        var id = MergeTestKey();
        var missingId = MergeTestKey();

        ctx.CreateInsertBuilder<IMergeEntity>()
            .Values(new MergeEntity { Id = id, Name = "gone", Age = 2 })
            .Insert();

        var sql = ctx.CreateDeleteBuilder<IMergeEntity>()
            .Where(x => x.Id == id)
            .Returning(x => new { x.Id, x.Name })
            .OutputIntoTableVariable("@t", "id int, name nvarchar(100)")
            .ToSql();

        sql.Should().StartWith("declare @t table (id int, name nvarchar(100));");
        sql.Should().Contain("output deleted.id, deleted.name into @t (id, name)");
        sql.Should().EndWith("; select id, name\n from @t");

        // the captured predicate local is bound under its source name (@id), not as a positional @pN
        var rows = ExecuteTableVariableBatch(ctx, sql, new ProcedureParameter("id", id));

        rows.Should().ContainSingle();
        rows[0].Id.Should().Be(id);
        rows[0].Name.Should().Be("gone");

        ctx.From<IMergeEntity>().Where(x => x.Id == id).Select(x => x.Id).ToList().Should().BeEmpty();

        var emptySql = ctx.CreateDeleteBuilder<IMergeEntity>()
            .Where(x => x.Id == missingId)
            .Returning(x => new { x.Id, x.Name })
            .OutputIntoTableVariable("@t2", "id int, name nvarchar(100)")
            .ToSql();

        ExecuteTableVariableBatch(ctx, emptySql, new ProcedureParameter("missingId", missingId)).Should().BeEmpty();
    }

    [Fact]
    public async Task OutputIntoTableVariable_Insert_ExecuteAndExecuteAsync_ShouldRunBatch()
    {
        var ctx = _sut.DataProvider;
        var syncMarker = "tvar_sync_" + Guid.NewGuid().ToString("N");
        var asyncMarker = "tvar_async_" + Guid.NewGuid().ToString("N");

        var syncAffected = ctx.CreateInsertBuilder<IInsertEntity>()
            .Value(x => x.Name, syncMarker)
            .Returning(x => new { x.Id, x.Name })
            .OutputIntoTableVariable("@t", "id bigint, name nvarchar(100)")
            .Execute();

        var asyncAffected = await ctx.CreateInsertBuilder<IInsertEntity>()
            .Value(x => x.Name, asyncMarker)
            .Returning(x => new { x.Id, x.Name })
            .OutputIntoTableVariable("@t", "id bigint, name nvarchar(100)")
            .ExecuteAsync(TestContext.Current.CancellationToken);

        syncAffected.Should().Be(1);
        asyncAffected.Should().Be(1);

        ctx.From<IInsertEntity>().Where(x => x.Name == syncMarker || x.Name == asyncMarker)
            .Select(x => x.Name).ToList()
            .Should().BeEquivalentTo(new[] { syncMarker, asyncMarker });
    }

    [Fact]
    public async Task OutputIntoTableVariable_Update_ExecuteAndExecuteAsync_ShouldRunBatch()
    {
        var ctx = _sut.DataProvider;
        var id1 = MergeTestKey();
        var id2 = MergeTestKey();
        var marker = "tvar_" + Guid.NewGuid().ToString("N");

        ctx.CreateInsertBuilder<IMergeEntity>().Values(new MergeEntity { Id = id1, Name = "before", Age = 1 }).Insert();
        ctx.CreateInsertBuilder<IMergeEntity>().Values(new MergeEntity { Id = id2, Name = "before", Age = 1 }).Insert();

        var syncAffected = ctx.CreateUpdateBuilder<IMergeEntity>()
            .Set(x => x.Name, marker)
            .Where(x => x.Id == id1)
            .Returning(x => new { x.Id, x.Name })
            .OutputIntoTableVariable("@t", "id int, name nvarchar(100)")
            .Execute();

        var asyncAffected = await ctx.CreateUpdateBuilder<IMergeEntity>()
            .Set(x => x.Name, marker)
            .Where(x => x.Id == id2)
            .Returning(x => new { x.Id, x.Name })
            .OutputIntoTableVariable("@t", "id int, name nvarchar(100)")
            .ExecuteAsync(TestContext.Current.CancellationToken);

        syncAffected.Should().Be(1);
        asyncAffected.Should().Be(1);

        ctx.From<IMergeEntity>().Where(x => x.Id == id1 || x.Id == id2).Select(x => x.Name).ToList()
            .Should().AllBe(marker);
    }

    [Fact]
    public async Task OutputIntoTableVariable_Delete_ExecuteAndExecuteAsync_ShouldRunBatch()
    {
        var ctx = _sut.DataProvider;
        var id1 = MergeTestKey();
        var id2 = MergeTestKey();

        ctx.CreateInsertBuilder<IMergeEntity>().Values(new MergeEntity { Id = id1, Name = "gone1", Age = 1 }).Insert();
        ctx.CreateInsertBuilder<IMergeEntity>().Values(new MergeEntity { Id = id2, Name = "gone2", Age = 1 }).Insert();

        var syncAffected = ctx.CreateDeleteBuilder<IMergeEntity>()
            .Where(x => x.Id == id1)
            .Returning(x => new { x.Id, x.Name })
            .OutputIntoTableVariable("@t", "id int, name nvarchar(100)")
            .Execute();

        var asyncAffected = await ctx.CreateDeleteBuilder<IMergeEntity>()
            .Where(x => x.Id == id2)
            .Returning(x => new { x.Id, x.Name })
            .OutputIntoTableVariable("@t", "id int, name nvarchar(100)")
            .ExecuteAsync(TestContext.Current.CancellationToken);

        syncAffected.Should().Be(1);
        asyncAffected.Should().Be(1);

        ctx.From<IMergeEntity>().Where(x => x.Id == id1 || x.Id == id2).Select(x => x.Id).ToList().Should().BeEmpty();
    }

    // E08 (residual D127 criterion): a builder-generated INSERT ... SELECT whose source predicate matches no
    // rows writes nothing into the table variable, so the read-back is empty and the target table is untouched.
    [Fact]
    public async Task OutputIntoTableVariable_Insert_EmptyResultSet_ShouldReturnEmptyAndNotChangeTarget()
    {
        var ctx = _sut.DataProvider;
        var absentMarker = "tvar_empty_" + Guid.NewGuid().ToString("N");

        int CountInsertEntity()
        {
            using var count = ctx.ExecuteRaw("select count(*) as cnt from insert_entity");
            return count.Read<int>().Single();
        }

        var before = CountInsertEntity();

        var syncSql = ctx.CreateInsertBuilder<IInsertEntity>()
            .Values(ctx.From<IInsertEntity>().Where(x => x.Name == absentMarker), x => new { x.Name, x.Age })
            .Returning(x => new { x.Id, x.Name })
            .OutputIntoTableVariable("@t", "id bigint, name nvarchar(100)")
            .ToSql();

        syncSql.Should().StartWith("declare @t table (id bigint, name nvarchar(100));");
        syncSql.Should().Contain("output inserted.id, inserted.name into @t (id, name)");
        syncSql.Should().EndWith("; select id, name\n from @t");

        ExecuteTableVariableBatch(ctx, syncSql, new ProcedureParameter("absentMarker", absentMarker))
            .Should().BeEmpty();

        var asyncSql = ctx.CreateInsertBuilder<IInsertEntity>()
            .Values(ctx.From<IInsertEntity>().Where(x => x.Name == absentMarker), x => new { x.Name, x.Age })
            .Returning(x => new { x.Id, x.Name })
            .OutputIntoTableVariable("@t2", "id bigint, name nvarchar(100)")
            .ToSql();

        var asyncRows = await ExecuteTableVariableBatchAsync<OutputIntoRow>(
            ctx, asyncSql, [new ProcedureParameter("absentMarker", absentMarker)], TestContext.Current.CancellationToken);

        asyncRows.Should().BeEmpty();

        // a zero-row INSERT ... SELECT must not add a row to the target table
        CountInsertEntity().Should().Be(before);
    }

    // E09 (residual D127 criterion): a computed column value round-trips through the table-variable read-back.
    // 42 = basis 21 * 2; the declared table-variable columns are plain storage columns without IDENTITY/AS.
    [Fact]
    public async Task OutputIntoTableVariable_Insert_ComputedColumn_ShouldReadBackComputedValue()
    {
        var ctx = _sut.DataProvider;
        Execute(ctx, "drop table if exists output_into_computed_127");
        Execute(ctx, "create table output_into_computed_127 (id bigint identity(1,1) primary key, basis int not null, total as (basis * 2) persisted)");

        try
        {
            var syncSql = ctx.CreateInsertBuilder<OutputIntoComputedEntity>()
                .Values(new OutputIntoComputedEntity { Basis = 21 })
                .Returning(x => new { x.Id, x.Basis, x.Total })
                .OutputIntoTableVariable("@t", "id bigint, basis int, total int")
                .ToSql();

            syncSql.Should().StartWith("declare @t table (");
            syncSql.Should().Contain("output inserted.id, inserted.basis, inserted.total into @t (id, basis, total)");
            syncSql.Should().NotContainEquivalentOf("identity");
            syncSql.Should().NotContainEquivalentOf(" as ");
            syncSql.Should().EndWith("; select id, basis, total\n from @t");

            var syncRows = ExecuteTableVariableBatch<OutputIntoComputedRow>(ctx, syncSql, new ProcedureParameter("p0", 21));

            syncRows.Should().ContainSingle();
            syncRows[0].Basis.Should().Be(21);
            syncRows[0].Total.Should().Be(42);

            // computed vs 0: a zero basis yields a real computed 0, read back as 0 (not a missing/default value)
            var asyncSql = ctx.CreateInsertBuilder<OutputIntoComputedEntity>()
                .Values(new OutputIntoComputedEntity { Basis = 0 })
                .Returning(x => new { x.Id, x.Basis, x.Total })
                .OutputIntoTableVariable("@t2", "id bigint, basis int, total int")
                .ToSql();

            var asyncRows = await ExecuteTableVariableBatchAsync<OutputIntoComputedRow>(
                ctx, asyncSql, [new ProcedureParameter("p0", 0)], TestContext.Current.CancellationToken);

            asyncRows.Should().ContainSingle();
            asyncRows[0].Basis.Should().Be(0);
            asyncRows[0].Total.Should().Be(0);
        }
        finally
        {
            Execute(ctx, "drop table if exists output_into_computed_127");
        }
    }

    [Fact]
    public async Task OutputIntoTableVariable_Update_ComputedColumn_ShouldReadBackComputedValue()
    {
        var ctx = _sut.DataProvider;
        Execute(ctx, "drop table if exists output_into_computed_127");
        Execute(ctx, "create table output_into_computed_127 (id bigint identity(1,1) primary key, basis int not null, total as (basis * 2) persisted)");

        try
        {
            ctx.CreateInsertBuilder<OutputIntoComputedEntity>().Values(new OutputIntoComputedEntity { Basis = 21 }).Insert();
            ctx.CreateInsertBuilder<OutputIntoComputedEntity>().Values(new OutputIntoComputedEntity { Basis = 21 }).Insert();
            var ids = ctx.From<OutputIntoComputedEntity>().OrderBy(x => x.Id).Select(x => x.Id).ToList();
            ids.Should().HaveCount(2);
            var id1 = ids[0];
            var id2 = ids[1];

            var syncSql = ctx.CreateUpdateBuilder<OutputIntoComputedEntity>()
                .Set(x => x.Basis, 22)
                .Where(x => x.Id == id1)
                .Returning(x => new { x.Id, x.Total })
                .OutputIntoTableVariable("@t2", "id bigint, total int")
                .ToSql();

            syncSql.Should().StartWith("declare @t2 table (");
            syncSql.Should().Contain("output inserted.id, inserted.total into @t2 (id, total)");
            syncSql.Should().EndWith("; select id, total\n from @t2");

            var syncRows = ExecuteTableVariableBatch<OutputIntoTotalRow>(
                ctx, syncSql, new ProcedureParameter("p0", 22), new ProcedureParameter("id1", id1));

            syncRows.Should().ContainSingle();
            syncRows[0].Id.Should().Be(id1);
            syncRows[0].Total.Should().Be(44);

            var asyncSql = ctx.CreateUpdateBuilder<OutputIntoComputedEntity>()
                .Set(x => x.Basis, 22)
                .Where(x => x.Id == id2)
                .Returning(x => new { x.Id, x.Total })
                .OutputIntoTableVariable("@t3", "id bigint, total int")
                .ToSql();

            var asyncRows = await ExecuteTableVariableBatchAsync<OutputIntoTotalRow>(
                ctx, asyncSql,
                [new ProcedureParameter("p0", 22), new ProcedureParameter("id2", id2)],
                TestContext.Current.CancellationToken);

            asyncRows.Should().ContainSingle();
            asyncRows[0].Id.Should().Be(id2);
            asyncRows[0].Total.Should().Be(44);
        }
        finally
        {
            Execute(ctx, "drop table if exists output_into_computed_127");
        }
    }

    [Fact]
    public async Task OutputIntoTableVariable_Delete_ComputedColumn_ShouldReadBackComputedValue()
    {
        var ctx = _sut.DataProvider;
        Execute(ctx, "drop table if exists output_into_computed_127");
        Execute(ctx, "create table output_into_computed_127 (id bigint identity(1,1) primary key, basis int not null, total as (basis * 2) persisted)");

        try
        {
            ctx.CreateInsertBuilder<OutputIntoComputedEntity>().Values(new OutputIntoComputedEntity { Basis = 22 }).Insert();
            ctx.CreateInsertBuilder<OutputIntoComputedEntity>().Values(new OutputIntoComputedEntity { Basis = 22 }).Insert();
            var ids = ctx.From<OutputIntoComputedEntity>().OrderBy(x => x.Id).Select(x => x.Id).ToList();
            ids.Should().HaveCount(2);
            var id1 = ids[0];
            var id2 = ids[1];

            var syncSql = ctx.CreateDeleteBuilder<OutputIntoComputedEntity>()
                .Where(x => x.Id == id1)
                .Returning(x => new { x.Id, x.Total })
                .OutputIntoTableVariable("@t3", "id bigint, total int")
                .ToSql();

            syncSql.Should().StartWith("declare @t3 table (");
            syncSql.Should().Contain("output deleted.id, deleted.total into @t3 (id, total)");
            syncSql.Should().EndWith("; select id, total\n from @t3");

            var syncRows = ExecuteTableVariableBatch<OutputIntoTotalRow>(
                ctx, syncSql, new ProcedureParameter("id1", id1));

            syncRows.Should().ContainSingle();
            syncRows[0].Id.Should().Be(id1);
            syncRows[0].Total.Should().Be(44);

            var asyncSql = ctx.CreateDeleteBuilder<OutputIntoComputedEntity>()
                .Where(x => x.Id == id2)
                .Returning(x => new { x.Id, x.Total })
                .OutputIntoTableVariable("@t4", "id bigint, total int")
                .ToSql();

            var asyncRows = await ExecuteTableVariableBatchAsync<OutputIntoTotalRow>(
                ctx, asyncSql, [new ProcedureParameter("id2", id2)], TestContext.Current.CancellationToken);

            asyncRows.Should().ContainSingle();
            asyncRows[0].Id.Should().Be(id2);
            asyncRows[0].Total.Should().Be(44);

            ctx.From<OutputIntoComputedEntity>().Select(x => x.Id).ToList().Should().BeEmpty();
        }
        finally
        {
            Execute(ctx, "drop table if exists output_into_computed_127");
        }
    }

    private static IReadOnlyList<OutputIntoRow> ExecuteTableVariableBatch(
        IDataContext ctx, string sql, params ProcedureParameter[] parameters)
    {
        using var result = ctx.ExecuteRaw(sql, parameters);
        return result.Read<OutputIntoRow>();
    }

    private static IReadOnlyList<TRow> ExecuteTableVariableBatch<TRow>(
        IDataContext ctx, string sql, params ProcedureParameter[] parameters)
    {
        using var result = ctx.ExecuteRaw(sql, parameters);
        return result.Read<TRow>();
    }

    private static async Task<IReadOnlyList<TRow>> ExecuteTableVariableBatchAsync<TRow>(
        IDataContext ctx, string sql, ProcedureParameter[] parameters, CancellationToken cancellationToken)
    {
        await using var result = await ctx.ExecuteRawAsync(sql, parameters, cancellationToken);
        var rows = new List<TRow>();
        await foreach (var row in result.ReadAsync<TRow>(cancellationToken))
            rows.Add(row);

        return rows;
    }

    [SqlTable("output_into_row")]
    private sealed class OutputIntoRow
    {
        [Column("id")]
        public long Id { get; set; }

        [Column("name")]
        public string? Name { get; set; }
    }

    // E09: the computed column is mapped with DatabaseGeneratedOption.Computed, so Values(...)/Set(...) never
    // write it and it is only read back through Returning(...).
    [SqlTable("output_into_computed_127")]
    private sealed class OutputIntoComputedEntity
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("id")]
        public long Id { get; set; }

        [Column("basis")]
        public int Basis { get; set; }

        [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
        [Column("total")]
        public int Total { get; set; }
    }

    [SqlTable("output_into_computed_row")]
    private sealed class OutputIntoComputedRow
    {
        [Column("id")]
        public long Id { get; set; }

        [Column("basis")]
        public int Basis { get; set; }

        [Column("total")]
        public int Total { get; set; }
    }

    [SqlTable("output_into_total_row")]
    private sealed class OutputIntoTotalRow
    {
        [Column("id")]
        public long Id { get; set; }

        [Column("total")]
        public int Total { get; set; }
    }

    [Fact]
    [Trait("Issue", "218")]
    public void NextValueFor_BothAliases_ShouldAdvanceTheSameSequence()
    {
        var ctx = _sut.DataProvider;
        Execute(ctx, "drop sequence if exists dbo.t218_seq_aliases");
        Execute(ctx, "create sequence dbo.t218_seq_aliases as bigint start with 10 increment by 5 no cycle");

        try
        {
            // Both markers render the same NEXT VALUE FOR over one sequence object; the bare name and
            // the schema-qualified name reach the same object in dbo. Each query is limited to the
            // single seeded row by its WHERE clause (TOP/OFFSET are forbidden with NEXT VALUE FOR).
            _sut.SimpleEntity.Where(x => x.Id == 1).Select(x => SqlFunctions.SqlServer.next_value_for("t218_seq_aliases")).ToList()[0].Should().Be(10L);
            _sut.SimpleEntity.Where(x => x.Id == 1).Select(x => SqlFunctions.SqlServer.nextval("t218_seq_aliases")).ToList()[0].Should().Be(15L);
            _sut.SimpleEntity.Where(x => x.Id == 1).Select(x => SqlFunctions.SqlServer.next_value_for("dbo.t218_seq_aliases")).ToList()[0].Should().Be(20L);
        }
        finally
        {
            Execute(ctx, "drop sequence if exists dbo.t218_seq_aliases");
        }
    }

    [Fact]
    [Trait("Issue", "218")]
    public void NextValueFor_SameSequenceRepeatedInOneRow_ShouldReturnTheSameValue()
    {
        var ctx = _sut.DataProvider;
        Execute(ctx, "drop sequence if exists dbo.t218_seq_row");
        Execute(ctx, "create sequence dbo.t218_seq_row as bigint start with 1 increment by 1 no cycle");

        try
        {
            var row = _sut.SimpleEntity.Where(x => x.Id == 1).Select(x => new
            {
                A = SqlFunctions.SqlServer.next_value_for("t218_seq_row"),
                B = SqlFunctions.SqlServer.nextval("t218_seq_row")
            }).ToList()[0];

            // T-SQL generates one value per row even when the same sequence is referenced twice.
            row.A.Should().Be(1L);
            row.B.Should().Be(1L);
        }
        finally
        {
            Execute(ctx, "drop sequence if exists dbo.t218_seq_row");
        }
    }

    [Fact]
    [Trait("Issue", "218")]
    public void NextValueFor_BigintBoundaries_ShouldMaterializeAsLong()
    {
        var ctx = _sut.DataProvider;
        Execute(ctx, "drop sequence if exists dbo.t218_seq_max");
        Execute(ctx, "drop sequence if exists dbo.t218_seq_min");
        Execute(ctx, "create sequence dbo.t218_seq_max as bigint start with 9223372036854775807 increment by 1 no cycle");
        Execute(ctx, "create sequence dbo.t218_seq_min as bigint start with -9223372036854775808 increment by -1 no cycle");

        try
        {
            _sut.SimpleEntity.Where(x => x.Id == 1).Select(x => SqlFunctions.SqlServer.next_value_for("t218_seq_max")).ToList()[0].Should().Be(long.MaxValue);
            _sut.SimpleEntity.Where(x => x.Id == 1).Select(x => SqlFunctions.SqlServer.next_value_for("t218_seq_min")).ToList()[0].Should().Be(long.MinValue);
        }
        finally
        {
            Execute(ctx, "drop sequence if exists dbo.t218_seq_max");
            Execute(ctx, "drop sequence if exists dbo.t218_seq_min");
        }
    }

    [Fact]
    [Trait("Issue", "218")]
    public void NextValueFor_ExhaustedNoCycle_ShouldErrorNotWrapAround()
    {
        var ctx = _sut.DataProvider;
        Execute(ctx, "drop sequence if exists dbo.t218_seq_exhaust");
        Execute(ctx, "create sequence dbo.t218_seq_exhaust as bigint start with 9223372036854775806 increment by 1 no cycle");

        try
        {
            _sut.SimpleEntity.Where(x => x.Id == 1).Select(x => SqlFunctions.SqlServer.next_value_for("t218_seq_exhaust")).ToList()[0].Should().Be(9223372036854775806L);
            _sut.SimpleEntity.Where(x => x.Id == 1).Select(x => SqlFunctions.SqlServer.next_value_for("t218_seq_exhaust")).ToList()[0].Should().Be(long.MaxValue);

            // NO CYCLE: the next call must fail on the server and must not wrap around to the minimum.
            var act = () => _sut.SimpleEntity
                .Where(x => x.Id == 1)
                .Select(x => SqlFunctions.SqlServer.next_value_for("t218_seq_exhaust"))
                .ToList();

            act.Should().Throw<SqlException>().WithMessage("*sequence*");
        }
        finally
        {
            Execute(ctx, "drop sequence if exists dbo.t218_seq_exhaust");
        }
    }

    [Fact]
    [Trait("Issue", "218")]
    public void NextValueFor_InWhereClause_ShouldBeRejectedByTheServer()
    {
        var ctx = _sut.DataProvider;
        Execute(ctx, "drop sequence if exists dbo.t218_seq_where");
        Execute(ctx, "create sequence dbo.t218_seq_where as bigint start with 1 increment by 1 no cycle");

        try
        {
            // T-SQL forbids NEXT VALUE FOR in a WHERE clause. Our surface declares only value positions
            // supported, so the marker is passed through and the server rejects the statement — there is
            // no client-side fallback that could fabricate a value.
            var act = () => _sut.SimpleEntity
                .Where(x => SqlFunctions.SqlServer.next_value_for("t218_seq_where") > 0)
                .Select(x => x.Id)
                .ToList();

            act.Should().Throw<SqlException>();
        }
        finally
        {
            Execute(ctx, "drop sequence if exists dbo.t218_seq_where");
        }
    }

    [Fact]
    [Trait("Issue", "218")]
    public void NextValueFor_MultipleRows_ShouldReturnDistinctConsecutiveValues()
    {
        var ctx = _sut.DataProvider;
        Execute(ctx, "drop sequence if exists dbo.t218_seq_rows");
        Execute(ctx, "create sequence dbo.t218_seq_rows as bigint start with 100 increment by 1 no cycle");

        try
        {
            // A multi-row source evaluates NEXT VALUE FOR once per row: every row must carry its own
            // value, and the N values must be exactly N distinct consecutive sequence values from 100
            // (no row sharing a value, no gap). The order is not asserted because T-SQL assigns the
            // values during evaluation, not in ORDER BY order.
            var rows = _sut.SimpleEntity
                .Select(x => new { x.Id, N = SqlFunctions.SqlServer.next_value_for("t218_seq_rows") })
                .ToList();

            rows.Should().NotBeEmpty();

            var values = rows.Select(r => r.N).ToList();
            values.Should().OnlyHaveUniqueItems();

            values.OrderBy(v => v).Should().Equal(Enumerable.Range(100, values.Count).Select(i => (long)i));
        }
        finally
        {
            Execute(ctx, "drop sequence if exists dbo.t218_seq_rows");
        }
    }

    // ---- T219 (#219): session/server identity runtime on the real SQL Server ----

    /// <summary>
    /// The SQL Server identity members execute on the server and materialize as nullable strings: the
    /// server-side identities (<c>@@SERVERNAME</c>, <c>SUSER_NAME()</c>, <c>ORIGINAL_LOGIN()</c>) are
    /// present, while the client-reported ones (<c>HOST_ID()</c>/<c>HOST_NAME()</c>/<c>APP_NAME()</c>)
    /// are nullable and never substituted by an empty string. Every projected value is cross-checked
    /// against the native function on the same held connection, which pins the exact rendering.
    /// </summary>
    [Fact]
    [Trait("PDCA", "T219")]
    public void SessionIdentity_SqlServerFunctions_ShouldExecuteAndMatchNativeValues()
    {
        var ctx = _sut.DataProvider;

        var projected = _sut.SimpleEntity.Where(x => x.Id == 1)
            .Select(_ => new
            {
                ServerName = SqlFunctions.SqlServer.server_name(),
                HostId = SqlFunctions.SqlServer.host_id(),
                HostName = SqlFunctions.SqlServer.host_name(),
                AppName = SqlFunctions.SqlServer.app_name(),
                SuserName = SqlFunctions.SqlServer.suser_name(),
                OriginalLogin = SqlFunctions.SqlServer.original_login()
            })
            .First();

        // Server identities are always present for a connected session.
        projected.ServerName.Should().NotBeNullOrWhiteSpace();
        projected.SuserName.Should().NotBeNullOrWhiteSpace();
        projected.OriginalLogin.Should().NotBeNullOrWhiteSpace();

        // Client-reported identities are nullable by contract: NULL or a real value, never "".
        (projected.HostId is null || projected.HostId.Length > 0).Should().BeTrue(
            "HOST_ID() is a nullable client value, never an empty string");
        (projected.HostName is null || projected.HostName.Length > 0).Should().BeTrue(
            "HOST_NAME() is a nullable client value, never an empty string");
        (projected.AppName is null || projected.AppName.Length > 0).Should().BeTrue(
            "APP_NAME() is a nullable client value, never an empty string");

        using var native = ctx.ExecuteRaw(
            "select @@SERVERNAME as server_name, HOST_ID() as host_id, HOST_NAME() as host_name, " +
            "APP_NAME() as app_name, SUSER_NAME() as suser_name, ORIGINAL_LOGIN() as original_login");

        var row = native.Read<SqlServerIdentityProbe>().Single();

        row.ServerName.Should().Be(projected.ServerName);
        row.HostId.Should().Be(projected.HostId);
        row.HostName.Should().Be(projected.HostName);
        row.AppName.Should().Be(projected.AppName);
        row.SuserName.Should().Be(projected.SuserName);
        row.OriginalLogin.Should().Be(projected.OriginalLogin);
    }

    /// <summary>
    /// #654: <c>spid()</c> renders <c>@@SPID</c> and returns the identifier of the current session:
    /// the projected value equals the raw <c>@@SPID</c> read on the same held connection.
    /// </summary>
    [Fact]
    [Trait("PDCA", "654")]
    public void SessionIdentity_Spid_ShouldMatchRawSpidInSameSession()
    {
        var ctx = _sut.DataProvider;

        var projected = _sut.SimpleEntity.Where(x => x.Id == 1)
            .Select(_ => SqlFunctions.SqlServer.spid())
            .First();

        projected.Should().BeGreaterThan((short)0, "@@SPID is the positive identifier of an active session");

        using var native = ctx.ExecuteRaw("select @@SPID as spid");

        var row = native.Read<SqlServerSpidProbe>().Single();

        row.Spid.Should().Be(projected);
    }

    private sealed class SqlServerSpidProbe
    {
        [Column("spid")]
        public short Spid { get; set; }
    }

    private sealed class SqlServerIdentityProbe
    {
        [Column("server_name")]
        public string? ServerName { get; set; }

        [Column("host_id")]
        public string? HostId { get; set; }

        [Column("host_name")]
        public string? HostName { get; set; }

        [Column("app_name")]
        public string? AppName { get; set; }

        [Column("suser_name")]
        public string? SuserName { get; set; }

        [Column("original_login")]
        public string? OriginalLogin { get; set; }
    }

    // ---- T266 (#266) test-only helpers ---------------------------------------------------------

    /// <summary>The typed row shape of a captured mutation (merge_entity: id int, name nvarchar(100)).</summary>
    private sealed class T266CapturedRow
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    /// <summary>A captured MERGE row, including the leading <c>$action</c> column.</summary>
    private sealed class T266MergeActionRow
    {
        public string Action { get; set; } = string.Empty;
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    /// <summary>One (id, name) row read from a table-variable source.</summary>
    private sealed class T266IdNameRow
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    /// <summary>One row of the join through the table-alias source.</summary>
    private sealed class T266JoinRow
    {
        public int Id { get; set; }
        public int SimpleId { get; set; }
    }

    /// <summary>A random merge_entity key with room for adjacent ids in the same test.</summary>
    private static int T266Key() => Random.Shared.Next(1_000_000, int.MaxValue - 64);

    /// <summary>
    /// Pass-through ADO.NET connection that counts what the driver actually executes. The counter is
    /// incremented inside <see cref="DbCommand"/> execution (sync and async, reader/non-query/scalar), so
    /// it observes server round trips, not renders: a batch rendered as one <c>;</c>-joined command text
    /// reaches the server once and counts once, while the naive "capture, then read" equivalent needs two
    /// commands and counts twice. The context never disposes a caller-supplied connection, so the test
    /// owns the lifetime.
    /// </summary>
    private sealed class T266CountingConnection : DbConnection
    {
        private readonly SqlConnection _inner;

        public T266CountingConnection(string connectionString) => _inner = new SqlConnection(connectionString);

        /// <summary>Commands the context allocated on this connection.</summary>
        public int CommandsCreated { get; private set; }

        /// <summary>Commands that actually executed against the server.</summary>
        public int Executions { get; private set; }

        public void Reset()
        {
            CommandsCreated = 0;
            Executions = 0;
        }

        internal void CountExecution() => Executions++;

        [AllowNull]
        public override string ConnectionString
        {
            get => _inner.ConnectionString;
            set => _inner.ConnectionString = value;
        }

        public override string Database => _inner.Database;

        public override string DataSource => _inner.DataSource;

        public override string ServerVersion => _inner.State == ConnectionState.Open ? _inner.ServerVersion : string.Empty;

        public override ConnectionState State => _inner.State;

        public override void ChangeDatabase(string databaseName) => _inner.ChangeDatabase(databaseName);

        public override void Close() => _inner.Close();

        public override void Open() => _inner.Open();

        public override Task OpenAsync(CancellationToken cancellationToken) => _inner.OpenAsync(cancellationToken);

        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel)
            => _inner.BeginTransaction(isolationLevel);

        protected override DbCommand CreateDbCommand()
        {
            CommandsCreated++;
            return new T266CountingCommand(this, _inner.CreateCommand());
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _inner.Dispose();

            base.Dispose(disposing);
        }
    }

    /// <summary>Pass-through <see cref="DbCommand"/> that reports every execution to its connection.</summary>
    private sealed class T266CountingCommand : DbCommand
    {
        private readonly T266CountingConnection _owner;
        private readonly SqlCommand _inner;

        public T266CountingCommand(T266CountingConnection owner, SqlCommand inner)
        {
            _owner = owner;
            _inner = inner;
        }

        [AllowNull]
        public override string CommandText
        {
            get => _inner.CommandText;
            set => _inner.CommandText = value;
        }

        public override int CommandTimeout
        {
            get => _inner.CommandTimeout;
            set => _inner.CommandTimeout = value;
        }

        public override CommandType CommandType
        {
            get => _inner.CommandType;
            set => _inner.CommandType = value;
        }

        public override bool DesignTimeVisible
        {
            get => _inner.DesignTimeVisible;
            set => _inner.DesignTimeVisible = value;
        }

        public override UpdateRowSource UpdatedRowSource
        {
            get => _inner.UpdatedRowSource;
            set => _inner.UpdatedRowSource = value;
        }

        protected override DbConnection? DbConnection
        {
            get => _owner;
            set => _ = value;
        }

        protected override DbParameterCollection DbParameterCollection => _inner.Parameters;

        protected override DbTransaction? DbTransaction
        {
            get => _inner.Transaction;
            set => _inner.Transaction = (SqlTransaction?)value;
        }

        public override void Cancel() => _inner.Cancel();

        public override void Prepare() => _inner.Prepare();

        public override int ExecuteNonQuery()
        {
            _owner.CountExecution();
            return _inner.ExecuteNonQuery();
        }

        public override object? ExecuteScalar()
        {
            _owner.CountExecution();
            return _inner.ExecuteScalar();
        }

        public override async Task<int> ExecuteNonQueryAsync(CancellationToken cancellationToken)
        {
            _owner.CountExecution();
            return await _inner.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public override async Task<object?> ExecuteScalarAsync(CancellationToken cancellationToken)
        {
            _owner.CountExecution();
            return await _inner.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        }

        protected override DbParameter CreateDbParameter() => _inner.CreateParameter();

        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
        {
            _owner.CountExecution();
            return _inner.ExecuteReader(behavior);
        }

        protected override async Task<DbDataReader> ExecuteDbDataReaderAsync(CommandBehavior behavior, CancellationToken cancellationToken)
        {
            _owner.CountExecution();
            return await _inner.ExecuteReaderAsync(behavior, cancellationToken).ConfigureAwait(false);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _inner.Dispose();

            base.Dispose(disposing);
        }
    }

    [Fact]
    public void CurrentTimezoneId_ShouldExecuteLive()
    {
        var r = _sut.SimpleEntity
            .Where(x => x.Id == 1)
            .Select(x => new
            {
                TzId = SqlFunctions.SqlServer.current_timezone_id(),
                TzName = SqlFunctions.SqlServer.current_timezone()
            })
            .First();

        r.TzId.Should().Be("UTC");
        r.TzName.Should().Contain("UTC");
    }

    [Fact]
    public void StatsDate_ShouldResolveSeededTableAndReturnNullForMissingIndex()
    {
        var r = _sut.SimpleEntity
            .Where(x => x.Id == 1)
            .Select(x => new
            {
                TableId = SqlFunctions.SqlServer.object_id("simple_entity"),
                Missing = SqlFunctions.SqlServer.stats_date(SqlFunctions.SqlServer.object_id("simple_entity"), 99)
            })
            .First();

        r.TableId.Should().BeGreaterThan(0);
        r.Missing.Should().BeNull();
    }

    [Fact]
    public void JsonArrayAgg_ShouldAggregateSeededIds()
    {
        var r = _sut.SimpleEntity
            .Select(x => new { Vals = SqlFunctions.SqlServer.json_arrayagg(x.Id) })
            .First();

        r.Vals.Should().StartWith("[");
        r.Vals.Should().EndWith("]");
        r.Vals.Should().Contain("1");
        r.Vals.Should().Contain("10");
    }

    [Fact]
    public void PercentileBare_ShouldThrowNotSupported()
    {
        var act = () => _sut.SimpleEntity
            .Select(x => new { V = SqlFunctions.SqlServer.percentile(0.5, x.Id) })
            .First();

        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void ApproxCountDistinct_NullStringOperand_ShouldThrowTypedNull()
    {
        var act = () => _sut.SimpleEntity
            .Select(x => new { V = SqlFunctions.SqlServer.approx_count_distinct((string?)null) })
            .First();

        // The version-gated refusal (undeclared dialect version on the external route) and the
        // typed-NULL refusal (declared-version route) are both NotSupportedException.
        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void ApproxPercentileCont_ConstantSortKey_ShouldThrow()
    {
        var act = () => _sut.SimpleEntity
            .Select(x => new { V = SqlFunctions.SqlServer.approx_percentile_cont(0.5, 5) })
            .First();

        // The version-gated refusal (external route) and the constant-sort-key refusal
        // (declared-version route) are both NotSupportedException.
        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void GroupingId_CapturedArray_ShouldThrow()
    {
        object?[] captured = { "anything" };
        var act = () => _sut.SimpleEntity
            .GroupBy(x => x.Id)
            .Select(x => new { x.Id, V = SqlFunctions.SqlServer.grouping_id(captured) })
            .ToList();

        // SqlBuilder validates grouping arguments against the GROUP BY list before the
        // translator's inline-array check can run.
        act.Should().Throw<BuildSqlCommandException>()
            .WithMessage("*GROUPING_ID*GROUP BY*");
    }

    [Fact]
    public void GroupingId_WithACapturedWhere_ShouldExecute()
    {
        var threshold = 0;

        var rows = _sut.SimpleEntity
            .Where(x => x.Id > threshold)
            .GroupBy(x => x.Id)
            .Select(x => new { x.Id, G = SqlFunctions.SqlServer.grouping_id(x.Id) })
            .ToList();

        rows.Should().HaveCount(10);
        rows.Should().OnlyContain(r => r.G == 0);
    }

    private static void Execute(IDataContext ctx, string sql)
    {
        ((DataContext)ctx).EnsureConnectionOpen();
        using var cmd = ((DataContext)ctx).CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }
}
