namespace SmartParking.Identity.Domain.Entities;

public class Role
{
    public Guid RoleId { get; private set; }
    public string RoleName { get; private set; } = string.Empty;
    public string? Description { get; private set; }

    private readonly List<User> _users = new();
    public IReadOnlyCollection<User> Users => _users.AsReadOnly();

    private Role() { } // EF Core

    public static Role Create(string roleName, string? description = null)
    {
        return new Role
        {
            RoleId = Guid.NewGuid(),
            RoleName = roleName,
            Description = description
        };
    }

    public void Update(string roleName, string? description)
    {
        RoleName = roleName;
        Description = description;
    }
}
