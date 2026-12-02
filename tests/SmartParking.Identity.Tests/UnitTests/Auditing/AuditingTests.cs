using SmartParking.Identity.Application.Features.AdminUsers.Commands.DeleteUser;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.ToggleUserStatus;
using SmartParking.Identity.Application.Features.AdminUsers.Commands.UpdateUserRole;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Domain.Constants;
using SmartParking.Identity.Domain.Entities;
using SmartParking.Identity.Domain.Interfaces;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Identity.Tests.UnitTests.Auditing;

public class AuditingTests
{
    private sealed class FakeContext : IAuditContext
    {
        public Guid? ActorUserId { get; init; } = Guid.NewGuid();
        public string? ActorRole { get; init; } = "Admin";
        public string? IpAddress { get; init; } = "10.0.0.5";
        public string? UserAgent { get; init; } = "Mozilla/5.0\r\nInjected: yes";
        public string? CorrelationId { get; init; } = "trace-1";
    }

    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IRoleRepository> _roles = new();
    private readonly Mock<IUserSessionService> _sessions = new();
    private readonly Mock<IAuditTrail> _audit = new();
    private readonly List<AuditEntry> _recorded = new();

    public AuditingTests() =>
        _audit.Setup(a => a.Record(It.IsAny<AuditEntry>())).Callback<AuditEntry>(_recorded.Add);

