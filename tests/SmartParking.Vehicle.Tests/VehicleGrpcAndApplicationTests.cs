using System.Security.Claims;
using FluentAssertions;
using Grpc.Core;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Shared.Grpc.Vehicle;
using SmartParking.Vehicle.API.Controllers.Base;
using SmartParking.Vehicle.API.Extensions;
using SmartParking.Vehicle.API.Grpc;
using SmartParking.Vehicle.API.Middlewares;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.ShareVehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetVehicleForGrpc;
using SmartParking.Vehicle.Domain.Constants;
using SmartParking.Vehicle.Domain.Entities;
using SmartParking.Vehicle.Domain.Enums;
using SmartParking.Vehicle.Domain.Interfaces;
using Xunit;

namespace SmartParking.Vehicle.Tests;

public class TestVehicleApiController : ApiControllerBase
{
    public TestVehicleApiController(ISender sender) : base(sender) { }
    public TestVehicleApiController() : base() { }

    public ISender TestSender => Sender;
}

public class VehicleGrpcAndApplicationTests
{
    [Fact]
    public void Vehicle_DomainEntity_CoversAllMutationBranches()
    {
        var userId = Guid.NewGuid();
        var vehicle = Domain.Entities.Vehicle.Create(
            userId, "51H-123.45", "51H12345", "veh-51h-12345",
            EngineTypes.GasOil, "Honda", "Civic", "MyCar", "White", VehicleType.Car, false);

        vehicle.HasImage.Should().BeFalse();

        // 1. UpdateDetails
        vehicle.UpdateDetails("51H-999.99", "51H99999", "veh-51h-99999", VehicleType.Car, "ev", "Toyota", "Camry", "Daily", "Black", true);
        vehicle.LicensePlate.Should().Be("51H-999.99");
        vehicle.VehicleBrand.Should().Be("Toyota");
        vehicle.EngineType.Should().Be(EngineTypes.EV);
        vehicle.AutoPayment.Should().BeTrue();

        // UpdateDetails with null autoPayment keeps value
        vehicle.UpdateDetails("51H-999.99", "51H99999", "veh-51h-99999", VehicleType.Car, null, null, null, null, null, null);
        vehicle.AutoPayment.Should().BeTrue();
        vehicle.VehicleBrand.Should().BeNull();

        // 2. UpdateInformation
        vehicle.UpdateInformation("NewName", "Blue", "hybrid");
        vehicle.CustomName.Should().Be("NewName");
        vehicle.VehicleColor.Should().Be("Blue");
        vehicle.EngineType.Should().Be(EngineTypes.Hybrid);

        vehicle.UpdateInformation("   ", "   ", "");
        vehicle.CustomName.Should().BeNull();
        vehicle.VehicleColor.Should().BeNull();

        // 3. SetAutoPayment & SetVehicleType & SetBrandAndModel
        vehicle.SetAutoPayment(false);
        vehicle.AutoPayment.Should().BeFalse();

        vehicle.SetVehicleType(VehicleType.Car);
        vehicle.VehicleType.Should().Be(VehicleType.Car);

        vehicle.SetBrandAndModel("Mazda", "CX5");
        vehicle.VehicleBrand.Should().Be("Mazda");
        vehicle.VehicleModel.Should().Be("CX5");

        // 4. SetImage & RemoveImage
        vehicle.SetImage("vehicles/123/img.jpg");
        vehicle.HasImage.Should().BeTrue();
        vehicle.RemoveImage();
        vehicle.HasImage.Should().BeFalse();

        // 5. Deactivate & Activate
        vehicle.Deactivate();
        vehicle.IsActive.Should().BeFalse();
        vehicle.DeletedAt.Should().NotBeNull();

        vehicle.Activate();
        vehicle.IsActive.Should().BeTrue();
        vehicle.DeletedAt.Should().BeNull();
    }

    [Fact]
    public void VehicleRegistrationCertificate_CoversAllBranches()
    {
        var userId = Guid.NewGuid();
        var cert = VehicleRegistrationCertificate.Create(
            userId, "51H-123.45", "Honda", "CR-V", "Silver", "ENG123", "CHAS123", "http://img.jpg", "raw-ocr");

        cert.UserId.Should().Be(userId);
        cert.LicensePlate.Should().Be("51H-123.45");
        cert.VehicleId.Should().BeNull();

        var vehId = Guid.NewGuid();
        cert.LinkToVehicle(vehId);
        cert.VehicleId.Should().Be(vehId);
    }

