using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Sqlite.Tests;

/// <summary>
/// Regression tests for the four 1.1.5 milestone bugs (#491 nested <c>@in</c> stack overflow,
/// #492 <c>BindEntity</c> after <c>Where</c>, #493 dynamic-columns store in <c>Where</c>,
/// #494 set operations on untyped sources), each executed against a real temp-file SQLite database.
/// </summary>
public class Milestone115Issues491To494Tests
{
    private static (IDataContext Ctx, string Path) CreateDb()
    {
        var path = Path.Combine(Path.GetTempPath(), $"nextorm-issues491-494-{Guid.NewGuid():N}.db");
        using (var conn = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText =
                "create table issue491_part (id integer primary key, message_id integer not null);" +
                "create table issue491_message (id integer primary key, session_id integer not null);" +
                "create table issue491_keys (id integer primary key);" +
                "insert into issue491_keys (id) values (10);" +
                "insert into issue491_message (id, session_id) values (100, 10), (101, 99);" +
                "insert into issue491_part (id, message_id) values (1, 100), (2, 101);" +
                "create table issue492_t (id text primary key, value text);" +
                "insert into issue492_t (id, value) values ('a', 'x1'), ('b', 'x2');" +
                "create table issue494_t (id integer primary key, v text);" +
                "insert into issue494_t (id, v) values (1, 'a'), (2, 'b');";
            cmd.ExecuteNonQuery();
        }

        var ctx = new SqliteDataContext($"Data Source={path};Pooling=False", new DataContextBuilder());
        ctx.EnsureConnectionOpen();
        return (ctx, path);
    }

