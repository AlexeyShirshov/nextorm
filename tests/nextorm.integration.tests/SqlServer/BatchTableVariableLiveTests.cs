using System.Data;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using NextORM.Core;
using NextORM.SqlServer;

namespace NextORM.Integration.Tests;

[Collection("SqlServer")]
public sealed class BatchTableVariableLiveTests : ProviderTestSuite
{
    protected override ITestProvider Provider => SqlServerTestProvider.Instance;

    [Fact]
    public void ProcedureRowsUseOrdinalMappingAndFollowOtherMutationsInOneBatch()
    {
        var ctx = _sut.DataProvider;
        var proc = "dbo.nextorm_t425_" + Guid.NewGuid().ToString("N");
        using (ctx.ExecuteRaw($"create procedure {proc} @p int as begin set nocount on; select @p as DifferentKey, @p + 10 as DifferentValue; end")) { }
        try
        {
            foreach (var input in new[] { 17, 81 })
            {
                var batch = ctx.CreateBatchBuilder();
                var variable = batch.DeclareTableVariable<Row>("r", s => s.Property(x => x.Id).HasName("local_id"));
                var insert = batch.InsertInto(variable, x => new { x.Id, x.Value });
                insert.FromValues(new Row { Id = -1, Value = 1 });
                insert.FromProcedure(proc, new ProcedureParameter("p", input, DbType: DbType.Int32));
                insert.FromSelect(batch.From(variable).Where(x => x.Id == -1).Select(x => new { Id = x.Id - 1, x.Value }));
                batch.Update(variable, x => x.Value, 999, x => x.Id == input);
                batch.Delete(variable, x => x.Id == -1);
                var rows = batch.Query(batch.From(variable).OrderBy(x => x.Id).Select(x => new { x.Id, x.Value })).ToList();
                rows.Should().Equal(new { Id = -2, Value = 1 }, new { Id = input, Value = 999 });

                var original = ctx.CreateBatchBuilder();
                var output = original.DeclareTableVariable<Row>("r");
                original.InsertInto(output, x => new { x.Id, x.Value }).FromProcedure(proc, new ProcedureParameter("p", input));
                original.Query(original.From(output).Select(x => x.Value)).ToList().Should().Equal(input + 10);
            }
        }
        finally
        {
            using var cleanup = ctx.ExecuteRaw($"drop procedure if exists {proc}");
        }
    }

    [Fact]
    public void TypedTemporaryTableReadsProcedureRowsWithoutLeakingIntoTheSession()
    {
        using var connection = new SqlConnection(SqlServerContainer.ConnectionString);
        connection.Open();
        using IDataContext ctx = new SqlServerDataContext(connection, new DataContextBuilder());
        using var command = connection.CreateCommand();
        var procedure = "dbo.nextorm_t442_" + Guid.NewGuid().ToString("N");
        command.CommandText = $"create procedure {procedure} @p int as select @p as DifferentId, @p * 1.25 as DifferentTotal";
        command.ExecuteNonQuery();
        try
        {
            var batch = ctx.CreateBatchBuilder();
            var table = batch.CreateTempTable<ProcedureRow>("#r", schema =>
                schema.Property(x => x.Total).DecimalPrecision(18, 2));
            batch.InsertInto(table, x => new { x.Id, x.Total })
                .FromProcedure(procedure, new ProcedureParameter("p", 42, DbType: DbType.Int32));
            var query = batch.Query(batch.From(table).Select(x => new { x.Id, x.Total }));
            query.ToSql().Should().Contain("create table [#r]").And.Contain("decimal(18,2)")
                .And.Contain("insert into [#r]").And.Contain("exec");

            command.CommandText = "select object_id('tempdb..#r')";
            for (var i = 0; i < 2; i++)
            {
                query.ToList().Should().Equal(new { Id = 42, Total = 52.50m });
                command.ExecuteScalar().Should().Be(DBNull.Value);
            }

            var emptyBatch = ctx.CreateBatchBuilder();
            var empty = emptyBatch.CreateTempTable<ProcedureRow>("#r");
            var emptyQuery = emptyBatch.Query(emptyBatch.From(empty).Select(x => x.Id));
            emptyQuery.ToList().Should().BeEmpty();
            command.ExecuteScalar().Should().Be(DBNull.Value);

            command.CommandText = "create table #r (id int not null); insert into #r values (73)";
            command.ExecuteNonQuery();
            FluentActions.Invoking(() => query.ToList()).Should().Throw<SqlException>()
                .WithMessage("*already exists*");
            command.CommandText = "select id from #r";
            command.ExecuteScalar().Should().Be(73);
        }
        finally
        {
            command.CommandText = $"drop procedure {procedure}";
            command.ExecuteNonQuery();
        }
    }

