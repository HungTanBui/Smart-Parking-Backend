using System.Text.Json;
using FluentAssertions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.Application.Commands;

/// <summary>
/// Unit tests for <see cref="RecognizeVehicleCommandHandler"/>.
/// </summary>
public class RecognizeVehicleCommandHandlerTests
{
    private readonly Mock<IVisionPlateRecognizer> _visionRecognizerMock = new();
    private readonly Mock<IParkingSessionRepository> _sessionRepositoryMock = new();
    private readonly Mock<IParkingLotGrpcGateway> _parkingLotGatewayMock = new();
    private readonly Mock<ISessionImageStorage> _imageStorageMock = new();
    private readonly Mock<IPrepaidBookingLookup> _prepaidBookingsMock = new();
    private readonly Mock<ISessionPaymentGateway> _paymentGatewayMock = new();
    private readonly RecognizeVehicleCommandHandler _handler;

    /// <summary>
    /// Initializes test dependencies and the handler under test.
    /// </summary>
    public RecognizeVehicleCommandHandlerTests()
    {
        _handler = new RecognizeVehicleCommandHandler(
            _visionRecognizerMock.Object,
            _sessionRepositoryMock.Object,
            _parkingLotGatewayMock.Object,
            _imageStorageMock.Object,
            _prepaidBookingsMock.Object,
            paymentGateway: _paymentGatewayMock.Object);
    }

    /// <summary>
    /// Tests that in check-in mode, when a valid plate is detected and slot is available, status is valid.
    /// </summary>
    [Fact]
    public async Task Handle_CheckInMode_WhenPlateRecognizedAndSlotAvailable_ReturnsValidStatus()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var imageBytes = new byte[] { 0xFF, 0xD8, 0xFF };

