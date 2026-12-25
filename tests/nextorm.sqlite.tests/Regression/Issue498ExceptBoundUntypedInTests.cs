using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Sqlite.Tests;

/// <summary>
/// Regression tests for #498: a set operation (<c>Except</c>) over bound untyped queries
/// (<c>Where</c> → <c>BindEntity</c>) throws <c>NullReferenceException</c> when either operand's
/// <c>Where</c> contains a query-valued <c>@in</c> subquery. Each test executes against a real
/// temp-file SQLite database (plus an attached in-memory <c>archive</c> database for the
/// database-qualified form) and asserts the exact surviving row ids, so dropping a filter or
/// always returning an empty result cannot satisfy them.
/// </summary>
public class Issue498ExceptBoundUntypedInTests
{
    private static readonly string[] Columns = ["id", "value"];

    private static (IDataContext Ctx, string Path) CreateDb()
    {
        var path = Path.Combine(Path.GetTempPath(), $"nextorm-issue498-{Guid.NewGuid():N}.db");
        using (var conn = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText =
                "create table t498 (id text primary key, value text);" +
                "insert into t498 (id, value) values ('1', 'a'), ('2', 'b'), ('3', 'c');" +
                "create table issue498_keys (id text primary key);" +
                "insert into issue498_keys (id) values ('1'), ('2'), ('3');";
            cmd.ExecuteNonQuery();
        }

        var ctx = new SqliteDataContext($"Data Source={path};Pooling=False", new DataContextBuilder());
        ctx.EnsureConnectionOpen();
        using (var attach = ctx.CreateCommand(
            "attach database ':memory:' as archive;" +
            "create table archive.t498 (id text primary key, value text);" +
            "insert into archive.t498 (id, value) values ('1', 'a'), ('2', 'b'), ('3', 'c');"))
        {
            attach.ExecuteNonQuery();
        }

        return (ctx, path);
    }

    private static QueryCommand<string> AllKeys(IDataContext db)
        => db.From<Issue498Key>().Select(k => k.Id);

    private static QueryCommand<string> Keys1And2(IDataContext db)
        => db.From<Issue498Key>().Where(k => k.Id != "3").Select(k => k.Id);

    private static QueryCommand<string> Key1Only(IDataContext db)
        => db.From<Issue498Key>().Where(k => k.Id == "1").Select(k => k.Id);

    private static EntityBuilder<Issue498DynamicRow> LeftInSubquery(IDataContext db, QueryCommand<string> keys)
    {
        var column = "id";
        return db.From("t498")
            .Where(t => SqlFunctions.Sql.@in(t[column].AsString!, keys))
            .BindEntity<Issue498DynamicRow>(Columns);
    }

    private static EntityBuilder<Issue498DynamicRow> RightInSubquery(
        IDataContext db, QueryCommand<string> keys, bool qualified)
    {
        var column = "id";
        var source = qualified
            ? db.From("t498").WithDatabase("archive")
            : db.From("t498");
        return source
            .Where(t => SqlFunctions.Sql.@in(t[column].AsString!, keys))
            .BindEntity<Issue498DynamicRow>(Columns);
    }

    private static EntityBuilder<Issue498DynamicRow> LeftPlainEquality(IDataContext db, string id)
    {
        var column = "id";
        return db.From("t498")
            .Where(t => t[column].AsString == id)
            .BindEntity<Issue498DynamicRow>(Columns);
    }

    private static EntityBuilder<Issue498DynamicRow> RightPlainEquality(IDataContext db, string id)
    {
        var column = "id";
        return db.From("t498")
            .Where(t => t[column].AsString == id)
            .BindEntity<Issue498DynamicRow>(Columns);
    }

    private static EntityBuilder<Issue498DynamicRow> LeftInArray(IDataContext db, params string[] ids)
    {
        var column = "id";
        return db.From("t498")
            .Where(t => SqlFunctions.Sql.@in(t[column].AsString!, ids))
            .BindEntity<Issue498DynamicRow>(Columns);
    }

    private static EntityBuilder<Issue498DynamicRow> RightInArray(IDataContext db, params string[] ids)
    {
        var column = "id";
        return db.From("t498")
            .Where(t => SqlFunctions.Sql.@in(t[column].AsString!, ids))
            .BindEntity<Issue498DynamicRow>(Columns);
    }

