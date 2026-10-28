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
    public async Task Handle_WhenOnlyProfileDetailsUpdated_ShouldNotCallStorageService()
    {
        var currentAvatar = "https://supabase.co/avatar.png";
        var user = User.Create("test@gmail.com", "pass", "Old Name", "0123", Roles.UserId, currentAvatar);
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        var command = new UpdateProfileCommand(user.UserId, "New Name", "0988888888", null, false);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.AvatarUrl.Should().Be(currentAvatar);
        result.FullName.Should().Be("New Name");
        result.PhoneNumber.Should().Be("0988888888");

        _storageServiceMock.Verify(s => s.DeleteFileByUrlAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _storageServiceMock.Verify(s => s.UploadFileAsync(It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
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

    [Theory]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, "png", "image/png")]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }, "gif", "image/gif")]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 0x00, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50 }, "webp", "image/webp")]
    [InlineData(new byte[] { 0x01, 0x02, 0x03, 0x04 }, "jpg", "image/jpeg")]
    public async Task Handle_WhenVariousImageFormatsProvided_ShouldDetectExtensionAndContentType(byte[] imageBytes, string expectedExt, string expectedContentType)
    {
        var user = User.Create("test@gmail.com", "pass", "Name", null, Roles.UserId, null);
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        string? capturedFileName = null;
        string? capturedContentType = null;
        _storageServiceMock.Setup(c => c.UploadFileAsync(imageBytes, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                           .Callback<byte[], string, string, CancellationToken>((bytes, name, type, ct) =>
                           {
                               capturedFileName = name;
                               capturedContentType = type;
                           })
                           .ReturnsAsync("https://supabase.co/uploaded.img");

        var command = new UpdateProfileCommand(user.UserId, "Name", null, imageBytes, false);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.AvatarUrl.Should().Be("https://supabase.co/uploaded.img");
        capturedFileName.Should().EndWith($".{expectedExt}");
        capturedContentType.Should().Be(expectedContentType);
        _storageServiceMock.Verify(c => c.DeleteFileByUrlAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenAvatarDataIsEmptyArray_ShouldNotCallStorageService()
    {
        var user = User.Create("test@gmail.com", "pass", "Old Name", "0123", Roles.UserId, "https://old.png");
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        var command = new UpdateProfileCommand(user.UserId, "New Name", null, Array.Empty<byte>(), false);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.AvatarUrl.Should().Be("https://old.png");
        _storageServiceMock.Verify(s => s.UploadFileAsync(It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenAvatarUrlProvided_ShouldDeleteOldAndSetNew()
    {
        var user = User.Create("test@gmail.com", "pass", "Old Name", "0123", Roles.UserId, "https://supabase.co/old_avatar.png");
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);

        var newUrl = "https://lh3.googleusercontent.com/new-avatar.png";
        var command = new UpdateProfileCommand(user.UserId, "Name", null, null, false, AvatarUrl: newUrl);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.AvatarUrl.Should().Be(newUrl);
        _storageServiceMock.Verify(s => s.DeleteFileByUrlAsync("https://supabase.co/old_avatar.png", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenEmailChangedToDuplicate_ShouldThrowInvalidOperationException()
    {
        var user = User.Create("current@gmail.com", "pass", "Name", "0123", Roles.UserId);
        var otherUser = User.Create("existing@gmail.com", "pass", "Other", "0999", Roles.UserId);

        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _userRepoMock.Setup(r => r.GetByEmailAsync("existing@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(otherUser);

        var command = new UpdateProfileCommand(user.UserId, "Name", null, null, false, Email: "existing@gmail.com");

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
                 .WithMessage("*Email này đã được sử dụng*");
    }

    [Fact]
    public async Task Handle_WhenEmailChangedValid_ShouldUpdateEmail()
    {
        var user = User.Create("current@gmail.com", "pass", "Name", "0123", Roles.UserId);

        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        _userRepoMock.Setup(r => r.GetByEmailAsync("new@gmail.com", It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);

        var command = new UpdateProfileCommand(user.UserId, "Name", null, null, false, Email: "new@gmail.com");
        var result = await _handler.Handle(command, CancellationToken.None);

        result.Email.Should().Contain("@gmail.com");
        user.Email.Should().Be("new@gmail.com");
    }
}

