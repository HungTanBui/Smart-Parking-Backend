using SmartParking.Identity.Application.Features.Users.Queries.GetManagers;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Users;

public class GetManagersHandlerTests
{
    [Fact]
    public async Task Handle_ReturnsOnlyManagers_SortedByName()
    {
        var repo = new Mock<IUserRepository>();
        repo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<User>
        {
            User.Create("admin@gmail.com", "hash", "Quản trị", null, Roles.AdminId),
            User.Create("binh@gmail.com", "hash", "Trần Bình", "0901234567", Roles.ManagerId),
            User.Create("khach@gmail.com", "hash", "Khách", null, Roles.UserId),
            User.Create("an@gmail.com", "hash", "Nguyễn An", null, Roles.ManagerId),
            User.Create("staff@gmail.com", "hash", "Nhân viên", null, Roles.StaffId)
        });

        var result = await new GetManagersHandler(repo.Object).Handle(new GetManagersQuery(), CancellationToken.None);

        result.Select(m => m.Email).Should().Equal("an@gmail.com", "binh@gmail.com");
        result[1].FullName.Should().Be("Trần Bình");
        result[1].PhoneNumber.Should().Be("0901234567");
    }
}
