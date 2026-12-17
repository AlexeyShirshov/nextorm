using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NextORM.Core;
using NextORM.EntityFrameworkCore;
using Xunit;

namespace nextorm.entityframeworkcore.tests;

public sealed class B11SqlServerNestedAggregateTests
{
    [Fact]
    public void MaxSelectorWithNestedCountAndAny_ShouldRenderApplyOutsideAggregate()
    {
        using var db = new SqlServerMusicContext();
        var query = db.Tracks.Where(x => db.Tracks.Max(y =>
            y.Plays + db.Tracks.Count(z => db.Artists.Any(a => a.Id == z.ArtistId))) == x.Plays + 14)
            .OrderBy(x => x.Id);

        var sql = BuildSql(query, db);

        sql.Should().Contain("outer apply");
        sql.Should().Contain("max(");
        sql.Should().NotContain("max((select");
    }

    [Fact]
    public void MinSelectorWithNestedCountAndOuterFilter_ShouldRenderApplyAndPreserveFilter()
    {
        using var db = new SqlServerMusicContext();
        var query = db.Tracks.Where(x => db.Tracks.Where(y => y.Plays > x.Plays)
            .Min(y => y.Plays + db.Tracks.Count(z => z.Id == y.Id + 1)) == x.Plays + 10)
            .OrderBy(x => x.Id);

        var sql = BuildSql(query, db);

        sql.Should().Contain("outer apply");
        sql.Should().Contain("min(");
        sql.Should().Contain("track_plays >");
        sql.Should().NotContain("min((select");
    }

    [Fact]
    public void AverageSelectorWithNestedCountAndOuterFilter_ShouldRenderApplyAndPreserveOrder()
    {
        using var db = new SqlServerMusicContext();
        var query = db.Tracks.OrderBy(x => db.Tracks.Where(y => y.Id >= x.Id)
            .Average(y => y.Plays + db.Tracks.Count(z => z.Id == y.Id + 1))).ThenBy(x => x.Id);

        var sql = BuildSql(query, db);

        sql.Should().Contain("outer apply");
        sql.Should().Contain("avg(cast(");
        sql.Should().Contain("track_id >=");
        sql.Should().NotContain("avg(cast((select");
    }

    [Fact]
    public void InnerInOrderingSelector_ShouldRenderScalarBooleanCase()
    {
        using var db = new SqlServerMusicContext();
        var query = db.Tracks.OrderBy(x => db.Tracks.Where(y => y.Plays >= 30)
            .Select(y => y.Id).Contains(x.Id)).ThenBy(x => x.Id);

        var sql = BuildSql(query, db);

        sql.Should().Contain("order by cast(case when");
        sql.Should().Contain("in (select");
        sql.Should().Contain("then 1 else 0 end as bit)");
        sql.Should().NotContain("order by track_id in (");
    }

    private static string BuildSql(IQueryable<TrackRow> query, SqlServerMusicContext db)
    {
        var builder = query.ToNextOrm(db);
        using var context = db.GetNextOrmContext();
        var prepared = (DbPreparedQueryCommand<TrackRow>)context.GetPreparedQueryCommand(
            builder.ToCommand(),
            false,
            false,
            CancellationToken.None);
        return prepared.SqlStmt!.Replace("\r\n", "\n");
    }

    private sealed class SqlServerMusicContext : DbContext
    {
        public SqlServerMusicContext() : base(CreateOptions()) { }

        public DbSet<TrackRow> Tracks => Set<TrackRow>();
        public DbSet<ArtistRow> Artists => Set<ArtistRow>();

        protected override void OnModelCreating(ModelBuilder model)
        {
            model.Entity<TrackRow>(entity =>
            {
                entity.ToTable("track_entity");
                entity.HasKey(row => row.Id);
                entity.Property(row => row.Id).HasColumnName("track_id").ValueGeneratedNever();
                entity.Property(row => row.Plays).HasColumnName("track_plays");
                entity.Property(row => row.ArtistId).HasColumnName("artist_id");
            });
            model.Entity<ArtistRow>(entity =>
            {
                entity.ToTable("track_artist");
                entity.HasKey(row => row.Id);
                entity.Property(row => row.Id).HasColumnName("artist_id").ValueGeneratedNever();
            });
        }

        private static DbContextOptions<SqlServerMusicContext> CreateOptions()
        {
            var options = new DbContextOptionsBuilder<SqlServerMusicContext>();
            options.UseSqlServer(new SqlConnection());
            return options.Options;
        }
    }

    private sealed class TrackRow
    {
        public long Id { get; set; }
        public int Plays { get; set; }
        public long? ArtistId { get; set; }
    }

    private sealed class ArtistRow
    {
        public long Id { get; set; }
    }
}
