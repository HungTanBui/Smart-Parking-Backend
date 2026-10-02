namespace SmartParking.Application.DTOs;

public record CheckInRequest(string LicensePlate, string SlotNumber);

public record CheckInResponse(Guid TicketId, string LicensePlate, string SlotNumber, DateTime CheckInTime);
