// Bug: Row 11 (error envelope), Booking side
// Expected: every error response uses the envelope {success, message, errorCode, data, timestamp}, and a conflict is HTTP 409.
// Fix at:  src/Shared/SmartParking.Shared.Contracts/Responses/ApiErrorResponse.cs:8-22 (SHARED, not Booking: Booking's
//          ErrorMessage inherits it) for the missing data/timestamp; src/Shared/SmartParking.Shared.Contracts/Errors/AppErrors.cs
//          (ErrorKind has no Conflict, ErrorKinds.ToStatusCode never returns 409) and Booking.Application ConflictException
//          (Kind => BadRequest) for the 409.
// Owner:   caoducphat (ApiErrorResponse per git blame); ConflictException is Trần Đình Quốc Hưng.
// DECISION NEEDED: the shared XML doc says "errors use only 400, 401, 403, 404 and 500, conflicts are 400 + errorCode".
//          The 409 test follows the owner's table in the brief; if the team keeps 400, delete that test.
using System.Text.Json;
using FluentAssertions;
using SmartParking.Booking.API.Middlewares;
using SmartParking.Booking.Application.Common.Exceptions;
using Xunit;

namespace SmartParking.Booking.Tests.BugRepro;

[Trait("Category", "BugRepro")]
[Trait("Bug", "ROW-11")]
public class ROW11_ErrorEnvelopeTests
{
    [Fact]
    public void ErrorResponse_WhenSerialized_ShouldContainDataAndTimestamp()
    {
        // Arrange
        var (_, message) = new ErrorExceptionHandler().HandleException(new BusinessRuleException("boom", "SOME_CODE"));

        // Act: same options the exception middleware uses
        var json = JsonSerializer.Serialize(message, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        var keys = JsonDocument.Parse(json).RootElement.EnumerateObject().Select(p => p.Name).ToList();

        // Assert
        keys.Should().Contain(new[] { "success", "message", "errorCode", "data", "timestamp" },
            "ROW-11: error envelope is missing keys; got [{0}]", string.Join(", ", keys));
    }

    [Fact]
    public void GetStatusCode_WhenConflictException_ShouldBe409()
    {
        // Act
        var status = ErrorExceptionHandler.GetStatusCode(new ConflictException("duplicate", "SLOT_TIME_CONFLICT"));

        // Assert
        status.Should().Be(409, "ROW-11: a conflict is reported as HTTP {0} instead of 409", status);
    }
}
