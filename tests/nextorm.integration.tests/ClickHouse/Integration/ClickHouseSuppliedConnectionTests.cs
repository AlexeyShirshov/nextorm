using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using FluentAssertions;
using ClickHouse.Driver.ADO;
using NextORM.ClickHouse;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// DCX-004-CH (issue #624): a caller-supplied <see cref="System.Data.Common.DbConnection"/> against
/// a real ClickHouse server. <see cref="ClickHouseDataContext"/> accepts a supplied
/// <c>DbConnection</c> that it does not dispose (its documented contract); this pins that contract
/// live, mirroring the SQLite ConnectionManagementTests supplied-connection ownership fact and
/// complementing the caller-owned client fact in T305ClickHouseSettingsTests.
/// </summary>
[Collection("ClickHouse")]
public sealed class ClickHouseSuppliedConnectionTests : IDisposable
{
    private readonly IDataContext _seedContext;

    public ClickHouseSuppliedConnectionTests()
    {
        Assert.SkipUnless(ClickHouseContainer.IsAvailable, ClickHouseContainer.Failure ?? "ClickHouse is not available.");

        _seedContext = new ClickHouseDataContext(ClickHouseContainer.ConnectionString, new DataContextBuilder());
        Seed();
    }

    public void Dispose() => _seedContext.Dispose();

    [Fact]
    public void Dispose_WithSuppliedConnection_LeavesItOpenAndUsable()
    {
        using var supplied = new ClickHouseConnection(ClickHouseContainer.ConnectionString);
        supplied.Open();

        using (var context = new ClickHouseDataContext(supplied, new DataContextBuilder()))
        {
            context.GetConnection().Should().BeSameAs(supplied);

            var names = context.From<Ch624OwnedRow>()
                .OrderBy(x => x.Id)
                .Select(x => x.Name)
                .ToList();
            names.Should().Equal("one", "two");
        }

        supplied.State.Should().Be(ConnectionState.Open,
            "the context must not dispose a connection supplied by the application");

        using var probe = supplied.CreateCommand();
        probe.CommandText = "select 1";
        Convert.ToInt32(probe.ExecuteScalar()).Should().Be(1,
            "the caller still owns a usable connection after the context is gone");
    }

    private void Seed()
    {
        Execute("drop table if exists ch624_owned");
        Execute("create table ch624_owned (id Int32, name Nullable(String)) engine = Memory");
        Execute("insert into ch624_owned (id, name) values (1, 'one'), (2, 'two')");
    }

    private void Execute(string sql)
    {
        ((DataContext)_seedContext).EnsureConnectionOpen();
        using var cmd = ((DataContext)_seedContext).CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }
}

[SqlTable("ch624_owned")]
internal sealed class Ch624OwnedRow
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("name")]
    public string? Name { get; set; }
}
