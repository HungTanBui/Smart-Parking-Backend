using SmartParking.Domain.Entities;

namespace SmartParking.Domain.Interfaces;

public interface IParkingRepository
{
    Task<ParkingTicket> CreateTicketAsync(string licensePlate, string slotNumber);
}
