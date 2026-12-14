using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;

namespace NextORM.Postgres.Sql.Tests;

/// <summary>
/// Driver-free surface of <c>nextorm.postgres.sql</c> (issue #461, S-461-DIALECT-REUSE): this
/// project references only the SQL dialect package, so every case here also proves that forming
/// (and refusing) a parameterized PostgreSQL <c>SELECT</c> needs no Npgsql directly or
/// transitively and opens no connection.
/// </summary>
public class PostgresSqlSelectTests
{
    [Fact]
    public void PrepareSqlQuery_ParameterizedSelect_ShouldRenderPostgresSqlWithNamedPlaceholdersAndBoundValues()
    {
        using var ctx = new PostgresSqlDataContext(new DataContextBuilder());

        var id = 42;
        var name = "alpha";
        var query = ctx.From<SqlItem>().Where(x => x.Id == id && x.Name == name);

        var prepared = ctx.PrepareSqlQuery(query, CancellationToken.None);

        prepared.Sql.Should().Contain("from").And.Contain("sql_items");
        prepared.Sql.Should().Contain("@id").And.Contain("@name");
        prepared.Sql.Should().NotContain("42").And.NotContain("alpha", "captured values are bound as parameters, never inlined");
        prepared.Parameters.Should().HaveCount(2);
        prepared.Parameters.Select(p => p.Value).Should().Equal(42, "alpha");
        prepared.Parameters.Select(p => p.Name).Should().Contain(new[] { "id", "name" });
    }

    [Fact]
    public void PrepareSqlQuery_ThroughBuilder_ShouldCreatePostgresDialectContext()
    {
        var builder = new DataContextBuilder().UsePostgresSql();
        using var ctx = (PostgresSqlDataContext)builder.CreateDataContext();

        ctx.Dialect.Should().BeOfType<PostgresDialect>();

        var id = 43;
        var prepared = ctx.PrepareSqlQuery(
            ctx.From<SqlItem>().Where(x => x.Id == id).Select(x => x.Price),
            CancellationToken.None);

        prepared.Sql.Should().Contain("@id");
        prepared.Parameters.Should().ContainSingle().Which.Value.Should().Be(43);
    }

    [Fact]
    public void PrepareSqlQuery_RawSqlOverride_ShouldRefuseByName()
    {
        using var ctx = new PostgresSqlDataContext(new DataContextBuilder());
        var query = ctx.From<SqlItem>().Where(x => x.Id == 42)
            .WithSql("select id from sql_items where id = @id");

        var act = () => ctx.PrepareSqlQuery(query, CancellationToken.None);

        act.Should().Throw<NotSupportedException>().WithMessage("*raw SQL*");
    }

    [Fact]
    public void CreateParam_ShouldRefuseByName()
    {
        using var ctx = new PostgresSqlDataContext(new DataContextBuilder());

        var act = () => ctx.CreateParam("id", 42);

        act.Should().Throw<NotSupportedException>().WithMessage("*only plans*");
    }

    [Fact]
    public void ExecuteQuery_ShouldRefuseBeforeAnyConnection()
    {
        using var ctx = new PostgresSqlDataContext(new DataContextBuilder());
        var query = ctx.From<SqlItem>().Where(x => x.Id == 42);

        var act = () => query.ToList();

        act.Should().Throw<NotSupportedException>().WithMessage("*no connection factory*");
    }

    [Fact]
    public void VersionedContext_ShouldRenderWithItsDialectVersion()
    {
        using var ctx = new VersionedSqlContext();

        var id = 42;
        var prepared = ctx.PrepareSqlQuery(
            ctx.From<SqlItem>().Where(x => x.Id == id),
            CancellationToken.None);

        prepared.Sql.Should().Contain("@id");
    }

    [Fact]
    public void SecondServerVersionForSameContextType_ShouldRefuseByName()
    {
        using var first = new GuardedSqlContext(null);

        var act = () => new GuardedSqlContext(new Version(17, 0));

        act.Should().Throw<InvalidOperationException>().WithMessage("*already bound to server version*");
    }

    private sealed class VersionedSqlContext : PostgresSqlDataContext
    {
        public VersionedSqlContext()
            : base(new DataContextBuilder(), new Version(17, 5))
        {
        }
    }

    private sealed class GuardedSqlContext : PostgresSqlDataContext
    {
        public GuardedSqlContext(Version? serverVersion)
            : base(new DataContextBuilder(), serverVersion)
        {
        }
    }

    [SqlTable("sql_items")]
    private sealed class SqlItem
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string Name { get; set; } = string.Empty;

        [Column("price")]
        public decimal Price { get; set; }

        [Column("active")]
        public bool Active { get; set; }
    }
}
