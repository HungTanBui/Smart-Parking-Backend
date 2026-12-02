using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SmartParking.Payment.API.Controllers;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Payment.Tests.UnitTests.API;

public class PaymentAuditLogsControllerTests
{
    private readonly Guid _manager = Guid.NewGuid();
    private readonly Guid _ownLot = Guid.NewGuid();
    private readonly Mock<IAuditLogReader> _reader = new();
    private readonly Mock<IParkingLotGateway> _lots = new();

    public PaymentAuditLogsControllerTests()
    {
        _reader.Setup(r => r.QueryAsync(It.IsAny<AuditLogFilter>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuditLogPage(Array.Empty<AuditLogDto>(), null));
        _lots.Setup(l => l.GetLotManagerIdAsync(_ownLot, It.IsAny<CancellationToken>())).ReturnsAsync(_manager);
    }

    private AuditLogsController Controller(string role) => new(_reader.Object, _lots.Object)
    {
        ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, _manager.ToString()),
                    new Claim(ClaimTypes.Role, role)
                }, "test"))
            }
        }
    };

    [Fact]
    public async Task Manager_OwnLot_Ok()
    {
        (await Controller("Manager").List(new AuditLogFilter { LotId = _ownLot }, default)).Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Manager_WithoutLotOrOnAnotherLot_IsForbidden()
    {
        var controller = Controller("Manager");

        await FluentActions.Awaiting(() => controller.List(new AuditLogFilter(), default)).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => controller.List(new AuditLogFilter { LotId = Guid.NewGuid() }, default)).Should().ThrowAsync<ForbiddenException>();
        _reader.Verify(r => r.QueryAsync(It.IsAny<AuditLogFilter>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Admin_ReadsWithoutLot()
    {
        (await Controller("Admin").List(new AuditLogFilter(), default)).Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Summary_UsesTheSameLotCheckAsTheList()
    {
        _reader.Setup(r => r.SummarizeAsync(It.IsAny<AuditLogFilter>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuditLogSummary(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow, 0, Array.Empty<AuditActionCount>()));
        var manager = Controller("Manager");

        (await manager.Summary(new AuditLogFilter { LotId = _ownLot }, default)).Should().BeOfType<OkObjectResult>();
        await FluentActions.Awaiting(() => manager.Summary(new AuditLogFilter(), default)).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => manager.Summary(new AuditLogFilter { LotId = Guid.NewGuid() }, default)).Should().ThrowAsync<ForbiddenException>();
        (await Controller("Admin").Summary(new AuditLogFilter(), default)).Should().BeOfType<OkObjectResult>();
        _reader.Verify(r => r.SummarizeAsync(It.IsAny<AuditLogFilter>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }
}
