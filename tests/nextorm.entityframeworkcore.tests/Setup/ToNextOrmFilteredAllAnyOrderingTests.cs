using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NextORM.Core;

namespace NextORM.EntityFrameworkCore.Tests;

/// <summary>
/// Depth-2 ordering key: <c>All</c> over an inner <c>DbSet</c> whose predicate contains a nested
/// <c>DbSet.Any</c> referencing both the intermediate row and the outer row. The filtered form
/// (<c>Where(...).All(...)</c>) is the regression case for the conditional-test placeholder bug:
/// the counterexample <c>CASE WHEN &lt;Any predicate&gt; THEN 0 ELSE 1 END</c> carries the nested
/// <c>Any</c> directly as its test, so preparing it must normalize the boolean subquery placeholder
/// instead of rebuilding a conditional over a lambda.
/// </summary>
public sealed class ToNextOrmFilteredAllAnyOrderingTests : EfCoreMetadataCleanup
{
    [Fact]
    public void FilteredAllAnyOrdering_ShouldMatchEfAndExpectedOrder()
    {
        using var connection = OpenConnection();
        using var db = CreateContext(connection);
        Seed(db);

        var expected = db.Parents
            .OrderBy(x => db.Middles.Where(y => y.ParentId == x.Id)
                .All(y => db.Leaves.Any(z => z.MiddleId == y.Id && z.Value >= x.Threshold && z.Value <= y.Cap)))
            .ThenBy(x => x.Id)
            .Select(x => x.Id).ToList();
        var actual = db.Parents
            .OrderBy(x => db.Middles.Where(y => y.ParentId == x.Id)
                .All(y => db.Leaves.Any(z => z.MiddleId == y.Id && z.Value >= x.Threshold && z.Value <= y.Cap)))
            .ThenBy(x => x.Id)
            .ToNextOrm(db).ToList()
            .Select(x => x.Id).ToList();
        var ignored = db.Parents.OrderBy(x => x.Id).ToNextOrm(db).ToList().Select(x => x.Id).ToList();

        expected.Should().Equal(2, 3, 5, 6, 1, 4);
        actual.Should().Equal(expected);
        ignored.Should().Equal(1, 2, 3, 4, 5, 6);
        actual.Should().NotEqual(ignored);
    }

    [Fact]
    public void FilteredAllAnyOrdering_LostOuterBinding_ShouldMatchEfAndDifferFromTarget()
    {
        using var connection = OpenConnection();
        using var db = CreateContext(connection);
        Seed(db);

        var expected = db.Parents
            .OrderBy(x => db.Middles.Where(y => y.ParentId == x.Id)
                .All(y => db.Leaves.Any(z => z.MiddleId == y.Id && z.Value >= 0 && z.Value <= y.Cap)))
            .ThenBy(x => x.Id)
            .Select(x => x.Id).ToList();
        var actual = db.Parents
            .OrderBy(x => db.Middles.Where(y => y.ParentId == x.Id)
                .All(y => db.Leaves.Any(z => z.MiddleId == y.Id && z.Value >= 0 && z.Value <= y.Cap)))
            .ThenBy(x => x.Id)
            .ToNextOrm(db).ToList()
            .Select(x => x.Id).ToList();

        expected.Should().Equal(3, 6, 1, 2, 4, 5);
        actual.Should().Equal(expected);
        actual.Should().NotEqual(new[] { 2, 3, 5, 6, 1, 4 });
    }

    [Fact]
    public void FilteredAllAnyOrdering_LostIntermediateLink_ShouldMatchEfAndDifferFromTarget()
    {
        using var connection = OpenConnection();
        using var db = CreateContext(connection);
        Seed(db);

        var expected = db.Parents
            .OrderBy(x => db.Middles.Where(y => y.ParentId == x.Id)
                .All(y => db.Leaves.Any(z => z.Value >= x.Threshold && z.Value <= y.Cap)))
            .ThenBy(x => x.Id)
            .Select(x => x.Id).ToList();
        var actual = db.Parents
            .OrderBy(x => db.Middles.Where(y => y.ParentId == x.Id)
                .All(y => db.Leaves.Any(z => z.Value >= x.Threshold && z.Value <= y.Cap)))
            .ThenBy(x => x.Id)
            .ToNextOrm(db).ToList()
            .Select(x => x.Id).ToList();

        expected.Should().Equal(3, 5, 1, 2, 4, 6);
        actual.Should().Equal(expected);
        actual.Should().NotEqual(new[] { 2, 3, 5, 6, 1, 4 });
    }

