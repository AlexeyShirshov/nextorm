using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// #653 live SQL Server proof: a typed INSERT writes a server-computed <c>spid()</c> value inline
/// in the same statement (no client fold, no extra round trip), and inside a batch the expression
/// is evaluated in the batch session between the steps — the inserted value reads back as the
/// <c>@@SPID</c> of the session that ran the batch. A second batch with a different expression
/// (<c>spid() + 1</c> into an <c>int</c> column) proves the cached executables do not mix variants.
/// </summary>
[Collection("SqlServer")]
public sealed class SqlServerInsertServerExpressionTests : ProviderTestSuite
{
    protected override ITestProvider Provider => SqlServerTestProvider.Instance;

    private static string Marker(string prefix) => prefix + Guid.NewGuid().ToString("N");

    // complex_entity.id is a plain NOT NULL key in the seed (no IDENTITY), so every inserted
    // row carries an explicit unique id; the marker string stays the cleanup/readback key.
    private static long NextId() => BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0) & long.MaxValue;

    private static short RawSpid(IDataContext ctx)
    {
        using var native = ctx.ExecuteRaw("select @@SPID as spid");
        return native.Read<SpidProbe>().Single().Spid;
    }

    private static void Cleanup(IDataContext ctx, string marker)
    {
        ctx.CreateDeleteBuilder<IComplexEntity>().Where(x => x.RequiredString == marker).Delete();
    }

    [Fact]
    [Trait("PDCA", "653")]
    public void Insert_SpidExpression_ShouldWriteCurrentSessionValue()
    {
        var ctx = _sut.DataProvider;
        var marker = Marker("i653single_");
        try
        {
            ctx.CreateInsertBuilder<IComplexEntity>()
                .Value(x => x.Id, NextId())
                .Value(x => x.TinyInt, (byte)1)
                .Value(x => x.Date, new DateTime(2024, 1, 1))
                .Value(x => x.RequiredString, marker)
                .Value(x => x.SmallInt, x => SqlFunctions.SqlServer.spid())
                .Insert()
                .Should().Be(1);

            var stored = ctx.From<IComplexEntity>()
                .Where(x => x.RequiredString == marker)
                .Select(x => x.SmallInt)
                .Single();

            stored.Should().Be(RawSpid(ctx), "@@SPID was evaluated by the server in the insert statement itself");
            stored.Should().BeGreaterThan((short)0);
        }
        finally
        {
            Cleanup(ctx, marker);
        }
    }

    [Fact]
    [Trait("PDCA", "653")]
    public void Batch_InsertSpidExpression_ShouldEvaluateInBatchSessionBetweenSteps()
    {
        var ctx = _sut.DataProvider;
        var first = Marker("i653batch_a_");
        var second = Marker("i653batch_b_");
        var variant = Marker("i653variant_");
        try
        {
            // The rendered batch carries @@SPID inline in both insert steps — no bound parameter
            // holds a client-computed session id.
            var readback = ctx.From<IComplexEntity>()
                .Where(x => x.RequiredString == first || x.RequiredString == second)
                .Select(x => new { x.RequiredString, x.SmallInt });
            var batchSql = BatchSpid(ctx, first, second).Query(readback).ToSql();
            batchSql.Split("@@SPID").Length.Should().Be(3, "both insert steps render @@SPID inline");

            var rows = BatchSpid(ctx, first, second).Query(readback).ToList();

            var spid = RawSpid(ctx);
            rows.Should().HaveCount(2);
            rows.Should().OnlyContain(row => row.SmallInt == spid,
                "both insert steps ran in the batch session and recorded its @@SPID");

            // A different expression variant in a later batch must not be served the first
            // batch's cached executable: spid() + 1 lands in the int column, SmallInt stays NULL.
            var variantRows = ctx.CreateBatchBuilder()
                .Insert(ctx.CreateInsertBuilder<IComplexEntity>()
                    .Value(x => x.Id, NextId())
                    .Value(x => x.TinyInt, (byte)1)
                    .Value(x => x.Date, new DateTime(2024, 1, 1))
                    .Value(x => x.RequiredString, variant)
                    .Value(x => x.Int, x => SqlFunctions.SqlServer.spid() + 1))
                .Query(ctx.From<IComplexEntity>()
                    .Where(x => x.RequiredString == variant)
                    .Select(x => new { x.SmallInt, x.Int }))
                .ToList();

            variantRows.Should().ContainSingle();
            variantRows[0].SmallInt.Should().BeNull();
            variantRows[0].Int.Should().Be(spid + 1, "the second variant rendered its own expression, not the cached @@SPID-only SQL");
        }
        finally
        {
            Cleanup(ctx, first);
            Cleanup(ctx, second);
            Cleanup(ctx, variant);
        }
    }

    private static BatchBuilder BatchSpid(IDataContext ctx, string first, string second)
        => ctx.CreateBatchBuilder()
            .Insert(ctx.CreateInsertBuilder<IComplexEntity>()
                .Value(x => x.Id, NextId())
                .Value(x => x.TinyInt, (byte)1)
                .Value(x => x.Date, new DateTime(2024, 1, 1))
                .Value(x => x.RequiredString, first)
                .Value(x => x.SmallInt, x => SqlFunctions.SqlServer.spid()))
            .Insert(ctx.CreateInsertBuilder<IComplexEntity>()
                .Value(x => x.Id, NextId())
                .Value(x => x.TinyInt, (byte)1)
                .Value(x => x.Date, new DateTime(2024, 1, 1))
                .Value(x => x.RequiredString, second)
                .Value(x => x.SmallInt, x => SqlFunctions.SqlServer.spid()));

    private sealed class SpidProbe
    {
        [Column("spid")]
        public short Spid { get; set; }
    }
}
