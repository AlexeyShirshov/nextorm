using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Sqlite.Tests;

/// <summary>
/// Live regression tests for #499: on SQLite the case-sensitive ordinal overloads
/// <c>Contains</c>/<c>StartsWith</c>/<c>EndsWith</c> with <see cref="StringComparison.Ordinal"/>
/// execute server-side through <c>instr</c>/<c>substr</c> instead of being rejected, because
/// SQLite <c>LIKE</c> is case-insensitive for ASCII regardless of collation. Each test executes
/// against a real temp-file SQLite database and asserts the exact surviving row ids.
/// </summary>
public class Issue499SqliteOrdinalStringTests
{
    private static (IDataContext Ctx, string Path) CreateDb()
    {
        var path = Path.Combine(Path.GetTempPath(), $"nextorm-issue499-{Guid.NewGuid():N}.db");
        using (var conn = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "create table issue499_names (id integer primary key, name text, tag text);";
            cmd.ExecuteNonQuery();

            (int Id, string? Name, string? Tag)[] rows =
            [
                (1, "SQLITE_x", "a"),
                (2, "sqlite_x", "a"),
                (3, "sqlite_y", null),
                (4, "", "a"),
                (5, null, "a"),
                (6, "a%b_c\\d", "a"),
                (7, "axb", "a"),
                (8, "abc", "a"),
            ];

            foreach (var row in rows)
            {
                using var insert = conn.CreateCommand();
                insert.CommandText = "insert into issue499_names (id, name, tag) values ($id, $name, $tag);";
                insert.Parameters.AddWithValue("$id", row.Id);
                insert.Parameters.AddWithValue("$name", (object?)row.Name ?? DBNull.Value);
                insert.Parameters.AddWithValue("$tag", (object?)row.Tag ?? DBNull.Value);
                insert.ExecuteNonQuery();
            }
        }

        var ctx = new SqliteDataContext($"Data Source={path};Pooling=False", new DataContextBuilder());
        ctx.EnsureConnectionOpen();
        return (ctx, path);
    }

    private static List<int> Ids(IDataContext ctx, Expression<Func<Issue499Name, bool>> predicate)
        => ctx.From<Issue499Name>()
            .Where(predicate)
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToList();

