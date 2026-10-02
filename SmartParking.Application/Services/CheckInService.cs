using SmartParking.Application.DTOs;
using SmartParking.Application.Interfaces;
using SmartParking.Domain.Interfaces;

namespace SmartParking.Application.Services;

public class CheckInService : ICheckInService
{
    private readonly IParkingRepository _parkingRepository;

    public CheckInService(IParkingRepository parkingRepository)
    {
        _parkingRepository = parkingRepository;
    }

    public async Task<CheckInResponse> ExecuteAsync(CheckInRequest request)
    {
        // Đặt BREAKPOINT ở đây để kiểm tra tầng Application
        if (string.IsNullOrWhiteSpace(request.LicensePlate))
        {
            throw new ArgumentException("Biển số xe không được để trống.");
        }

        // Gọi xuống tầng Persistence qua Interface
        var ticket = await _parkingRepository.CreateTicketAsync(request.LicensePlate, request.SlotNumber);

        // Map sang DTO trả về cho tầng Presentation
        return new CheckInResponse(ticket.Id, ticket.LicensePlate, ticket.SlotNumber, ticket.CheckInTime);
    }
}
