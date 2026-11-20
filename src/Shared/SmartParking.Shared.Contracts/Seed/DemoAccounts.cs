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
    /// Demo data for local runs: on by default in Development so every clone gets the demo lots and accounts,
    /// off by default elsewhere. An explicit "true" or "false" in the setting always wins.
    /// </summary>
    /// <param name="configured">The configured value of <see cref="EnabledKey"/>.</param>
    /// <param name="isDevelopment">Whether the host runs in Development.</param>
    /// <returns>True when demo data must be seeded.</returns>
    public static bool IsEnabled(string? configured, bool isDevelopment) =>
        bool.TryParse(configured, out var enabled) ? enabled : isDevelopment;

    /// <summary>Gets the configured demo password, or null when none is set.</summary>
    /// <param name="configured">The configured value of <see cref="PasswordKey"/>.</param>
    /// <returns>The trimmed password, or null.</returns>
    public static string? ResolvePassword(string? configured) =>
        string.IsNullOrWhiteSpace(configured) ? null : configured.Trim();

    // Seed accounts use the reserved .local domain (RFC 6762) so that a password-reset or OTP mail can never reach
    // a real mailbox owned by someone outside the team.

    /// <summary>Manager of lot A (bai-xe-nguyen-hue, "Bãi xe nhiều tầng A") when that lot has no manager yet.</summary>
    public static readonly DemoAccount MultiFloorManager =
        new(Guid.Parse("d0000000-0000-4000-8000-000000000041"), "manager.a@spacein.local", "Quản lý Bãi A");

    /// <summary>Primary staff account assigned to lot A (bai-xe-nguyen-hue).</summary>
    public static readonly DemoAccount MultiFloorStaff =
        new(Guid.Parse("d0000000-0000-4000-8000-000000000051"), "staff.a@spacein.local", "Nhân viên Bãi A");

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

    // Fixed local test logins for lot B that the team shares; seeded only when demo data is on (Development by default).
    private const string OutdoorManagerPassword = "manager123"; // NOSONAR - local demo login, never seeded unless demo data is on
    private const string OutdoorStaffPassword = "staff123"; // NOSONAR - local demo login, never seeded unless demo data is on

    /// <summary>Manager of the second demo lot (lot-outdoor, "Bãi xe ngoài trời B").</summary>
    public static readonly DemoAccount OutdoorManager =
        new(Guid.Parse("d0000000-0000-4000-8000-000000000021"), "manager2@gmail.com", "Quản lý Bãi B", OutdoorManagerPassword);

    /// <summary>Staff of lot-outdoor: Staff 3 on mornings, Staff 4 on afternoons with two nights a week.</summary>
    public static readonly IReadOnlyList<DemoAccount> OutdoorStaff =
    [
        new(Guid.Parse("d0000000-0000-4000-8000-000000000031"), "staff3@gmail.com", "Staff 3", OutdoorStaffPassword),
        new(Guid.Parse("d0000000-0000-4000-8000-000000000032"), "staff4@gmail.com", "Staff 4", OutdoorStaffPassword),
    ];

    /// <summary>Manager of lot D (lot-diagonal, "Bãi xe ngoài trời D") when that lot has no manager yet.</summary>
    public static readonly DemoAccount DiagonalManager =
        new(Guid.Parse("d0000000-0000-4000-8000-000000000061"), "manager.d@spacein.local", "Quản lý Bãi D");

    /// <summary>Primary staff account assigned to lot D (lot-diagonal).</summary>
    public static readonly DemoAccount DiagonalStaff =
        new(Guid.Parse("d0000000-0000-4000-8000-000000000071"), "staff.d@spacein.local", "Nhân viên Bãi D");

    /// <summary>All four demo managers covering lots A, B, C, and D.</summary>
    public static readonly IReadOnlyList<DemoAccount> Managers =
        [MultiFloorManager, OutdoorManager, Manager, DiagonalManager];

    /// <summary>All demo staff accounts across lots A, B, C, and D.</summary>
    public static readonly IReadOnlyList<DemoAccount> AllStaff =
        [MultiFloorStaff, ..OutdoorStaff, ..Staff, DiagonalStaff];
}

/// <summary>
/// One demo account. <paramref name="Password"/> set: the account always has this fixed local test password (the team's
/// lot B demo logins); null: it uses the shared password from <see cref="DemoAccounts.PasswordKey"/>.
/// </summary>
public sealed record DemoAccount(Guid UserId, string Email, string FullName, string? Password = null);
