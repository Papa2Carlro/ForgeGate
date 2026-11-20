using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using ForgeGate.Application.Providers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace ForgeGate.Api.Providers;

public static class ForgeGateAdminAuth
{
    public const string Scheme = "ForgeGateAdmin";
}

public sealed class ForgeGateAdminAuthOptions : AuthenticationSchemeOptions
{
    /// <summary>Lowercase hex SHA-256 of the admin key (config: Admin:ApiKeyDigest). Null/blank disables the admin API.</summary>
    public string? ApiKeyDigest { get; set; }
}

/// <summary>
/// Authenticates the single operator-held admin key (Bearer). The key is never stored; only its
/// SHA-256 digest is configured. With no digest configured every admin request is rejected.
/// </summary>
public sealed class ForgeGateAdminAuthHandler : AuthenticationHandler<ForgeGateAdminAuthOptions>
{
    public ForgeGateAdminAuthHandler(
        IOptionsMonitor<ForgeGateAdminAuthOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.FirstOrDefault();
        if (string.IsNullOrEmpty(header)
            || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var configured = Options.ApiKeyDigest?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(configured))
        {
            return Task.FromResult(AuthenticateResult.Fail("Admin API is not enabled."));
        }

        var token = header["Bearer ".Length..].Trim();
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

        bool matches;
        try
        {
            matches = ApiKeyGenerator.VerifyDigest(digest, configured);
        }
        catch (ArgumentException)
        {
            // Malformed configured digest: treat as "no valid admin key".
            matches = false;
        }

        if (!matches)
        {
            return Task.FromResult(AuthenticateResult.Fail("Invalid admin key."));
        }

        var identity = new ClaimsIdentity(
            new[] { new Claim("ForgeGate:AuthType", ForgeGateAdminAuth.Scheme) },
            ForgeGateAdminAuth.Scheme);
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), ForgeGateAdminAuth.Scheme)));
    }
}
