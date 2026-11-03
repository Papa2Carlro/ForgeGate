using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using System;
using System.Globalization;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Threading;
using System.Threading.Tasks;

using ForgeGate.Application.Providers;

namespace ForgeGate.Api.Providers;

/// <summary>
/// ASP.NET Core authentication handler for ForgeGate API keys.
/// </summary>
public sealed class ForgeGateApiKeyAuthHandler : AuthenticationHandler<ForgeGateApiKeyAuthOptions>
{
    private readonly IApiKeyStore _apiKeyStore;
    private readonly IForgeGateTenantStore _tenantStore;

    /// <summary>
    /// Constructor required by ASP.NET Core DI for AuthenticationHandler<TOptions>.
    /// Resolves dependencies from OptionsMonitor and logger factory.
    /// </summary>
    /// <param name="options">Options monitor for the authentication scheme.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="encoder">URL encoder instance.</param>
    /// <param name="apiKeyStore">The internal API key store for digest lookup.</param>
    /// <param name="tenantStore">The tenant activity store.</param>
    public ForgeGateApiKeyAuthHandler(
        IOptionsMonitor<ForgeGateApiKeyAuthOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IApiKeyStore apiKeyStore,
        IForgeGateTenantStore tenantStore)
        : base(options, logger, encoder)
    {
        _apiKeyStore = apiKeyStore;
        _tenantStore = tenantStore;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // 1. Read the Authorization header
        var authorizationHeader = Request.Headers.Authorization.FirstOrDefault();

        if (string.IsNullOrEmpty(authorizationHeader))
        {
            return AuthenticateResult.NoResult();
        }

        // 2. Accept only the Bearer scheme with an fg_-prefixed key
        if (!authorizationHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var token = authorizationHeader.Substring("Bearer ".Length).Trim();

        // 3. Validate the complete key format: must start with fg_ prefix
        if (string.IsNullOrWhiteSpace(token) || !token.StartsWith("fg_", StringComparison.Ordinal))
        {
            return AuthenticateResult.Fail("Invalid API key format: missing fg_ prefix.");
        }

        // 4. Extract the Base64Url key portion (after fg_ prefix)
        var base64KeyPart = token.Substring(3); // Remove fg_ prefix

        // 5. Validate Base64Url format and compute digest
        //    using the same approach as ApiKeyGenerator: hash the complete plaintext key
        //    (fg_ + base64url portion) without decoding the payload.
        try
        {
            // Validate Base64Url characters manually
            var normalized = base64KeyPart
                .Replace('-', '+')
                .Replace('_', '/');

            // Add padding to make length a multiple of 4
            var padding = 4 - (normalized.Length % 4);
            if (padding < 4)
            {
                normalized += new string('=', padding);
            }

            // Check for valid Base64Url characters: A-Z, a-z, 0-9, +, /, =
            foreach (char c in normalized)
            {
                if (!char.IsLetterOrDigit(c) && c != '+' && c != '/' && c != '=')
                {
                    return AuthenticateResult.Fail("Invalid API key format: could not decode Base64Url payload.");
                }
            }

            // Compute SHA-256 of the complete plaintext key (fg_ + base64url portion)
            // This matches ApiKeyGenerator which hashes the complete key string including prefix
            // Remove trailing padding for the hash computation to match generator output
            var keyWithoutPadding = base64KeyPart.TrimEnd('=');
            var fullPlaintextKey = "fg_" + keyWithoutPadding;
            using var sha256 = System.Security.Cryptography.SHA256.Create();
            var hashBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(fullPlaintextKey));
            var keyDigest = Convert.ToHexString(hashBytes).ToLowerInvariant();

            // 5. Look up the digest using the existing internal API key store
            ApiKeyAuthResult? authResult;
            try
            {
                authResult = await _apiKeyStore.FindByDigestAsync(keyDigest, CancellationToken.None);
            }
            catch
            {
                // Log and reject - never expose internal errors
                Logger.LogWarning("Error looking up API key digest during authentication");
                return AuthenticateResult.Fail("Authentication error. Please try again.");
            }

            // 6. Reject unknown keys
            if (authResult == null)
            {
                return AuthenticateResult.Fail("Unknown API key.");
            }

            // 7. Reject revoked keys
            if (authResult.RevokedAt.HasValue)
            {
                return AuthenticateResult.Fail("API key has been revoked.");
            }

            // 8. Reject expired keys
            if (authResult.ExpiresAt.HasValue && authResult.ExpiresAt.Value < DateTime.UtcNow)
            {
                return AuthenticateResult.Fail("API key has expired.");
            }

            // 9. Reject keys belonging to inactive tenants
            if (!await _tenantStore.IsTenantActiveAsync(authResult.TenantId, CancellationToken.None))
            {
                return AuthenticateResult.Fail("API key belongs to an inactive tenant.");
            }

            // 10. Create a ClaimsPrincipal with authentication claims
            // Note: Do NOT include Owner, Admin, Member role claims - this authenticates
            // a tenant gateway request, not a human user.
            // Note: Do NOT include plaintext key or digest in claims - they are internal only.
            // Use the actual key entity Id, not the creator user identity.
            var claims = new[]
            {
                new Claim("ForgeGate:TenantId", authResult.TenantId),
                new Claim("ForgeGate:KeyId", authResult.Id),
                new Claim("ForgeGate:AuthType", "ForgeGateApiKey"),
            };

            var identity = new ClaimsIdentity(claims, "ForgeGateApiKey");
            var principal = new ClaimsPrincipal(identity);

            var ticket = new AuthenticationTicket(principal, "ForgeGateApiKey");

            return AuthenticateResult.Success(ticket);
        }
        catch
        {
            return AuthenticateResult.Fail("Invalid API key format.");
        }
    }
}

/// <summary>
/// Options for the ForgeGate API key authentication handler.
/// </summary>
public sealed class ForgeGateApiKeyAuthOptions : AuthenticationSchemeOptions
{
    public ForgeGateApiKeyAuthOptions()
    {
    }
}