    [Fact]
    public void JoinAndIndependentResultSetsReadTheSameDeclaration()
    {
        var ctx = _sut.DataProvider;
        var batch = ctx.CreateBatchBuilder();
        var left = batch.DeclareTableVariable<Row>("r");
        var right = batch.DeclareTableVariable<Row>("s", s => s.Property(x => x.Value).HasName("local_value"));
        batch.InsertInto(left, x => new { x.Id, x.Value }).FromValues(new Row { Id = 1, Value = 10 });
        batch.InsertInto(right, x => new { x.Id, x.Value }).FromValues(new Row { Id = 1, Value = 20 });
        batch.AddQuery(batch.From(left).Join(batch.From(right), (a, b) => a.Id == b.Id)
            .Select(x => x.Item1.Value + x.Item2.Value));
        batch.AddQuery(batch.From(left).Select(x => x.Id));
        batch.AddQuery(batch.From(right).Select(x => x.Value));

        var result = batch.Execute();
        result.Read<int>().Should().Equal(30);
        result.Read<int>().Should().Equal(1);
        result.Read<int>().Should().Equal(20);
    }

    [Fact]
    public void WideTypedTableVariable_DeclaresAllBoundTypesAndRoundTripsSubset()
    {
        var ctx = _sut.DataProvider;
        var batch = ctx.CreateBatchBuilder();
        var variable = batch.DeclareTableVariable<WideRow>("wide", schema =>
        {
            schema.Property(x => x.Id).HasName("wide_id");
            schema.Property(x => x.S).HasName("label_text").HasLength(50).IsNullable(false);
            schema.Property(x => x.Blob).HasLength(100);
            schema.Property(x => x.M).DecimalPrecision(18, 2);
            schema.Property(x => x.Dt).IsNullable(true);
            // Columns outside the inserted subset stay nullable: a table variable has no defaults.
            schema.Property(x => x.Sb).IsNullable(true);
            schema.Property(x => x.Ush).IsNullable(true);
            schema.Property(x => x.I).IsNullable(true);
            schema.Property(x => x.Ui).IsNullable(true);
            schema.Property(x => x.Ul).IsNullable(true);
            schema.Property(x => x.C).IsNullable(true);
            schema.Property(x => x.Dto).IsNullable(true);
            schema.Property(x => x.Do).IsNullable(true);
            schema.Property(x => x.To).IsNullable(true);
            schema.Property(x => x.Span).IsNullable(true);
            schema.Property(x => x.Level).IsNullable(true);
        });
        var moment = new DateTime(2024, 3, 4, 5, 6, 7);
        var guid = Guid.Parse("11111111-2222-3333-4444-555555555555");
        batch.InsertInto(variable, x => new { x.Id, x.Flag, x.B, x.Sh, x.L, x.F, x.D, x.S, x.Blob, x.M, x.Dt, x.G })
            .FromValues(new WideRow
            {
                Id = 1, Flag = true, B = 7, Sb = -3, Sh = -300, Ush = 60000, I = 42, Ui = 4000000000u,
                L = 9000000000L, Ul = 123UL, F = 1.5f, D = 2.25, C = 'Z', S = "wide", Blob = [1, 2, 3],
                M = 123.45m, Dt = moment, Dto = new DateTimeOffset(moment, TimeSpan.FromHours(2)),
                Do = new DateOnly(2024, 3, 4), To = new TimeOnly(5, 6, 7), Span = TimeSpan.FromMinutes(30),
                G = guid, Level = LevelKind.High
            });
        batch.Update(variable, x => x.Span, TimeSpan.FromMinutes(90), x => x.Id == 1);
        batch.Delete(variable, x => x.Id == 999);
        var query = batch.Query(batch.From(variable).Select(x =>
            new { x.Id, x.Flag, x.B, x.Sh, x.L, x.F, x.D, x.S, x.Blob, x.M, x.Dt, x.G, x.Span }));

        query.ToSql().Should().Contain(
            "declare @wide table ([wide_id] int not null, [Flag] bit not null, [B] tinyint not null, " +
            "[Sb] smallint null, [Sh] smallint not null, [Ush] int null, [I] int null, " +
            "[Ui] bigint null, [L] bigint not null, [Ul] decimal(20,0) null, [F] real not null, " +
            "[D] float not null, [C] nchar(1) null, [label_text] nvarchar(50) not null, " +
            "[Blob] varbinary(100) not null, [M] decimal(18,2) not null, [Dt] datetime2 null, " +
            "[Dto] datetimeoffset null, [Do] date null, [To] time null, [Span] bigint null, " +
            "[G] uniqueidentifier not null, [Level] int null)");

        var rows = query.ToList();
        rows.Should().ContainSingle();
        var row = rows[0];
        row.Id.Should().Be(1);
        row.Flag.Should().BeTrue();
        row.B.Should().Be(7);
        row.Sh.Should().Be(-300);
        row.L.Should().Be(9000000000L);
        row.F.Should().Be(1.5f);
        row.D.Should().Be(2.25);
        row.S.Should().Be("wide");
        row.Blob.Should().BeEquivalentTo(new byte[] { 1, 2, 3 });
        row.M.Should().Be(123.45m);
        row.Dt.Should().Be(moment);
        row.G.Should().Be(guid);
        row.Span.Should().Be(TimeSpan.FromMinutes(90));
    }

