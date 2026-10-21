namespace SmartParking.Parking.API.Authorization;

public static class AuthorizationPolicies
{
    /// <summary>Only the Admin role (role claim issued by Identity, value "Admin").</summary>
    public const string AdminOnly = "AdminOnly";

    public const string AdminRole = "Admin";
}