    [Fact]
    public void FilteredAllAnyOrdering_LostIntermediateCap_ShouldMatchEfAndDifferFromTarget()
    {
        using var connection = OpenConnection();
        using var db = CreateContext(connection);
        Seed(db);

        var expected = db.Parents
            .OrderBy(x => db.Middles.Where(y => y.ParentId == x.Id)
                .All(y => db.Leaves.Any(z => z.MiddleId == y.Id && z.Value >= x.Threshold && z.Value <= 1000)))
            .ThenBy(x => x.Id)
            .Select(x => x.Id).ToList();
        var actual = db.Parents
            .OrderBy(x => db.Middles.Where(y => y.ParentId == x.Id)
                .All(y => db.Leaves.Any(z => z.MiddleId == y.Id && z.Value >= x.Threshold && z.Value <= 1000)))
            .ThenBy(x => x.Id)
            .ToNextOrm(db).ToList()
            .Select(x => x.Id).ToList();

        expected.Should().Equal(2, 5, 1, 3, 4, 6);
        actual.Should().Equal(expected);
        actual.Should().NotEqual(new[] { 2, 3, 5, 6, 1, 4 });
    }

    [Fact]
    public void UnfilteredAllAnyOrdering_ShouldMatchEfDroppedFilterOrder()
    {
        using var connection = OpenConnection();
        using var db = CreateContext(connection);
        Seed(db);

        // Dropping the inner Where filter without an equivalent transformation: All ranges over
        // every middle, so every outer key is false on this fixture and the order is by Id.
        var expected = db.Parents
            .OrderBy(x => db.Middles
                .All(y => db.Leaves.Any(z => z.MiddleId == y.Id && z.Value >= x.Threshold && z.Value <= y.Cap)))
            .ThenBy(x => x.Id)
            .Select(x => x.Id).ToList();
        var actual = db.Parents
            .OrderBy(x => db.Middles
                .All(y => db.Leaves.Any(z => z.MiddleId == y.Id && z.Value >= x.Threshold && z.Value <= y.Cap)))
            .ThenBy(x => x.Id)
            .ToNextOrm(db).ToList()
            .Select(x => x.Id).ToList();

        expected.Should().Equal(1, 2, 3, 4, 5, 6);
        actual.Should().Equal(expected);
        actual.Should().NotEqual(new[] { 2, 3, 5, 6, 1, 4 });
    }

    [Fact]
    public void LiteralAllAnyOrdering_ShouldStillMatchEfAndExpectedOrder()
    {
        using var connection = OpenConnection();
        using var db = CreateContext(connection);
        Seed(db);

        var expected = db.Parents
            .OrderBy(x => db.Middles.All(y => y.ParentId != x.Id
                || db.Leaves.Any(z => z.MiddleId == y.Id && z.Value >= x.Threshold && z.Value <= y.Cap)))
            .ThenBy(x => x.Id)
            .Select(x => x.Id).ToList();
        var actual = db.Parents
            .OrderBy(x => db.Middles.All(y => y.ParentId != x.Id
                || db.Leaves.Any(z => z.MiddleId == y.Id && z.Value >= x.Threshold && z.Value <= y.Cap)))
            .ThenBy(x => x.Id)
            .ToNextOrm(db).ToList()
            .Select(x => x.Id).ToList();

        expected.Should().Equal(2, 3, 5, 6, 1, 4);
        actual.Should().Equal(expected);
    }