    [Fact]
    public void MalformedTableVariableDeclarations_RefuseBeforeExecution()
    {
        var ctx = _sut.DataProvider;
        var batch = ctx.CreateBatchBuilder();

        FluentActions.Invoking(() => batch.DeclareTableVariable<Row>(new string('a', 129)))
            .Should().Throw<ArgumentException>().WithParameterName("variableName")
            .WithMessage("*cannot exceed 128 characters*");
        _ = batch.DeclareTableVariable<Row>("r");
        FluentActions.Invoking(() => batch.DeclareTableVariable<Row>("R"))
            .Should().Throw<InvalidOperationException>().WithMessage("*already registered*");
        FluentActions.Invoking(() => batch.CreateTempTable<Row>("r"))
            .Should().Throw<ArgumentException>().WithParameterName("tableName");
        FluentActions.Invoking(() => batch.CreateTempTable<Row>("#"))
            .Should().Throw<ArgumentException>().WithParameterName("tableName");
        FluentActions.Invoking(() => batch.CreateTempTable<Row>("#bad-name"))
            .Should().Throw<ArgumentException>().WithParameterName("tableName");
        _ = batch.CreateTempTable<Row>("#r");
        FluentActions.Invoking(() => batch.CreateTempTable<Row>("#r"))
            .Should().Throw<InvalidOperationException>().WithMessage("*already registered*");
    }

    [Fact]
    public void InvalidTableVariableSchema_RefusesBeforeExecution()
    {
        var ctx = _sut.DataProvider;
        var batch = ctx.CreateBatchBuilder();

        FluentActions.Invoking(() => batch.DeclareTableVariable<Row>("len1", s => s.Property(x => x.Id).HasLength(20)))
            .Should().Throw<ArgumentException>()
            .WithMessage("*Invalid length for the batch table variable column's bound type*");
        FluentActions.Invoking(() => batch.DeclareTableVariable<WideRow>("len2", s => s.Property(x => x.S).HasLength(0)))
            .Should().Throw<ArgumentException>().WithMessage("*Invalid length*");
        FluentActions.Invoking(() => batch.DeclareTableVariable<WideRow>("len3", s => s.Property(x => x.S).HasLength(4001)))
            .Should().Throw<ArgumentException>().WithMessage("*Invalid length*");
        FluentActions.Invoking(() => batch.DeclareTableVariable<ProcedureRow>("prec1",
                s => s.Property(x => x.Total).DecimalPrecision(0, 0)))
            .Should().Throw<ArgumentException>().WithMessage("*Invalid decimal precision or scale*");
        FluentActions.Invoking(() => batch.DeclareTableVariable<ProcedureRow>("prec2",
                s => s.Property(x => x.Total).DecimalPrecision(5, 10)))
            .Should().Throw<ArgumentException>().WithMessage("*Invalid decimal precision or scale*");
        FluentActions.Invoking(() => batch.DeclareTableVariable<Row>("prec3",
                s => s.Property(x => x.Id).DecimalPrecision(10, 2)))
            .Should().Throw<ArgumentException>().WithMessage("*Decimal precision applies only to decimal*");
        FluentActions.Invoking(() => batch.DeclareTableVariable<Row>("dupcol",
                s => s.Property(x => x.Value).HasName("Id")))
            .Should().Throw<ArgumentException>()
            .WithMessage("*Invalid or duplicate batch table variable column 'Id'*");
        FluentActions.Invoking(() => batch.DeclareTableVariable<UriRow>("uri"))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*Unsupported batch table variable column bound type 'Uri'*");
        FluentActions.Invoking(() => batch.DeclareTableVariable<EmptyRow>("empty"))
            .Should().Throw<ArgumentException>().WithParameterName("configure")
            .WithMessage("*between 1 and 1024 mapped columns*");
    }

