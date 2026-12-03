using System.Net;
using System.Security.Claims;
using System.Text;
using FluentAssertions;
using Grpc.Core;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Moq.Protected;
using SmartParking.Session.API.Controllers;
using SmartParking.Session.API.Controllers.Base;
using SmartParking.Session.API.Grpc;
using SmartParking.Session.API.Middlewares;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Queries.GetActiveSessionByUser;
using SmartParking.Session.Application.Features.Sessions.Queries.GetFeeEstimate;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionAccessInfo;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionForGrpc;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionHistory;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Session.Infrastructure.ExternalServices.Vision;
using SmartParking.Session.Infrastructure.GrpcClients;
using SmartParking.Shared.Grpc.ParkingLot;
using SmartParking.Shared.Grpc.Session;
using SmartParking.Shared.Grpc.Vehicle;

namespace SmartParking.Session.Tests;

public class TestApiController : ApiControllerBase
{
    public TestApiController(ISender sender) : base(sender) { }
    public TestApiController() : base() { }

    public Guid? TestGetUserId() => GetUserId();
    public string? TestGetUserName() => GetUserName();
    public string? TestGetUserRole() => GetUserRole();
    public bool TestIsAdmin() => IsAdmin();
    public bool TestIsStaff() => IsStaff();
    public bool TestIsManager() => IsManager();
    public ISender TestSender => Sender;
}

public class SessionDeepBranchCoverageTests
{
    [Fact]
    public void ParkingSession_DomainEntity_CoversAllBranches()
    {
        var pricing = SessionPricingSnapshot.Default;
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();

        // 1. CreateCheckIn with empty/whitespace plate throws ArgumentException
        Assert.Throws<ArgumentException>(() => ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, slotId, "A01", "   ", "/img/entry.jpg", null, 95.0, true, pricing));

