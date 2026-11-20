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
    public DbSet<LogicalModelEntity> LogicalModels => Set<LogicalModelEntity>();
    public DbSet<ProviderModelEntity> ProviderModels => Set<ProviderModelEntity>();
    public DbSet<ActivityEventEntity> ActivityEvents => Set<ActivityEventEntity>();
    public DbSet<TenantPolicyEntity> TenantPolicies => Set<TenantPolicyEntity>();
    public DbSet<UserEntity> Users => Set<UserEntity>();
    public DbSet<TenantEntity> Tenants => Set<TenantEntity>();
    public DbSet<TenantMembershipEntity> TenantMemberships => Set<TenantMembershipEntity>();
    public DbSet<ApiKeyEntity> ApiKeys => Set<ApiKeyEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ProviderEntity>(entity =>
        {
            entity.ToTable("providers");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("provider_id").IsRequired().HasMaxLength(256).HasColumnType("text");
            entity.Property(e => e.Name).HasColumnName("name").IsRequired().HasMaxLength(512).HasColumnType("text");
        });

        modelBuilder.Entity<LogicalModelEntity>(entity =>
        {
            entity.ToTable("logical_models");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("logical_model_id").IsRequired().HasMaxLength(256);
            entity.Property(e => e.CanonicalName).HasColumnName("canonical_name").IsRequired().HasMaxLength(512);
        });

        modelBuilder.Entity<ProviderModelEntity>(entity =>
        {
            entity.ToTable("provider_models");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("provider_model_id").IsRequired().HasMaxLength(256);
            entity.Property(e => e.ProviderId).HasColumnName("provider_id").IsRequired().HasMaxLength(256);
            entity.Property(e => e.ProviderNativeModelId).HasColumnName("provider_native_model_id").IsRequired().HasMaxLength(512);
            entity.Property(e => e.LogicalModelId).HasColumnName("logical_model_id").HasMaxLength(256);

            entity.HasIndex(e => new { e.ProviderId, e.ProviderNativeModelId }).IsUnique();

            entity.HasOne<ProviderEntity>()
                .WithMany()
                .HasForeignKey(e => e.ProviderId)
                .HasPrincipalKey(p => p.Id)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<LogicalModelEntity>()
                .WithMany()
                .HasForeignKey(e => e.LogicalModelId)
                .HasPrincipalKey(l => l.Id)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ActivityEventEntity>(entity =>
        {
            entity.ToTable("activity_events");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").IsRequired().HasMaxLength(256).HasColumnType("text");
            entity.Property(e => e.OccurredAt).HasColumnName("occurred_at").IsRequired();
            entity.Property(e => e.ActivityType).HasColumnName("activity_type").IsRequired();
            entity.Property(e => e.ProviderId).HasColumnName("provider_id").HasMaxLength(256).HasColumnType("text");
            entity.Property(e => e.ProviderModelId).HasColumnName("provider_model_id").HasMaxLength(256).HasColumnType("text");
            entity.Property(e => e.CorrelationId).HasColumnName("correlation_id").HasMaxLength(256).HasColumnType("text");
            entity.Property(e => e.Success).HasColumnName("success").IsRequired();
            entity.Property(e => e.TenantId).HasColumnName("tenant_id").HasMaxLength(256).HasColumnType("text");
            entity.Property(e => e.Detail).HasColumnName("detail").HasMaxLength(512).HasColumnType("text");
            entity.HasIndex(e => e.OccurredAt);
            entity.HasIndex(e => new { e.TenantId, e.OccurredAt });
        });

        modelBuilder.Entity<TenantPolicyEntity>(entity =>
        {
            entity.ToTable("tenant_policies");
            entity.HasKey(e => e.TenantId);
            entity.Property(e => e.TenantId).HasColumnName("tenant_id").IsRequired().HasMaxLength(256).HasColumnType("text");
            entity.Property(e => e.AllowedModels).HasColumnName("allowed_models").HasColumnType("text[]");
            entity.Property(e => e.MaxConcurrentRequests).HasColumnName("max_concurrent_requests");
            entity.Property(e => e.RequestsPerMinute).HasColumnName("requests_per_minute");
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();
        });

        modelBuilder.Entity<UserEntity>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("user_id").IsRequired().HasMaxLength(256).HasColumnType("text");
            entity.Property(e => e.Email).HasColumnName("email").IsRequired().HasMaxLength(512).HasColumnType("text");
            entity.Property(e => e.NormalizedEmail).HasColumnName("normalized_email").IsRequired().HasMaxLength(512).HasColumnType("text");
            entity.Property(e => e.IsActive).IsRequired();
            entity.Property(e => e.CreatedAt).IsRequired();

            entity.HasIndex(e => e.NormalizedEmail).IsUnique();
        });

        modelBuilder.Entity<TenantEntity>(entity =>
        {
            entity.ToTable("tenants");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("tenant_id").IsRequired().HasMaxLength(256).HasColumnType("text");
            entity.Property(e => e.Name).IsRequired().HasMaxLength(512).HasColumnType("text");
            entity.Property(e => e.Kind).IsRequired().HasMaxLength(64).HasColumnType("text");
            entity.Property(e => e.IsActive).IsRequired();
            entity.Property(e => e.CreatedAt).IsRequired();
        });

        modelBuilder.Entity<TenantMembershipEntity>(entity =>
        {
            entity.ToTable("tenant_memberships");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("membership_id").IsRequired().HasMaxLength(256).HasColumnType("text");
            entity.Property(e => e.UserId).IsRequired().HasMaxLength(256).HasColumnType("text");
            entity.Property(e => e.TenantId).IsRequired().HasMaxLength(256).HasColumnType("text");
            entity.Property(e => e.Role).IsRequired().HasMaxLength(32).HasColumnType("text");
            entity.Property(e => e.CreatedAt).IsRequired();

            entity.HasIndex(e => new { e.TenantId, e.UserId }).IsUnique();

            entity.HasOne<UserEntity>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<TenantEntity>()
                .WithMany()
                .HasForeignKey(e => e.TenantId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ApiKeyEntity>(entity =>
        {
            entity.ToTable("api_keys");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").IsRequired().HasMaxLength(256).HasColumnType("text");
            entity.Property(e => e.TenantId).IsRequired().HasMaxLength(256).HasColumnName("tenant_id").HasColumnType("text");
            entity.Property(e => e.Name).IsRequired().HasMaxLength(512).HasColumnName("name").HasColumnType("text");
            entity.Property(e => e.KeyDigest).IsRequired().HasMaxLength(64).HasColumnName("key_digest").HasColumnType("text");
            entity.Property(e => e.CreatedAt).IsRequired().HasColumnName("created_at").HasColumnType("timestamp with time zone");
            entity.Property(e => e.ExpiresAt).HasColumnName("expires_at").HasColumnType("timestamp with time zone");
            entity.Property(e => e.RevokedAt).HasColumnName("revoked_at").HasColumnType("timestamp with time zone");
            entity.Property(e => e.CreatedByUserId).IsRequired().HasMaxLength(256).HasColumnName("created_by_user_id").HasColumnType("text");

            entity.HasIndex(e => e.KeyDigest).IsUnique();
            entity.HasIndex(e => e.TenantId);

            entity.HasOne<TenantEntity>()
                .WithMany()
                .HasForeignKey(e => e.TenantId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<UserEntity>()
                .WithMany()
                .HasForeignKey(e => e.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
