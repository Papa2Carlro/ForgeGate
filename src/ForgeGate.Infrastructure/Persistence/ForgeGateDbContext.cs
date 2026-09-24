using ForgeGate.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace ForgeGate.Infrastructure.Persistence;

public sealed class ForgeGateDbContext : DbContext
{
    public ForgeGateDbContext(DbContextOptions<ForgeGateDbContext> options)
        : base(options)
    {
    }

    public DbSet<ProviderEntity> Providers => Set<ProviderEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ProviderEntity>(entity =>
        {
            entity.ToTable("providers");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("provider_id").IsRequired().HasMaxLength(256);
            entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(512);
        });
    }
}
