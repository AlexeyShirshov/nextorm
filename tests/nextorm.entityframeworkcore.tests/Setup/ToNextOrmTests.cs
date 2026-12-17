using System.Collections;
using System.Linq.Expressions;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NextORM.Core;

namespace NextORM.EntityFrameworkCore.Tests;

/// <summary>
/// <c>ToNextOrm</c> translates the supported operators of an EF Core <c>IQueryable&lt;T&gt;</c> into a
/// nextorm query that runs on the EF connection, and rejects every operator it cannot translate without
/// a silent client-side fallback.
/// </summary>
public sealed class ToNextOrmTests : EfCoreMetadataCleanup
{
    [Fact]
    public async Task DbSetOverload_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.OrderBy(x => x.Id).Select(x => x.Id)
            .ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.ToNextOrm().OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(5);
    }

    [Fact]
    public async Task ComposedOverload_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        const string marker = "alpha";

        var expected = await db.Tracks.Where(x => x.Name == marker).OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.Name, x.Plays }).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => x.Name == marker).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => new { x.Id, x.Name, x.Plays }).ToList();

        actual.Should().BeEquivalentTo(expected);
    }

    [Fact]
    public async Task OrderBy_ThenBy_ShouldApplyBothKeys()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.OrderBy(x => x.Name).ThenBy(x => x.Plays)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.OrderBy(x => x.Name).ThenBy(x => x.Plays).ToNextOrm(db).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().Equal(3L, 1L, 2L, 5L, 4L);
    }

    [Fact]
    public async Task OrderByDescending_ThenByDescending_ShouldApplyBothKeys()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.OrderByDescending(x => x.Name).ThenByDescending(x => x.Plays)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.OrderByDescending(x => x.Name).ThenByDescending(x => x.Plays).ToNextOrm(db).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
    }

    [Fact]
    public async Task SkipTake_ShouldReturnPageInOrder()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip(1).Take(2)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip(1).Take(2).ToNextOrm(db).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(2);
    }

    [Fact]
    public async Task Distinct_ShouldReturnDistinctRows()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        db.Database.ExecuteSqlRaw(
            "insert into duplicate_entity (duplicate_name, duplicate_plays) values ('dup', 1), ('dup', 1), ('other', 2)");

        var expected = await db.Duplicates.Distinct().OrderBy(x => x.Name)
            .Select(x => new { x.Name, x.Plays }).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Duplicates.Distinct().ToNextOrm(db).OrderBy(x => x.Name).ToList()
            .Select(x => new { x.Name, x.Plays }).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(2);
    }

    [Fact]
    public async Task AsNoTrackingAndTagWith_ShouldBeStripped()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.AsNoTracking().Where(x => x.Plays > 10).TagWith("probe")
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.AsNoTracking().Where(x => x.Plays > 10).TagWith("probe").ToNextOrm(db).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
    }

    [Fact]
    public void ToNextOrm_ShouldRenderNextOrmSqlNotEfSql()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();

        var efSql = db.Tracks.Where(x => x.Plays > 10).ToQueryString();
        var builder = db.Tracks.Where(x => x.Plays > 10).ToNextOrm(db);

        using var ctx = db.GetNextOrmContext();
        var nextormSql = NextOrmSql.Of(ctx, builder.ToCommand());

        efSql.Should().Contain("SELECT");
        nextormSql.Should().StartWith("select ");
        nextormSql.Should().Contain("from track_entity");
        nextormSql.Should().NotContain("SELECT");
    }

    [Fact]
    public void Where_ShouldRenderServerSideFilter()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();

        var builder = db.Tracks.Where(x => x.Plays > 10).ToNextOrm(db);

        using var ctx = db.GetNextOrmContext();
        var sql = NextOrmSql.Of(ctx, builder.ToCommand());

        sql.Should().Contain("where");
        sql.Should().Contain("track_plays");
    }

    [Fact]
    public void Select_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Select(x => x.Name).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*Select*");
    }

    [Fact]
    public void Include_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Include(x => x.Artist).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*Include*");
    }

    [Fact]
    public void GroupBy_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.GroupBy(x => x.Name, (name, group) => new { Name = name, Count = group.Count() }).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*GroupBy*");
    }

    [Fact]
    public void Join_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Join(db.Tracks, outer => outer.Id, inner => inner.Id, (outer, inner) => new { outer.Id }).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*Join*");
    }

    [Fact]
    public void SecondPrimaryOrdering_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.OrderBy(x => x.Id).OrderByDescending(x => x.Name).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*OrderByDescending*");
    }

    [Fact]
    public void ThenBy_WithoutPrimary_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var parameter = Expression.Parameter(typeof(TrackRow), "x");
        var keySelector = Expression.Lambda<Func<TrackRow, object>>(
            Expression.Convert(Expression.Property(parameter, nameof(TrackRow.Name)), typeof(object)),
            parameter);

        var ordered = new StubOrderedQueryable<TrackRow>();
        var thenBy = Expression.Call(
            typeof(Queryable),
            nameof(Queryable.ThenBy),
            new[] { typeof(TrackRow), typeof(object) },
            Expression.Constant(ordered, typeof(IOrderedQueryable<TrackRow>)),
            Expression.Quote(keySelector));

        var query = new StubQueryable<TrackRow>(thenBy);

        var act = () => query.ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*ThenBy*");
    }

    [Fact]
    public void EfProperty_InLambda_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => EF.Property<int>(x, "Plays") > 10).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Property*");
    }

    [Fact]
    public void EfFunctionsLike_InLambda_ShouldThrowNotSupportedAtConversion()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => EF.Functions.Like(x.Name, "a%")).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public void EfFunctionsLikeWithEscape_InLambda_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => EF.Functions.Like(x.Name, "a!%", "!")).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public void EfFunctionsRandom_InLambda_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => EF.Functions.Random() > 0.5).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public void RelationalDbFunctionsCollate_InLambda_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => EF.Functions.Collate(x.Name, "NOCASE") == "alpha").ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public void SqliteGlob_InLambda_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => EF.Functions.Glob(x.Name, "a*")).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public void SqliteHex_InLambda_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var bytes = new byte[] { 1, 2 };

        var act = () => db.Tracks.Where(x => EF.Functions.Hex(bytes) == "0102").ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public void SqliteSubstrTwoArg_InLambda_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var bytes = new byte[] { 1, 2 };

        var act = () => db.Tracks.Where(x => EF.Functions.Substr(bytes, 1).Length > 0).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public void SqliteSubstrThreeArg_InLambda_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var bytes = new byte[] { 1, 2 };

        var act = () => db.Tracks.Where(x => EF.Functions.Substr(bytes, 1, 1).Length > 0).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public void SqliteUnhexOneArg_InLambda_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => EF.Functions.Unhex("0102")!.Length > 0).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public void SqliteUnhexTwoArg_InLambda_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => EF.Functions.Unhex("0102", " ")!.Length > 0).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public void EfFunctionsNestedInPredicate_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => x.Plays > 10 && EF.Functions.Like(x.Name, "a%")).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public void EfFunctionsInOrderBy_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.OrderBy(x => EF.Functions.Random()).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public void EfFunctionsInOrderByDescending_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.OrderByDescending(x => EF.Functions.Random()).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public void EfFunctionsInThenBy_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.OrderBy(x => x.Id).ThenBy(x => EF.Functions.Random()).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public void EfFunctionsInThenByDescending_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.OrderBy(x => x.Id).ThenByDescending(x => EF.Functions.Random()).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public void NullDbFunctionsReceiver_InLambda_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        DbFunctions? functions = null;

        var act = () => db.Tracks.Where(x => functions!.Like(x.Name, "a%")).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public void DefaultDbFunctionsReceiver_InLambda_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        DbFunctions functions = default!;

        var act = () => db.Tracks.Where(x => functions.Like(x.Name, "a%")).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public void CapturedDbFunctionsReceiver_InLambda_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var functions = EF.Functions;

        var act = () => db.Tracks.Where(x => functions.Like(x.Name, "a%")).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Functions*");
    }

    [Fact]
    public async Task NestedSubquery_InLambda_ShouldExecuteCorrelatedExists()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.Where(x => db.Tracks.Any(y => y.Id == x.Id)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Tracks.Any(y => y.Id == x.Id)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(5);
    }

    [Fact]
    public async Task WhereCorrelatedAny_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.Where(x => db.Tracks.Any(y => y.Id == x.Id + 1)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Tracks.Any(y => y.Id == x.Id + 1)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(4);
    }

    [Fact]
    public async Task WhereCorrelatedAnySelf_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.Where(x => db.Tracks.Any(y => y.Id == x.Id)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Tracks.Any(y => y.Id == x.Id)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(5);
    }

    [Fact]
    public async Task WhereUncorrelatedAny_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.Where(x => db.Tracks.Any(y => y.Plays > 100)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Tracks.Any(y => y.Plays > 100)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().BeEmpty();
    }

    [Fact]
    public async Task WhereCorrelatedAnyWithOuterRef_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.Where(x => db.Tracks.Any(y => y.Plays >= x.Plays && y.Id != x.Id)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Tracks.Any(y => y.Plays >= x.Plays && y.Id != x.Id)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
    }

    // Depth-2+ correlation (#572 defect 572-A1A2-depth2-parent-rebinding-to-outer): references to
    // the immediate parent row inside a nested subquery must bind to the parent source, not to the
    // outermost row, even when every level reads the same entity type. Each case below returns
    // different rows under the old outermost binding, so the EF comparison discriminates the fix.
    [Fact]
    public async Task TripleNestedAny_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedSixTracksAsync(db);

        var expected = await db.Tracks.Where(x => db.Tracks.Any(y => y.Id == x.Id
            && db.Tracks.Any(z => z.Id == y.Id + 1
                && db.Tracks.Any(w => w.Id == z.Id + 1 && w.Plays > 30)))).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Tracks.Any(y => y.Id == x.Id
            && db.Tracks.Any(z => z.Id == y.Id + 1
                && db.Tracks.Any(w => w.Id == z.Id + 1 && w.Plays > 30)))).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().Equal(2L, 4L);
    }

    [Fact]
    public async Task SkipLevelOuterReference_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedSixTracksAsync(db);

        var expected = await db.Tracks.Where(x => db.Tracks.Any(y => y.Id == x.Id + 1
            && db.Tracks.Any(z => z.Id == x.Id + 2 && z.Plays > y.Plays))).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Tracks.Any(y => y.Id == x.Id + 1
            && db.Tracks.Any(z => z.Id == x.Id + 2 && z.Plays > y.Plays))).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().Equal(1L, 2L, 4L);
    }

    [Fact]
    public async Task NestedAnyInsideCountInOrdering_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedSixTracksAsync(db);

        var expected = await db.Tracks
            .OrderBy(x => db.Tracks.Count(y => y.Plays > x.Plays && db.Tracks.Any(z => z.Id == y.Id + 1)))
            .ThenBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks
            .OrderBy(x => db.Tracks.Count(y => y.Plays > x.Plays && db.Tracks.Any(z => z.Id == y.Id + 1)))
            .ThenBy(x => x.Id).ToNextOrm(db).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().Equal(1L, 6L, 4L, 3L, 5L, 2L);
    }

    [Fact]
    public async Task InnerOrderingSelectorParentReference_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedSixTracksAsync(db);

        var expected = await db.Tracks.Where(x => db.Tracks
            .OrderBy(y => db.Tracks.Count(z => z.Id == y.Id + 1))
            .ThenBy(y => y.Id)
            .Select(y => y.Id)
            .First() == x.Id + 1).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Tracks
            .OrderBy(y => db.Tracks.Count(z => z.Id == y.Id + 1))
            .ThenBy(y => y.Id)
            .Select(y => y.Id)
            .First() == x.Id + 1).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().Equal(5L);
    }

    // Defect 572-sum-selector-nested-count-inlined: a nested Count inside a Sum selector must
    // render as a correlated scalar subquery, not be inlined as its predicate inside SUM.
    // Correct sum = 215 (Plays total 210 plus successor-exists count 1 for y=1..5, 0 for y=6);
    // x.Plays + 165 == 215 only for x=1 (Plays 50) => [1].
    [Fact]
    public async Task SumSelectorParentReference_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedSixTracksAsync(db);

        var expected = await db.Tracks.Where(x => db.Tracks.Sum(y => y.Plays + db.Tracks.Count(z => z.Id == y.Id + 1)) == x.Plays + 165)
            .OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Tracks.Sum(y => y.Plays + db.Tracks.Count(z => z.Id == y.Id + 1)) == x.Plays + 165)
            .ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().Equal(1L);
    }

    // Defect 572-average-selector-terminal-lookup (confirmed case): a nested Average whose
    // selector contains a nested Count, used as an ordering key over a filtered inner source.
    // The parent reference z.Id == y.Id + 1 must bind to the immediate parent row y (not the
    // outer x) and the outer filter y.Id >= x.Id must be preserved: EF yields [2,1,3,5,4,6],
    // while parent->outer and inlined variants both yield [2,1,3,4,5,6].
    [Fact]
    public async Task AverageSelectorNestedCountInOrdering_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedSixTracksAsync(db);

        var expected = await db.Tracks
            .OrderBy(x => db.Tracks.Where(y => y.Id >= x.Id)
                .Average(y => y.Plays + db.Tracks.Count(z => z.Id == y.Id + 1)))
            .ThenBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks
            .OrderBy(x => db.Tracks.Where(y => y.Id >= x.Id)
                .Average(y => y.Plays + db.Tracks.Count(z => z.Id == y.Id + 1)))
            .ThenBy(x => x.Id).ToNextOrm(db).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().Equal(2L, 1L, 3L, 5L, 4L, 6L);
    }

    [Fact]
    public async Task WhereAnyWithoutPredicate_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.Where(x => db.Tracks.Any()).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Tracks.Any()).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(5);
    }

    [Fact]
    public async Task WhereCorrelatedAll_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.Where(x => db.Tracks.All(y => y.Id >= x.Id)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Tracks.All(y => y.Id >= x.Id)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(1);
    }

    [Fact]
    public async Task WhereUncorrelatedAll_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.Where(x => db.Tracks.All(y => y.Plays > 0)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Tracks.All(y => y.Plays > 0)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(5);
    }

    [Fact]
    public async Task WhereCorrelatedAllWithNullPlays_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedNullableTracksAsync(db, (1, "alpha", 10), (2, "beta", 20), (3, "gamma", null), (4, "delta", 40));

        var expected = await db.NullableTracks.Where(x => db.NullableTracks.All(y => y.Plays > x.Plays)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.NullableTracks.Where(x => db.NullableTracks.All(y => y.Plays > x.Plays)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().BeEmpty();
    }

    [Fact]
    public async Task WhereCorrelatedAllEmptyInner_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedNullableTracksAsync(db, (1, "alpha", 10), (2, "beta", 20));

        var expected = await db.NullableTracks.Where(x => db.NullableTracks.Where(y => y.Id > 1000).All(y => y.Plays > x.Plays)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.NullableTracks.Where(x => db.NullableTracks.Where(y => y.Id > 1000).All(y => y.Plays > x.Plays)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().Equal(1L, 2L);
    }

    [Fact]
    public async Task WhereCorrelatedAllTrueOnly_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedNullableTracksAsync(db, (1, "alpha", 10), (2, "beta", 20));

        var expected = await db.NullableTracks.Where(x => db.NullableTracks.Where(y => y.Id == x.Id).All(y => y.Plays > 0)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.NullableTracks.Where(x => db.NullableTracks.Where(y => y.Id == x.Id).All(y => y.Plays > 0)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().Equal(1L, 2L);
    }

    [Fact]
    public async Task WhereCorrelatedAllFalseOnly_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedNullableTracksAsync(db, (1, "alpha", 10), (2, "beta", 20));

        var expected = await db.NullableTracks.Where(x => db.NullableTracks.Where(y => y.Id == x.Id).All(y => y.Plays > 100)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.NullableTracks.Where(x => db.NullableTracks.Where(y => y.Id == x.Id).All(y => y.Plays > 100)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().BeEmpty();
    }

    [Fact]
    public async Task WhereCorrelatedAllNullOnly_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedNullableTracksAsync(db, (1, "alpha", null), (2, "beta", null));

        var expected = await db.NullableTracks.Where(x => db.NullableTracks.Where(y => y.Id == x.Id).All(y => y.Plays > 0)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.NullableTracks.Where(x => db.NullableTracks.Where(y => y.Id == x.Id).All(y => y.Plays > 0)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().BeEmpty();
    }

    [Fact]
    public async Task WhereCorrelatedAllTruePlusNull_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedNullableTracksAsync(db, (1, "alpha", 10), (2, "beta", null), (3, "gamma", 30));

        var expected = await db.NullableTracks.Where(x => db.NullableTracks.Where(y => y.Id == x.Id || y.Id == 2).All(y => y.Plays > 0)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.NullableTracks.Where(x => db.NullableTracks.Where(y => y.Id == x.Id || y.Id == 2).All(y => y.Plays > 0)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().BeEmpty();
    }

    [Fact]
    public async Task WhereCorrelatedAllNullOutsideCorrelation_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedNullableTracksAsync(db, (1, "alpha", 10), (2, "beta", 20), (3, "gamma", null));

        var expected = await db.NullableTracks.Where(x => db.NullableTracks.Where(y => y.Id == x.Id).All(y => y.Plays > 0)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.NullableTracks.Where(x => db.NullableTracks.Where(y => y.Id == x.Id).All(y => y.Plays > 0)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().Equal(1L, 2L);
    }

    [Fact]
    public async Task WhereUncorrelatedAllWithNullOnly_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedNullableTracksAsync(db, (1, "alpha", null), (2, "beta", null));

        var expected = await db.NullableTracks.Where(x => db.NullableTracks.All(y => y.Plays > 0)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.NullableTracks.Where(x => db.NullableTracks.All(y => y.Plays > 0)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().BeEmpty();
    }

    [Fact]
    public async Task WhereInOverInnerSource_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.Where(x => db.Tracks.Where(y => y.Plays >= 30).Select(y => y.Id).Contains(x.Id)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Tracks.Where(y => y.Plays >= 30).Select(y => y.Id).Contains(x.Id)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(3);
    }

    [Fact]
    public async Task WhereInOverCorrelatedInnerSource_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.Where(x => db.Tracks.Where(y => y.Id == x.Id + 1).Select(y => y.Id).Contains(x.Id + 1)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Tracks.Where(y => y.Id == x.Id + 1).Select(y => y.Id).Contains(x.Id + 1)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(4);
    }

    [Fact]
    public async Task OrderByCorrelatedScalarSubquery_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.OrderBy(x => db.Tracks.Where(y => y.Id == x.Id).Select(y => y.Plays).First()).ThenBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.OrderBy(x => db.Tracks.Where(y => y.Id == x.Id).Select(y => y.Plays).First()).ThenBy(x => x.Id).ToNextOrm(db)
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
    }

    [Fact]
    public async Task ThenByCorrelatedAny_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.OrderBy(x => x.Name).ThenBy(x => db.Tracks.Any(y => y.Id == x.Id + 1))
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.OrderBy(x => x.Name).ThenBy(x => db.Tracks.Any(y => y.Id == x.Id + 1)).ToNextOrm(db)
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
    }

    [Fact]
    public async Task OrderByCorrelatedCount_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.OrderBy(x => db.Tracks.Count(y => y.Plays > x.Plays)).ThenBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.OrderBy(x => db.Tracks.Count(y => y.Plays > x.Plays)).ThenBy(x => x.Id).ToNextOrm(db)
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
    }

    [Fact]
    public async Task WhereCountComparison_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.Where(x => db.Tracks.Count(y => y.Plays > x.Plays) > 1).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Tracks.Count(y => y.Plays > x.Plays) > 1).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
    }

    [Fact]
    public async Task WhereCapturedEnumerableContains_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        IEnumerable<int> seq = new List<int> { 30, 40 };

        var expected = await db.Tracks.Where(x => seq.Contains(x.Plays)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => seq.Contains(x.Plays)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(2);
    }

    [Fact]
    public async Task WhereExplicitEnumerableContains_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var arr = new[] { 30, 40 };

        var expected = await db.Tracks.Where(x => Enumerable.Contains(arr, x.Plays)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => Enumerable.Contains(arr, x.Plays)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(2);
    }

    [Fact]
    public async Task WhereCapturedListContains_StillMatchesEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var ids = new List<int> { 30, 40 };

        var expected = await db.Tracks.Where(x => ids.Contains(x.Plays)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => ids.Contains(x.Plays)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(2);
    }

    [Fact]
    public async Task WhereNestedAnyInAny_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.Where(x => db.Tracks.Any(y => y.Id == x.Id && db.Tracks.Any(z => z.Id == y.Id + 1))).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Tracks.Any(y => y.Id == x.Id && db.Tracks.Any(z => z.Id == y.Id + 1))).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
    }

    [Fact]
    public async Task OrderByCorrelatedSum_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.OrderBy(x => db.Tracks.Where(y => y.Id <= x.Id).Sum(y => y.Plays)).ThenBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.OrderBy(x => db.Tracks.Where(y => y.Id <= x.Id).Sum(y => y.Plays)).ThenBy(x => x.Id).ToNextOrm(db)
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
    }

    [Fact]
    public async Task WhereProjectedMin_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.Where(x => db.Tracks.Where(y => y.Id <= x.Id).Select(y => y.Plays).Min() == 10).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Tracks.Where(y => y.Id <= x.Id).Select(y => y.Plays).Min() == 10).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(4);
    }

    [Fact]
    public async Task OrderByCorrelatedFirstOrDefault_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.OrderBy(x => db.Tracks.Where(y => y.Id == x.Id).Select(y => y.Plays).FirstOrDefault()).ThenBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.OrderBy(x => db.Tracks.Where(y => y.Id == x.Id).Select(y => y.Plays).FirstOrDefault()).ThenBy(x => x.Id).ToNextOrm(db)
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
    }

    [Fact]
    public async Task WhereCapturedQueryableAny_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var inner = db.Tracks.Where(y => y.Plays >= 30);

        var expected = await db.Tracks.Where(x => inner.Any(y => y.Id == x.Id)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => inner.Any(y => y.Id == x.Id)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(3);
    }

    [Fact]
    public async Task WhereSetAny_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.Where(x => db.Set<TrackRow>().Any(y => y.Id == x.Id + 1)).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => db.Set<TrackRow>().Any(y => y.Id == x.Id + 1)).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(4);
    }

    [Fact]
    public void UnsupportedLastInLambda_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => db.Tracks.Last(y => y.Id == x.Id) == x).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*Last*");
    }

    [Fact]
    public void NavigationInNestedPredicate_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => db.Tracks.Any(y => y.Artist!.Name == "alpha")).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*member access*");
    }

    [Fact]
    public void EfPropertyInLambda_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => EF.Property<int>(x, "Id") == x.Id).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*EF.Property*");
    }

    [Fact]
    public void EntityValuedNestedFirst_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => db.Tracks.First().Id == x.Id).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*entity-valued*");
    }

    [Fact]
    public void OperatorAfterInnerProjection_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => db.Tracks.Select(y => y.Id).Where(y => y > x.Id).Any()).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*projection*");
    }

    [Fact]
    public void NestedDbSetFromOtherContext_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        using var otherConnection = new SqliteConnection("Data Source=:memory:");
        otherConnection.Open();
        using var otherDb = CreateContext(otherConnection);

        var act = () => db.Tracks.Where(x => otherDb.Tracks.Any(y => y.Id == x.Id)).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*different DbContext*");
    }

    [Fact]
    public void NonDbSetRoot_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => new[] { "alpha", "beta" }.AsQueryable().Where(x => x.Length > 1).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*DbSet*");
    }

    [Fact]
    public void AsTracking_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.AsTracking().ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*AsTracking*");
    }

    [Fact]
    public async Task AsNoTrackingWithIdentityResolution_ShouldBeStripped()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.AsNoTrackingWithIdentityResolution().Where(x => x.Plays > 10)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.AsNoTrackingWithIdentityResolution().Where(x => x.Plays > 10).ToNextOrm(db).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
    }

    [Fact]
    public void IgnoreQueryFilters_ShouldBeAccepted()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();

        // The filterless MusicContext has no filter to disable, so this only proves the operator is
        // accepted and translated; the filtered semantics are covered by EfIgnoreQueryFiltersTests.
        var builder = db.Tracks.IgnoreQueryFilters().ToNextOrm(db);

        using var ctx = db.GetNextOrmContext();
        var sql = NextOrmSql.Of(ctx, builder.ToCommand());

        sql.Should().Contain("from track_entity");
    }

    [Fact]
    public void FromSqlRawRoot_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.FromSqlRaw("select * from track_entity").ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*DbSet*");
    }

    [Fact]
    public void RootEntityTypeMismatch_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();

        var root = ((IQueryable<TrackRow>)db.Tracks).Expression;
        var query = new StubQueryable<ArtistRow>(root);

        var act = () => query.ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*ArtistRow*");
    }

    [Fact]
    public void SameNamedNonQueryableOperator_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();

        var parameter = Expression.Parameter(typeof(TrackRow), "x");
        var predicate = Expression.Lambda<Func<TrackRow, bool>>(
            Expression.GreaterThan(Expression.Property(parameter, nameof(TrackRow.Plays)), Expression.Constant(10)),
            parameter);

        var fakeWhere = Expression.Call(
            typeof(ToNextOrmTests),
            nameof(FakeWhere),
            new[] { typeof(TrackRow) },
            ((IQueryable<TrackRow>)db.Tracks).Expression,
            Expression.Quote(predicate));

        var act = () => new StubQueryable<TrackRow>(fakeWhere).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*Where*");
    }

    [Fact]
    public void NavigationMember_InPredicate_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => x.Artist!.Name == "alpha").ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*member access*");
    }

    [Fact]
    public void NavigationMember_InOrderingKey_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.OrderBy(x => x.Artist!.Name).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*member access*");
    }

    [Fact]
    public void BareNavigation_InPredicate_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => x.Artist == null).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*member access*");
    }

    [Fact]
    public void CastedNavigationMember_InPredicate_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => ((ArtistRow)x.Artist!).Name == "alpha").ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*member access*");
    }

    [Fact]
    public void ConditionalNavigationMember_InPredicate_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Tracks.Where(x => (x.Plays > 14 ? x.Artist : null) == null).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*member access*");
    }

    [Fact]
    public void CollectionNavigation_InPredicate_ShouldThrowNotSupported()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Artists.Where(a => a.Tracks.Count > 0).ToNextOrm(db);

        act.Should().Throw<NotSupportedException>().WithMessage("*member access*");
    }

    [Fact]
    public void UserStructMember_InPredicate_ShouldPassGuard()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Artists.Where(a => a.Rating.Score > 0).ToNextOrm(db);

        act.Should().NotThrow<NotSupportedException>();
    }

    [Fact]
    public void NullableUserStructMember_InPredicate_ShouldPassGuard()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);

        var act = () => db.Artists.Where(a => a.OptionalRating!.Value.Score > 0).ToNextOrm(db);

        act.Should().NotThrow<NotSupportedException>();
    }

    [Fact]
    public void NullableHasValue_InPredicate_ShouldPassGuard()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();

        var act = () => db.Tracks.Where(x => x.ArtistId.HasValue).ToNextOrm(db);

        act.Should().NotThrow<NotSupportedException>();
    }

    [Fact]
    public async Task NullableValue_InPredicate_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);
        db.Database.ExecuteSqlRaw("insert into track_artist (artist_id, artist_name, artist_rating) values (7, 'alpha', 0)");
        db.Database.ExecuteSqlRaw("update track_entity set artist_id = 7 where track_plays >= 30");

        var expected = await db.Tracks.Where(x => x.ArtistId!.Value > 0).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => x.ArtistId!.Value > 0).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(3);
    }

    [Fact]
    public async Task SystemMemberChain_InOrderingKey_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await db.Tracks.OrderBy(x => x.Name.Length).ThenBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.OrderBy(x => x.Name.Length).ThenBy(x => x.Id).ToNextOrm(db).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(5);
    }

    [Fact]
    public async Task ClosureMember_InPredicate_ShouldMatchEfQuery()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var marker = new Threshold { Value = 30 };

        var expected = await db.Tracks.Where(x => x.Plays >= marker.Value).OrderBy(x => x.Id)
            .Select(x => x.Id).ToListAsync(TestContext.Current.CancellationToken);

        var actual = db.Tracks.Where(x => x.Plays >= marker.Value).ToNextOrm(db).OrderBy(x => x.Id).ToList()
            .Select(x => x.Id).ToList();

        actual.Should().Equal(expected);
        actual.Should().HaveCount(3);
    }

    private static IQueryable<T> FakeWhere<T>(IQueryable<T> source, Expression<Func<T, bool>> predicate) => source;

    private sealed class Threshold
    {
        public int Value { get; set; }
    }

    private static MusicContext CreateContext(SqliteConnection connection)
    {
        var options = new DbContextOptionsBuilder<MusicContext>()
            .UseSqlite(connection)
            .Options;

        return new MusicContext(options);
    }

    private static async Task SeedNullableTracksAsync(MusicContext db, params (long Id, string Name, int? Plays)[] rows)
    {
        db.NullableTracks.AddRange(rows.Select(row => new NullableTrackRow { Id = row.Id, Name = row.Name, Plays = row.Plays }));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task SeedAsync(MusicContext db)
    {
        db.Tracks.AddRange(
            new TrackRow { Name = "alpha", Plays = 50 },
            new TrackRow { Name = "beta", Plays = 10 },
            new TrackRow { Name = "alpha", Plays = 30 },
            new TrackRow { Name = "gamma", Plays = 40 },
            new TrackRow { Name = "beta", Plays = 20 });

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    // Six tracks with explicit ids 1..6 (insertion order also yields ids 1..6) for the depth-2+
    // correlation cases: Plays by id are 50, 10, 30, 40, 20, 60.
    private static async Task SeedSixTracksAsync(MusicContext db)
    {
        db.Tracks.AddRange(
            new TrackRow { Id = 1, Name = "alpha", Plays = 50 },
            new TrackRow { Id = 2, Name = "beta", Plays = 10 },
            new TrackRow { Id = 3, Name = "alpha", Plays = 30 },
            new TrackRow { Id = 4, Name = "gamma", Plays = 40 },
            new TrackRow { Id = 5, Name = "beta", Plays = 20 },
            new TrackRow { Id = 6, Name = "delta", Plays = 60 });

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private sealed class StubQueryable<T>(System.Linq.Expressions.Expression expression) : IQueryable<T>
    {
        public Type ElementType => typeof(T);

        public System.Linq.Expressions.Expression Expression { get; } = expression;

        public IQueryProvider Provider => throw new NotSupportedException();

        public IEnumerator<T> GetEnumerator() => throw new NotSupportedException();

        IEnumerator IEnumerable.GetEnumerator() => throw new NotSupportedException();
    }

    private sealed class StubOrderedQueryable<T> : IOrderedQueryable<T>
    {
        public Type ElementType => typeof(T);

        public System.Linq.Expressions.Expression Expression => throw new NotSupportedException();

        public IQueryProvider Provider => throw new NotSupportedException();

        public IEnumerator<T> GetEnumerator() => throw new NotSupportedException();

        IEnumerator IEnumerable.GetEnumerator() => throw new NotSupportedException();
    }

    private sealed class MusicContext(DbContextOptions<MusicContext> options) : DbContext(options)
    {
        public DbSet<TrackRow> Tracks => Set<TrackRow>();

        public DbSet<NullableTrackRow> NullableTracks => Set<NullableTrackRow>();

        public DbSet<ArtistRow> Artists => Set<ArtistRow>();

        public DbSet<DuplicateRow> Duplicates => Set<DuplicateRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<DuplicateRow>(entity =>
            {
                entity.HasNoKey();
                entity.ToTable("duplicate_entity");
                entity.Property(x => x.Name).HasColumnName("duplicate_name");
                entity.Property(x => x.Plays).HasColumnName("duplicate_plays");
            });

            modelBuilder.Entity<NullableTrackRow>(entity =>
            {
                entity.ToTable("nullable_track_entity");
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).HasColumnName("track_id").ValueGeneratedNever();
                entity.Property(x => x.Name).HasColumnName("track_name");
                entity.Property(x => x.Plays).HasColumnName("track_plays");
            });

            modelBuilder.Entity<ArtistRow>(entity =>
            {
                entity.ToTable("track_artist");
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).HasColumnName("artist_id").ValueGeneratedOnAdd();
                entity.Property(x => x.Name).HasColumnName("artist_name");
                entity.Property(x => x.Rating).HasColumnName("artist_rating")
                    .HasConversion(rating => rating.Score, score => new Rating(score));
            });

            modelBuilder.Entity<TrackRow>(entity =>
            {
                entity.ToTable("track_entity");
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).HasColumnName("track_id").ValueGeneratedOnAdd();
                entity.Property(x => x.Name).HasColumnName("track_name");
                entity.Property(x => x.Plays).HasColumnName("track_plays");
                entity.Property(x => x.ArtistId).HasColumnName("artist_id");
                entity.HasOne(x => x.Artist).WithMany(a => a.Tracks).HasForeignKey(x => x.ArtistId);
            });
        }
    }

    private sealed class TrackRow
    {
        public long Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public int Plays { get; set; }

        public long? ArtistId { get; set; }

        public ArtistRow? Artist { get; set; }
    }

    private sealed class NullableTrackRow
    {
        public long Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public int? Plays { get; set; }
    }

    private sealed class ArtistRow
    {
        public long Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public Rating Rating { get; set; }

        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public Rating? OptionalRating { get; set; }

        public ICollection<TrackRow> Tracks { get; set; } = new List<TrackRow>();
    }

    private readonly struct Rating(int score)
    {
        public int Score { get; } = score;
    }

    private sealed class DuplicateRow
    {
        public string Name { get; set; } = string.Empty;

        public int Plays { get; set; }
    }
}
