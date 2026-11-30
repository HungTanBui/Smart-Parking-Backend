using System.Net.Security;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartParking.Identity.API.Controllers;
using SmartParking.Identity.API.Controllers.Base;
using SmartParking.Identity.API.Extensions;
using SmartParking.Identity.API.Middlewares;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.CreateUser;
using SmartParking.Identity.Application.Features.Users.Commands.LinkVneid;
using SmartParking.Identity.Application.Features.Users.Queries.GetStaffUsers;
using SmartParking.Identity.Application.Features.Users.Queries.GetUserBasicInfo;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Application.Interfaces.Mail;
using RoleEntity = SmartParking.Identity.Domain.Entities.Role;
using SmartParking.Identity.Domain.Interfaces;
using SmartParking.Identity.Infrastructure.Authentication;
using SmartParking.Shared.Infrastructure.Authentication;
using StackExchange.Redis;

namespace SmartParking.Identity.Tests;

public class TestIdentityApiController : ApiControllerBase
{
    public TestIdentityApiController(ISender sender) : base(sender) { }
    public TestIdentityApiController() : base() { }

    public ISender TestSender => Sender;
}

public class IdentityDeepBranchCoverageTests
{
    [Fact]
    public void User_DomainEntity_CoversAllMutationBranches()
    {
        // 1. CreateByAdmin
        var adminUser = User.CreateByAdmin("admin@gmail.com", "HashedPass1", "Admin Name", " 0901111111 ", Roles.AdminId, true);
        adminUser.Email.Should().Be("admin@gmail.com");
        adminUser.PhoneNumber.Should().Be("0901111111");
        adminUser.HasPassword.Should().BeTrue();
        adminUser.PasswordLastChanged.Should().NotBeNull();

        var adminUserNoPhone = User.CreateByAdmin("admin2@gmail.com", null, "Admin Two", "   ", Roles.AdminId, false);
        adminUserNoPhone.PhoneNumber.Should().BeNull();
        adminUserNoPhone.HasPassword.Should().BeFalse();
        adminUserNoPhone.PasswordLastChanged.Should().BeNull();

        // 2. CreateFromGoogle
        var googleUser = User.CreateFromGoogle("google@gmail.com", "Google User", "http://avatar.jpg", "sub-123", Roles.UserId);
        googleUser.GoogleSubject.Should().Be("sub-123");
        googleUser.IsEmailVerified.Should().BeTrue();
        googleUser.HasPassword.Should().BeFalse();

        // 3. CreateFromVneid
        var vneidUser = User.CreateFromVneid("vneid@gmail.com", "VNeID User", "0902222222", "vneid-sub-456", Roles.UserId, true);
        vneidUser.IsVneidVerified.Should().BeTrue();
        vneidUser.VneidVerifiedAt.Should().NotBeNull();
        vneidUser.VneidSubject.Should().Be("vneid-sub-456");

        // 4. UpdateProfile
        adminUser.UpdateProfile("Updated Full Name", "0909999999", "http://newavatar.jpg");
        adminUser.FullName.Should().Be("Updated Full Name");
        adminUser.PhoneNumber.Should().Be("0909999999");
        adminUser.AvatarUrl.Should().Be("http://newavatar.jpg");

        adminUser.UpdateProfile(null, "   ", null, removeAvatar: true);
        adminUser.AvatarUrl.Should().BeNull();
        adminUser.PhoneNumber.Should().BeNull();

        // 5. ChangePassword, AssignRole, RemovePassword, MarkEmailAsVerified
        adminUser.ChangePassword("NewHashedPass");
        adminUser.Password.Should().Be("NewHashedPass");

        adminUser.AssignRole(Roles.ManagerId);
        adminUser.RoleId.Should().Be(Roles.ManagerId);

        adminUser.RemovePassword();
        adminUser.HasPassword.Should().BeFalse();

        adminUser.MarkEmailAsVerified();
        adminUser.IsEmailVerified.Should().BeTrue();

        // 6. LinkGoogle and LinkVneid
        adminUser.LinkGoogle("google-sub-789");
        adminUser.GoogleSubject.Should().Be("google-sub-789");

        adminUser.LinkVneid("vneid-sub-789");
        adminUser.VneidSubject.Should().Be("vneid-sub-789");
        adminUser.IsVneidVerified.Should().BeTrue();

        // 7. Activate, Deactivate, SetStatus, SoftDelete
        adminUser.Deactivate();
        adminUser.Status.Should().BeFalse();

        adminUser.Activate();
        adminUser.Status.Should().BeTrue();

        adminUser.SetStatus(false);
        adminUser.Status.Should().BeFalse();

        adminUser.SoftDelete();
        adminUser.IsDeleted.Should().BeTrue();
        adminUser.DeletedAt.Should().NotBeNull();
        adminUser.Status.Should().BeFalse();
    }

    [Fact]
    public async Task GetUserBasicInfo_Handlers_CoversAllBranches()
    {
        var mockRepo = new Mock<IUserRepository>();
        var ct = CancellationToken.None;

        var user = User.Create("staff@gmail.com", "pass", "Staff Member", "0903333333", Roles.StaffId);

        // 1. GetUserByPhoneHandler
        var phoneHandler = new GetUserByPhoneHandler(mockRepo.Object);
        mockRepo.Setup(r => r.GetByPhoneNumberAsync("0903333333", ct)).ReturnsAsync(user);
        mockRepo.Setup(r => r.GetByPhoneNumberAsync("0900000000", ct)).ReturnsAsync((User?)null);

        (await phoneHandler.Handle(new GetUserByPhoneQuery("0900000000"), ct)).Should().BeNull();
        var byPhone = await phoneHandler.Handle(new GetUserByPhoneQuery("0903333333"), ct);
        byPhone.Should().NotBeNull();
        byPhone!.Role.Should().Be("Staff");

        // 2. GetUserByEmailHandler
        var emailHandler = new GetUserByEmailHandler(mockRepo.Object);
        mockRepo.Setup(r => r.GetByEmailAsync("staff@gmail.com", ct)).ReturnsAsync(user);
        mockRepo.Setup(r => r.GetByEmailAsync("missing@gmail.com", ct)).ReturnsAsync((User?)null);

        (await emailHandler.Handle(new GetUserByEmailQuery("missing@gmail.com"), ct)).Should().BeNull();
        var byEmail = await emailHandler.Handle(new GetUserByEmailQuery("staff@gmail.com"), ct);
        byEmail.Should().NotBeNull();
        byEmail!.Email.Should().Be("staff@gmail.com");

        // 3. GetUserBasicInfoHandler mapping with various roles
        var basicHandler = new GetUserBasicInfoHandler(mockRepo.Object);
        var admin = User.Create("admin@gmail.com", "pass", "Admin", null, Roles.AdminId);
        var manager = User.Create("manager@gmail.com", "pass", "Manager", null, Roles.ManagerId);
        var other = User.Create("other@gmail.com", "pass", "Other", null, 999);

        mockRepo.Setup(r => r.GetByIdAsync(admin.UserId, ct)).ReturnsAsync(admin);
        mockRepo.Setup(r => r.GetByIdAsync(manager.UserId, ct)).ReturnsAsync(manager);
        mockRepo.Setup(r => r.GetByIdAsync(other.UserId, ct)).ReturnsAsync(other);

        (await basicHandler.Handle(new GetUserBasicInfoQuery(admin.UserId), ct))!.Role.Should().Be(Roles.Admin);
        (await basicHandler.Handle(new GetUserBasicInfoQuery(manager.UserId), ct))!.Role.Should().Be(Roles.Manager);
        (await basicHandler.Handle(new GetUserBasicInfoQuery(other.UserId), ct))!.Role.Should().Be(Roles.User);
    }

    [Fact]
    public async Task GetStaffUsers_HandlerAndValidator_Branches()
    {
        var validator = new GetStaffUsersQueryValidator();
        validator.Validate(new GetStaffUsersQuery(1, 20, null, null)).IsValid.Should().BeTrue();
        validator.Validate(new GetStaffUsersQuery(0, 20, null, null)).IsValid.Should().BeFalse();
        validator.Validate(new GetStaffUsersQuery(1, 51, null, null)).IsValid.Should().BeFalse();
        validator.Validate(new GetStaffUsersQuery(1, 20, new string('A', 101), null)).IsValid.Should().BeFalse();

        // Handler with null gateway -> uses EmptyStaffAssignmentGateway
        var mockRepo = new Mock<IUserRepository>();
        var handler = new GetStaffUsersHandler(mockRepo.Object, staffAssignmentGateway: null);

        var staff1 = User.Create("staff1@gmail.com", "pass", "Staff One", "0901111111", Roles.StaffId);
        mockRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<User> { staff1 });

