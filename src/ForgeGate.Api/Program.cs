using ForgeGate.Api.Providers;
using ForgeGate.Application.Chat;
using ForgeGate.Application.Chat.Execution;
using ForgeGate.Application.Chat.Providers;
using ForgeGate.Application.Providers;
using ForgeGate.Application.Chat.Routing.Resolution;
using ForgeGate.Application.Chat.Routing.Health;
using ForgeGate.Application.Chat.Routing.Capacity;
using ForgeGate.Application.Chat.Routing.Eligibility;
using ForgeGate.Application.Chat.Streaming;
using ForgeGate.Application.AgentGuard;
using ForgeGate.Domain.AgentGuard;
using ForgeGate.Infrastructure.Providers;
using ForgeGate.Infrastructure.Providers.OpenAICompatible;
using ForgeGate.Infrastructure.Providers.XKiro;
using ForgeGate.Application.Observability;
using ForgeGate.Infrastructure.Routing;
using Microsoft.Extensions.Configuration;
using OpenTelemetry.Metrics;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var metricsEnabled = builder.Configuration.GetValue("Observability:MetricsEnabled", false);
if (metricsEnabled)
{
    builder.Services.AddOpenTelemetry()
        .WithMetrics(m =>
        {
            m.AddAspNetCoreInstrumentation();
            m.AddMeter(ForgeGateMetrics.MeterName);
            m.AddPrometheusExporter();
        });
}

// Add services
builder.Services.AddControllers();
builder.Services.AddAuthorization();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Add EF Core PostgreSQL
builder.Services.AddDbContext<ForgeGate.Infrastructure.Persistence.ForgeGateDbContext>(options =>
{
    var connectionString = builder.Configuration.GetConnectionString("ForgeGate")
        ?? Environment.GetEnvironmentVariable("FORGEGATE_DATABASE_URL");
    if (!string.IsNullOrWhiteSpace(connectionString))
    {
        options.UseNpgsql(connectionString);
    }
});

// Add API key authentication stores (scoped to match the scoped DbContext)
builder.Services.AddScoped<IApiKeyStore, ApiKeyStore>();
builder.Services.AddScoped<IForgeGateTenantStore, TenantStore>();

// Activity events + retention (365-day policy). The cleanup runs in the background only when a
// database is configured, and can be disabled with Retention:ActivityCleanupEnabled=false.
builder.Services.AddScoped<IActivityStore, ForgeGate.Infrastructure.Persistence.Stores.ActivityStore>();
builder.Services.AddScoped<IRetentionService, RetentionService>();

var databaseConfigured = !string.IsNullOrWhiteSpace(
    builder.Configuration.GetConnectionString("ForgeGate")
    ?? Environment.GetEnvironmentVariable("FORGEGATE_DATABASE_URL"));
// Chat activity events (provider attempts, Agent Guard decisions): persisted only with a database.
if (!databaseConfigured)
{
    builder.Services.AddSingleton<ForgeGate.Application.Tenants.IActivityUsageReader,
        ForgeGate.Application.Tenants.EmptyActivityUsageReader>();
    builder.Services.AddScoped<ForgeGate.Application.Bootstrap.IAdminTenantKeys,
        ForgeGate.Application.Bootstrap.UnavailableAdminTenantKeys>();
}

if (databaseConfigured)
{
    builder.Services.AddScoped<ForgeGate.Application.Tenants.IActivityUsageReader,
        ForgeGate.Infrastructure.Persistence.Stores.ActivityUsageReader>();
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddScoped<ForgeGate.Application.Chat.Activity.IChatActivityRecorder,
        ForgeGate.Api.Hosting.HttpChatActivityRecorder>();
    builder.Services.AddScoped<ForgeGate.Application.Bootstrap.IAdminTenantKeys,
        ForgeGate.Infrastructure.Bootstrap.AdminTenantKeys>();

    builder.Services.AddHttpClient<XKiroProviderCatalog>();
    builder.Services.AddScoped<IProviderCatalog, XKiroProviderCatalog>();
    builder.Services.AddScoped<IProviderModelStore, ForgeGate.Infrastructure.Persistence.Stores.ProviderModelStore>();
    builder.Services.AddScoped<IProviderCatalogIngestionService, ProviderCatalogIngestionService>();

    if (builder.Configuration.GetValue("Catalog:IngestionEnabled", false))
    {
        var providers = builder.Configuration.GetSection("Catalog:IngestionProviders").Get<string[]>()
            ?? new[] { "xkiro" };
        var ingestHours = builder.Configuration.GetValue("Catalog:IngestionIntervalHours", 24.0);
        var runOnStartup = builder.Configuration.GetValue("Catalog:IngestionRunOnStartup", true);
        builder.Services.AddHostedService(sp => new ForgeGate.Api.Hosting.CatalogIngestionHostedService(
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<ILogger<ForgeGate.Api.Hosting.CatalogIngestionHostedService>>(),
            providers,
            TimeSpan.FromHours(ingestHours),
            runOnStartup));
    }
}

