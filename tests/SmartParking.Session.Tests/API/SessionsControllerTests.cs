using System.Text;
using System.Text.Json;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SmartParking.Session.API.Controllers;
using SmartParking.Session.API.DTOs;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Commands.EnsureAccess;
using SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;
using SmartParking.Session.Application.Features.Sessions.Queries.GetActiveSessionByPlate;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionDetailById;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionHistory;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionImage;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.ValueObjects;
using Xunit;

using System.Security.Claims;
using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Session.Tests.API;

/// <summary>
/// Unit tests for <see cref="SessionsController"/>.
/// </summary>
public class SessionsControllerTests
{
    private readonly Mock<ISender> _senderMock = new();
    private readonly Mock<IParkingLotGrpcGateway> _parkingLotGatewayMock = new();
    private readonly SessionsController _controller;

    /// <summary>
    /// Initializes test dependencies and the controller under test.
    /// </summary>
    public SessionsControllerTests()
    {
        var lotAccessHandler = new EnsureLotAccessCommandHandler(_parkingLotGatewayMock.Object);
        var sessionAccessHandler = new EnsureSessionAccessCommandHandler(_senderMock.Object);
        _senderMock.Setup(s => s.Send(It.IsAny<EnsureLotAccessCommand>(), It.IsAny<CancellationToken>()))
            .Returns<EnsureLotAccessCommand, CancellationToken>((cmd, ct) => lotAccessHandler.Handle(cmd, ct));
        _senderMock.Setup(s => s.Send(It.IsAny<EnsureSessionAccessCommand>(), It.IsAny<CancellationToken>()))
            .Returns<EnsureSessionAccessCommand, CancellationToken>((cmd, ct) => sessionAccessHandler.Handle(cmd, ct));

        _controller = new SessionsController(_senderMock.Object);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new(ClaimTypes.Name, "Test Admin"),
            new(ClaimTypes.Role, "Admin")
        };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
    }

    /// <summary>
    /// Helper method to create a mock IFormFile.
    /// </summary>
    /// <param name="content">The text content to store in the stream.</param>
    /// <param name="fileName">The mock filename.</param>
    /// <param name="contentType">The mime type.</param>
    /// <returns>A configured IFormFile mock instance.</returns>
    private static IFormFile CreateMockFormFile(string content = "fake-image", string fileName = "test.jpg", string contentType = "image/jpeg")
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        var stream = new MemoryStream(bytes);
        var fileMock = new Mock<IFormFile>();
        fileMock.Setup(f => f.OpenReadStream()).Returns(stream);
        fileMock.Setup(f => f.FileName).Returns(fileName);
        fileMock.Setup(f => f.Length).Returns(bytes.Length);
        fileMock.Setup(f => f.ContentType).Returns(contentType);
        fileMock.Setup(f => f.CopyToAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .Returns<Stream, CancellationToken>((target, token) => stream.CopyToAsync(target, token));
        return fileMock.Object;
    }

    /// <summary>
    /// Tests that RecognizeVehicle returns 400 BadRequest when uploaded image is null or empty.
    /// </summary>
    [Fact]
    public async Task RecognizeVehicle_EmptyImage_ReturnsBadRequest()
    {
        // Act
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => _controller.RecognizeVehicle(new RecognizeVehicleRequest { Image = null! }, CancellationToken.None));


        // Assert: the error middleware turns the typed exception into the response
        var appError = Assert.IsAssignableFrom<IAppError>(ex);
        appError.Kind.Should().Be(ErrorKind.BadRequest);

    }

    /// <summary>
    /// Tests that RecognizeVehicle returns 400 BadRequest when request itself is null.
    /// </summary>
    [Fact]
    public async Task RecognizeVehicle_NullRequest_ReturnsBadRequest()
    {
        // Act
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => _controller.RecognizeVehicle(null!, CancellationToken.None));


        // Assert: the error middleware turns the typed exception into the response
        var appError = Assert.IsAssignableFrom<IAppError>(ex);
        appError.Kind.Should().Be(ErrorKind.BadRequest);

    }

    /// <summary>
    /// Tests that RecognizeVehicle returns 400 BadRequest when uploaded file length is 0.
    /// </summary>
    [Fact]
    public async Task RecognizeVehicle_ZeroLengthImage_ReturnsBadRequest()
    {
        // Arrange
        var mockFile = new Mock<IFormFile>();
        mockFile.Setup(f => f.Length).Returns(0);

        // Act
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => _controller.RecognizeVehicle(new RecognizeVehicleRequest { Image = mockFile.Object }, CancellationToken.None));


        // Assert: the error middleware turns the typed exception into the response
        var appError = Assert.IsAssignableFrom<IAppError>(ex);
        appError.Kind.Should().Be(ErrorKind.BadRequest);

    }

    /// <summary>
    /// Tests that RecognizeVehicle returns 200 OK with recognition data when image is valid.
    /// </summary>
    [Fact]
    public async Task RecognizeVehicle_ValidImage_ReturnsOk()
    {
        // Arrange
        var file = CreateMockFormFile();
        var recognitionDto = new RecognitionResponseDto(
            SessionId: null,
            LicensePlate: "51K-882.99",
            EntryLicensePlate: null,
            Confidence: 96.0,
            CroppedPlateUrl: "data:image/jpeg;base64,AQID",
            EntryFullImageUrl: null,
            EntryCroppedPlateUrl: null,
            CheckInDate: "27/10/2026",
            CheckInTime: "20:00:00",
            AssignedSlot: "G-A01",
            CheckOutDate: null,
            CheckOutTime: null,
            TotalDuration: null,
            EstimatedFee: null,
            Status: "valid",
            ErrorMessage: null,
            BodyType: "Sedan",
            AutoAccepted: true);

        _senderMock
            .Setup(s => s.Send(It.IsAny<RecognizeVehicleCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(recognitionDto);

        // Act
        var result = await _controller.RecognizeVehicle(new RecognizeVehicleRequest { Image = file, Mode = "checkin" }, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<RecognitionResponseDto>>(okResult.Value);
        response.Success.Should().BeTrue();
        response.Data!.LicensePlate.Should().Be("51K-882.99");
    }

    /// <summary>
    /// Tests that LookupActiveSession returns 200 OK when session exists.
    /// </summary>
    [Fact]
    public async Task LookupActiveSession_Found_ReturnsOk()
    {
        // Arrange
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", "51K-882.99", "img.jpg", null, 95.0, true, SessionPricingSnapshot.Default);
        var dto = ParkingSessionDto.From(session);

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetActiveSessionByPlateQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(dto);

        // Act
        var result = await _controller.LookupActiveSession("51K-882.99", null, null, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<ParkingSessionDto>>(okResult.Value);
        response.Success.Should().BeTrue();
        response.Data!.EntryLicensePlate.Should().Be("51K-882.99");

        // Active session has no exit data yet: the raw JSON must omit those keys, not send nulls.
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(response.Data, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        foreach (var key in new[] { "exitLicensePlate", "exitDate", "exitTime", "exitFullImageUrl", "exitCroppedPlateUrl", "exitConfidence", "isPlateMatched" })
        {
            json.RootElement.TryGetProperty(key, out _).Should().BeFalse(key);
        }
        json.RootElement.TryGetProperty("entryLicensePlate", out _).Should().BeTrue();
    }

    /// <summary>
    /// Tests that a checked-out session still serializes its exit fields.
    /// </summary>
    [Fact]
    public void ParkingSessionDto_CheckedOut_KeepsExitFieldsInJson()
    {
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", "51K-882.99", "img.jpg", null, 95.0, true, SessionPricingSnapshot.Default);
        session.CompleteCheckOut("51K-882.99", "exit.jpg", null, 95.0);

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(ParkingSessionDto.From(session), new JsonSerializerOptions(JsonSerializerDefaults.Web)));

        foreach (var key in new[] { "exitLicensePlate", "exitDate", "exitTime", "exitFullImageUrl", "exitConfidence", "isPlateMatched" })
        {
            json.RootElement.TryGetProperty(key, out _).Should().BeTrue(key);
        }
        json.RootElement.TryGetProperty("exitCroppedPlateUrl", out _).Should().BeFalse();
    }

    /// <summary>
    /// Tests that LookupActiveSession returns 404 NotFound when no session is found.
    /// </summary>
    [Fact]
    public async Task LookupActiveSession_NotFound_ReturnsNotFound()
    {
        // Arrange
        _senderMock
            .Setup(s => s.Send(It.IsAny<GetActiveSessionByPlateQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSessionDto?)null);

        // Act
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => _controller.LookupActiveSession("51K-999.99", null, null, CancellationToken.None));


        // Assert: the error middleware turns the typed exception into the response
        var appError = Assert.IsAssignableFrom<IAppError>(ex);
        appError.Kind.Should().Be(ErrorKind.NotFound);

    }

    /// <summary>
    /// Tests that ConfirmCheckIn returns 201 Created upon successful session registration.
    /// </summary>
    [Fact]
    public async Task ConfirmCheckIn_Valid_Returns201Created()
    {
        // Arrange
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", "51K-882.99", "img.jpg", null, 95.0, true, SessionPricingSnapshot.Default);
        var dto = ParkingSessionDto.From(session);

        _senderMock
            .Setup(s => s.Send(It.IsAny<ConfirmCheckInCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(dto);

        var request = new CheckInFormRequest
        {
            LicensePlate = "51K-882.99",
            AssignedSlot = "G-A01",
            Confidence = 95.0,
            FullImage = CreateMockFormFile()
        };

        // Act
        var result = await _controller.ConfirmCheckIn(request, CancellationToken.None);

        // Assert
        var createdResult = Assert.IsType<ObjectResult>(result);
        createdResult.StatusCode.Should().Be(StatusCodes.Status201Created);
        var response = Assert.IsType<ApiResponse<ParkingSessionDto>>(createdResult.Value);
        response.Success.Should().BeTrue();
    }

    /// <summary>
    /// Tests that ConfirmCheckIn decodes FullImageDataUrl when file is null.
    /// </summary>
    [Fact]
    public async Task ConfirmCheckIn_WithFullImageDataUrl_ProcessesBytes()
    {
        // Arrange
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", "51K-882.99", "img.jpg", null, 95.0, true, SessionPricingSnapshot.Default);
        var dto = ParkingSessionDto.From(session);

        _senderMock
            .Setup(s => s.Send(It.IsAny<ConfirmCheckInCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(dto);

        var request = new CheckInFormRequest
        {
            LicensePlate = "51K-882.99",
            AssignedSlot = "G-A01",
            Confidence = 95.0,
            FullImageDataUrl = "data:image/jpeg;base64,AQID"
        };

        // Act
        var result = await _controller.ConfirmCheckIn(request, CancellationToken.None);

        // Assert
        var createdResult = Assert.IsType<ObjectResult>(result);
        createdResult.StatusCode.Should().Be(StatusCodes.Status201Created);
    }

    /// <summary>
    /// Tests that ConfirmCheckOut returns 200 OK upon successful session completion.
    /// </summary>
    [Fact]
    public async Task ConfirmCheckOut_Valid_Returns200Ok()
    {
        // Arrange
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", "51K-882.99", "img.jpg", null, 95.0, true, SessionPricingSnapshot.Default);
        session.CompleteCheckOut("51K-882.99", null, null, 95.0);
        var dto = ParkingSessionDto.From(session);

        _senderMock
            .Setup(s => s.Send(It.IsAny<ConfirmCheckOutCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(dto);

        var request = new CheckOutFormRequest
        {
            SessionId = session.Id,
            ExitLicensePlate = "51K-882.99",
            Confidence = 95.0,
            FullImageDataUrl = "data:image/jpeg;base64,AQID"
        };

        // Act
        var result = await _controller.ConfirmCheckOut(request, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<ParkingSessionDto>>(okResult.Value);
        response.Success.Should().BeTrue();
    }

    /// <summary>
    /// Tests that GetSessionHistory returns 200 OK with paginated sessions.
    /// </summary>
    [Fact]
    public async Task GetSessionHistory_ReturnsOk()
    {
        // Arrange
        var paged = new PagedSessionHistoryDto(new List<SessionHistoryItemDto>(), 0, 1, 20, 1);
        _senderMock
            .Setup(s => s.Send(It.IsAny<GetSessionHistoryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(paged);

        // Act
        var result = await _controller.GetSessionHistory(null, null, null, 1, 20, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<PagedSessionHistoryDto>>(okResult.Value);
        response.Success.Should().BeTrue();
    }

    /// <summary>
    /// Tests that GetSessionDetail returns 200 OK with session detail.
    /// </summary>
    [Fact]
    public async Task GetSessionDetail_ReturnsOk()
    {
        // Arrange
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", "51K-882.99", "img.jpg", null, 95.0, true, SessionPricingSnapshot.Default);
        var detailDto = ParkingSessionDetailDto.From(session);

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetSessionDetailByIdQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(detailDto);

        // Act
        var result = await _controller.GetSessionDetail(session.Id, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<ParkingSessionDetailDto>>(okResult.Value);
        response.Success.Should().BeTrue();
        response.Data!.Id.Should().Be(session.Id);
    }

    /// <summary>
    /// Tests that GetSessionImage returns File content result when image is retrieved.
    /// </summary>
    [Fact]
    public async Task GetSessionImage_ReturnsFile()
    {
        // Arrange
        var sessionId = Guid.NewGuid();
        var storedImage = new StoredSessionImage(new byte[] { 0x1, 0x2, 0x3 }, "image/png");

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetSessionImageQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(storedImage);

        // Act
        var result = await _controller.GetSessionImage(sessionId, "entry-full", CancellationToken.None);

        // Assert
        var fileResult = Assert.IsType<FileContentResult>(result);
        fileResult.ContentType.Should().Be("image/png");
        fileResult.FileContents.Should().Equal(new byte[] { 0x1, 0x2, 0x3 });
    }

    /// <summary>
    /// Tests that RecognizeVehicle returns 403 Forbidden when staff user is not assigned to the target lot.
    /// </summary>
    [Fact]
    public async Task RecognizeVehicle_StaffUnauthorized_ReturnsForbidden()
    {
        // Arrange
        var staffId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, staffId.ToString()),
            new(ClaimTypes.Role, "Staff")
        };
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth")) }
        };

        _parkingLotGatewayMock
            .Setup(g => g.CheckStaffLotAssignmentAsync(staffId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StaffAssignmentCheckResult(false, "Chưa được phân công bãi này", null));

        var file = CreateMockFormFile();

        // Act
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => _controller.RecognizeVehicle(new RecognizeVehicleRequest { Image = file, Mode = "checkin", LotId = lotId }, CancellationToken.None));


        // Assert: the error middleware turns the typed exception into the response
        var appError = Assert.IsAssignableFrom<IAppError>(ex);
        appError.Kind.Should().Be(ErrorKind.Forbidden);

    }

    /// <summary>
    /// Tests that ConfirmCheckIn returns 403 Forbidden when staff user has missing ID or empty lot ID.
    /// </summary>
    [Fact]
    public async Task ConfirmCheckIn_StaffWithEmptyLotId_ReturnsForbidden()
    {
        // Arrange
        var staffId = Guid.NewGuid();
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, staffId.ToString()),
            new(ClaimTypes.Role, "Staff")
        };
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth")) }
        };

        var request = new CheckInFormRequest
        {
            LicensePlate = "51K-882.99",
            AssignedSlot = "G-A01",
            Confidence = 95.0,
            LotId = Guid.Empty
        };

        // Act
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => _controller.ConfirmCheckIn(request, CancellationToken.None));

        // Assert: the error middleware turns the typed exception into the response
        var appError = Assert.IsAssignableFrom<IAppError>(ex);
        appError.Kind.Should().Be(ErrorKind.Forbidden);
    }

    /// <summary>
    /// Tests that ConfirmCheckIn returns 403 Forbidden with default message when gateway returns unassigned without message.
    /// </summary>
    [Fact]
    public async Task ConfirmCheckIn_StaffUnauthorizedDefaultMessage_ReturnsForbidden()
    {
        // Arrange
        var staffId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, staffId.ToString()),
            new(ClaimTypes.Role, "Staff")
        };
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth")) }
        };

        _parkingLotGatewayMock
            .Setup(g => g.CheckStaffLotAssignmentAsync(staffId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StaffAssignmentCheckResult(false, string.Empty, null));

        var request = new CheckInFormRequest
        {
            LicensePlate = "51K-882.99",
            AssignedSlot = "G-A01",
            Confidence = 95.0,
            LotId = lotId
        };

        // Act
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => _controller.ConfirmCheckIn(request, CancellationToken.None));

        // Assert: the error middleware turns the typed exception into the response
        var appError = Assert.IsAssignableFrom<IAppError>(ex);
        appError.Kind.Should().Be(ErrorKind.Forbidden);
    }

    /// <summary>
    /// Tests that ConfirmCheckOut processes full image file upload when provided.
    /// </summary>
    [Fact]
    public async Task ConfirmCheckOut_WithFullImageFile_Returns200Ok()
    {
        // Arrange
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", "51K-882.99", "img.jpg", null, 95.0, true, SessionPricingSnapshot.Default);
        session.CompleteCheckOut("51K-882.99", null, null, 95.0);
        var dto = ParkingSessionDto.From(session);

        _senderMock
            .Setup(s => s.Send(It.IsAny<ConfirmCheckOutCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(dto);

        var request = new CheckOutFormRequest
        {
            SessionId = session.Id,
            ExitLicensePlate = "51K-882.99",
            Confidence = 95.0,
            FullImage = CreateMockFormFile()
        };

        // Act
        var result = await _controller.ConfirmCheckOut(request, CancellationToken.None);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<ApiResponse<ParkingSessionDto>>(okResult.Value);
        response.Success.Should().BeTrue();
    }

    /// <summary>
    /// Tests that GetSessionHistory returns 403 Forbidden when staff user requests a lot they are not assigned to.
    /// </summary>
    [Fact]
    public async Task GetSessionHistory_StaffUnauthorized_ReturnsForbidden()
    {
        // Arrange
        var staffId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, staffId.ToString()),
            new(ClaimTypes.Role, "Staff")
        };
        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth")) }
        };

        _parkingLotGatewayMock
            .Setup(g => g.CheckStaffLotAssignmentAsync(staffId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StaffAssignmentCheckResult(false, "Unauthorized lot", null));

        // Act
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => _controller.GetSessionHistory(null, null, lotId, 1, 20, CancellationToken.None));

        // Assert: the error middleware turns the typed exception into the response
        var appError = Assert.IsAssignableFrom<IAppError>(ex);
        appError.Kind.Should().Be(ErrorKind.Forbidden);
    }
}

