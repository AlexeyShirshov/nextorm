using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NextORM.Core;

namespace NextORM.EntityFrameworkCore.Tests;

[CollectionDefinition("EfStartupHook", DisableParallelization = true)]
public sealed class EfStartupHookCollectionDefinition
{
}

/// <summary>
/// The process-wide startup hook must configure the EF Core import candidate before its first
/// publication, and an identical re-import is a cache hit that does not rerun the delegate.
/// </summary>
[Collection("EfStartupHook")]
public sealed class EfStartupHookTests : IDisposable
{
    public EfStartupHookTests()
    {
        EntityMetadataStartup.ResetForTesting();
        DataContextCache.Clear();
    }

    [Fact]
    public void EfImport_ShouldConfigureCandidateBeforePublication_AndNotRerunOnIdenticalImport()
    {
        var invocations = 0;
        EntityMetadataStartup.Register<StartupDoc>(builder =>
        {
            invocations++;
            builder.HasQueryFilter(doc => !doc.IsDeleted);
        });

        using var db = new StartupDbContext();
        NextOrmModelMapper.Register(db.Model);

        var published = DataContextCache.Metadata[typeof(StartupDoc)];
        published.TableName.Should().Be("startup_doc");
        published.Filters.Should().ContainSingle()
            .Which.Lambda!.ToString().Should().Contain("IsDeleted");
        invocations.Should().Be(1, "the EF import is the first publication of this mapping");

        NextOrmModelMapper.Register(db.Model);
        invocations.Should().Be(1, "an identical EF import is a cache hit and must not rerun the delegate");
    }

    public void Dispose()
    {
        EntityMetadataStartup.ResetForTesting();
        DataContextCache.Clear();
    }

    private sealed class StartupDoc
    {
        public int Id { get; set; }
        public bool IsDeleted { get; set; }
    }

    private sealed class StartupDbContext : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
            => optionsBuilder.UseSqlite("Data Source=:memory:");

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<StartupDoc>(entity =>
            {
                entity.ToTable("startup_doc");
                entity.HasKey(row => row.Id);
                entity.Property(row => row.Id).HasColumnName("id");
                entity.Property(row => row.IsDeleted).HasColumnName("is_deleted");
            });
        }
    }
}