        _visionRecognizerMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                Success: true,
                Plate: "51K-882.99",
                AutoAccepted: true,
                ConfidencePercent: 96.5,
                VehicleType: "Car",
                BodyType: "Sedan",
                CroppedImageBase64DataUrl: "data:image/jpeg;base64,AQID",
                ErrorCode: null,
                Message: "Recognized"));

        _parkingLotGatewayMock
            .Setup(g => g.CheckSlotAvailabilityAsync(lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotAvailabilityResult(true, slotId, "G-A05", 1, lotId, SessionPricingSnapshot.Default));

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);

        var command = new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkin", lotId);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Status.Should().Be("valid");
        result.LicensePlate.Should().Be("51K-882.99");
        result.AssignedSlot.Should().Be("G-A05");
        result.AutoAccepted.Should().BeTrue();

        // Check-in must not echo the uploaded image or send check-out placeholders.
        using var json = ToJson(result);
        foreach (var key in new[] { "fullImageUrl", "entryLicensePlate", "checkOutDate", "checkOutTime", "totalDuration", "estimatedFee" })
        {
            json.RootElement.TryGetProperty(key, out _).Should().BeFalse(key);
        }
        json.RootElement.GetProperty("croppedPlateUrl").GetString().Should().Be("data:image/jpeg;base64,AQID");
    }

    private static JsonDocument ToJson(RecognitionResponseDto dto) =>
        JsonDocument.Parse(JsonSerializer.Serialize(dto, new JsonSerializerOptions(JsonSerializerDefaults.Web)));

    /// <summary>
    /// Tests that in check-in mode, if the vehicle already has an active session, status is set to needs_review.
    /// </summary>
    [Fact]
    public async Task Handle_CheckInMode_WhenExistingSessionFound_ReturnsNeedsReview()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var imageBytes = new byte[] { 0x1, 0x2 };

        _visionRecognizerMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                Success: true,
                Plate: "51K-882.99",
                AutoAccepted: true,
                ConfidencePercent: 95.0,
                VehicleType: "Car",
                BodyType: "Car",
                CroppedImageBase64DataUrl: null,
                ErrorCode: null,
                Message: "OK"));

        _parkingLotGatewayMock
            .Setup(g => g.CheckSlotAvailabilityAsync(lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotAvailabilityResult(true, slotId, "G-A01", 1, lotId, SessionPricingSnapshot.Default));

        var existingSession = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, slotId, "G-A01", "51K-882.99", "entry.jpg", null, 95.0, true, SessionPricingSnapshot.Default);

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingSession);

        var command = new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkin", lotId);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Status.Should().Be("needs_review");
        result.ErrorMessage.Should().Contain("hiện đang ở trong bãi");
        result.AssignedSlot.Should().Be("G-A01");
    }

    /// <summary>
    /// Tests that in check-in mode, when plate cannot be recognized, status is needs_review.
    /// </summary>
    [Fact]
    public async Task Handle_CheckInMode_WhenPlateNotRecognized_ReturnsNeedsReview()
    {
        // Arrange
        var imageBytes = new byte[] { 0x1, 0x2 };

        _visionRecognizerMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                Success: false,
                Plate: string.Empty,
                AutoAccepted: false,
                ConfidencePercent: 0,
                VehicleType: "Unknown",
                BodyType: null,
                CroppedImageBase64DataUrl: null,
                ErrorCode: "NO_PLATE",
                Message: "No plate found"));

        _parkingLotGatewayMock
            .Setup(g => g.CheckSlotAvailabilityAsync(It.IsAny<Guid?>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotAvailabilityResult(false, Guid.Empty, string.Empty, 0, Guid.Empty, SessionPricingSnapshot.Default));

        var command = new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkin");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Status.Should().Be("needs_review");
        result.ErrorMessage.Should().Be("No plate found");
    }

    /// <summary>
    /// Tests that in checkout mode, when an active session matches the scanned plate, session details and fee are returned.
    /// </summary>
    [Fact]
    public async Task Handle_CheckOutMode_WhenActiveSessionFound_ReturnsSessionDataAndCalculatedFee()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var imageBytes = new byte[] { 0x1, 0x2 };
        var activeSession = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, slotId, "G-B02", "51K-882.99", "sessions/entry-full.jpg", "sessions/entry-plate.jpg",
            95.0, true, SessionPricingSnapshot.Default with { OvernightFeeVnd = 0 }, entryTimeUtc: DateTime.UtcNow.AddMinutes(-120));

        _visionRecognizerMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                Success: true,
                Plate: "51K-882.99",
                AutoAccepted: true,
                ConfidencePercent: 97.0,
                VehicleType: "Car",
                BodyType: "Car",
                CroppedImageBase64DataUrl: "data:image/jpeg;base64,AQID",
                ErrorCode: null,
                Message: "OK"));

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeSession);

        _imageStorageMock
            .Setup(s => s.DownloadAsync("sessions/entry-full.jpg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredSessionImage(new byte[] { 0x3, 0x4 }, "image/jpeg"));

        _imageStorageMock
            .Setup(s => s.DownloadAsync("sessions/entry-plate.jpg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoredSessionImage(new byte[] { 0x5, 0x6 }, "image/jpeg"));

        _paymentGatewayMock.Setup(g => g.CanAutoPayEstimateAsync(activeSession, 40_000, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var command = new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkout", lotId);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Status.Should().Be("valid");
        result.SessionId.Should().Be(activeSession.Id);
        result.EntryLicensePlate.Should().Be("51K-882.99");
        result.AssignedSlot.Should().Be("G-B02");
        result.EstimatedFee.Should().Be(40_000);
        result.AutoPayEligible.Should().BeTrue();
        _paymentGatewayMock.Verify(g => g.RecordRegisteredSessionPaymentAsync(
            It.IsAny<ParkingSession>(), It.IsAny<CancellationToken>()), Times.Never);
        result.EntryFullImageUrl.Should().StartWith("data:image/jpeg;base64,");

        using var json = ToJson(result);
        json.RootElement.TryGetProperty("fullImageUrl", out _).Should().BeFalse();
        foreach (var key in new[] { "entryLicensePlate", "checkOutDate", "checkOutTime", "totalDuration", "estimatedFee" })
        {
            json.RootElement.TryGetProperty(key, out _).Should().BeTrue(key);
        }
    }

    /// <summary>Uses the same paid-window check and reservation identity for the exit quote and ticket type.</summary>
    /// <param name="bookingMatches">Whether Booking returned the reservation linked to the session.</param>
    /// <returns>The asynchronous test task.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Handle_CheckOutMode_UsesOnlyTheMatchedPrepaidBooking(bool bookingMatches)
    {
        var lotId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var activeSession = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, Guid.NewGuid(), "G-B02", "51K-882.99", "", null, 95, true,
            SessionPricingSnapshot.Default with { OvernightFeeVnd = 0 },
            entryTimeUtc: now.AddMinutes(-30), reservationId: reservationId);
        _visionRecognizerMock
            .Setup(v => v.RecognizePlateAsync(It.IsAny<byte[]>(), "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(true, "51K-882.99", true, 95, "Car", null, null, null, "OK"));
        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeSession);
        _prepaidBookingsMock
            .Setup(b => b.FindAsync(activeSession.EntryLicensePlate, lotId, activeSession.EntryTimeUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingInfo(
                bookingMatches ? reservationId : Guid.NewGuid(), "RSV-TEST", 20_000,
                BookingType: "Monthly", StartTimeUtc: now.AddHours(-1), EndTimeUtc: now.AddHours(1)));

        var result = await _handler.Handle(
            new RecognizeVehicleCommand([0x1, 0x2], "image/jpeg", "checkout", lotId), CancellationToken.None);

        result.ReservationId.Should().Be(reservationId);
        result.TicketType.Should().Be(bookingMatches ? "Vé tháng" : "Đặt trước");
        result.EstimatedFee.Should().Be(bookingMatches ? 0 : 30_000);
    }

    /// <summary>
    /// Tests that in checkout mode, if no active session is found, status is needs_review and error message is provided.
    /// </summary>
    [Fact]
    public async Task Handle_CheckOutMode_WhenNoActiveSessionFound_ReturnsNeedsReview()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var imageBytes = new byte[] { 0x1, 0x2 };

        _visionRecognizerMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                Success: true,
                Plate: "51K-882.99",
                AutoAccepted: true,
                ConfidencePercent: 95.0,
                VehicleType: "Car",
                BodyType: "Car",
                CroppedImageBase64DataUrl: null,
                ErrorCode: null,
                Message: "OK"));

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);

        var command = new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkout", lotId);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Status.Should().Be("needs_review");
        result.ErrorMessage.Should().Contain("Không tìm thấy dữ liệu xe vào cho biển số 51K-882.99");
        result.SessionId.Should().BeNull();
    }

    [Fact]
    public async Task Handle_CheckInMode_WhenPlateRecognized_NotAutoAccepted_ReturnsNeedsReviewWithOriginalMessage()
    {
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var imageBytes = new byte[] { 0x1, 0x2 };

        _visionRecognizerMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                Success: true,
                Plate: "51K-882.99",
                AutoAccepted: false,
                ConfidencePercent: 75.0,
                VehicleType: "Car",
                BodyType: "Car",
                CroppedImageBase64DataUrl: null,
                ErrorCode: null,
                Message: "Low confidence recognition"));

        _parkingLotGatewayMock
            .Setup(g => g.CheckSlotAvailabilityAsync(lotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotAvailabilityResult(true, slotId, "G-A01", 1, lotId, SessionPricingSnapshot.Default));

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);

        var command = new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkin", lotId);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Status.Should().Be("needs_review");
        result.ErrorMessage.Should().Be("Low confidence recognition");
        result.AutoAccepted.Should().BeFalse();
    }

    [Fact]
    public async Task Handle_CheckOutMode_WhenNoPlateDetected_ReturnsSpecificNoPlateMessage()
    {
        var lotId = Guid.NewGuid();
        var imageBytes = new byte[] { 0x1, 0x2 };

        _visionRecognizerMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                Success: false,
                Plate: string.Empty,
                AutoAccepted: false,
                ConfidencePercent: 0,
                VehicleType: "Unknown",
                BodyType: null,
                CroppedImageBase64DataUrl: null,
                ErrorCode: "NO_PLATE",
                Message: "No plate"));

        var command = new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkout", lotId);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Status.Should().Be("needs_review");
        result.ErrorMessage.Should().Contain("Không nhận diện được biển số xe ra");
        result.SessionId.Should().BeNull();
    }

    [Fact]
    public async Task Handle_CheckOutMode_WhenActiveSessionHasNoStoredImages_FallsBackToDataUrls()
    {
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var imageBytes = new byte[] { 0x1, 0x2 };
        var activeSession = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, slotId, "G-B02", "51K-882.99", null!, null,
            95.0, true, SessionPricingSnapshot.Default);

        _visionRecognizerMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                Success: true,
                Plate: "51K-882.99",
                AutoAccepted: true,
                ConfidencePercent: 97.0,
                VehicleType: "Car",
                BodyType: "Car",
                CroppedImageBase64DataUrl: "data:image/jpeg;base64,AQID",
                ErrorCode: null,
                Message: "OK"));

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeSession);

        var command = new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkout", lotId);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Status.Should().Be("valid");
        result.EntryFullImageUrl.Should().StartWith("data:image/jpeg;base64,");
        result.EntryCroppedPlateUrl.Should().Be("data:image/jpeg;base64,AQID");
    }

    [Fact]
    public async Task Handle_CheckOutMode_WhenVisionNotAutoAccepted_ReturnsNeedsReview()
    {
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var imageBytes = new byte[] { 0x1, 0x2 };
        var activeSession = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, slotId, "G-B02", "51K-882.99", null!, null,
            95.0, true, SessionPricingSnapshot.Default);

        _visionRecognizerMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                Success: true,
                Plate: "51K-882.99",
                AutoAccepted: false,
                ConfidencePercent: 80.0,
                VehicleType: "Car",
                BodyType: "Car",
                CroppedImageBase64DataUrl: null,
                ErrorCode: null,
                Message: "Confidence slightly low"));

        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeSession);

        var command = new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkout", lotId);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Status.Should().Be("needs_review");
        result.ErrorMessage.Should().Be("Confidence slightly low");
    }

    /// <summary>
    /// Verifies that in check-in mode, an active hourly booking supplies the reserved slot and "Đặt trước" ticket type.
    /// </summary>
    [Fact]
    public async Task Handle_CheckInMode_WhenActiveBookingExists_UsesReservedSlotAndReturnsReservation()
    {
        var lotId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var imageBytes = new byte[] { 0xFF, 0xD8, 0xFF };
        _visionRecognizerMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                true, "51K-882.99", true, 96.5, "Car", "Sedan", null, null, "Recognized"));
        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);
        _prepaidBookingsMock
            .Setup(g => g.FindAsync("51K-882.99", lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingInfo(reservationId, "RES-001", 30_000, slotId, "B-07", "Hourly"));

        var result = await _handler.Handle(
            new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkin", lotId),
            CancellationToken.None);

        result.AssignedSlot.Should().Be("B-07");
        result.ReservationId.Should().Be(reservationId);
        result.TicketType.Should().Be("Đặt trước");
        _parkingLotGatewayMock.Verify(
            g => g.CheckSlotAvailabilityAsync(It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    /// <summary>
    /// Verifies that in check-in mode, an active Monthly reservation returns the "Vé tháng" ticket type.
    /// </summary>
    [Fact]
    public async Task Handle_CheckInMode_WhenMonthlyReservationExists_ReturnsMonthlyTicketType()
    {
        var lotId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var imageBytes = new byte[] { 0xFF, 0xD8, 0xFF };
        _visionRecognizerMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                true, "51K-882.99", true, 96.5, "Car", "Sedan", null, null, "Recognized"));
        _prepaidBookingsMock
            .Setup(g => g.FindAsync("51K-882.99", lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingInfo(reservationId, "RES-002", 1_600_000, Guid.NewGuid(), "M-02", "Monthly"));

        var result = await _handler.Handle(
            new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkin", lotId),
            CancellationToken.None);

        result.AssignedSlot.Should().Be("M-02");
        result.ReservationId.Should().Be(reservationId);
        result.TicketType.Should().Be("Vé tháng");
    }

    /// <summary>
    /// Verifies that in check-in mode, an active session in another lot returns the other lot's name and suppresses barrier auto-open.
    /// </summary>
    [Fact]
    public async Task Handle_CheckInMode_WhenExistingSessionInOtherLot_ReturnsOtherLotNameAndBlocksBarrier()
    {
        var currentLotId = Guid.NewGuid();
        var otherLotId = Guid.NewGuid();
        var imageBytes = new byte[] { 0xFF, 0xD8, 0xFF };
        var existingInOtherLot = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), otherLotId, Guid.NewGuid(), "A-03", "51K-882.99", "entry.jpg", null, 95.0, true, SessionPricingSnapshot.Default);

        _visionRecognizerMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                true, "51K-882.99", true, 96.5, "Car", "Sedan", null, null, "Recognized"));
        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingInOtherLot);
        _parkingLotGatewayMock
            .Setup(g => g.GetParkingLotNameAsync(otherLotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync("Bãi xe nhiều tầng A");

        var result = await _handler.Handle(
            new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkin", currentLotId),
            CancellationToken.None);

        result.Status.Should().Be("needs_review");
        result.IsParkedInOtherLot.Should().BeTrue();
        result.ActiveLotName.Should().Be("Bãi xe nhiều tầng A");
        result.ErrorMessage.Should().Be("Xe 51K-882.99 hiện đang đỗ ở bãi khác: Bãi xe nhiều tầng A.");
        result.ErrorMessage.Should().NotContain("A-03");
        result.SessionId.Should().BeNull();
        result.AssignedSlot.Should().Be(string.Empty);
        result.BarrierOpened.Should().BeNull();
    }

    /// <summary>
    /// Verifies that in check-out mode, an active session in another lot returns the other lot's name with no entry images.
    /// </summary>
    [Fact]
    public async Task Handle_CheckOutMode_WhenActiveSessionInOtherLot_ReturnsOtherLotNameAndNoEntryImages()
    {
        var currentLotId = Guid.NewGuid();
        var otherLotId = Guid.NewGuid();
        var imageBytes = new byte[] { 0xFF, 0xD8, 0xFF };
        var activeInOtherLot = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), otherLotId, Guid.NewGuid(), "B-04", "51K-882.99", "entry.jpg", null, 95.0, true, SessionPricingSnapshot.Default);

        _visionRecognizerMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                true, "51K-882.99", true, 96.5, "Car", "Sedan", null, null, "Recognized"));
        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", currentLotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);
        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeInOtherLot);
        _parkingLotGatewayMock
            .Setup(g => g.GetParkingLotNameAsync(otherLotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync("Bãi xe nhiều tầng A");

        var result = await _handler.Handle(
            new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkout", currentLotId),
            CancellationToken.None);

        result.Status.Should().Be("needs_review");
        result.IsParkedInOtherLot.Should().BeTrue();
        result.ActiveLotName.Should().Be("Bãi xe nhiều tầng A");
        result.ErrorMessage.Should().Be("Xe 51K-882.99 hiện đang đỗ ở bãi khác: Bãi xe nhiều tầng A.");
        result.ErrorMessage.Should().NotContain("B-04");
        result.SessionId.Should().BeNull();
        result.EntryFullImageUrl.Should().BeNull();
        result.EntryCroppedPlateUrl.Should().BeNull();
    }

    /// <summary>
    /// Verifies that in check-out mode, an active session in another lot uses the fallback message when the lot name cannot be resolved.
    /// </summary>
    [Fact]
    public async Task Handle_CheckOutMode_WhenActiveSessionInOtherLotAndLotNameNull_ReturnsFallbackOtherLotMessage()
    {
        var currentLotId = Guid.NewGuid();
        var otherLotId = Guid.NewGuid();
        var imageBytes = new byte[] { 0xFF, 0xD8, 0xFF };
        var activeInOtherLot = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), otherLotId, Guid.NewGuid(), "B-04", "51K-882.99", "entry.jpg", null, 95.0, true, SessionPricingSnapshot.Default);

        _visionRecognizerMock
            .Setup(v => v.RecognizePlateAsync(imageBytes, "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(
                true, "51K-882.99", true, 96.5, "Car", "Sedan", null, null, "Recognized"));
        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", currentLotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSession?)null);
        _sessionRepositoryMock
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(activeInOtherLot);
        _parkingLotGatewayMock
            .Setup(g => g.GetParkingLotNameAsync(otherLotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string?)null);

        var result = await _handler.Handle(
            new RecognizeVehicleCommand(imageBytes, "image/jpeg", "checkout", currentLotId),
            CancellationToken.None);

        result.Status.Should().Be("needs_review");
        result.IsParkedInOtherLot.Should().BeTrue();
        result.ActiveLotName.Should().BeNull();
        result.ErrorMessage.Should().Be("Xe 51K-882.99 hiện đang đỗ ở bãi khác.");
    }
}