    private static SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        return connection;
    }

    private static Depth2Context CreateContext(SqliteConnection connection)
    {
        var options = new DbContextOptionsBuilder<Depth2Context>()
            .UseSqlite(connection)
            .Options;
        return new Depth2Context(options);
    }

    private static void Seed(Depth2Context db)
    {
        db.Database.EnsureCreated();
        db.Parents.AddRange(
            new ParentRow { Id = 1, Threshold = 10 }, new ParentRow { Id = 2, Threshold = 5 },
            new ParentRow { Id = 3, Threshold = 18 }, new ParentRow { Id = 4, Threshold = 0 },
            new ParentRow { Id = 5, Threshold = 8 }, new ParentRow { Id = 6, Threshold = 5 });
        db.Middles.AddRange(
            new MiddleRow { Id = 101, ParentId = 1, Cap = 12 }, new MiddleRow { Id = 102, ParentId = 1, Cap = 30 },
            new MiddleRow { Id = 201, ParentId = 2, Cap = 6 }, new MiddleRow { Id = 202, ParentId = 2, Cap = 30 },
            new MiddleRow { Id = 301, ParentId = 3, Cap = 25 }, new MiddleRow { Id = 302, ParentId = 3, Cap = 15 },
            new MiddleRow { Id = 401, ParentId = 4, Cap = 3 }, new MiddleRow { Id = 402, ParentId = 4, Cap = 30 },
            new MiddleRow { Id = 501, ParentId = 5, Cap = 9 },
            new MiddleRow { Id = 601, ParentId = 6, Cap = 6 });
        db.Leaves.AddRange(
            new LeafRow { Id = 1001, MiddleId = 101, Value = 11 }, new LeafRow { Id = 1002, MiddleId = 102, Value = 20 },
            new LeafRow { Id = 1003, MiddleId = 201, Value = 5 }, new LeafRow { Id = 1004, MiddleId = 202, Value = 4 },
            new LeafRow { Id = 1005, MiddleId = 301, Value = 20 }, new LeafRow { Id = 1006, MiddleId = 302, Value = 20 },
            new LeafRow { Id = 1007, MiddleId = 401, Value = 3 }, new LeafRow { Id = 1008, MiddleId = 402, Value = 20 },
            new LeafRow { Id = 1009, MiddleId = 501, Value = 7 }, new LeafRow { Id = 1010, MiddleId = 601, Value = 50 });
        db.SaveChanges();
    }

    private sealed class Depth2Context(DbContextOptions<Depth2Context> options) : DbContext(options)
    {
        public DbSet<ParentRow> Parents => Set<ParentRow>();
        public DbSet<MiddleRow> Middles => Set<MiddleRow>();
        public DbSet<LeafRow> Leaves => Set<LeafRow>();

        protected override void OnModelCreating(ModelBuilder model)
        {
            model.Entity<ParentRow>(entity =>
            {
                entity.ToTable("Parents");
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).HasColumnName("Id").ValueGeneratedNever();
                entity.Property(x => x.Threshold).HasColumnName("Threshold");
            });
            model.Entity<MiddleRow>(entity =>
            {
                entity.ToTable("Middles");
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).HasColumnName("Id").ValueGeneratedNever();
                entity.Property(x => x.ParentId).HasColumnName("ParentId");
                entity.Property(x => x.Cap).HasColumnName("Cap");
            });
            model.Entity<LeafRow>(entity =>
            {
                entity.ToTable("Leaves");
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).HasColumnName("Id").ValueGeneratedNever();
                entity.Property(x => x.MiddleId).HasColumnName("MiddleId");
                entity.Property(x => x.Value).HasColumnName("Value");
            });
        }
    }

    private sealed class ParentRow
    {
        public int Id { get; set; }
        public int Threshold { get; set; }
    }

    private sealed class MiddleRow
    {
        public int Id { get; set; }
        public int ParentId { get; set; }
        public int Cap { get; set; }
    }

    private sealed class LeafRow
    {
        public int Id { get; set; }
        public int MiddleId { get; set; }
        public int Value { get; set; }
    }
}
