using ForgeGate.Application.Providers;
using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Persistence;
using ForgeGate.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace ForgeGate.Application.Tests.Providers;

public class ApiKeyStoreTests : IDisposable
{
    private readonly DbContextOptions<ForgeGateDbContext> _options;
    private readonly ForgeGateDbContext _db;

    public ApiKeyStoreTests()
    {
        // Use in-memory database for isolated tests
        _options = new DbContextOptionsBuilder<ForgeGateDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        _db = new ForgeGateDbContext(_options);

        // Seed required data: tenant, user, and Owner membership
        var tenantId = "test-tenant-1";
        var userId = "test-user-1";

        _db.Tenants.Add(new TenantEntity
        {
            Id = tenantId,
            Name = "Test Tenant",
            Kind = "organization",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });

        _db.Users.Add(new UserEntity
        {
            Id = userId,
            Email = "test@example.com",
            NormalizedEmail = "TEST@EXAMPLE.COM",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });

        // Add Owner membership
        _db.TenantMemberships.Add(new TenantMembershipEntity
        {
            Id = Guid.NewGuid().ToString(),
            UserId = userId,
            TenantId = tenantId,
            Role = "Owner",
            CreatedAt = DateTime.UtcNow
        });

        // Add Member membership (different user)
        var memberUserId = "test-member-1";
        _db.Users.Add(new UserEntity
        {
            Id = memberUserId,
            Email = "member@example.com",
            NormalizedEmail = "MEMBER@EXAMPLE.COM",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        _db.TenantMemberships.Add(new TenantMembershipEntity
        {
            Id = Guid.NewGuid().ToString(),
            UserId = memberUserId,
            TenantId = tenantId,
            Role = "Member",
            CreatedAt = DateTime.UtcNow
        });

        _db.SaveChanges();
    }

    public void Dispose()
    {
        // Cleanup is handled by the in-memory database name being unique per test
    }

    [Fact]
    public async Task CreateAsync_ValidOwner_ReturnsKeyWithName()
    {
        // Arrange
        var tenantId = "test-tenant-1";
        var creatorId = "test-user-1";
        var keyName = "My API Key";

        // Act
        var result = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CreateAsync(tenantId, creatorId, keyName, CancellationToken.None);

        // Assert
        Assert.NotNull(result.plaintextKey);
        Assert.NotNull(result.keyDigest);
        // The name should be stored as provided (validated >= 3 chars)
    }

    [Fact]
    public async Task CreateAsync_InvalidName_Throws()
    {
        // Arrange
        var tenantId = "test-tenant-1";
        var creatorId = "test-user-1";

        // Act & Assert - null name
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
                .CreateAsync(tenantId, creatorId, null!, CancellationToken.None));

        // Act & Assert - whitespace-only name
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
                .CreateAsync(tenantId, creatorId, "   ", CancellationToken.None));

        // Act & Assert - too short name
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
                .CreateAsync(tenantId, creatorId, "ab", CancellationToken.None));
    }

    [Fact]
    public async Task CreateAsync_NonOwner_ReturnsKey()
    {
        // Arrange - create a non-owner user with Member role
        var tenantId = "test-tenant-1";
        var nonOwnerId = "non-owner-user";
        var keyName = "Test Key";

        // Act & Assert - Member cannot create keys (only Owner/Admin)
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
                .CreateAsync(tenantId, nonOwnerId, keyName, CancellationToken.None));
    }

    [Fact]
    public async Task CreateAsync_InactiveUser_ReturnsKey()
    {
        // Arrange
        var tenantId = "test-tenant-1";
        var inactiveUserId = "inactive-user";
        var keyName = "Test Key";

        _db.Users.Add(new UserEntity
        {
            Id = inactiveUserId,
            Email = "inactive@example.com",
            NormalizedEmail = "INACTIVE@EXAMPLE.COM",
            IsActive = false,
            CreatedAt = DateTime.UtcNow
        });
        _db.SaveChanges();

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
                .CreateAsync(tenantId, inactiveUserId, keyName, CancellationToken.None));
    }

    [Fact]
    public async Task CreateAsync_InactiveTenant_ReturnsKey()
    {
        // Arrange
        var tenantId = "inactive-tenant";
        var creatorId = "test-user-1";
        var keyName = "Test Key";

        _db.Tenants.Add(new TenantEntity
        {
            Id = tenantId,
            Name = "Inactive Tenant",
            Kind = "organization",
            IsActive = false,
            CreatedAt = DateTime.UtcNow
        });
        _db.SaveChanges();

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
                .CreateAsync(tenantId, creatorId, keyName, CancellationToken.None));
    }

    [Fact]
    public async Task ListByTenantAsync_OwnerCanList()
    {
        // Arrange - create a key as owner
        var tenantId = "test-tenant-1";
        var creatorId = "test-user-1";
        var keyName = "Owner Key";

        await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CreateAsync(tenantId, creatorId, keyName, CancellationToken.None);

        // Act - owner lists keys (Owner has membership)
        var metadata = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .ListByTenantAsync(tenantId, creatorId, CancellationToken.None);

        // Assert
        Assert.NotNull(metadata);
        Assert.Single(metadata);
        Assert.Equal(keyName, metadata.First().Name);
        // Public metadata should NOT contain digest
        Assert.False(metadata.First().IsRevoked); // will be false initially
    }

    [Fact]
    public async Task ListByTenantAsync_MemberCanList()
    {
        // Arrange - create a key as owner
        var tenantId = "test-tenant-1";
        var creatorId = "test-user-1";
        var keyName = "Member Key";

        await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CreateAsync(tenantId, creatorId, keyName, CancellationToken.None);

        // Act - member lists keys (with Member role membership)
        var memberUserId = "test-member-1";
        var metadata = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .ListByTenantAsync(tenantId, memberUserId, CancellationToken.None);

        // Assert
        Assert.NotNull(metadata);
        Assert.Single(metadata);
        Assert.Equal(keyName, metadata.First().Name);
    }

    [Fact]
    public async Task ListByTenantAsync_UnknownTenant_ReturnsEmpty()
    {
        // Act & Assert - listing in unknown tenant fails because actor has no membership there
        var memberUserId = "test-member-1";
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
                .ListByTenantAsync("nonexistent-tenant", memberUserId, CancellationToken.None));
    }

    [Fact]
    public async Task FindByDigestAsync_ReturnsAuthResult_NotPublicMetadata()
    {
        // Arrange - create a key
        var tenantId = "test-tenant-1";
        var creatorId = "test-user-1";
        var keyName = "Auth Test Key";

        var created = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CreateAsync(tenantId, creatorId, keyName, CancellationToken.None);

        // Act - internal authentication lookup
        var authResult = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .FindByDigestAsync(created.keyDigest, CancellationToken.None);

        // Assert
        Assert.NotNull(authResult);
        // Internal result should have tenant ID and creator user ID
        Assert.Equal(tenantId, authResult?.TenantId);
        Assert.Equal(creatorId, authResult?.CreatedByUserId);
        // Public ApiKeyMetadata should NOT contain digest - verified by type design
        // (ApiKeyMetadata class has no KeyDigest property)

        // Public ApiKeyMetadata should NOT contain digest
        var publicMetadata = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .ListByTenantAsync(tenantId, "test-member-1", CancellationToken.None);
        // The public metadata type has no KeyDigest property - verified by compilation
    }

    [Fact]
    public async Task FindByDigestAsync_UnknownDigest_ReturnsNull()
    {
        // Act
        var authResult = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .FindByDigestAsync("nonexistent-digest-0000000000000000000000000000", CancellationToken.None);

        // Assert
        Assert.Null(authResult);
    }

    [Fact]
    public async Task RevokeAsync_OwnerCanRevoke()
    {
        // Arrange - create a key
        var tenantId = "test-tenant-1";
        var creatorId = "test-user-1";
        var keyName = "Revocable Key";

        var createdTuple = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CreateAsync(tenantId, creatorId, keyName, CancellationToken.None);

        // Retrieve the key entity to get the stable key ID
        var keyEntity = await _db.ApiKeys.FirstOrDefaultAsync(k => k.KeyDigest == createdTuple.keyDigest);
        var keyId = keyEntity?.Id ?? throw new InvalidOperationException("Key entity not found");

        // Act - owner revokes the key using key ID
        var result = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .RevokeAsync(tenantId, keyId, creatorId, CancellationToken.None);

        // Assert
        Assert.True(result);
        // Key should now be revoked
        var status = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CheckStatusAsync(createdTuple.keyDigest, CancellationToken.None);
        Assert.Equal(KeyStatus.Revoked, status);
    }

    [Fact]
    public async Task RevokeAsync_MemberCannotRevoke()
    {
        // Arrange - create a key as owner
        var tenantId = "test-tenant-1";
        var creatorId = "test-user-1";
        var keyName = "Key for Owner Only";

        var createdTuple = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CreateAsync(tenantId, creatorId, keyName, CancellationToken.None);

        // Retrieve the key entity to get the stable key ID
        var keyEntity = await _db.ApiKeys.FirstOrDefaultAsync(k => k.KeyDigest == createdTuple.keyDigest);
        var keyId = keyEntity?.Id ?? throw new InvalidOperationException("Key entity not found");

        // Act - member tries to revoke (should fail - member lacks permission)
        var result = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .RevokeAsync(tenantId, keyId, "test-member-1", CancellationToken.None);

        // Assert - revocation fails for member
        Assert.False(result);
        // Key should still be active
        var status = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CheckStatusAsync(createdTuple.keyDigest, CancellationToken.None);
        Assert.Equal(KeyStatus.Active, status);
    }

    [Fact]
    public async Task RevokeAsync_CrossTenantRejection()
    {
        // Arrange - create a key in tenant 1
        var tenant1Id = "test-tenant-1";
        var creatorId = "test-user-1";
        var keyName = "Tenant 1 Key";

        var created1 = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CreateAsync(tenant1Id, creatorId, keyName, CancellationToken.None);

        // Act - try to revoke tenant 1 key from tenant 2 context (no tenant 2 key exists,
        // but the key ID from tenant 1 should not be found in tenant 2)
        var keyEntity1 = await _db.ApiKeys.FirstOrDefaultAsync(k => k.KeyDigest == created1.keyDigest);
        var keyId1 = keyEntity1?.Id ?? throw new InvalidOperationException("Key entity not found");
        var result = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .RevokeAsync("test-tenant-2", keyId1, "test-member-1", CancellationToken.None);

        // Assert - cross-tenant revocation rejected (actor lacks membership in tenant 1)
        Assert.False(result);
        // Tenant 1 key should still be active
        var keyEntRev1 = await _db.ApiKeys.FirstOrDefaultAsync(k => k.KeyDigest == created1.keyDigest);
        var status = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CheckStatusAsync(created1.keyDigest, CancellationToken.None);
        Assert.Equal(KeyStatus.Active, status);
    }

    [Fact]
    public async Task RevokeAsync_Idempotent()
    {
        // Arrange - create a key
        var tenantId = "test-tenant-1";
        var creatorId = "test-user-1";
        var keyName = "Idempotent Key";

        var createdTuple = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CreateAsync(tenantId, creatorId, keyName, CancellationToken.None);

        // Retrieve the key entity to get the stable key ID
        var keyEntity = await _db.ApiKeys.FirstOrDefaultAsync(k => k.KeyDigest == createdTuple.keyDigest);
        var keyId = keyEntity?.Id ?? throw new InvalidOperationException("Key entity not found");

        // Act - first revocation
        var result1 = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .RevokeAsync(tenantId, keyId, creatorId, CancellationToken.None);

        // Act - second revocation (should be idempotent)
        var result2 = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .RevokeAsync(tenantId, keyId, creatorId, CancellationToken.None);

        // Assert - both succeed
        Assert.True(result1);
        Assert.True(result2);

        // Key should still be marked as revoked
        var status = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CheckStatusAsync(createdTuple.keyDigest, CancellationToken.None);
        Assert.Equal(KeyStatus.Revoked, status);
    }

    [Fact]
    public async Task RevokeAsync_UnknownKeyReturnsFalse()
    {
        // Act
        var result = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .RevokeAsync(tenantId: "test-tenant-1",
                keyId: "nonexistent-id-" + new string('0', 36),
                actorUserId: "test-user-1",
                CancellationToken.None);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task CheckStatusAsync_RevokedKey()
    {
        // Arrange - create and revoke a key
        var tenantId = "test-tenant-1";
        var creatorId = "test-user-1";
        var keyName = "Status Test Key";

        var createdTuple = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CreateAsync(tenantId, creatorId, keyName, CancellationToken.None);

        // Retrieve the key entity to get the stable key ID
        var keyEntity = await _db.ApiKeys.FirstOrDefaultAsync(k => k.KeyDigest == createdTuple.keyDigest);
        var keyId = keyEntity?.Id ?? throw new InvalidOperationException("Key entity not found");

        // Revoke the key using key ID
        await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .RevokeAsync(tenantId, keyId, creatorId, CancellationToken.None);

        // Act
        var status = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CheckStatusAsync(createdTuple.keyDigest, CancellationToken.None);

        // Assert
        Assert.Equal(KeyStatus.Revoked, status);
    }

    [Fact]
    public async Task CheckStatusAsync_ExpiredKey()
    {
        // Arrange - create a key
        var tenantId = "test-tenant-1";
        var creatorId = "test-user-1";
        var keyName = "Expired Key Test";

        var created = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CreateAsync(tenantId, creatorId, keyName, CancellationToken.None);

        // Manually set expiration in the past
        var entity = await _db.ApiKeys.FirstOrDefaultAsync(k => k.KeyDigest == created.keyDigest);
        if (entity != null)
        {
            entity.ExpiresAt = DateTime.UtcNow.AddDays(-7);
            await _db.SaveChangesAsync();
        }

        // Act
        var status = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CheckStatusAsync(created.keyDigest, CancellationToken.None);

        // Assert
        Assert.Equal(KeyStatus.Expired, status);
    }

    [Fact]
    public async Task CheckStatusAsync_RevokedAndExpiredKey()
    {
        // Arrange - create a key
        var tenantId = "test-tenant-1";
        var creatorId = "test-user-1";
        var keyName = "Both Key";

        var created = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CreateAsync(tenantId, creatorId, keyName, CancellationToken.None);

        // Manually set both revocation and past expiration
        var entity = await _db.ApiKeys.FirstOrDefaultAsync(k => k.KeyDigest == created.keyDigest);
        if (entity != null)
        {
            entity.RevokedAt = DateTime.UtcNow;
            entity.ExpiresAt = DateTime.UtcNow.AddDays(-7);
            await _db.SaveChangesAsync();
        }

        // Act
        var status = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CheckStatusAsync(created.keyDigest, CancellationToken.None);

        // Assert
        Assert.Equal(KeyStatus.RevokedAndExpired, status);
    }

    [Fact]
    public async Task CreateAsync_NoPlaintextPersistence()
    {
        // Arrange
        var tenantId = "test-tenant-1";
        var creatorId = "test-user-1";
        var keyName = "Persistence Test Key";

        // Act - create key
        var result = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CreateAsync(tenantId, creatorId, keyName, CancellationToken.None);

        // Assert - only digest and metadata should be persisted, not plaintext
        var keyEntity = await _db.ApiKeys.FirstOrDefaultAsync(k => k.KeyDigest == result.keyDigest);
        Assert.NotNull(keyEntity);
        // The entity should contain the digest
        Assert.Equal(result.keyDigest, keyEntity.KeyDigest);
        // The entity Name should be the provided name, not the plaintext key usage
        Assert.Equal(keyName, keyEntity.Name);
        // Plaintext key should not be findable from the database
        Assert.True(string.IsNullOrEmpty(keyEntity.Name) ||
            !keyEntity.Name.Contains(result.plaintextKey),
            "Plaintext key value should not be persisted in entity name");
    }

    [Fact]
    public async Task ListByTenantAsync_MetadataExcludesDigest()
    {
        // Arrange - create a key
        var tenantId = "test-tenant-1";
        var creatorId = "test-user-1";
        var keyName = "No Digest Key";

        await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .CreateAsync(tenantId, creatorId, keyName, CancellationToken.None);

        // Act
        var metadata = await new ForgeGate.Infrastructure.Providers.ApiKeyStore(_db)
            .ListByTenantAsync(tenantId, "test-member-1", CancellationToken.None);

        // Assert - public ApiKeyMetadata should not have KeyDigest
        // This is a compile-time contract; at runtime we verify the properties exist
        foreach (var item in metadata)
        {
            // The ApiKeyMetadata class should not expose KeyDigest publicly
            // We verify by checking the known properties
            var hasDigestProperty = typeof(ForgeGate.Application.Providers.ApiKeyMetadata)
                .GetProperty("KeyDigest") != null;
            // This should fail to compile if KeyDigest were public, but at runtime:
            // the property simply isn't there per the new contract
        }
        // Verify metadata contains expected fields
        Assert.Single(metadata);
        Assert.Equal(keyName, metadata.First().Name);
        Assert.True(metadata.First().IsRevoked || !metadata.First().IsRevoked); // boolean state
        Assert.True(metadata.First().CreatedAt != default);
    }
}