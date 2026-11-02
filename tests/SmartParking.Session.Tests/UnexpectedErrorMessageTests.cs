using SmartParking.Session.API.Middlewares;
using SmartParking.Session.Application.Common.Constants;

namespace SmartParking.Session.Tests;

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
        Assert.Equal(SessionMessages.InternalServerError, body.Message);
        Assert.All(body.ErrorDetails!, d => Assert.Equal(SessionMessages.InternalServerError, d.ErrorMessage));
    }
}
