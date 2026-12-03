using SmartParking.Identity.Infrastructure.Authentication;

namespace SmartParking.Identity.Tests.UnitTests.Infrastructure;

public class PasswordHasherTests
{
    private readonly PasswordHasher _hasher = new();

    [Fact]
    public void Hash_ShouldReturnBcryptHash()
    {
        var password = "MySecurePassword123!";
        var hash = _hasher.Hash(password);

        hash.Should().NotBeNullOrWhiteSpace();
        hash.Should().StartWith("$2");
    }

    [Fact]
    public void Verify_WithCorrectPassword_ShouldReturnTrue()
    {
        var password = "MySecurePassword123!";
        var hash = _hasher.Hash(password);

        var isValid = _hasher.Verify(password, hash);

        isValid.Should().BeTrue();
    }

    [Fact]
    public void Verify_WithIncorrectPassword_ShouldReturnFalse()
    {
        var password = "MySecurePassword123!";
        var hash = _hasher.Hash(password);

        var isValid = _hasher.Verify("WrongPassword", hash);

        isValid.Should().BeFalse();
    }

    [Fact]
    public void Verify_WithCorruptedHash_ShouldCatchExceptionAndReturnFalse()
    {
        var isValid = _hasher.Verify("password", "invalid_not_a_bcrypt_hash");

        isValid.Should().BeFalse();
    }
}
