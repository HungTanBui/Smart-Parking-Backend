namespace SmartParking.Session.Application.Common.Constants;

/// <summary>
/// Role names carried in the JWT role claim, matching the Identity service.
/// </summary>
public static class SessionRoles
{
    public const string Admin = "Admin";
    public const string Manager = "Manager";
    public const string Staff = "Staff";
    public const string User = "User";

    /// <summary>Roles that run the check-in/check-out desk.</summary>
    public const string LotOperators = "Staff,Manager,Admin";

    /// <summary>
    /// Compares a role claim with a role name, ignoring case like the rest of the service.
    /// </summary>
    /// <param name="role">The role claim value.</param>
    /// <param name="expected">The role name to compare with.</param>
    /// <returns>True when both name the same role.</returns>
    public static bool Is(string? role, string expected) =>
        string.Equals(role, expected, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Tells whether a role may override the computed check-out fee.
    /// </summary>
    /// <param name="role">The role claim value.</param>
    /// <returns>True for Manager and Admin.</returns>
    public static bool CanOverrideFee(string? role) => Is(role, Manager) || Is(role, Admin);
}
