using System.Reflection;
using System.Security.Claims;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SmartParking.Session.API.Controllers;
using SmartParking.Session.API.DTOs;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Commands.EnsureAccess;
using SmartParking.Session.Application.Features.Sessions.Queries.GetActiveSessionByPlate;
using SmartParking.Session.Application.Features.Sessions.Queries.GetMyActiveSessions;
using SmartParking.Session.Application.Features.Sessions.Queries.GetMyVehicleParkingHistory;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionAccessInfo;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionDetailById;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionHistory;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionImage;
using SmartParking.Session.Application.Features.Sessions.Queries.ListLostTicketDocuments;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Session.Tests.API;

/// <summary>
/// Regression tests for C1/M12: only lot operators run the desk, each only at their own lot,
/// and customers only read their own sessions.
/// </summary>
public class SessionsControllerAccessTests
{
    private readonly Mock<ISender> _senderMock = new();
    private readonly Mock<IParkingLotGrpcGateway> _gatewayMock = new();
    private readonly SessionsController _controller;
    private readonly Guid _userId = Guid.NewGuid();

    /// <summary>
    /// Creates the controller under test.
    /// </summary>
    public SessionsControllerAccessTests()
    {
        var lotAccessHandler = new EnsureLotAccessCommandHandler(_gatewayMock.Object);
        var sessionAccessHandler = new EnsureSessionAccessCommandHandler(_senderMock.Object);
        _senderMock.Setup(s => s.Send(It.IsAny<EnsureLotAccessCommand>(), It.IsAny<CancellationToken>()))
            .Returns<EnsureLotAccessCommand, CancellationToken>((cmd, ct) => lotAccessHandler.Handle(cmd, ct));
        _senderMock.Setup(s => s.Send(It.IsAny<EnsureSessionAccessCommand>(), It.IsAny<CancellationToken>()))
            .Returns<EnsureSessionAccessCommand, CancellationToken>((cmd, ct) => sessionAccessHandler.Handle(cmd, ct));

        _controller = new SessionsController(_senderMock.Object);
    }

    /// <summary>
    /// Signs in the given role on the controller.
    /// </summary>
    /// <param name="role">The role claim.</param>
    private void SignIn(string role)
    {
        var identity = new ClaimsIdentity(
            new List<Claim> { new(ClaimTypes.NameIdentifier, _userId.ToString()), new(ClaimTypes.Role, role) },
            "TestAuth");
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
    }

