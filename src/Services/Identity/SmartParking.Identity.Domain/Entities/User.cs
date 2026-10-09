namespace SmartParking.Identity.Domain.Entities;

public class User
{
    public Guid UserId { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string Password { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public string? PhoneNumber { get; private set; }
    public Guid RoleId { get; private set; }
    public bool Status { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public string? AvatarUrl { get; private set; }
    public string? RefreshToken { get; private set; }
    public DateTime? RefreshTokenExpiryTime { get; private set; }
    public bool IsEmailVerified { get; private set; }
    public string? VerificationCode { get; private set; }
    public DateTime? VerificationCodeExpiryTime { get; private set; }

    // Navigation
    public Role Role { get; private set; } = null!;

    private User() { } // EF Core

    public static User Create(string email, string password, string fullName, string? phoneNumber, Guid roleId, string? avatarUrl = null)
    {
        return new User
        {
            UserId = Guid.NewGuid(),
            Email = email,
            Password = password,
            FullName = fullName,
            PhoneNumber = phoneNumber,
            RoleId = roleId,
            Status = true,
            CreatedAt = DateTime.UtcNow,
            AvatarUrl = avatarUrl,
            IsEmailVerified = false
        };
    }

    public void Update(string fullName, string? phoneNumber, string? avatarUrl)
    {
        FullName = fullName;
        PhoneNumber = phoneNumber;
        AvatarUrl = avatarUrl;
    }

    public void ChangePassword(string newPassword)
    {
        Password = newPassword;
    }

    public void AssignRole(Guid roleId)
    {
        RoleId = roleId;
    }

    public void SetVerificationCode(string code, DateTime expiryTime)
    {
        VerificationCode = code;
        VerificationCodeExpiryTime = expiryTime;
    }

    public bool VerifyEmail(string code)
    {
        if (string.IsNullOrWhiteSpace(VerificationCode) ||
            VerificationCodeExpiryTime == null ||
            VerificationCodeExpiryTime < DateTime.UtcNow)
        {
            return false;
        }

        if (VerificationCode != code)
        {
            return false;
        }

        IsEmailVerified = true;
        VerificationCode = null;
        VerificationCodeExpiryTime = null;
        return true;
    }

    public void UpdateRefreshToken(string refreshToken, DateTime expiryTime)
    {
        RefreshToken = refreshToken;
        RefreshTokenExpiryTime = expiryTime;
    }

    public void RevokeRefreshToken()
    {
        RefreshToken = null;
        RefreshTokenExpiryTime = null;
    }

    public void Deactivate() => Status = false;
    public void Activate() => Status = true;
}
