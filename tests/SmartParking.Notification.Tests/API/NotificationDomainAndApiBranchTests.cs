using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using Grpc.Core;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Notification.API.Grpc;
using SmartParking.Notification.API.Hubs;
using SmartParking.Notification.API.Middlewares;
using SmartParking.Notification.Application.Common;
using SmartParking.Notification.Application.DTOs;
using SmartParking.Notification.Application.Features.Email;
using SmartParking.Notification.Application.Features.Notifications.Commands.SendNotification;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;
using SmartParking.Shared.Grpc.Notification;
using Xunit;

namespace SmartParking.Notification.Tests.API;

public class NotificationDomainAndApiBranchTests
{
    [Fact]
    public void UserNotification_MarkAsRead_Twice_ShouldHitEarlyReturn()
    {
        var n = UserNotification.Create(
            Guid.NewGuid(), NotificationCategory.Booking, "T", "B", null, null, "K", EmailDeliveryStatus.Sent, DateTime.UtcNow);

        n.IsRead.Should().BeFalse();
        var now1 = DateTime.UtcNow;
        n.MarkAsRead(now1);
        n.IsRead.Should().BeTrue();
        n.ReadAt.Should().Be(now1);

        // Second call should return early and not update ReadAt
        var now2 = now1.AddMinutes(5);
        n.MarkAsRead(now2);
        n.ReadAt.Should().Be(now1);

        n.SetEmailStatus(EmailDeliveryStatus.Failed);
        n.EmailStatus.Should().Be(EmailDeliveryStatus.Failed);
    }

    [Fact]
    public async Task SignalRNotificationPusher_PushAsync_ShouldCallHubClient()
    {
        var hubContextMock = new Mock<IHubContext<NotificationHub, INotificationHubClient>>();
        var hubClientsMock = new Mock<IHubClients<INotificationHubClient>>();
        var clientMock = new Mock<INotificationHubClient>();

        hubContextMock.Setup(h => h.Clients).Returns(hubClientsMock.Object);
        hubClientsMock.Setup(c => c.User(It.IsAny<string>())).Returns(clientMock.Object);

        var pusher = new SignalRNotificationPusher(hubContextMock.Object);
        var dto = new NotificationDto(Guid.NewGuid(), "Booking", "Title", "Body", null, false, DateTime.UtcNow);

        await pusher.PushAsync("user-1", dto);

        clientMock.Verify(c => c.NotificationReceived(dto), Times.Once);
    }

