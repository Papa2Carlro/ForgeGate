using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Persistence;
using ForgeGate.Infrastructure.Persistence.Entities;
using ForgeGate.Infrastructure.Persistence.Mapping;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ForgeGate.Infrastructure.Tests;

public class ProviderPersistenceTests
{
    private static ForgeGateDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<ForgeGateDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        return new ForgeGateDbContext(options);
    }

    [Fact]
    public void CanPersistAndRetrieveProvider()
    {
        using var ctx = CreateInMemoryContext();

        var provider = new Provider
        {
            Id = ProviderId.From("prov-1"),
            Name = "Test Provider"
        };

        var entity = provider.ToEntity();
        ctx.Providers.Add(entity);
        ctx.SaveChanges();

        var retrieved = ctx.Providers.FirstOrDefault(e => e.Id == "prov-1");
        Assert.NotNull(retrieved);
        Assert.Equal("Test Provider", retrieved!.Name);

        var domain = retrieved.ToDomain();
        Assert.Equal("prov-1", domain.Id.Value);
        Assert.Equal("Test Provider", domain.Name);
    }
}
