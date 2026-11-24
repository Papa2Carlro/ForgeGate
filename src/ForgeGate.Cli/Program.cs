using ForgeGate.Application.Bootstrap;
using ForgeGate.Application.Providers;
using ForgeGate.Infrastructure.Bootstrap;
using ForgeGate.Infrastructure.Persistence;
using ForgeGate.Infrastructure.Providers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

static int Usage()
{
    Console.Error.WriteLine("""
        ForgeGate CLI — local database setup

        Usage:
          dotnet run --project src/ForgeGate.Cli -- migrate
          dotnet run --project src/ForgeGate.Cli -- bootstrap [--tenant ID] [--email EMAIL] [--key-name NAME]

        Connection: FORGEGATE_DATABASE_URL or ConnectionStrings__ForgeGate (see .env.example).
        """);
    return 1;
}

static string? ResolveConnection(IConfiguration config) =>
    config.GetConnectionString("ForgeGate")
    ?? Environment.GetEnvironmentVariable("FORGEGATE_DATABASE_URL");

if (args.Length == 0)
    return Usage();

var configuration = new ConfigurationBuilder()
    .SetBasePath(Directory.GetCurrentDirectory())
    .AddJsonFile("src/ForgeGate.Api/appsettings.json", optional: true)
    .AddEnvironmentVariables()
    .Build();

var connection = ResolveConnection(configuration);
if (string.IsNullOrWhiteSpace(connection))
{
    Console.Error.WriteLine("No database connection. Set FORGEGATE_DATABASE_URL or ConnectionStrings__ForgeGate.");
    return 2;
}

var services = new ServiceCollection();
services.AddDbContext<ForgeGateDbContext>(o => o.UseNpgsql(connection));
services.AddScoped<IApiKeyStore, ApiKeyStore>();
services.AddScoped<IForgeBootstrap, ForgeBootstrap>();

await using var provider = services.BuildServiceProvider();

var command = args[0].ToLowerInvariant();
var bootstrap = provider.GetRequiredService<IForgeBootstrap>();

try
{
    switch (command)
    {
        case "migrate":
            await bootstrap.ApplyMigrationsAsync();
            Console.WriteLine("Database migrations applied.");
            return 0;

        case "bootstrap":
        {
            var tenantId = "default";
            var email = "owner@local";
            var keyName = "default";
            for (var i = 1; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--tenant" when i + 1 < args.Length:
                        tenantId = args[++i];
                        break;
                    case "--email" when i + 1 < args.Length:
                        email = args[++i];
                        break;
                    case "--key-name" when i + 1 < args.Length:
                        keyName = args[++i];
                        break;
                    default:
                        return Usage();
                }
            }

            await bootstrap.ApplyMigrationsAsync();
            var result = await bootstrap.IssueTenantKeyAsync(tenantId, email, keyName);

            Console.WriteLine($"tenant_id={result.TenantId} (created={result.TenantCreated})");
            Console.WriteLine($"user_id={result.UserId} (created={result.UserCreated})");
            Console.WriteLine($"key_id={result.KeyId}");
            Console.WriteLine();
            Console.WriteLine("API key (shown once — store securely):");
            Console.WriteLine(result.PlaintextApiKey);
            return 0;
        }

        default:
            return Usage();
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 3;
}