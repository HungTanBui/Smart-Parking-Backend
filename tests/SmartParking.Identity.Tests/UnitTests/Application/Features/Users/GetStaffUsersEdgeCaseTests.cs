using SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Features.Users;

public class GetStaffUsersEdgeCaseTests
{
    /// <summary>Checks the optional assignment gateway treats staff as unassigned and clamps invalid paging.</summary>
    /// <param name="size">Requested size.</param>
    /// <param name="expected">Clamped size.</param>
    /// <returns>The query assertion task.</returns>
    [Theory]
    [InlineData(0, 6)]
    [InlineData(100, 50)]
    public async Task Handle_NoAssignmentGateway_ClampsPagingAndReturnsUnassignedStaff(int size, int expected)
    {
        var user = User.Create("staff@example.test", "hash", "Staff", "0900000000", Roles.StaffId);
        var repo = new Mock<IUserRepository>();
        repo.Setup(r => r.GetStaffUsersAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<User> { user });
        var result = await new GetStaffUsersHandler(repo.Object).Handle(new(-2, size, IsAssigned: false), default);
        result.Page.Should().Be(1); result.PageSize.Should().Be(expected); result.TotalCount.Should().Be(1); result.Items.Should().ContainSingle();
        var empty = await new GetStaffUsersHandler(repo.Object).Handle(new(1, 6, IsAssigned: true), default);
        empty.Items.Should().BeEmpty(); empty.TotalCount.Should().Be(0);
    }
}
