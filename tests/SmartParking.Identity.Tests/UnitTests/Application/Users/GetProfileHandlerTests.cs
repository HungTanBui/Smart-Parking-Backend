using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Features.Users.Queries.GetProfile;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Users;

public class GetProfileHandlerTests
{
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly GetProfileHandler _handler;

    public GetProfileHandlerTests()
    {
        _handler = new GetProfileHandler(_userRepoMock.Object);
    }

    [Fact]
    public async Task Handle_WhenUserExists_ShouldReturnUnmaskedEmailAndProfile()
    {
        var user = User.Create("nguyen.van.a@gmail.com", "pass", "Nguyen Van A", "0901234567", Roles.UserId, "https://avatar.png");
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        var result = await _handler.Handle(new GetProfileQuery(user.UserId), CancellationToken.None);

        result.Should().NotBeNull();
        result.UserId.Should().Be(user.UserId);
        result.FullName.Should().Be("Nguyen Van A");
        result.PhoneNumber.Should().Be("0901234567");
        result.AvatarUrl.Should().Be("https://avatar.png");
        result.Email.Should().Be("nguyen.van.a@gmail.com");
        result.PasswordLastChanged.Should().Be(user.PasswordLastChanged);
    }

    [Fact]
    public async Task Handle_WhenUserNotFound_ShouldThrowNotFoundException()
    {
        var userId = Guid.NewGuid();
        _userRepoMock.Setup(r => r.GetByIdAsync(userId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);

        Func<Task> act = async () => await _handler.Handle(new GetProfileQuery(userId), CancellationToken.None);

        (await act.Should().ThrowAsync<NotFoundException>()
                 .WithMessage(AuthMessages.UserNotFound))
                 .Which.ErrorCode.Should().Be(ErrorCodes.UserNotFound);
    }
}