        // 2. CreateCheckIn success with custom and defaulted values
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, slotId, "A01", "51K-882.99", "/img/entry.jpg", "/img/crop.jpg", 150.0, true, pricing,
            vehicleType: "", bodyType: " SUV ", registeredVehicleId: "VEH-1", ownerUserId: Guid.NewGuid(),
            checkInStaffId: Guid.NewGuid(), checkInStaffName: " Staff 1 ");

        session.EntryConfidence.Should().Be(100.0);
        session.VehicleType.Should().Be("Car");
        session.BodyType.Should().Be("SUV");
        session.CheckInStaffName.Should().Be("Staff 1");
        session.Status.Should().Be(SmartParking.Session.Domain.Enums.ParkingSessionStatus.Active);

        var snap = session.GetPricingSnapshot();
        snap.GraceMinutes.Should().Be(pricing.GraceMinutes);

        // 3. CompleteCheckOut with empty exit plate throws ArgumentException
        Assert.Throws<ArgumentException>(() => session.CompleteCheckOut("   ", null, null, 90));

        // 4. CompleteCheckOut with valid exit plate and fee override
        var entryTime = session.EntryTimeUtc;
        session.CompleteCheckOut("51K-882.99", "/img/exit.jpg", null, -10,
            checkOutStaffId: Guid.NewGuid(), checkOutStaffName: " Staff 2 ",
            exitTimeUtc: entryTime.AddHours(2), overriddenFeeVnd: 50000, notes: " Discount applied ");

        session.Status.Should().Be(SmartParking.Session.Domain.Enums.ParkingSessionStatus.Completed);
        session.ExitConfidence.Should().Be(0);
        session.IsPlateMatched.Should().BeTrue();
        session.TotalFeeVnd.Should().Be(50000);
        session.Notes.Should().Be("Discount applied");

        // 5. CompleteCheckOut again throws InvalidOperationException
        Assert.Throws<InvalidOperationException>(() => session.CompleteCheckOut("51K-882.99", null, null, 90));

        // 6. CompleteCheckOut with earlier exit time falls back to UtcNow
        var session2 = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, slotId, "A02", "51A-11111", "/img/entry.jpg", null, 95.0, true, pricing,
            entryTimeUtc: DateTime.UtcNow.AddMinutes(5));
        session2.CompleteCheckOut("51B-22222", null, null, 80, exitTimeUtc: DateTime.UtcNow.AddHours(-1));
        session2.IsPlateMatched.Should().BeFalse();
        session2.TotalFeeVnd.Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public void SessionNotifications_CoversAllBranches()
    {
        var pricing = SessionPricingSnapshot.Default;
        var sNoOwner = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "B01", "51K-12345", "/img/full.jpg", null, 90, true, pricing);

        SessionNotifications.CheckedIn(sNoOwner).Should().BeNull();
        SessionNotifications.CheckedOut(sNoOwner).Should().BeNull();

        var ownerId = Guid.NewGuid();
        var sWithOwner = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "B02", "51K-54321", "/img/full.jpg", null, 90, true, pricing,
            ownerUserId: ownerId);

        var inMsg = SessionNotifications.CheckedIn(sWithOwner);
        inMsg.Should().NotBeNull();
        inMsg!.UserId.Should().Be(ownerId);
        inMsg.Body.Should().Contain("B02");

        var outMsg = SessionNotifications.CheckedOut(sWithOwner);
        outMsg.Should().NotBeNull();
        outMsg!.UserId.Should().Be(ownerId);

        SessionNotifications.Bold("*Slot*1*").Should().Be("**Slot1**");
    }

    [Fact]
    public async Task GetSessionAccessInfo_And_GrpcQueryHandlers_Branches()
    {
        var mockRepo = new Mock<IParkingSessionRepository>();
        var ct = CancellationToken.None;

        // GetSessionAccessInfoQueryHandler
        var accessHandler = new GetSessionAccessInfoQueryHandler(mockRepo.Object);
        var missingSessionId = Guid.NewGuid();
        mockRepo.Setup(r => r.GetByIdAsync(missingSessionId, ct)).ReturnsAsync((ParkingSession?)null);
        await Assert.ThrowsAsync<NotFoundException>(() => accessHandler.Handle(new GetSessionAccessInfoQuery(missingSessionId), ct));

        var pricing = SessionPricingSnapshot.Default;
        var lotId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var existing = ParkingSession.CreateCheckIn(Guid.NewGuid(), lotId, Guid.NewGuid(), "A1", "51A-99999", "/img", null, 90, true, pricing, ownerUserId: ownerId);
        mockRepo.Setup(r => r.GetByIdAsync(existing.Id, ct)).ReturnsAsync(existing);

        var accessResult = await accessHandler.Handle(new GetSessionAccessInfoQuery(existing.Id), ct);
        accessResult.ParkingLotId.Should().Be(lotId);
        accessResult.OwnerUserId.Should().Be(ownerId);

        // GetSessionForGrpcHandler
        var grpcHandler = new GetSessionForGrpcHandler(mockRepo.Object);
        var grpcNull = await grpcHandler.Handle(new GetSessionForGrpcQuery(missingSessionId), ct);
        grpcNull.Should().BeNull();

        var grpcFound = await grpcHandler.Handle(new GetSessionForGrpcQuery(existing.Id), ct);
        grpcFound.Should().NotBeNull();
        grpcFound!.SlotCode.Should().Be("A1");

        // HasActiveSessionByPlateHandler
        var hasActiveHandler = new HasActiveSessionByPlateHandler(mockRepo.Object);
        (await hasActiveHandler.Handle(new HasActiveSessionByPlateQuery("   "), ct)).Should().BeFalse();

        mockRepo.Setup(r => r.GetActiveByNormalizedPlateAsync("51A99999", null, ct)).ReturnsAsync(existing);
        (await hasActiveHandler.Handle(new HasActiveSessionByPlateQuery("51A-99999"), ct)).Should().BeTrue();

        mockRepo.Setup(r => r.GetActiveByNormalizedPlateAsync("51B88888", null, ct)).ReturnsAsync((ParkingSession?)null);
        (await hasActiveHandler.Handle(new HasActiveSessionByPlateQuery("51B-88888"), ct)).Should().BeFalse();
    }

    [Fact]
    public async Task GetSessionHistory_ValidatorAndHandler_Branches()
    {
        var validator = new GetSessionHistoryQueryValidator();

        validator.Validate(new GetSessionHistoryQuery(null, null, null, 1, 10)).IsValid.Should().BeTrue();
        validator.Validate(new GetSessionHistoryQuery(null, null, null, 0, 10)).IsValid.Should().BeFalse();
        validator.Validate(new GetSessionHistoryQuery(null, null, null, 1, 51)).IsValid.Should().BeFalse();
        validator.Validate(new GetSessionHistoryQuery(new string('A', 101), null, null, 1, 10)).IsValid.Should().BeFalse();

        var mockRepo = new Mock<IParkingSessionRepository>();
        var handler = new GetSessionHistoryQueryHandler(mockRepo.Object);
        var ct = CancellationToken.None;

        // Handler with 0 results
        mockRepo.Setup(r => r.GetHistoryPagedAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((new List<ParkingSession>(), 0));
        mockRepo.Setup(r => r.GetSessionIdsWithLostTicketAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());

        var paged0 = await handler.Handle(new GetSessionHistoryQuery(null, null, null, 0, 100), ct);
        paged0.TotalCount.Should().Be(0);
        paged0.TotalPages.Should().Be(1);
    }

    [Fact]
    public async Task ConfirmCheckOutCommandHandler_BranchScenarios()
    {
        var mockRepo = new Mock<IParkingSessionRepository>();
        var mockUow = new Mock<IUnitOfWork>();
        var mockGateway = new Mock<IParkingLotGrpcGateway>();
        var mockNotif = new Mock<INotificationSender>();
        var mockStorage = new Mock<ISessionImageStorage>();
        var ct = CancellationToken.None;

        var handler = new ConfirmCheckOutCommandHandler(
            mockRepo.Object,
            mockUow.Object,
            mockStorage.Object,
            mockGateway.Object,
            mockNotif.Object,
            NullLogger<ConfirmCheckOutCommandHandler>.Instance);

        var pricing = SessionPricingSnapshot.Default;
        var existing = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "C01", "51A-12345", "/img/full.jpg", null, 90, true, pricing, ownerUserId: Guid.NewGuid());

        mockRepo.Setup(r => r.GetByIdAsync(existing.Id, ct)).ReturnsAsync(existing);
        mockGateway.Setup(g => g.ReleaseSlotAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), ct))
            .ReturnsAsync(new ReleaseSlotResult(true, "Released"));

        // 1. CheckOut with fee override authorized (Manager role + reason) and plate mismatch
        var cmd = new ConfirmCheckOutCommand(
            SessionId: existing.Id,
            EntryLicensePlate: "51A-12345",
            ExitLicensePlate: "51B-99999",
            AssignedSlot: "C01",
            Confidence: 90,
            TotalFeeVnd: 10000,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: existing.ParkingLotId,
            StaffUserId: Guid.NewGuid(),
            StaffName: "Staff A",
            CallerRole: "Manager",
            FeeOverrideReason: "Customer voucher",
            ConfirmPlateMismatch: true);

        var result = await handler.Handle(cmd with { ExitTicketCode = existing.SessionCode }, ct);
        result.TotalFeeVnd.Should().Be(10000);
        result.Status.Should().Be("Completed");

        // 2. FindSessionAsync branch: by EntryLicensePlate
        var activeSession2 = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "C02", "51B-88888", "/img/full.jpg", null, 90, true, pricing);
        mockRepo.Setup(r => r.GetActiveByNormalizedPlateAsync("51B88888", activeSession2.ParkingLotId, ct)).ReturnsAsync(activeSession2);

        var cmd2 = new ConfirmCheckOutCommand(
            SessionId: null,
            EntryLicensePlate: "51B-88888",
            ExitLicensePlate: "51B-88888",
            AssignedSlot: null,
            Confidence: 95,
            TotalFeeVnd: 10000,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: activeSession2.ParkingLotId,
            StaffUserId: Guid.NewGuid(),
            StaffName: "Staff B",
            CallerRole: "Staff",
            FeeOverrideReason: null);

        var result2 = await handler.Handle(cmd2 with { ExitTicketCode = activeSession2.SessionCode }, ct);
        result2.SessionCode.Should().Be(activeSession2.SessionCode);

        // 3. FindSessionAsync branch: by AssignedSlot when session by plate not found
        var activeSession3 = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "C03", "51C-77777", "/img/full.jpg", null, 90, true, pricing);
        mockRepo.Setup(r => r.GetActiveByNormalizedPlateAsync("51Z99999", activeSession3.ParkingLotId, ct)).ReturnsAsync((ParkingSession?)null);
        mockRepo.Setup(r => r.GetActiveBySlotCodeAsync("C03", activeSession3.ParkingLotId, ct)).ReturnsAsync(activeSession3);

        // Mismatched plate without confirmation throws ConflictException
        var cmdMismatched = new ConfirmCheckOutCommand(
            SessionId: null,
            EntryLicensePlate: "",
            ExitLicensePlate: "51Z-99999",
            AssignedSlot: "C03",
            Confidence: 95,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: activeSession3.ParkingLotId,
            StaffUserId: Guid.NewGuid(),
            StaffName: "Staff C",
            CallerRole: "Staff",
            FeeOverrideReason: null,
            ConfirmPlateMismatch: false);

        await Assert.ThrowsAsync<ConflictException>(() => handler.Handle(cmdMismatched with { ExitTicketCode = activeSession3.SessionCode }, ct));

        // Matching plate check-out succeeds
        var cmd3 = new ConfirmCheckOutCommand(
            SessionId: null,
            EntryLicensePlate: "",
            ExitLicensePlate: "51C-77777",
            AssignedSlot: "C03",
            Confidence: 95,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: activeSession3.ParkingLotId,
            StaffUserId: Guid.NewGuid(),
            StaffName: "Staff C",
            CallerRole: "Staff",
            FeeOverrideReason: null);

        var result3 = await handler.Handle(cmd3 with { ExitTicketCode = activeSession3.SessionCode }, ct);
        result3.SessionCode.Should().Be(activeSession3.SessionCode);

        // 4. Session not found throws NotFoundException
        var cmdMissing = new ConfirmCheckOutCommand(
            SessionId: Guid.NewGuid(),
            EntryLicensePlate: "",
            ExitLicensePlate: "51A-00000",
            AssignedSlot: null,
            Confidence: 90,
            TotalFeeVnd: null,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null);
        await Assert.ThrowsAsync<NotFoundException>(() => handler.Handle(cmdMissing, ct));
    }

    [Fact]
    public async Task FeeEstimateController_And_ParseUtc_Branches()
    {
        // ParseUtc branches
        Assert.Throws<BadRequestException>(() => FeeEstimateController.ParseUtc(null, "Error"));
        Assert.Throws<BadRequestException>(() => FeeEstimateController.ParseUtc("   ", "Error"));
        Assert.Throws<BadRequestException>(() => FeeEstimateController.ParseUtc("not-a-date", "Error"));

        var parsedUtc = FeeEstimateController.ParseUtc("2026-11-12T10:00:00Z", "Error");
        parsedUtc.Should().Be(new DateTime(2026, 11, 12, 10, 0, 0, DateTimeKind.Utc));

        var parsedOffset = FeeEstimateController.ParseUtc("2026-11-12T17:00:00+07:00", "Error");
        parsedOffset.Should().Be(new DateTime(2026, 11, 12, 10, 0, 0, DateTimeKind.Utc));

        // Unencoded + sent as space
        var parsedSpace = FeeEstimateController.ParseUtc("2026-11-12T17:00:00 07:00", "Error");
        parsedSpace.Should().Be(new DateTime(2026, 11, 12, 10, 0, 0, DateTimeKind.Utc));

        // Controller GetFeeEstimate
        var mockSender = new Mock<ISender>();
        var controller = new FeeEstimateController(mockSender.Object);

        var entry = new DateTime(2026, 11, 12, 8, 0, 0, DateTimeKind.Utc);
        var exit = entry.AddHours(2);
        var pricing = SessionPricingSnapshot.Default;
        var breakdown = SessionFeeCalculator.CalculateDetailed(entry, exit, pricing);
        var dto = FeeEstimateDto.From(Guid.NewGuid(), breakdown, pricing, true, 1.0m);

        mockSender.Setup(s => s.Send(It.IsAny<GetFeeEstimateQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(dto);

        var response = await controller.GetFeeEstimate(Guid.NewGuid(), "2026-11-12T10:00:00Z", "2026-11-12T12:00:00Z");
        response.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task SessionGrpcService_CoversAllBranches()
    {
        var mockSender = new Mock<ISender>();
        var service = new SessionGrpcService(mockSender.Object);

        var contextMock = new Mock<ServerCallContext>();

        // 1. GetSessionById with invalid GUID
        var ex1 = await Assert.ThrowsAsync<RpcException>(() =>
            service.GetSessionById(new GetSessionByIdRequest { SessionId = "invalid-guid" }, contextMock.Object));
        ex1.StatusCode.Should().Be(StatusCode.InvalidArgument);

        // 2. GetSessionById not found
        var validId = Guid.NewGuid();
        mockSender.Setup(s => s.Send(It.Is<GetSessionForGrpcQuery>(q => q.SessionId == validId), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SessionGrpcDto?)null);

        var ex2 = await Assert.ThrowsAsync<RpcException>(() =>
            service.GetSessionById(new GetSessionByIdRequest { SessionId = validId.ToString() }, contextMock.Object));
        ex2.StatusCode.Should().Be(StatusCode.NotFound);

        // 3. GetSessionById found (with ExitTimeUtc null and OwnerUserId null)
        var dtoNoExit = new SessionGrpcDto(validId, null, Guid.NewGuid(), "S-01", "51A-12345", "Active", DateTime.UtcNow, null, 0);
        mockSender.Setup(s => s.Send(It.Is<GetSessionForGrpcQuery>(q => q.SessionId == validId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(dtoNoExit);

        var resp1 = await service.GetSessionById(new GetSessionByIdRequest { SessionId = validId.ToString() }, contextMock.Object);
        resp1.SessionId.Should().Be(validId.ToString());
        resp1.UserId.Should().BeEmpty();
        resp1.CheckOutTime.Should().BeEmpty();

        // 4. GetActiveSessionByUser with invalid GUID
        var ex3 = await Assert.ThrowsAsync<RpcException>(() =>
            service.GetActiveSessionByUser(new GetActiveSessionByUserRequest { UserId = "invalid-guid" }, contextMock.Object));
        ex3.StatusCode.Should().Be(StatusCode.InvalidArgument);

        // 5. GetActiveSessionByUser not found
        var userId = Guid.NewGuid();
        mockSender.Setup(s => s.Send(It.Is<GetActiveSessionByUserQuery>(q => q.UserId == userId), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SessionGrpcDto?)null);

        var ex4 = await Assert.ThrowsAsync<RpcException>(() =>
            service.GetActiveSessionByUser(new GetActiveSessionByUserRequest { UserId = userId.ToString() }, contextMock.Object));
        ex4.StatusCode.Should().Be(StatusCode.NotFound);

        // 6. GetActiveSessionByUser found (with ExitTimeUtc set and OwnerUserId set)
        var dtoWithExit = new SessionGrpcDto(validId, userId, Guid.NewGuid(), "S-01", "51A-12345", "Completed", DateTime.UtcNow.AddHours(-1), DateTime.UtcNow, 20000);
        mockSender.Setup(s => s.Send(It.Is<GetActiveSessionByUserQuery>(q => q.UserId == userId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(dtoWithExit);

        var resp2 = await service.GetActiveSessionByUser(new GetActiveSessionByUserRequest { UserId = userId.ToString() }, contextMock.Object);
        resp2.UserId.Should().Be(userId.ToString());
        resp2.CheckOutTime.Should().NotBeEmpty();

        // 7. HasActiveSessionByPlate with empty/whitespace plate
        var respEmpty = await service.HasActiveSessionByPlate(new HasActiveSessionByPlateRequest { PlateNumber = "   " }, contextMock.Object);
        respEmpty.HasActiveSession.Should().BeFalse();

        // 8. HasActiveSessionByPlate with valid plate
        mockSender.Setup(s => s.Send(It.Is<HasActiveSessionByPlateQuery>(q => q.PlateNumber == "51A-12345"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var respValid = await service.HasActiveSessionByPlate(new HasActiveSessionByPlateRequest { PlateNumber = "51A-12345" }, contextMock.Object);
        respValid.HasActiveSession.Should().BeTrue();
    }

    [Fact]
    public async Task ExceptionHandlingMiddleware_CoversAllBranches()
    {
        var middleware = new ExceptionHandlingMiddleware();
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        // 1. InvokeAsync with next throwing exception
        RequestDelegate throwingNext = ctx => throw new InvalidOperationException("Test error");
        await middleware.InvokeAsync(context, throwingNext);
        context.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);

        // 2. InvokeAsync without next (calls _next if configured) with logger enabled
        var mockLogger = new Mock<ILogger<ExceptionHandlingMiddleware>>();
        mockLogger.Setup(l => l.IsEnabled(LogLevel.Error)).Returns(true);
        var middlewareWithNext = new ExceptionHandlingMiddleware(throwingNext, mockLogger.Object);
        var context2 = new DefaultHttpContext();
        context2.Response.Body = new MemoryStream();
        await middlewareWithNext.InvokeAsync(context2);
        context2.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);

        // 3. InvokeAsync when _next is null does nothing
        var emptyMiddleware = new ExceptionHandlingMiddleware(NullLogger<ExceptionHandlingMiddleware>.Instance);
        var context3 = new DefaultHttpContext();
        await emptyMiddleware.InvokeAsync(context3);
    }

    [Fact]
    public void ApiControllerBase_CoversAllSecurityBranches()
    {
        var mockSender = new Mock<ISender>();
        var controller = new TestApiController(mockSender.Object);
        var httpContext = new DefaultHttpContext();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

        // Test Sender property initialized via HttpContext.RequestServices when _sender was null
        var controllerNoSender = new TestApiController();
        var spMock = new Mock<IServiceProvider>();
        spMock.Setup(sp => sp.GetService(typeof(ISender))).Returns(mockSender.Object);
        controllerNoSender.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = spMock.Object } };
        controllerNoSender.TestSender.Should().Be(mockSender.Object);

        // 1. Unauthenticated context
        controller.TestGetUserId().Should().BeNull();
        controller.TestGetUserName().Should().BeNull();
        controller.TestGetUserRole().Should().BeNull();
        controller.TestIsAdmin().Should().BeFalse();
        controller.TestIsStaff().Should().BeFalse();
        controller.TestIsManager().Should().BeFalse();

        // 2. Authenticated Admin user with NameIdentifier and Role
        var adminGuid = Guid.NewGuid();
        var adminClaims = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, adminGuid.ToString()),
            new Claim(ClaimTypes.Name, "AdminUser"),
            new Claim(ClaimTypes.Role, "Admin")
        }, "TestAuth"));

        httpContext.User = adminClaims;
        controller.TestGetUserId().Should().Be(adminGuid);
        controller.TestGetUserName().Should().Be("AdminUser");
        controller.TestGetUserRole().Should().Be("Admin");
        controller.TestIsAdmin().Should().BeTrue();
        controller.TestIsStaff().Should().BeFalse();
        controller.TestIsManager().Should().BeFalse();

        // 3. Authenticated Staff user using "sub", "name", "role" claims
        var staffGuid = Guid.NewGuid();
        var staffClaims = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("sub", staffGuid.ToString()),
            new Claim("name", "StaffUser"),
            new Claim("role", "Staff")
        }, "TestAuth"));

        httpContext.User = staffClaims;
        controller.TestGetUserId().Should().Be(staffGuid);
        controller.TestGetUserName().Should().Be("StaffUser");
        controller.TestGetUserRole().Should().Be("Staff");
        controller.TestIsAdmin().Should().BeFalse();
        controller.TestIsStaff().Should().BeTrue();
        controller.TestIsManager().Should().BeFalse();

        // 4. Authenticated Manager user using "userId", ClaimTypes.GivenName
        var managerGuid = Guid.NewGuid();
        var managerClaims = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("userId", managerGuid.ToString()),
            new Claim(ClaimTypes.GivenName, "ManagerUser"),
            new Claim(ClaimTypes.Role, "Manager")
        }, "TestAuth"));

        httpContext.User = managerClaims;
        controller.TestGetUserId().Should().Be(managerGuid);
        controller.TestGetUserName().Should().Be("ManagerUser");
        controller.TestGetUserRole().Should().Be("Manager");
        controller.TestIsAdmin().Should().BeFalse();
        controller.TestIsStaff().Should().BeFalse();
        controller.TestIsManager().Should().BeTrue();
    }

    [Fact]
    public async Task ParkingLotGrpcGateway_CoversAllBranches()
    {
        var mockClient = new Mock<ParkingLotGrpc.ParkingLotGrpcClient>();
        var gateway = new ParkingLotGrpcGateway(mockClient.Object, NullLogger<ParkingLotGrpcGateway>.Instance);
        var ct = CancellationToken.None;

        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();

        // 1. CheckSlotAvailabilityAsync: success
        var checkResp = new CheckSlotAvailabilityResponse
        {
            IsAvailable = true,
            SlotId = slotId.ToString(),
            SlotNumber = "A-10",
            Floor = 1,
            ParkingLotId = lotId.ToString(),
            GraceMinutes = 15,
            RoundingMinutes = 15,
            FirstBlockMinutes = 60,
            FirstBlockPriceVnd = 20000,
            HourlyPriceVnd = 10000,
            OvernightFeeVnd = 50000,
            ExtendedBlockMinutes = 120,
            ExtendedBlockPriceVnd = 15000,
            OvernightStart = "22:00",
            OvernightEnd = "06:00"
        };
        mockClient.Setup(c => c.CheckSlotAvailabilityAsync(It.IsAny<CheckSlotAvailabilityRequest>(), null, null, ct))
            .Returns(CreateAsyncUnaryCall(checkResp));

        var avail = await gateway.CheckSlotAvailabilityAsync(lotId, "A-10", ct);
        avail.IsAvailable.Should().BeTrue();
        avail.SlotCode.Should().Be("A-10");

        // CheckSlotAvailabilityAsync: exception fallback
        mockClient.Setup(c => c.CheckSlotAvailabilityAsync(It.IsAny<CheckSlotAvailabilityRequest>(), null, null, ct))
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "Offline")));

        var availFail = await gateway.CheckSlotAvailabilityAsync(lotId, null, ct);
        availFail.IsAvailable.Should().BeFalse();

        // 2. OccupySlotAsync: success
        var occResp = new OccupySlotResponse
        {
            Success = true,
            Message = "Occupied",
            SlotId = slotId.ToString(),
            SlotCode = "A-10",
            ParkingLotId = lotId.ToString(),
            GraceMinutes = 15,
            RoundingMinutes = 15,
            FirstBlockMinutes = 60,
            FirstBlockPriceVnd = 20000,
            HourlyPriceVnd = 10000,
            OvernightFeeVnd = 50000,
            ExtendedBlockMinutes = 120,
            ExtendedBlockPriceVnd = 15000,
            OvernightStart = "22:00",
            OvernightEnd = "06:00",
            DynamicMultiplier = 1.2
        };
        mockClient.Setup(c => c.OccupySlotAsync(It.IsAny<OccupySlotRequest>(), null, null, ct))
            .Returns(CreateAsyncUnaryCall(occResp));

        var occ = await gateway.OccupySlotAsync(lotId, "A-10", "51A-12345", Guid.NewGuid(), ct);
        occ.Success.Should().BeTrue();

        // OccupySlotAsync: exception fallback
        mockClient.Setup(c => c.OccupySlotAsync(It.IsAny<OccupySlotRequest>(), null, null, ct))
            .Throws(new RpcException(new Status(StatusCode.Internal, "Error")));

        var occFail = await gateway.OccupySlotAsync(lotId, "A-10", "51A-12345", Guid.NewGuid(), ct);
        occFail.Success.Should().BeFalse();

        // 3. ReleaseSlotAsync: success & exception
        mockClient.Setup(c => c.ReleaseSlotAsync(It.IsAny<ReleaseSlotRequest>(), null, null, ct))
            .Returns(CreateAsyncUnaryCall(new ReleaseSlotResponse { Success = true, Message = "OK" }));

        var rel = await gateway.ReleaseSlotAsync(slotId, "A-10", lotId, Guid.NewGuid(), ct);
        rel.Success.Should().BeTrue();

        mockClient.Setup(c => c.ReleaseSlotAsync(It.IsAny<ReleaseSlotRequest>(), null, null, ct))
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "Down")));

        var relFail = await gateway.ReleaseSlotAsync(Guid.Empty, "A-10", Guid.Empty, Guid.NewGuid(), ct);
        relFail.Success.Should().BeFalse();

        // 4. CheckStaffLotAssignmentAsync: success & exception
        mockClient.Setup(c => c.CheckStaffLotAssignmentAsync(It.IsAny<CheckStaffLotAssignmentRequest>(), null, null, ct))
            .Returns(CreateAsyncUnaryCall(new CheckStaffLotAssignmentResponse { IsAssigned = true, Message = "OK", LotName = "Lot A" }));

        var staffCheck = await gateway.CheckStaffLotAssignmentAsync(Guid.NewGuid(), lotId, ct);
        staffCheck.IsAssigned.Should().BeTrue();

        mockClient.Setup(c => c.CheckStaffLotAssignmentAsync(It.IsAny<CheckStaffLotAssignmentRequest>(), null, null, ct))
            .Throws(new Exception("Fail"));

        var staffCheckFail = await gateway.CheckStaffLotAssignmentAsync(Guid.NewGuid(), lotId, ct);
        staffCheckFail.IsAssigned.Should().BeFalse();

        // 5. CheckLotManagerAsync: manager match, different manager, NotFound exception, other exception
        var managerId = Guid.NewGuid();
        mockClient.Setup(c => c.GetParkingLotByIdAsync(It.IsAny<GetParkingLotByIdRequest>(), null, null, ct))
            .Returns(CreateAsyncUnaryCall(new GetParkingLotByIdResponse { ParkingLotId = lotId.ToString(), ManagerUserId = managerId.ToString() }));

        var mgrMatch = await gateway.CheckLotManagerAsync(managerId, lotId, ct);
        mgrMatch.IsManager.Should().BeTrue();

        var mgrDifferent = await gateway.CheckLotManagerAsync(Guid.NewGuid(), lotId, ct);
        mgrDifferent.IsManager.Should().BeFalse();

        mockClient.Setup(c => c.GetParkingLotByIdAsync(It.IsAny<GetParkingLotByIdRequest>(), null, null, ct))
            .Throws(new RpcException(new Status(StatusCode.NotFound, "Not found")));

        var mgrNotFound = await gateway.CheckLotManagerAsync(managerId, lotId, ct);
        mgrNotFound.IsManager.Should().BeFalse();

        mockClient.Setup(c => c.GetParkingLotByIdAsync(It.IsAny<GetParkingLotByIdRequest>(), null, null, ct))
            .Throws(new Exception("Net error"));

        var mgrEx = await gateway.CheckLotManagerAsync(managerId, lotId, ct);
        mgrEx.IsManager.Should().BeFalse();
    }

    /// <summary>Verifies vehicle lookups use a deadline and expose active Auto-pay consent.</summary>
    [Fact]
    public async Task VehicleGrpcGateway_CoversAllBranches()
    {
        var mockClient = new Mock<VehicleGrpc.VehicleGrpcClient>();
        var gateway = new VehicleGrpcGateway(mockClient.Object, NullLogger<VehicleGrpcGateway>.Instance);
        var ct = CancellationToken.None;

        var ownerId = Guid.NewGuid();

        // 1. Found vehicle with valid owner GUID
        mockClient.Setup(c => c.GetVehicleByPlateAsync(It.IsAny<GetVehicleByPlateRequest>(), null, It.Is<DateTime?>(deadline => deadline.HasValue), ct))
            .Returns(CreateAsyncUnaryCall(new GetVehicleByIdResponse
            {
                VehicleId = "V-01",
                OwnerUserId = ownerId.ToString(),
                LicensePlate = "51A-12345",
                VehicleType = "Car",
                IsActive = true,
                AutoPayment = true
            }));

        var veh = await gateway.GetVehicleByPlateAsync("51A-12345", ct);
        veh.Should().NotBeNull();
        veh!.OwnerUserId.Should().Be(ownerId);
        veh.AutoPayment.Should().BeTrue();

        // 2. RpcException NotFound returns null
        mockClient.Setup(c => c.GetVehicleByPlateAsync(It.IsAny<GetVehicleByPlateRequest>(), null, It.Is<DateTime?>(deadline => deadline.HasValue), ct))
            .Throws(new RpcException(new Status(StatusCode.NotFound, "Not found")));

        var vehMissing = await gateway.GetVehicleByPlateAsync("51B-00000", ct);
        vehMissing.Should().BeNull();

        // 3. Other exception returns null
        mockClient.Setup(c => c.GetVehicleByPlateAsync(It.IsAny<GetVehicleByPlateRequest>(), null, It.Is<DateTime?>(deadline => deadline.HasValue), ct))
            .Throws(new Exception("Network failure"));

        var vehError = await gateway.GetVehicleByPlateAsync("51C-00000", ct);
        vehError.Should().BeNull();
    }

    [Fact]
    public async Task VisionServiceClient_CoversAllBranches()
    {
        var mockHttp = new Mock<HttpMessageHandler>();
        var client = new HttpClient(mockHttp.Object);
        var options = Options.Create(new VisionServiceOptions { BaseUrl = "http://vision-service", ApiKey = "api-key-test" });
        var service = new VisionServiceClient(client, options, NullLogger<VisionServiceClient>.Instance);

        // 1. Success response with AutoAccepted = true
        var okResponse = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """
                {
                    "success": true,
                    "message": "OK",
                    "data": {
                        "plate": "51K-882.99",
                        "autoAccepted": true,
                        "vehicleType": "Car",
                        "bodyType": "Sedan",
                        "croppedImage": "data:image/jpeg;base64,1234"
                    }
                }
                """, Encoding.UTF8, "application/json")
        };

        mockHttp.Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(okResponse);

        var result1 = await service.RecognizePlateAsync(new byte[] { 1, 2, 3 }, "image/jpeg");
        result1.Success.Should().BeTrue();
        result1.Plate.Should().Be("51K-882.99");
        result1.AutoAccepted.Should().BeTrue();

        // 2. HTTP Exception triggers fallback with extractable plate from ASCII bytes when fallback is enabled
        var fallbackService = new VisionServiceClient(
            client,
            Options.Create(new VisionServiceOptions
            {
                BaseUrl = "http://vision-service",
                ApiKey = "api-key-test",
                AllowSimulatedMetadataFallback = true
            }),
            NullLogger<VisionServiceClient>.Instance);

        mockHttp.Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Vision offline"));

        var plateBytes = Encoding.ASCII.GetBytes("Prefix metadata 51K-882.99 Suffix text");
        var resultFallback = await fallbackService.RecognizePlateAsync(plateBytes, "");
        resultFallback.Success.Should().BeTrue();
        resultFallback.Plate.Should().Be("51K-882.99");

        // 3. Fallback with simulated low-confidence tag (SIM_CONF:65)
        var lowConfBytes = Encoding.ASCII.GetBytes("PLATE:51K-882.99 SIM_CONF:65");
        var resultLowConf = await fallbackService.RecognizePlateAsync(lowConfBytes, "image/jpeg");
        resultLowConf.Success.Should().BeTrue();
        resultLowConf.Plate.Should().Be("51K-882.99");
        resultLowConf.AutoAccepted.Should().BeFalse();
        resultLowConf.ConfidencePercent.Should().Be(65.0);

        // 4. Fallback with unreadable simulator tag (SIM_CONF:0) returns PLATE_NOT_READ
        var unreadableBytes = Encoding.ASCII.GetBytes("PLATE:51K-882.99 SIM_CONF:0");
        var resultUnreadable = await fallbackService.RecognizePlateAsync(unreadableBytes, "image/jpeg");
        resultUnreadable.Success.Should().BeFalse();
        resultUnreadable.ErrorCode.Should().Be("PLATE_NOT_READ");

        // 5. Fallback when no plate pattern in bytes
        var randomBytes = new byte[] { 0, 1, 2, 3, 4, 5 };
        var resultFail = await fallbackService.RecognizePlateAsync(randomBytes, "image/png");
        resultFail.Success.Should().BeFalse();
        resultFail.ErrorCode.Should().Be("PLATE_NOT_READ");
    }

    private static AsyncUnaryCall<T> CreateAsyncUnaryCall<T>(T response)
    {
        return new AsyncUnaryCall<T>(
            Task.FromResult(response),
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => new Metadata(),
            () => { });
    }
}