    [Fact]
    public void TableVariableInsertRefusals_RefuseBeforeExecution()
    {
        var ctx = _sut.DataProvider;
        var batch = ctx.CreateBatchBuilder();
        var variable = batch.DeclareTableVariable<Row>("r");

        FluentActions.Invoking(() => batch.InsertInto(variable, x => new { First = x.Id, Second = x.Id }))
            .Should().Throw<ArgumentException>().WithMessage("*distinct mapped batch table variable columns*");
        FluentActions.Invoking(() => batch.InsertInto(variable, x => x.Id).FromValues(null!))
            .Should().Throw<ArgumentNullException>().WithParameterName("row");
        FluentActions.Invoking(() => batch.InsertInto(variable, x => x.Id).FromProcedure("a.b.c.d.e"))
            .Should().Throw<ArgumentException>().WithParameterName("procedureName");
        FluentActions.Invoking(() => batch.InsertInto(variable, x => x.Id).FromProcedure("dbo.GetRows",
                new ProcedureParameter("p", 1, ParameterDirection.Output)))
            .Should().Throw<ArgumentException>().WithMessage("*Only scalar input procedure arguments are supported*");
        FluentActions.Invoking(() => batch.InsertInto(variable, x => x.Id).FromProcedure("dbo.GetRows",
                new ProcedureParameter("p", 1, TypeName: "dbo.T")))
            .Should().Throw<ArgumentException>().WithMessage("*Only scalar input procedure arguments are supported*");
        FluentActions.Invoking(() => batch.InsertInto(variable, x => x.Id).FromProcedure("dbo.GetRows",
                new ProcedureParameter("p", new DataTable())))
            .Should().Throw<ArgumentException>().WithMessage("*Only scalar input procedure arguments are supported*");
        FluentActions.Invoking(() => batch.InsertInto(variable, x => x.Id).FromProcedure("dbo.GetRows",
                new ProcedureParameter("bad-name", 1)))
            .Should().Throw<ArgumentException>().WithMessage("*distinct, valid names*");
    }

    [Fact]
    public void WholeRowRead_UsesTableVariableShape()
    {
        var ctx = _sut.DataProvider;
        var batch = ctx.CreateBatchBuilder();
        var variable = batch.DeclareTableVariable<Row>("r", s => s.Property(x => x.Id).HasName("local_id"));
        batch.InsertInto(variable, x => new { x.Id, x.Value })
            .FromValues(new Row { Id = 7, Value = 70 });

        var rows = batch.Query(batch.From(variable).Select(x => x)).ToList();

        rows.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new Row { Id = 7, Value = 70 });
    }

    public enum LevelKind
    {
        Low = 0,
        High = 1
    }

    public sealed class WideRow
    {
        public int Id { get; set; }
        public bool Flag { get; set; }
        public byte B { get; set; }
        public sbyte Sb { get; set; }
        public short Sh { get; set; }
        public ushort Ush { get; set; }
        public int I { get; set; }
        public uint Ui { get; set; }
        public long L { get; set; }
        public ulong Ul { get; set; }
        public float F { get; set; }
        public double D { get; set; }
        public char C { get; set; }
        public string S { get; set; } = "";
        public byte[] Blob { get; set; } = [];
        public decimal M { get; set; }
        public DateTime Dt { get; set; }
        public DateTimeOffset Dto { get; set; }
        public DateOnly Do { get; set; }
        public TimeOnly To { get; set; }
        public TimeSpan Span { get; set; }
        public Guid G { get; set; }
        public LevelKind Level { get; set; }
    }

    private sealed class UriRow
    {
        public int Id { get; set; }
        public Uri? Link { get; set; }
    }

    private sealed class EmptyRow
    {
    }

    public sealed class Row
    {
        public int Id { get; set; }
        public int Value { get; set; }
    }

    public sealed class ProcedureRow
    {
        public int Id { get; set; }
        public decimal Total { get; set; }
    }
}