    private static List<string> IdsOf(IEnumerable<Issue498DynamicRow> rows)
        => rows.Select(row => row.Id).ToList();

    [Fact]
    public void Except_InSubqueryOnBothOperands_ShouldReturnActualDifference()
    {
        var (ctx, path) = CreateDb();
        try
        {
            IDataContext db = ctx;

            // Left picks {1,2,3} through the subquery, right picks {1,2} through the
            // subquery: only row 3 survives. Dropping either filter changes this set.
            var rows = LeftInSubquery(db, AllKeys(db))
                .Except(RightInSubquery(db, Keys1And2(db), qualified: false))
                .ToList();

            IdsOf(rows).Should().Equal(new[] { "3" });
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    [Fact]
    public void Except_InSubqueryOnLeftOnly_ShouldReturnActualDifference()
    {
        var (ctx, path) = CreateDb();
        try
        {
            IDataContext db = ctx;

            // Left picks {1,2} through the subquery, right picks {1} by plain equality.
            var rows = LeftInSubquery(db, Keys1And2(db))
                .Except(RightPlainEquality(db, "1"))
                .ToList();

            IdsOf(rows).Should().Equal(new[] { "2" });
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    [Fact]
    public void Except_InSubqueryOnRightOnly_ShouldReturnActualDifference()
    {
        var (ctx, path) = CreateDb();
        try
        {
            IDataContext db = ctx;

            // Left picks {1,2} through the (already working) array form, right picks
            // {1} through the subquery: only row 2 survives.
            var rows = LeftInArray(db, "1", "2")
                .Except(RightInSubquery(db, Key1Only(db), qualified: false))
                .ToList();

            IdsOf(rows).Should().Equal(new[] { "2" });
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    [Fact]
    public void Except_InSubqueryOnBothOperands_RightDatabaseQualified_ShouldReturnEmptyWhenSelectionsMatch()
    {
        var (ctx, path) = CreateDb();
        try
        {
            IDataContext db = ctx;

            // The reported shape: both sides pick the same rows through the subquery,
            // the right source database-qualified (`archive.t498`, same rows).
            var rows = LeftInSubquery(db, Keys1And2(db))
                .Except(RightInSubquery(db, Keys1And2(db), qualified: true))
                .ToList();

            rows.Should().BeEmpty("both operands select the same projected rows");
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    [Fact]
    public void TypedExcept_InSubqueryOnRightOperand_ShouldReturnActualDifference()
    {
        var (ctx, path) = CreateDb();
        try
        {
            IDataContext db = ctx;

            // The same branch defect in its typed form: the right operand's `@in`
            // subquery picks {1} out of keys {1,2,3}; resolving it against the left
            // registry would break or mis-pick. Only {2,3} survives the Except.
            var rows = db.From<Issue498Key>().Select(k => k.Id)
                .Except(db.From<Issue498Key>()
                    .Where(k => SqlFunctions.Sql.@in(k.Id, Key1Only(db)))
                    .Select(k => k.Id))
                .ToList();

            rows.Should().Equal(new[] { "2", "3" });
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    [Fact]
    public void ExistingForms_WithoutSetOperationAndWithArrayIn_ShouldKeepWorking()
    {
        var (ctx, path) = CreateDb();
        try
        {
            IDataContext db = ctx;

            // The bound operand on its own (no set operation) executes and filters.
            IdsOf(LeftInSubquery(db, Keys1And2(db)).ToList())
                .Should().Equal(new[] { "1", "2" });

            // The already-working `@in(array)` form on both sides of Except.
            IdsOf(LeftInArray(db, "1", "2")
                    .Except(RightInArray(db, "1"))
                    .ToList())
                .Should().Equal(new[] { "2" });

            // The reported working plain-equality right operand inside Except.
            IdsOf(LeftInArray(db, "1", "2")
                    .Except(RightPlainEquality(db, "1"))
                    .ToList())
                .Should().Equal(new[] { "2" });
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }
}

[SqlTable("issue498_keys")]
public sealed class Issue498Key
{
    [Key]
    [Column("id")]
    public string Id { get; set; } = null!;
}

public sealed class Issue498DynamicRow
{
    [Key]
    [Column("id")]
    public string Id { get; set; } = null!;

    [DynamicColumns]
    public Dictionary<string, object?> Columns { get; set; } = new();
}
