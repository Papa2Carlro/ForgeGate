using System.Text.Json.Serialization;
using ForgeGate.Api.Providers;
using ForgeGate.Application.Tenants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ForgeGate.Api.Controllers;

/// <summary>
/// Operator API for per-tenant policy overrides. A stored policy replaces the configuration
/// policy for that tenant; deleting it reverts to configuration. Requires the admin key.
/// </summary>
[ApiController]
[Route("admin/v1")]
[Authorize(AuthenticationSchemes = ForgeGateAdminAuth.Scheme)]
public sealed class AdminTenantPolicyController : ControllerBase
{
    private readonly ITenantPolicyStore _store;
    private readonly ITenantPolicyProvider _effective;
    private readonly ITenantPolicyCache? _cache;

    public AdminTenantPolicyController(
        ITenantPolicyStore store,
        ITenantPolicyProvider effective,
        ITenantPolicyCache? cache = null)
    {
        _store = store;
        _effective = effective;
        _cache = cache;
    }

    [HttpGet("tenant-policies")]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        try
        {
            var all = await _store.ListAsync(cancellationToken);
            return Ok(new { data = all.Select(kv => TenantPolicyDto.From(kv.Key, kv.Value, stored: true)).ToList() });
        }
        catch (TenantPolicyStoreUnavailableException ex) { return Unavailable(ex); }
    }

    [HttpGet("tenants/{tenantId}/policy")]
    public async Task<IActionResult> Get(string tenantId, CancellationToken cancellationToken)
    {
        try
        {
            var stored = await _store.GetAsync(tenantId, cancellationToken);
            return stored != null
                ? Ok(TenantPolicyDto.From(tenantId, stored, stored: true))
                : Ok(TenantPolicyDto.From(tenantId, _effective.Get(tenantId), stored: false));
        }
        catch (TenantPolicyStoreUnavailableException ex) { return Unavailable(ex); }
    }

    [HttpPut("tenants/{tenantId}/policy")]
    public async Task<IActionResult> Put(
        string tenantId, [FromBody] TenantPolicyRequest request, CancellationToken cancellationToken)
    {
        var policy = new TenantPolicy
        {
            AllowedModels = request.AllowedModels == null
                ? null
                : new HashSet<string>(request.AllowedModels, StringComparer.Ordinal),
            MaxConcurrentRequests = request.MaxConcurrentRequests,
            RequestsPerMinute = request.RequestsPerMinute
        };

        var error = TenantPolicyValidator.Validate(tenantId, policy);
        if (error != null)
            return BadRequest(new { error = new { message = error, type = "invalid_request_error", code = "invalid_policy" } });

        try
        {
            await _store.UpsertAsync(tenantId, policy, cancellationToken);
        }
        catch (TenantPolicyStoreUnavailableException ex) { return Unavailable(ex); }

        _cache?.Invalidate();
        return Ok(TenantPolicyDto.From(tenantId, policy, stored: true));
    }

    [HttpDelete("tenants/{tenantId}/policy")]
    public async Task<IActionResult> Delete(string tenantId, CancellationToken cancellationToken)
    {
        try
        {
            var removed = await _store.DeleteAsync(tenantId, cancellationToken);
            _cache?.Invalidate();
            return removed ? NoContent() : NotFound();
        }
        catch (TenantPolicyStoreUnavailableException ex) { return Unavailable(ex); }
    }

    private ObjectResult Unavailable(Exception ex) => StatusCode(StatusCodes.Status503ServiceUnavailable,
        new { error = new { message = ex.Message, type = "api_error", code = "database_unavailable" } });
}

public sealed class TenantPolicyRequest
{
    [JsonPropertyName("allowed_models")] public List<string>? AllowedModels { get; init; }
    [JsonPropertyName("max_concurrent_requests")] public int? MaxConcurrentRequests { get; init; }
    [JsonPropertyName("requests_per_minute")] public int? RequestsPerMinute { get; init; }
}

public sealed class TenantPolicyDto
{
    [JsonPropertyName("tenant_id")] public required string TenantId { get; init; }
    [JsonPropertyName("stored")] public bool Stored { get; init; }
    [JsonPropertyName("allowed_models")] public IReadOnlyList<string>? AllowedModels { get; init; }
    [JsonPropertyName("max_concurrent_requests")] public int? MaxConcurrentRequests { get; init; }
    [JsonPropertyName("requests_per_minute")] public int? RequestsPerMinute { get; init; }

    public static TenantPolicyDto From(string tenantId, TenantPolicy p, bool stored) => new()
    {
        TenantId = tenantId,
        Stored = stored,
        AllowedModels = p.AllowedModels?.OrderBy(m => m, StringComparer.Ordinal).ToList(),
        MaxConcurrentRequests = p.MaxConcurrentRequests,
        RequestsPerMinute = p.RequestsPerMinute
    };
}
