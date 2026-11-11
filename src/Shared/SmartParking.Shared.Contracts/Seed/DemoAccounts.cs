namespace SmartParking.Shared.Contracts.Seed;

/// <summary>
/// Demo accounts shared by the Identity and Parking seeders. The IDs are fixed so the Parking service can
/// put the same people on the demo schedule without calling Identity. Only seeded when DEMO_DATA_ENABLED=true;
/// Identity also needs DEMO_DATA_PASSWORD, or it creates no account.
/// </summary>
public static class DemoAccounts
{
    /// <summary>Config key: demo data is on only when this is "true"; anything else, or no value, means off.</summary>
    public const string EnabledKey = "DemoData:Enabled";

    /// <summary>Config key for the password shared by every demo account. No default: without it no account is seeded.</summary>
    public const string PasswordKey = "DemoData:Password";

    /// <summary>On only when the setting is explicitly true; off by default in every environment.</summary>
    /// <param name="configured">The configured value of <see cref="EnabledKey"/>.</param>
    /// <returns>True when demo data must be seeded.</returns>
    public static bool IsEnabled(string? configured) =>
        bool.TryParse(configured, out var enabled) && enabled;

    /// <summary>
    /// Kept for callers that still pass the environment. The environment no longer turns demo data on,
    /// because compose deployments run as Development and would expose known demo logins.
    /// </summary>
    /// <param name="configured">The configured value of <see cref="EnabledKey"/>.</param>
    /// <param name="isDevelopment">Ignored.</param>
    /// <returns>True when demo data must be seeded.</returns>
    public static bool IsEnabled(string? configured, bool isDevelopment) => IsEnabled(configured);

    /// <summary>Gets the configured demo password, or null when none is set.</summary>
    /// <param name="configured">The configured value of <see cref="PasswordKey"/>.</param>
    /// <returns>The trimmed password, or null.</returns>
    public static string? ResolvePassword(string? configured) =>
        string.IsNullOrWhiteSpace(configured) ? null : configured.Trim();

    // Seed accounts use the reserved .local domain (RFC 6762) so that a password-reset or OTP mail can never reach
    // a real mailbox owned by someone outside the team.

    /// <summary>Manager of the demo lot (lot-underground) when that lot has no manager yet.</summary>
    public static readonly DemoAccount Manager =
        new(Guid.Parse("d0000000-0000-4000-8000-000000000001"), "demo.manager@spacein.local", "Quản lý Demo");

    /// <summary>Staff of the demo lot, on a rotating morning / afternoon / night schedule.</summary>
    public static readonly IReadOnlyList<DemoAccount> Staff =
    [
        new(Guid.Parse("d0000000-0000-4000-8000-000000000011"), "demo.staff1@spacein.local", "Nguyễn Văn An"),
        new(Guid.Parse("d0000000-0000-4000-8000-000000000012"), "demo.staff2@spacein.local", "Trần Thị Bình"),
        new(Guid.Parse("d0000000-0000-4000-8000-000000000013"), "demo.staff3@spacein.local", "Lê Minh Cường"),
        new(Guid.Parse("d0000000-0000-4000-8000-000000000014"), "demo.staff4@spacein.local", "Phạm Thu Dung"),
        new(Guid.Parse("d0000000-0000-4000-8000-000000000015"), "demo.staff5@spacein.local", "Hoàng Gia Huy"),
        new(Guid.Parse("d0000000-0000-4000-8000-000000000016"), "demo.staff6@spacein.local", "Võ Ngọc Lan"),
    ];

    /// <summary>Manager of the second demo lot (lot-outdoor, "Bãi xe ngoài trời B").</summary>
    public static readonly DemoAccount OutdoorManager =
        new(Guid.Parse("d0000000-0000-4000-8000-000000000021"), "demo.outdoor.manager@spacein.local", "Quản lý Bãi B");

    /// <summary>Staff of lot-outdoor, alternating morning / afternoon with a few nights.</summary>
    public static readonly IReadOnlyList<DemoAccount> OutdoorStaff =
    [
        new(Guid.Parse("d0000000-0000-4000-8000-000000000031"), "demo.outdoor.staff1@spacein.local", "Staff 3"),
        new(Guid.Parse("d0000000-0000-4000-8000-000000000032"), "demo.outdoor.staff2@spacein.local", "Staff 4"),
    ];
}

/// <summary>One demo account; every demo account uses the shared password from <see cref="DemoAccounts.PasswordKey"/>.</summary>
public sealed record DemoAccount(Guid UserId, string Email, string FullName);
