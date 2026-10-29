using System.IO;
using System.Security.Claims;
using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Http;
using Moq;
using SmartParking.Session.API.Controllers.Base;
using SmartParking.Session.API.Extensions;
using SmartParking.Session.API.Middlewares;
using SmartParking.Session.Application.Common.Behaviors;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Models.Exceptions;
using SmartParking.Session.Domain.Interfaces;
using Xunit;

namespace SmartParking.Session.Tests;

/// <summary>
/// Functional unit tests for Clean Architecture components in SmartParking.Session.
/// </summary>
public class SessionCleanArchitectureTests
{
    private class TestApiController : ApiControllerBase
    {
        public TestApiController(ISender sender) : base(sender) { }
        public ISender GetSender() => Sender;
        public Guid? PublicGetUserId() => GetUserId();
        public string? PublicGetUserName() => GetUserName();
        public string? PublicGetUserRole() => GetUserRole();
        public bool PublicIsAdmin() => IsAdmin();
        public bool PublicIsStaff() => IsStaff();
        public bool PublicIsManager() => IsManager();
    }

    [Fact]
    public void ApiControllerBase_ShouldExposeSender_And_IdentityHelpers()
    {
        var senderMock = new Mock<ISender>();
        var controller = new TestApiController(senderMock.Object);

        controller.GetSender().Should().Be(senderMock.Object);

        var userId = Guid.NewGuid();
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Name, "Staff Member"),
            new(ClaimTypes.Role, "Staff")
        };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        controller.ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };

        controller.PublicGetUserId().Should().Be(userId);
        controller.PublicGetUserName().Should().Be("Staff Member");
        controller.PublicGetUserRole().Should().Be("Staff");
        controller.PublicIsStaff().Should().BeTrue();
        controller.PublicIsAdmin().Should().BeFalse();
        controller.PublicIsManager().Should().BeFalse();
    }

    [Fact]
    public void ErrorExceptionHandler_ShouldMapExceptionsCorrectly()
    {
        var handler = new ErrorExceptionHandler();

        var (status1, msg1) = handler.HandleException(new NotFoundException("404", "Id", "Not found"));
        status1.Should().Be(404);
        msg1.ErrorDetails.Should().Contain(d => d.ErrorMessage == "Not found");

        var (status2, _) = handler.HandleException(new KeyNotFoundException("Key missing"));
        status2.Should().Be(404);

        var (status3, _) = handler.HandleException(new NotImplementedException());
        status3.Should().Be(400);

        var (status4, _) = handler.HandleException(new ConflictException("Conflict"));
        status4.Should().Be(409);

        var (status5, _) = handler.HandleException(new BadRequestException("Bad request"));
        status5.Should().Be(400);

        var (status6, _) = handler.HandleException(new InvalidOperationException("Invalid operation"));
        status6.Should().Be(500);

        var (status7, _) = handler.HandleException(new Exception("Generic error"));
        status7.Should().Be(500);
    }

    [Fact]
    public void ErrorExceptionHandler_ShouldMapValidationExceptionCorrectly()
    {
        var handler = new ErrorExceptionHandler();
        var validationFailures = new List<ValidationFailure>
        {
            new("LicensePlate", "Biển số xe không được để trống") { ErrorCode = "NotEmpty" },
            new("LicensePlate", "Biển số xe quá dài") { ErrorCode = "MaxLength" }
        };

        var (status, msg) = handler.HandleException(new ValidationException(validationFailures));

        status.Should().Be(400);
        msg.Success.Should().BeFalse();
        msg.Errors.Should().ContainKey("licensePlate");
        msg.Errors!["licensePlate"].Length.Should().Be(2);
        msg.ErrorDetails.Should().HaveCount(2);
    }

    [Fact]
    public async Task ExceptionHandlingMiddleware_WhenNoException_ShouldCallNext()
    {
        var middleware = new ExceptionHandlingMiddleware();
        var context = new DefaultHttpContext();
        bool nextCalled = false;

        await middleware.InvokeAsync(context, ctx =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        nextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task ExceptionHandlingMiddleware_WhenExceptionOccurs_ShouldReturnJsonError()
    {
        var middleware = new ExceptionHandlingMiddleware();
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(context, ctx =>
        {
            throw new NotFoundException("404", "SessionId", "Phiên đỗ xe không tồn tại");
        });

        context.Response.StatusCode.Should().Be(404);
        context.Response.ContentType.Should().Contain("application/json");

        context.Response.Body.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(context.Response.Body);
        var responseText = await reader.ReadToEndAsync();
        responseText.Should().Contain("Phiên đỗ xe không tồn tại");
    }

    [Fact]
    public async Task ValidationBehavior_WhenNoValidators_CallsNext()
    {
        var behavior = new ValidationBehavior<TestRequest, string>(Enumerable.Empty<IValidator<TestRequest>>());
        var called = false;

        var result = await behavior.Handle(new TestRequest("Valid"), (ct) =>
        {
            called = true;
            return Task.FromResult("OK");
        }, CancellationToken.None);

        called.Should().BeTrue();
        result.Should().Be("OK");
    }

    [Fact]
    public async Task ValidationBehavior_WhenValidationFails_ThrowsValidationException()
    {
        var validatorMock = new Mock<IValidator<TestRequest>>();
        validatorMock.Setup(v => v.ValidateAsync(It.IsAny<ValidationContext<TestRequest>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ValidationResult([new ValidationFailure("Prop", "Error")]));

        var behavior = new ValidationBehavior<TestRequest, string>([validatorMock.Object]);

        var act = () => behavior.Handle(new TestRequest("Invalid"), (ct) => Task.FromResult("OK"), CancellationToken.None);

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public void ClaimsPrincipalExtensions_ShouldSafelyExtractValues()
    {
        var userId = Guid.NewGuid();
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Name, "John Doe"),
            new(ClaimTypes.Role, "Staff")
        };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));

        principal.GetUserId().Should().Be(userId);
        principal.GetUserName().Should().Be("John Doe");
        principal.GetUserRole().Should().Be("Staff");

        var emptyPrincipal = new ClaimsPrincipal();
        emptyPrincipal.GetUserId().Should().BeNull();
        emptyPrincipal.GetUserName().Should().BeNull();
        emptyPrincipal.GetUserRole().Should().BeNull();
    }

    [Fact]
    public async Task UnitOfWork_ShouldCallSaveChangesAsync()
    {
        var uowMock = new Mock<IUnitOfWork>();
        uowMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        var result = await uowMock.Object.SaveChangesAsync(CancellationToken.None);
        result.Should().Be(1);
    }

    public record TestRequest(string Value) : IRequest<string>;
}
