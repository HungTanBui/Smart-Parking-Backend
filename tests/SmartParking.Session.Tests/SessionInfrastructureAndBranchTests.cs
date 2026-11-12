using System.Text;
using Grpc.Core;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SmartParking.Session.API.Controllers;
using SmartParking.Session.API.DTOs;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Commands.EnsureAccess;
using SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;
using SmartParking.Session.Application.Features.Sessions.Queries.GetActiveSessionByPlate;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Session.Infrastructure.GrpcClients;
using SmartParking.Session.Infrastructure.Storage;
using SmartParking.Shared.Grpc.Notification;
using SmartParking.Shared.Grpc.ParkingLot;
using Xunit;

namespace SmartParking.Session.Tests;

public class SessionInfrastructureAndBranchTests
{
    [Fact]
    public void SessionPricingSnapshotMapper_AllBranches()
    {
        // 1. Fallback branches (non-positive minutes, negative prices, empty strings)
        var fallback = SessionPricingSnapshotMapper.FromTariff(
            graceMinutes: 0,
            roundingMinutes: -1,
            firstBlockMinutes: 0,
            firstBlockPriceVnd: -100,
            hourlyPriceVnd: -50,
            overnightFeeVnd: -10,
            extendedBlockMinutes: 0,
            extendedBlockPriceVnd: -1,
            overnightStart: "   ",
            overnightEnd: "",
            dynamicMultiplier: 0);

        Assert.Equal(SessionPricingSnapshot.Default.GraceMinutes, fallback.GraceMinutes);
        Assert.Equal(SessionPricingSnapshot.Default.RoundingMinutes, fallback.RoundingMinutes);
        Assert.Equal(1.0m, fallback.DynamicMultiplier);

        // 2. Custom valid values & dynamic multiplier branches
        var custom = SessionPricingSnapshotMapper.FromTariff(
            graceMinutes: 15,
            roundingMinutes: 30,
            firstBlockMinutes: 60,
            firstBlockPriceVnd: 20000,
            hourlyPriceVnd: 10000,
            overnightFeeVnd: 50000,
            extendedBlockMinutes: 120,
            extendedBlockPriceVnd: 15000,
            overnightStart: "22:00",
            overnightEnd: "06:00",
            dynamicMultiplier: 1.25);

        Assert.Equal(15, custom.GraceMinutes);
        Assert.Equal(1.25m, custom.DynamicMultiplier);

        // Dynamic multiplier > 1.5 clamped to 1.5
        var clamped = SessionPricingSnapshotMapper.FromTariff(15, 30, 60, 20000, 10000, 50000, 120, 15000, "22:00", "06:00", 2.0);
        Assert.Equal(1.5m, clamped.DynamicMultiplier);

        // Dynamic multiplier NaN or <= 1.0 -> 1.0
        var nanMultiplier = SessionPricingSnapshotMapper.FromTariff(15, 30, 60, 20000, 10000, 50000, 120, 15000, "22:00", "06:00", double.NaN);
        Assert.Equal(1.0m, nanMultiplier.DynamicMultiplier);
    }