    [Fact]
    public void OrdinalPredicates_AreCaseSensitiveServerSide()
    {
        var (ctx, path) = CreateDb();
        try
        {
            // "SQLITE_x" (id 1) must not match the lower-case ordinal search, unlike LIKE.
            Ids(ctx, x => x.Name!.StartsWith("sqlite_", StringComparison.Ordinal)).Should().Equal(2, 3);
            Ids(ctx, x => x.Name!.Contains("SQLITE", StringComparison.Ordinal)).Should().Equal(1);
            Ids(ctx, x => x.Name!.EndsWith("_x", StringComparison.Ordinal)).Should().Equal(1, 2);
            Ids(ctx, x => x.Name!.EndsWith("_X", StringComparison.Ordinal)).Should().BeEmpty();
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    [Fact]
    public void NegatedStartsWith_ReproShape_KeepsUpperCaseRowAndNullValueStaysExcluded()
    {
        var (ctx, path) = CreateDb();
        try
        {
            // The #499 repro shape: the guard column drops id 3, the negated ordinal
            // StartsWith keeps "SQLITE_x" (id 1) and drops "sqlite_x" (id 2); the NULL name
            // (id 5) stays excluded through SQL NULL propagation under negation.
            Ids(ctx, x => x.Tag != null && !x.Name!.StartsWith("sqlite_", StringComparison.Ordinal))
                .Should().Equal(1, 4, 6, 7, 8);
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    [Fact]
    public void EmptyPattern_MatchesAnyNonNullValue()
    {
        var (ctx, path) = CreateDb();
        try
        {
            Ids(ctx, x => x.Name!.Contains("", StringComparison.Ordinal)).Should().Equal(1, 2, 3, 4, 6, 7, 8);
            Ids(ctx, x => x.Name!.StartsWith("", StringComparison.Ordinal)).Should().Equal(1, 2, 3, 4, 6, 7, 8);
            Ids(ctx, x => x.Name!.EndsWith("", StringComparison.Ordinal)).Should().Equal(1, 2, 3, 4, 6, 7, 8);
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    [Fact]
    public void PatternLongerThanValue_NeverMatches()
    {
        var (ctx, path) = CreateDb();
        try
        {
            Ids(ctx, x => x.Name!.Contains("sqlite_longer_than_any_value", StringComparison.Ordinal)).Should().BeEmpty();
            Ids(ctx, x => x.Name!.StartsWith("sqlite_x_extra", StringComparison.Ordinal)).Should().BeEmpty();
            // Length difference 1 and more: the substr start goes to 0 / negative, and the
            // shortened suffix can never equal the longer pattern.
            Ids(ctx, x => x.Name!.EndsWith("xsqlite_x", StringComparison.Ordinal)).Should().BeEmpty();
            Ids(ctx, x => x.Name!.EndsWith("xxsqlite_x", StringComparison.Ordinal)).Should().BeEmpty();
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    [Fact]
    public void WildcardCharacters_InPattern_AreLiteral()
    {
        var (ctx, path) = CreateDb();
        try
        {
            // Row 6 is literally "a%b_c\d"; row 7 "axb" would match the LIKE pattern "%b_"
            // and row 7/8 would match a LIKE StartingWith "a%".
            Ids(ctx, x => x.Name!.Contains("%b_", StringComparison.Ordinal)).Should().Equal(6);
            Ids(ctx, x => x.Name!.Contains("_", StringComparison.Ordinal)).Should().Equal(1, 2, 3, 6);
            Ids(ctx, x => x.Name!.StartsWith("a%", StringComparison.Ordinal)).Should().Equal(6);
            Ids(ctx, x => x.Name!.EndsWith("\\d", StringComparison.Ordinal)).Should().Equal(6);
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    [Fact]
    public void NullPattern_PropagatesSqlNullAndMatchesNothing()
    {
        var (ctx, path) = CreateDb();
        try
        {
            string? pattern = null;

            Ids(ctx, x => x.Name!.Contains(pattern!, StringComparison.Ordinal)).Should().BeEmpty();
            Ids(ctx, x => x.Name!.StartsWith(pattern!, StringComparison.Ordinal)).Should().BeEmpty();
            Ids(ctx, x => x.Name!.EndsWith(pattern!, StringComparison.Ordinal)).Should().BeEmpty();
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    [Fact]
    public void CapturedEndsWithPattern_UsesActualValueAcrossExecutions()
    {
        var (ctx, path) = CreateDb();
        try
        {
            // EndsWith repeats the pattern operand in the rendered SQL (length(...) and the
            // equality); a captured non-constant pattern must bind its actual value each time.
            var suffix = "_x";
            Ids(ctx, x => x.Name!.EndsWith(suffix, StringComparison.Ordinal)).Should().Equal(1, 2);

            var otherSuffix = "_y";
            Ids(ctx, x => x.Name!.EndsWith(otherSuffix, StringComparison.Ordinal)).Should().Equal(3);

            var literalSuffix = "c\\d";
            Ids(ctx, x => x.Name!.EndsWith(literalSuffix, StringComparison.Ordinal)).Should().Equal(6);
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    [Fact]
    public void PlainAndOrdinalIgnoreCaseForms_AreUnchanged()
    {
        var (ctx, path) = CreateDb();
        try
        {
            // Plain Contains keeps the LIKE route (case-insensitive for ASCII on SQLite), and
            // OrdinalIgnoreCase keeps its lower(...) + LIKE rendering.
            Ids(ctx, x => x.Name!.Contains("SQLITE")).Should().Equal(1, 2, 3);
            Ids(ctx, x => x.Name!.Contains("SQLITE", StringComparison.OrdinalIgnoreCase)).Should().Equal(1, 2, 3);
            Ids(ctx, x => x.Name!.StartsWith("SQLITE_", StringComparison.OrdinalIgnoreCase)).Should().Equal(1, 2, 3);
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }
}

[SqlTable("issue499_names")]
public sealed class Issue499Name
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("name")]
    public string? Name { get; set; }

    [Column("tag")]
    public string? Tag { get; set; }
}
