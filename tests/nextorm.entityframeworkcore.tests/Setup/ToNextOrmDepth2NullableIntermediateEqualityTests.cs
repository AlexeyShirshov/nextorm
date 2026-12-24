using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NextORM.Core;

namespace NextORM.EntityFrameworkCore.Tests;

/// <summary>
/// Regression tests for defect
/// <c>572-A1-A3-depth2-nullable-in-intermediate-equality-null-loss</c> (Step B51; red evidence:
/// accepted B50 probe on live SQL Server, bridge <c>[2]</c> vs EF/oracle <c>[1,2]</c>): the
/// intermediate filter equality <c>al.TrackHint == t.Plays</c> (both <c>int?</c>, innermost source
/// at depth 2 inside a correlated <c>Any</c> in an outer <c>Where</c>, with the membership argument
/// also <c>t.Plays</c>) rendered as plain SQL <c>=</c>, so a <c>NULL</c>/<c>NULL</c> pair was
/// <c>UNKNOWN</c> and dropped before the already null-safe membership test ran, although EF
/// equality matches <c>NULL</c> with <c>NULL</c>. Live SQLite in-process through
/// <see cref="NextOrmQueryableExtensions.ToNextOrm(IQueryable{T}, DbContext)"/>; each fact also
/// asserts the EF result against a hardcoded oracle so a broken fixture cannot pass vacuously.
/// Fixture (B50): Artists 1..7; Tracks (ArtistId, Plays): A1 {NULL,5}, A2 {10,20}, A3 {7,8},
/// A4 {30}, A5 {50}, A6 {99}, A7 {NULL,3}; Albums (ArtistId; TrackHint, Rating): A1 {(NULL,NULL),
/// (5,9)}, A2 {(10,10),(20,99),(50,50)}, A3 {(7,70),(8,80)}, A4 {(40,30)}, A5 {(60,61)},
/// A6 {(88,89)}, A7 {(3,99),(NULL,13)}. Reference outcomes (ascending): target [1,2],
/// lost-root [1,2,5,7], lost-intermediate [1,2,4], skipped-null [2], ignored [1,2,3,4,5,6,7] —
/// five pairwise distinct sets.
/// </summary>
public sealed class ToNextOrmDepth2NullableIntermediateEqualityTests : EfCoreMetadataCleanup
{
    [Fact]
    public async Task Depth2NullableIn_IntermediateNullMatchesNull_ShouldMatchEf()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await EfIdsAsync(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.ArtistId == a.Id && al.TrackHint == t.Plays)
                    .Select(al => al.Rating).Contains(t.Plays))));
        expected.Should().Equal(1L, 2L);

        var actual = BridgeIds(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.ArtistId == a.Id && al.TrackHint == t.Plays)
                    .Select(al => al.Rating).Contains(t.Plays))), db);
        actual.Should().Equal(expected);
        // Distinct from skipped-NULL [2], lost-root [1,2,5,7], lost-intermediate [1,2,4], ignored [1..7].
        actual.Should().NotEqual(new long[] { 2 });
        actual.Should().NotEqual(new long[] { 1, 2, 5, 7 });
        actual.Should().NotEqual(new long[] { 1, 2, 4 });
        actual.Should().NotEqual(new long[] { 1, 2, 3, 4, 5, 6, 7 });
    }

    [Fact]
    public async Task Depth2NullableIn_LostRootBinding_ShouldMatchEf()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await EfIdsAsync(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.TrackHint == t.Plays)
                    .Select(al => al.Rating).Contains(t.Plays))));
        expected.Should().Equal(1L, 2L, 5L, 7L);

        var actual = BridgeIds(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.TrackHint == t.Plays)
                    .Select(al => al.Rating).Contains(t.Plays))), db);
        actual.Should().Equal(expected);
        actual.Should().NotEqual(new long[] { 1, 2 });
    }

    [Fact]
    public async Task Depth2NullableIn_LostIntermediateBinding_ShouldMatchEf()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await EfIdsAsync(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.ArtistId == a.Id)
                    .Select(al => al.Rating).Contains(t.Plays))));
        expected.Should().Equal(1L, 2L, 4L);

        var actual = BridgeIds(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.ArtistId == a.Id)
                    .Select(al => al.Rating).Contains(t.Plays))), db);
        actual.Should().Equal(expected);
        actual.Should().NotEqual(new long[] { 1, 2 });
    }

    [Fact]
    public async Task Depth2NullableIn_SkippedNullContrast_ShouldMatchEf()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        // Filtering NULL ratings out of the innermost set skips the NULL match for Artist 1
        // while keeping the non-null member for Artist 2; the compensated intermediate
        // equality must not resurrect Artist 1.
        var expected = await EfIdsAsync(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.ArtistId == a.Id && al.TrackHint == t.Plays && al.Rating != null)
                    .Select(al => al.Rating).Contains(t.Plays))));
        expected.Should().Equal(2L);

        var actual = BridgeIds(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.ArtistId == a.Id && al.TrackHint == t.Plays && al.Rating != null)
                    .Select(al => al.Rating).Contains(t.Plays))), db);
        actual.Should().Equal(expected);
        actual.Should().NotEqual(new long[] { 1, 2 });
    }

    [Fact]
    public async Task Depth2NullableIn_IgnoredMembershipContrast_ShouldMatchEf()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await EfIdsAsync(db.Artists);
        expected.Should().Equal(1L, 2L, 3L, 4L, 5L, 6L, 7L);

        var actual = BridgeIds(db.Artists, db);
        actual.Should().Equal(expected);
    }

    // Non-nullable depth-2 preservation (B20 form): the innermost equality is between
    // non-nullable keys (album Id vs track Id + 100), so no null compensation may be added
    // and the accepted depth-2 two-binding Any shape keeps its EF result [1,2,3,7]:
    // tracks 101/102 map to own albums 201/202, 103/104 to 203/204, 106 to own 206 and
    // 111 to own 211, while 105->205 (Artist 2), 107->207 (Artist 3), 108->208 (Artist 4),
    // 109->209 (Artist 5) and 110->210 (Artist 6) are foreign.
    [Fact]
    public async Task Depth2NonNullableEquality_ShouldPreserveB20FormAndMatchEf()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await EfIdsAsync(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Any(al => al.ArtistId == a.Id && al.Id == t.Id + 100))));
        expected.Should().Equal(1L, 2L, 3L, 7L);

        var actual = BridgeIds(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Any(al => al.ArtistId == a.Id && al.Id == t.Id + 100))), db);
        actual.Should().Equal(expected);
    }

    private static async Task<List<long>> EfIdsAsync(IQueryable<ArtistRow> query)
        => await query.OrderBy(a => a.Id).Select(a => a.Id)
            .ToListAsync(TestContext.Current.CancellationToken);

    private static List<long> BridgeIds(IQueryable<ArtistRow> query, MusicContext db)
        => query.OrderBy(a => a.Id).ToNextOrm(db).ToList().Select(a => a.Id).ToList();

    private static MusicContext CreateContext(SqliteConnection connection)
    {
        var options = new DbContextOptionsBuilder<MusicContext>()
            .UseSqlite(connection)
            .Options;

        return new MusicContext(options);
    }

    private static async Task SeedAsync(MusicContext db)
    {
        db.Artists.AddRange(
            new ArtistRow { Id = 1, Name = "a1" }, new ArtistRow { Id = 2, Name = "a2" },
            new ArtistRow { Id = 3, Name = "a3" }, new ArtistRow { Id = 4, Name = "a4" },
            new ArtistRow { Id = 5, Name = "a5" }, new ArtistRow { Id = 6, Name = "a6" },
            new ArtistRow { Id = 7, Name = "a7" });
        db.Tracks.AddRange(
            new TrackRow { Id = 101, Name = "t1", ArtistId = 1, Plays = null },
            new TrackRow { Id = 102, Name = "t2", ArtistId = 1, Plays = 5 },
            new TrackRow { Id = 103, Name = "t3", ArtistId = 2, Plays = 10 },
            new TrackRow { Id = 104, Name = "t4", ArtistId = 2, Plays = 20 },
            new TrackRow { Id = 105, Name = "t5", ArtistId = 3, Plays = 7 },
            new TrackRow { Id = 106, Name = "t6", ArtistId = 3, Plays = 8 },
            new TrackRow { Id = 107, Name = "t7", ArtistId = 4, Plays = 30 },
            new TrackRow { Id = 108, Name = "t8", ArtistId = 5, Plays = 50 },
            new TrackRow { Id = 109, Name = "t9", ArtistId = 6, Plays = 99 },
            new TrackRow { Id = 110, Name = "t10", ArtistId = 7, Plays = null },
            new TrackRow { Id = 111, Name = "t11", ArtistId = 7, Plays = 3 });
        db.Albums.AddRange(
            new AlbumRow { Id = 201, Name = "al1", ArtistId = 1, TrackHint = null, Rating = null },
            new AlbumRow { Id = 202, Name = "al2", ArtistId = 1, TrackHint = 5, Rating = 9 },
            new AlbumRow { Id = 203, Name = "al3", ArtistId = 2, TrackHint = 10, Rating = 10 },
            new AlbumRow { Id = 204, Name = "al4", ArtistId = 2, TrackHint = 20, Rating = 99 },
            new AlbumRow { Id = 205, Name = "al5", ArtistId = 2, TrackHint = 50, Rating = 50 },
            new AlbumRow { Id = 206, Name = "al6", ArtistId = 3, TrackHint = 7, Rating = 70 },
            new AlbumRow { Id = 207, Name = "al7", ArtistId = 3, TrackHint = 8, Rating = 80 },
            new AlbumRow { Id = 208, Name = "al8", ArtistId = 4, TrackHint = 40, Rating = 30 },
            new AlbumRow { Id = 209, Name = "al9", ArtistId = 5, TrackHint = 60, Rating = 61 },
            new AlbumRow { Id = 210, Name = "al10", ArtistId = 6, TrackHint = 88, Rating = 89 },
            new AlbumRow { Id = 211, Name = "al11", ArtistId = 7, TrackHint = 3, Rating = 99 },
            new AlbumRow { Id = 212, Name = "al12", ArtistId = 7, TrackHint = null, Rating = 13 });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private sealed class MusicContext(DbContextOptions<MusicContext> options) : DbContext(options)
    {
        public DbSet<ArtistRow> Artists => Set<ArtistRow>();

        public DbSet<TrackRow> Tracks => Set<TrackRow>();

        public DbSet<AlbumRow> Albums => Set<AlbumRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<ArtistRow>(entity =>
            {
                entity.ToTable("artists_b51");
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).HasColumnName("artist_id").ValueGeneratedNever();
                entity.Property(x => x.Name).HasColumnName("artist_name");
            });

            modelBuilder.Entity<TrackRow>(entity =>
            {
                entity.ToTable("tracks_b51");
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).HasColumnName("track_id").ValueGeneratedNever();
                entity.Property(x => x.Name).HasColumnName("track_name");
                entity.Property(x => x.ArtistId).HasColumnName("artist_id");
                entity.Property(x => x.Plays).HasColumnName("plays");
            });

            modelBuilder.Entity<AlbumRow>(entity =>
            {
                entity.ToTable("albums_b51");
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).HasColumnName("album_id").ValueGeneratedNever();
                entity.Property(x => x.Name).HasColumnName("album_name");
                entity.Property(x => x.ArtistId).HasColumnName("artist_id");
                entity.Property(x => x.TrackHint).HasColumnName("track_hint");
                entity.Property(x => x.Rating).HasColumnName("rating");
            });
        }
    }

    private sealed class ArtistRow
    {
        public long Id { get; set; }

        public string Name { get; set; } = string.Empty;
    }

    private sealed class TrackRow
    {
        public long Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public long ArtistId { get; set; }

        public int? Plays { get; set; }
    }

    private sealed class AlbumRow
    {
        public long Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public long ArtistId { get; set; }

        public int? TrackHint { get; set; }

        public int? Rating { get; set; }
    }
}
