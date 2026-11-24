using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.Application.Commands;

/// <summary>
/// Regression tests for C6 (fee override) and M22 (plate mismatch, slot fallback) on check-out.
/// </summary>
public class ConfirmCheckOutSecurityTests
{
    private const long ComputedFee = 30_000; // 60 minutes on the default tariff = first block.

    private readonly Mock<IParkingSessionRepository> _repoMock = new();
    private readonly Mock<IUnitOfWork> _uowMock = new();
    private readonly Mock<ISessionImageStorage> _storageMock = new();
    private readonly Mock<IParkingLotGrpcGateway> _gatewayMock = new();
    private readonly Mock<INotificationSender> _notificationsMock = new();
    private readonly Mock<ILogger<ConfirmCheckOutCommandHandler>> _loggerMock = new();
    private readonly ConfirmCheckOutCommandHandler _handler;
    private readonly Guid _lotId = Guid.NewGuid();
    private readonly ParkingSession _session;

    /// <summary>
    /// Creates the handler and an active session one hour old at <see cref="_lotId"/>.
    /// </summary>
    public ConfirmCheckOutSecurityTests()
    {
        _handler = new ConfirmCheckOutCommandHandler(
            _repoMock.Object, _uowMock.Object, _storageMock.Object, _gatewayMock.Object, _notificationsMock.Object, _loggerMock.Object,
            FixedTimeProvider.Daytime);
        _session = ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(), parkingLotId: _lotId, slotId: Guid.NewGuid(), slotCode: "G-A01",
            entryLicensePlate: "51K-882.99", entryFullImagePath: "e.jpg", entryCroppedPlatePath: null,
            entryConfidence: 95.0, entryAutoAccepted: true, pricing: SessionPricingSnapshot.Default,
            entryTimeUtc: FixedTimeProvider.DaytimeUtc.AddMinutes(-60));
        _repoMock.Setup(r => r.GetByIdAsync(_session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_session);
    }

    /// <summary>
    /// Builds a check-out command for the test session.
    /// </summary>
    /// <param name="role">Caller role.</param>
    /// <param name="fee">Requested fee override.</param>
    /// <param name="reason">Override reason.</param>
    /// <param name="exitPlate">Exit plate.</param>
    /// <param name="confirmMismatch">Plate mismatch confirmation.</param>
    /// <returns>The command.</returns>
    private ConfirmCheckOutCommand Command(
        string role, long? fee = null, string? reason = null, string exitPlate = "51K-882.99", bool confirmMismatch = false) =>
        new(SessionId: _session.Id, EntryLicensePlate: string.Empty, ExitLicensePlate: exitPlate, AssignedSlot: null,
            Confidence: 95.0, TotalFeeVnd: fee, FullImageBytes: null, FullImageContentType: null, CroppedPlateDataUrl: null,
            ParkingLotId: _lotId, StaffUserId: Guid.NewGuid(), StaffName: "Op", CallerRole: role,
            FeeOverrideReason: reason, ConfirmPlateMismatch: confirmMismatch, ExitTicketCode: _session.SessionCode);

    /// <summary>
    /// Counts warning logs written by the handler.
    /// </summary>
    /// <returns>Number of warning entries.</returns>
    private int WarningCount() =>
        _loggerMock.Invocations.Count(i => i.Method.Name == nameof(ILogger.Log) && (LogLevel)i.Arguments[0] == LogLevel.Warning);

