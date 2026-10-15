using SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;
using SmartParking.Identity.Application.Interfaces.Storage;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests;

public class UpdateProfileHandlerTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IStorageService> _storageServiceMock = new();
    private readonly UpdateProfileHandler _handler;

    public UpdateProfileHandlerTests()
    {
        _handler = new UpdateProfileHandler(_userRepositoryMock.Object, _storageServiceMock.Object);
    }

    [Fact]
    public async Task Handle_WhenNewAvatarDataProvided_AndUserHasOldAvatar_DeletesOldAvatar_AndReplacesWithNew()
    {
        // Arrange
        var oldAvatarUrl = "https://myproject.supabase.co/storage/v1/object/public/avatars/user1_old.jpg";
        var newAvatarUrl = "https://myproject.supabase.co/storage/v1/object/public/avatars/user1_new.jpg";

        var user = User.Create("user@test.com", "Password@123", "Old Name", "0900000000", 1, oldAvatarUrl);
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _storageServiceMock.Setup(s => s.DeleteFileByUrlAsync(oldAvatarUrl, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var newImageBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }; // JPG header
        _storageServiceMock.Setup(s => s.UploadFileAsync(
                newImageBytes,
                It.Is<string>(fn => fn.EndsWith(".jpg") && !fn.Contains("/")),
                "image/jpeg",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(newAvatarUrl);

        var command = new UpdateProfileCommand(
            user.UserId,
            FullName: "New Name",
            PhoneNumber: "0911111111",
            AvatarData: newImageBytes);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        // 1. Verify old avatar was deleted
        _storageServiceMock.Verify(s => s.DeleteFileByUrlAsync(oldAvatarUrl, It.IsAny<CancellationToken>()), Times.Once);

        // 2. Verify new avatar was uploaded directly without subfolder
        _storageServiceMock.Verify(s => s.UploadFileAsync(
            newImageBytes,
            It.Is<string>(fn => fn.EndsWith(".jpg") && !fn.Contains("/")),
            "image/jpeg",
            It.IsAny<CancellationToken>()), Times.Once);

        // 3. Verify user profile was updated with new avatar URL
        Assert.Equal(newAvatarUrl, user.AvatarUrl);
        Assert.Equal(newAvatarUrl, result.AvatarUrl);
        Assert.Equal("New Name", user.FullName);
        Assert.Equal("0911111111", user.PhoneNumber);

        _userRepositoryMock.Verify(r => r.Update(user), Times.Once);
        _userRepositoryMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenRemoveAvatarIsTrue_AndUserHasOldAvatar_DeletesOldAvatar_AndSetsAvatarUrlNull()
    {
        // Arrange
        var oldAvatarUrl = "https://myproject.supabase.co/storage/v1/object/public/avatars/user1_old.jpg";
        var user = User.Create("user@test.com", "Password@123", "John Doe", "0900000000", 1, oldAvatarUrl);

        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _storageServiceMock.Setup(s => s.DeleteFileByUrlAsync(oldAvatarUrl, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var command = new UpdateProfileCommand(
            user.UserId,
            FullName: "John Doe",
            PhoneNumber: "0900000000",
            AvatarData: null,
            RemoveAvatar: true);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        _storageServiceMock.Verify(s => s.DeleteFileByUrlAsync(oldAvatarUrl, It.IsAny<CancellationToken>()), Times.Once);
        _storageServiceMock.Verify(s => s.UploadFileAsync(It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        Assert.Null(user.AvatarUrl);
        Assert.Null(result.AvatarUrl);
    }

    [Fact]
    public async Task Handle_WhenOnlyProfileDetailsUpdated_DoesNotCallStorageService()
    {
        // Arrange
        var currentAvatar = "https://myproject.supabase.co/storage/v1/object/public/avatars/user1.jpg";
        var user = User.Create("user@test.com", "Password@123", "Old Name", "0900000000", 1, currentAvatar);

        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        var command = new UpdateProfileCommand(
            user.UserId,
            FullName: "New Name",
            PhoneNumber: "0988888888",
            AvatarData: null,
            RemoveAvatar: false);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        _storageServiceMock.Verify(s => s.DeleteFileByUrlAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _storageServiceMock.Verify(s => s.UploadFileAsync(It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        Assert.Equal(currentAvatar, user.AvatarUrl);
        Assert.Equal(currentAvatar, result.AvatarUrl);
        Assert.Equal("New Name", user.FullName);
        Assert.Equal("0988888888", user.PhoneNumber);
    }
}
