using System.Security.Claims;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.API.Controllers;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Commands.EnsureAccess;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Session.Tests.Application.Auditing;

public class SessionAuditingTests
{
    private readonly Mock<IParkingSessionRepository> _sessions = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ISessionImageStorage> _images = new();
    private readonly Mock<IAuditTrail> _audit = new();
    private readonly List<AuditEntry> _recorded = new();
    private readonly Guid _lotId = Guid.NewGuid();
    private readonly ParkingSession _session;
    private readonly ConfirmCheckOutCommandHandler _handler;

    public SessionAuditingTests()
    {
        _audit.Setup(a => a.Record(It.IsAny<AuditEntry>())).Callback<AuditEntry>(_recorded.Add);
        _session = ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(), parkingLotId: _lotId, slotId: Guid.NewGuid(), slotCode: "G-A01",
            entryLicensePlate: "51K-882.99", entryFullImagePath: "sessions/t/full.jpg",
            entryCroppedPlatePath: "sessions/t/plate.jpg", entryConfidence: 95.0, entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default, entryTimeUtc: FixedTimeProvider.DaytimeUtc.AddMinutes(-60));
        _sessions.Setup(r => r.GetByIdAsync(_session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(_session);
        _images.Setup(s => s.UploadAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("sessions/t/exit.jpg");
        _handler = new ConfirmCheckOutCommandHandler(_sessions.Object, _unitOfWork.Object, _images.Object,
            new Mock<IParkingLotGrpcGateway>().Object, new Mock<INotificationSender>().Object,
            NullLogger<ConfirmCheckOutCommandHandler>.Instance, FixedTimeProvider.Daytime, auditTrail: _audit.Object);
    }

    private ConfirmCheckOutCommand Checkout(string role, long? fee, string? reason) => new(
        SessionId: _session.Id, EntryLicensePlate: "51K-882.99", ExitLicensePlate: "51K-882.99", AssignedSlot: "G-A01",
        Confidence: 95.0, TotalFeeVnd: fee, FullImageBytes: new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 },
        FullImageContentType: "image/jpeg", CroppedPlateDataUrl: null, ParkingLotId: _lotId,
        StaffUserId: Guid.NewGuid(), StaffName: "Op", CallerRole: role, FeeOverrideReason: reason,
        ExitTicketCode: _session.SessionCode);

    /// <summary>
    /// A manager fee override is recorded with the computed and charged fee and the full plate, before the save.
    /// </summary>
    /// <returns>The completed task.</returns>
    [Fact]
    public async Task ManagerFeeOverride_RecordsComputedAndChargedFee_BeforeSaving()
    {
        var recordedBeforeSave = false;
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => recordedBeforeSave = _recorded.Any(e => e.Action == AuditActions.SessionFeeOverride)).ReturnsAsync(1);

        await _handler.Handle(Checkout(SessionRoles.Manager, 5_000, "Khách quen, giảm phí"), CancellationToken.None);

        recordedBeforeSave.Should().BeTrue();
        var entry = _recorded.Should().ContainSingle(e => e.Action == AuditActions.SessionFeeOverride).Subject;
        entry.LotId.Should().Be(_lotId);
        entry.Reason.Should().Be("Khách quen, giảm phí");
        var json = AuditLog.SerializeChanges(entry.Before, entry.After)!;
        json.Should().Contain("\"computedFeeVnd\":").And.Contain("\"chargedFeeVnd\":5000");
        json.Should().Contain("51K-882.99");
    }

    [Fact]
    public async Task CheckoutWithoutOverride_RecordsOnlyTheExitGate()
    {
        await _handler.Handle(Checkout(SessionRoles.Staff, 5_000, "not allowed for staff"), CancellationToken.None);

        _recorded.Should().ContainSingle().Which.Action.Should().Be(AuditActions.GateExitOpen);
    }

    private static (AuditLogsController controller, Mock<ISender> sender, Mock<IAuditLogReader> reader) Controller(string role)
    {
        var sender = new Mock<ISender>();
        var reader = new Mock<IAuditLogReader>();
        reader.Setup(r => r.QueryAsync(It.IsAny<AuditLogFilter>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuditLogPage(Array.Empty<AuditLogDto>(), null));
        var services = new ServiceCollection().AddSingleton(sender.Object).BuildServiceProvider();
        var http = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Role, role)
            }, "test"))
        };
        var controller = new AuditLogsController(reader.Object) { ControllerContext = new ControllerContext { HttpContext = http } };
        return (controller, sender, reader);
    }

    [Fact]
    public async Task Manager_ListIsCheckedAgainstTheLot_WithLotIdRequired()
    {
        var (controller, sender, _) = Controller("Manager");
        var lotId = Guid.NewGuid();

        (await controller.List(new AuditLogFilter { LotId = lotId }, CancellationToken.None)).Should().BeOfType<OkObjectResult>();

        sender.Verify(s => s.Send(It.Is<EnsureLotAccessCommand>(c => c.LotId == lotId && c.LotIdRequired), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Manager_SummaryIsCheckedAgainstTheLot_WithLotIdRequired()
    {
        var (controller, sender, reader) = Controller("Manager");
        reader.Setup(r => r.SummarizeAsync(It.IsAny<AuditLogFilter>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuditLogSummary(DateTime.UtcNow.AddDays(-7), DateTime.UtcNow, 0, Array.Empty<AuditActionCount>()));
        var lotId = Guid.NewGuid();

        (await controller.Summary(new AuditLogFilter { LotId = lotId, ActionPrefix = AuditActions.GatePrefix }, CancellationToken.None))
            .Should().BeOfType<OkObjectResult>();

        sender.Verify(s => s.Send(It.Is<EnsureLotAccessCommand>(c => c.LotId == lotId && c.LotIdRequired), It.IsAny<CancellationToken>()), Times.Once);
        reader.Verify(r => r.SummarizeAsync(It.Is<AuditLogFilter>(f => f.ActionPrefix == "gate."), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Admin_ListSkipsLotCheck()
    {
        var (controller, sender, _) = Controller("Admin");

        (await controller.List(new AuditLogFilter(), CancellationToken.None)).Should().BeOfType<OkObjectResult>();

        sender.Verify(s => s.Send(It.IsAny<EnsureLotAccessCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Manager_CannotReadSystemLevelRow()
    {
        var (controller, _, reader) = Controller("Manager");
        reader.Setup(r => r.GetAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync(new AuditLogDto(7, DateTime.UtcNow, null, null,
            null, "session", "x", "ParkingSession", "1", "Success", null, null, null, null, null, null));

        (await controller.Get(7, CancellationToken.None)).Should().BeOfType<NotFoundObjectResult>();
    }
}