    [Fact]
    public void NestedIn_SubqueryWhereContainsAnotherIn_ShouldExecuteWithoutStackOverflow()
    {
        var (ctx, path) = CreateDb();
        try
        {
            var ids = ctx.From<Issue491Part>()
                .Where(part => SqlFunctions.Sql.@in(
                    part.MessageId,
                    ctx.From<Issue491Message>()
                        .Where(message => SqlFunctions.Sql.@in(
                            message.SessionId,
                            ctx.From<Issue491Key>().Select(k => k.Id)))
                        .Select(message => message.Id)))
                .Select(part => part.Id)
                .ToList();

            ids.Should().Equal(new[] { 1 }, "only part 1 points at a message whose session is in the keys table");
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    [Fact]
    public void BindEntity_AfterWhereAndOrderBy_ShouldFilterThenBindAndExecute()
    {
        var (ctx, path) = CreateDb();
        try
        {
            IDataContext db = ctx;
            var column = "id";

            var rows = db.From("issue492_t")
                .Where(t => t[column].AsString == "a")
                .OrderBy(t => t["value"].AsString)
                .BindEntity<Issue492DynamicRow>(["id", "value"])
                .ToList();

            rows.Should().HaveCount(1);
            rows[0].Id.Should().Be("a");
            rows[0].Columns.Should().ContainKey("value").WhoseValue.Should().Be("x1");
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    [Fact]
    public void PlainUntyped_CapturedColumnName_ShouldExecute()
    {
        var (ctx, path) = CreateDb();
        try
        {
            IDataContext db = ctx;
            var column = "id";

            var values = db.From("issue492_t")
                .Where(t => t[column].AsString == "a")
                .Select(t => t["id"].AsString)
                .ToList();

            values.Should().Equal(new[] { "a" });
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    [Fact]
    public void Where_AfterBindEntity_OnDynamicStoreCount_ShouldTranslateBoundCount()
    {
        var (ctx, path) = CreateDb();
        try
        {
            IDataContext db = ctx;

            // Declared columns are id (mapped) + value (dynamic), so the bound store count is 1.
            var all = db.From("issue492_t")
                .BindEntity<Issue492DynamicRow>(["id", "value"])
                .Where(row => row.Columns.Count > 0)
                .ToList();

            all.Should().HaveCount(2);

            var none = db.From("issue492_t")
                .BindEntity<Issue492DynamicRow>(["id", "value"])
                .Where(row => row.Columns.Count > 1)
                .ToList();

            none.Should().BeEmpty();
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    [Fact]
    public void Where_AfterBindEntity_OnDynamicStoreIndexerAndContainsKey_ShouldExecute()
    {
        var (ctx, path) = CreateDb();
        try
        {
            IDataContext db = ctx;

            var present = db.From("issue492_t")
                .BindEntity<Issue492DynamicRow>(["id", "value"])
                .Where(row => row.Columns["value"] != null)
                .ToList();

            present.Should().HaveCount(2);

            var contains = db.From("issue492_t")
                .BindEntity<Issue492DynamicRow>(["id", "value"])
                .Where(row => row.Columns.ContainsKey("value"))
                .ToList();

            contains.Should().HaveCount(2);

            var absentKey = db.From("issue492_t")
                .BindEntity<Issue492DynamicRow>(["id", "value"])
                .Where(row => row.Columns.ContainsKey("missing"))
                .ToList();

            absentKey.Should().BeEmpty();
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    [Fact]
    public void Where_AfterBindEntity_OnDynamicStoreCount_ShouldRenderLiteralCount()
    {
        using var ctx = SqliteTestContext.Create();
        IDataContext db = ctx;

        var sql = ((DbPreparedQueryCommand<Issue492DynamicRow>)ctx.GetPreparedQueryCommand(
                db.From("issue492_t")
                    .BindEntity<Issue492DynamicRow>(["id", "value"])
                    .Where(row => row.Columns.Count > 0)
                    .ToCommand(),
                false, false, CancellationToken.None))
            .DbCommand.CommandText;

        sql.Replace("\r\n", "\n").Should().Be("select id, *\n from issue492_t\n where (1 > 0)");
    }

    [Fact]
    public void Where_OnUnboundDynamicStore_CountAndContainsKey_ShouldThrowButIndexerTranslates()
    {
        using var ctx = SqliteTestContext.Create();

        // Without BindEntity the result-set shape is the table's `*`: nextorm does not know the
        // schema at preparation time, so the store count/key presence are not translatable (#493).
        var countAct = () => ctx.GetPreparedQueryCommand(
            ctx.From<DynamicColumnsEntity>().Where(row => row.Extra.Count > 0).ToCommand(),
            false, false, CancellationToken.None);

        countAct.Should().Throw<NotSupportedException>()
            .WithMessage("*Count cannot be translated for an unbound source*");

        var containsAct = () => ctx.GetPreparedQueryCommand(
            ctx.From<DynamicColumnsEntity>().Where(row => row.Extra.ContainsKey("age")).ToCommand(),
            false, false, CancellationToken.None);

        containsAct.Should().Throw<NotSupportedException>()
            .WithMessage("*unbound source*");

        // The indexer needs no schema knowledge: it renders as the named result-set column.
        var sql = ((DbPreparedQueryCommand<DynamicColumnsEntity>)ctx.GetPreparedQueryCommand(
                ctx.From<DynamicColumnsEntity>().Where(row => row.Extra["age"] != null).ToCommand(),
                false, false, CancellationToken.None))
            .DbCommand.CommandText;

        sql.Should().Contain("\"age\"");
    }

    [Fact]
    public void SetOperations_OnUntypedFromString_ShouldComposeAndCount()
    {
        var (ctx, path) = CreateDb();
        try
        {
            IDataContext db = ctx;

            db.From("issue494_t").Union(db.From("issue494_t")).Count().Should().Be(2);
            db.From("issue494_t").Union(db.From("issue494_t")).Count().Should().Be(2,
                "a repeated identical set operation reuses the cached plan without losing the wildcard operand shape");
            db.From("issue494_t").UnionAll(db.From("issue494_t")).Count().Should().Be(4);
            db.From("issue494_t").Intersect(db.From("issue494_t")).Count().Should().Be(2);
            db.From("issue494_t").Except(db.From("issue494_t")).Count().Should().Be(0);
            db.From("issue494_t").UnionAll(db.From("issue494_t").ToCommand()).Count().Should().Be(4);
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }
}

[SqlTable("issue491_part")]
public sealed class Issue491Part
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("message_id")]
    public int MessageId { get; set; }
}

[SqlTable("issue491_message")]
public sealed class Issue491Message
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("session_id")]
    public int SessionId { get; set; }
}

[SqlTable("issue491_keys")]
public sealed class Issue491Key
{
    [Key]
    [Column("id")]
    public int Id { get; set; }
}

public sealed class Issue492DynamicRow
{
    [Key]
    [Column("id")]
    public string Id { get; set; } = null!;

    [DynamicColumns]
    public Dictionary<string, object?> Columns { get; set; } = new();
}