if (databaseConfigured && builder.Configuration.GetValue("Retention:ActivityCleanupEnabled", true))
{
    var cleanupHours = builder.Configuration.GetValue("Retention:ActivityCleanupIntervalHours", 24.0);
    builder.Services.AddHostedService(sp => new ForgeGate.Api.Hosting.ActivityRetentionHostedService(
        sp.GetRequiredService<IServiceScopeFactory>(),
        sp.GetRequiredService<ILogger<ForgeGate.Api.Hosting.ActivityRetentionHostedService>>(),
        TimeSpan.FromHours(cleanupHours)));
}

// Register the ForgeGate API key authentication scheme.
// Endpoints explicitly select it via [Authorize(AuthenticationSchemes = "ForgeGateApiKey")].
builder.Services.AddAuthentication()
    .AddScheme<ForgeGateApiKeyAuthOptions, ForgeGateApiKeyAuthHandler>(
        "ForgeGateApiKey",
        _ => { })
    // Operator admin key (SHA-256 digest in Admin:ApiKeyDigest / env Admin__ApiKeyDigest).
    // Without a digest the admin API rejects every request.
    .AddScheme<ForgeGateAdminAuthOptions, ForgeGateAdminAuthHandler>(
        ForgeGateAdminAuth.Scheme,
        o => o.ApiKeyDigest = builder.Configuration["Admin:ApiKeyDigest"]);

// Add HTTP client for provider adapters. Concrete adapters are registered exclusively
// through typed clients and resolved explicitly by IProviderResolver.
builder.Services.AddHttpClient<OpenAIChatCompletionProvider>();
builder.Services.AddHttpClient<XKiroChatCompletionProvider>();
builder.Services.AddHttpClient<OpenAIStreamingChatCompletionProvider>();
builder.Services.AddScoped<IProviderResolver, ProviderResolver>();

// Configure routing
builder.Services.Configure<RoutingConfiguration>(builder.Configuration.GetSection("Routing"));

// Add Application services
builder.Services.AddSingleton<IRouteHealthStateProvider, InMemoryRouteHealthStateProvider>();
builder.Services.AddScoped<IRouteHealthFeedback, RouteHealthFeedback>();
builder.Services.AddScoped<IRouteEligibilityEvaluator, RouteOperationalEligibilityEvaluator>(sp =>
    new RouteOperationalEligibilityEvaluator(
        new HardRouteEligibilityEvaluator(),
        sp.GetRequiredService<IRouteHealthStateProvider>()));
builder.Services.AddScoped<IRouteHealthRanker, RouteHealthRanker>();
builder.Services.AddSingleton<IRouteCapacityCoordinator, InMemoryRouteCapacityCoordinator>();
builder.Services.AddSingleton<IRouteCapacityStateProvider>(sp => (IRouteCapacityStateProvider)sp.GetRequiredService<IRouteCapacityCoordinator>());
builder.Services.AddScoped<IRouteResolver, ConfiguredRouteResolver>(sp =>
    new ConfiguredRouteResolver(
        sp.GetRequiredService<IOptions<RoutingConfiguration>>(),
        sp.GetRequiredService<IRouteEligibilityEvaluator>(),
        sp.GetRequiredService<IRouteHealthRanker>(),
        sp.GetRequiredService<IRouteCapacityStateProvider>()));
builder.Services.AddScoped<ChatExecutionService>();
builder.Services.AddScoped<IChatCompletionOrchestrator, ChatCompletionOrchestrator>();
builder.Services.AddScoped<IStreamingChatCompletionOrchestrator, StreamingChatCompletionOrchestrator>();
builder.Services.AddSingleton<ICapabilityRegistry, InMemoryCapabilityRegistry>();
builder.Services.AddScoped<IActionIntentNormalizer, BasicActionIntentNormalizer>();
builder.Services.AddScoped<ICapabilityTranslator, BasicCapabilityTranslator>();
builder.Services.AddScoped<IPolicyEvaluator, BasicPolicyEvaluator>();
builder.Services.AddScoped<ILayer3Evaluator, BasicLayer3Evaluator>();
builder.Services.AddScoped<IAgentGuard, AgentGuardService>();

