using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Core.Repositories;
using NextORM.Sqlite;

namespace NextORM.Sqlite.Tests;

/// <summary>Issue #500 probe: a string-keyed entity for ordinal ORDER BY rendering.</summary>
[SqlTable("i500_ordinal_probe")]
internal interface II500OrdinalProbe
{
    [Key]
    [Column("id")]
    int Id { get; set; }

    [Column("name")]
    string? Name { get; set; }

    [Column("grp")]
    string? Grp { get; set; }
}

/// <summary>
/// Issue #500: per-query ordinal string comparison for ORDER BY. Ordinal keys render through the
/// dialect's <c>MakeOrdinal</c> (<c>collate binary</c>, case-folded for ignore-case), the default
/// comparison keeps the existing SQL byte-for-byte, and a live <c>NOCASE</c> column is overridden
/// by an explicit ordinal request instead of following the column collation.
/// </summary>
[Collection("Query plan cache")]
public class Issue500OrdinalOrderingTests
{
    private const string DefaultAscSql = "select id, name\n from i500_ordinal_probe\n order by name";

    private static string Normalize(string sql) => sql.Replace("\r\n", "\n");

    private static string SqlOf<T>(IDataContext ctx, QueryCommand<T> cmd)
        => Normalize(((DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(cmd, false, false, CancellationToken.None))
            .DbCommand.CommandText);

    private static string SqlOfCached<T>(IDataContext ctx, QueryCommand<T> cmd)
        => Normalize(((DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None))
            .DbCommand.CommandText);

    [Fact]
    public void Ordinal_ShouldRenderCollateBinary()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II500OrdinalProbe>();

        SqlOf(ctx, e.OrderBy(x => x.Name, SortComparison.Ordinal).Select(x => new { x.Id, x.Name }))
            .Should().EndWith("order by name collate binary");
    }

    [Fact]
    public void OrdinalIgnoreCase_ShouldRenderLowerCollateBinary()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II500OrdinalProbe>();

