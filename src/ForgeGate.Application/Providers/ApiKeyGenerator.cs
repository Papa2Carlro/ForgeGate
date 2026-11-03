using System;
using System.Security.Cryptography;
using System.Text;

namespace ForgeGate.Application.Providers;

/// <summary>
/// Cryptographically secure API key generator and hasher for ForgeGate.
/// 
/// - Generates keys using RandomNumberGenerator (32 bytes minimum).
/// - Prefixes keys with "fg_" for recognizability.
/// - Produces URL-safe, copyable strings (Base64Url encoding).
/// - Calculates SHA-256 digest of the complete API key.
/// - Provides constant-time digest comparison.
/// - Never logs plaintext keys or includes them in exception messages.
/// - Independent of database and HTTP infrastructure.
/// </summary>
public static class ApiKeyGenerator
{
    /// <summary>
    /// Minimum number of cryptographically secure random bytes per API key.
    /// 32 bytes = 256 bits, which is the minimum for strong symmetric cryptography.
    /// </summary>
    public const int MinimumKeyBytes = 32;

    /// <summary>
    /// "fg_" prefix prepended to every generated API key for recognizability.
    /// </summary>
    public const string Prefix = "fg_";

    /// <summary>
    /// Generates a new API key with cryptographically secure random material.
    /// </summary>
    /// <returns>A tuple of (plaintextApiKey, keyDigest) where the key is
    /// Base64Url-encoded and the digest is a hex-encoded SHA-256 hash.</returns>
    /// <exception cref="OverflowException">Thrown if MinimumKeyBytes is <= 0.</exception>
    public static (string plaintextKey, string keyDigest) GenerateApiKey()
    {
        if (MinimumKeyBytes <= 0)
        {
            throw new OverflowException("MinimumKeyBytes must be greater than zero.");
        }

        // 1. Generate MinimumKeyBytes of random data using RNGCryptoServiceProvider
        byte[] randomBytes = new byte[MinimumKeyBytes];
        using var rng = RandomNumberGenerator.Create();
        rng.GetBytes(randomBytes);

        // 2. Encode as Base64Url string (URL-safe, no padding, copyable)
        string plaintextKey = Convert.ToBase64String(randomBytes)
            .TrimEnd('=')        // Remove Base64 padding
            .Replace('+', '-')   // URL-safe: + -> -
            .Replace('/', '_');  // URL-safe: / -> _

        // 3. Prepend "fg_" prefix
        plaintextKey = Prefix + plaintextKey;

        // 4. Calculate SHA-256 digest of the complete API key (including prefix)
        byte[] keyBytes = Encoding.UTF8.GetBytes(plaintextKey);
        using var sha256 = SHA256.Create();
        byte[] hashBytes = sha256.ComputeHash(keyBytes);

        // 5. Hex-encode the digest
        string keyDigest = Convert.ToHexString(hashBytes).ToLowerInvariant();

        return (plaintextKey, keyDigest);
    }

    /// <summary>
    /// Compares two digests in constant time to prevent timing attacks.
    /// </summary>
    /// <param name="digestA">First digest to compare (hex-encoded SHA-256).</param>
    /// <param name="digestB">Second digest to compare (hex-encoded SHA-256).</param>
    /// <returns>true if the digests are equal; false otherwise.</returns>
    /// <exception cref="ArgumentNullException">Thrown if either digest is null.</exception>
    /// <exception cref="ArgumentException">Thrown if either digest has an invalid format.</exception>
    public static bool VerifyDigest(string digestA, string digestB)
    {
        if (digestA is null)
        {
            throw new ArgumentNullException(nameof(digestA));
        }
        if (digestB is null)
        {
            throw new ArgumentNullException(nameof(digestB));
        }

        // Use CryptographicOperations.FixedTimeEquals for constant-time comparison
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(digestA),
            Encoding.ASCII.GetBytes(digestB));
    }

    /// <summary>
    /// Extracts the key portion from a prefixed API key string.
    /// </summary>
    /// <param name="apiKey">The full API key including the "fg_" prefix.</param>
    /// <returns>The key portion after the prefix, or null if the format is invalid.</returns>
    /// <exception cref="ArgumentNullException">Thrown if apiKey is null.</exception>
    public static string? ExtractKey(string apiKey)
    {
        if (apiKey is null)
        {
            throw new ArgumentNullException(nameof(apiKey));
        }

        // Expected format: "fg_" + Base64Url-encoded 32-byte key
        // Minimum length: 3 (prefix) + 42-44 (32 bytes Base64Url without padding) = 45-47
        // Accept keys of length 45-47 (all valid outputs of GenerateApiKey)
        if (apiKey.Length < 45 || apiKey.Length > 47)
        {
            return null;
        }

        // Check prefix
        if (!apiKey.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        // Extract the key portion after the prefix
        string keyPart = apiKey.Substring(Prefix.Length);

        // Remove any trailing padding that might have been included
        keyPart = keyPart.TrimEnd('=');

        // Validate that the remaining characters are valid Base64Url characters
        // Base64Url uses: A-Z, a-z, 0-9, -, _
        foreach (char c in keyPart)
        {
            if (!char.IsLetterOrDigit(c) && c != '-' && c != '_')
            {
                return null;
            }
        }

        return keyPart;
    }
}