using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Constants;

namespace SmartParking.Identity.Tests.UnitTests.Domain;

public class UserTests
{
    [Fact]
    public void Create_WithValidParameters_ShouldInitializePropertiesCorrectly()
    {
        // Arrange
        var email = "user@example.com";
        var password = "hashed_password_123";
        var fullName = "Nguyen Van A";
        var phone = "0901234567";
        var roleId = Roles.UserId;
        var avatar = "https://example.com/avatar.jpg";

        // Act
        var user = User.Create(email, password, fullName, phone, roleId, avatar);

        // Assert
        user.UserId.Should().NotBeEmpty();
        user.Email.Should().Be(email);
        user.Password.Should().Be(password);
        user.FullName.Should().Be(fullName);
        user.PhoneNumber.Should().Be(phone);
        user.RoleId.Should().Be(roleId);
        user.Status.Should().BeTrue();
        user.AvatarUrl.Should().Be(avatar);
        user.IsEmailVerified.Should().BeFalse();
        user.HasPassword.Should().BeTrue();
        user.GoogleSubject.Should().BeNull();
        user.CreatedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void CreateFromGoogle_ShouldSetEmailVerifiedAndNullPassword()
    {
        // Arrange
        var email = "googleuser@gmail.com";
        var fullName = "Google User";
        var avatar = "https://google.com/pic.png";
        var sub = "google-sub-123456";

        // Act
        var user = User.CreateFromGoogle(email, fullName, avatar, sub, Roles.UserId);

        // Assert
        user.UserId.Should().NotBeEmpty();
        user.Email.Should().Be(email);
        user.Password.Should().BeNull();
        user.FullName.Should().Be(fullName);
        user.PhoneNumber.Should().BeNull();
        user.AvatarUrl.Should().Be(avatar);
        user.GoogleSubject.Should().Be(sub);
        user.IsEmailVerified.Should().BeTrue();
        user.HasPassword.Should().BeFalse();
        user.Status.Should().BeTrue();
    }

    [Fact]
    public void UpdateProfile_WithValidDetails_ShouldUpdateAllFields()
    {
        // Arrange
        var user = User.Create("a@b.com", "pass", "Old Name", "0123", Roles.UserId, "https://old.png");

        // Act
        user.UpdateProfile("New Name", "0999", "https://new.png", false);

        // Assert
        user.FullName.Should().Be("New Name");
        user.PhoneNumber.Should().Be("0999");
        user.AvatarUrl.Should().Be("https://new.png");
    }

    [Fact]
    public void UpdateProfile_WithRemoveAvatar_ShouldSetAvatarToNull()
    {
        // Arrange
        var user = User.Create("a@b.com", "pass", "Old Name", "0123", Roles.UserId, "https://old.png");

        // Act
        user.UpdateProfile("Trimmed Name ", "  0888  ", null, removeAvatar: true);

        // Assert
        user.FullName.Should().Be("Trimmed Name");
        user.PhoneNumber.Should().Be("0888");
        user.AvatarUrl.Should().BeNull();
    }

    [Fact]
    public void UpdateProfile_WithNewAvatar_ShouldUpdateAvatarUrl()
    {
        // Arrange
        var user = User.Create("a@b.com", "pass", "Old Name", "0123", Roles.UserId);

        // Act
        user.UpdateProfile(null, null, "  https://new.png/avatar  ", removeAvatar: false);

        // Assert
        user.AvatarUrl.Should().Be("https://new.png/avatar");
    }

    [Fact]
    public void UpdateProfile_WithWhitespaceAvatar_ShouldSetAvatarToNull()
    {
        // Arrange
        var user = User.Create("a@b.com", "pass", "Name", "0123", Roles.UserId, "https://old.com/avatar.jpg");

        // Act
        user.UpdateProfile(null, null, "   ", removeAvatar: false);

        // Assert
        user.AvatarUrl.Should().BeNull();
    }

    [Fact]
    public void UpdateProfile_WithWhitespacePhone_ShouldSetPhoneToNull()
    {
        // Arrange
        var user = User.Create("a@b.com", "pass", "Old Name", "0123", Roles.UserId);

        // Act
        user.UpdateProfile("   ", "   ", null, false);

        // Assert
        user.FullName.Should().Be("Old Name"); // whitespace fullName should not overwrite
        user.PhoneNumber.Should().BeNull();
    }

    [Fact]
    public void ChangePassword_ShouldUpdatePasswordHash()
    {
        // Arrange
        var user = User.Create("a@b.com", "old_pass", "Name", null, Roles.UserId);

        // Act
        user.ChangePassword("new_hashed_password");

        // Assert
        user.Password.Should().Be("new_hashed_password");
        user.HasPassword.Should().BeTrue();
        user.PasswordLastChanged.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void AssignRole_ShouldUpdateRoleId()
    {
        // Arrange
        var user = User.Create("a@b.com", "pass", "Name", null, Roles.UserId);

        // Act
        user.AssignRole(Roles.AdminId);

        // Assert
        user.RoleId.Should().Be(Roles.AdminId);
    }

    [Fact]
    public void CreateFromVneid_ShouldSetVneidVerifiedAndNullPassword()
    {
        // Act
        var user = User.CreateFromVneid("citizen@gmail.com", "Nguyen Van A", "0912345678", "vneid-sub-1", Roles.UserId, emailVerified: false);

        // Assert
        user.UserId.Should().NotBeEmpty();
        user.Email.Should().Be("citizen@gmail.com");
        user.FullName.Should().Be("Nguyen Van A");
        user.PhoneNumber.Should().Be("0912345678");
        user.VneidSubject.Should().Be("vneid-sub-1");
        user.IsVneidVerified.Should().BeTrue();
        user.VneidVerifiedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
        user.IsEmailVerified.Should().BeFalse();
        user.HasPassword.Should().BeFalse();
        user.GoogleSubject.Should().BeNull();
        user.Status.Should().BeTrue();
    }

    [Fact]
    public void LinkVneid_ShouldSetSubjectAndVerifiedTime()
    {
        // Arrange
        var user = User.Create("a@b.com", "pass", "Name", null, Roles.UserId);
        user.IsVneidVerified.Should().BeFalse();

        // Act
        user.LinkVneid("vneid-sub-2");

        // Assert
        user.VneidSubject.Should().Be("vneid-sub-2");
        user.IsVneidVerified.Should().BeTrue();
    }

    [Fact]
    public void LinkGoogle_ShouldUpdateGoogleSubject()
    {
        // Arrange
        var user = User.Create("a@b.com", "pass", "Name", null, Roles.UserId);

        // Act
        user.LinkGoogle("new-sub-999");

        // Assert
        user.GoogleSubject.Should().Be("new-sub-999");
    }

    [Fact]
    public void MarkEmailAsVerified_ShouldSetIsEmailVerifiedToTrue()
    {
        // Arrange
        var user = User.Create("a@b.com", "pass", "Name", null, Roles.UserId);

        // Act
        user.MarkEmailAsVerified();

        // Assert
        user.IsEmailVerified.Should().BeTrue();
    }

    [Fact]
    public void DeactivateAndActivate_ShouldToggleStatus()
    {
        // Arrange
        var user = User.Create("a@b.com", "pass", "Name", null, Roles.UserId);
        user.Status.Should().BeTrue();

        // Act & Assert
        user.Deactivate();
        user.Status.Should().BeFalse();

        user.Activate();
        user.Status.Should().BeTrue();
    }
}
