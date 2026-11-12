using FluentAssertions;
using Moq;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.ResendVehicleShare;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.RevokeVehicleShare;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.ShareVehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetVehicleShares;
using SmartParking.Vehicle.Application.Features.Vehicles.Queries.CheckShareRecipient;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Domain.Entities;
using SmartParking.Vehicle.Domain.Enums;
using SmartParking.Vehicle.Domain.Interfaces;
using Xunit;
using VehicleEntity = SmartParking.Vehicle.Domain.Entities.Vehicle;

namespace SmartParking.Vehicle.Tests;

public class VehicleSharingTests
{
    private readonly Guid _ownerUserId = Guid.NewGuid();
    private readonly Guid _recipientUserId = Guid.NewGuid();
    private readonly Guid _vehicleId = Guid.NewGuid();
    private const string LicensePlate = "51H-123.45";
    private const string RecipientEmail = "recipient@example.com";

    private readonly Mock<IVehicleRepository> _vehicleRepoMock = new();
    private readonly Mock<IVehicleShareRepository> _shareRepoMock = new();
    private readonly Mock<IUserLookupService> _userLookupMock = new();
    private readonly Mock<IVehicleNotificationSender> _notificationMock = new();

    private VehicleEntity CreateTestVehicle()
    {
        return VehicleEntity.Create(
            _ownerUserId,
            LicensePlate,
            "51H12345",
            "veh-51h-12345");
    }

    [Fact]
    public void VehicleShare_Create_ShouldInitializeCorrectly()
    {
        var share = VehicleShare.Create(_vehicleId, _ownerUserId, _recipientUserId, " TEST@Example.COM ", " Em Trai ");

        share.Id.Should().NotBeEmpty();
        share.VehicleId.Should().Be(_vehicleId);
        share.OwnerUserId.Should().Be(_ownerUserId);
        share.SharedWithUserId.Should().Be(_recipientUserId);
        share.RecipientEmail.Should().Be("test@example.com");
        share.RecipientName.Should().Be("Em Trai");
        share.Status.Should().Be(VehicleShareStatus.Active);
        share.AcceptedAt.Should().NotBeNull();
        share.RevokedAt.Should().BeNull();
    }

