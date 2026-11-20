using System.Text.Json.Serialization;
using ForgeGate.Application.Tenants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ForgeGate.Api.Controllers;

/// <summary>
/// Usage of the authenticated tenant, aggregated from activity events. Tenants only ever see
/// their own data; the tenant comes from the API key, never from the request.
/// </summary>
[ApiController]
[Route("v1")]
[Authorize(AuthenticationSchemes = "ForgeGateApiKey")]
public sealed class UsageController : ControllerBase
{
    public static readonly TimeSpan DefaultPeriod = TimeSpan.FromHours(24);
    public static readonly TimeSpan MaxPeriod = TimeSpan.FromDays(90);

    private readonly IActivityUsageReader _reader;

    public UsageController(IActivityUsageReader reader)
        => _reader = reader ?? throw new ArgumentNullException(nameof(reader));

    [HttpGet("usage")]
    [ProducesResponseType(typeof(UsageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(OpenAIErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetUsage(
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        CancellationToken cancellationToken)
    {
        var tenantId = User.FindFirst("ForgeGate:TenantId")?.Value;
        if (string.IsNullOrEmpty(tenantId))
            return StatusCode(StatusCodes.Status403Forbidden, Error("Tenant could not be determined", "authorization_error", null, "tenant_unknown"));

        var end = to ?? DateTimeOffset.UtcNow;
        var start = from ?? end - DefaultPeriod;

        if (start >= end)
            return BadRequest(Error("'from' must be earlier than 'to'", "invalid_request_error", "from", "invalid_period"));
        if (end - start > MaxPeriod)
            return BadRequest(Error($"Period must not exceed {(int)MaxPeriod.TotalDays} days", "invalid_request_error", "from", "period_too_long"));

        var groups = await _reader.GetGroupsAsync(tenantId, start, end, cancellationToken);
        var s = UsageSummaryBuilder.Build(groups);

        return Ok(new UsageResponse
        {
            From = start,
            To = end,
            ProviderAttempts = s.ProviderAttempts,
            SuccessfulAttempts = s.SuccessfulAttempts,
            FailedAttempts = s.FailedAttempts,
            ByModel = s.ByModel.Select(b => new UsageBucketDto { Key = b.Key, Attempts = b.Attempts, Failures = b.Failures }).ToList(),
            ByProvider = s.ByProvider.Select(b => new UsageBucketDto { Key = b.Key, Attempts = b.Attempts, Failures = b.Failures }).ToList(),
            FailuresByCategory = s.FailuresByCategory,
            AgentGuard = new GuardUsageDto
            {
                Allow = s.Guard.Allow,
                Deny = s.Guard.Deny,
                ApprovalRequired = s.Guard.ApprovalRequired,
                PipelineFailed = s.Guard.PipelineFailed
            }
        });
    }

    private static OpenAIErrorResponse Error(string message, string type, string? param, string code) => new()
    {
        Error = new OpenAIError { Message = message, Type = type, Param = param, Code = code }
    };
}

public sealed class UsageResponse
{
    [JsonPropertyName("from")] public DateTimeOffset From { get; init; }
    [JsonPropertyName("to")] public DateTimeOffset To { get; init; }
    [JsonPropertyName("provider_attempts")] public int ProviderAttempts { get; init; }
    [JsonPropertyName("successful_attempts")] public int SuccessfulAttempts { get; init; }
    [JsonPropertyName("failed_attempts")] public int FailedAttempts { get; init; }
    [JsonPropertyName("by_model")] public required IReadOnlyList<UsageBucketDto> ByModel { get; init; }
    [JsonPropertyName("by_provider")] public required IReadOnlyList<UsageBucketDto> ByProvider { get; init; }
    [JsonPropertyName("failures_by_category")] public required IReadOnlyDictionary<string, int> FailuresByCategory { get; init; }
    [JsonPropertyName("agent_guard")] public required GuardUsageDto AgentGuard { get; init; }
}

public sealed class UsageBucketDto
{
    [JsonPropertyName("key")] public required string Key { get; init; }
    [JsonPropertyName("attempts")] public int Attempts { get; init; }
    [JsonPropertyName("failures")] public int Failures { get; init; }
}

public sealed class GuardUsageDto
{
    [JsonPropertyName("allow")] public int Allow { get; init; }
    [JsonPropertyName("deny")] public int Deny { get; init; }
    [JsonPropertyName("approval_required")] public int ApprovalRequired { get; init; }
    [JsonPropertyName("pipeline_failed")] public int PipelineFailed { get; init; }
}
