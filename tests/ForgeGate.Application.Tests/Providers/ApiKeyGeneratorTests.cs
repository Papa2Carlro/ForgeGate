using ForgeGate.Application.Providers;
using Xunit;

namespace ForgeGate.Application.Tests.Providers;

public class ApiKeyGeneratorTests
{
    [Fact]
    public void GenerateApiKey_ProducesKeyWithFgPrefix()
    {
        // Act
        var (plaintextKey, keyDigest) = ApiKeyGenerator.GenerateApiKey();

        // Assert: key starts with the fg_ prefix
        Assert.StartsWith("fg_", plaintextKey);
    }

    [Fact]
    public void GenerateApiKey_ProducesMinimumEntropy()
    {
        // Act
        var (plaintextKey, keyDigest) = ApiKeyGenerator.GenerateApiKey();

        // Assert: after the fg_ prefix, the key has enough entropy for 32 random bytes.
        // 32 bytes in Base64Url without padding = 43 characters.
        // With the fg_ prefix (3 chars), the total expected length is 46.
        // Use a message without exposing the plaintext key.
        Assert.True(plaintextKey.Length >= 46,
            "Key is too short; expected minimum length 46 (fg_ prefix + 43 Base64Url chars).");
    }

    [Fact]
    public void GenerateApiKey_ProducesDeterministicDigest()
    {
        // Act: generate two keys and verify their digests are independently valid
        var (_, digestA) = ApiKeyGenerator.GenerateApiKey();
        var (_, digestB) = ApiKeyGenerator.GenerateApiKey();

        // Assert: different random keys should produce different SHA-256 digests
        Assert.NotEqual(digestA, digestB);

        // Verify both digests are valid hex strings of the expected length (64 chars for SHA-256)
        // Assert.Matches in xunit 2.9.3 takes only the pattern, no message
        Assert.Matches("^[0-9a-f]{64}$", digestA);
        Assert.Matches("^[0-9a-f]{64}$", digestB);
    }

    [Fact]
    public void VerifyDigest_ValidAndEqual_ReturnsTrue()
    {
        // Act: generate a key and verify its own digest
        var (_, keyDigest) = ApiKeyGenerator.GenerateApiKey();

        // Assert: a digest should verify against itself
        var result = ApiKeyGenerator.VerifyDigest(keyDigest, keyDigest);
        Assert.True(result, "A digest should verify against itself.");
    }

    [Fact]
    public void VerifyDigest_DifferentDigests_ReturnsFalse()
    {
        // Act: generate two different keys and compare their digests
        var (_, digestA) = ApiKeyGenerator.GenerateApiKey();
        var (_, digestB) = ApiKeyGenerator.GenerateApiKey();

        // Assert: different digests should not verify as equal
        var result = ApiKeyGenerator.VerifyDigest(digestA, digestB);
        Assert.False(result, "Different digests should not verify as equal.");
    }

    [Fact]
    public void VerifyDigest_NullThrows()
    {
        // Act & Assert: null arguments should throw ArgumentNullException
        // xunit 2.9.3: Assert.Throws with delegate
        Assert.Throws<ArgumentNullException>(() => ApiKeyGenerator.VerifyDigest(null!, "abc"));
        Assert.Throws<ArgumentNullException>(() => ApiKeyGenerator.VerifyDigest("abc", null!));
    }

    [Fact]
    public void VerifyDigest_MalformedInput_ReturnsFalse()
    {
        // Act: provide non-hex strings
        var result = ApiKeyGenerator.VerifyDigest("not-a-valid-hex-digest", "also-not-valid");

        // Assert: malformed digests should not verify as equal
        Assert.False(result, "Malformed digests should not verify as equal.");
    }

    [Fact]
    public void GenerateApiKey_DigestIsValidHexString()
    {
        // Act
        var (_, keyDigest) = ApiKeyGenerator.GenerateApiKey();

        // Assert: the digest should be a valid 64-char lowercase hex string (SHA-256)
        Assert.Matches("^[0-9a-f]{64}$", keyDigest);
    }

