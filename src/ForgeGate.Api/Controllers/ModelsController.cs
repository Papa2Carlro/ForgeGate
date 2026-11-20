using System.Text.Json.Serialization;
using ForgeGate.Application.Tenants;
using ForgeGate.Infrastructure.Routing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace ForgeGate.Api.Controllers;

/// <summary>
/// OpenAI-compatible model listing. Returns the logical models that have at least one enabled
/// route, filtered by the authenticated tenant's allowlist (same exact-match rule as chat).
/// </summary>
[ApiController]
[Route("v1")]
[Authorize(AuthenticationSchemes = "ForgeGateApiKey")]
public sealed class ModelsController : ControllerBase
{
    private readonly IOptions<RoutingConfiguration> _routing;
    private readonly ITenantPolicyProvider _policies;

    public ModelsController(IOptions<RoutingConfiguration> routing, ITenantPolicyProvider policies)
    {
        _routing = routing ?? throw new ArgumentNullException(nameof(routing));
        _policies = policies ?? throw new ArgumentNullException(nameof(policies));
    }

    [HttpGet("models")]
    [ProducesResponseType(typeof(OpenAIModelList), StatusCodes.Status200OK)]
    public IActionResult ListModels()
    {
        var tenantId = User.FindFirst("ForgeGate:TenantId")?.Value;
        var allowed = string.IsNullOrEmpty(tenantId) ? null : _policies.Get(tenantId).AllowedModels;

        var routes = _routing.Value.Routes ?? Array.Empty<ConfiguredRoute>();
        var ids = routes
            .Where(r => r.Enabled && r.ModelRoute != null && r.ModelRoute.Enabled)
            .Select(r => r.ModelRoute.LogicalModelId.Value)
            .Distinct(StringComparer.Ordinal)
            .Where(id => allowed == null || allowed.Contains(id))
            .OrderBy(id => id, StringComparer.Ordinal)
            .Select(id => new OpenAIModel { Id = id })
            .ToList();

        return Ok(new OpenAIModelList { Data = ids });
    }
}

public sealed class OpenAIModelList
{
    [JsonPropertyName("object")]
    public string Object { get; init; } = "list";

    [JsonPropertyName("data")]
    public required IReadOnlyList<OpenAIModel> Data { get; init; }
}

public sealed class OpenAIModel
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("object")]
    public string Object { get; init; } = "model";

    [JsonPropertyName("created")]
    public long Created { get; init; }

    [JsonPropertyName("owned_by")]
    public string OwnedBy { get; init; } = "forgegate";
}
