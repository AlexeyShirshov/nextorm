using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NextORM.Core;

namespace NextORM.EntityFrameworkCore.Tests;

/// <summary>
/// Regression tests for defect <c>572-A4-negated-captured-contains-nullable-skipped-null</c>
/// (Step B45 revision): logical negation of a two-argument
/// <see cref="Enumerable.Contains{T}(IEnumerable{T}, T)"/> over a non-empty captured
/// <c>int?[]</c> without <c>null</c> or a comparer, applied to a mapped nullable property
/// inside a correlated depth-1 <see cref="DbSet{TEntity}.Any"/> in an outer <c>Where</c>,
/// must keep EF membership semantics: negation is true for <c>null</c> and for non-members,
/// false for members. Plain SQL <c>NOT IN</c> gives <c>UNKNOWN</c> for a <c>null</c> operand
/// and drops those rows. Live SQLite in-process through
/// <see cref="NextOrmQueryableExtensions.ToNextOrm(IQueryable{T}, DbContext)"/>; each fact
/// also asserts the EF result against a hardcoded oracle.
/// Fixture: Parents 1..5; Children (11,1,null), (12,2,7), (13,3,9), (14,5,7), (15,5,null).
/// </summary>
public sealed class ToNextOrmNegatedCapturedContainsTests : EfCoreMetadataCleanup
{
    [Fact]
    public async Task NegatedCapturedContains_NullAndNonMemberIncludedMemberExcluded_ShouldMatchEf()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        int?[] captured = [7, 8];

        var expected = await db.Parents
            .Where(x => db.Children.Any(y => y.ParentId == x.Id && !Enumerable.Contains<int?>(captured, y.Value)))
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        expected.Should().Equal(1L, 3L, 5L);

        var actual = db.Parents
            .Where(x => db.Children.Any(y => y.ParentId == x.Id && !Enumerable.Contains<int?>(captured, y.Value)))
            .OrderBy(x => x.Id)
            .ToNextOrm(db)
            .ToList()
            .Select(x => x.Id)
            .ToList();

        actual.Should().Equal(expected);
        // Distinct from the skipped-NULL result [3] and from ignored membership [1,2,3,5].
        actual.Should().NotEqual(new long[] { 3 });
        actual.Should().NotEqual(new long[] { 1, 2, 3, 5 });
    }

    [Fact]
    public async Task PositiveCapturedContains_WithNullInList_ShouldMatchEf()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        List<int?> captured = [null, 7];

        var expected = await db.Parents
            .Where(x => db.Children.Any(y => y.ParentId == x.Id && Enumerable.Contains<int?>(captured, y.Value)))
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        expected.Should().Equal(1L, 2L, 5L);

        var actual = db.Parents
            .Where(x => db.Children.Any(y => y.ParentId == x.Id && Enumerable.Contains<int?>(captured, y.Value)))
            .OrderBy(x => x.Id)
            .ToNextOrm(db)
            .ToList()
            .Select(x => x.Id)
            .ToList();

        actual.Should().Equal(expected);
        actual.Should().NotEqual(new long[] { 1, 2, 3, 5 });
    }

    [Fact]
    public async Task NegatedCapturedContains_LostCorrelationConstants_ShouldMatchEf()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var db = CreateContext(connection);
        db.Database.EnsureCreated();
        await SeedAsync(db);

        int?[] captured = [7, 8];

        // Constant parent 1 (its child is NULL, negated-true): a correlation-losing
        // translation includes every outer row; the correlated target above must not.
        var expectedAll = await db.Parents
            .Where(x => db.Children.Any(y => y.ParentId == 1 && !Enumerable.Contains<int?>(captured, y.Value)))
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        expectedAll.Should().Equal(1L, 2L, 3L, 4L, 5L);

        var actualAll = db.Parents
            .Where(x => db.Children.Any(y => y.ParentId == 1 && !Enumerable.Contains<int?>(captured, y.Value)))
            .OrderBy(x => x.Id)
            .ToNextOrm(db)
            .ToList()
            .Select(x => x.Id)
            .ToList();
        actualAll.Should().Equal(expectedAll);

        // Constant parent 2 (its child 7 is a member, negated-false): no outer row qualifies.
        var expectedNone = await db.Parents
            .Where(x => db.Children.Any(y => y.ParentId == 2 && !Enumerable.Contains<int?>(captured, y.Value)))
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        expectedNone.Should().BeEmpty();

        var actualNone = db.Parents
            .Where(x => db.Children.Any(y => y.ParentId == 2 && !Enumerable.Contains<int?>(captured, y.Value)))
            .OrderBy(x => x.Id)
            .ToNextOrm(db)
            .ToList()
            .Select(x => x.Id)
            .ToList();
        actualNone.Should().Equal(expectedNone);
    }

    private static MusicContext CreateContext(SqliteConnection connection)
    {
        var options = new DbContextOptionsBuilder<MusicContext>()
            .UseSqlite(connection)
            .Options;

        return new MusicContext(options);
    }

    private static async Task SeedAsync(MusicContext db)
    {
        db.Parents.AddRange(
            new ParentRow { Id = 1 },
            new ParentRow { Id = 2 },
            new ParentRow { Id = 3 },
            new ParentRow { Id = 4 },
            new ParentRow { Id = 5 });
        db.Children.AddRange(
            new ChildRow { Id = 11, ParentId = 1, Value = null },
            new ChildRow { Id = 12, ParentId = 2, Value = 7 },
            new ChildRow { Id = 13, ParentId = 3, Value = 9 },
            new ChildRow { Id = 14, ParentId = 5, Value = 7 },
            new ChildRow { Id = 15, ParentId = 5, Value = null });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private sealed class MusicContext(DbContextOptions<MusicContext> options) : DbContext(options)
    {
        public DbSet<ParentRow> Parents => Set<ParentRow>();

        public DbSet<ChildRow> Children => Set<ChildRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<ParentRow>(entity =>
            {
                entity.ToTable("parents_b45_rev");
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).HasColumnName("parent_id").ValueGeneratedNever();
            });

            modelBuilder.Entity<ChildRow>(entity =>
            {
                entity.ToTable("children_b45_rev");
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).HasColumnName("child_id").ValueGeneratedNever();
                entity.Property(x => x.ParentId).HasColumnName("parent_id");
                entity.Property(x => x.Value).HasColumnName("child_value");
            });
        }
    }

    private sealed class ParentRow
    {
        public long Id { get; set; }
    }

    private sealed class ChildRow
    {
        public long Id { get; set; }

        public long ParentId { get; set; }

        public int? Value { get; set; }
    }
}
