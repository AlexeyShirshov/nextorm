using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using NextORM.Core;
using NextORM.SqlServer;

namespace NextORM.Integration.Tests;

/// <summary>
/// Table-variable capture shapes that are not "plain" inserts (string constant values, a
/// generated identity column, an insert-from-select source), executed live on SQL Server in a
/// single batch: the capture registers, the captured rows read back through the same batch, and
/// the permanent table holds the inserted rows.
/// </summary>
[Collection("SqlServer")]
public sealed class BatchCapturePlainShapeTests : ProviderTestSuite
{
    protected override ITestProvider Provider => SqlServerTestProvider.Instance;

    [Fact]
    public void StringConstantInsertCapture_ReadsCapturedRows()
    {
        using var connection = new SqlConnection(SqlServerContainer.ConnectionString);
        connection.Open();
        using IDataContext ctx = new SqlServerDataContext(connection, new DataContextBuilder());
        ExecuteSetup(connection, """
            create table pbc_capture (id int not null primary key, label nvarchar(50) not null);
            insert into pbc_capture values (90601, 'seed');
            """);
        try
        {
            var mutation = ctx.CreateInsertBuilder<PbcRow>()
                .Value(x => x.Id, 90602)
                .Value(x => x.Label, "captured")
                .Returning(x => new PbcCaptureRow { Id = x.Id });
            var batch = ctx.CreateBatchBuilder();
            batch.OutputIntoTableVariable(mutation, "@cap", "id int");
            batch.AddQuery(batch.FromOutput<PbcCaptureRow>("@cap")
                .OrderBy(row => row.Id)
                .Select(row => new PbcCaptureRow { Id = row.Id }));

            var rows = batch.Execute().Read<PbcCaptureRow>().ToArray();

            rows.Should().ContainSingle().Which.Id.Should().Be(90602);
            ctx.From<PbcRow>().Where(x => x.Id == 90602).Select(x => x.Label).ToList()
                .Should().Equal("captured");
        }
        finally
        {
            ExecuteSetup(connection, "drop table pbc_capture;");
        }
    }

    [Fact]
    public void IdentityInsertCapture_ReadsCapturedRows()
    {
        using var connection = new SqlConnection(SqlServerContainer.ConnectionString);
        connection.Open();
        using IDataContext ctx = new SqlServerDataContext(connection, new DataContextBuilder());
        ExecuteSetup(connection, """
            create table pbc_identity (id int identity(1,1) not null primary key, label nvarchar(50) not null);
            insert into pbc_identity (label) values ('seed');
            """);
        try
        {
            var mutation = ctx.CreateInsertBuilder<PbcIdentityRow>()
                .Value(x => x.Label, "generated")
                .Returning(x => new PbcCaptureRow { Id = x.Id });
            var batch = ctx.CreateBatchBuilder();
            batch.OutputIntoTableVariable(mutation, "@capid", "id int");
            batch.AddQuery(batch.FromOutput<PbcCaptureRow>("@capid")
                .Select(row => new PbcCaptureRow { Id = row.Id }));

            var rows = batch.Execute().Read<PbcCaptureRow>().ToArray();

            rows.Should().ContainSingle();
            rows[0].Id.Should().BeGreaterThan(1);
        }
        finally
        {
            ExecuteSetup(connection, "drop table pbc_identity;");
        }
    }

    [Fact]
    public void InsertFromSelectCapture_ReadsCapturedRows()
    {
        using var connection = new SqlConnection(SqlServerContainer.ConnectionString);
        connection.Open();
        using IDataContext ctx = new SqlServerDataContext(connection, new DataContextBuilder());
        ExecuteSetup(connection, """
            create table pbc_capture (id int not null primary key, label nvarchar(50) not null);
            insert into pbc_capture values (90611, 'seed');
            """);
        try
        {
            var mutation = ctx.CreateInsertBuilder<PbcRow>()
                .Values(ctx.From<PbcRow>().Where(x => x.Id == 90611), s => new PbcRow { Id = s.Id + 1, Label = s.Label })
                .Returning(x => new PbcCaptureRow { Id = x.Id });
            var batch = ctx.CreateBatchBuilder();
            batch.OutputIntoTableVariable(mutation, "@capsrc", "id int");
            batch.AddQuery(batch.FromOutput<PbcCaptureRow>("@capsrc")
                .Select(row => new PbcCaptureRow { Id = row.Id }));

            var rows = batch.Execute().Read<PbcCaptureRow>().ToArray();

            rows.Should().ContainSingle().Which.Id.Should().Be(90612);
            ctx.From<PbcRow>().OrderBy(x => x.Id).Select(x => x.Id).ToList()
                .Should().Equal(90611, 90612);
        }
        finally
        {
            ExecuteSetup(connection, "drop table pbc_capture;");
        }
    }

    [Fact]
    public void ConverterColumnInsertCapture_ReadsCapturedRows()
    {
        using var connection = new SqlConnection(SqlServerContainer.ConnectionString);
        connection.Open();
        using IDataContext ctx = new SqlServerDataContext(connection, new DataContextBuilder());
        ExecuteSetup(connection, """
            create table pbc_conv (id int not null primary key, state int not null);
            insert into pbc_conv values (90621, 2);
            """);
        try
        {
            var mutation = ctx.CreateInsertBuilder<PbcConvRow>()
                .Value(x => x.Id, 90622)
                .Value(x => x.State, PbcState.Active)
                .Returning(x => new PbcConvCaptureRow { Id = x.Id, State = x.State });
            var batch = ctx.CreateBatchBuilder();
            batch.OutputIntoTableVariable(mutation, "@capconv", "id int, state int");
            batch.AddQuery(batch.FromOutput<PbcConvCaptureRow>("@capconv")
                .Select(row => new PbcConvCaptureRow { Id = row.Id, State = row.State }));

            var rows = batch.Execute().Read<PbcConvCaptureRow>().ToArray();

            rows.Should().ContainSingle().Which.State.Should().Be(PbcState.Active);
            ctx.From<PbcConvRow>().Where(x => x.Id == 90622).Select(x => x.State).ToList()
                .Should().Equal(PbcState.Active);
        }
        finally
        {
            ExecuteSetup(connection, "drop table pbc_conv;");
        }
    }

    private static void ExecuteSetup(SqlConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private sealed class PbcCaptureRow
    {
        public int Id { get; init; }
    }

    private enum PbcState
    {
        Active = 1,
        Paused = 2
    }

    private sealed class PbcStateConverter : ValueConverter<PbcState, int>
    {
        public override int ConvertToProvider(PbcState model) => (int)model;
        public override PbcState ConvertFromProvider(int provider) => (PbcState)provider;
    }

    private sealed class PbcConvCaptureRow
    {
        public int Id { get; init; }
        public PbcState State { get; init; }
    }

    [SqlTable("pbc_conv")]
    private sealed class PbcConvRow
    {
        [Key]
        public int Id { get; set; }

        [ValueConverter(typeof(PbcStateConverter))]
        public PbcState State { get; set; }
    }

    [SqlTable("pbc_capture")]
    private sealed class PbcRow
    {
        [Key]
        public int Id { get; set; }
        public string Label { get; set; } = "";
    }

    [SqlTable("pbc_identity")]
    private sealed class PbcIdentityRow
    {
        [Key, DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }
        public string Label { get; set; } = "";
    }
}
