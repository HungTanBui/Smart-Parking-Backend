using SmartParking.Identity.Domain.Entities;

namespace SmartParking.Identity.Application.Interfaces.Auth;

public interface IJwtProvider
{
    string Generate(User user, string roleName);
    string GenerateRefreshToken();
}
