using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Identity.Application.Features.Users.Commands.LinkVneid;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;

namespace SmartParking.Identity.Tests.UnitTests.Application.Users;

public class LinkVneidHandlerTests
{
    private readonly Mock<IVneidClient> _clientMock = new();
    private readonly Mock<IUserRepository> _userRepoMock = new();
    private readonly Mock<IVehicleSyncGateway> _vehicleSyncMock = new();
    private readonly LinkVneidHandler _handler;
    private readonly User _user = User.Create("me@gmail.com", "hash", "Me", null, Roles.UserId);
    private LinkVneidCommand Command => new(_user.UserId, "code", "verifier", "http://app/cb", "nonce");

    public LinkVneidHandlerTests()
    {
        _handler = new LinkVneidHandler(_clientMock.Object, _userRepoMock.Object, _vehicleSyncMock.Object);
        _userRepoMock.Setup(r => r.GetByIdAsync(_user.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(_user);
    }

    private void VneidReturns(string subject) =>
        _clientMock.Setup(c => c.ExchangeCodeAsync("code", "verifier", "http://app/cb", "nonce", It.IsAny<CancellationToken>()))
                   .ReturnsAsync(new VneidUserInfo(subject, "Me", "0911", null, null));

    [Fact]
    public async Task Handle_WhenSubjectIsFree_ShouldLinkAndFillPhone()
    {
        // Arrange
        VneidReturns("sub-free");

        // Act
        await _handler.Handle(Command, CancellationToken.None);

        // Assert
        _user.VneidSubject.Should().Be("sub-free");
        _user.IsVneidVerified.Should().BeTrue();
        _user.PhoneNumber.Should().Be("0911");
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenLinkingCitizenWithVehicles_ShouldSyncThemToTheAccount()
    {
        // Arrange
        IReadOnlyList<VneidVehicle> cars = [new("51K-123.45", "Car", "ev", "VinFast", "VF 8", "Trắng")];
        _clientMock.Setup(c => c.ExchangeCodeAsync("code", "verifier", "http://app/cb", "nonce", It.IsAny<CancellationToken>()))
                   .ReturnsAsync(new VneidUserInfo("sub-free", "Me", "0911", null, null, cars));

        // Act
        await _handler.Handle(Command, CancellationToken.None);

        // Assert
        _vehicleSyncMock.Verify(v => v.SyncVneidVehiclesAsync(_user.UserId, cars, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenSubjectBelongsToAnotherUser_ShouldThrow()
    {
        // Arrange
        VneidReturns("sub-taken");
        _userRepoMock.Setup(r => r.GetByVneidSubjectAsync("sub-taken", It.IsAny<CancellationToken>()))
                     .ReturnsAsync(User.CreateFromVneid("other@gmail.com", "Other", null, "sub-taken", Roles.UserId, true));

        // Act
        var act = () => _handler.Handle(Command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidAlreadyLinked);
        _user.VneidSubject.Should().BeNull();
    }

    [Fact]
    public async Task Handle_WhenAlreadyLinkedToSameSubject_ShouldDoNothing()
    {
        // Arrange
        _user.LinkVneid("sub-mine");
        VneidReturns("sub-mine");

        // Act
        await _handler.Handle(Command, CancellationToken.None);

        // Assert
        _userRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenUserHasAnotherVneid_ShouldThrow()
    {
        // Arrange
        _user.LinkVneid("sub-old");
        VneidReturns("sub-new");

        // Act
        var act = () => _handler.Handle(Command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(AuthMessages.VneidAlreadyLinked);
        _user.VneidSubject.Should().Be("sub-old");
    }
}