    [Fact]
    public async Task VehicleAccess_CoversAllBranches()
    {
        var mockVehicleRepo = new Mock<IVehicleRepository>();
        var mockShareRepo = new Mock<IVehicleShareRepository>();
        var ct = CancellationToken.None;

        var ownerId = Guid.NewGuid();
        var sharedUserId = Guid.NewGuid();
        var vehicle = Domain.Entities.Vehicle.Create(ownerId, "51A-123.45", "51A12345", "veh-51a-12345");

        // Static helpers
        VehicleAccess.CanView(vehicle, ownerId).Should().BeTrue();
        VehicleAccess.CanView(vehicle, Guid.NewGuid()).Should().BeFalse();
        VehicleAccess.CanManage(vehicle, ownerId).Should().BeTrue();
        VehicleAccess.CanManage(vehicle, Guid.NewGuid()).Should().BeFalse();
        VehicleAccess.GetAccessRole(vehicle, ownerId).Should().Be(VehicleAccessRoles.Owner);
        VehicleAccess.GetAccessRole(vehicle, sharedUserId).Should().Be(VehicleAccessRoles.Shared);

        // 1. GetViewableAsync with null shareRepository
        var accessNoShare = new VehicleAccess(mockVehicleRepo.Object, null);
        mockVehicleRepo.Setup(r => r.GetActiveVehiclesByUserIdAsync(ownerId, ct))
            .ReturnsAsync(new List<Domain.Entities.Vehicle> { vehicle });

        (await accessNoShare.GetViewableAsync(ownerId, ct)).Should().ContainSingle();

        // 2. GetViewableAsync with shareRepository combining owned and shared
        var accessWithShare = new VehicleAccess(mockVehicleRepo.Object, mockShareRepo.Object);
        var sharedVehicle = Domain.Entities.Vehicle.Create(Guid.NewGuid(), "51B-999.99", "51B99999", "veh-51b-99999");
        var share = VehicleShare.Create(sharedVehicle.Id, sharedVehicle.UserId, sharedUserId, "share@test.com", "Name");

        // Use reflection to set private field or navigation if needed, or query returns share with navigation
        typeof(VehicleShare).GetProperty("Vehicle")?.SetValue(share, sharedVehicle);

        mockVehicleRepo.Setup(r => r.GetActiveVehiclesByUserIdAsync(sharedUserId, ct))
            .ReturnsAsync(new List<Domain.Entities.Vehicle>());
        mockShareRepo.Setup(s => s.GetActiveSharesByUserIdAsync(sharedUserId, ct))
            .ReturnsAsync(new List<VehicleShare> { share });

        var viewable = await accessWithShare.GetViewableAsync(sharedUserId, ct);
        viewable.Should().Contain(v => v.Id == sharedVehicle.Id);

        // 3. GetViewableAsync by vehicleId
        mockVehicleRepo.Setup(r => r.GetByIdAsync(vehicle.Id, ct)).ReturnsAsync(vehicle);
        mockShareRepo.Setup(s => s.HasActiveShareAsync(vehicle.Id, sharedUserId, ct)).ReturnsAsync(true);

        (await accessWithShare.GetViewableAsync(vehicle.Id, ownerId, ct)).Should().Be(vehicle);
        (await accessWithShare.GetViewableAsync(vehicle.Id, sharedUserId, ct)).Should().Be(vehicle);

        await Assert.ThrowsAsync<NotFoundException>(() => accessWithShare.GetViewableAsync(vehicle.Id, Guid.NewGuid(), ct));
        await Assert.ThrowsAsync<NotFoundException>(() => accessWithShare.GetViewableAsync(Guid.NewGuid(), ownerId, ct));

        // 4. GetManageableAsync
        (await accessWithShare.GetManageableAsync(vehicle.Id, ownerId, ct)).Should().Be(vehicle);

        // Shared user managing vehicle throws ForbiddenException
        await Assert.ThrowsAsync<ForbiddenException>(() => accessWithShare.GetManageableAsync(vehicle.Id, sharedUserId, ct));

        // Stranger managing vehicle throws NotFoundException
        await Assert.ThrowsAsync<NotFoundException>(() => accessWithShare.GetManageableAsync(vehicle.Id, Guid.NewGuid(), ct));

        // Inactive vehicle throws NotFoundException
        vehicle.Deactivate();
        await Assert.ThrowsAsync<NotFoundException>(() => accessWithShare.GetManageableAsync(vehicle.Id, ownerId, ct));
    }

