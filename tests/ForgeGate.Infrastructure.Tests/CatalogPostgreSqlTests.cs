using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Persistence;
using ForgeGate.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;
using System;

namespace ForgeGate.Infrastructure.Tests;

public class CatalogPostgreSqlTests
{
    private static ForgeGateDbContext CreatePostgreSqlContext()
    {
        var databaseUrl = Environment.GetEnvironmentVariable("FORGEGATE_TEST_DATABASE_URL");

        if (string.IsNullOrWhiteSpace(databaseUrl))
        {
            throw new InvalidOperationException(
                "Environment variable 'FORGEGATE_TEST_DATABASE_URL' is not set or is empty/whitespace. " +
                "This variable is required to run PostgreSQL integration tests. " +
                "Set it to a valid Npgsql connection string before running tests.");
        }

        EnsureAttestationAvailable();

        var options = new DbContextOptionsBuilder<ForgeGateDbContext>()
            .UseNpgsql(databaseUrl)
            .Options;
        return new ForgeGateDbContext(options);
    }

    private static void EnsureAttestationAvailable()
    {
        // Independent attestation is not yet implemented — block execution before
        // any DbContext creation, connection opening, or SQL execution.
        // This fail-closed gate ensures tests cannot run without proper attestation guarantees.
        throw new InvalidOperationException(
            "PostgreSQL integration tests are blocked until independent attestation " +
            "of the target PostgreSQL session is implemented. " +
            "Set up the required attestation guarantees before running these tests.");
    }

    [Fact]
    public void ProviderModelUniqueConstraint_RealPostgreSql()
    {
        var suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
        using var ctx = CreatePostgreSqlContext();
        ctx.Database.Migrate();
        var provId = "pg-prov-" + suffix;
        var pm1 = "pg-pm-" + suffix + "-a";
        ctx.Providers.Add(new ProviderEntity { Id = provId, Name = "P" });
        ctx.SaveChanges();
        ctx.ProviderModels.Add(new ProviderModelEntity
        { Id = pm1, ProviderId = provId, ProviderNativeModelId = "n-1" });
        ctx.SaveChanges();
        var pm2 = "pg-pm-" + suffix + "-b";
        ctx.ProviderModels.Add(new ProviderModelEntity
        { Id = pm2, ProviderId = provId, ProviderNativeModelId = "n-1" });
        Assert.Throws<DbUpdateException>(() => ctx.SaveChanges());
    }

    [Fact]
    public void LogicalModelDelete_SetNull_RealPostgreSql()
    {
        var suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
        using var ctx = CreatePostgreSqlContext();
        ctx.Database.Migrate();
        var provId = "pg-prov-" + suffix;
        var lmId = "pg-lm-" + suffix;
        var pmId = "pg-pm-" + suffix;
        ctx.Providers.Add(new ProviderEntity { Id = provId, Name = "P" });
        ctx.LogicalModels.Add(new LogicalModelEntity { Id = lmId, CanonicalName = "C" });
        ctx.SaveChanges();
        ctx.ProviderModels.Add(new ProviderModelEntity
        { Id = pmId, ProviderId = provId, ProviderNativeModelId = "n-2", LogicalModelId = lmId });
        ctx.SaveChanges();
        using (var deleteCtx = CreatePostgreSqlContext())
        {
            var lm = deleteCtx.LogicalModels.First(e => e.Id == lmId);
            deleteCtx.LogicalModels.Remove(lm);
            deleteCtx.SaveChanges();
        }
        using var readCtx = CreatePostgreSqlContext();
        var pm = readCtx.ProviderModels.First(e => e.Id == pmId);
        Assert.Null(pm.LogicalModelId);
    }

    [Fact]
    public void ProviderDelete_Restrict_RealPostgreSql()
    {
        var suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
        using var ctx = CreatePostgreSqlContext();
        ctx.Database.Migrate();
        var provId = "pg-prov-" + suffix;
        var pmId = "pg-pm-" + suffix;
        ctx.Providers.Add(new ProviderEntity { Id = provId, Name = "P" });
        ctx.SaveChanges();
        ctx.ProviderModels.Add(new ProviderModelEntity
        { Id = pmId, ProviderId = provId, ProviderNativeModelId = "n-3" });
        ctx.SaveChanges();
        using (var deleteCtx = CreatePostgreSqlContext())
        {
            var prov = deleteCtx.Providers.First(e => e.Id == provId);
            deleteCtx.Providers.Remove(prov);
            Assert.Throws<DbUpdateException>(() => deleteCtx.SaveChanges());
        }
        using var verifyCtx = CreatePostgreSqlContext();
        Assert.NotNull(verifyCtx.Providers.FirstOrDefault(e => e.Id == provId));
        Assert.NotNull(verifyCtx.ProviderModels.FirstOrDefault(e => e.Id == pmId));
    }
}