    [Fact]
    public async Task NotificationGrpcService_Branches_ShouldCoverPortAndValidationErrors()
    {
        var senderMock = new Mock<ISender>();
        var inMemConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Kestrel:Endpoints:gRpc:Url"] = "http://localhost:5109"
            })
            .Build();

        var service = new NotificationGrpcService(senderMock.Object, inMemConfig);

        // 1. Port mismatch branch
        var httpContextWrongPort = new DefaultHttpContext();
        httpContextWrongPort.Connection.LocalPort = 5000;
        var callContextWrongPort = new TestServerCallContext(httpContextWrongPort);

        var actWrongPort = async () => await service.Send(new SendNotificationRequest { UserId = Guid.NewGuid().ToString() }, callContextWrongPort);
        await actWrongPort.Should().ThrowAsync<RpcException>().Where(e => e.StatusCode == StatusCode.PermissionDenied);

        // 2. ValidationException branch
        var httpContextRightPort = new DefaultHttpContext();
        httpContextRightPort.Connection.LocalPort = 5109;
        var callContextRightPort = new TestServerCallContext(httpContextRightPort);

        senderMock.Setup(s => s.Send(It.IsAny<SendNotificationCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ValidationException(new[] { new ValidationFailure("Title", "Title cannot be empty") }));

        var actVal = async () => await service.Send(new SendNotificationRequest { UserId = Guid.NewGuid().ToString() }, callContextRightPort);
        await actVal.Should().ThrowAsync<RpcException>().Where(e => e.StatusCode == StatusCode.InvalidArgument);

        // 3. Success branch
        var notifId = Guid.NewGuid();
        senderMock.Setup(s => s.Send(It.IsAny<SendNotificationCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SendNotificationResult(notifId, true));

        var res = await service.Send(new SendNotificationRequest
        {
            UserId = Guid.NewGuid().ToString(),
            Category = "Booking",
            Title = "Title",
            Body = "Body",
            LinkUrl = "/booking/1",
            ReferenceId = "REF_1",
            DedupKey = "DEDUP_1",
            SendEmail = true
        }, callContextRightPort);

        res.NotificationId.Should().Be(notifId.ToString());
        res.Created.Should().BeTrue();
    }

    [Fact]
    public async Task InternalPortInterceptor_ShouldCheckLocalPort()
    {
        var config = new ConfigurationBuilder().Build();
        var interceptor = new InternalPortInterceptor(config);

        var httpContextWrong = new DefaultHttpContext();
        httpContextWrong.Connection.LocalPort = 80;
        var callContextWrong = new TestServerCallContext(httpContextWrong);

        var actWrong = async () => await interceptor.UnaryServerHandler<string, string>(
            "req", callContextWrong, (req, ctx) => Task.FromResult("ok"));
        await actWrong.Should().ThrowAsync<RpcException>().Where(e => e.StatusCode == StatusCode.PermissionDenied);

        var httpContextRight = new DefaultHttpContext();
        httpContextRight.Connection.LocalPort = InternalPortInterceptor.DefaultGrpcPort;
        var callContextRight = new TestServerCallContext(httpContextRight);

        var res = await interceptor.UnaryServerHandler<string, string>(
            "req", callContextRight, (req, ctx) => Task.FromResult("ok"));
        res.Should().Be("ok");
    }

    [Fact]
    public async Task NotificationsController_Branches_ShouldCoverSubClaimAndUnauthorized()
    {
        var senderMock = new Mock<ISender>();
        var controller = new SmartParking.Notification.API.Controllers.NotificationsController(senderMock.Object);

        // 1. User with sub claim (no NameIdentifier)
        var userId = Guid.NewGuid();
        var contextWithSub = new DefaultHttpContext();
        contextWithSub.User = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity(new[] { new System.Security.Claims.Claim("sub", userId.ToString()) }));
        controller.ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = contextWithSub };

        senderMock.Setup(s => s.Send(It.IsAny<SmartParking.Notification.Application.Features.Notifications.Queries.GetNotifications.GetNotificationsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedNotificationsDto(Array.Empty<NotificationDto>(), 0, 1, 20));

        var resGet = await controller.GetNotifications(1, 20, true, CancellationToken.None);
        resGet.Should().BeOfType<Microsoft.AspNetCore.Mvc.OkObjectResult>();

        // 2. User with no valid Guid -> throws UnauthorizedException
        var contextInvalidGuid = new DefaultHttpContext();
        contextInvalidGuid.User = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity(new[] { new System.Security.Claims.Claim("sub", "not-a-guid") }));
        controller.ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = contextInvalidGuid };

        var actUnauthorized = async () => await controller.GetNotifications(1, 20, false, CancellationToken.None);
        await actUnauthorized.Should().ThrowAsync<UnauthorizedException>();

        // 3. User with no claims at all -> throws UnauthorizedException
        controller.ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = new DefaultHttpContext() };
        var actNoUser = async () => await controller.GetUnreadCount(CancellationToken.None);
        await actNoUser.Should().ThrowAsync<UnauthorizedException>();

        // Also test NotFoundException & UnauthorizedException constructors
        var nf = new NotFoundException("Not found item");
        nf.Message.Should().Be("Not found item");
        var unauth = new UnauthorizedException("Custom unauthorized");
        unauth.Message.Should().Be("Custom unauthorized");
    }

    [Fact]
    public async Task ExceptionHandlingMiddleware_ShouldCatchAndWriteError()
    {
        var middleware = new ExceptionHandlingMiddleware(NullLogger<ExceptionHandlingMiddleware>.Instance);

        // 1. Status 500 (Unhandled exception)
        var context500 = new DefaultHttpContext();
        context500.Response.Body = new MemoryStream();
        await middleware.InvokeAsync(context500, _ => throw new InvalidOperationException("Unhandled test exception"));
        context500.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);

        // 2. Status 404 (IAppError)
        var context404 = new DefaultHttpContext();
        context404.Response.Body = new MemoryStream();
        await middleware.InvokeAsync(context404, _ => throw new NotFoundException("Item missing"));
        context404.Response.StatusCode.Should().Be(StatusCodes.Status404NotFound);

        // 3. Status 400 (ValidationException with empty & non-empty property names)
        var context400 = new DefaultHttpContext();
        context400.Response.Body = new MemoryStream();
        var valEx = new ValidationException(new[]
        {
            new ValidationFailure("", "Empty property error"),
            new ValidationFailure("Title", "Title is required")
        });
        await middleware.InvokeAsync(context400, _ => throw valEx);
        context400.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public void NotificationGrpcService_GrpcPort_WithEmptyUrl_ShouldReturnDefault()
    {
        var emptyConfig = new ConfigurationBuilder().Build();
        NotificationGrpcService.GrpcPort(emptyConfig).Should().Be(NotificationGrpcService.DefaultGrpcPort);

        var customConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Kestrel:Endpoints:gRpc:Url"] = "http://localhost:9999" })
            .Build();
        NotificationGrpcService.GrpcPort(customConfig).Should().Be(9999);
    }

    [Fact]
    public async Task NotificationGrpcService_Send_WithEmptyLinkAndRef_ShouldPassNull()
    {
        var senderMock = new Mock<ISender>();
        var config = new ConfigurationBuilder().Build();
        var service = new NotificationGrpcService(senderMock.Object, config);

        var httpContext = new DefaultHttpContext();
        httpContext.Connection.LocalPort = NotificationGrpcService.DefaultGrpcPort;
        var callContext = new TestServerCallContext(httpContext);

        SendNotificationCommand? captured = null;
        senderMock.Setup(s => s.Send(It.IsAny<SendNotificationCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<SendNotificationResult>, CancellationToken>((cmd, _) => captured = (SendNotificationCommand)cmd)
            .ReturnsAsync(new SendNotificationResult(Guid.NewGuid(), true));

        await service.Send(new SendNotificationRequest
        {
            UserId = Guid.NewGuid().ToString(),
            Category = "Booking",
            Title = "Title",
            Body = "Body",
            LinkUrl = "",
            ReferenceId = "   ",
            DedupKey = "K",
            SendEmail = false
        }, callContext);

        captured.Should().NotBeNull();
        captured!.LinkUrl.Should().BeNull();
        captured.ReferenceId.Should().BeNull();
    }

    [Fact]
    public void NotificationEmailTemplate_Build_ShouldCoverNullAndNonNullLink()
    {
        var recipient = new EmailRecipient("user@example.com", "Nguyen Van A", true);

        // 1. With LinkUrl
        var notifWithLink = UserNotification.Create(
            Guid.NewGuid(), NotificationCategory.Booking, "Title", "Body", "/booking/123", "REF_1", "K1", EmailDeliveryStatus.Pending, DateTime.UtcNow);
        var emailWithLink = NotificationEmailTemplate.Build(notifWithLink, recipient, "http://localhost:5173/");
        emailWithLink.HtmlBody.Should().Contain("Mở trong ứng dụng");

        // 2. Without LinkUrl
        var notifNoLink = UserNotification.Create(
            Guid.NewGuid(), NotificationCategory.Booking, "Title", "Body", null, null, "K2", EmailDeliveryStatus.Pending, DateTime.UtcNow);
        var emailNoLink = NotificationEmailTemplate.Build(notifNoLink, recipient, "http://localhost:5173");
        emailNoLink.HtmlBody.Should().NotContain("Mở trong ứng dụng");
    }

    [Fact]
    public void SmtpEmailSender_IsConfigured_Branches()
    {
        var emptySettings = Microsoft.Extensions.Options.Options.Create(new SmartParking.Notification.Infrastructure.Mail.MailSettings());
        var senderEmpty = new SmartParking.Notification.Infrastructure.Mail.SmtpEmailSender(emptySettings);
        senderEmpty.IsConfigured.Should().BeFalse();

        var placeholderSettings = Microsoft.Extensions.Options.Options.Create(new SmartParking.Notification.Infrastructure.Mail.MailSettings
        {
            SenderEmail = "your-gmail@gmail.com",
            Password = "your-gmail-password"
        });
        var senderPlaceholder = new SmartParking.Notification.Infrastructure.Mail.SmtpEmailSender(placeholderSettings);
        senderPlaceholder.IsConfigured.Should().BeFalse();

        var validSettings = Microsoft.Extensions.Options.Options.Create(new SmartParking.Notification.Infrastructure.Mail.MailSettings
        {
            SenderEmail = "support@smartparking.vn",
            Password = "app-password"
        });
        var senderValid = new SmartParking.Notification.Infrastructure.Mail.SmtpEmailSender(validSettings);
        senderValid.IsConfigured.Should().BeTrue();
    }

    [Fact]
    public async Task IdentityRecipientDirectory_GetAsync_Branches()
    {
        var clientMock = new Mock<SmartParking.Shared.Grpc.Identity.IdentityGrpc.IdentityGrpcClient>();
        var directory = new SmartParking.Notification.Infrastructure.Identity.IdentityRecipientDirectory(clientMock.Object);

        // NotFound returns null
        var rpcNotFound = new RpcException(new Status(StatusCode.NotFound, "Not found"));
        clientMock.Setup(c => c.GetUserByIdAsync(It.IsAny<SmartParking.Shared.Grpc.Identity.GetUserByIdRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(rpcNotFound);

        var resultNotFound = await directory.GetAsync(Guid.NewGuid(), CancellationToken.None);
        resultNotFound.Should().BeNull();

        // Other exception throws
        var rpcUnavailable = new RpcException(new Status(StatusCode.Unavailable, "Unavailable"));
        clientMock.Setup(c => c.GetUserByIdAsync(It.IsAny<SmartParking.Shared.Grpc.Identity.GetUserByIdRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(rpcUnavailable);

        var act = async () => await directory.GetAsync(Guid.NewGuid(), CancellationToken.None);
        await act.Should().ThrowAsync<RpcException>();
    }

    private class TestServerCallContext : ServerCallContext
    {
        private readonly HttpContext _httpContext;

        public TestServerCallContext(HttpContext httpContext) => _httpContext = httpContext;

        protected override string MethodCore => "Send";
        protected override string HostCore => "localhost";
        protected override string PeerCore => "127.0.0.1";
        protected override DateTime DeadlineCore => DateTime.MaxValue;
        protected override Metadata RequestHeadersCore => new();
        protected override CancellationToken CancellationTokenCore => CancellationToken.None;
        protected override Metadata ResponseTrailersCore => new();
        protected override Status StatusCore { get; set; }
        protected override WriteOptions? WriteOptionsCore { get; set; }
        protected override AuthContext AuthContextCore => null!;

        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => null!;
        protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;

        protected override IDictionary<object, object> UserStateCore => new Dictionary<object, object>
        {
            ["__HttpContext"] = _httpContext
        };
    }
}