        SqlOf(ctx, e.OrderBy(x => x.Name, SortComparison.OrdinalIgnoreCase).Select(x => new { x.Id, x.Name }))
            .Should().EndWith("order by lower(name) collate binary");
    }

    [Fact]
    public void DefaultComparison_ShouldKeepTheBaselineSqlBytes()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II500OrdinalProbe>();

        var plain = SqlOf(ctx, e.OrderBy(x => x.Name).Select(x => new { x.Id, x.Name }));
        var explicitDefault = SqlOf(ctx, e.OrderBy(x => x.Name, SortComparison.Default).Select(x => new { x.Id, x.Name }));

        plain.Should().Be(DefaultAscSql);
        explicitDefault.Should().Be(DefaultAscSql, "an explicit Default comparison must take the untouched default path");
    }

    [Fact]
    public void OrdinalDescendingWithNullsPosition_ShouldRenderBothClauses()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II500OrdinalProbe>();

        SqlOf(ctx, e.OrderBy(x => x.Name, OrderDirection.Desc, NullsPosition.Last, SortComparison.Ordinal)
                .Select(x => new { x.Id, x.Name }))
            .Should().EndWith("order by name collate binary desc NULLS LAST");
    }

    [Fact]
    public void MixedPlainAndOrdinalKeys_ShouldRenderEachKeyWithItsOwnComparison()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II500OrdinalProbe>();

        var sql = SqlOf(ctx, e
            .OrderBy(x => x.Grp)
            .ThenBy(x => x.Name, SortComparison.Ordinal)
            .Select(x => new { x.Id, x.Name, x.Grp }));

        sql.Should().EndWith("order by grp, name collate binary");
    }

    [Fact]
    public void CompositeSelector_ShouldApplyTheComparisonToEveryExpandedKey()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II500OrdinalProbe>();

        var sql = SqlOf(ctx, e
            .OrderBy(x => new { x.Grp, x.Name }, OrderDirection.Asc, NullsPosition.Default, SortComparison.Ordinal)
            .Select(x => new { x.Id, x.Name, x.Grp }));

        sql.Should().EndWith("order by grp collate binary, name collate binary");
    }

    [Fact]
    public void IndexOverload_ShouldResolveTheRealKeyBeforeApplyingTheComparison()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II500OrdinalProbe>();

        var sql = SqlOf(ctx, e.OrderBy(2, SortComparison.Ordinal).Select(x => new { x.Id, x.Name }));

        sql.Should().EndWith("order by name collate binary");
        sql.Should().NotContain("order by 2 collate binary", "a positional key cannot carry COLLATE; it resolves to the selected expression");
    }

    [Fact]
    public void InvalidComparison_ShouldFailWithTheParameterName()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II500OrdinalProbe>();
        const SortComparison Invalid = (SortComparison)42;

        string? sql = null;
        FluentActions.Invoking(() => sql = SqlOf(ctx, e.OrderBy(x => x.Name, Invalid).Select(x => new { x.Id, x.Name })))
            .Should().Throw<ArgumentOutOfRangeException>().WithParameterName("comparison")
            .WithMessage("*42*");
        FluentActions.Invoking(() => sql = SqlOf(ctx, e.OrderBy(2, Invalid).Select(x => new { x.Id, x.Name })))
            .Should().Throw<ArgumentOutOfRangeException>().WithParameterName("comparison");

        sql.Should().BeNull("an undefined comparison must be rejected before execution");
    }

    [Fact]
    public void PlanCache_ShouldSeparateDefaultAndOrdinalSorts()
    {
        using var ctx = SqliteTestContext.Create();
        ctx.PurgeQueryCache();
        var e = ctx.From<II500OrdinalProbe>();

        var defaultFirst = SqlOfCached(ctx, e.OrderBy(x => x.Name).Select(x => new { x.Id, x.Name }));
        var ordinal = SqlOfCached(ctx, e.OrderBy(x => x.Name, SortComparison.Ordinal).Select(x => new { x.Id, x.Name }));
        var ignoreCase = SqlOfCached(ctx, e.OrderBy(x => x.Name, SortComparison.OrdinalIgnoreCase).Select(x => new { x.Id, x.Name }));
        var defaultAgain = SqlOfCached(ctx, e.OrderBy(x => x.Name).Select(x => new { x.Id, x.Name }));

        defaultFirst.Should().Be(DefaultAscSql);
        ordinal.Should().EndWith("order by name collate binary", "the ordinal sort must not reuse the cached default plan");
        ignoreCase.Should().EndWith("order by lower(name) collate binary", "the ignore-case sort must not reuse either cached plan");
        defaultAgain.Should().Be(DefaultAscSql, "the default sort must still serve its own cached plan, not an ordinal one");
    }

    [Fact]
    public void QueryCommandOrdering_ShouldRenderTheComparison()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II500OrdinalProbe>();

        var sql = SqlOf(ctx, e.Select(x => new { x.Id, x.Name }).OrderBy(x => x.Name, SortComparison.Ordinal));

        sql.Should().EndWith("order by name collate binary");
    }

    [Fact]
    public void RepositoryOrdering_ShouldRenderTheComparison()
    {
        using var ctx = SqliteTestContext.Create();
        var rows = new ProbeRepositories(ctx).Rows;

        var sql = SqlOf(ctx, rows.OrderBy(x => x.Name, SortComparison.OrdinalIgnoreCase)
            .Select(x => new { x.Id, x.Name }));

        sql.Should().EndWith("order by lower(name) collate binary");
    }

    // D500-01 matrix: every ordering form below is exercised in BOTH explicit modes on the primary
    // key and on a subsequent (ThenBy) key, so the native test ID (form + mode + key position)
    // identifies exactly which combination a pass proves.

    [Theory]
    [InlineData(SortComparison.Ordinal, "name collate binary")]
    [InlineData(SortComparison.OrdinalIgnoreCase, "lower(name) collate binary")]
    public void EntityBuilder_ThenBy_BothModes_ShouldRenderTheComparisonOnTheSubsequentKey(SortComparison comparison, string fragment)
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II500OrdinalProbe>();

        var sql = SqlOf(ctx, e.OrderBy(x => x.Grp).ThenBy(x => x.Name, comparison)
            .Select(x => new { x.Id, x.Name, x.Grp }));

        sql.Should().EndWith($"order by grp, {fragment}");
    }

    [Theory]
    [InlineData(SortComparison.Ordinal, "name collate binary")]
    [InlineData(SortComparison.OrdinalIgnoreCase, "lower(name) collate binary")]
    public void EntityBuilder_ThenByDescending_BothModes_ShouldRenderTheComparisonOnTheSubsequentKey(SortComparison comparison, string fragment)
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II500OrdinalProbe>();

        var sql = SqlOf(ctx, e.OrderBy(x => x.Grp).ThenByDescending(x => x.Name, comparison)
            .Select(x => new { x.Id, x.Name, x.Grp }));

        sql.Should().EndWith($"order by grp, {fragment} desc");
    }

    [Theory]
    [InlineData(SortComparison.Ordinal, "name collate binary")]
    [InlineData(SortComparison.OrdinalIgnoreCase, "lower(name) collate binary")]
    public void QueryCommand_PrimaryKey_BothModes_ShouldRenderTheComparison(SortComparison comparison, string fragment)
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II500OrdinalProbe>();

        var sql = SqlOf(ctx, e.Select(x => new { x.Id, x.Name }).OrderBy(x => x.Name, comparison));

        sql.Should().EndWith($"order by {fragment}");
    }

    [Theory]
    [InlineData(SortComparison.Ordinal, "name collate binary")]
    [InlineData(SortComparison.OrdinalIgnoreCase, "lower(name) collate binary")]
    public void QueryCommand_ThenBy_BothModes_ShouldRenderTheComparisonOnTheSubsequentKey(SortComparison comparison, string fragment)
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II500OrdinalProbe>();

        var sql = SqlOf(ctx, e.Select(x => new { x.Id, x.Name, x.Grp })
            .OrderBy(x => x.Grp).ThenBy(x => x.Name, comparison));

        sql.Should().EndWith($"order by grp, {fragment}");
    }

    [Theory]
    [InlineData(SortComparison.Ordinal, "name collate binary")]
    [InlineData(SortComparison.OrdinalIgnoreCase, "lower(name) collate binary")]
    public void Repository_PrimaryKey_BothModes_ShouldRenderTheComparison(SortComparison comparison, string fragment)
    {
        using var ctx = SqliteTestContext.Create();
        var rows = new ProbeRepositories(ctx).Rows;

        var sql = SqlOf(ctx, rows.OrderBy(x => x.Name, comparison).Select(x => new { x.Id, x.Name }));

        sql.Should().EndWith($"order by {fragment}");
    }

    [Theory]
    [InlineData(SortComparison.Ordinal, "name collate binary")]
    [InlineData(SortComparison.OrdinalIgnoreCase, "lower(name) collate binary")]
    public void Repository_ThenBy_BothModes_ShouldRenderTheComparisonOnTheSubsequentKey(SortComparison comparison, string fragment)
    {
        using var ctx = SqliteTestContext.Create();
        var rows = new ProbeRepositories(ctx).Rows;

        var sql = SqlOf(ctx, rows.Query().OrderBy(x => x.Grp).ThenBy(x => x.Name, comparison)
            .Select(x => new { x.Id, x.Name, x.Grp }));

        sql.Should().EndWith($"order by grp, {fragment}");
    }

    [Theory]
    [InlineData(SortComparison.Ordinal, "name collate binary")]
    [InlineData(SortComparison.OrdinalIgnoreCase, "lower(name) collate binary")]
    public void NamedWindow_Asc_BothModes_ShouldRenderTheComparison(SortComparison comparison, string fragment)
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II500OrdinalProbe>();

        var b = e.Window("w", orderBy: [e.Asc(x => x.Name, comparison)]);
        var sql = SqlOf(ctx, b.Select(x => new
        {
            x.Id,
            rn = SqlFunctions.Sql.row_number().Over("w")
        }));

        sql.Should().Contain($"window w as (order by {fragment})");
    }

    [Theory]
    [InlineData(SortComparison.Ordinal, "name collate binary")]
    [InlineData(SortComparison.OrdinalIgnoreCase, "lower(name) collate binary")]
    public void NamedWindow_Desc_BothModes_ShouldRenderTheComparison(SortComparison comparison, string fragment)
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II500OrdinalProbe>();

        var b = e.Window("w", orderBy: [e.Desc(x => x.Name, comparison)]);
        var sql = SqlOf(ctx, b.Select(x => new
        {
            x.Id,
            rn = SqlFunctions.Sql.row_number().Over("w")
        }));

        sql.Should().Contain($"window w as (order by {fragment} desc)");
    }

    [Fact]
    public void NamedWindowAsc_ShouldRenderTheComparison()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II500OrdinalProbe>();

        var b = e.Window("w", orderBy: [e.Asc(x => x.Name, SortComparison.Ordinal)]);
        var sql = SqlOf(ctx, b.Select(x => new
        {
            x.Id,
            rn = SqlFunctions.Sql.row_number().Over("w")
        }));

        sql.Should().Contain("window w as (order by name collate binary)");
    }

    [Fact]
    public void LiveNocaseColumn_OrdinalComparisonOverridesTheColumnCollation()
    {
        var (ctx, path) = CreateLiveDb();
        try
        {
            var e = ctx.From<II500OrdinalProbe>();

            e.OrderBy(x => x.Name).Select(x => x.Name).ToList()
                .Should().ContainInOrder("a", "B", "C");
            e.OrderBy(x => x.Name, SortComparison.Ordinal).Select(x => x.Name).ToList()
                .Should().ContainInOrder("B", "C", "a");
            e.OrderBy(x => x.Name, SortComparison.OrdinalIgnoreCase).Select(x => x.Name).ToList()
                .Should().ContainInOrder("a", "B", "C");

            // Last() reverses the ordering; the reversal must keep the ordinal comparison, so the
            // last ordinal row is 'a' (binary order B, C, a), not the NOCASE-descending first row 'C'.
            var last = e.OrderBy(x => x.Name, SortComparison.Ordinal).Select(x => new { x.Id, x.Name }).Last();
            last.Name.Should().Be("a");
            last.Id.Should().Be(1);
        }
        finally
        {
            ctx.Dispose();
            File.Delete(path);
        }
    }

    private sealed class ProbeRepositories(IDataContext dataContext) : RepositoryContext(dataContext)
    {
        public IRepository<II500OrdinalProbe> Rows => Repository<II500OrdinalProbe>();
    }

    private static (SqliteDataContext Ctx, string Path) CreateLiveDb()
    {
        var path = Path.Combine(Path.GetTempPath(), $"nextorm-i500-{Guid.NewGuid():N}.db");
        using (var conn = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText =
                "create table i500_ordinal_probe (id integer primary key, name text collate nocase, grp text);" +
                "insert into i500_ordinal_probe (id, name, grp) values (1, 'a', 'g'), (2, 'B', 'g'), (3, 'C', 'g');";
            cmd.ExecuteNonQuery();
        }

        return (new SqliteDataContext($"Data Source={path};Pooling=False", new DataContextBuilder()), path);
    }
}
