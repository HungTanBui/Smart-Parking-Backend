namespace SmartParking.Shared.Contracts.Seed;

/// <summary>
/// Demo accounts shared by the Identity and Parking seeders. The IDs are fixed so the Parking service can
/// put the same people on the demo schedule without calling Identity. Only seeded when demo data is enabled
/// (Development by default, or DEMO_DATA_ENABLED=true).
/// </summary>
public static class DemoAccounts
{
    /// <summary>Config key: true/false; defaults to true in Development, false elsewhere.</summary>
    public const string EnabledKey = "DemoData:Enabled";

    /// <summary>On when the setting says true; off when it says false; empty or invalid follows the environment.</summary>
    public static bool IsEnabled(string? configured, bool isDevelopment) =>
        bool.TryParse(configured, out var enabled) ? enabled : isDevelopment;

    /// <summary>Config key for the demo accounts' password.</summary>
    public const string PasswordKey = "DemoData:Password";

    /// <summary>Default password of every demo account (local demo only).</summary>
    public const string DefaultPassword = "Demo@123456"; // NOSONAR – demo data, off outside Development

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

    /// <summary>Manager of the second demo lot (lot-outdoor, "Bãi xe ngoài trời B"); simple password for local testing.</summary>
    public static readonly DemoAccount OutdoorManager =
        new(Guid.Parse("d0000000-0000-4000-8000-000000000021"), "manager2@gmail.com", "Quản lý Bãi B", "manager123");

    /// <summary>Staff of lot-outdoor, alternating morning / afternoon with a few nights.</summary>
    public static readonly IReadOnlyList<DemoAccount> OutdoorStaff =
    [
        new(Guid.Parse("d0000000-0000-4000-8000-000000000031"), "staff3@gmail.com", "Staff 3", "staff123"),
        new(Guid.Parse("d0000000-0000-4000-8000-000000000032"), "staff4@gmail.com", "Staff 4", "staff123"),
    ];
}

/// <summary>One demo account; <paramref name="Password"/> null = the shared demo password.</summary>
public sealed record DemoAccount(Guid UserId, string Email, string FullName, string? Password = null);