// Per-tenant policy (opt-in per tenant; tenants without a policy are unrestricted).
// Base policy from configuration:
//   Tenants:<tenantId>:AllowedModels = [logical model ids], Tenants:<tenantId>:MaxConcurrentRequests = n (>= 1),
//   Tenants:<tenantId>:RequestsPerMinute = n (>= 1, sliding 60s window).
// With a database, overrides managed through the admin API (tenant_policies) take precedence per
// tenant and are cached for Admin:PolicyCacheSeconds (default 30).
var configPolicies = new Dictionary<string, ForgeGate.Application.Tenants.TenantPolicy>();
foreach (var tenant in builder.Configuration.GetSection("Tenants").GetChildren())
{
    var models = tenant.GetSection("AllowedModels").Get<string[]>();
    configPolicies[tenant.Key] = new ForgeGate.Application.Tenants.TenantPolicy
    {
        AllowedModels = models == null ? null : new HashSet<string>(models, StringComparer.Ordinal),
        MaxConcurrentRequests = tenant.GetValue<int?>("MaxConcurrentRequests"),
        RequestsPerMinute = tenant.GetValue<int?>("RequestsPerMinute")
    };
}
var configPolicyProvider = new ForgeGate.Application.Tenants.StaticTenantPolicyProvider(configPolicies);

if (databaseConfigured)
{
    var cacheSeconds = builder.Configuration.GetValue("Admin:PolicyCacheSeconds", 30.0);
    builder.Services.AddScoped<ForgeGate.Application.Tenants.ITenantPolicyStore,
        ForgeGate.Infrastructure.Persistence.Stores.TenantPolicyStore>();
    builder.Services.AddSingleton(sp => new ForgeGate.Application.Tenants.CachedTenantPolicyProvider(
        configPolicyProvider,
        () =>
        {
            using var scope = sp.GetRequiredService<IServiceScopeFactory>().CreateScope();
            return scope.ServiceProvider
                .GetRequiredService<ForgeGate.Application.Tenants.ITenantPolicyStore>().LoadAll();
        },
        TimeSpan.FromSeconds(cacheSeconds),
        onLoadFailure: ex => sp.GetRequiredService<ILoggerFactory>()
            .CreateLogger("ForgeGate.TenantPolicy")
            .LogWarning(ex, "Failed to load tenant policies; using the previous snapshot")));
    builder.Services.AddSingleton<ForgeGate.Application.Tenants.ITenantPolicyProvider>(
        sp => sp.GetRequiredService<ForgeGate.Application.Tenants.CachedTenantPolicyProvider>());
    builder.Services.AddSingleton<ForgeGate.Application.Tenants.ITenantPolicyCache>(
        sp => sp.GetRequiredService<ForgeGate.Application.Tenants.CachedTenantPolicyProvider>());
}
else
{
    builder.Services.AddSingleton<ForgeGate.Application.Tenants.ITenantPolicyStore,
        ForgeGate.Application.Tenants.UnavailableTenantPolicyStore>();
    builder.Services.AddSingleton<ForgeGate.Application.Tenants.ITenantPolicyProvider>(configPolicyProvider);
}
builder.Services.AddSingleton<ForgeGate.Application.Tenants.ITenantAccessGate,
    ForgeGate.Application.Tenants.InMemoryTenantAccessGate>();
builder.Services.AddSingleton<ForgeGate.Application.Providers.ILogicalModelMapping>(_ =>
{
    var section = builder.Configuration.GetSection("Catalog:LogicalModelMap");
    var map = new Dictionary<string, IReadOnlyDictionary<string, string>>();
    foreach (var provider in section.GetChildren())
    {
        map[provider.Key] = provider.GetChildren()
            .Where(c => !string.IsNullOrWhiteSpace(c.Value))
            .ToDictionary(c => c.Key, c => c.Value!);
    }
    return new ForgeGate.Application.Providers.StaticLogicalModelMapping(map);
});
// Correction loop budget (opt-in). 0 or missing = disabled; negative values fail at startup.
// Recommended range: 1-5 (see Docs/decisions/correction-loop-framework.md).
builder.Services.AddSingleton(new ForgeGate.Application.Chat.Correction.CorrectionBudget(
    builder.Configuration.GetValue<int?>("AgentGuard:CorrectionBudget") ?? 0));

var app = builder.Build();

// Dev convenience only — never enable by default in production.
if (databaseConfigured && app.Configuration.GetValue("Database:AutoMigrate", false))
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<ForgeGate.Infrastructure.Persistence.ForgeGateDbContext>()
        .Database.Migrate();
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Opt-in diagnostics for the Session Resolver investigation (off by default).
if (app.Configuration.GetValue<bool>("Diagnostics:LogRequestMetadata"))
{
    app.UseMiddleware<ForgeGate.Api.Diagnostics.RequestMetadataDiagnosticsMiddleware>();
}

// Echo the correlation id (also stored on activity events) so clients can quote it in reports.
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        context.Response.Headers["X-Request-Id"] = context.TraceIdentifier;
        return Task.CompletedTask;
    });
    await next();
});

if (app.Configuration.GetValue("Observability:MetricsEnabled", false))
    app.UseMiddleware<ForgeGate.Api.Hosting.ChatMetricsMiddleware>();

app.UseAuthentication();
app.UseAuthorization();

// Map controllers
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

if (app.Configuration.GetValue("Observability:MetricsEnabled", false))
    app.MapPrometheusScrapingEndpoint();

app.Run();

// Needed for WebApplicationFactory in test projects
public partial class Program { }