        var result = await handler.Handle(new GetStaffUsersQuery(1, 10, null, null), CancellationToken.None);
        result.Items.Should().ContainSingle();
        result.Items[0].CurrentAssignment.Should().BeNull();
        result.Items[0].Id.Should().Be(staff1.UserId);
        result.Items[0].Status.Should().Be(staff1.Status);
        result.Items[0].RoleName.Should().Be(Roles.Staff);

        // Exercise EmptyStaffAssignmentGateway.GetActiveAssignmentsForStaffAsync fallback
        var gatewayField = typeof(GetStaffUsersHandler).GetField("_staffAssignmentGateway", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var emptyGateway = (SmartParking.Identity.Application.Common.Interfaces.IStaffAssignmentGrpcGateway)gatewayField.GetValue(handler)!;
        (await emptyGateway.GetActiveAssignmentsForStaffAsync(staff1.UserId, CancellationToken.None)).Should().BeEmpty();

        // Exercise UserProfileResult computed aliases
        var profileDto = new SmartParking.Identity.Application.Features.Users.Queries.GetProfile.UserProfileResult(
            staff1.UserId, staff1.Email, staff1.FullName, staff1.PhoneNumber, Roles.Staff, null);
        profileDto.Id.Should().Be(staff1.UserId);
        profileDto.Role.Should().Be(Roles.Staff);
    }

    [Fact]
    public void LinkVneid_And_CreateUser_Validators_Branches()
    {
        // LinkVneidCommandValidator
        var linkValidator = new LinkVneidCommandValidator();
        linkValidator.Validate(new LinkVneidCommand(Guid.NewGuid(), "code", "verifier", "https://redirect", "nonce")).IsValid.Should().BeTrue();
        linkValidator.Validate(new LinkVneidCommand(Guid.NewGuid(), "", "verifier", "https://redirect", "nonce")).IsValid.Should().BeFalse();
        linkValidator.Validate(new LinkVneidCommand(Guid.NewGuid(), "code", "", "https://redirect", "nonce")).IsValid.Should().BeFalse();
        linkValidator.Validate(new LinkVneidCommand(Guid.NewGuid(), "code", "verifier", "", "nonce")).IsValid.Should().BeFalse();
        linkValidator.Validate(new LinkVneidCommand(Guid.NewGuid(), "code", "verifier", "https://redirect", "")).IsValid.Should().BeFalse();

        // CreateUserCommandValidator
        var createUserValidator = new CreateUserCommandValidator();
        createUserValidator.Validate(new CreateUserCommand("Full Name", "test@gmail.com", "0901234567", "P@ssword1", "manager")).IsValid.Should().BeTrue();

        // Email domain not supported
        createUserValidator.Validate(new CreateUserCommand("Full Name", "test@yahoo.com", "0901234567", "P@ssword1", "manager")).IsValid.Should().BeFalse();

        // Password missing rules
        createUserValidator.Validate(new CreateUserCommand("Full Name", "test@gmail.com", null, "short1!", "manager")).IsValid.Should().BeFalse();
        createUserValidator.Validate(new CreateUserCommand("Full Name", "test@gmail.com", null, "lowercase1!", "manager")).IsValid.Should().BeFalse();
        createUserValidator.Validate(new CreateUserCommand("Full Name", "test@gmail.com", null, "UPPERCASE1!", "manager")).IsValid.Should().BeFalse();
        createUserValidator.Validate(new CreateUserCommand("Full Name", "test@gmail.com", null, "NoDigits!Aa", "manager")).IsValid.Should().BeFalse();
        createUserValidator.Validate(new CreateUserCommand("Full Name", "test@gmail.com", null, "NoSpecial1Aa", "manager")).IsValid.Should().BeFalse();

        // Invalid role
        createUserValidator.Validate(new CreateUserCommand("Full Name", "test@gmail.com", null, "P@ssword1", "superadmin")).IsValid.Should().BeFalse();
    }

    [Fact]
    public void VneidMockController_EnabledAndDisabled_Branches()
    {
        var mockProvider = new Mock<IVneidMockProvider>();
        var mockEnv = new Mock<IWebHostEnvironment>();

        // 1. Disabled (Production or MockDisabled) -> returns NotFound()
        mockEnv.Setup(e => e.EnvironmentName).Returns("Production");
        mockProvider.Setup(p => p.IsMockEnabled).Returns(false);

        var controllerDisabled = new VneidMockController(mockProvider.Object, mockEnv.Object);
        controllerDisabled.Discovery().Should().BeOfType<NotFoundResult>();
        controllerDisabled.Jwks().Should().BeOfType<NotFoundResult>();

        // 2. Enabled (Development + MockEnabled) -> returns OK / Content
        mockEnv.Setup(e => e.EnvironmentName).Returns("Development");
        mockProvider.Setup(p => p.IsMockEnabled).Returns(true);
        mockProvider.Setup(p => p.Discovery()).Returns(new object());
        mockProvider.Setup(p => p.JwksJson()).Returns("{}");

        var controllerEnabled = new VneidMockController(mockProvider.Object, mockEnv.Object);
        controllerEnabled.Discovery().Should().BeOfType<OkObjectResult>();
        controllerEnabled.Jwks().Should().BeOfType<ContentResult>();
    }

