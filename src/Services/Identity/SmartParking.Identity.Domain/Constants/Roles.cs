namespace SmartParking.Identity.Domain.Constants;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Manager = "Manager";
    public const string Staff = "Staff";
    public const string User = "User";

    public static readonly Guid AdminId = Guid.Parse("2c8a1496-59b9-4f32-84b2-2437648f5701");
    public static readonly Guid ManagerId = Guid.Parse("5b9d3632-6804-4df1-8079-0d2919d67502");
    public static readonly Guid StaffId = Guid.Parse("8e9f2441-3d75-40b3-96b4-6a892b45e703");
    public static readonly Guid UserId = Guid.Parse("a1e0b512-8c19-4be2-b7e1-8742b789a704");
}
