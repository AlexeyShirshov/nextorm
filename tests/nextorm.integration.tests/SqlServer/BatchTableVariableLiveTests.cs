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
