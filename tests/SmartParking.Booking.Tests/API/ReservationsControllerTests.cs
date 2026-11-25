using System.Security.Claims;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SmartParking.Booking.API.Controllers;
using SmartParking.Booking.API.Controllers.Base;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Models;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Features.Reservations.Commands.CancelReservation;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservationPayment;
using SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetActiveReservationByUser;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetMyReservations;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationById;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationQuote;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetSlotAvailability;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetSlotSchedules;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Booking.Tests.API;

public class ReservationsControllerTests
{
    private readonly Mock<ISender> _senderMock = new();
    private readonly ReservationsController _controller;
    private readonly Guid _userId = Guid.NewGuid();

    public ReservationsControllerTests()
    {
        _controller = new ReservationsController(_senderMock.Object);
        SetupControllerUser(_userId, "User");
    }

    private void SetupControllerUser(Guid userId, string role)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Role, role)
        };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        var claimsPrincipal = new ClaimsPrincipal(identity);

        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = claimsPrincipal }
        };
    }

    private static Reservation MakeReservation(Guid userId, ReservationStatus status = ReservationStatus.Pending)
    {
        var r = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-12",
            userId, "51A-99999", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(3),
            totalAmount: 50_000, holdDurationMinutes: 15,
            parkingLotName: "Bãi Bitexco");

        if (status == ReservationStatus.Confirmed) r.MarkAsConfirmed();
        if (status == ReservationStatus.Cancelled) r.MarkAsCancelled();
        if (status == ReservationStatus.Expired) r.MarkAsExpired();

        return r;
    }

    [Fact]
    public async Task CreatePendingReservation_ShouldReturn201Created()
    {
        var request = new CreateReservationRequest(
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            PlateNumber: "51F-12345",
            VehicleType: "Car4To7",
            StartTime: DateTime.UtcNow.AddHours(1),
            EndTime: DateTime.UtcNow.AddHours(3),
            BookingType: "Hourly");

        var expectedDto = ReservationDto.FromEntity(MakeReservation(_userId));

        _senderMock.Setup(s => s.Send(It.IsAny<CreatePendingReservationCommand>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(expectedDto);

        var result = await _controller.CreatePendingReservation(request, CancellationToken.None);

        var statusResult = result as ObjectResult;
        statusResult.Should().NotBeNull();
        statusResult!.StatusCode.Should().Be(StatusCodes.Status201Created);
        var apiResponse = statusResult.Value as ApiResponse<ReservationDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Success.Should().BeTrue();
        apiResponse.Data.Should().BeEquivalentTo(expectedDto);
    }

    [Fact]
    public async Task GetReservationById_ShouldReturn200Ok()
    {
        var resId = Guid.NewGuid();
        var expectedDto = ReservationDto.FromEntity(MakeReservation(_userId));

        _senderMock.Setup(s => s.Send(It.IsAny<GetReservationByIdQuery>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(expectedDto);

        var result = await _controller.GetReservationById(resId, CancellationToken.None);

        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        var apiResponse = okResult!.Value as ApiResponse<ReservationDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Data.Should().BeEquivalentTo(expectedDto);
    }

    [Fact]
    public async Task GetAvailability_ShouldReturn200Ok_UnwrappedList()
    {
        var lotId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddHours(1);
        var end = DateTime.UtcNow.AddHours(3);
        var slots = new List<BookableSlotDto>
        {
            new(Guid.NewGuid(), "A-01", 1, "Zone A", "Car")
        };

        _senderMock.Setup(s => s.Send(It.IsAny<GetSlotAvailabilityQuery>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(slots);

        var result = await _controller.GetAvailability(lotId, start, end, 1, CancellationToken.None);

        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        var payload = okResult!.Value as IReadOnlyList<BookableSlotDto>;
        payload.Should().NotBeNull();
        payload!.Should().HaveCount(1);
        payload[0].SlotCode.Should().Be("A-01");
    }

    [Fact]
    public async Task GetAvailability_WhenInvalidTimeRange_ShouldReturn400WithSimpleMessage()
    {
        var lotId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddHours(3);
        var end = DateTime.UtcNow.AddHours(1);

        var result = await _controller.GetAvailability(lotId, start, end, null, CancellationToken.None);

        var badRequest = result as BadRequestObjectResult;
        badRequest.Should().NotBeNull();
        badRequest!.Value.Should().BeEquivalentTo(new { message = "Thời gian kết thúc phải lớn hơn thời gian bắt đầu." });
    }

    [Fact]
    public async Task GetSlotSchedules_ShouldReturn200Ok_UnwrappedList()
    {
        var lotId = Guid.NewGuid();
        var from = DateTime.UtcNow.Date.AddDays(1);
        var to = from.AddDays(1);
        var intervals = new List<SlotBookedIntervalDto>
        {
            new("A-01", from.AddHours(2), from.AddHours(5))
        };

        _senderMock.Setup(s => s.Send(It.IsAny<GetSlotSchedulesQuery>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(intervals);

        var result = await _controller.GetSlotSchedules(lotId, from, to, null, CancellationToken.None);

        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        var payload = okResult!.Value as IReadOnlyList<SlotBookedIntervalDto>;
        payload.Should().NotBeNull();
        payload!.Should().HaveCount(1);
        payload[0].SlotCode.Should().Be("A-01");
    }

    [Fact]
    public async Task GetSlotSchedules_WhenSpanExceeds31Days_ShouldReturn400WithSimpleMessage()
    {
        var lotId = Guid.NewGuid();
        var from = DateTime.UtcNow;
        var to = from.AddDays(32);

        var result = await _controller.GetSlotSchedules(lotId, from, to, null, CancellationToken.None);

        var badRequest = result as BadRequestObjectResult;
        badRequest.Should().NotBeNull();
        badRequest!.Value.Should().BeEquivalentTo(new { message = "Khoảng thời gian tra cứu lịch đặt chỗ tối đa là 31 ngày." });
    }

    [Fact]
    public void PublicMapEndpoints_ShouldAllowAnonymous()
    {
        var availabilityMethod = typeof(ReservationsController).GetMethod(nameof(ReservationsController.GetAvailability));
        var schedulesMethod = typeof(ReservationsController).GetMethod(nameof(ReservationsController.GetSlotSchedules));

        availabilityMethod.Should().NotBeNull();
        schedulesMethod.Should().NotBeNull();
        availabilityMethod!.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), false).Should().HaveCount(1);
        schedulesMethod!.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), false).Should().HaveCount(1);
    }

    [Fact]
    public async Task GetQuote_ShouldReturn200Ok()
    {
        var lotId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddHours(1);
        var end = DateTime.UtcNow.AddHours(3);
        var quote = new ReservationQuoteDto(lotId, start, end, "Hourly", 50000L, 2.0, 10000L);

        _senderMock.Setup(s => s.Send(It.IsAny<GetReservationQuoteQuery>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(quote);

        var result = await _controller.GetQuote(lotId, start, end, "Hourly", CancellationToken.None);

        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        var apiResponse = okResult!.Value as ApiResponse<ReservationQuoteDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Data.Should().BeEquivalentTo(quote);
    }

    [Fact]
    public async Task GetActiveReservation_ShouldReturn200Ok_WithItemOrNull()
    {
        var expectedDto = ReservationDto.FromEntity(MakeReservation(_userId, ReservationStatus.Confirmed));

        _senderMock.Setup(s => s.Send(It.IsAny<GetActiveReservationByUserQuery>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(expectedDto);

        var result = await _controller.GetActiveReservation(CancellationToken.None);

        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        var apiResponse = okResult!.Value as ApiResponse<ReservationDto?>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Data.Should().BeEquivalentTo(expectedDto);
    }

    [Fact]
    public async Task GetMyReservations_ShouldReturn200Ok_WithPagedResult()
    {
        var paged = new PagedResult<ReservationDto>(
            new List<ReservationDto>(), 0, 1, 10);

        _senderMock.Setup(s => s.Send(It.Is<GetMyReservationsQuery>(q => q.Status == "Active" && q.Search == "EV"), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(paged);

        var result = await _controller.GetMyReservations(1, 10, "Active", "EV", CancellationToken.None);

        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        var apiResponse = okResult!.Value as ApiResponse<PagedResult<ReservationDto>>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Data.Should().BeEquivalentTo(paged);
    }

    [Fact]
    public async Task GetMyReservationsSummary_ShouldReturn200Ok_WithSummary()
    {
        var summary = new ReservationHistorySummaryDto(8, 1, 2, 1, 2, 2);
        _senderMock.Setup(s => s.Send(It.Is<GetMyReservationsSummaryQuery>(q => q.UserId == _userId && q.Search == "A-01"), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(summary);

        var result = await _controller.GetMyReservationsSummary("A-01", CancellationToken.None);

        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        var apiResponse = okResult!.Value as ApiResponse<ReservationHistorySummaryDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Data.Should().BeEquivalentTo(summary);
    }

    [Fact]
    public async Task CancelReservation_ShouldReturn200Ok()
    {
        var resId = Guid.NewGuid();
        var cancelledDto = ReservationDto.FromEntity(MakeReservation(_userId, ReservationStatus.Cancelled));

        _senderMock.Setup(s => s.Send(It.IsAny<CancelReservationCommand>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(cancelledDto);

        var result = await _controller.CancelReservation(resId, CancellationToken.None);

        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        var apiResponse = okResult!.Value as ApiResponse<ReservationDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Message.Should().Be(ErrorCodes.MSG_RESERVATION_CANCELLED);
    }

    [Fact]
    public async Task ConfirmPayment_ShouldReturn200Ok()
    {
        var resId = Guid.NewGuid();
        var confirmedDto = ReservationDto.FromEntity(MakeReservation(_userId, ReservationStatus.Confirmed));

        _senderMock.Setup(s => s.Send(It.IsAny<ConfirmReservationPaymentCommand>(), It.IsAny<CancellationToken>()))
                   .ReturnsAsync(confirmedDto);

        var result = await _controller.ConfirmPayment(resId, CancellationToken.None);

        var okResult = result as OkObjectResult;
        okResult.Should().NotBeNull();
        var apiResponse = okResult!.Value as ApiResponse<ReservationDto>;
        apiResponse.Should().NotBeNull();
        apiResponse!.Data.Should().BeEquivalentTo(confirmedDto);
    }

    [Fact]
    public void ApiControllerBase_ShouldExtractUserId_FromVariousClaims()
    {
        // 1. sub claim
        var subUserId = Guid.NewGuid();
        var subPrincipal = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", subUserId.ToString()) }, "Auth"));
        var testController = new TestApiController(_senderMock.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = subPrincipal } }
        };
        testController.ExposedGetUserId().Should().Be(subUserId);

        // 2. userId claim
        var customUserId = Guid.NewGuid();
        var customPrincipal = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("userId", customUserId.ToString()) }, "Auth"));
        testController.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = customPrincipal } };
        testController.ExposedGetUserId().Should().Be(customUserId);

        // 3. invalid or missing throws UnauthorizedAccessException
        var invalidPrincipal = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("userId", "not-a-guid") }, "Auth"));
        testController.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = invalidPrincipal } };
        var actInvalid = () => testController.ExposedGetUserId();
        actInvalid.Should().Throw<UnauthorizedAccessException>();

        var emptyPrincipal = new ClaimsPrincipal(new ClaimsIdentity());
        testController.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = emptyPrincipal } };
        var actEmpty = () => testController.ExposedGetUserId();
        actEmpty.Should().Throw<UnauthorizedAccessException>();
    }

    [Fact]
    public void ApiControllerBase_ShouldDetectAdminRoleCorrectly()
    {
        var testController = new TestApiController(_senderMock.Object);

        // Role = Admin
        var adminPrincipal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, "Admin"),
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())
        }, "Auth"));
        testController.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = adminPrincipal } };
        testController.ExposedIsAdmin().Should().BeTrue();

        // Role = User
        var userPrincipal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, "User"),
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())
        }, "Auth"));
        testController.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = userPrincipal } };
        testController.ExposedIsAdmin().Should().BeFalse();

        // Unauthenticated
        testController.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal() } };
        testController.ExposedIsAdmin().Should().BeFalse();
    }

    private class TestApiController : ApiControllerBase
    {
        public TestApiController() : base() { }
        public TestApiController(ISender sender) : base(sender) { }
        public Guid ExposedGetUserId() => GetUserId();
        public bool ExposedIsAdmin() => IsAdmin();
        public ISender ExposedSender => Sender;
    }

    [Fact]
    public void ApiControllerBase_SenderProperty_ShouldResolveFromServices_WhenNotProvidedInConstructor()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_senderMock.Object);
        var provider = services.BuildServiceProvider();

        var controller = new TestApiController
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { RequestServices = provider }
            }
        };

        controller.ExposedSender.Should().Be(_senderMock.Object);
    }
}
