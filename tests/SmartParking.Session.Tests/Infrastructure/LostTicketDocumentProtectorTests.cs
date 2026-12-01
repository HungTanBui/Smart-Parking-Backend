using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using SmartParking.Session.Infrastructure.Security;

namespace SmartParking.Session.Tests.Infrastructure;

/// <summary>Verifies authenticated encryption for lost-ticket document images.</summary>
public sealed class LostTicketDocumentProtectorTests
{
    /// <summary>Builds configuration with test-only generated keys.</summary>
    /// <param name="active">Optional active key bytes.</param><param name="alternate">Optional alternate key bytes.</param>
    /// <returns>Encryption configuration.</returns>
    private static IConfiguration Configuration(byte[]? active = null, byte[]? alternate = null)
    {
        active ??= RandomNumberGenerator.GetBytes(32);
        alternate ??= RandomNumberGenerator.GetBytes(32);
        return new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["LostTicketDocuments:ActiveKeyId"] = "active",
            ["LostTicketDocuments:Keys:active"] = Convert.ToBase64String(active),
            ["LostTicketDocuments:Keys:alternate"] = Convert.ToBase64String(alternate)
        }).Build();
    }

    /// <summary>Encrypts then decrypts the original image bytes.</summary>
    [Fact]
    public void EncryptThenDecrypt_ReturnsOriginalBytes()
    {
        var protector = new AesGcmLostTicketDocumentProtector(Configuration());
        var bytes = new byte[] { 0xff, 0xd8, 0xff, 1, 2, 3 };
        protector.Decrypt(protector.Encrypt(bytes), protector.ActiveKeyId).Should().Equal(bytes);
    }

    /// <summary>Rejects a modified authentication tag and ciphertext.</summary>
    [Fact]
    public void Decrypt_WhenTagOrCiphertextChanges_ThrowsCryptographicException()
    {
        var protector = new AesGcmLostTicketDocumentProtector(Configuration());
        var encrypted = protector.Encrypt(new byte[] { 1, 2, 3, 4 });
        var changedTag = encrypted.ToArray(); changedTag[12] ^= 1;
        var changedCiphertext = encrypted.ToArray(); changedCiphertext[^1] ^= 1;
        Action badTag = () => protector.Decrypt(changedTag, protector.ActiveKeyId);
        Action badCiphertext = () => protector.Decrypt(changedCiphertext, protector.ActiveKeyId);
        badTag.Should().Throw<CryptographicException>();
        badCiphertext.Should().Throw<CryptographicException>();
    }

    /// <summary>Rejects decryption with a different configured key.</summary>
    [Fact]
    public void Decrypt_WithWrongKey_FailsAuthentication()
    {
        var protector = new AesGcmLostTicketDocumentProtector(Configuration());
        var encrypted = protector.Encrypt(new byte[] { 5, 6 });
        Action act = () => protector.Decrypt(encrypted, "alternate");
        act.Should().Throw<CryptographicException>();
    }

    /// <summary>Uses a fresh nonce for each encryption of identical bytes.</summary>
    [Fact]
    public void EncryptingSameBytesTwice_ProducesDifferentPayloads()
    {
        var protector = new AesGcmLostTicketDocumentProtector(Configuration());
        var bytes = new byte[] { 1, 2, 3 };
        protector.Encrypt(bytes).Should().NotEqual(protector.Encrypt(bytes));
    }
}
