using FluentAssertions;
using FluentValidation.TestHelper;
using Grpc.Core;
using MediatR;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Session.API.Grpc;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Images;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Queries.GetActiveSessionByUser;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionForGrpc;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Session.Tests.API;
using SmartParking.Shared.Grpc.Session;
using Xunit;

namespace SmartParking.Session.Tests.Application;

/// <summary>
/// Regression tests for C6 validation, M12 image checks, M23 slot compensation, L19 image URLs and M24 gRPC fallback.
/// </summary>
public class SessionSecurityRegressionTests
{
    private static readonly byte[] Jpeg = { 0xFF, 0xD8, 0xFF, 0xE0, 0x00 };

    private static ConfirmCheckOutCommand CheckOut(long? fee = null, string? reason = null) =>
        new(SessionId: Guid.NewGuid(), EntryLicensePlate: string.Empty, ExitLicensePlate: "51K-882.99", AssignedSlot: null,
            Confidence: 95.0, TotalFeeVnd: fee, FullImageBytes: null, FullImageContentType: null, CroppedPlateDataUrl: null,
            FeeOverrideReason: reason);

    private static ParkingSession Session(string entryFullPath = "", Guid? ownerId = null) =>
        ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", "51K-882.99", entryFullPath, null, 95.0, true,
            SessionPricingSnapshot.Default, ownerUserId: ownerId);

    // ---- C6: validator ----

    [Fact]
    public void CheckOutValidator_NegativeFee_HasError()
    {
        new ConfirmCheckOutCommandValidator().TestValidate(CheckOut(fee: -1, reason: "x"))
            .ShouldHaveValidationErrorFor(x => x.TotalFeeVnd)
            .WithErrorMessage(SessionMessages.FeeOverrideNegative);
    }

    [Fact]
    public void CheckOutValidator_ReasonOver200_HasError()
    {
        new ConfirmCheckOutCommandValidator().TestValidate(CheckOut(fee: 0, reason: new string('a', 201)))
            .ShouldHaveValidationErrorFor(x => x.FeeOverrideReason);
    }

    [Fact]
    public void CheckOutValidator_ZeroFeeWithReason_IsValid()
    {
        new ConfirmCheckOutCommandValidator().TestValidate(CheckOut(fee: 0, reason: new string('a', 200)))
            .ShouldNotHaveAnyValidationErrors();
    }

    // ---- M12: magic bytes ----

    [Fact]
    public void ImageFormat_DetectsJpegAndPng_RejectsOthers()
    {
        SessionImageFormat.Detect(Jpeg).Should().Be("image/jpeg");
        SessionImageFormat.Detect(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }).Should().Be("image/png");
        SessionImageFormat.Detect("<html>"u8).Should().BeNull();
        SessionImageFormat.Detect(ReadOnlySpan<byte>.Empty).Should().BeNull();
    }

    // ---- M12 + M23: check-in ----

    private readonly Mock<IParkingSessionRepository> _repoMock = new();
    private readonly Mock<IUnitOfWork> _uowMock = new();
    private readonly Mock<ISessionImageStorage> _storageMock = new();
    private readonly Mock<IParkingLotGrpcGateway> _gatewayMock = new();
    private readonly Mock<IVehicleGrpcGateway> _vehicleMock = new();
    private readonly Mock<INotificationSender> _notificationsMock = new();
    private readonly Mock<ILogger<ConfirmCheckInCommandHandler>> _checkInLoggerMock = new();

    private ConfirmCheckInCommandHandler CheckInHandler() =>
        new(_repoMock.Object, _uowMock.Object, _storageMock.Object, _gatewayMock.Object, _vehicleMock.Object,
            _notificationsMock.Object, _checkInLoggerMock.Object);

    private static ConfirmCheckInCommand CheckIn(Guid lotId, byte[]? image = null, string? imageType = null, string? cropped = null) =>
        new(LicensePlate: "51K-882.99", AssignedSlot: "G-A01", Confidence: 96.0, AutoAccepted: true,
            FullImageBytes: image, FullImageContentType: imageType, CroppedPlateDataUrl: cropped, ParkingLotId: lotId);

    private void SlotOccupies(Guid lotId, Guid slotId) =>
        _gatewayMock.Setup(g => g.OccupySlotAsync(lotId, "G-A01", It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OccupySlotResult(true, "ok", slotId, "G-A01", lotId, SessionPricingSnapshot.Default));

    [Fact]
    public async Task CheckIn_FakeImage_IsRejectedBeforeSlotIsOccupied()
    {
        var lotId = Guid.NewGuid();

        var ex = await Assert.ThrowsAsync<BadRequestException>(
            () => CheckInHandler().Handle(CheckIn(lotId, "<svg/>"u8.ToArray(), "image/jpeg"), CancellationToken.None));

        ex.ErrorCode.Should().Be(ErrorCodes.InvalidImageFormat);
        _gatewayMock.Verify(g => g.OccupySlotAsync(It.IsAny<Guid?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CheckIn_FakeCroppedDataUrl_IsRejected()
    {
        var lotId = Guid.NewGuid();
        var dataUrl = "data:image/png;base64," + Convert.ToBase64String("<script>"u8.ToArray());

        var ex = await Assert.ThrowsAsync<BadRequestException>(
            () => CheckInHandler().Handle(CheckIn(lotId, cropped: dataUrl), CancellationToken.None));

        ex.ErrorCode.Should().Be(ErrorCodes.InvalidImageFormat);
    }

    [Fact]
    public async Task CheckIn_StoresDetectedContentType()
    {
        var lotId = Guid.NewGuid();
        SlotOccupies(lotId, Guid.NewGuid());
        _storageMock.Setup(s => s.UploadAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("p");

        await CheckInHandler().Handle(CheckIn(lotId, Jpeg, "text/html"), CancellationToken.None);

        _storageMock.Verify(s => s.UploadAsync(It.IsAny<Guid>(), "entry-full", Jpeg, "image/jpeg", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CheckIn_SaveFails_ReleasesOccupiedSlotAndRethrows()
    {
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        SlotOccupies(lotId, slotId);
        _uowMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("db down"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => CheckInHandler().Handle(CheckIn(lotId), CancellationToken.None));

        _gatewayMock.Verify(g => g.ReleaseSlotAsync(slotId, "G-A01", lotId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CheckIn_UploadFails_ReleasesOccupiedSlot()
    {
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        SlotOccupies(lotId, slotId);
        _storageMock.Setup(s => s.UploadAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("storage down"));

        await Assert.ThrowsAsync<HttpRequestException>(() => CheckInHandler().Handle(CheckIn(lotId, Jpeg, "image/jpeg"), CancellationToken.None));

        _gatewayMock.Verify(g => g.ReleaseSlotAsync(slotId, "G-A01", lotId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CheckIn_SaveAndReleaseBothFail_RethrowsOriginalError()
    {
        var lotId = Guid.NewGuid();
        SlotOccupies(lotId, Guid.NewGuid());
        _uowMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("db down"));
        _gatewayMock.Setup(g => g.ReleaseSlotAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new RpcException(new Status(StatusCode.Unavailable, "down")));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CheckInHandler().Handle(CheckIn(lotId), CancellationToken.None));

        ex.Message.Should().Be("db down");
    }

    // ---- L19 ----

    [Fact]
    public void Dtos_WithoutEntryImage_HaveNullEntryFullImageUrl()
    {
        var session = Session(entryFullPath: string.Empty);

        ParkingSessionDto.From(session).EntryFullImageUrl.Should().BeNull();
        SessionHistoryItemDto.From(session).EntryFullImageUrl.Should().BeNull();
        ParkingSessionDetailDto.From(session).EntryFullImageUrl.Should().BeNull();
    }

    [Fact]
    public void Dtos_WithEntryImage_KeepEntryFullImageUrl()
    {
        var session = Session(entryFullPath: "sessions/x/entry-full.jpg");

        ParkingSessionDto.From(session).EntryFullImageUrl.Should().Be($"/api/v1/sessions/{session.Id}/images/entry-full");
        SessionHistoryItemDto.From(session).EntryFullImageUrl.Should().Be($"/api/v1/sessions/{session.Id}/images/entry-full");
        ParkingSessionDetailDto.From(session).EntryFullImageUrl.Should().Be($"/api/v1/sessions/{session.Id}/images/entry-full");
    }

    // ---- M24 ----

    [Fact]
    public async Task GrpcActiveSessionByUser_OnlyCompletedSessions_ReturnsNotFound()
    {
        var userId = Guid.NewGuid();
        var completed = Session("e.jpg", userId);
        completed.CompleteCheckOut("51K-882.99", null, null, 95.0);
        var repo = new Mock<IParkingSessionRepository>();
        repo.Setup(r => r.GetByOwnerUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ParkingSession> { completed });
        var handler = new GetActiveSessionByUserHandler(repo.Object);
        var sender = new Mock<ISender>();
        sender.Setup(s => s.Send(It.IsAny<GetActiveSessionByUserQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetActiveSessionByUserQuery q, CancellationToken ct) => handler.Handle(q, ct));
        var service = new SessionGrpcService(sender.Object);

        var ex = await Assert.ThrowsAsync<RpcException>(() => service.GetActiveSessionByUser(
            new GetActiveSessionByUserRequest { UserId = userId.ToString() }, new TestServerCallContext()));

        ex.StatusCode.Should().Be(StatusCode.NotFound);
    }
}
