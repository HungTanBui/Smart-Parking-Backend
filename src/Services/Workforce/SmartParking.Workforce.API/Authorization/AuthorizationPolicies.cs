namespace SmartParking.Workforce.API.Authorization;

/// <summary>
/// Roles come from the role claim issued by Identity. Admin creates lots and assigns them to managers;
/// a Manager (lot owner) runs only the lots assigned to them (see <see cref="ManagedLotAccessFilter"/>).
/// </summary>
public static class AuthorizationPolicies
{
    /// <summary>Only the Admin role (value "Admin").</summary>
    public const string AdminOnly = "AdminOnly";

    /// <summary>Only the Manager role (value "Manager"); the lot itself is checked by <see cref="ManagedLotAccessFilter"/>.</summary>
    public const string ManagerOnly = "ManagerOnly";

    public const string AdminRole = "Admin";
    public const string ManagerRole = "Manager";

    /// <summary>Every lot-owner endpoint lives under this prefix.</summary>
    public const string ManagerRoutePrefix = "/api/v1/manager";
}
