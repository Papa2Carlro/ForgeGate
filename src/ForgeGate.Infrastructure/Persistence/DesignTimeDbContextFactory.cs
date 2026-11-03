using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ForgeGate.Infrastructure.Persistence;

public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ForgeGateDbContext>
{
    public ForgeGateDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<ForgeGateDbContext>();
        optionsBuilder.UseNpgsql("Host=localhost;Database=forgegate;Username=forgegate;Password=forgegate_dev");
        return new ForgeGateDbContext(optionsBuilder.Options);
    }
}
