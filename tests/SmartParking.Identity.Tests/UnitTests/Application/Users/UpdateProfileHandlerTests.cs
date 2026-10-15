using SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;
using SmartParking.Identity.Application.Interfaces.Storage;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Users;

public class UpdateProfileHandlerTests
{
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<ICloudinaryService> _cloudinaryMock = new();
    private readonly UpdateProfileHandler _handler;

    public UpdateProfileHandlerTests()
    {
        _handler = new UpdateProfileHandler(_userRepoMock.Object, _cloudinaryMock.Object);
    }

    [Fact]
    public async Task Handle_WhenValidProfileUpdate_ShouldUpdateUserAndReturnResult()
    {
        var user = User.Create("test@gmail.com", "pass", "Old Name", "0123", Roles.UserId, "https://old.png");
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        var command = new UpdateProfileCommand(user.UserId, "New Name", "0999888777", null, false);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Should().NotBeNull();
        result.FullName.Should().Be("New Name");
        result.PhoneNumber.Should().Be("0999888777");
        _userRepoMock.Verify(r => r.Update(user), Times.Once);
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenAvatarDataProvided_ShouldUploadNewAndRemoveOld()
    {
        var user = User.Create("test@gmail.com", "pass", "Name", null, Roles.UserId, "https://cloudinary.com/old_avatar.png");
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        var avatarBytes = new byte[] { 1, 2, 3, 4, 5 };
        _cloudinaryMock.Setup(c => c.UploadImageAsync(avatarBytes, It.IsAny<string>(), "smartparking/avatars", It.IsAny<CancellationToken>()))
                       .ReturnsAsync("https://cloudinary.com/new_avatar.png");

        var command = new UpdateProfileCommand(user.UserId, "Name", null, avatarBytes, false);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.AvatarUrl.Should().Be("https://cloudinary.com/new_avatar.png");
        _cloudinaryMock.Verify(c => c.DeleteImageByUrlAsync("https://cloudinary.com/old_avatar.png", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenRemoveAvatarRequested_ShouldDeleteFromCloudinary()
    {
        var user = User.Create("test@gmail.com", "pass", "Name", null, Roles.UserId, "https://cloudinary.com/avatar_to_delete.png");
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        var command = new UpdateProfileCommand(user.UserId, null, null, null, RemoveAvatar: true);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.AvatarUrl.Should().BeNull();
        _cloudinaryMock.Verify(c => c.DeleteImageByUrlAsync("https://cloudinary.com/avatar_to_delete.png", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenUserNotFound_ShouldThrowKeyNotFoundException()
    {
        var userId = Guid.NewGuid();
        _userRepoMock.Setup(r => r.GetByIdAsync(userId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);

        var command = new UpdateProfileCommand(userId, "Name", null, null, false);

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<KeyNotFoundException>()
                 .WithMessage("*Không tìm thấy người dùng*");
    }
}
