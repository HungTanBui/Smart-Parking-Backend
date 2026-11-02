using SmartParking.Parking.API.Middlewares;
using SmartParking.Parking.Application.Common.Constants;

namespace SmartParking.Parking.Tests;

/// <summary>
/// Unexpected errors must reach users as one Vietnamese sentence; the exception text stays in the logs.
/// </summary>
public class UnexpectedErrorMessageTests
{
    [Fact]
    public void HandleException_WithUnexpectedError_ReturnsVietnameseMessageWithoutExceptionText()
    {
        var (status, body) = new ErrorExceptionHandler().HandleException(new Exception("Object reference not set secret-host:1433"));

        Assert.Equal(500, status);
        Assert.Equal(ParkingLotMessages.UnexpectedError, body.Message);
        Assert.All(body.ErrorDetails!, d => Assert.Equal(ParkingLotMessages.UnexpectedError, d.ErrorMessage));
    }
}