    [Fact]
    public async Task GetVehicleForGrpcQueries_Handlers_CoversAllBranches()
    {
        var mockVehicleRepo = new Mock<IVehicleRepository>();
        var mockShareRepo = new Mock<IVehicleShareRepository>();
        var ct = CancellationToken.None;

        var ownerId = Guid.NewGuid();
        var vehicle = Domain.Entities.Vehicle.Create(ownerId, "51H-123.45", "51H12345", "veh-51h-12345", EngineTypes.GasOil, "Honda", "Civic");

        // 1. GetVehicleForGrpcByIdHandler
        var byIdHandler = new GetVehicleForGrpcByIdHandler(mockVehicleRepo.Object);
        mockVehicleRepo.Setup(r => r.GetByIdOrCodeAsync("veh-51h-12345", ct)).ReturnsAsync(vehicle);
        mockVehicleRepo.Setup(r => r.GetByIdOrCodeAsync("missing", ct)).ReturnsAsync((Domain.Entities.Vehicle?)null);

        (await byIdHandler.Handle(new GetVehicleForGrpcByIdQuery("missing"), ct)).Should().BeNull();
        var dto = await byIdHandler.Handle(new GetVehicleForGrpcByIdQuery("veh-51h-12345"), ct);
        dto.Should().NotBeNull();
        dto!.VehicleCode.Should().Be("veh-51h-12345");

        // 2. GetVehicleForGrpcByPlateHandler
        var byPlateHandler = new GetVehicleForGrpcByPlateHandler(mockVehicleRepo.Object);
        mockVehicleRepo.Setup(r => r.GetByNormalizedLicensePlateAsync("51H12345", ct)).ReturnsAsync(vehicle);
        mockVehicleRepo.Setup(r => r.GetByNormalizedLicensePlateAsync("51A99999", ct)).ReturnsAsync((Domain.Entities.Vehicle?)null);

        (await byPlateHandler.Handle(new GetVehicleForGrpcByPlateQuery("51A-999.99"), ct)).Should().BeNull();
        (await byPlateHandler.Handle(new GetVehicleForGrpcByPlateQuery(" 51H-123.45 "), ct)).Should().NotBeNull();

        // 3. ValidateVehicleOwnershipHandler
        var validateHandler = new ValidateVehicleOwnershipHandler(mockVehicleRepo.Object, mockShareRepo.Object);

        // Vehicle not found
        var resMissing = await validateHandler.Handle(new ValidateVehicleOwnershipQuery("missing", ownerId.ToString()), ct);
        resMissing.IsOwner.Should().BeFalse();

        // Invalid GUID
        var resInvalidGuid = await validateHandler.Handle(new ValidateVehicleOwnershipQuery("veh-51h-12345", "not-a-guid"), ct);
        resInvalidGuid.IsOwner.Should().BeFalse();

        // Owner success
        var resOwner = await validateHandler.Handle(new ValidateVehicleOwnershipQuery("veh-51h-12345", ownerId.ToString()), ct);
        resOwner.IsOwner.Should().BeTrue();

        // Shared user success
        var sharedUserId = Guid.NewGuid();
        mockShareRepo.Setup(s => s.HasActiveShareAsync(vehicle.Id, sharedUserId, ct)).ReturnsAsync(true);

        var resShared = await validateHandler.Handle(new ValidateVehicleOwnershipQuery("veh-51h-12345", sharedUserId.ToString()), ct);
        resShared.IsOwner.Should().BeTrue();

        // Neither owner nor shared
        var strangerId = Guid.NewGuid();
        mockShareRepo.Setup(s => s.HasActiveShareAsync(vehicle.Id, strangerId, ct)).ReturnsAsync(false);

        var resStranger = await validateHandler.Handle(new ValidateVehicleOwnershipQuery("veh-51h-12345", strangerId.ToString()), ct);
        resStranger.IsOwner.Should().BeFalse();
    }

