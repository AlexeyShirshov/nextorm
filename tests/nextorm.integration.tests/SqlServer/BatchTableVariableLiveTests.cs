using System.Data;
using FluentAssertions;
using NextORM.Core;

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
}
