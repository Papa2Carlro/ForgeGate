using System.Text.Json.Serialization;
using ForgeGate.Api.Providers;
using ForgeGate.Application.Bootstrap;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ForgeGate.Api.Controllers;

[ApiController]
[Route("admin/v1")]
[Authorize(AuthenticationSchemes = ForgeGateAdminAuth.Scheme)]
public sealed class AdminTenantKeysController : ControllerBase
{
    private readonly IAdminTenantKeys _keys;

    public AdminTenantKeysController(IAdminTenantKeys keys)
        => _keys = keys ?? throw new ArgumentNullException(nameof(keys));

    [HttpGet("tenants/{tenantId}/keys")]
    public async Task<IActionResult> List(string tenantId, CancellationToken cancellationToken)
    {
        try
        {
            var list = await _keys.ListAsync(tenantId, cancellationToken);
            return Ok(new { data = list });
        }
        catch (AdminTenantKeysUnavailableException ex) { return Unavailable(ex); }
        catch (InvalidOperationException ex) { return BadRequest(Err(ex.Message, "bootstrap_required")); }
    }

    [HttpPost("tenants/{tenantId}/keys")]
    public async Task<IActionResult> Create(
        string tenantId, [FromBody] CreateKeyRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name ?? "default";
        if (string.IsNullOrWhiteSpace(name) || name.Length < 3)
            return BadRequest(Err("name must be at least 3 characters", "invalid_name"));

        try
        {
            var issued = await _keys.IssueAsync(tenantId, name.Trim(), cancellationToken);
            return StatusCode(StatusCodes.Status201Created, new CreateKeyResponse
            {
                Id = issued.KeyId,
                Name = issued.Name,
                ApiKey = issued.PlaintextKey
            });
        }
        catch (AdminTenantKeysUnavailableException ex) { return Unavailable(ex); }
        catch (InvalidOperationException ex) { return BadRequest(Err(ex.Message, "bootstrap_required")); }
    }

    [HttpDelete("tenants/{tenantId}/keys/{keyId}")]
    public async Task<IActionResult> Revoke(string tenantId, string keyId, CancellationToken cancellationToken)
    {
        try
        {
            return await _keys.RevokeAsync(tenantId, keyId, cancellationToken) ? NoContent() : NotFound();
        }
        catch (AdminTenantKeysUnavailableException ex) { return Unavailable(ex); }
    }

    private static object Err(string message, string code) => new
    {
        error = new { message, type = "invalid_request_error", code }
    };

    private ObjectResult Unavailable(Exception ex) => StatusCode(StatusCodes.Status503ServiceUnavailable,
        new { error = new { message = ex.Message, type = "api_error", code = "database_unavailable" } });
}

public sealed class CreateKeyRequest
{
    [JsonPropertyName("name")] public string? Name { get; init; }
}

public sealed class CreateKeyResponse
{
    [JsonPropertyName("id")] public required string Id { get; init; }
    [JsonPropertyName("name")] public required string Name { get; init; }
    /// <summary>Plaintext key, returned once.</summary>
    [JsonPropertyName("api_key")] public required string ApiKey { get; init; }
}