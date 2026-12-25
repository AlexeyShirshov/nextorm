using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NextORM.Core;

namespace NextORM.EntityFrameworkCore.Tests;

/// <summary>
/// Regression tests for defect
/// <c>572-A1-A3-depth2-nullable-in-intermediate-notequal-null-loss</c> (Step B53; red evidence:
/// accepted B52 probe on live SQL Server, bridge <c>[4]</c> vs EF/oracle <c>[2,3,4]</c>): the
/// intermediate filter inequality <c>al.TrackHint != t.Plays</c> (both <c>int?</c>, innermost source
/// at depth 2 inside a correlated <c>Any</c> in an outer <c>Where</c>, with the membership argument
/// also <c>t.Plays</c>) rendered as plain SQL <c>&lt;&gt;</c>, so a pair with exactly one <c>NULL</c>
/// was <c>UNKNOWN</c> and dropped before the already null-safe membership test ran, although EF
/// lifted inequality holds when exactly one operand is <c>NULL</c>. Live SQLite in-process through
/// <see cref="NextOrmQueryableExtensions.ToNextOrm(IQueryable{T}, DbContext)"/>; each fact also
/// asserts the EF result against a hardcoded oracle so a broken fixture cannot pass vacuously.
/// Fixture (B52): Artists 1..7; Tracks (ArtistId, Plays): A1 {NULL}, A2 {NULL}, A3 {7}, A4 {10},
/// A5 {10}, A6 {99}, A7 {50}; Albums (ArtistId; TrackHint, Rating): A1 {(NULL,NULL)}, A2 {(5,NULL)},
/// A3 {(NULL,7)}, A4 {(20,10),(70,50)}, A5 {(10,10)}, A6 {(88,89)}, A7 {(60,61)}. Cases: A1 both-NULL
/// (must not hold), A2 exactly-one-NULL hint non-null (holds), A3 exactly-one-NULL hint null (holds),
/// A4 non-null unequal (holds), A5 non-null equal (must not hold). Reference outcomes (ascending,
/// pairwise distinct): target [2,3,4], skipped-one-NULL [4], false-NULL-pair [1,2,3,4],
/// lost-root [1,2,3,4,5,7], lost-intermediate [1,2,3,4,5], ignored [1,2,3,4,5,6,7].
/// </summary>
public sealed class ToNextOrmDepth2NullableIntermediateNotEqualTests : EfCoreMetadataCleanup
{
    [Fact]
    public async Task Depth2NullableNotEqual_ExactlyOneNullHoldsBothOrientations_ShouldMatchEf()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await EfIdsAsync(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.ArtistId == a.Id && al.TrackHint != t.Plays)
                    .Select(al => al.Rating).Contains(t.Plays))));
        expected.Should().Equal(2L, 3L, 4L);

        var actual = BridgeIds(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.ArtistId == a.Id && al.TrackHint != t.Plays)
                    .Select(al => al.Rating).Contains(t.Plays))), db);
        actual.Should().Equal(expected);
        // Distinct from skipped-one-NULL [4], false-NULL-pair [1,2,3,4],
        // lost-root [1,2,3,4,5,7], lost-intermediate [1,2,3,4,5], ignored [1..7].
        actual.Should().NotEqual(new long[] { 4 });
        actual.Should().NotEqual(new long[] { 1, 2, 3, 4 });
        actual.Should().NotEqual(new long[] { 1, 2, 3, 4, 5, 7 });
        actual.Should().NotEqual(new long[] { 1, 2, 3, 4, 5 });
        actual.Should().NotEqual(new long[] { 1, 2, 3, 4, 5, 6, 7 });
    }

    [Fact]
    public async Task Depth2NullableNotEqual_SkippedOneNullContrast_ShouldMatchEf()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        // Requiring both operands non-null reproduces plain-SQL <> behaviour: only the
        // non-null unequal case (Artist 4) survives.
        var expected = await EfIdsAsync(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.ArtistId == a.Id && al.TrackHint != t.Plays && al.TrackHint != null && t.Plays != null)
                    .Select(al => al.Rating).Contains(t.Plays))));
        expected.Should().Equal(4L);

        var actual = BridgeIds(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.ArtistId == a.Id && al.TrackHint != t.Plays && al.TrackHint != null && t.Plays != null)
                    .Select(al => al.Rating).Contains(t.Plays))), db);
        actual.Should().Equal(expected);
        actual.Should().NotEqual(new long[] { 2, 3, 4 });
    }

    [Fact]
    public async Task Depth2NullableNotEqual_FalseNullPairContrast_ShouldMatchEf()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        // Adding the both-NULL arm to the inequality additionally admits Artist 1
        // (TrackHint NULL, Plays NULL), where lifted != must not hold.
        var expected = await EfIdsAsync(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.ArtistId == a.Id && (al.TrackHint != t.Plays || (al.TrackHint == null && t.Plays == null)))
                    .Select(al => al.Rating).Contains(t.Plays))));
        expected.Should().Equal(1L, 2L, 3L, 4L);

        var actual = BridgeIds(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.ArtistId == a.Id && (al.TrackHint != t.Plays || (al.TrackHint == null && t.Plays == null)))
                    .Select(al => al.Rating).Contains(t.Plays))), db);
        actual.Should().Equal(expected);
        actual.Should().NotEqual(new long[] { 2, 3, 4 });
    }

    [Fact]
    public async Task Depth2NullableNotEqual_LostRootBinding_ShouldMatchEf()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        var expected = await EfIdsAsync(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.TrackHint != t.Plays)
                    .Select(al => al.Rating).Contains(t.Plays))));
        expected.Should().Equal(1L, 2L, 3L, 4L, 5L, 7L);

        var actual = BridgeIds(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.TrackHint != t.Plays)
                    .Select(al => al.Rating).Contains(t.Plays))), db);
        actual.Should().Equal(expected);
        actual.Should().NotEqual(new long[] { 2, 3, 4 });
    }

    // Membership preservation (B38 form kept): dropping the intermediate inequality leaves
    // only the root binding plus the null-safe membership, so Artist 1 (Rating NULL contains
    // Plays NULL) and Artist 5 (non-null equal operands, membership holds) are admitted.
    [Fact]
    public async Task Depth2NullableNotEqual_LostIntermediateBindingMembershipPreserved_ShouldMatchEf()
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
        expected.Should().Equal(1L, 2L, 3L, 4L, 5L);

        var actual = BridgeIds(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.ArtistId == a.Id)
                    .Select(al => al.Rating).Contains(t.Plays))), db);
        actual.Should().Equal(expected);
        actual.Should().NotEqual(new long[] { 2, 3, 4 });
    }

    [Fact]
    public async Task Depth2NullableNotEqual_IgnoredMembershipContrast_ShouldMatchEf()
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

    // B51 preservation on the same fixture: the nullable intermediate equality still matches
    // NULL with NULL — Artist 1 (hint NULL == Plays NULL) and Artist 5 (hint 10 == Plays 10,
    // membership holds) — while one-NULL and non-null unequal pairs do not.
    [Fact]
    public async Task Depth2NullableEquality_PreservationOnNotEqualFixture_ShouldMatchEf()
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
        expected.Should().Equal(1L, 5L);

        var actual = BridgeIds(db.Artists
            .Where(a => db.Tracks.Any(t => t.ArtistId == a.Id
                && db.Albums.Where(al => al.ArtistId == a.Id && al.TrackHint == t.Plays)
                    .Select(al => al.Rating).Contains(t.Plays))), db);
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
            new TrackRow { Id = 102, Name = "t2", ArtistId = 2, Plays = null },
            new TrackRow { Id = 103, Name = "t3", ArtistId = 3, Plays = 7 },
            new TrackRow { Id = 104, Name = "t4", ArtistId = 4, Plays = 10 },
            new TrackRow { Id = 105, Name = "t5", ArtistId = 5, Plays = 10 },
            new TrackRow { Id = 106, Name = "t6", ArtistId = 6, Plays = 99 },
            new TrackRow { Id = 107, Name = "t7", ArtistId = 7, Plays = 50 });
        db.Albums.AddRange(
            new AlbumRow { Id = 201, Name = "al1", ArtistId = 1, TrackHint = null, Rating = null },
            new AlbumRow { Id = 202, Name = "al2", ArtistId = 2, TrackHint = 5, Rating = null },
            new AlbumRow { Id = 203, Name = "al3", ArtistId = 3, TrackHint = null, Rating = 7 },
            new AlbumRow { Id = 204, Name = "al4", ArtistId = 4, TrackHint = 20, Rating = 10 },
            new AlbumRow { Id = 205, Name = "al5", ArtistId = 5, TrackHint = 10, Rating = 10 },
            new AlbumRow { Id = 206, Name = "al6", ArtistId = 6, TrackHint = 88, Rating = 89 },
            new AlbumRow { Id = 207, Name = "al7", ArtistId = 7, TrackHint = 60, Rating = 61 },
            new AlbumRow { Id = 208, Name = "al8", ArtistId = 4, TrackHint = 70, Rating = 50 });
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
                entity.ToTable("artists_b53");
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).HasColumnName("artist_id").ValueGeneratedNever();
                entity.Property(x => x.Name).HasColumnName("artist_name");
            });

            modelBuilder.Entity<TrackRow>(entity =>
            {
                entity.ToTable("tracks_b53");
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).HasColumnName("track_id").ValueGeneratedNever();
                entity.Property(x => x.Name).HasColumnName("track_name");
                entity.Property(x => x.ArtistId).HasColumnName("artist_id");
                entity.Property(x => x.Plays).HasColumnName("plays");
            });

            modelBuilder.Entity<AlbumRow>(entity =>
            {
                entity.ToTable("albums_b53");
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
