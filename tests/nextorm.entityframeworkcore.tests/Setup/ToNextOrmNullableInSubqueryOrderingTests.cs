using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NextORM.Core;

namespace NextORM.EntityFrameworkCore.Tests;

/// <summary>
/// Regression tests for defect <c>572-A3-nullable-in-subquery-ordering-sqlite</c> (Step B38):
/// a nullable outer key tested for membership in a scalar nullable projection of an inner
/// <see cref="DbSet{TEntity}"/> at depth 1 (an <c>IN</c> subquery, not a captured list) must keep
/// EF membership semantics — <c>NULL</c> matches only when the inner projection contains
/// <c>NULL</c> — instead of plain SQL <c>IN</c> three-valued semantics. Live SQLite in-process
/// through <see cref="NextOrmQueryableExtensions.ToNextOrm(IQueryable{T}, DbContext)"/>; each
/// fact also asserts the EF result against a hardcoded oracle so a broken fixture cannot pass
/// vacuously.
/// </summary>
public sealed class ToNextOrmNullableInSubqueryOrderingTests : EfCoreMetadataCleanup
{
    // Original B37 fixture. Artists LegacyCode by Id: 1=NULL, 2=10, 3=99, 4=20, 5=NULL.
    // Inner projected set: {NULL, 10, 20, 30}. Membership keys by Id: 1=T, 2=T, 3=F, 4=T, 5=T,
    // so OrderBy(membership).ThenBy(Id) is [3,1,2,4,5]. Plain SQL IN gives
    // [1,3,5,2,4] (NULL-key rows and the non-member are UNKNOWN and sort first).
    [Fact]
    public async Task OrderByNullableInSubquery_NullMatchesInnerNull_ShouldMatchEf()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedOriginalAsync(db);

        var expected = await db.Artists
            .OrderBy(a => db.Tracks.Select(t => t.LegacyCode).Contains(a.LegacyCode))
            .ThenBy(a => a.Id)
            .Select(a => a.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        expected.Should().Equal(3L, 1L, 2L, 4L, 5L);

        var actual = db.Artists
            .OrderBy(a => db.Tracks.Select(t => t.LegacyCode).Contains(a.LegacyCode))
            .ThenBy(a => a.Id)
            .ToNextOrm(db)
            .ToList()
            .Select(a => a.Id)
            .ToList();

        actual.Should().Equal(expected);
        // Distinct from the ignored-membership / ignored-key order [1,2,3,4,5].
        actual.Should().NotEqual(new long[] { 1, 2, 3, 4, 5 });
    }

    // Lost-NULL contrast: filtering NULL out of the inner projection makes the NULL outer key a
    // non-member. Membership keys by Id: 1=F, 2=T, 3=F, 4=T, 5=F -> [1,3,5,2,4]. Plain SQL IN
    // puts the UNKNOWN (NULL-key) rows before the FALSE row: [1,5,3,2,4], not the EF order.
    [Fact]
    public async Task OrderByNullableInSubquery_InnerWithoutNull_NullDoesNotMatch_ShouldMatchEf()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedOriginalAsync(db);

        var expected = await db.Artists
            .OrderBy(a => db.Tracks.Where(t => t.LegacyCode != null).Select(t => t.LegacyCode).Contains(a.LegacyCode))
            .ThenBy(a => a.Id)
            .Select(a => a.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        expected.Should().Equal(1L, 3L, 5L, 2L, 4L);

        var actual = db.Artists
            .OrderBy(a => db.Tracks.Where(t => t.LegacyCode != null).Select(t => t.LegacyCode).Contains(a.LegacyCode))
            .ThenBy(a => a.Id)
            .ToNextOrm(db)
            .ToList()
            .Select(a => a.Id)
            .ToList();

        actual.Should().Equal(expected);
    }

