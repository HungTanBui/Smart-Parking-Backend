using FluentAssertions;
using Microsoft.AspNetCore.Http;
using SmartParking.Session.API.Middlewares;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;

namespace SmartParking.Session.Tests.API;

/// <summary>Verifies lost-ticket storage failures reach clients as 500 with their Vietnamese messages.</summary>
public sealed class LostTicketDocumentErrorMappingTests
{
    private readonly ErrorExceptionHandler _handler = new();

    /// <summary>Maps a typed lost-ticket storage failure to 500 with its message instead of the generic error.</summary>
    /// <param name="message">Vietnamese message carried by the typed error.</param>
    /// <returns>An asynchronous test operation.</returns>
    [Theory]
    [InlineData(SessionMessages.LostTicketDocumentStorageNotConfigured)]
    [InlineData(SessionMessages.LostTicketDocumentUploadFailed)]
    public void HandleException_ForLostTicketStorageErrors_Returns500WithMessage(string message)
    {
        var (status, body) = _handler.HandleException(new ServiceUnavailableException(message));

        status.Should().Be(StatusCodes.Status500InternalServerError);
        body.Success.Should().BeFalse();
        body.Message.Should().Be(message);
        body.ErrorCode.Should().Be("SERVICE_UNAVAILABLE");
    }

    /// <summary>The typed error kind decides the status, so no untyped exception can degrade into the generic message.</summary>
    /// <returns>An asynchronous test operation.</returns>
    [Fact]
    public void GetStatusCode_ForLostTicketStorageError_Is500()
    {
        ErrorExceptionHandler.GetStatusCode(new ServiceUnavailableException(SessionMessages.LostTicketDocumentUploadFailed))
            .Should().Be(StatusCodes.Status500InternalServerError);
    }
}
