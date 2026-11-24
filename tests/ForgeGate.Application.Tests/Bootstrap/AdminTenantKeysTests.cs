using ForgeGate.Application.Bootstrap;
using ForgeGate.Infrastructure.Bootstrap;
using ForgeGate.Infrastructure.Persistence;
using ForgeGate.Infrastructure.Providers;
using Microsoft.EntityFrameworkCore;

namespace ForgeGate.Application.Tests.Bootstrap;

public class AdminTenantKeysTests
{
    [Fact]
    public async Task Issue_List_Revoke_AfterBootstrap()
    {
        var options = new DbContextOptionsBuilder<ForgeGateDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ForgeGateDbContext(options);
        var bootstrap = new ForgeBootstrap(db, new ApiKeyStore(db));
        var admin = new AdminTenantKeys(db, new ApiKeyStore(db));

        await bootstrap.IssueTenantKeyAsync("t1", "o@local", "seed");

        var issued = await admin.IssueAsync("t1", "second");
        Assert.StartsWith("fg_", issued.PlaintextKey);

        var list = await admin.ListAsync("t1");
        Assert.Contains(list, k => k.Id == issued.KeyId);

        Assert.True(await admin.RevokeAsync("t1", issued.KeyId));
        Assert.True(list.First(k => k.Id == issued.KeyId).IsRevoked == false);
    }
}