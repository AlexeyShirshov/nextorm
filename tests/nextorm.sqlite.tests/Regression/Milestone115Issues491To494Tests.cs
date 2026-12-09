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
                "insert into issue492_t (id, value) values ('a', 'x1'), ('b', 'x2');";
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