    // Unconditional-outer-NULL contrast: the inner set contains no NULL at all {10,20,30}, so a
    // NULL outer key must not match. Membership keys: 1=F, 2=T, 3=F, 4=T, 5=F -> [1,3,5,2,4].
    // A compensation that matches every outer NULL unconditionally would give [3,1,2,4,5] (the
    // B37 target order), which this fact distinguishes.
    [Fact]
    public async Task OrderByNullableInSubquery_InnerSetHasNoNull_OuterNullDoesNotMatch_ShouldMatchEf()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedOriginalAsync(db);
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM tracks_b38 WHERE legacy_code IS NULL;",
            TestContext.Current.CancellationToken);

        var expected = await db.Artists
            .OrderBy(a => db.Tracks.Select(t => t.LegacyCode).Contains(a.LegacyCode))
            .ThenBy(a => a.Id)
            .Select(a => a.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        expected.Should().Equal(1L, 3L, 5L, 2L, 4L);

        var actual = db.Artists
            .OrderBy(a => db.Tracks.Select(t => t.LegacyCode).Contains(a.LegacyCode))
            .ThenBy(a => a.Id)
            .ToNextOrm(db)
            .ToList()
            .Select(a => a.Id)
            .ToList();

        actual.Should().Equal(expected);
        actual.Should().NotEqual(new long[] { 3, 1, 2, 4, 5 });
    }

    // Non-null IN-subquery preservation: inner Id set {102,104} (seeded separately below via the
    // track Ids), membership keys by artist Id: 1=F, 2=T, 3=F, 4=T, 5=F -> [1,3,5,2,4]. The
    // non-nullable path keeps the plain IN rendering.
    [Fact]
    public async Task OrderByNonNullableInSubquery_ShouldMatchEf()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        db.Artists.AddRange(
            new ArtistRow { Id = 1, Name = "a1", LegacyCode = null },
            new ArtistRow { Id = 2, Name = "a2", LegacyCode = 10 },
            new ArtistRow { Id = 3, Name = "a3", LegacyCode = 99 },
            new ArtistRow { Id = 4, Name = "a4", LegacyCode = 20 },
            new ArtistRow { Id = 5, Name = "a5", LegacyCode = null });
        db.Tracks.AddRange(
            new TrackRow { Id = 2, Name = "t2", LegacyCode = 10 },
            new TrackRow { Id = 4, Name = "t4", LegacyCode = 20 });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var expected = await db.Artists
            .OrderBy(a => db.Tracks.Select(t => t.Id).Contains(a.Id))
            .ThenBy(a => a.Id)
            .Select(a => a.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        expected.Should().Equal(1L, 3L, 5L, 2L, 4L);

        var actual = db.Artists
            .OrderBy(a => db.Tracks.Select(t => t.Id).Contains(a.Id))
            .ThenBy(a => a.Id)
            .ToNextOrm(db)
            .ToList()
            .Select(a => a.Id)
            .ToList();

        actual.Should().Equal(expected);
    }

    private static MusicContext CreateContext(SqliteConnection connection)
    {
        var options = new DbContextOptionsBuilder<MusicContext>()
            .UseSqlite(connection)
            .Options;

        return new MusicContext(options);
    }

    private static async Task SeedOriginalAsync(MusicContext db)
    {
        db.Artists.AddRange(
            new ArtistRow { Id = 1, Name = "a1", LegacyCode = null },
            new ArtistRow { Id = 2, Name = "a2", LegacyCode = 10 },
            new ArtistRow { Id = 3, Name = "a3", LegacyCode = 99 },
            new ArtistRow { Id = 4, Name = "a4", LegacyCode = 20 },
            new ArtistRow { Id = 5, Name = "a5", LegacyCode = null });
        db.Tracks.AddRange(
            new TrackRow { Id = 101, Name = "t1", LegacyCode = null },
            new TrackRow { Id = 102, Name = "t2", LegacyCode = 10 },
            new TrackRow { Id = 103, Name = "t3", LegacyCode = 20 },
            new TrackRow { Id = 104, Name = "t4", LegacyCode = null },
            new TrackRow { Id = 105, Name = "t5", LegacyCode = 30 });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private sealed class MusicContext(DbContextOptions<MusicContext> options) : DbContext(options)
    {
        public DbSet<ArtistRow> Artists => Set<ArtistRow>();

        public DbSet<TrackRow> Tracks => Set<TrackRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<ArtistRow>(entity =>
            {
                entity.ToTable("artists_b38");
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).HasColumnName("artist_id").ValueGeneratedNever();
                entity.Property(x => x.Name).HasColumnName("artist_name");
                entity.Property(x => x.LegacyCode).HasColumnName("legacy_code");
            });

            modelBuilder.Entity<TrackRow>(entity =>
            {
                entity.ToTable("tracks_b38");
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).HasColumnName("track_id").ValueGeneratedNever();
                entity.Property(x => x.Name).HasColumnName("track_name");
                entity.Property(x => x.LegacyCode).HasColumnName("legacy_code");
            });
        }
    }

    private sealed class ArtistRow
    {
        public long Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public int? LegacyCode { get; set; }
    }

    private sealed class TrackRow
    {
        public long Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public int? LegacyCode { get; set; }
    }
}
