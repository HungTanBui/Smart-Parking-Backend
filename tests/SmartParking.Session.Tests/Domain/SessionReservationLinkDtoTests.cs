using System.Text.Json;
using FluentAssertions;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.ValueObjects;
using Xunit;

namespace SmartParking.Session.Tests.Domain;

/// <summary>
/// Verifies that session DTOs expose the reservation link and the server-derived ticket type.
/// </summary>
public class SessionReservationLinkDtoTests
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>
    /// Creates an active session, optionally linked to a reservation.
    /// </summary>
    /// <param name="reservationId">The reservation to link, or null for a walk-in session.</param>
    /// <returns>The created session.</returns>
    private static ParkingSession CreateSession(Guid? reservationId) =>
        ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(),
            parkingLotId: Guid.NewGuid(),
            slotId: Guid.NewGuid(),
            slotCode: "A-01",
            entryLicensePlate: "51A-12345",
            entryFullImagePath: string.Empty,
            entryCroppedPlatePath: null,
            entryConfidence: 95.0,
            entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default,
            vehicleType: "Car",
            reservationId: reservationId);

    /// <summary>
    /// A reserved session returns its ReservationId and the "Đặt trước" ticket type in every session DTO.
    /// </summary>
    [Fact]
    public void ReservedSession_ShouldExposeReservationIdAndReservedTicketType()
    {
        var reservationId = Guid.NewGuid();
        var session = CreateSession(reservationId);

        var dto = ParkingSessionDto.From(session);
        var history = SessionHistoryItemDto.From(session);
        var detail = ParkingSessionDetailDto.From(session);

        dto.ReservationId.Should().Be(reservationId);
        dto.TicketType.Should().Be(SessionTicketTypes.Reserved);
        history.ReservationId.Should().Be(reservationId);
        history.TicketType.Should().Be(SessionTicketTypes.Reserved);
        detail.ReservationId.Should().Be(reservationId);
        detail.TicketType.Should().Be(SessionTicketTypes.Reserved);
    }

    /// <summary>
    /// A walk-in session omits both optional fields so existing clients keep their current behavior.
    /// </summary>
    [Fact]
    public void WalkInSession_ShouldOmitReservationFieldsFromJson()
    {
        var session = CreateSession(null);

        var json = JsonSerializer.Serialize(ParkingSessionDto.From(session), JsonOptions);
        var historyJson = JsonSerializer.Serialize(SessionHistoryItemDto.From(session), JsonOptions);

        json.Should().NotContain("reservationId").And.NotContain("ticketType");
        historyJson.Should().NotContain("reservationId").And.NotContain("ticketType");
    }

    /// <summary>
    /// Monthly and hourly booking types resolve to their respective Vietnamese ticket labels.
    /// </summary>
    [Fact]
    public void SessionTicketTypes_ShouldResolveBookingAndMonthlyLabels()
    {
        var reservationId = Guid.NewGuid();

        SessionTicketTypes.From(reservationId, "Hourly").Should().Be("Đặt trước");
        SessionTicketTypes.From(reservationId, "Monthly").Should().Be("Vé tháng");
        SessionTicketTypes.From(null, "Monthly").Should().BeNull();
    }
}

