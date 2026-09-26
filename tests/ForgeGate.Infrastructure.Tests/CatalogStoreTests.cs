using ForgeGate.Application.Providers;
using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Persistence.Stores;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ForgeGate.Infrastructure.Tests;

public class CatalogStoreTests
{
    private static ForgeGate.Infrastructure.Persistence.ForgeGateDbContext CreateInMemoryContext()
    {
        var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<ForgeGate.Infrastructure.Persistence.ForgeGateDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ForgeGate.Infrastructure.Persistence.ForgeGateDbContext(options);
    }

    [Fact]
    public void LogicalModelStore_CreateAndReadById()
    {
        using var ctx = CreateInMemoryContext();
        var store = new LogicalModelStore(ctx);
        var model = new LogicalModel { Id = LogicalModelId.From("lm-store-1"), CanonicalName = "Test" };
        store.Create(model);
        var found = store.FindById(LogicalModelId.From("lm-store-1"));
        Assert.NotNull(found);
        Assert.Equal("Test", found!.CanonicalName);
    }

    [Fact]
    public void LogicalModelStore_FindByCanonicalName()
    {
        using var ctx = CreateInMemoryContext();
        var store = new LogicalModelStore(ctx);
        store.Create(new LogicalModel { Id = LogicalModelId.From("lm-c-1"), CanonicalName = "Canonical" });
        var found = store.FindByCanonicalName("Canonical");
        Assert.NotNull(found);
    }

    [Fact]
    public void ProviderModelStore_CreateAndLookupByIdentity()
    {
        using var ctx = CreateInMemoryContext();
        var store = new ProviderModelStore(ctx);
        ctx.Providers.Add(new ForgeGate.Infrastructure.Persistence.Entities.ProviderEntity { Id = "prov-s-1", Name = "P" });
        ctx.SaveChanges();
        var model = new ProviderModel { Id = ProviderModelId.From("pm-s-1"), ProviderId = ProviderId.From("prov-s-1"), ProviderNativeModelId = "native-1" };
        store.Create(model);
        var found = store.FindByIdentity(ProviderId.From("prov-s-1"), "native-1");
        Assert.NotNull(found);
    }

    [Fact]
    public void ProviderModelStore_UpdateAndListByProvider()
    {
        using var ctx = CreateInMemoryContext();
        var store = new ProviderModelStore(ctx);
        ctx.Providers.Add(new ForgeGate.Infrastructure.Persistence.Entities.ProviderEntity { Id = "prov-s-2", Name = "P" });
        ctx.SaveChanges();
        store.Create(new ProviderModel { Id = ProviderModelId.From("pm-s-2"), ProviderId = ProviderId.From("prov-s-2"), ProviderNativeModelId = "n-2" });
        var list = store.ListByProvider(ProviderId.From("prov-s-2"));
        Assert.Single(list);
    }

    [Fact]
    public void ProviderModelStore_NullLogicalModelId_RoundTrip()
    {
        using var ctx = CreateInMemoryContext();
        var store = new ProviderModelStore(ctx);
        ctx.Providers.Add(new ForgeGate.Infrastructure.Persistence.Entities.ProviderEntity { Id = "prov-s-3", Name = "P" });
        ctx.SaveChanges();
        store.Create(new ProviderModel { Id = ProviderModelId.From("pm-s-3"), ProviderId = ProviderId.From("prov-s-3"), ProviderNativeModelId = "n-3", LogicalModelId = null });
        var found = store.FindByIdentity(ProviderId.From("prov-s-3"), "n-3");
        Assert.NotNull(found);
        Assert.Null(found!.LogicalModelId);
    }
}
