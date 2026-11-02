using SmartParking.Vehicle.API.Middlewares;
using SmartParking.Vehicle.Application.Common.Constants;

namespace SmartParking.Vehicle.Tests;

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
        Assert.Equal(VehicleMessages.UnexpectedError, body.Message);
        Assert.Equal(SmartParking.Shared.Contracts.Errors.CommonErrorCodes.UnexpectedError, body.ErrorCode);
    }
}
