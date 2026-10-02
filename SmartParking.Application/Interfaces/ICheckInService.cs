using SmartParking.Application.DTOs;

namespace SmartParking.Application.Interfaces;

public interface ICheckInService
{
    Task<CheckInResponse> ExecuteAsync(CheckInRequest request);
}