    /// <summary>
    /// Builds a session DTO for sender mocks.
    /// </summary>
    /// <param name="lotId">The lot of the session.</param>
    /// <returns>A session DTO.</returns>
    private static ParkingSessionDto SessionDto(Guid lotId) =>
        ParkingSessionDto.From(ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, Guid.NewGuid(), "G-A01", "51K-882.99", "img.jpg", null, 95.0, true, SessionPricingSnapshot.Default));

    /// <summary>
    /// Asserts that the thrown error maps to the given kind and, when given, error code.
    /// </summary>
    /// <param name="action">The call under test.</param>
    /// <param name="kind">Expected error kind.</param>
    /// <param name="errorCode">Expected error code, or null to skip.</param>
    private static async Task ShouldFailWith(Func<Task> action, ErrorKind kind, string? errorCode = null)
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(action);
        var appError = Assert.IsAssignableFrom<IAppError>(ex);
        appError.Kind.Should().Be(kind);
        if (errorCode != null)
        {
            appError.ErrorCode.Should().Be(errorCode);
        }
    }

    /// <summary>Verifies the active sessions endpoint derives its owner filter from the authenticated account.</summary>
    [Fact]
    public async Task GetMyActiveSessions_UsesTheSignedInOwner()
    {
        SignIn("Customer");
        _senderMock.Setup(s => s.Send(new GetMyActiveSessionsQuery(_userId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<MyActiveSessionDto>());

        var result = await _controller.GetMyActiveSessions(CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
        _senderMock.Verify(s => s.Send(new GetMyActiveSessionsQuery(_userId), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>Verifies the customer's history uses the authenticated owner and selected plate.</summary>
    [Fact]
    public async Task GetMyVehicleParkingHistory_UsesTheSignedInOwner()
    {
        SignIn("Customer");
        var expected = new GetMyVehicleParkingHistoryQuery(_userId, "51K-882.99", 2);
        _senderMock.Setup(s => s.Send(expected, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MyVehicleParkingHistoryDto([], false));

        var result = await _controller.GetMyVehicleParkingHistory(expected.Plate, expected.Page);

        result.Should().BeOfType<OkObjectResult>();
        _senderMock.Verify(s => s.Send(expected, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(nameof(SessionsController.RecognizeVehicle))]
    [InlineData(nameof(SessionsController.LookupActiveSession))]
    [InlineData(nameof(SessionsController.ConfirmCheckIn))]
    [InlineData(nameof(SessionsController.ConfirmCheckOut))]
    [InlineData(nameof(SessionsController.GetSessionHistory))]
    public void DeskEndpoints_RequireLotOperatorRoles(string actionName)
    {
        var method = typeof(SessionsController).GetMethod(actionName)!;

        var roles = method.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Roles).ToList();

        roles.Should().ContainSingle().Which.Should().Be("Staff,Manager,Admin");
    }

    [Fact]
    public void SessionImage_IsNotAnonymous()
    {
        var method = typeof(SessionsController).GetMethod(nameof(SessionsController.GetSessionImage))!;

        method.GetCustomAttributes<AllowAnonymousAttribute>().Should().BeEmpty();
    }

    [Fact]
    public async Task CheckIn_AsUser_Returns403()
    {
        SignIn("User");

        await ShouldFailWith(
            () => _controller.ConfirmCheckIn(new CheckInFormRequest { LicensePlate = "51K-882.99", AssignedSlot = "G-A01", LotId = Guid.NewGuid() }),
            ErrorKind.Forbidden);
        _senderMock.Verify(s => s.Send(It.IsAny<ConfirmCheckInCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CheckOut_AsUserWithoutLot_Returns403()
    {
        SignIn("User");

        await ShouldFailWith(
            () => _controller.ConfirmCheckOut(new CheckOutFormRequest { ExitLicensePlate = "51K-882.99" }),
            ErrorKind.Forbidden);
    }

    [Fact]
    public async Task CheckIn_AsManagerOfAnotherLot_Returns403()
    {
        SignIn("Manager");
        var lotId = Guid.NewGuid();
        _gatewayMock.Setup(g => g.CheckLotManagerAsync(_userId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LotManagerCheckResult(false, SessionMessages.LotNotManagedByUser));

        await ShouldFailWith(
            () => _controller.ConfirmCheckIn(new CheckInFormRequest { LicensePlate = "51K-882.99", AssignedSlot = "G-A01", LotId = lotId }),
            ErrorKind.Forbidden,
            ErrorCodes.LotNotManagedByUser);
    }

    [Fact]
    public async Task CheckIn_AsManagerOfTheLot_Returns201()
    {
        SignIn("Manager");
        var lotId = Guid.NewGuid();
        _gatewayMock.Setup(g => g.CheckLotManagerAsync(_userId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LotManagerCheckResult(true, null));
        _senderMock.Setup(s => s.Send(It.IsAny<ConfirmCheckInCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(SessionDto(lotId));

        var result = await _controller.ConfirmCheckIn(new CheckInFormRequest { LicensePlate = "51K-882.99", AssignedSlot = "G-A01", LotId = lotId });

        Assert.IsType<ObjectResult>(result).StatusCode.Should().Be(StatusCodes.Status201Created);
        _gatewayMock.Verify(g => g.CheckStaffLotAssignmentAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("Staff")]
    [InlineData("Manager")]
    public async Task CheckOut_AsOperatorWithoutLot_Returns400(string role)
    {
        SignIn(role);

        await ShouldFailWith(
            () => _controller.ConfirmCheckOut(new CheckOutFormRequest { ExitLicensePlate = "51K-882.99" }),
            ErrorKind.BadRequest,
            ErrorCodes.LotIdRequired);
        _senderMock.Verify(s => s.Send(It.IsAny<ConfirmCheckOutCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("Staff")]
    [InlineData("Manager")]
    public async Task History_AsOperatorWithoutLot_Returns400(string role)
    {
        SignIn(role);

        await ShouldFailWith(
            () => _controller.GetSessionHistory(null, null, null, 1, 20),
            ErrorKind.BadRequest,
            ErrorCodes.LotIdRequired);
        _senderMock.Verify(s => s.Send(It.IsAny<GetSessionHistoryQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("Staff")]
    [InlineData("Manager")]
    public async Task ActiveLookup_AsOperatorWithoutLot_Returns400(string role)
    {
        SignIn(role);

        await ShouldFailWith(
            () => _controller.LookupActiveSession("51K-882.99"),
            ErrorKind.BadRequest,
            ErrorCodes.LotIdRequired);
        _senderMock.Verify(s => s.Send(It.IsAny<GetActiveSessionByPlateQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ActiveLookup_AsUser_Returns403()
    {
        SignIn("User");

        await ShouldFailWith(() => _controller.LookupActiveSession("51K-882.99", null, Guid.NewGuid()), ErrorKind.Forbidden);
    }

    [Fact]
    public async Task ActiveLookup_AsStaffOfAnotherLot_Returns403()
    {
        SignIn("Staff");
        var lotId = Guid.NewGuid();
        _gatewayMock.Setup(g => g.CheckStaffLotAssignmentAsync(_userId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StaffAssignmentCheckResult(false, SessionMessages.StaffNotAssignedToLot, null));

        await ShouldFailWith(
            () => _controller.LookupActiveSession("51K-882.99", null, lotId),
            ErrorKind.Forbidden,
            ErrorCodes.StaffNotAssignedToLot);
    }

    [Fact]
    public async Task History_AsAdminWithoutLot_IsAllowed()
    {
        SignIn("Admin");
        _senderMock.Setup(s => s.Send(It.IsAny<GetSessionHistoryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedSessionHistoryDto(new List<SessionHistoryItemDto>(), 0, 1, 20, 1));

        var result = await _controller.GetSessionHistory(null, null, null, 1, 20);

        Assert.IsType<OkObjectResult>(result);
    }

    [Fact]
    public async Task Recognize_AsStaffWithoutLot_Returns400()
    {
        SignIn("Staff");
        var file = new Mock<IFormFile>();
        file.Setup(f => f.Length).Returns(3);

        await ShouldFailWith(
            () => _controller.RecognizeVehicle(new RecognizeVehicleRequest { Image = file.Object }),
            ErrorKind.BadRequest,
            ErrorCodes.LotIdRequired);
    }

    [Fact]
    public async Task CheckOut_PassesCallerRoleReasonAndPlateConfirmation()
    {
        SignIn("Manager");
        var lotId = Guid.NewGuid();
        _gatewayMock.Setup(g => g.CheckLotManagerAsync(_userId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LotManagerCheckResult(true, null));
        ConfirmCheckOutCommand? sent = null;
        _senderMock.Setup(s => s.Send(It.IsAny<ConfirmCheckOutCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ParkingSessionDto>, CancellationToken>((c, _) => sent = (ConfirmCheckOutCommand)c)
            .ReturnsAsync(SessionDto(lotId));

        await _controller.ConfirmCheckOut(new CheckOutFormRequest
        {
            ExitLicensePlate = "51K-882.99",
            LotId = lotId,
            TotalFee = 0,
            FeeOverrideReason = "Khách VIP",
            ConfirmPlateMismatch = true
        });

        sent.Should().NotBeNull();
        sent!.CallerRole.Should().Be("Manager");
        sent.TotalFeeVnd.Should().Be(0);
        sent.FeeOverrideReason.Should().Be("Khách VIP");
        sent.ConfirmPlateMismatch.Should().BeTrue();
        sent.ParkingLotId.Should().Be(lotId);
    }

    /// <summary>The photo list endpoint is open to desk roles only, like the single photo endpoint.</summary>
    [Fact]
    public void LostTicketDocumentList_RequiresDeskRoles()
    {
        var method = typeof(SessionsController).GetMethod(nameof(SessionsController.ListLostTicketDocuments))!;

        method.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Roles).Should().ContainSingle().Which.Should().Be("Staff,Manager,Admin");
    }

    /// <summary>Staff of the session's lot receive the photo metadata in the standard response envelope.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task LostTicketDocumentList_AsStaffOfTheLot_ReturnsItems()
    {
        SignIn("Staff");
        var sessionId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        _senderMock.Setup(s => s.Send(It.IsAny<GetSessionAccessInfoQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SessionAccessInfo(lotId, null));
        _gatewayMock.Setup(g => g.CheckStaffLotAssignmentAsync(_userId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StaffAssignmentCheckResult(true, string.Empty, "Lot A"));
        var documentId = Guid.NewGuid();
        _senderMock.Setup(s => s.Send(It.IsAny<ListLostTicketDocumentsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<LostTicketDocumentListItemDto>
            {
                new(documentId, "image/jpeg", 2048, _userId, DateTime.UtcNow.AddHours(-1), DateTime.UtcNow.AddDays(10), true)
            });

        var result = await _controller.ListLostTicketDocuments(sessionId);

        var response = Assert.IsType<ApiResponse<IReadOnlyList<LostTicketDocumentListItemDto>>>(Assert.IsType<OkObjectResult>(result).Value);
        response.Data.Should().ContainSingle().Which.Id.Should().Be(documentId);
        _senderMock.Verify(s => s.Send(
            It.Is<ListLostTicketDocumentsQuery>(q => q.SessionId == sessionId && q.UserId == _userId && q.Role == "Staff"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>Staff may not list the photos of a session of another lot.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task LostTicketDocumentList_AsStaffOfAnotherLot_Returns403()
    {
        SignIn("Staff");
        var lotId = Guid.NewGuid();
        _senderMock.Setup(s => s.Send(It.IsAny<GetSessionAccessInfoQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SessionAccessInfo(lotId, null));
        _gatewayMock.Setup(g => g.CheckStaffLotAssignmentAsync(_userId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StaffAssignmentCheckResult(false, SessionMessages.StaffNotAssignedToLot, null));

        await ShouldFailWith(() => _controller.ListLostTicketDocuments(Guid.NewGuid()), ErrorKind.Forbidden, ErrorCodes.StaffNotAssignedToLot);
        _senderMock.Verify(s => s.Send(It.IsAny<ListLostTicketDocumentsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>An unknown session gives 404 before any photo is read.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public async Task LostTicketDocumentList_UnknownSession_Returns404()
    {
        SignIn("Admin");
        var access = new SessionAccessInfo(Guid.NewGuid(), null);
        _senderMock.Setup(s => s.Send(It.IsAny<GetSessionAccessInfoQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(access);
        _senderMock.Setup(s => s.Send(It.IsAny<ListLostTicketDocumentsQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NotFoundException(SessionMessages.SessionDetailNotFound));

        await ShouldFailWith(() => _controller.ListLostTicketDocuments(Guid.NewGuid()), ErrorKind.NotFound);
    }

    [Fact]
    public async Task SessionDetail_AsUserOwner_ReturnsOk_AndOmitsStaffFieldsAndNotes()
    {
        SignIn("User");
        var checkInStaffId = Guid.NewGuid();
        var checkOutStaffId = Guid.NewGuid();
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", "51K-882.99", "img.jpg", null, 95.0, true,
            SessionPricingSnapshot.Default, checkInStaffId: checkInStaffId, checkInStaffName: "Entry Staff", ownerUserId: _userId);
        session.CompleteCheckOut("51K-882.99", null, null, 95.0, checkOutStaffId, "Exit Staff", notes: "Lý do chỉnh phí: VIP");
        _senderMock.Setup(s => s.Send(It.IsAny<GetSessionAccessInfoQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SessionAccessInfo(session.ParkingLotId, _userId));
        // The handler strips staff fields when it receives the customer role from the controller.
        _senderMock.Setup(s => s.Send(It.Is<GetSessionDetailByIdQuery>(q => q.CallerRole == "User"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ParkingSessionDetailDto.From(session).ForCustomer());

        var result = await _controller.GetSessionDetail(session.Id);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<ParkingSessionDetailDto>>(okResult.Value);
        response.Data!.CheckInStaffId.Should().BeNull();
        response.Data.CheckInStaffName.Should().BeNull();
        response.Data.CheckOutStaffId.Should().BeNull();
        response.Data.CheckOutStaffName.Should().BeNull();
        response.Data.Notes.Should().BeNull();

        using var json = System.Text.Json.JsonDocument.Parse(
            System.Text.Json.JsonSerializer.Serialize(response.Data, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
        foreach (var key in new[] { "checkInStaffId", "checkInStaffName", "checkOutStaffId", "checkOutStaffName", "notes" })
        {
            json.RootElement.TryGetProperty(key, out _).Should().BeFalse(key);
        }
    }

    [Theory]
    [InlineData("Staff")]
    [InlineData("Manager")]
    [InlineData("Admin")]
    public async Task SessionDetail_AsOperatorOrAdmin_KeepsStaffFieldsAndNotes(string role)
    {
        SignIn(role);
        var lotId = Guid.NewGuid();
        var checkInStaffId = Guid.NewGuid();
        var checkOutStaffId = Guid.NewGuid();
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, Guid.NewGuid(), "G-A01", "51K-882.99", "img.jpg", null, 95.0, true,
            SessionPricingSnapshot.Default, checkInStaffId: checkInStaffId, checkInStaffName: "Entry Staff");
        session.CompleteCheckOut("51K-882.99", null, null, 95.0, checkOutStaffId, "Exit Staff", notes: "Lý do chỉnh phí: VIP");
        _senderMock.Setup(s => s.Send(It.IsAny<GetSessionAccessInfoQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SessionAccessInfo(lotId, null));
        _gatewayMock.Setup(g => g.CheckStaffLotAssignmentAsync(_userId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StaffAssignmentCheckResult(true, string.Empty, "Lot A"));
        _gatewayMock.Setup(g => g.CheckLotManagerAsync(_userId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LotManagerCheckResult(true, null));
        _senderMock.Setup(s => s.Send(It.IsAny<GetSessionDetailByIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ParkingSessionDetailDto.From(session));

        var result = await _controller.GetSessionDetail(session.Id);

        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<ParkingSessionDetailDto>>(okResult.Value);
        response.Data!.CheckInStaffId.Should().Be(checkInStaffId);
        response.Data.CheckInStaffName.Should().Be("Entry Staff");
        response.Data.CheckOutStaffId.Should().Be(checkOutStaffId);
        response.Data.CheckOutStaffName.Should().Be("Exit Staff");
        response.Data.Notes.Should().Be("Lý do chỉnh phí: VIP");
    }

    [Fact]
    public async Task SessionDetail_AsUserNotOwner_Returns404()
    {
        SignIn("User");
        _senderMock.Setup(s => s.Send(It.IsAny<GetSessionAccessInfoQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SessionAccessInfo(Guid.NewGuid(), Guid.NewGuid()));

        await ShouldFailWith(() => _controller.GetSessionDetail(Guid.NewGuid()), ErrorKind.NotFound);
        _senderMock.Verify(s => s.Send(It.IsAny<GetSessionDetailByIdQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SessionDetail_AsUserOnWalkInSession_Returns404()
    {
        SignIn("User");
        _senderMock.Setup(s => s.Send(It.IsAny<GetSessionAccessInfoQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SessionAccessInfo(Guid.NewGuid(), null));

        await ShouldFailWith(() => _controller.GetSessionDetail(Guid.NewGuid()), ErrorKind.NotFound);
    }

    [Fact]
    public async Task SessionDetail_AsStaffOfAnotherLot_Returns403()
    {
        SignIn("Staff");
        var lotId = Guid.NewGuid();
        _senderMock.Setup(s => s.Send(It.IsAny<GetSessionAccessInfoQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SessionAccessInfo(lotId, null));
        _gatewayMock.Setup(g => g.CheckStaffLotAssignmentAsync(_userId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StaffAssignmentCheckResult(false, SessionMessages.StaffNotAssignedToLot, null));

        await ShouldFailWith(() => _controller.GetSessionDetail(Guid.NewGuid()), ErrorKind.Forbidden, ErrorCodes.StaffNotAssignedToLot);
    }

    [Fact]
    public async Task SessionDetail_AsManagerOfAnotherLot_Returns403()
    {
        SignIn("Manager");
        var lotId = Guid.NewGuid();
        _senderMock.Setup(s => s.Send(It.IsAny<GetSessionAccessInfoQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SessionAccessInfo(lotId, null));
        _gatewayMock.Setup(g => g.CheckLotManagerAsync(_userId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LotManagerCheckResult(false, SessionMessages.LotNotManagedByUser));

        await ShouldFailWith(() => _controller.GetSessionDetail(Guid.NewGuid()), ErrorKind.Forbidden, ErrorCodes.LotNotManagedByUser);
    }

    [Fact]
    public async Task SessionImage_AsUserNotOwner_Returns404()
    {
        SignIn("User");
        _senderMock.Setup(s => s.Send(It.IsAny<GetSessionAccessInfoQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SessionAccessInfo(Guid.NewGuid(), Guid.NewGuid()));

        await ShouldFailWith(() => _controller.GetSessionImage(Guid.NewGuid(), "entry-full"), ErrorKind.NotFound);
        _senderMock.Verify(s => s.Send(It.IsAny<GetSessionImageQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SessionImage_AsStaffOfTheLot_ReturnsFile()
    {
        SignIn("Staff");
        var lotId = Guid.NewGuid();
        _senderMock.Setup(s => s.Send(It.IsAny<GetSessionAccessInfoQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SessionAccessInfo(lotId, null));
        _gatewayMock.Setup(g => g.CheckStaffLotAssignmentAsync(_userId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StaffAssignmentCheckResult(true, string.Empty, "Lot A"));
        _senderMock.Setup(s => s.Send(It.IsAny<GetSessionImageQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredSessionImage(new byte[] { 0xFF, 0xD8, 0xFF }, "image/jpeg"));

        var result = await _controller.GetSessionImage(Guid.NewGuid(), "entry-full");

        Assert.IsType<FileContentResult>(result).ContentType.Should().Be("image/jpeg");
    }

    [Fact]
    public async Task SessionImage_Unauthenticated_Returns401()
    {
        _controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };

        await ShouldFailWith(() => _controller.GetSessionImage(Guid.NewGuid(), "entry-full"), ErrorKind.Unauthorized);
    }
}
