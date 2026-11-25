using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Identity.Application.Features.Users.Commands.UpdateProfile;
using SmartParking.Identity.Application.Interfaces.Storage;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Users;

public class UpdateProfileHandlerTests
{
    private const string StorageBase = "https://myproject.supabase.co/storage/v1/object/public/avatars/";

    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IStorageService> _storageServiceMock = new();
    private readonly Mock<IStaffAssignmentGrpcGateway> _assignmentGatewayMock = new();
    private readonly UpdateProfileHandler _handler;

    public UpdateProfileHandlerTests()
    {
        // Mirrors SupabaseStorageService: only URLs inside the configured bucket resolve to a path.
        _storageServiceMock
            .Setup(s => s.GetFilePathFromUrl(It.IsAny<string?>()))
            .Returns<string?>(url => url != null && url.StartsWith(StorageBase, StringComparison.Ordinal)
                ? url[StorageBase.Length..]
                : null);
        _handler = new UpdateProfileHandler(_userRepoMock.Object, _storageServiceMock.Object, _assignmentGatewayMock.Object);
    }

    private User SetupUser(string? avatarUrl = null, int roleId = Roles.UserId, string email = "test@gmail.com")
    {
        var user = User.Create(email, "pass", "Name", "0123", roleId, avatarUrl);
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(user);
        return user;
    }

    private User SetupStaff(string email = "staff@gmail.com")
    {
        var user = SetupUser(roleId: Roles.StaffId, email: email);
        typeof(User).GetProperty("Role")?.SetValue(user, Role.Create(Roles.Staff, "Staff", Roles.StaffId));
        return user;
    }

