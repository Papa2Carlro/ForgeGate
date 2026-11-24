using ForgeGate.Application.Bootstrap;
using ForgeGate.Infrastructure.Bootstrap;
using ForgeGate.Infrastructure.Persistence;
using ForgeGate.Infrastructure.Providers;
using Microsoft.EntityFrameworkCore;

namespace ForgeGate.Application.Tests.Bootstrap;

public class ForgeBootstrapTests
{
    [Fact]
    public async Task IssueTenantKey_CreatesTenantUserAndKey_IsIdempotentForIdentity()
    {
        var options = new DbContextOptionsBuilder<ForgeGateDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ForgeGateDbContext(options);
        var svc = new ForgeBootstrap(db, new ApiKeyStore(db));

        var first = await svc.IssueTenantKeyAsync("t1", "a@example.com", "primary");
        Assert.True(first.TenantCreated);
        Assert.True(first.UserCreated);
        Assert.StartsWith("fg_", first.PlaintextApiKey);

        var second = await svc.IssueTenantKeyAsync("t1", "a@example.com", "secondary");
        Assert.False(second.TenantCreated);
        Assert.False(second.UserCreated);
        Assert.NotEqual(first.PlaintextApiKey, second.PlaintextApiKey);
        Assert.Equal(2, db.ApiKeys.Count(k => k.TenantId == "t1"));
    }
}