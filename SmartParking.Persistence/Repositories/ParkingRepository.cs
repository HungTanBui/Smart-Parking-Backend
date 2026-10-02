using SmartParking.Domain.Entities;
using SmartParking.Domain.Interfaces;

namespace SmartParking.Persistence.Repositories;

public class ParkingRepository : IParkingRepository
{
    public async Task<ParkingTicket> CreateTicketAsync(string licensePlate, string slotNumber)
    {

        
        var ticket = new ParkingTicket
        {
            Id = Guid.NewGuid(),
            LicensePlate = licensePlate,
            SlotNumber = slotNumber,
            CheckInTime = DateTime.UtcNow
        };

        return ticket;
    }
}
