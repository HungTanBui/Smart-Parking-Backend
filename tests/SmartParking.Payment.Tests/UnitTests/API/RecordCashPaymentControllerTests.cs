using System.Reflection;
using System.Security.Claims;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.API.Controllers;
using SmartParking.Payment.API.DTOs;
using SmartParking.Payment.Application.Features.Payments.Commands.RecordCashPayment;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Tests.UnitTests.API;

public class RecordCashPaymentControllerTests
{
    [Fact]
    public void RecordCashPayment_ShouldBeRestrictedToStaffManagerAdmin()
    {
        var auth = typeof(PaymentsController).GetMethod(nameof(PaymentsController.RecordCashPayment))!
            .GetCustomAttribute<AuthorizeAttribute>();

        auth.Should().NotBeNull();
        auth!.Roles.Should().Be("Staff,Manager,Admin");
    }

    [Fact]
    public async Task RecordCashPayment_ShouldPassClaimsToCommand()
    {
        var staffId = Guid.NewGuid();
        var lot = Guid.NewGuid();
        RecordCashPaymentCommand? sent = null;
        var sender = new Mock<ISender>();
        sender.Setup(s => s.Send(It.IsAny<RecordCashPaymentCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<RecordCashPaymentResponseDto>, CancellationToken>((c, _) => sent = (RecordCashPaymentCommand)c)
            .ReturnsAsync(new RecordCashPaymentResponseDto(Guid.NewGuid(), "CASH_1", "s1", PaymentType.SessionFee, 1000m, "Completed", DateTime.UtcNow, staffId));
        var controller = new PaymentsController(sender.Object, NullLogger<PaymentsController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.NameIdentifier, staffId.ToString()), new Claim(ClaimTypes.Role, "Staff")], "test"))
                }
            }
        };

        var result = await controller.RecordCashPayment(
            new RecordCashPaymentRequest { OrderReferenceId = "s1", PaymentType = PaymentType.SessionFee, Amount = 1000m, LotId = lot }, default);

        result.Should().BeOfType<OkObjectResult>();
        sent.Should().NotBeNull();
        sent!.StaffUserId.Should().Be(staffId);
        sent.IsStaff.Should().BeTrue();
        sent.IsAdmin.Should().BeFalse();
        sent.LotId.Should().Be(lot);
    }
}