    private User SeedUser(int roleId, string roleName)
    {
        var user = User.CreateByAdmin("staff.one@gmail.com", "hash", "Staff One", "0901234567", roleId);
        typeof(User).GetProperty("Role")!.SetValue(user, Role.Create(roleName, roleName, roleId));
        _users.Setup(r => r.GetByIdAsync(user.UserId, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        return user;
    }

    [Fact]
    public async Task UpdateRole_RecordsBeforeAfterAndReason_BeforeSaving()
    {
        var user = SeedUser(Roles.StaffId, "Staff");
        _roles.Setup(r => r.GetByIdAsync(Roles.ManagerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Role.Create("Manager", "Manager", Roles.ManagerId));
        var savedAfterRecord = false;
        _users.Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => savedAfterRecord = _recorded.Count == 1)
            .Returns(Task.CompletedTask);

        var handler = new UpdateUserRoleHandler(_users.Object, _roles.Object, _sessions.Object, _audit.Object);
        await handler.Handle(new UpdateUserRoleCommand(user.UserId.ToString(), "manager", Guid.NewGuid(), "Runs lot B"), CancellationToken.None);

        savedAfterRecord.Should().BeTrue("the audit row must be staged before the single SaveChanges so both commit together");
        var entry = _recorded.Should().ContainSingle().Subject;
        entry.Action.Should().Be(AuditActions.UserRoleChange);
        entry.EntityId.Should().Be(user.UserId.ToString());
        entry.Reason.Should().Be("Runs lot B");
        AuditLog.SerializeChanges(entry.Before, entry.After).Should().Be("{\"before\":{\"role\":\"staff\"},\"after\":{\"role\":\"manager\"}}");
    }

    [Fact]
    public async Task ToggleStatus_RecordsPreviousAndNewState()
    {
        var user = SeedUser(Roles.StaffId, "Staff");
        var handler = new ToggleUserStatusHandler(_users.Object, _sessions.Object, _audit.Object);

        await handler.Handle(new ToggleUserStatusCommand(user.UserId.ToString(), false, Guid.NewGuid(), "Left the company"), CancellationToken.None);

        var entry = _recorded.Should().ContainSingle().Subject;
        entry.Action.Should().Be(AuditActions.UserStatusChange);
        AuditLog.SerializeChanges(entry.Before, entry.After).Should().Contain("\"active\":false");
    }

    [Fact]
    public async Task Delete_RecordsMaskedEmailOnly()
    {
        var user = SeedUser(Roles.StaffId, "Staff");
        var handler = new DeleteUserHandler(_users.Object, _sessions.Object, _audit.Object);

        await handler.Handle(new DeleteUserCommand(user.UserId.ToString(), Guid.NewGuid(), "Duplicate account"), CancellationToken.None);

        var json = AuditLog.SerializeChanges(_recorded.Single().Before, _recorded.Single().After)!;
        json.Should().Contain("s***@gmail.com").And.NotContain("staff.one@gmail.com");
        _recorded.Single().Action.Should().Be(AuditActions.UserDeactivate);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ok")]
    public void Validators_RejectMissingOrShortReason(string? reason)
    {
        new UpdateUserRoleCommandValidator().Validate(new UpdateUserRoleCommand("u", "staff", null, reason)).IsValid.Should().BeFalse();
        new ToggleUserStatusCommandValidator().Validate(new ToggleUserStatusCommand("u", true, null, reason)).IsValid.Should().BeFalse();
        new DeleteUserCommandValidator().Validate(new DeleteUserCommand("u", null, reason)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void AuditLogCreate_TakesActorFromContext_AndStripsControlCharacters()
    {
        var ctx = new FakeContext();
        var row = AuditLog.Create(new AuditEntry("identity", "user.delete", "User", "42") { Reason = "line1\nline2" }, ctx, DateTime.UtcNow);

        row.ActorUserId.Should().Be(ctx.ActorUserId);
        row.IpAddress.Should().Be("10.0.0.5");
        row.Reason.Should().Be("line1line2");
        row.UserAgent.Should().NotContain("\n");
        row.Changes.Should().BeNull();
    }

    [Fact]
    public void SerializeChanges_DropsOversizedPayload()
    {
        var huge = new { text = new string('x', AuditLog.MaxChangesLength) };
        AuditLog.SerializeChanges(huge, null).Should().Be("{\"truncated\":true}");
    }

    /// <summary>Verifies that <see cref="PiiMask.Phone"/> masks middle characters.</summary>
    [Theory]
    [InlineData("0901234567", "09******67")]
    [InlineData("1234", "****")]
    public void PiiMask_KeepsOnlyEdges(string input, string expected)
    {
        PiiMask.Phone(input).Should().Be(expected);
    }

    [Fact]
    public void PiiMask_EmailAndPlate()
    {
        PiiMask.Email("an.nguyen@gmail.com").Should().Be("a***@gmail.com");
        PiiMask.Plate("51A-12345").Should().Be("51A****45");
        PiiMask.Phone(null).Should().BeNull();
    }

    [Fact]
    public void FilterNormalize_ClampsWindowAndPageSize()
    {
        var now = new DateTime(2026, 11, 25, 0, 0, 0, DateTimeKind.Utc);
        var f = new AuditLogFilter { FromUtc = now.AddDays(-400), PageSize = 5000 }.Normalize(now);

        f.ToUtc.Should().Be(now);
        f.FromUtc.Should().Be(now.AddDays(-AuditLogFilter.MaxRangeDays));
        f.PageSize.Should().Be(AuditLogFilter.MaxPageSize);

        new AuditLogFilter().Normalize(now).FromUtc.Should().Be(now.AddDays(-7));
    }

    /// <summary>Verifies <see cref="SmartParking.Identity.API.Controllers.AuditLogsController"/> list and get endpoints.</summary>
    [Fact]
    public async Task AuditLogsController_ListAndGet_ReturnExpectedResponses()
    {
        var reader = new Mock<IAuditLogReader>();
        var dto = new AuditLogDto(1, DateTime.UtcNow, null, "Admin", null, "identity", "user.delete", "User", "42", "Succeeded", null, "dup", "10.0.0.1", "ua", "trace-1", null);
        var page = new AuditLogPage([dto], null);
        reader.Setup(r => r.QueryAsync(It.IsAny<AuditLogFilter>(), It.IsAny<CancellationToken>())).ReturnsAsync(page);
        reader.Setup(r => r.GetAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(dto);
        reader.Setup(r => r.GetAsync(999, It.IsAny<CancellationToken>())).ReturnsAsync((AuditLogDto?)null);

        var controller = new SmartParking.Identity.API.Controllers.AuditLogsController(reader.Object);
        var listResult = await controller.List(new AuditLogFilter(), CancellationToken.None);
        listResult.Should().BeOfType<Microsoft.AspNetCore.Mvc.OkObjectResult>();

        var foundResult = await controller.Get(1, CancellationToken.None);
        foundResult.Should().BeOfType<Microsoft.AspNetCore.Mvc.OkObjectResult>();

        var missingResult = await controller.Get(999, CancellationToken.None);
        missingResult.Should().BeOfType<Microsoft.AspNetCore.Mvc.NotFoundObjectResult>();
    }

    /// <summary>
    /// Verifies that Summary returns OK with the reader result and remains restricted to the Admin role at controller level.
    /// </summary>
    [Fact]
    public async Task AuditLogsController_Summary_ReturnsOkAndRequiresAdminRole()
    {
        // Arrange
        var reader = new Mock<IAuditLogReader>();
        var summary = new AuditLogSummary(
            DateTime.UtcNow.AddDays(-7),
            DateTime.UtcNow,
            1,
            [new AuditActionCount(AuditActions.UserDeactivate, "Success", 1)]);
        var filter = new AuditLogFilter();
        reader.Setup(r => r.SummarizeAsync(It.IsAny<AuditLogFilter>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(summary);
        var controller = new SmartParking.Identity.API.Controllers.AuditLogsController(reader.Object);
        var controllerType = typeof(SmartParking.Identity.API.Controllers.AuditLogsController);
        var summaryMethod = controllerType.GetMethod(nameof(SmartParking.Identity.API.Controllers.AuditLogsController.Summary))!;

        // Act
        var result = await controller.Summary(filter, CancellationToken.None);
        var authorizeAttributes = controllerType
            .GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), inherit: true)
            .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>()
            .ToArray();
        var allowAnonymousOnSummary = summaryMethod
            .GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), inherit: true);

        // Assert
        result.Should().BeOfType<Microsoft.AspNetCore.Mvc.OkObjectResult>()
            .Which.Value.Should().BeOfType<ApiResponse<AuditLogSummary>>()
            .Which.Data.Should().Be(summary);
        reader.Verify(r => r.SummarizeAsync(filter, It.IsAny<CancellationToken>()), Times.Once);

        // Identity restricts both List and Summary to Admin at the controller level via [Authorize(Roles = Roles.Admin)]
        // rather than an in-method check, so non-Admin callers are rejected before SummarizeAsync runs.
        authorizeAttributes.Should().ContainSingle().Which.Roles.Should().Be(Roles.Admin);
        allowAnonymousOnSummary.Should().BeEmpty();
    }
}
