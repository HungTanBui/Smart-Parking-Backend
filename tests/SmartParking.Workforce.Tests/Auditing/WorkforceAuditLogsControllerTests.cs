using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SmartParking.Shared.Contracts.Auditing;
using SmartParking.Workforce.API.Controllers;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Application.Common.Security;

namespace SmartParking.Workforce.Tests.Auditing;

public class WorkforceAuditLogsControllerTests
{
    private readonly Guid _manager = Guid.NewGuid();
    private readonly Guid _ownLot = Guid.NewGuid();
    private readonly Mock<IAuditLogReader> _reader = new();
    private readonly Mock<LotAccess> _lotAccess = new(new Mock<IParkingLotGateway>().Object);

    public WorkforceAuditLogsControllerTests()
    {
        _reader.Setup(r => r.QueryAsync(It.IsAny<AuditLogFilter>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuditLogPage(Array.Empty<AuditLogDto>(), null));
        _lotAccess.Setup(l => l.IsManagedByAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _lotAccess.Setup(l => l.IsManagedByAsync(_ownLot, _manager, It.IsAny<CancellationToken>())).ReturnsAsync(true);
    }

    private AuditLogsController Controller(string role) => new(_reader.Object, _lotAccess.Object)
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
    public async Task Manager_WithoutLot_Is400_OtherLot_Is404_OwnLot_Is200()
    {
        var controller = Controller("Manager");

        (await controller.List(new AuditLogFilter(), default)).Should().BeOfType<BadRequestObjectResult>();
        (await controller.List(new AuditLogFilter { LotId = Guid.NewGuid() }, default)).Should().BeOfType<NotFoundObjectResult>();
        (await controller.List(new AuditLogFilter { LotId = _ownLot }, default)).Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Admin_ReadsAnything()
    {
        (await Controller("Admin").List(new AuditLogFilter(), default)).Should().BeOfType<OkObjectResult>();
    }
}