    [Fact]
    public void VehicleShare_Revoke_ShouldUpdateStatusAndTimestamp()
    {
        var share = VehicleShare.Create(_vehicleId, _ownerUserId, _recipientUserId, RecipientEmail);
        share.Revoke();

        share.Status.Should().Be(VehicleShareStatus.Revoked);
        share.RevokedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task ShareVehicleHandler_WhenUserNotFoundInIdentity_ThrowsNotFoundException()
    {
        var vehicle = CreateTestVehicle();
        _vehicleRepoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _userLookupMock.Setup(u => u.FindUserByEmailAsync(RecipientEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserLookupResult?)null);

        var vehicleAccess = new VehicleAccess(_vehicleRepoMock.Object, _shareRepoMock.Object);
        var handler = new ShareVehicleHandler(vehicleAccess, _shareRepoMock.Object, _userLookupMock.Object, _notificationMock.Object);

        var act = () => handler.Handle(new ShareVehicleCommand(vehicle.Id, _ownerUserId, RecipientEmail, "Test"), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<NotFoundException>();
        ex.Which.Message.Should().Be(VehicleMessages.UserNotFound);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Manager")]
    [InlineData("Staff")]
    public async Task ShareVehicleHandler_WhenRecipientNotUserRole_ThrowsBusinessRuleException(string nonUserRole)
    {
        var vehicle = CreateTestVehicle();
        _vehicleRepoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _userLookupMock.Setup(u => u.FindUserByEmailAsync(RecipientEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserLookupResult(_recipientUserId, RecipientEmail, "Staff User", null, true, nonUserRole));

        var vehicleAccess = new VehicleAccess(_vehicleRepoMock.Object, _shareRepoMock.Object);
        var handler = new ShareVehicleHandler(vehicleAccess, _shareRepoMock.Object, _userLookupMock.Object, _notificationMock.Object);

        var act = () => handler.Handle(new ShareVehicleCommand(vehicle.Id, _ownerUserId, RecipientEmail, "Test"), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.Message.Should().Be(VehicleMessages.OnlyUserRoleAllowed);
    }

    [Fact]
    public async Task ShareVehicleHandler_WhenSharingToSelf_ThrowsBusinessRuleException()
    {
        var vehicle = CreateTestVehicle();
        _vehicleRepoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _userLookupMock.Setup(u => u.FindUserByEmailAsync(RecipientEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserLookupResult(_ownerUserId, RecipientEmail, "Owner Name", null, true));

        var vehicleAccess = new VehicleAccess(_vehicleRepoMock.Object, _shareRepoMock.Object);
        var handler = new ShareVehicleHandler(vehicleAccess, _shareRepoMock.Object, _userLookupMock.Object, _notificationMock.Object);

        var act = () => handler.Handle(new ShareVehicleCommand(vehicle.Id, _ownerUserId, RecipientEmail, "Self"), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.Message.Should().Be(VehicleMessages.CannotShareToSelf);
    }

    [Fact]
    public async Task ShareVehicleHandler_WhenMaxSharesReached_ThrowsBusinessRuleException()
    {
        var vehicle = CreateTestVehicle();
        _vehicleRepoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _userLookupMock.Setup(u => u.FindUserByEmailAsync(RecipientEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserLookupResult(_recipientUserId, RecipientEmail, "Friend", null, true));

        _shareRepoMock.Setup(r => r.CountActiveSharesByVehicleIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(5); // Maximum is 5

        var vehicleAccess = new VehicleAccess(_vehicleRepoMock.Object, _shareRepoMock.Object);
        var handler = new ShareVehicleHandler(vehicleAccess, _shareRepoMock.Object, _userLookupMock.Object, _notificationMock.Object);

        var act = () => handler.Handle(new ShareVehicleCommand(vehicle.Id, _ownerUserId, RecipientEmail, "Friend"), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.Message.Should().Be(VehicleMessages.MaxSharesReached);
    }

    [Fact]
    public async Task ShareVehicleHandler_WhenDuplicateActiveShare_ThrowsConflictException()
    {
        var vehicle = CreateTestVehicle();
        _vehicleRepoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _userLookupMock.Setup(u => u.FindUserByEmailAsync(RecipientEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserLookupResult(_recipientUserId, RecipientEmail, "Friend", null, true));

        _shareRepoMock.Setup(r => r.CountActiveSharesByVehicleIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var existingShare = VehicleShare.Create(vehicle.Id, _ownerUserId, _recipientUserId, RecipientEmail);
        _shareRepoMock.Setup(r => r.GetActiveShareByVehicleAndEmailAsync(vehicle.Id, RecipientEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingShare);

        var vehicleAccess = new VehicleAccess(_vehicleRepoMock.Object, _shareRepoMock.Object);
        var handler = new ShareVehicleHandler(vehicleAccess, _shareRepoMock.Object, _userLookupMock.Object, _notificationMock.Object);

        var act = () => handler.Handle(new ShareVehicleCommand(vehicle.Id, _ownerUserId, RecipientEmail, "Friend"), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<ConflictException>();
        ex.Which.Message.Should().Be(VehicleMessages.VehicleAlreadySharedWithUser);
    }

    [Fact]
    public async Task ShareVehicleHandler_WhenValid_SavesShareAndSendsNotification()
    {
        var vehicle = CreateTestVehicle();
        _vehicleRepoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _userLookupMock.Setup(u => u.FindUserByEmailAsync(RecipientEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserLookupResult(_recipientUserId, RecipientEmail, "John Doe", null, true));

        _userLookupMock.Setup(u => u.FindUserByIdAsync(_ownerUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserLookupResult(_ownerUserId, "owner@example.com", "Alice Owner", null, true));

        _shareRepoMock.Setup(r => r.CountActiveSharesByVehicleIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        _shareRepoMock.Setup(r => r.GetActiveShareByVehicleAndEmailAsync(vehicle.Id, RecipientEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync((VehicleShare?)null);

        var vehicleAccess = new VehicleAccess(_vehicleRepoMock.Object, _shareRepoMock.Object);
        var handler = new ShareVehicleHandler(vehicleAccess, _shareRepoMock.Object, _userLookupMock.Object, _notificationMock.Object);

        var result = await handler.Handle(new ShareVehicleCommand(vehicle.Id, _ownerUserId, RecipientEmail, "My Brother"), CancellationToken.None);

        result.Should().NotBeNull();
        result.VehicleId.Should().Be(vehicle.Id);
        result.RecipientEmail.Should().Be(RecipientEmail);
        result.RecipientName.Should().Be("My Brother");
        result.Status.Should().Be("Active");

        _shareRepoMock.Verify(r => r.AddAsync(It.IsAny<VehicleShare>(), It.IsAny<CancellationToken>()), Times.Once);
        _shareRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _notificationMock.Verify(n => n.SendVehicleShareGrantedNotificationAsync(
            _recipientUserId,
            "Alice Owner",
            vehicle.LicensePlate,
            It.IsAny<Guid>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RevokeVehicleShareHandler_WhenValid_RevokesAndSendsNotification()
    {
        var vehicle = CreateTestVehicle();
        var share = VehicleShare.Create(vehicle.Id, _ownerUserId, _recipientUserId, RecipientEmail);

        _vehicleRepoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _shareRepoMock.Setup(r => r.GetByIdAsync(share.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(share);

        _userLookupMock.Setup(u => u.FindUserByIdAsync(_ownerUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserLookupResult(_ownerUserId, "owner@example.com", "Alice Owner", null, true));

        var vehicleAccess = new VehicleAccess(_vehicleRepoMock.Object, _shareRepoMock.Object);
        var handler = new RevokeVehicleShareHandler(vehicleAccess, _shareRepoMock.Object, _userLookupMock.Object, _notificationMock.Object);

        await handler.Handle(new RevokeVehicleShareCommand(vehicle.Id, share.Id, _ownerUserId), CancellationToken.None);

        share.Status.Should().Be(VehicleShareStatus.Revoked);
        _shareRepoMock.Verify(r => r.Update(share), Times.Once);
        _shareRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _notificationMock.Verify(n => n.SendVehicleShareRevokedNotificationAsync(
            _recipientUserId,
            "Alice Owner",
            vehicle.LicensePlate,
            share.Id,
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ResendVehicleShareHandler_WhenValid_ReSendsNotification()
    {
        var vehicle = CreateTestVehicle();
        var share = VehicleShare.Create(vehicle.Id, _ownerUserId, _recipientUserId, RecipientEmail);

        _vehicleRepoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _shareRepoMock.Setup(r => r.GetByIdAsync(share.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(share);

        _userLookupMock.Setup(u => u.FindUserByIdAsync(_ownerUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserLookupResult(_ownerUserId, "owner@example.com", "Alice Owner", null, true));

        var vehicleAccess = new VehicleAccess(_vehicleRepoMock.Object, _shareRepoMock.Object);
        var handler = new ResendVehicleShareHandler(vehicleAccess, _shareRepoMock.Object, _userLookupMock.Object, _notificationMock.Object);

        await handler.Handle(new ResendVehicleShareCommand(vehicle.Id, share.Id, _ownerUserId), CancellationToken.None);

        _notificationMock.Verify(n => n.SendVehicleShareGrantedNotificationAsync(
            _recipientUserId,
            "Alice Owner",
            vehicle.LicensePlate,
            share.Id,
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetVehicleSharesHandler_WhenOwner_ReturnsListOfShares()
    {
        var vehicle = CreateTestVehicle();
        var share1 = VehicleShare.Create(vehicle.Id, _ownerUserId, _recipientUserId, RecipientEmail, "Friend 1");
        var share2 = VehicleShare.Create(vehicle.Id, _ownerUserId, Guid.NewGuid(), "another@example.com", "Friend 2");

        _vehicleRepoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _shareRepoMock.Setup(r => r.GetActiveSharesByVehicleIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<VehicleShare> { share1, share2 });

        var vehicleAccess = new VehicleAccess(_vehicleRepoMock.Object, _shareRepoMock.Object);
        var handler = new GetVehicleSharesHandler(vehicleAccess, _shareRepoMock.Object);

        var result = await handler.Handle(new GetVehicleSharesQuery(vehicle.Id, _ownerUserId), CancellationToken.None);

        result.Should().HaveCount(2);
        result[0].RecipientEmail.Should().Be(RecipientEmail);
        result[1].RecipientEmail.Should().Be("another@example.com");
    }

    [Fact]
    public async Task CheckShareRecipientHandler_WhenUserNotFound_ThrowsNotFoundException()
    {
        var vehicle = CreateTestVehicle();
        _vehicleRepoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _userLookupMock.Setup(u => u.FindUserByEmailAsync(RecipientEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserLookupResult?)null);

        var vehicleAccess = new VehicleAccess(_vehicleRepoMock.Object, _shareRepoMock.Object);
        var handler = new CheckShareRecipientHandler(vehicleAccess, _shareRepoMock.Object, _userLookupMock.Object);

        var act = () => handler.Handle(new CheckShareRecipientQuery(vehicle.Id, _ownerUserId, RecipientEmail), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<NotFoundException>();
        ex.Which.Message.Should().Be(VehicleMessages.UserNotFound);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Staff")]
    [InlineData("Manager")]
    public async Task CheckShareRecipientHandler_WhenUserNotUserRole_ThrowsBusinessRuleException(string nonUserRole)
    {
        var vehicle = CreateTestVehicle();
        _vehicleRepoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _userLookupMock.Setup(u => u.FindUserByEmailAsync(RecipientEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserLookupResult(_recipientUserId, RecipientEmail, "Operator", null, true, nonUserRole));

        var vehicleAccess = new VehicleAccess(_vehicleRepoMock.Object, _shareRepoMock.Object);
        var handler = new CheckShareRecipientHandler(vehicleAccess, _shareRepoMock.Object, _userLookupMock.Object);

        var act = () => handler.Handle(new CheckShareRecipientQuery(vehicle.Id, _ownerUserId, RecipientEmail), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.Message.Should().Be(VehicleMessages.OnlyUserRoleAllowed);
    }

    [Fact]
    public async Task CheckShareRecipientHandler_WhenSharingToSelf_ThrowsBusinessRuleException()
    {
        var vehicle = CreateTestVehicle();
        _vehicleRepoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _userLookupMock.Setup(u => u.FindUserByEmailAsync(RecipientEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserLookupResult(_ownerUserId, RecipientEmail, "Owner", null, true, "User"));

        var vehicleAccess = new VehicleAccess(_vehicleRepoMock.Object, _shareRepoMock.Object);
        var handler = new CheckShareRecipientHandler(vehicleAccess, _shareRepoMock.Object, _userLookupMock.Object);

        var act = () => handler.Handle(new CheckShareRecipientQuery(vehicle.Id, _ownerUserId, RecipientEmail), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.Message.Should().Be(VehicleMessages.CannotShareToSelf);
    }

    [Fact]
    public async Task CheckShareRecipientHandler_WhenAlreadyActiveShare_ThrowsConflictException()
    {
        var vehicle = CreateTestVehicle();
        _vehicleRepoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _userLookupMock.Setup(u => u.FindUserByEmailAsync(RecipientEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserLookupResult(_recipientUserId, RecipientEmail, "Friend", null, true, "User"));

        var existingShare = VehicleShare.Create(vehicle.Id, _ownerUserId, _recipientUserId, RecipientEmail);
        _shareRepoMock.Setup(r => r.GetActiveShareByVehicleAndEmailAsync(vehicle.Id, RecipientEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingShare);

        var vehicleAccess = new VehicleAccess(_vehicleRepoMock.Object, _shareRepoMock.Object);
        var handler = new CheckShareRecipientHandler(vehicleAccess, _shareRepoMock.Object, _userLookupMock.Object);

        var act = () => handler.Handle(new CheckShareRecipientQuery(vehicle.Id, _ownerUserId, RecipientEmail), CancellationToken.None);

        var ex = await act.Should().ThrowAsync<ConflictException>();
        ex.Which.Message.Should().Be(VehicleMessages.VehicleAlreadySharedWithUser);
    }

    [Fact]
    public async Task CheckShareRecipientHandler_WhenValid_ReturnsRecipientDetails()
    {
        var vehicle = CreateTestVehicle();
        _vehicleRepoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _userLookupMock.Setup(u => u.FindUserByEmailAsync(RecipientEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserLookupResult(_recipientUserId, RecipientEmail, "Nguyen Van Em", null, true, "User"));

        _shareRepoMock.Setup(r => r.CountActiveSharesByVehicleIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        _shareRepoMock.Setup(r => r.GetActiveShareByVehicleAndEmailAsync(vehicle.Id, RecipientEmail, It.IsAny<CancellationToken>()))
            .ReturnsAsync((VehicleShare?)null);

        var vehicleAccess = new VehicleAccess(_vehicleRepoMock.Object, _shareRepoMock.Object);
        var handler = new CheckShareRecipientHandler(vehicleAccess, _shareRepoMock.Object, _userLookupMock.Object);

        var result = await handler.Handle(new CheckShareRecipientQuery(vehicle.Id, _ownerUserId, RecipientEmail), CancellationToken.None);

        result.Should().NotBeNull();
        result.UserId.Should().Be(_recipientUserId);
        result.Email.Should().Be(RecipientEmail);
        result.FullName.Should().Be("Nguyen Van Em");
        result.Role.Should().Be("User");
    }

    [Fact]
    public void VehicleDto_From_WhenSharedUser_ShouldTurnAutoPaymentOff()
    {
        var vehicle = CreateTestVehicle();
        vehicle.UpdateDetails(
            licensePlate: vehicle.LicensePlate,
            normalizedLicensePlate: vehicle.NormalizedLicensePlate,
            vehicleCode: vehicle.VehicleCode,
            vehicleType: vehicle.VehicleType,
            engineType: vehicle.EngineType,
            vehicleBrand: vehicle.VehicleBrand,
            vehicleModel: vehicle.VehicleModel,
            customName: vehicle.CustomName,
            vehicleColor: vehicle.VehicleColor,
            autoPayment: true);

        vehicle.AutoPayment.Should().BeTrue();

        // For owner: AutoPayment remains true
        var ownerDto = VehicleDto.From(vehicle, _ownerUserId);
        ownerDto.AutoPayment.Should().BeTrue();
        ownerDto.AccessRole.Should().Be(VehicleAccessRoles.Owner);

        // For shared user: AutoPayment must be turned off (false)
        var sharedDto = VehicleDto.From(vehicle, _recipientUserId, "Anh Trai");
        sharedDto.AutoPayment.Should().BeFalse();
        sharedDto.AccessRole.Should().Be(VehicleAccessRoles.Shared);
        sharedDto.SharedBy.Should().Be("Anh Trai");
    }

    [Fact]
    public async Task GetManageableAsync_WhenUserIsActiveSharedRecipient_ThrowsForbiddenException()
    {
        var vehicle = CreateTestVehicle();
        _vehicleRepoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _shareRepoMock.Setup(r => r.HasActiveShareAsync(vehicle.Id, _recipientUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var vehicleAccess = new VehicleAccess(_vehicleRepoMock.Object, _shareRepoMock.Object);

        var act = () => vehicleAccess.GetManageableAsync(vehicle.Id, _recipientUserId, CancellationToken.None);

        var ex = await act.Should().ThrowAsync<ForbiddenException>();
        ex.Which.Message.Should().Be(VehicleMessages.SharedUserCannotManageVehicle);
    }

    [Fact]
    public async Task GetManageableAsync_WhenUserHasNoAccess_ThrowsNotFoundException()
    {
        var vehicle = CreateTestVehicle();
        var strangerId = Guid.NewGuid();
        _vehicleRepoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _shareRepoMock.Setup(r => r.HasActiveShareAsync(vehicle.Id, strangerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var vehicleAccess = new VehicleAccess(_vehicleRepoMock.Object, _shareRepoMock.Object);

        var act = () => vehicleAccess.GetManageableAsync(vehicle.Id, strangerId, CancellationToken.None);

        var ex = await act.Should().ThrowAsync<NotFoundException>();
        ex.Which.Message.Should().Be(VehicleMessages.VehicleNotFound);
    }
}