    [Fact]
    public async Task SupabaseSessionImageStorage_ShouldUploadAndDownloadFiles()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"session_images_{Guid.NewGuid():N}");
        var settings = new SupabaseSessionStorageSettings
        {
            Url = "https://example.supabase.co",
            ServiceRoleKey = "secret-key",
            SessionBucket = "vehicle-images",
            LocalFallbackDirectory = tempDir
        };
        Assert.True(settings.IsConfigured);

        // Check IsConfigured negative branches
        var unconfigured1 = new SupabaseSessionStorageSettings { Url = "" };
        Assert.False(unconfigured1.IsConfigured);
        var unconfigured2 = new SupabaseSessionStorageSettings { Url = "https://your-project-id.supabase.co", ServiceRoleKey = "your-key" };
        Assert.False(unconfigured2.IsConfigured);

        var mockFactory = new Mock<IHttpClientFactory>();
        var storage = new SupabaseSessionImageStorage(
            Options.Create(settings),
            mockFactory.Object,
            NullLogger<SupabaseSessionImageStorage>.Instance);

        var sessionId = Guid.NewGuid();
        var sampleBytes = Encoding.UTF8.GetBytes("fake-jpeg-data");

        // Upload JPEG
        var pathJpg = await storage.UploadAsync(sessionId, "entry", sampleBytes, "image/jpeg");
        Assert.EndsWith(".jpg", pathJpg);

        // Upload PNG
        var pathPng = await storage.UploadAsync(sessionId, "exit", sampleBytes, "image/png");
        Assert.EndsWith(".png", pathPng);

        // Download existing file
        var downloaded = await storage.DownloadAsync(pathJpg);
        Assert.NotNull(downloaded);
        Assert.Equal(sampleBytes, downloaded.Bytes);
        Assert.Equal("image/jpeg", downloaded.ContentType);

        // Download empty / missing file
        Assert.Null(await storage.DownloadAsync(""));
        Assert.Null(await storage.DownloadAsync("nonexistent/missing.jpg"));

        // Cleanup
        try
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
        catch { }
    }

    [Fact]
    public async Task NotificationGrpcSender_ShouldCoverAllBranches()
    {
        var mockClient = new Mock<NotificationGrpc.NotificationGrpcClient>();
        var sender = new NotificationGrpcSender(mockClient.Object, NullLogger<NotificationGrpcSender>.Instance);

        var msg = new NotificationMessage(
            Guid.NewGuid(), "PARKING", "Title", "Body",
            "https://link", "REF123", "DEDUP1", true);

        // Exception caught and logged
        mockClient.Setup(c => c.SendAsync(It.IsAny<SendNotificationRequest>(), null, null, It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "Notification service down")));

        await sender.SendAsync(msg, CancellationToken.None);
    }

    [Fact]
    public async Task SessionsController_EdgeCaseBranches()
    {
        var mockSender = new Mock<ISender>();
        var controller = new SessionsController(mockSender.Object);
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        var ct = CancellationToken.None;

        // RecognizeVehicle: null or empty image throws BadRequestException
        await Assert.ThrowsAsync<BadRequestException>(() =>
            controller.RecognizeVehicle(new RecognizeVehicleRequest { Image = null }, ct));

        var emptyFileMock = new Mock<IFormFile>();
        emptyFileMock.Setup(f => f.Length).Returns(0);
        await Assert.ThrowsAsync<BadRequestException>(() =>
            controller.RecognizeVehicle(new RecognizeVehicleRequest { Image = emptyFileMock.Object }, ct));

        // LookupActiveSession: not found throws NotFoundException
        mockSender.Setup(s => s.Send(It.IsAny<EnsureLotAccessCommand>(), ct))
            .Returns(Task.CompletedTask);
        mockSender.Setup(s => s.Send(It.IsAny<GetActiveSessionByPlateQuery>(), ct))
            .ReturnsAsync((ParkingSessionDto?)null);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            controller.LookupActiveSession("51A-99999", null, Guid.NewGuid(), ct));

        // ConfirmCheckIn with FullImageDataUrl
        var dummySession = new ParkingSessionDto(
            Guid.NewGuid(), "SES-001", Guid.NewGuid(), Guid.NewGuid(), "A-01",
            "Active", "51A-12345", "12-11-2026", "10:00:00", "/img/full.jpg", null, 95.0,
            null, null, null, null, null, null, null, "0 phút", 0);

        mockSender.Setup(s => s.Send(It.IsAny<ConfirmCheckInCommand>(), ct))
            .ReturnsAsync(dummySession);

        var dataUrl = "data:image/jpeg;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes("test"));
        var checkInResult = await controller.ConfirmCheckIn(new CheckInFormRequest
        {
            LicensePlate = "51A-12345",
            AssignedSlot = "A-01",
            Confidence = 95,
            FullImageDataUrl = dataUrl,
            LotId = Guid.NewGuid()
        }, ct);
        Assert.IsType<ObjectResult>(checkInResult);

        // ConfirmCheckOut with FullImageDataUrl
        var completedSession = dummySession with { Status = "Completed", ExitLicensePlate = "51A-12345", TotalFeeVnd = 20000 };
        mockSender.Setup(s => s.Send(It.IsAny<ConfirmCheckOutCommand>(), ct))
            .ReturnsAsync(completedSession);

        var checkOutResult = await controller.ConfirmCheckOut(new CheckOutFormRequest
        {
            SessionId = dummySession.Id,
            ExitLicensePlate = "51A-12345",
            AssignedSlot = "A-01",
            Confidence = 95,
            TotalFee = 20000,
            FullImageDataUrl = dataUrl,
            LotId = Guid.NewGuid()
        }, ct);
        Assert.IsType<OkObjectResult>(checkOutResult);
    }
}
