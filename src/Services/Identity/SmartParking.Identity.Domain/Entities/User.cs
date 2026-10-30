namespace SmartParking.Identity.Domain.Entities;

public class User
{
    public Guid UserId { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string? Password { get; private set; }
    public string FullName { get; private set; } = string.Empty;
    public string? PhoneNumber { get; private set; }
    public int RoleId { get; private set; }
    public bool Status { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public string? AvatarUrl { get; private set; }
    public bool IsEmailVerified { get; private set; }
    public string? GoogleSubject { get; private set; }
    public string? VneidSubject { get; private set; }
    public DateTime? VneidVerifiedAt { get; private set; }
    public DateTime? PasswordLastChanged { get; private set; }
    public bool IsDeleted { get; private set; }
    public DateTime? DeletedAt { get; private set; }

    public bool IsVneidVerified => VneidVerifiedAt.HasValue;

    public bool HasPassword => !string.IsNullOrEmpty(Password);

    // Navigation
    public Role Role { get; private set; } = null!;

    private User() { } // EF Core

    public static User Create(string email, string password, string fullName, string? phoneNumber, int roleId, string? avatarUrl = null)
    {
        var now = DateTime.UtcNow;
        return new User
        {
            UserId = Guid.NewGuid(),
            Email = email,
            Password = password,
            FullName = fullName,
            PhoneNumber = phoneNumber,
            RoleId = roleId,
            Status = true,
            CreatedAt = now,
            AvatarUrl = avatarUrl,
            IsEmailVerified = false,
            PasswordLastChanged = now
        };
    }

    public static User CreateFromGoogle(string email, string fullName, string? avatarUrl, string googleSubject, int roleId)
    {
        return new User
        {
            UserId = Guid.NewGuid(),
            Email = email,
            Password = null,
            FullName = fullName,
            PhoneNumber = null,
            RoleId = roleId,
            Status = true,
            CreatedAt = DateTime.UtcNow,
            AvatarUrl = avatarUrl,
            IsEmailVerified = true,
            GoogleSubject = googleSubject,
            PasswordLastChanged = null
        };
    }

    public static User CreateByAdmin(string email, string? passwordHash, string fullName, string? phoneNumber, int roleId, bool isActive = true)
    {
        var now = DateTime.UtcNow;
        return new User
        {
            UserId = Guid.NewGuid(),
            Email = email.Trim().ToLowerInvariant(),
            Password = passwordHash,
            FullName = fullName.Trim(),
            PhoneNumber = string.IsNullOrWhiteSpace(phoneNumber) ? null : phoneNumber.Trim(),
            RoleId = roleId,
            Status = isActive,
            CreatedAt = now,
            AvatarUrl = null,
            IsEmailVerified = true,
            PasswordLastChanged = passwordHash != null ? now : null
        };
    }

    /// <summary>
    /// Creates an active account for a citizen who signed in with VNeID; the account has no password.
    /// </summary>
    /// <param name="email">Email of the account.</param>
    /// <param name="fullName">Full name from VNeID.</param>
    /// <param name="phoneNumber">Phone number from VNeID, if any.</param>
    /// <param name="vneidSubject">Pseudonymous VNeID subject identifier.</param>
    /// <param name="roleId">Role of the new account.</param>
    /// <param name="emailVerified">Whether the email has already been proven.</param>
    /// <returns>The new user.</returns>
    public static User CreateFromVneid(string email, string fullName, string? phoneNumber, string vneidSubject, int roleId, bool emailVerified)
    {
        var now = DateTime.UtcNow;
        return new User
        {
            UserId = Guid.NewGuid(),
            Email = email,
            Password = null,
            FullName = fullName,
            PhoneNumber = phoneNumber,
            RoleId = roleId,
            Status = true,
            CreatedAt = now,
            // An email typed by the user (VNeID had none) is not proven yet
            IsEmailVerified = emailVerified,
            VneidSubject = vneidSubject,
            VneidVerifiedAt = now,
            PasswordLastChanged = null
        };
    }

    public void UpdateProfile(string? fullName, string? phoneNumber, string? avatarUrl = null, bool removeAvatar = false)
    {
        if (!string.IsNullOrWhiteSpace(fullName))
        {
            FullName = fullName.Trim();
        }

        if (phoneNumber != null)
        {
            PhoneNumber = string.IsNullOrWhiteSpace(phoneNumber) ? null : phoneNumber.Trim();
        }

        if (removeAvatar)
        {
            AvatarUrl = null;
        }
        else if (avatarUrl != null)
        {
            AvatarUrl = string.IsNullOrWhiteSpace(avatarUrl) ? null : avatarUrl.Trim();
        }
    }

    /// <summary>
    /// Updates the user's email address if a valid non-empty string is provided.
    /// </summary>
    /// <param name="email">The new email address to assign to this user.</param>
    public void UpdateEmail(string email)
    {
        if (!string.IsNullOrWhiteSpace(email))
        {
            Email = email.Trim().ToLowerInvariant();
        }
    }

    public void ChangePassword(string newPassword)
    {
        Password = newPassword;
        PasswordLastChanged = DateTime.UtcNow;
    }

    public void AssignRole(int roleId)
    {
        RoleId = roleId;
    }

    public void LinkGoogle(string googleSubject)
    {
        GoogleSubject = googleSubject;
    }

    /// <summary>
    /// Links a VNeID identity to this account and records when it was verified.
    /// </summary>
    /// <param name="vneidSubject">Pseudonymous VNeID subject identifier.</param>
    public void LinkVneid(string vneidSubject)
    {
        VneidSubject = vneidSubject;
        VneidVerifiedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Removes the password so the account can only be used through an external sign-in.
    /// </summary>
    public void RemovePassword()
    {
        Password = null;
        PasswordLastChanged = null;
    }

    public void MarkEmailAsVerified()
    {
        IsEmailVerified = true;
    }

    public void Deactivate() => Status = false;
    public void Activate() => Status = true;
    public void SetStatus(bool isActive) => Status = isActive;

    /// <summary>
    /// Soft deletes the user by setting IsDeleted true, recording DeletedAt timestamp, and deactivating status.
    /// </summary>
    public void SoftDelete()
    {
        IsDeleted = true;
        DeletedAt = DateTime.UtcNow;
        Status = false;
    }
}