    [Fact]
    public async Task ApiControllerBase_And_Middleware_IdentityBranches()
    {
        var mockSender = new Mock<ISender>();
        var controller = new TestIdentityApiController(mockSender.Object);
        var httpContext = new DefaultHttpContext();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

        var controllerNoSender = new TestIdentityApiController();
        var spMock = new Mock<IServiceProvider>();
        spMock.Setup(sp => sp.GetService(typeof(ISender))).Returns(mockSender.Object);
        controllerNoSender.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = spMock.Object } };
        controllerNoSender.TestSender.Should().Be(mockSender.Object);

        // HttpContext and Claims Principal extensions
        var userGuid = Guid.NewGuid();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("sub", userGuid.ToString()),
            new Claim("name", "Jane"),
            new Claim("role", "Manager")
        }, "TestAuth"));

        httpContext.User = principal;
        httpContext.User.GetUserId().Should().Be(userGuid);

        httpContext.Request.Headers["X-Forwarded-For"] = "192.168.1.100, 10.0.0.1";
        httpContext.Request.Headers["User-Agent"] = "Mozilla/5.0";
        httpContext.GetClientIpAddress().Should().NotBe("192.168.1.100");
        httpContext.GetUserAgent().Should().Be("Mozilla/5.0");

        var emptyContext = new DefaultHttpContext();
        emptyContext.GetClientIpAddress().Should().Be("Unknown");
        emptyContext.GetUserAgent().Should().Be("Unknown");

        // Middleware
        var middleware = new ExceptionHandlingMiddleware();
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        RequestDelegate throwingNext = ctx => throw new InvalidOperationException("Test error");
        await middleware.InvokeAsync(context, throwingNext);
        context.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);

        var mockLogger = new Mock<ILogger<ExceptionHandlingMiddleware>>();
        mockLogger.Setup(l => l.IsEnabled(LogLevel.Error)).Returns(true);
        var middlewareWithNext = new ExceptionHandlingMiddleware(throwingNext, mockLogger.Object);
        var context2 = new DefaultHttpContext();
        context2.Response.Body = new MemoryStream();
        await middlewareWithNext.InvokeAsync(context2);
        context2.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
    }

    [Fact]
    public void ErrorExceptionHandler_CoversAllBranches()
    {
        var handler = new ErrorExceptionHandler();

        // 1. ValidationException
        var valEx = new ValidationException(new[] { new ValidationFailure("UserName", "Name required") });
        var (code1, err1) = handler.HandleException(valEx);
        code1.Should().Be(StatusCodes.Status400BadRequest);
        err1.Errors.Should().ContainKey("userName");

        // 2. KeyNotFoundException
        var (code2, err2) = handler.HandleException(new KeyNotFoundException("Item missing"));
        code2.Should().Be(StatusCodes.Status404NotFound);
        err2.Message.Should().Be("Item missing");

        // 3. IAppError with ErrorField and without ErrorField
        var appErrorWithField = new SmartParking.Identity.Application.Common.Exceptions.NotFoundException("Not found", "USER_NOT_FOUND", "UserId");
        var (code3, err3) = handler.HandleException(appErrorWithField);
        code3.Should().Be(StatusCodes.Status404NotFound);
        err3.Errors.Should().ContainKey("userId");

        var appErrorNoField = new ConflictException("Conflict message", "CONFLICT_CODE");
        var (code4, err4) = handler.HandleException(appErrorNoField);
        code4.Should().Be(StatusCodes.Status400BadRequest);
        err4.Errors.Should().BeNull();

        // 4. Generic unhandled exception
        var (code5, err5) = handler.HandleException(new InvalidOperationException("Unexpected error"));
        code5.Should().Be(StatusCodes.Status500InternalServerError);
        err5.Message.Should().Be(CommonMessages.UnexpectedError);

        // 5. ToCamelCase helper branches
        ErrorExceptionHandler.ToCamelCase(null!).Should().BeNull();
        ErrorExceptionHandler.ToCamelCase("").Should().BeEmpty();
        ErrorExceptionHandler.ToCamelCase("userName").Should().Be("userName");
        ErrorExceptionHandler.ToCamelCase("UserName").Should().Be("userName");
    }

    [Fact]
    public void VneidMockController_InteractiveEndpoints_Branches()
    {
        var mockProvider = new Mock<IVneidMockProvider>();
        var mockEnv = new Mock<IWebHostEnvironment>();

        mockEnv.Setup(e => e.EnvironmentName).Returns("Development");
        mockProvider.Setup(p => p.IsMockEnabled).Returns(true);

        mockProvider.Setup(p => p.StartSession(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns("sess-123");
        mockProvider.Setup(p => p.GetDemoCitizens()).Returns(new List<VneidMockCitizen>());

        var controller = new VneidMockController(mockProvider.Object, mockEnv.Object);

        // Authorize success
        var authResult = controller.Authorize("code", "client1", "https://redirect", "state", "nonce", "challenge", "S256");
        authResult.Should().BeOfType<ContentResult>();

        // Authorize throws VneidMockException
        mockProvider.Setup(p => p.StartSession(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .Throws(new VneidMockException("Invalid redirect uri"));

        var authError = controller.Authorize("code", "client1", "invalid", "state", "nonce", "challenge", "S256");
        authError.Should().BeOfType<ContentResult>();

        // Password endpoint (success and VneidMockException)
        mockProvider.Setup(p => p.SubmitPassword("sess-123", "001", "pass")).Returns(new VneidMockOtpSent("123456", "SMS", 60));
        controller.Password(new VneidMockController.PasswordRequest("sess-123", "001", "pass")).Should().BeOfType<OkObjectResult>();

        mockProvider.Setup(p => p.SubmitPassword("sess-123", "bad", "bad")).Throws(new VneidMockException("Citizen not found"));
        controller.Password(new VneidMockController.PasswordRequest("sess-123", "bad", "bad")).Should().BeOfType<BadRequestObjectResult>();

        // Resend
        mockProvider.Setup(p => p.ResendOtp("sess-123", false)).Returns(new VneidMockOtpSent("654321", "SMS", 60));
        controller.Resend(new VneidMockController.ResendRequest("sess-123", false)).Should().BeOfType<OkObjectResult>();

        // Verify
        mockProvider.Setup(p => p.VerifyOtp("sess-123", "123456")).Returns("https://redirect?code=xyz");
        controller.Verify(new VneidMockController.OtpRequest("sess-123", "123456")).Should().BeOfType<OkObjectResult>();

        // Qr
        mockProvider.Setup(p => p.ScanQr("sess-123", 0)).Returns("https://redirect?code=qr");
        controller.Qr(new VneidMockController.QrRequest("sess-123", 0)).Should().BeOfType<OkObjectResult>();

        // Cancel
        mockProvider.Setup(p => p.CancelUrl("sess-123")).Returns("https://redirect?error=access_denied");
        controller.Cancel(new VneidMockController.SessionRequest("sess-123")).Should().BeOfType<OkObjectResult>();

        // Token endpoint
        var formValid = new FormCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = "xyz",
            ["redirect_uri"] = "https://redirect",
            ["client_id"] = "client1",
            ["code_verifier"] = "verifier"
        });

        mockProvider.Setup(p => p.ExchangeCode("authorization_code", "xyz", "https://redirect", "client1", null, "verifier"))
            .Returns("fake.jwt.token");

        controller.Token(formValid).Should().BeOfType<OkObjectResult>();

        mockProvider.Setup(p => p.ExchangeCode(It.IsAny<string>(), "bad", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns((string?)null);

        var formBad = new FormCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues> { ["code"] = "bad" });
        controller.Token(formBad).Should().BeOfType<BadRequestObjectResult>();
    }

    /// <summary>Verifies <see cref="UserSessionService"/> dev fallback and strict Redis-required modes through public <see cref="IUserSessionService"/> methods.</summary>
    [Fact]
    public async Task UserSessionService_CoversDevAndRedisBranches()
    {
        var mockRedis = new Mock<IConnectionMultiplexer>();
        mockRedis.Setup(r => r.IsConnected).Returns(false);

        // 1. Dev fallback mode (allowWhenRedisUnavailable = true)
        var options = Options.Create(new SessionValidationOptions { AllowWhenRedisUnavailable = true });
        IUserSessionService service = new UserSessionService(mockRedis.Object, NullLogger<UserSessionService>.Instance, options);

        var userId = Guid.NewGuid();
        var refreshToken = "rt-dev-123";

        var sessionId = await service.CreateSessionAsync(userId, "127.0.0.1", "Chrome", refreshToken, TimeSpan.FromHours(1), TimeSpan.FromDays(7));
        sessionId.Should().NotBeEmpty();

        var isValid = await service.ValidateSessionAsync(userId, sessionId);
        isValid.Should().BeTrue();
        (await service.ValidateSessionAsync(userId, Guid.NewGuid())).Should().BeFalse();

        var resolvedUserId = await service.GetUserIdByRefreshTokenAsync(refreshToken);
        resolvedUserId.Should().Be(userId);
        (await service.GetUserIdByRefreshTokenAsync("wrong-rt")).Should().BeNull();

        // Creating a new session replaces the previous session and invalidates the old refresh token
        var secondRefreshToken = "rt-dev-456";
        var secondSessionId = await service.CreateSessionAsync(userId, "127.0.0.1", "Edge", secondRefreshToken, TimeSpan.FromHours(1), TimeSpan.FromDays(7));
        (await service.ValidateSessionAsync(userId, sessionId)).Should().BeFalse();
        (await service.ValidateSessionAsync(userId, secondSessionId)).Should().BeTrue();
        (await service.GetUserIdByRefreshTokenAsync(refreshToken)).Should().BeNull();
        (await service.GetUserIdByRefreshTokenAsync(secondRefreshToken)).Should().Be(userId);

        await service.RevokeSessionAsync(userId);
        (await service.ValidateSessionAsync(userId, secondSessionId)).Should().BeFalse();
        (await service.GetUserIdByRefreshTokenAsync(secondRefreshToken)).Should().BeNull();

        // 2. Redis disconnected and allowWhenRedisUnavailable = false throws ServiceUnavailableException
        var optionsStrict = Options.Create(new SessionValidationOptions { AllowWhenRedisUnavailable = false });
        IUserSessionService strictService = new UserSessionService(mockRedis.Object, NullLogger<UserSessionService>.Instance, optionsStrict);

        await Assert.ThrowsAsync<ServiceUnavailableException>(() =>
            strictService.CreateSessionAsync(userId, "127.0.0.1", "Chrome", "rt-1", TimeSpan.FromHours(1), TimeSpan.FromDays(7)));

        (await strictService.ValidateSessionAsync(userId, Guid.NewGuid())).Should().BeFalse();
        (await strictService.GetUserIdByRefreshTokenAsync("missing")).Should().BeNull();
    }

    [Fact]
    public void ErrorExceptionHandler_DbUpdateException_CoversBranches()
    {
        var handler = new ErrorExceptionHandler();
        var dbEx = new Microsoft.EntityFrameworkCore.DbUpdateException("DB error");
        var (code, err) = handler.HandleException(dbEx);
        code.Should().Be(StatusCodes.Status400BadRequest);
        err.ErrorCode.Should().Be(SmartParking.Identity.Application.Common.Constants.ErrorCodes.Conflict);

        var dbConcEx = new Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException("Concurrency conflict");
        var (concCode, _) = handler.HandleException(dbConcEx);
        concCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public void VneidMockController_WhenDisabled_AllReturnNotFound()
    {
        var mockProvider = new Mock<IVneidMockProvider>();
        var mockEnv = new Mock<IWebHostEnvironment>();
        mockEnv.Setup(e => e.EnvironmentName).Returns("Production");
        mockProvider.Setup(p => p.IsMockEnabled).Returns(true);

        var controller = new VneidMockController(mockProvider.Object, mockEnv.Object);

        controller.Discovery().Should().BeOfType<NotFoundResult>();
        controller.Jwks().Should().BeOfType<NotFoundResult>();
        controller.Authorize("code", "client", "uri", "state", "nonce", "challenge", "S256").Should().BeOfType<NotFoundResult>();
        controller.Password(new VneidMockController.PasswordRequest("sess", "001", "pass")).Should().BeOfType<NotFoundResult>();
        controller.Resend(new VneidMockController.ResendRequest("sess", false)).Should().BeOfType<NotFoundResult>();
        controller.Verify(new VneidMockController.OtpRequest("sess", "123456")).Should().BeOfType<NotFoundResult>();
        controller.Qr(new VneidMockController.QrRequest("sess", 0)).Should().BeOfType<NotFoundResult>();
        controller.Cancel(new VneidMockController.SessionRequest("sess")).Should().BeOfType<NotFoundResult>();
        controller.Token(new FormCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>())).Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public void VneidMockController_DiscoveryAndJwks_Enabled()
    {
        var mockProvider = new Mock<IVneidMockProvider>();
        var mockEnv = new Mock<IWebHostEnvironment>();
        mockEnv.Setup(e => e.EnvironmentName).Returns("Development");
        mockProvider.Setup(p => p.IsMockEnabled).Returns(true);
        mockProvider.Setup(p => p.Discovery()).Returns(new { issuer = "test" });
        mockProvider.Setup(p => p.JwksJson()).Returns("{\"keys\":[]}");

        var controller = new VneidMockController(mockProvider.Object, mockEnv.Object);
        controller.Discovery().Should().BeOfType<OkObjectResult>();
        controller.Jwks().Should().BeOfType<ContentResult>();
    }

    [Fact]
    public async Task UpdateUserRoleHandler_AllBranches_Covered()
    {
        var mockUserRepo = new Mock<IUserRepository>();
        var mockRoleRepo = new Mock<IRoleRepository>();
        var mockSessionService = new Mock<IUserSessionService>();

        var handlerWithSession = new SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole.UpdateUserRoleHandler(
            mockUserRepo.Object, mockRoleRepo.Object, mockSessionService.Object);

        var adminId = Guid.NewGuid();
        var targetUser = User.Create("target@parking.com", "password_hash", "Target User", null, Roles.UserId);

        // 1. User not found by Guid and not found by Email
        mockUserRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((User?)null);
        mockUserRepo.Setup(r => r.GetByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((User?)null);

        await Assert.ThrowsAsync<SmartParking.Identity.Application.Common.Exceptions.NotFoundException>(() =>
            handlerWithSession.Handle(new SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole.UpdateUserRoleCommand(
                adminId.ToString(), "manager", null), CancellationToken.None));

        // 2. Self demotion safeguard
        mockUserRepo.Setup(r => r.GetByIdAsync(adminId, It.IsAny<CancellationToken>())).ReturnsAsync(targetUser);
        var selfUser = User.Create("admin@parking.com", "hash", "Admin Self", null, Roles.AdminId);
        mockUserRepo.Setup(r => r.GetByIdAsync(selfUser.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(selfUser);

        await Assert.ThrowsAsync<SmartParking.Identity.Application.Common.Exceptions.ForbiddenException>(() =>
            handlerWithSession.Handle(new SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole.UpdateUserRoleCommand(
                selfUser.UserId.ToString(), "staff", selfUser.UserId), CancellationToken.None));

        // 3. User found by email (non-guid userId input)
        mockUserRepo.Setup(r => r.GetByEmailAsync("user@test.com", It.IsAny<CancellationToken>())).ReturnsAsync(targetUser);
        // Role not found
        mockRoleRepo.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync((RoleEntity?)null);

        await Assert.ThrowsAsync<SmartParking.Identity.Application.Common.Exceptions.NotFoundException>(() =>
            handlerWithSession.Handle(new SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole.UpdateUserRoleCommand(
                "user@test.com", "manager", null), CancellationToken.None));

        // 4. Successful updates across different roles
        mockUserRepo.Setup(r => r.GetByIdAsync(targetUser.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(targetUser);
        var managerRole = RoleEntity.Create("Manager", "Manager role");
        mockRoleRepo.Setup(r => r.GetByIdAsync(Roles.ManagerId, It.IsAny<CancellationToken>())).ReturnsAsync(managerRole);
        var result1 = await handlerWithSession.Handle(new SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole.UpdateUserRoleCommand(
            targetUser.UserId.ToString(), "manager", null), CancellationToken.None);
        result1.Role.Should().Be("manager");
        mockSessionService.Verify(s => s.RevokeSessionAsync(targetUser.UserId, It.IsAny<CancellationToken>()), Times.Once);

        // Without session service
        var handlerNoSession = new SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole.UpdateUserRoleHandler(
            mockUserRepo.Object, mockRoleRepo.Object, null);
        var staffRole = RoleEntity.Create("Staff", "Staff role");
        mockRoleRepo.Setup(r => r.GetByIdAsync(Roles.StaffId, It.IsAny<CancellationToken>())).ReturnsAsync(staffRole);
        var result2 = await handlerNoSession.Handle(new SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole.UpdateUserRoleCommand(
            targetUser.UserId.ToString(), "staff", null), CancellationToken.None);
        result2.Role.Should().Be("staff");

        // Role default / other
        var userRole = RoleEntity.Create("User", "User role");
        mockRoleRepo.Setup(r => r.GetByIdAsync(Roles.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(userRole);
        var result3 = await handlerNoSession.Handle(new SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole.UpdateUserRoleCommand(
            targetUser.UserId.ToString(), "unknown", null), CancellationToken.None);
        result3.Role.Should().Be("user");

        // Promote target user to admin (covers ResolveRoleId "admin" branch)
        var adminRole = RoleEntity.Create("Admin", "Admin role");
        mockRoleRepo.Setup(r => r.GetByIdAsync(Roles.AdminId, It.IsAny<CancellationToken>())).ReturnsAsync(adminRole);
        var result4 = await handlerNoSession.Handle(new SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole.UpdateUserRoleCommand(
            targetUser.UserId.ToString(), "admin", Guid.NewGuid()), CancellationToken.None);
        result4.Role.Should().Be("admin");
    }

    [Fact]
    public async Task VneidLoginHandler_BranchScenarios_Covered()
    {
        var mockClient = new Mock<IVneidClient>();
        var mockPending = new Mock<IVneidPendingStore>();
        var mockUserRepo = new Mock<IUserRepository>();
        var mockTokenIssuer = new Mock<IAuthTokenIssuer>();
        var mockEmailService = new Mock<IEmailService>();
        var mockSessionService = new Mock<IUserSessionService>();

        var handler = new SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin.VneidLoginHandler(
            mockClient.Object, mockPending.Object, mockUserRepo.Object, mockTokenIssuer.Object,
            mockEmailService.Object, mockSessionService.Object, TimeProvider.System,
            new Mock<SmartParking.Identity.Application.Common.Interfaces.IVehicleSyncGateway>().Object);

        // 1. Ticket not found in pending store
        mockPending.Setup(p => p.GetAsync("expired-ticket", It.IsAny<CancellationToken>())).ReturnsAsync((VneidPendingLogin?)null);
        await Assert.ThrowsAsync<SmartParking.Identity.Application.Common.Exceptions.BusinessRuleException>(() =>
            handler.Handle(new SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin.VneidLoginCommand(
                null, null, null, null, "expired-ticket", "test@gmail.com", null), CancellationToken.None));

        // 2. Ticket found, EmailCode is null -> sends code and returns ticket
        var pendingLogin = new VneidPendingLogin(
            new VneidUserInfo("sub-1", "Citizen One", null, null, null));
        mockPending.Setup(p => p.GetAsync("ticket-1", It.IsAny<CancellationToken>())).ReturnsAsync(pendingLogin);
        mockPending.Setup(p => p.TryStartCooldownAsync("ticket-1", It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        mockPending.Setup(p => p.IncrementAsync("ticket-1", It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var resultSendCode = await handler.Handle(new SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin.VneidLoginCommand(
            null, null, null, null, "ticket-1", "test@gmail.com", null), CancellationToken.None);
        resultSendCode.EmailCodeSent.Should().BeTrue();
        resultSendCode.EmailTicket.Should().Be("ticket-1");

        // 3. User already exists via VNeID code exchange but status is inactive
        mockClient.Setup(c => c.ExchangeCodeAsync("code1", "verifier1", "uri1", "nonce1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VneidUserInfo("sub-inactive", "Inactive User", null, null, null));
        var inactiveUser = User.Create("inactive@gmail.com", "hash", "Inactive User", null, Roles.UserId);
        inactiveUser.Deactivate();
        mockUserRepo.Setup(r => r.GetByVneidSubjectAsync("sub-inactive", It.IsAny<CancellationToken>())).ReturnsAsync(inactiveUser);

        await Assert.ThrowsAsync<SmartParking.Identity.Application.Common.Exceptions.ForbiddenException>(() =>
            handler.Handle(new SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin.VneidLoginCommand(
                "code1", "verifier1", "uri1", "nonce1", null, null, null), CancellationToken.None));

        // 4. User does not exist via VNeID code exchange -> creates pending ticket
        mockClient.Setup(c => c.ExchangeCodeAsync("code2", "verifier2", "uri2", "nonce2", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VneidUserInfo("sub-new", "New Citizen", null, null, null));
        mockUserRepo.Setup(r => r.GetByVneidSubjectAsync("sub-new", It.IsAny<CancellationToken>())).ReturnsAsync((User?)null);
        mockPending.Setup(p => p.CreateAsync(It.IsAny<VneidUserInfo>(), It.IsAny<CancellationToken>())).ReturnsAsync("new-ticket-456");

        var resultNew = await handler.Handle(new SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin.VneidLoginCommand(
            "code2", "verifier2", "uri2", "nonce2", null, null, null), CancellationToken.None);
        resultNew.EmailTicket.Should().Be("new-ticket-456");
    }

    [Fact]
    public void IdentityCommandValidators_VariousInvalidBranches_Covered()
    {
        // 1. VerifyResetCodeCommandValidator
        var v1 = new SmartParking.Identity.Application.Features.Auth.Commands.VerifyResetCode.VerifyResetCodeCommandValidator();
        v1.Validate(new SmartParking.Identity.Application.Features.Auth.Commands.VerifyResetCode.VerifyResetCodeCommand("", "")).IsValid.Should().BeFalse();
        v1.Validate(new SmartParking.Identity.Application.Features.Auth.Commands.VerifyResetCode.VerifyResetCodeCommand("invalid-email", "12345")).IsValid.Should().BeFalse();
        v1.Validate(new SmartParking.Identity.Application.Features.Auth.Commands.VerifyResetCode.VerifyResetCodeCommand("valid@gmail.com", "123456")).IsValid.Should().BeTrue();

        // 2. ResetPasswordCommandValidator
        var v2 = new SmartParking.Identity.Application.Features.Auth.Commands.ResetPassword.ResetPasswordCommandValidator();
        v2.Validate(new SmartParking.Identity.Application.Features.Auth.Commands.ResetPassword.ResetPasswordCommand("", "", "", "")).IsValid.Should().BeFalse();
        v2.Validate(new SmartParking.Identity.Application.Features.Auth.Commands.ResetPassword.ResetPasswordCommand("invalid-email", "12345", "short", "short")).IsValid.Should().BeFalse();
        v2.Validate(new SmartParking.Identity.Application.Features.Auth.Commands.ResetPassword.ResetPasswordCommand("valid@gmail.com", "123456", "Password@123", "Password@123")).IsValid.Should().BeTrue();

        // 3. RegisterUserCommandValidator
        var v3 = new SmartParking.Identity.Application.Features.Auth.Commands.Register.RegisterUserCommandValidator();
        v3.Validate(new SmartParking.Identity.Application.Features.Auth.Commands.Register.RegisterUserCommand("", "", "", "")).IsValid.Should().BeFalse();
        v3.Validate(new SmartParking.Identity.Application.Features.Auth.Commands.Register.RegisterUserCommand("invalid", "short", "pass", "mismatch")).IsValid.Should().BeFalse();
        v3.Validate(new SmartParking.Identity.Application.Features.Auth.Commands.Register.RegisterUserCommand("user@gmail.com", "Nguyen Van A", "Password@123", "Password@123")).IsValid.Should().BeTrue();

        // 4. LoginCommandValidator
        var v4 = new SmartParking.Identity.Application.Features.Auth.Commands.Login.LoginCommandValidator();
        v4.Validate(new SmartParking.Identity.Application.Features.Auth.Commands.Login.LoginCommand("", "")).IsValid.Should().BeFalse();
        v4.Validate(new SmartParking.Identity.Application.Features.Auth.Commands.Login.LoginCommand("invalid-email", "pass")).IsValid.Should().BeFalse();
        v4.Validate(new SmartParking.Identity.Application.Features.Auth.Commands.Login.LoginCommand("user@gmail.com", "validpass")).IsValid.Should().BeTrue();

        // 5. ForgotPasswordCommandValidator
        var v5 = new SmartParking.Identity.Application.Features.Auth.Commands.ForgotPassword.ForgotPasswordCommandValidator();
        v5.Validate(new SmartParking.Identity.Application.Features.Auth.Commands.ForgotPassword.ForgotPasswordCommand("")).IsValid.Should().BeFalse();
        v5.Validate(new SmartParking.Identity.Application.Features.Auth.Commands.ForgotPassword.ForgotPasswordCommand("invalid-email")).IsValid.Should().BeFalse();
        v5.Validate(new SmartParking.Identity.Application.Features.Auth.Commands.ForgotPassword.ForgotPasswordCommand("user@gmail.com")).IsValid.Should().BeTrue();

        // 6. GetPagedUsersQueryValidator
        var v6 = new SmartParking.Identity.Application.Features.AdminUsers.Queries.GetPagedUsers.GetPagedUsersQueryValidator();
        v6.Validate(new SmartParking.Identity.Application.Features.AdminUsers.Queries.GetPagedUsers.GetPagedUsersQuery(0, 0, null, null, null)).IsValid.Should().BeFalse();
        v6.Validate(new SmartParking.Identity.Application.Features.AdminUsers.Queries.GetPagedUsers.GetPagedUsersQuery(1, 10, null, null, null)).IsValid.Should().BeTrue();
    }

    [Fact]
    public void JwtProvider_BranchScenarios_Covered()
    {
        var options = Options.Create(new SmartParking.Identity.Infrastructure.Authentication.JwtSettings
        {
            Secret = "super-secret-key-that-is-at-least-32-bytes-long!",
            Issuer = "test-issuer",
            Audience = "test-audience",
            ExpiryMinutes = 60,
            RefreshTokenExpiryDays = 7
        });

        var provider = new SmartParking.Identity.Infrastructure.Authentication.JwtProvider(options);
        provider.AccessTokenLifetime.Should().Be(TimeSpan.FromMinutes(60));
        provider.RefreshTokenLifetime.Should().Be(TimeSpan.FromDays(7));

        // 1. With null FullName, empty role, null sessionId
        var userMinimal = User.Create("min@parking.com", "hash", "", null, Roles.UserId);
        typeof(User).GetProperty("FullName")!.SetValue(userMinimal, null);
        var token1 = provider.Generate(userMinimal, "", null);
        token1.Should().NotBeNullOrWhiteSpace();

        // 2. With FullName, valid role, valid sessionId
        var userFull = User.Create("full@parking.com", "hash", "Full Name", "0901234567", Roles.AdminId);
        var token2 = provider.Generate(userFull, "Admin", Guid.NewGuid());
        token2.Should().NotBeNullOrWhiteSpace();

        // 3. Refresh token
        var refreshToken = provider.GenerateRefreshToken();
        refreshToken.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task EmailService_PlaceholderAndCatchBranches_Covered()
    {
        // 1. Placeholder credentials branch
        var placeholderOptions = Options.Create(new SmartParking.Identity.Infrastructure.Mail.MailSettings
        {
            SenderEmail = "your-gmail@gmail.com",
            Password = "your-gmail-password",
            SmtpServer = "smtp.gmail.com",
            Port = 587
        });

        var servicePlaceholder = new SmartParking.Identity.Infrastructure.Mail.EmailService(placeholderOptions, NullLogger<SmartParking.Identity.Infrastructure.Mail.EmailService>.Instance);
        await servicePlaceholder.SendVerificationEmailAsync("target@parking.com", "Target", "123456");
        await servicePlaceholder.SendPasswordResetEmailAsync("target@parking.com", "Target", "654321");

        // 2. Non-placeholder credentials with invalid SMTP server (hits connect exception, catches and logs)
        var realOptions = Options.Create(new SmartParking.Identity.Infrastructure.Mail.MailSettings
        {
            SenderEmail = "noreply@smartparking.com",
            SenderName = "Smart Parking",
            Password = "actualpassword123",
            SmtpServer = "127.0.0.1",
            Port = 9999
        });

        var serviceReal = new SmartParking.Identity.Infrastructure.Mail.EmailService(realOptions, NullLogger<SmartParking.Identity.Infrastructure.Mail.EmailService>.Instance);
        await serviceReal.SendVerificationEmailAsync("target@parking.com", "Target", "123456");
    }

    [Fact]
    public async Task VneidOidcClient_DisabledSettings_ThrowsServiceUnavailable()
    {
        var settings = Options.Create(new SmartParking.Identity.Infrastructure.Authentication.VneidSettings
        {
            Authority = "",
            ClientId = ""
        });

        var client = new SmartParking.Identity.Infrastructure.Authentication.VneidOidcClient(
            new HttpClient(), settings, NullLogger<SmartParking.Identity.Infrastructure.Authentication.VneidOidcClient>.Instance);

        await Assert.ThrowsAsync<SmartParking.Identity.Application.Common.Exceptions.ServiceUnavailableException>(() =>
            client.ExchangeCodeAsync("code", "verifier", "uri", "nonce"));
    }

    [Fact]
    public void VneidMockProvider_AllBranches_TestedDirectly()
    {
        var settings = Options.Create(new SmartParking.Identity.Infrastructure.Authentication.VneidSettings
        {
            Mode = "Mock",
            Authority = "http://vneid.test/api/auth/vneid/mock",
            ClientId = "client-app",
            ClientSecret = "secret-123",
            RedirectUris = ["https://app.test/callback"]
        });

        var provider = new SmartParking.Identity.Infrastructure.Authentication.VneidMockProvider(settings, TimeProvider.System);

        // 1. StartSession invalid branches
        Assert.Throws<VneidMockException>(() =>
            provider.StartSession("client-app", "https://app.test/callback", "s", "n", "ch", "S256", "token")); // wrong responseType

        Assert.Throws<VneidMockException>(() =>
            provider.StartSession("wrong-client", "https://app.test/callback", "s", "n", "ch", "S256", "code")); // wrong clientId

        Assert.Throws<VneidMockException>(() =>
            provider.StartSession("client-app", "https://unknown.com", "s", "n", "ch", "S256", "code")); // wrong redirectUri

        Assert.Throws<VneidMockException>(() =>
            provider.StartSession("client-app", "https://app.test/callback", "s", "", "ch", "S256", "code")); // empty nonce

        Assert.Throws<VneidMockException>(() =>
            provider.StartSession("client-app", "https://app.test/callback", "s", "n", "ch", "plain", "code")); // wrong method

        Assert.Throws<VneidMockException>(() =>
            provider.StartSession("client-app", "https://app.test/callback", "s", "n", "", "S256", "code")); // empty challenge

        // 2. Start valid session
        var verifier = Microsoft.IdentityModel.Tokens.Base64UrlEncoder.Encode(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        var challenge = Microsoft.IdentityModel.Tokens.Base64UrlEncoder.Encode(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(verifier)));
        var sessId = provider.StartSession("client-app", "https://app.test/callback", "state1", "nonce1", challenge, "S256", "code");

        // ResendOtp before login -> throws
        Assert.Throws<VneidMockException>(() =>
            provider.ResendOtp(sessId, true));

        // VerifyOtp before login -> throws
        Assert.Throws<VneidMockException>(() =>
            provider.VerifyOtp(sessId, "123456"));

        // Submit wrong password -> throws
        Assert.Throws<VneidMockException>(() =>
            provider.SubmitPassword(sessId, "001099012345", "WrongPassword"));

        // Submit correct password
        var sentOtp = provider.SubmitPassword(sessId, "001099012345", "Vneid@123");
        sentOtp.Otp.Should().HaveLength(6);

        // Resend throttled
        Assert.Throws<VneidMockException>(() =>
            provider.ResendOtp(sessId, false));

        // Resend SMS (allowed)
        var smsOtp = provider.ResendOtp(sessId, true);
        smsOtp.Channel.Should().Be("sms");

        // Verify wrong code 1 time
        Assert.Throws<VneidMockException>(() =>
            provider.VerifyOtp(sessId, "000000"));

        // Verify correct code -> returns callback URL
        var callbackUrl = provider.VerifyOtp(sessId, smsOtp.Otp);
        callbackUrl.Should().Contain("code=");
        var code = callbackUrl.Split("code=")[1].Split("&")[0];

        // 3. ExchangeCode invalid branches
        string NewCode()
        {
            var s = provider.StartSession("client-app", "https://app.test/callback", "s", "n", challenge, "S256", "code");
            return provider.ScanQr(s, 0).Split("code=")[1].Split("&")[0];
        }

        provider.ExchangeCode("wrong_grant", NewCode(), "https://app.test/callback", "client-app", "secret-123", verifier).Should().BeNull();
        provider.ExchangeCode("authorization_code", "unknown_code", "https://app.test/callback", "client-app", "secret-123", verifier).Should().BeNull();
        provider.ExchangeCode("authorization_code", NewCode(), "https://wrong.test", "client-app", "secret-123", verifier).Should().BeNull();
        provider.ExchangeCode("authorization_code", NewCode(), "https://app.test/callback", "wrong-client", "secret-123", verifier).Should().BeNull();
        provider.ExchangeCode("authorization_code", NewCode(), "https://app.test/callback", "client-app", "wrong-secret", verifier).Should().BeNull();
        provider.ExchangeCode("authorization_code", NewCode(), "https://app.test/callback", "client-app", "secret-123", "wrong-verifier").Should().BeNull();

        // Valid exchange
        var validCode = NewCode();
        var token = provider.ExchangeCode("authorization_code", validCode, "https://app.test/callback", "client-app", "secret-123", verifier);
        token.Should().NotBeNullOrWhiteSpace();

        // 4. ScanQr branches
        var qrSess = provider.StartSession("client-app", "https://app.test/callback", "s2", "n2", challenge, "S256", "code");
        Assert.Throws<VneidMockException>(() =>
            provider.ScanQr(qrSess, -1));
        Assert.Throws<VneidMockException>(() =>
            provider.ScanQr(qrSess, 999));

        var qrUrl = provider.ScanQr(qrSess, 0);
        qrUrl.Should().Contain("code=");

        // 5. CancelUrl
        var cancelSess = provider.StartSession("client-app", "https://app.test/callback", "s3", "n3", challenge, "S256", "code");
        var cancelUrl = provider.CancelUrl(cancelSess);
        cancelUrl.Should().Contain("error=access_denied");
    }

    [Fact]
    public async Task SupabaseStorageService_AllBranches_Tested()
    {
        var settingsMissing = Options.Create(new SmartParking.Identity.Infrastructure.Storage.SupabaseStorageSettings
        {
            Url = "",
            ServiceRoleKey = ""
        });
        var serviceMissing = new SmartParking.Identity.Infrastructure.Storage.SupabaseStorageService(
            new HttpClient(), settingsMissing, NullLogger<SmartParking.Identity.Infrastructure.Storage.SupabaseStorageService>.Instance);

        // Upload when missing settings -> throws
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            serviceMissing.UploadFileAsync([1, 2, 3], "test.jpg"));

        // DeleteFileByUrlAsync missing settings -> returns false
        var delResult1 = await serviceMissing.DeleteFileByUrlAsync("https://fake.url/bucket/test.jpg");
        delResult1.Should().BeFalse();

        // Test with mock HTTP handler
        var fakeHandler = new FakeStorageHttpHandler();
        var client = new HttpClient(fakeHandler);
        var settingsValid = Options.Create(new SmartParking.Identity.Infrastructure.Storage.SupabaseStorageSettings
        {
            Url = "https://supabase.test/",
            ServiceRoleKey = "key-123",
            StorageBucket = "avatars"
        });
        var serviceValid = new SmartParking.Identity.Infrastructure.Storage.SupabaseStorageService(
            client, settingsValid, NullLogger<SmartParking.Identity.Infrastructure.Storage.SupabaseStorageService>.Instance);

        // Upload success
        fakeHandler.ResponseCode = System.Net.HttpStatusCode.OK;
        fakeHandler.ResponseBody = "{}";
        var uploadedUrl = await serviceValid.UploadFileAsync([1, 2, 3], "/avatar.jpg");
        uploadedUrl.Should().Contain("avatar.jpg");

        // Upload failure -> throws
        fakeHandler.ResponseCode = System.Net.HttpStatusCode.BadRequest;
        fakeHandler.ResponseBody = "Invalid image";
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            serviceValid.UploadFileAsync([1, 2, 3], "avatar.jpg"));

        // DeleteFileByUrlAsync invalid url without bucket -> returns false
        var delNoBucket = await serviceValid.DeleteFileByUrlAsync("https://other.com/file.jpg");
        delNoBucket.Should().BeFalse();

        // DeleteFileByUrlAsync success
        fakeHandler.ResponseCode = System.Net.HttpStatusCode.OK;
        var delOk = await serviceValid.DeleteFileByUrlAsync("https://supabase.test/storage/v1/object/public/avatars/avatar.jpg");
        delOk.Should().BeTrue();

        // DeleteFileByUrlAsync failure
        fakeHandler.ResponseCode = System.Net.HttpStatusCode.InternalServerError;
        var delFail = await serviceValid.DeleteFileByUrlAsync("https://supabase.test/storage/v1/object/public/avatars/avatar.jpg");
        delFail.Should().BeFalse();

        // NormalizeBaseUrl non-URI branch & ExtractFilePathFromUrl / IsSafeRelativePath edge branches
        SmartParking.Identity.Infrastructure.Storage.SupabaseStorageService.NormalizeBaseUrl("relative-path/").Should().Be("relative-path");
        SmartParking.Identity.Infrastructure.Storage.SupabaseStorageService.ExtractFilePathFromUrl("not-a-uri", "avatars", "https://supabase.test").Should().BeNull();
        SmartParking.Identity.Infrastructure.Storage.SupabaseStorageService.ExtractFilePathFromUrl("https://supabase.test/storage/v1/object/public/avatars/a.jpg", "avatars", "not-a-uri").Should().BeNull();
        SmartParking.Identity.Infrastructure.Storage.SupabaseStorageService.ExtractFilePathFromUrl("https://supabase.test/storage/v1/object/public/avatars/%20", "avatars", "https://supabase.test").Should().BeNull();
        SmartParking.Identity.Infrastructure.Storage.SupabaseStorageService.ExtractFilePathFromUrl("https://supabase.test/storage/v1/object/public/avatars//a.jpg", "avatars", "https://supabase.test").Should().BeNull();
        SmartParking.Identity.Infrastructure.Storage.SupabaseStorageService.ExtractFilePathFromUrl("https://supabase.test/storage/v1/object/public/avatars/a%5Cb.jpg", "avatars", "https://supabase.test").Should().BeNull();
        SmartParking.Identity.Infrastructure.Storage.SupabaseStorageService.ExtractFilePathFromUrl("https://supabase.test/storage/v1/object/public/avatars/../a.jpg", "avatars", "https://supabase.test").Should().BeNull();
    }

    [Fact]
    public void CreateUserCommandValidator_AllValidationBranches_Covered()
    {
        var validator = new CreateUserCommandValidator();

        // 1. Empty/whitespace fields
        validator.Validate(new CreateUserCommand("", "", null, "", "", false)).IsValid.Should().BeFalse();

        // 2. Invalid email format & unsupported domain
        validator.Validate(new CreateUserCommand("Test User", "invalid-email", null, "Password@123", "manager", true)).IsValid.Should().BeFalse();
        validator.Validate(new CreateUserCommand("Test User", "user@yahoo.com", null, "Password@123", "manager", true)).IsValid.Should().BeFalse();

        // 3. Password rules
        validator.Validate(new CreateUserCommand("Test User", "user@gmail.com", null, "short", "manager", true)).IsValid.Should().BeFalse();
        validator.Validate(new CreateUserCommand("Test User", "user@gmail.com", null, "nouppercase@123", "manager", true)).IsValid.Should().BeFalse();
        validator.Validate(new CreateUserCommand("Test User", "user@gmail.com", null, "NOLOWERCASE@123", "manager", true)).IsValid.Should().BeFalse();
        validator.Validate(new CreateUserCommand("Test User", "user@gmail.com", null, "NoDigits!@#$", "manager", true)).IsValid.Should().BeFalse();
        validator.Validate(new CreateUserCommand("Test User", "user@gmail.com", null, "NoSpecialChar123", "manager", true)).IsValid.Should().BeFalse();

        // 4. Role rules
        validator.Validate(new CreateUserCommand("Test User", "user@gmail.com", null, "Password@123", "superadmin", true)).IsValid.Should().BeFalse();

        // 5. Valid command
        validator.Validate(new CreateUserCommand("Test User", "user@gmail.com", "0901234567", "Password@123", "staff", true)).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task VneidLoginHandler_VerifyEmailCode_And_SignUpBranches_Covered()
    {
        var mockClient = new Mock<IVneidClient>();
        var mockPending = new Mock<IVneidPendingStore>();
        var mockUserRepo = new Mock<IUserRepository>();
        var mockTokenIssuer = new Mock<IAuthTokenIssuer>();
        var mockEmailService = new Mock<IEmailService>();
        var mockSessionService = new Mock<IUserSessionService>();

        var handler = new SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin.VneidLoginHandler(
            mockClient.Object, mockPending.Object, mockUserRepo.Object, mockTokenIssuer.Object,
            mockEmailService.Object, mockSessionService.Object, TimeProvider.System,
            new Mock<SmartParking.Identity.Application.Common.Interfaces.IVehicleSyncGateway>().Object);

        var userInfo = new VneidUserInfo("sub-verified", "Verified Citizen", "0901112233", null, "1990-01-01");
        var pending = new VneidPendingLogin(
            userInfo,
            "user@gmail.com",
            "123456",
            DateTimeOffset.UtcNow.AddMinutes(5),
            DateTimeOffset.UtcNow);

        mockPending.Setup(p => p.GetAsync("ticket-valid", It.IsAny<CancellationToken>())).ReturnsAsync(pending);

        // 1. Attempts exceed MaxEmailCodeAttempts -> TooManyRequestsException
        mockPending.Setup(p => p.IncrementAsync("ticket-valid", "attempts", It.IsAny<CancellationToken>())).ReturnsAsync(6);
        await Assert.ThrowsAsync<SmartParking.Identity.Application.Common.Exceptions.TooManyRequestsException>(() =>
            handler.Handle(new SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin.VneidLoginCommand(
                null, null, null, null, "ticket-valid", "user@gmail.com", "123456"), CancellationToken.None));

        // 2. Wrong code on last attempt (5) -> TooManyRequestsException
        mockPending.Setup(p => p.IncrementAsync("ticket-valid", "attempts", It.IsAny<CancellationToken>())).ReturnsAsync(5);
        await Assert.ThrowsAsync<SmartParking.Identity.Application.Common.Exceptions.TooManyRequestsException>(() =>
            handler.Handle(new SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin.VneidLoginCommand(
                null, null, null, null, "ticket-valid", "user@gmail.com", "999999"), CancellationToken.None));

        // 3. Wrong code on attempt 1 -> BusinessRuleException
        mockPending.Setup(p => p.IncrementAsync("ticket-valid", "attempts", It.IsAny<CancellationToken>())).ReturnsAsync(1);
        await Assert.ThrowsAsync<SmartParking.Identity.Application.Common.Exceptions.BusinessRuleException>(() =>
            handler.Handle(new SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin.VneidLoginCommand(
                null, null, null, null, "ticket-valid", "user@gmail.com", "999999"), CancellationToken.None));

        // 4. Correct code & existing user by VneidSubject
        var existingUser = User.Create("user@gmail.com", "hash", "Verified Citizen", null, Roles.UserId);
        mockUserRepo.Setup(r => r.GetByVneidSubjectAsync("sub-verified", It.IsAny<CancellationToken>())).ReturnsAsync(existingUser);
        var dummyUserDto = new SmartParking.Identity.Application.Features.Auth.Commands.Login.UserDto(Guid.NewGuid(), "user@gmail.com", "Verified Citizen", "User", null);
        var dummyLogin = new SmartParking.Identity.Application.Features.Auth.Commands.Login.LoginResult("tok", "ref", "Bearer", 3600, dummyUserDto);
        mockTokenIssuer.Setup(t => t.IssueAsync(It.IsAny<User>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(dummyLogin);

        var res = await handler.Handle(new SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin.VneidLoginCommand(
            null, null, null, null, "ticket-valid", "user@gmail.com", "123456"), CancellationToken.None);
        res.Login.Should().NotBeNull();

        // 5. Correct code & new user created (with null phone number to cover Phone(info) null branch)
        mockUserRepo.Setup(r => r.GetByVneidSubjectAsync("sub-verified", It.IsAny<CancellationToken>())).ReturnsAsync((User?)null);
        mockUserRepo.Setup(r => r.GetByEmailAsync("user@gmail.com", It.IsAny<CancellationToken>())).ReturnsAsync((User?)null);

        var resNewUser = await handler.Handle(new SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin.VneidLoginCommand(
            null, null, null, null, "ticket-valid", "user@gmail.com", "123456"), CancellationToken.None);
        resNewUser.Login.Should().NotBeNull();

        var pendingNoPhone = new VneidPendingLogin(
            new VneidUserInfo("sub-nophone", "No Phone Citizen", null, null, null),
            "nophone@gmail.com",
            "123456",
            DateTimeOffset.UtcNow.AddMinutes(5),
            DateTimeOffset.UtcNow);
        mockPending.Setup(p => p.GetAsync("ticket-nophone", It.IsAny<CancellationToken>())).ReturnsAsync(pendingNoPhone);
        mockPending.Setup(p => p.IncrementAsync("ticket-nophone", "attempts", It.IsAny<CancellationToken>())).ReturnsAsync(1);
        mockUserRepo.Setup(r => r.GetByVneidSubjectAsync("sub-nophone", It.IsAny<CancellationToken>())).ReturnsAsync((User?)null);
        mockUserRepo.Setup(r => r.GetByEmailAsync("nophone@gmail.com", It.IsAny<CancellationToken>())).ReturnsAsync((User?)null);

        var resNoPhone = await handler.Handle(new SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin.VneidLoginCommand(
            null, null, null, null, "ticket-nophone", "nophone@gmail.com", "123456"), CancellationToken.None);
        resNoPhone.Login.Should().NotBeNull();

        // 6. Null email with ticket + code -> Normalize(null) returns null and rejects code
        await Assert.ThrowsAsync<SmartParking.Identity.Application.Common.Exceptions.BusinessRuleException>(() =>
            handler.Handle(new SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin.VneidLoginCommand(
                null, null, null, null, "ticket-valid", null, "123456"), CancellationToken.None));

        // 7. Email send failure in SendEmailCodeAsync -> VerificationCodeFailedToSend
        mockPending.Setup(p => p.TryStartCooldownAsync("ticket-valid", It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        mockPending.Setup(p => p.IncrementAsync("ticket-valid", "sends", It.IsAny<CancellationToken>())).ReturnsAsync(1);
        mockEmailService.Setup(e => e.SendVerificationEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("SMTP down"));
        var sendFailEx = await Assert.ThrowsAsync<SmartParking.Identity.Application.Common.Exceptions.ServiceUnavailableException>(() =>
            handler.Handle(new SmartParking.Identity.Application.Features.Auth.Commands.VneidLogin.VneidLoginCommand(
                null, null, null, null, "ticket-valid", "user@gmail.com", null), CancellationToken.None));
        sendFailEx.ErrorCode.Should().Be(ErrorCodes.VerificationCodeFailedToSend);
    }

    /// <summary>Covers whitespace/empty email guard inside private <c>BeGoogleOrMicrosoftEmail</c> across all Identity validators.</summary>
    [Fact]
    public void IdentityValidators_PrivateBeGoogleOrMicrosoftEmail_RejectsWhitespace()
    {
        var validatorTypes = new[]
        {
            typeof(CreateUserCommandValidator),
            typeof(SmartParking.Identity.Application.Features.Auth.Commands.ForgotPassword.ForgotPasswordCommandValidator),
            typeof(SmartParking.Identity.Application.Features.Auth.Commands.Login.LoginCommandValidator),
            typeof(SmartParking.Identity.Application.Features.Auth.Commands.Register.RegisterUserCommandValidator),
            typeof(SmartParking.Identity.Application.Features.Auth.Commands.ResetPassword.ResetPasswordCommandValidator),
            typeof(SmartParking.Identity.Application.Features.Auth.Commands.VerifyResetCode.VerifyResetCodeCommandValidator)
        };

        foreach (var type in validatorTypes)
        {
            var method = type.GetMethod("BeGoogleOrMicrosoftEmail", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            ((bool)method.Invoke(null, [string.Empty])!).Should().BeFalse(type.Name);
            ((bool)method.Invoke(null, ["   "])!).Should().BeFalse(type.Name);
            ((bool)method.Invoke(null, ["user@gmail.com"])!).Should().BeTrue(type.Name);
        }
    }

    [Fact]
    public void SmtpConnectionHelper_ValidateServerCertificate_CoversAllTlsPolicyBranches()
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=smtp.gmail.com", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));

        SmartParking.Identity.Infrastructure.Mail.SmtpConnectionHelper.ValidateServerCertificate(
            new object(), cert, null, SslPolicyErrors.None).Should().BeTrue();
        SmartParking.Identity.Infrastructure.Mail.SmtpConnectionHelper.ValidateServerCertificate(
            new object(), cert, null, SslPolicyErrors.RemoteCertificateChainErrors).Should().BeTrue();
        SmartParking.Identity.Infrastructure.Mail.SmtpConnectionHelper.ValidateServerCertificate(
            new object(), cert, null, SslPolicyErrors.RemoteCertificateNameMismatch).Should().BeFalse();
        SmartParking.Identity.Infrastructure.Mail.SmtpConnectionHelper.ValidateServerCertificate(
            new object(), cert, null, SslPolicyErrors.RemoteCertificateNotAvailable).Should().BeFalse();
        SmartParking.Identity.Infrastructure.Mail.SmtpConnectionHelper.ValidateServerCertificate(
            new object(), null, null, SslPolicyErrors.RemoteCertificateChainErrors).Should().BeFalse();
    }

    private class FakeStorageHttpHandler : HttpMessageHandler
    {
        public System.Net.HttpStatusCode ResponseCode { get; set; } = System.Net.HttpStatusCode.OK;
        public string ResponseBody { get; set; } = "{}";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(ResponseCode)
            {
                Content = new StringContent(ResponseBody, System.Text.Encoding.UTF8, "application/json")
            };
            return Task.FromResult(response);
        }
    }
}
