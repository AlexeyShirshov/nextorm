using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.MariaDb;

namespace NextORM.Integration.Tests;

/// <summary>
/// QFN-001-MARIADB (issue #622): <c>SqlFunctions.Sql.count()</c> without <c>GroupBy</c> or
/// pagination counts all rows. MariaDB has no <see cref="CommonTestSuite"/>-based class, so the
/// shared bare-count shape is re-pinned here against a real MariaDB server.
/// </summary>
public sealed class MariaDbSqlCountIntegrationTests : IDisposable
{
    private readonly MariaDbDataContext _ctx;

    public MariaDbSqlCountIntegrationTests()
    {
        Assert.SkipUnless(MariaDbContainer.IsAvailable, MariaDbContainer.Failure ?? "MariaDB is not available.");

        _ctx = new MariaDbDataContext(MariaDbContainer.ConnectionString, new DataContextBuilder());
        Seed();
    }

    public void Dispose() => _ctx.Dispose();

    [Fact]
    public void SqlCount_WithoutGroupByOrPaging_CountsAllRows()
    {
        var cnt = _ctx.From<Qfn622Row>().Select(e => SqlFunctions.Sql.count()).First();

        cnt.Should().Be(4);
    }

    private void Seed()
    {
        Execute("drop table if exists q622_qfn_rows");
        Execute("create table q622_qfn_rows (id int not null primary key, score int null)");
        Execute("insert into q622_qfn_rows (id, score) values (1, 10), (2, 20), (3, 30), (4, 40)");
    }

    private void Execute(string sql)
    {
        _ctx.EnsureConnectionOpen();
        using var cmd = _ctx.CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }
}

[SqlTable("q622_qfn_rows")]
internal sealed class Qfn622Row
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("score")]
    public int? Score { get; set; }
}
