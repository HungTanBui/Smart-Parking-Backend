using Microsoft.AspNetCore.Mvc;
using SmartParking.Application.DTOs;
using SmartParking.Application.Interfaces;

namespace SmartParking.WebAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ParkingController : ControllerBase
{
    private readonly ICheckInService _checkInService;

    public ParkingController(ICheckInService checkInService)
    {
        _checkInService = checkInService;
    }

    [HttpPost("check-in")]
    public async Task<IActionResult> CheckIn([FromBody] CheckInRequest request)
    {
        // Đặt BREAKPOINT ở đây để bắt request đầu vào
        var result = await _checkInService.ExecuteAsync(request);
        return Ok(result);
    }
}