    [Fact]
    public async Task Staff_SendingZeroFee_IsIgnored()
    {
        var result = await _handler.Handle(Command(SessionRoles.Staff, fee: 0, reason: "free"), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(ComputedFee);
    }

    [Fact]
    public async Task Manager_WithoutReason_FeeIsIgnored()
    {
        var result = await _handler.Handle(Command(SessionRoles.Manager, fee: 0), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(ComputedFee);
    }

    [Fact]
    public async Task NoRole_FeeIsIgnored()
    {
        var command = Command(SessionRoles.Staff, fee: 0, reason: "x") with { CallerRole = null };

        var result = await _handler.Handle(command, CancellationToken.None);

        result.TotalFeeVnd.Should().Be(ComputedFee);
    }

    [Fact]
    public async Task ExitAt23hVietnam_ChargesTheFeeComputedAtTheInjectedClock()
    {
        // 23:00 Vietnam time; the stay crosses 22:00, so the overnight surcharge applies whatever the real clock says.
        var exitUtc = new DateTime(2026, 1, 15, 16, 0, 0, DateTimeKind.Utc);
        var session = ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(), parkingLotId: _lotId, slotId: Guid.NewGuid(), slotCode: "G-A01",
            entryLicensePlate: "51K-882.99", entryFullImagePath: "e.jpg", entryCroppedPlatePath: null,
            entryConfidence: 95.0, entryAutoAccepted: true, pricing: SessionPricingSnapshot.Default,
            entryTimeUtc: exitUtc.AddMinutes(-60));
        _repoMock.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        var expected = session.CalculateFeeAt(exitUtc).FeeVnd;
        var handler = new ConfirmCheckOutCommandHandler(
            _repoMock.Object, _uowMock.Object, _storageMock.Object, _gatewayMock.Object, _notificationsMock.Object, _loggerMock.Object,
            new FixedTimeProvider(exitUtc));

        var result = await handler.Handle(Command(SessionRoles.Staff, fee: 0, reason: "x") with { SessionId = session.Id, ExitTicketCode = session.SessionCode }, CancellationToken.None);

        expected.Should().BeGreaterThan(ComputedFee);
        result.TotalFeeVnd.Should().Be(expected);
    }

    [Theory]
    [InlineData(SessionRoles.Manager)]
    [InlineData(SessionRoles.Admin)]
    public async Task ManagerOrAdmin_WithReason_OverridesFeeAndLogsWarning(string role)
    {
        var result = await _handler.Handle(Command(role, fee: 5_000, reason: "Khách khiếu nại"), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(5_000);
        WarningCount().Should().Be(1);
    }

    [Fact]
    public async Task PlateMismatch_WithoutConfirmation_IsRejectedAndSessionStaysOpen()
    {
        var ex = await Assert.ThrowsAsync<ConflictException>(
            () => _handler.Handle(Command(SessionRoles.Staff, exitPlate: "99Z-999.99"), CancellationToken.None));

        ex.ErrorCode.Should().Be(ErrorCodes.PlateMismatch);
        _session.Status.Should().Be(ParkingSessionStatus.Active);
        _uowMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        _gatewayMock.Verify(g => g.ReleaseSlotAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PlateMismatch_WithConfirmation_ClosesAndLogsWarning()
    {
        var result = await _handler.Handle(
            Command(SessionRoles.Staff, exitPlate: "99Z-999.99", confirmMismatch: true), CancellationToken.None);

        result.Status.Should().Be(ParkingSessionStatus.Completed.ToString());
        result.IsPlateMatched.Should().BeFalse();
        WarningCount().Should().Be(1);
    }

    [Fact]
    public async Task UnknownSessionId_DoesNotFallBackToPlateOrSlot()
    {
        var command = Command(SessionRoles.Staff) with { SessionId = Guid.NewGuid(), AssignedSlot = "G-A01" };
        _repoMock.Setup(r => r.GetActiveByNormalizedPlateAsync(It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(_session);
        _repoMock.Setup(r => r.GetActiveBySlotCodeAsync(It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(_session);

        await Assert.ThrowsAsync<NotFoundException>(() => _handler.Handle(command, CancellationToken.None));
    }

    [Fact]
    public async Task EntryPlateNotFound_DoesNotFallBackToSlot()
    {
        var command = Command(SessionRoles.Staff, exitPlate: "99Z-999.99") with
        {
            SessionId = null, EntryLicensePlate = "51K-111.11", AssignedSlot = "G-A01"
        };
        _repoMock.Setup(r => r.GetActiveBySlotCodeAsync("G-A01", _lotId, It.IsAny<CancellationToken>())).ReturnsAsync(_session);

        await Assert.ThrowsAsync<NotFoundException>(() => _handler.Handle(command, CancellationToken.None));
    }

    [Fact]
    public async Task SlotOnly_WithoutLot_IsNotUsed()
    {
        var command = Command(SessionRoles.Admin, exitPlate: "99Z-999.99") with
        {
            SessionId = null, AssignedSlot = "G-A01", ParkingLotId = null
        };
        _repoMock.Setup(r => r.GetActiveBySlotCodeAsync("G-A01", It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync(_session);

        await Assert.ThrowsAsync<NotFoundException>(() => _handler.Handle(command, CancellationToken.None));
    }

    [Fact]
    public async Task SlotOnly_WithLot_FindsSessionButStillChecksPlate()
    {
        var command = Command(SessionRoles.Staff, exitPlate: "99Z-999.99") with { SessionId = null, AssignedSlot = "G-A01" };
        _repoMock.Setup(r => r.GetActiveBySlotCodeAsync("G-A01", _lotId, It.IsAny<CancellationToken>())).ReturnsAsync(_session);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => _handler.Handle(command, CancellationToken.None));

        ex.ErrorCode.Should().Be(ErrorCodes.PlateMismatch);
    }

    [Fact]
    public async Task ExitImage_WithFakeBytes_IsRejectedBeforeAnyChange()
    {
        var command = Command(SessionRoles.Staff) with { FullImageBytes = "<svg onload=alert(1)>"u8.ToArray(), FullImageContentType = "image/jpeg" };

        var ex = await Assert.ThrowsAsync<BadRequestException>(() => _handler.Handle(command, CancellationToken.None));

        ex.ErrorCode.Should().Be(ErrorCodes.InvalidImageFormat);
        _storageMock.Verify(s => s.UploadAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _session.Status.Should().Be(ParkingSessionStatus.Active);
    }

    [Fact]
    public async Task ExitImage_StoresDetectedTypeNotClientType()
    {
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00 };
        var command = Command(SessionRoles.Staff) with { FullImageBytes = png, FullImageContentType = "text/html" };

        await _handler.Handle(command, CancellationToken.None);

        _storageMock.Verify(s => s.UploadAsync(_session.Id, "exit-full", png, "image/png", It.IsAny<CancellationToken>()), Times.Once);
    }
}