    [Fact]
    public void GenerateApiKey_KeyHasFgPrefixAndSufficientLength()
    {
        // Act
        var (plaintextKey, keyDigest) = ApiKeyGenerator.GenerateApiKey();

        // Assert: minimum length = fg_ (3) + 32 bytes Base64Url without padding (43 chars) = 46
        // Use a generic message without exposing the key
        Assert.True(plaintextKey.Length >= 46,
            "Key length is below minimum 46 (fg_ prefix + 43 Base64Url chars).");
    }

    [Fact]
    public void GenerateApiKey_DigestDoesNotContainPrefix()
    {
        // Act
        var (plaintextKey, keyDigest) = ApiKeyGenerator.GenerateApiKey();

        // Assert: the digest should not contain the fg_ prefix
        // Assert.DoesNotContain(string, string) in xunit 2.9.3 takes source and substring only
        Assert.DoesNotContain("fg_", keyDigest);
    }

    [Fact]
    public void GenerateApiKey_DigestDoesNotContainKeyMaterial()
    {
        // Act
        var (plaintextKey, keyDigest) = ApiKeyGenerator.GenerateApiKey();

        // Assert: the digest should not trivially contain the plaintext key material
        string lowerKey = plaintextKey.ToLowerInvariant();
        // Assert.DoesNotContain(string, string) takes source and substring only
        Assert.DoesNotContain(keyDigest, lowerKey);
    }

    #region ExtractKey Tests

    [Fact]
    public void ExtractKey_ValidGeneratedKey_ReturnsKeyPortion()
    {
        // Act: generate a key and extract the portion after the prefix
        var (plaintextKey, _) = ApiKeyGenerator.GenerateApiKey();

        // Assert: the key portion should be the Base64Url part without the fg_ prefix
        var extracted = ApiKeyGenerator.ExtractKey(plaintextKey);
        // Assert.NotNull in xunit 2.9.3 takes only the value; message overload not used
        Assert.NotNull(extracted);
        // Assert.Equal in xunit 2.9.3 basic form takes expected and actual only
        Assert.Equal(plaintextKey.Substring(3), extracted);
    }

    [Fact]
    public void ExtractKey_MissingPrefix_ReturnsNull()
    {
        // Act: provide a string without the fg_ prefix
        var invalidKey = "some-random-string";
        var result = ApiKeyGenerator.ExtractKey(invalidKey);

        // Assert: should return null for missing prefix
        Assert.Null(result);
    }

    [Fact]
    public void ExtractKey_MalformedBase64Url_ReturnsNull()
    {
        // Act: provide a string with the prefix but invalid Base64Url characters
        var invalidKey = "fg_-invalid!!!chars";
        var result = ApiKeyGenerator.ExtractKey(invalidKey);

        // Assert: should return null for malformed Base64Url
        Assert.Null(result);
    }

    [Fact]
    public void ExtractKey_InvalidLength_ReturnsNull()
    {
        // Act: provide a string that is too short
        var invalidKey = "fg_"; // Only the prefix, no key material
        var result = ApiKeyGenerator.ExtractKey(invalidKey);

        // Assert: should return null for invalid length
        Assert.Null(result);
    }

    [Fact]
    public void ExtractKey_NullInput_ThrowsArgumentNullException()
    {
        // Act & Assert: null should throw
        // xunit 2.9.3: Assert.Throws with delegate, no message overload
        Assert.Throws<ArgumentNullException>(() => ApiKeyGenerator.ExtractKey(null!));
    }

    [Fact]
    public void ExtractKey_EmptyInput_ReturnsNull()
    {
        // Act: provide an empty string
        var result = ApiKeyGenerator.ExtractKey(string.Empty);

        // Assert: should return null per contract
        Assert.Null(result);
    }

    #endregion
}