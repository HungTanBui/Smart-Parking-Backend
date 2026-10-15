using SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;
using SmartParking.Identity.Application.Interfaces.Storage;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Users;

public class UpdateProfileHandlerTests
{
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IStorageService> _storageServiceMock = new();
    private readonly UpdateProfileHandler _handler;

    public UpdateProfileHandlerTests()
    {
        _handler = new UpdateProfileHandler(_userRepoMock.Object, _storageServiceMock.Object);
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
        var user = User.Create("test@gmail.com", "pass", "Name", null, Roles.UserId, "https://supabase.co/old_avatar.png");
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        var avatarBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 };
        _storageServiceMock.Setup(c => c.UploadFileAsync(avatarBytes, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                           .ReturnsAsync("https://supabase.co/new_avatar.png");

        var command = new UpdateProfileCommand(user.UserId, "Name", null, avatarBytes, false);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.AvatarUrl.Should().Be("https://supabase.co/new_avatar.png");
        _storageServiceMock.Verify(c => c.DeleteFileByUrlAsync("https://supabase.co/old_avatar.png", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenRemoveAvatarRequested_ShouldDeleteFromStorage()
    {
        var user = User.Create("test@gmail.com", "pass", "Name", null, Roles.UserId, "https://supabase.co/avatar_to_delete.png");
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        var command = new UpdateProfileCommand(user.UserId, null, null, null, RemoveAvatar: true);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.AvatarUrl.Should().BeNull();
        _storageServiceMock.Verify(c => c.DeleteFileByUrlAsync("https://supabase.co/avatar_to_delete.png", It.IsAny<CancellationToken>()), Times.Once);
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