    private void SetupAssignments(Guid staffId, params Guid?[] lotManagerIds)
    {
        var list = lotManagerIds
            .Select(m => new StaffAssignmentSummary(Guid.NewGuid(), staffId, Guid.NewGuid(), "Lot", "LOT", DateTimeOffset.UtcNow, m))
            .ToList();
        _assignmentGatewayMock
            .Setup(g => g.GetActiveAssignmentsForStaffAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(list);
    }

    [Fact]
    public async Task Handle_WhenValidProfileUpdate_ShouldUpdateUserAndReturnResult()
    {
        var user = SetupUser("https://old.png");

        var command = new UpdateProfileCommand(user.UserId, "New Name", "0999888777", null, false);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Should().NotBeNull();
        result.FullName.Should().Be("New Name");
        result.PhoneNumber.Should().Be("0999888777");
        _userRepoMock.Verify(r => r.Update(user), Times.Once);
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenAvatarDataProvided_ShouldUploadNewThenSaveThenRemoveOwnOldFile()
    {
        var user = User.Create("test@gmail.com", "pass", "Name", null, Roles.UserId);
        var oldUrl = $"{StorageBase}{user.UserId}_100.png";
        user.UpdateProfile(null, null, oldUrl, false);
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var calls = new List<string>();
        var avatarBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 };
        _storageServiceMock.Setup(c => c.UploadFileAsync(avatarBytes, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                           .Callback(() => calls.Add("upload"))
                           .ReturnsAsync($"{StorageBase}{user.UserId}_200.jpg");
        _userRepoMock.Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
                     .Callback(() => calls.Add("save"))
                     .Returns(Task.CompletedTask);
        _storageServiceMock.Setup(c => c.DeleteFileByUrlAsync(oldUrl, It.IsAny<CancellationToken>()))
                           .Callback(() => calls.Add("delete"))
                           .ReturnsAsync(true);

        var result = await _handler.Handle(new UpdateProfileCommand(user.UserId, "Name", null, avatarBytes, false), CancellationToken.None);

        result.AvatarUrl.Should().Be($"{StorageBase}{user.UserId}_200.jpg");
        calls.Should().Equal("upload", "save", "delete");
    }

    [Fact]
    public async Task Handle_WhenAvatarUploadFails_ShouldKeepOldAvatarFile()
    {
        var user = User.Create("test@gmail.com", "pass", "Name", null, Roles.UserId);
        var oldUrl = $"{StorageBase}{user.UserId}_100.png";
        user.UpdateProfile(null, null, oldUrl, false);
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var avatarBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        _storageServiceMock.Setup(s => s.UploadFileAsync(avatarBytes, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                           .ThrowsAsync(new Exception("Upload timeout"));

        Func<Task> act = async () => await _handler.Handle(new UpdateProfileCommand(user.UserId, null, null, avatarBytes, false), CancellationToken.None);

        await act.Should().ThrowAsync<ServiceUnavailableException>().WithMessage(UserMessages.ImageStorageFailed);
        _storageServiceMock.Verify(s => s.DeleteFileByUrlAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        user.AvatarUrl.Should().Be(oldUrl);
    }

    [Fact]
    public async Task Handle_WhenOldAvatarBelongsToAnotherUser_ShouldNotDeleteIt()
    {
        var foreignUrl = $"{StorageBase}{Guid.NewGuid()}_100.png";
        var user = SetupUser(foreignUrl);
        _storageServiceMock.Setup(c => c.UploadFileAsync(It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                           .ReturnsAsync($"{StorageBase}{user.UserId}_200.png");

        await _handler.Handle(new UpdateProfileCommand(user.UserId, null, null, [0x89, 0x50, 0x4E, 0x47], false), CancellationToken.None);

        _storageServiceMock.Verify(s => s.DeleteFileByUrlAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenOldAvatarIsOnForeignHost_ShouldNotDeleteIt()
    {
        var user = SetupUser("https://evil.example.com/storage/v1/object/public/avatars/victim.png");

        await _handler.Handle(new UpdateProfileCommand(user.UserId, null, null, null, RemoveAvatar: true), CancellationToken.None);

        user.AvatarUrl.Should().BeNull();
        _storageServiceMock.Verify(s => s.DeleteFileByUrlAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenOldAvatarDeleteThrows_ShouldStillSucceed()
    {
        var user = User.Create("test@gmail.com", "pass", "Name", null, Roles.UserId);
        var oldUrl = $"{StorageBase}{user.UserId}_100.png";
        user.UpdateProfile(null, null, oldUrl, false);
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _storageServiceMock.Setup(c => c.DeleteFileByUrlAsync(oldUrl, It.IsAny<CancellationToken>()))
                           .ThrowsAsync(new HttpRequestException("down"));

        var result = await _handler.Handle(new UpdateProfileCommand(user.UserId, null, null, null, RemoveAvatar: true), CancellationToken.None);

        result.AvatarUrl.Should().BeNull();
    }

    [Fact]
    public async Task Handle_WhenRemoveAvatarRequested_ShouldDeleteOwnFileAfterSave()
    {
        var user = User.Create("test@gmail.com", "pass", "Name", null, Roles.UserId);
        var oldUrl = $"{StorageBase}{user.UserId}/avatar.png";
        user.UpdateProfile(null, null, oldUrl, false);
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var calls = new List<string>();
        _userRepoMock.Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
                     .Callback(() => calls.Add("save")).Returns(Task.CompletedTask);
        _storageServiceMock.Setup(c => c.DeleteFileByUrlAsync(oldUrl, It.IsAny<CancellationToken>()))
                           .Callback(() => calls.Add("delete")).ReturnsAsync(true);

        var result = await _handler.Handle(new UpdateProfileCommand(user.UserId, null, null, null, RemoveAvatar: true), CancellationToken.None);

        result.AvatarUrl.Should().BeNull();
        calls.Should().Equal("save", "delete");
    }

    [Fact]
    public async Task Handle_WhenOnlyProfileDetailsUpdated_ShouldNotCallStorageService()
    {
        var currentAvatar = "https://supabase.co/avatar.png";
        var user = SetupUser(currentAvatar);

        var command = new UpdateProfileCommand(user.UserId, "New Name", "0988888888", null, false);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.AvatarUrl.Should().Be(currentAvatar);
        result.FullName.Should().Be("New Name");
        result.PhoneNumber.Should().Be("0988888888");

        _storageServiceMock.Verify(s => s.DeleteFileByUrlAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _storageServiceMock.Verify(s => s.UploadFileAsync(It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenUserNotFound_ShouldThrowNotFoundException()
    {
        var userId = Guid.NewGuid();
        _userRepoMock.Setup(r => r.GetByIdAsync(userId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync((User?)null);

        var command = new UpdateProfileCommand(userId, "Name", null, null, false);

        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>()
                 .WithMessage(AuthMessages.UserNotFound);
    }

    [Theory]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, "png", "image/png")]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }, "gif", "image/gif")]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 0x00, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50 }, "webp", "image/webp")]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "jpg", "image/jpeg")]
    public async Task Handle_WhenVariousImageFormatsProvided_ShouldDetectExtensionAndContentType(byte[] imageBytes, string expectedExt, string expectedContentType)
    {
        var user = SetupUser();

        string? capturedFileName = null;
        string? capturedContentType = null;
        _storageServiceMock.Setup(s => s.UploadFileAsync(imageBytes, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                           .Callback<byte[], string, string, CancellationToken>((_, fn, ct, _) =>
                           {
                               capturedFileName = fn;
                               capturedContentType = ct;
                           })
                           .ReturnsAsync("https://supabase.co/mocked_upload");

        var command = new UpdateProfileCommand(user.UserId, null, null, imageBytes, false);
        var result = await _handler.Handle(command, CancellationToken.None);

        result.AvatarUrl.Should().Be("https://supabase.co/mocked_upload");
        capturedFileName.Should().StartWith($"{user.UserId}_").And.EndWith($".{expectedExt}");
        capturedContentType.Should().Be(expectedContentType);
    }

    [Fact]
    public async Task Handle_WhenImageFormatUnknown_ShouldRejectWithoutUpload()
    {
        var user = SetupUser();

        Func<Task> act = async () => await _handler.Handle(
            new UpdateProfileCommand(user.UserId, null, null, [0x01, 0x02, 0x03, 0x04], false), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage(UserMessages.UnsupportedImageFormat);
        _storageServiceMock.Verify(s => s.UploadFileAsync(It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenAvatarUrlInvalidScheme_ShouldThrowBusinessRuleException()
    {
        var user = SetupUser();

        var command = new UpdateProfileCommand(user.UserId, null, null, null, false, AvatarUrl: "http://insecure.com/avatar.jpg");
        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>()
                 .WithMessage(UserMessages.InvalidAvatarUrl);
    }

    [Theory]
    [InlineData("https://evil.example.com/avatar.jpg")]
    [InlineData("https://lh3.googleusercontent.com.evil.example.com/a.jpg")]
    [InlineData("https://myproject.supabase.co.evil.example.com/storage/v1/object/public/avatars/x.png")]
    public async Task Handle_WhenAvatarUrlHostNotAllowed_ShouldThrowBusinessRuleException(string url)
    {
        var user = SetupUser();

        Func<Task> act = async () => await _handler.Handle(
            new UpdateProfileCommand(user.UserId, null, null, null, false, AvatarUrl: url), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage(UserMessages.InvalidAvatarUrl);
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenAvatarUrlIsOnConfiguredStorage_ShouldAccept()
    {
        var user = SetupUser();
        var url = $"{StorageBase}{user.UserId}_1.png";

        var result = await _handler.Handle(new UpdateProfileCommand(user.UserId, null, null, null, false, AvatarUrl: url), CancellationToken.None);

        result.AvatarUrl.Should().Be(url);
    }

    [Fact]
    public async Task Handle_WhenRequiredRoleDoesNotMatch_ShouldThrowForbiddenException()
    {
        var user = SetupUser();

        var command = new UpdateProfileCommand(user.UserId, "New Name", null, null, false, RequiredRole: "Staff");
        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>()
                 .WithMessage(UserMessages.OnlyStaffCanBeManaged);
    }

    [Fact]
    public async Task Handle_WhenGoogleAvatarUrlPassedDirectly_ShouldUpdateThenRemoveOwnOldFile()
    {
        var user = User.Create("test@gmail.com", "pass", "Name", null, Roles.UserId);
        var oldUrl = $"{StorageBase}{user.UserId}_100.png";
        user.UpdateProfile(null, null, oldUrl, false);
        _userRepoMock.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var newUrl = "https://lh3.googleusercontent.com/avatar_test";
        var result = await _handler.Handle(new UpdateProfileCommand(user.UserId, null, null, null, false, AvatarUrl: newUrl), CancellationToken.None);

        result.AvatarUrl.Should().Be(newUrl);
        _storageServiceMock.Verify(s => s.DeleteFileByUrlAsync(oldUrl, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenStaffEmailDiffers_ShouldRejectEmailChange()
    {
        var staff = SetupStaff("current@gmail.com");

        var command = new UpdateProfileCommand(staff.UserId, "Name", null, null, false, Email: "attacker@gmail.com", RequiredRole: Roles.Staff);
        Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.EmailChangeNotAllowed);
        ex.Which.Message.Should().Be(UserMessages.StaffEmailChangeNotAllowed);
        staff.Email.Should().Be("current@gmail.com");
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("current@gmail.com")]
    [InlineData(" CURRENT@gmail.com ")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Handle_WhenStaffEmailSameOrEmpty_ShouldIgnoreEmail(string? email)
    {
        var staff = SetupStaff("current@gmail.com");

        var result = await _handler.Handle(
            new UpdateProfileCommand(staff.UserId, "New Name", null, null, false, Email: email, RequiredRole: Roles.Staff),
            CancellationToken.None);

        result.FullName.Should().Be("New Name");
        staff.Email.Should().Be("current@gmail.com");
    }

    [Fact]
    public async Task Handle_WhenManagerEditsStaffOfOwnLot_ShouldUpdate()
    {
        var managerId = Guid.NewGuid();
        var staff = SetupStaff();
        SetupAssignments(staff.UserId, Guid.NewGuid(), managerId);

        var result = await _handler.Handle(
            new UpdateProfileCommand(staff.UserId, "New Name", null, RequiredRole: Roles.Staff, ActingManagerUserId: managerId),
            CancellationToken.None);

        result.FullName.Should().Be("New Name");
    }

    [Fact]
    public async Task Handle_WhenManagerEditsStaffOfAnotherLot_ShouldThrowForbidden()
    {
        var staff = SetupStaff();
        SetupAssignments(staff.UserId, Guid.NewGuid(), null);

        Func<Task> act = async () => await _handler.Handle(
            new UpdateProfileCommand(staff.UserId, "Hijack", null, RequiredRole: Roles.Staff, ActingManagerUserId: Guid.NewGuid()),
            CancellationToken.None);

        var ex = await act.Should().ThrowAsync<ForbiddenException>();
        ex.Which.Message.Should().Be(UserMessages.StaffNotInManagedLot);
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenManagerEditsUnassignedStaff_ShouldThrowForbidden()
    {
        var staff = SetupStaff();
        SetupAssignments(staff.UserId);

        Func<Task> act = async () => await _handler.Handle(
            new UpdateProfileCommand(staff.UserId, "Hijack", null, RequiredRole: Roles.Staff, ActingManagerUserId: Guid.NewGuid()),
            CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Handle_WhenAssignmentLookupFails_ShouldPropagateServiceUnavailable()
    {
        var staff = SetupStaff();
        _assignmentGatewayMock
            .Setup(g => g.GetActiveAssignmentsForStaffAsync(staff.UserId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ServiceUnavailableException(ErrorCodes.ServiceUnavailable, UserMessages.StaffAssignmentLookupFailed));

        Func<Task> act = async () => await _handler.Handle(
            new UpdateProfileCommand(staff.UserId, "Name", null, RequiredRole: Roles.Staff, ActingManagerUserId: Guid.NewGuid()),
            CancellationToken.None);

        await act.Should().ThrowAsync<ServiceUnavailableException>();
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenManagerScopeRequestedWithoutGateway_ShouldFailClosed()
    {
        var staff = SetupStaff();
        var handler = new UpdateProfileHandler(_userRepoMock.Object, _storageServiceMock.Object);

        Func<Task> act = async () => await handler.Handle(
            new UpdateProfileCommand(staff.UserId, "Name", null, RequiredRole: Roles.Staff, ActingManagerUserId: Guid.NewGuid()),
            CancellationToken.None);

        await act.Should().ThrowAsync<ServiceUnavailableException>();
    }
}
