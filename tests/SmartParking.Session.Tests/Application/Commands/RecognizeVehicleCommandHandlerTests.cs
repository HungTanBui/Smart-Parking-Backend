using System.Text.Json;
using FluentAssertions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using Xunit;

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
            _imageStorageMock.Object);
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
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", lotId, It.IsAny<CancellationToken>()))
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
        result.BodyType.Should().Be("Sedan");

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
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", lotId, It.IsAny<CancellationToken>()))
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
        result.EntryFullImageUrl.Should().StartWith("data:image/jpeg;base64,");

        using var json = ToJson(result);
        json.RootElement.TryGetProperty("fullImageUrl", out _).Should().BeFalse();
        foreach (var key in new[] { "entryLicensePlate", "checkOutDate", "checkOutTime", "totalDuration", "estimatedFee" })
        {
            json.RootElement.TryGetProperty(key, out _).Should().BeTrue(key);
        }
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
            .Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", lotId, It.IsAny<CancellationToken>()))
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
}
