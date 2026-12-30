using Microsoft.EntityFrameworkCore;

namespace NextORM.Benchmark;
class EFDataSession : Microsoft.EntityFrameworkCore.DbContext
{
    public EFDataSession(DbContextOptions<EFDataSession> options) : base(options)
    {
    }
    public DbSet<SimpleEntity> SimpleEntities { get; set; }
    public DbSet<LargeEntity> LargeEntities { get; set; }
    public DbSet<ComplexEntity> ComplexEntities { get; set; }
}