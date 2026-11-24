namespace ForgeGate.Application.Bootstrap;

public sealed record BootstrapResult(
    string TenantId,
    string UserId,
    string KeyId,
    string PlaintextApiKey,
    bool TenantCreated,
    bool UserCreated);

/// <summary>One-time local setup: schema migrate + tenant/user/membership + first API key.</summary>
public interface IForgeBootstrap
{
    Task ApplyMigrationsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Ensures an active tenant with an Owner user, then issues a new <c>fg_...</c> key.
    /// Idempotent for tenant/user creation; always creates a new key when invoked.
    /// </summary>
    Task<BootstrapResult> IssueTenantKeyAsync(
        string tenantId,
        string email,
        string keyName = "default",
        CancellationToken cancellationToken = default);
}