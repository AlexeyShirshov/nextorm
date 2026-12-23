using System.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NextORM.Core;
using NextORM.EntityFrameworkCore;

namespace NextORM.Integration.Tests;

/// <summary>
/// #623 live lane for <c>PIN-001-MARIADB</c>: the EF Core bridge
/// (<c>CreateNextOrmContext</c>) over a live MariaDB server.
/// The bridge resolves the Pomelo/MySql EF providers to a MySQL nextorm context
/// (<c>EntityFrameworkCoreExtensions</c>: there is no <c>MariaDbDataContext</c>
/// branch in src, and the supported-providers message names Pomelo for
/// "MySQL and MariaDB"); the MariaDB server speaks the MySQL wire protocol, so
/// this fact asserts the bridge's observable contract — borrowed EF connection,
/// enlisted EF transaction, nextorm writes visible to EF — over MariaDB without
/// changing src. The schema is created before <c>BeginTransaction</c> because
/// MariaDB auto-commits DDL; the table is dedicated to this class.
/// </summary>
[Collection("EF query filter lifecycle")]
public sealed class MariaDbEfBridge623Tests
{
    private const string TableName = "m623_ef";

    [Fact]
    public async Task Pin001_CreateNextOrmContext_OverMariaDb_EnlistsInEfTransactionAndReadsWrites()
    {
        Assert.SkipUnless(MariaDbContainer.IsAvailable, MariaDbContainer.Failure ?? "MariaDB is not available.");

        await using var db = CreateContext();
        RecreateSchema(db);

        await using var efTransaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);

        var marker = "m623ef_" + Guid.NewGuid().ToString("N");
        db.Rows.Add(new MariaDb623EfRow { Name = marker, Age = 5 });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        using var next = db.CreateNextOrmContext();

        // No second connection: nextorm runs on the very DbConnection EF owns.
        ((DataContext)next).GetConnection().Should().BeSameAs(db.Database.GetDbConnection());

        // The enlisted transaction is EF's very DbTransaction, not a nextorm-started one.
        var efDbTransaction = db.Database.CurrentTransaction!.GetDbTransaction();
        ((ITransactionManager)next).CurrentTransaction.Should().BeSameAs(efDbTransaction);

        // NextORM reads EF's uncommitted row inside the shared transaction.
        next.From<MariaDb623EfRow>().Where(x => x.Name == marker).Select(x => x.Age).ToList().Should().Equal(5);

        // NextORM writes inside EF's transaction, so EF sees the row before commit.
        var inserted = "m623ef_w_" + Guid.NewGuid().ToString("N");
        next.CreateInsertBuilder<MariaDb623EfRow>()
            .Value(x => x.Name, inserted)
            .Value(x => x.Age, 11)
            .Insert();
        var seenByEf = await db.Rows.AsNoTracking()
            .Where(x => x.Name == inserted).Select(x => x.Age).SingleAsync(TestContext.Current.CancellationToken);
        seenByEf.Should().Be(11);

        await efTransaction.RollbackAsync(TestContext.Current.CancellationToken);

        using var after = db.CreateNextOrmContext();
        after.From<MariaDb623EfRow>().Where(x => x.Name == marker).Select(x => x.Age).ToList().Should().BeEmpty();
        after.From<MariaDb623EfRow>().Where(x => x.Name == inserted).Select(x => x.Age).ToList().Should().BeEmpty();
    }

    private static MariaDb623EfContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<MariaDb623EfContext>()
            .UseMySQL(MariaDbContainer.ConnectionString).Options;

        return new MariaDb623EfContext(options);
    }

    private static void RecreateSchema(MariaDb623EfContext db)
    {
        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        if (openedHere)
            connection.Open();

        try
        {
            using var command = connection.CreateCommand();
            command.CommandText =
                $"drop table if exists {TableName}; " +
                $"create table {TableName} (id bigint not null auto_increment primary key, name varchar(100), age int);";
            command.ExecuteNonQuery();
        }
        finally
        {
            if (openedHere)
                connection.Close();
        }
    }

    private sealed class MariaDb623EfContext(DbContextOptions<MariaDb623EfContext> options) : DbContext(options)
    {
        public DbSet<MariaDb623EfRow> Rows => Set<MariaDb623EfRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<MariaDb623EfRow>(entity =>
            {
                entity.ToTable(TableName);
                entity.HasKey(x => x.Id);
                entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
                entity.Property(x => x.Name).HasColumnName("name");
                entity.Property(x => x.Age).HasColumnName("age");
            });
        }
    }

    private sealed class MariaDb623EfRow
    {
        public long Id { get; set; }

        public string? Name { get; set; }

        public int Age { get; set; }
    }
}