    [Fact]
    public async Task VehicleGrpcService_CoversAllBranches()
    {
        var mockSender = new Mock<ISender>();
        var service = new VehicleGrpcService(mockSender.Object, NullLogger<VehicleGrpcService>.Instance);
        var contextMock = new Mock<ServerCallContext>();

        var ownerId = Guid.NewGuid();
        var dto = new VehicleGrpcDto("veh-51h-12345", ownerId, "51H-123.45", "Honda", "Civic", "Car", true);

        // 1. GetVehicleById
        mockSender.Setup(s => s.Send(It.Is<GetVehicleForGrpcByIdQuery>(q => q.VehicleId == "veh-51h-12345"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(dto);
        mockSender.Setup(s => s.Send(It.Is<GetVehicleForGrpcByIdQuery>(q => q.VehicleId == "missing"), It.IsAny<CancellationToken>()))
            .ReturnsAsync((VehicleGrpcDto?)null);

        var respId = await service.GetVehicleById(new GetVehicleByIdRequest { VehicleId = "veh-51h-12345" }, contextMock.Object);
        respId.VehicleId.Should().Be("veh-51h-12345");

        await Assert.ThrowsAsync<RpcException>(() =>
            service.GetVehicleById(new GetVehicleByIdRequest { VehicleId = "missing" }, contextMock.Object));

        // 2. GetVehicleByPlate
        mockSender.Setup(s => s.Send(It.Is<GetVehicleForGrpcByPlateQuery>(q => q.LicensePlate == "51H-123.45"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(dto);
        mockSender.Setup(s => s.Send(It.Is<GetVehicleForGrpcByPlateQuery>(q => q.LicensePlate == "missing"), It.IsAny<CancellationToken>()))
            .ReturnsAsync((VehicleGrpcDto?)null);

        var respPlate = await service.GetVehicleByPlate(new GetVehicleByPlateRequest { LicensePlate = "51H-123.45" }, contextMock.Object);
        respPlate.LicensePlate.Should().Be("51H-123.45");

        await Assert.ThrowsAsync<RpcException>(() =>
            service.GetVehicleByPlate(new GetVehicleByPlateRequest { LicensePlate = "missing" }, contextMock.Object));

        // 3. ValidateVehicleOwnership
        mockSender.Setup(s => s.Send(It.IsAny<ValidateVehicleOwnershipQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VehicleOwnershipResult(true, "OK"));

        var respVal = await service.ValidateVehicleOwnership(
            new ValidateVehicleOwnershipRequest { VehicleId = "veh-51h-12345", UserId = ownerId.ToString() }, contextMock.Object);
        respVal.IsOwner.Should().BeTrue();
    }

    [Fact]
    public void ShareVehicleCommandValidator_Branches()
    {
        var validator = new ShareVehicleCommandValidator();

        validator.Validate(new ShareVehicleCommand(Guid.NewGuid(), Guid.NewGuid(), "test@example.com", "Recipient")).IsValid.Should().BeTrue();
        validator.Validate(new ShareVehicleCommand(Guid.Empty, Guid.NewGuid(), "test@example.com", "Recipient")).IsValid.Should().BeFalse();
        validator.Validate(new ShareVehicleCommand(Guid.NewGuid(), Guid.Empty, "test@example.com", "Recipient")).IsValid.Should().BeFalse();
        validator.Validate(new ShareVehicleCommand(Guid.NewGuid(), Guid.NewGuid(), "invalid-email", "Recipient")).IsValid.Should().BeFalse();
        validator.Validate(new ShareVehicleCommand(Guid.NewGuid(), Guid.NewGuid(), "", "Recipient")).IsValid.Should().BeFalse();
        validator.Validate(new ShareVehicleCommand(Guid.NewGuid(), Guid.NewGuid(), "test@example.com", new string('A', 101))).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task ApiControllerBase_And_Middleware_VehicleBranches()
    {
        var mockSender = new Mock<ISender>();
        var controller = new TestVehicleApiController(mockSender.Object);
        var httpContext = new DefaultHttpContext();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

        var controllerNoSender = new TestVehicleApiController();
        var spMock = new Mock<IServiceProvider>();
        spMock.Setup(sp => sp.GetService(typeof(ISender))).Returns(mockSender.Object);
        controllerNoSender.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = spMock.Object } };
        controllerNoSender.TestSender.Should().Be(mockSender.Object);

        // Claims Principal extensions
        var userGuid = Guid.NewGuid();
        var principalSub = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", userGuid.ToString()) }));
        principalSub.GetUserId().Should().Be(userGuid);

        var principalNameId = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, userGuid.ToString()) }));
        principalNameId.GetUserId().Should().Be(userGuid);

        var principalUserId = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("userId", userGuid.ToString()) }));
        principalUserId.GetUserId().Should().Be(userGuid);

        var principalInvalid = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", "not-a-guid") }));
        principalInvalid.GetUserId().Should().BeNull();

        var principalEmpty = new ClaimsPrincipal(new ClaimsIdentity());
        principalEmpty.GetUserId().Should().BeNull();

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
}
