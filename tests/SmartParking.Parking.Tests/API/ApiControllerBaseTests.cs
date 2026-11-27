using System.Security.Claims;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.Application.Common.Security;

namespace SmartParking.Parking.Tests.API;

/// <summary>
/// Tests for <see cref="ApiControllerBase"/> caller resolution.
/// </summary>
public class ApiControllerBaseTests
{
    /// <summary>
    /// Minimal controller exposing the base-class helpers for direct unit testing.
    /// </summary>
    private sealed class TestApiController : ApiControllerBase
    {
        /// <summary>Exposes <see cref="ApiControllerBase.Sender"/> for DI fallback resolution testing.</summary>
        /// <returns>The resolved sender.</returns>
        public ISender ResolveSender() => Sender;

        /// <summary>Exposes <see cref="ApiControllerBase.IsAdmin"/>.</summary>
        /// <returns>Whether the caller is an admin.</returns>
        public bool CallIsAdmin() => IsAdmin();

        /// <summary>Exposes <see cref="ApiControllerBase.GetLotCallerOrNull"/>.</summary>
        /// <returns>The caller, or null when unauthenticated.</returns>
        public LotCaller? CallGetLotCallerOrNull() => GetLotCallerOrNull();
    }

    /// <summary>
    /// Verifies <see cref="ApiControllerBase"/> resolves <see cref="ISender"/> from <see cref="HttpContext.RequestServices"/>
    /// and handles a null identity as well as an authenticated non-admin caller.
    /// </summary>
    [Fact]
    public void ApiControllerBase_ResolvesSenderAndHandlesNullIdentityAndCustomer()
    {
        var senderMock = new Mock<ISender>();
        var services = new ServiceCollection()
            .AddSingleton(senderMock.Object)
            .BuildServiceProvider();

        var httpContext = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal()
        };

        var controller = new TestApiController
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };

        controller.ResolveSender().Should().BeSameAs(senderMock.Object);
        controller.ResolveSender().Should().BeSameAs(senderMock.Object);
        controller.CallIsAdmin().Should().BeFalse();
        controller.CallGetLotCallerOrNull().Should().BeNull();

        var customerIdentity = new ClaimsIdentity([new Claim(ClaimTypes.Role, "Customer")], "TestAuth");
        httpContext.User = new ClaimsPrincipal(customerIdentity);
        controller.CallIsAdmin().Should().BeFalse();
    }
}
