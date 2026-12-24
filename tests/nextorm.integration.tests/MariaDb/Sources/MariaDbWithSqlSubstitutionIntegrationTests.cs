using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.MariaDb;

namespace NextORM.Integration.Tests;

/// <summary>
/// QSL-002-MARIADB (issue #622): <c>WithSql</c> replaces the generated SQL of a typed query
/// with supplied SQL text, executed on MariaDB itself. The supplied statement (with its own
/// parameter object) is what reaches the server, not the typed builder's predicate.
/// </summary>
public sealed class MariaDbWithSqlSubstitutionIntegrationTests : IDisposable
{
    private readonly MariaDbDataContext _ctx;

    public MariaDbWithSqlSubstitutionIntegrationTests()
    {
        Assert.SkipUnless(MariaDbContainer.IsAvailable, MariaDbContainer.Failure ?? "MariaDB is not available.");

        _ctx = new MariaDbDataContext(MariaDbContainer.ConnectionString, new DataContextBuilder());
        Seed();
    }

    public void Dispose() => _ctx.Dispose();

    [Fact]
    public void WithSql_Substitution_ExecutesSuppliedSqlWithSuppliedParameters()
    {
        List<int> ExecuteWithParameter(int target)
        {
            var query = _ctx.From<Qsl622Row>().Select(x => x.Id);
            return query.WithSql("select id from q622_qsl_rows where id = @Target", new { Target = target }).ToList();
        }

        // The supplied SQL, not the typed query, selects the row; each call binds its own parameter object.
        ExecuteWithParameter(2).Should().Equal(2);
        ExecuteWithParameter(3).Should().Equal(3);

        var literal = _ctx.From<Qsl622Row>()
            .Select(x => x.Id)
            .WithSql("select id from q622_qsl_rows where id > 1 order by id")
            .ToList();
        literal.Should().Equal(2, 3);
    }

    private void Seed()
    {
        Execute("drop table if exists q622_qsl_rows");
        Execute("create table q622_qsl_rows (id int not null primary key, label varchar(50) null)");
        Execute("insert into q622_qsl_rows (id, label) values (1, 'r1'), (2, 'r2'), (3, 'r3')");
    }

    private void Execute(string sql)
    {
        _ctx.EnsureConnectionOpen();
        using var cmd = _ctx.CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }
}

[SqlTable("q622_qsl_rows")]
internal sealed class Qsl622Row
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("label")]
    public string? Label { get; set; }
}
