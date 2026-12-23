using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// QSL-002-CH (issue #624): replacing the SQL of a typed query with <c>WithSql</c> against a real
/// ClickHouse server. Mirrors the WithSql arm of the SQLite-only
/// SqliteSharedPlanBindingTests.RawOverride fact: each call binds its own parameter object, so the
/// second execution must not observe the first call's parameter value.
/// </summary>
[Collection("ClickHouse")]
public sealed class ClickHouseWithSqlOverrideTests : IDisposable
{
    private readonly IDataContext _ctx;

    public ClickHouseWithSqlOverrideTests()
    {
        Assert.SkipUnless(ClickHouseContainer.IsAvailable, ClickHouseContainer.Failure ?? "ClickHouse is not available.");

        _ctx = new ClickHouseDataContext(ClickHouseContainer.ConnectionString, new DataContextBuilder());
        Seed();
    }

    public void Dispose() => _ctx.Dispose();

    [Fact]
    public void WithSql_ShouldReplaceTypedQuerySqlAndBindCurrentCallParameter()
    {
        var sql = "select id from ch624_withsql where id = @Target";

        ExecuteWithSql(1).Should().Equal(1);
        ExecuteWithSql(2).Should().Equal(new[] { 2 }, "each raw statement must bind its own parameter object");
        ExecuteWithSql(1).Should().Equal(1);

        List<int> ExecuteWithSql(int target)
        {
            var query = _ctx.From<Ch624WithSqlRow>().Select(row => row.Id);
            return query.WithSql(sql, new { Target = target }).ToList();
        }
    }

    private void Seed()
    {
        Execute("drop table if exists ch624_withsql");
        Execute("create table ch624_withsql (id Int32) engine = Memory");
        Execute("insert into ch624_withsql (id) values (1), (2), (3)");
    }

    private void Execute(string sql)
    {
        ((DataContext)_ctx).EnsureConnectionOpen();
        using var cmd = ((DataContext)_ctx).CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }
}

[SqlTable("ch624_withsql")]
internal sealed class Ch624WithSqlRow
{
    [Key]
    [Column("id")]
    public int Id { get; set; }
}
