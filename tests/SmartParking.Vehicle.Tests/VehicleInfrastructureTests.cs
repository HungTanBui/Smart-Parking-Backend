using System.Net;
using System.Text;
using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Moq.Protected;
using SmartParking.Shared.Grpc.Booking;
using SmartParking.Shared.Grpc.Identity;
using SmartParking.Shared.Grpc.Notification;
using SmartParking.Shared.Grpc.Session;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.Common.Images;
using SmartParking.Vehicle.Domain.Entities;
using SmartParking.Vehicle.Domain.Interfaces;
using SmartParking.Vehicle.Infrastructure.Notifications;
using SmartParking.Vehicle.Infrastructure.Services;
using SmartParking.Vehicle.Infrastructure.Storage;
using SmartParking.Vehicle.Infrastructure.Usage;
using Xunit;

namespace SmartParking.Vehicle.Tests;

public class VehicleInfrastructureTests
{
    [Fact]
    public void SupabaseVehicleStorageSettings_IsConfigured_Branches()
    {
        var s1 = new SupabaseVehicleStorageSettings { Url = "", ServiceRoleKey = "key" };
        s1.IsConfigured.Should().BeFalse();

        var s2 = new SupabaseVehicleStorageSettings { Url = "https://your-project-id.supabase.co", ServiceRoleKey = "key" };
        s2.IsConfigured.Should().BeFalse();

        var s3 = new SupabaseVehicleStorageSettings { Url = "https://valid.supabase.co", ServiceRoleKey = "your-key" };
        s3.IsConfigured.Should().BeFalse();

        var s4 = new SupabaseVehicleStorageSettings { Url = "https://valid.supabase.co", ServiceRoleKey = "valid-key", VehicleBucket = "" };
        s4.IsConfigured.Should().BeFalse();

        var sValid = new SupabaseVehicleStorageSettings { Url = "https://valid.supabase.co", ServiceRoleKey = "valid-key", VehicleBucket = "bucket" };
        sValid.IsConfigured.Should().BeTrue();
    }

    [Fact]
    public async Task SupabaseVehicleImageStorage_UploadDownloadDelete_Branches()
    {
        var settings = new SupabaseVehicleStorageSettings
        {
            Url = "https://valid.supabase.co",
            ServiceRoleKey = "valid-key",
            VehicleBucket = "vehicle-images"
        };

        var mockHandler = new Mock<HttpMessageHandler>();
        var httpClient = new HttpClient(mockHandler.Object);
        var mockFactory = new Mock<IHttpClientFactory>();
        mockFactory.Setup(f => f.CreateClient(SupabaseVehicleImageStorage.HttpClientName)).Returns(httpClient);

        var storage = new SupabaseVehicleImageStorage(
            Options.Create(settings), mockFactory.Object, NullLogger<SupabaseVehicleImageStorage>.Instance);

        storage.IsConfigured.Should().BeTrue();

        // 1. UploadAsync: success
        mockHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(new HttpResponseMessage(HttpStatusCode.OK));

        var vehicleId = Guid.NewGuid();
        var sampleBytes = Encoding.UTF8.GetBytes("fake-jpeg");
        var path = await storage.UploadAsync(vehicleId, sampleBytes, ImageFormat.Jpeg);
        path.Should().StartWith($"vehicles/{vehicleId:N}/");

        // UploadAsync: failure status code
        mockHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("error-body")
            });

        await Assert.ThrowsAsync<ServiceUnavailableException>(() => storage.UploadAsync(vehicleId, sampleBytes, ImageFormat.Jpeg));

        // 2. DownloadAsync: success
        var jpegBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46 };
        mockHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(jpegBytes)
            });

        var downloaded = await storage.DownloadAsync(path);
        downloaded.Should().NotBeNull();
        downloaded!.Content.Should().Equal(jpegBytes);
        downloaded.ContentType.Should().Be("image/jpeg");

        // DownloadAsync: not found (404)
        mockHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("not found")
            });

        var missing = await storage.DownloadAsync("missing/path.jpg");
        missing.Should().BeNull();

        // DownloadAsync: server error throws ServiceUnavailableException
        mockHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent("server error")
            });

        await Assert.ThrowsAsync<ServiceUnavailableException>(() => storage.DownloadAsync(path));

        // 3. DeleteAsync: success and failure
        mockHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(new HttpResponseMessage(HttpStatusCode.OK));

        await storage.DeleteAsync(path);

        mockHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("network down"));

        await storage.DeleteAsync(path); // should not throw

        // 4. NormalizeBaseUrl and IsNotFound helper branches
        SupabaseVehicleImageStorage.NormalizeBaseUrl(null).Should().BeEmpty();
        SupabaseVehicleImageStorage.NormalizeBaseUrl("not a url").Should().BeEmpty();
        SupabaseVehicleImageStorage.NormalizeBaseUrl("https://supabase.co/path/sub").Should().Be("https://supabase.co");

        SupabaseVehicleImageStorage.IsNotFound(HttpStatusCode.NotFound, "").Should().BeTrue();
        SupabaseVehicleImageStorage.IsNotFound(HttpStatusCode.BadRequest, "Object not found").Should().BeTrue();
        SupabaseVehicleImageStorage.IsNotFound(HttpStatusCode.BadRequest, "{\"statusCode\":\"404\"}").Should().BeTrue();
        SupabaseVehicleImageStorage.IsNotFound(HttpStatusCode.InternalServerError, "other").Should().BeFalse();

        // 5. Unconfigured storage throws on Upload/Download and ignores Delete
        var unconfStorage = new SupabaseVehicleImageStorage(
            Options.Create(new SupabaseVehicleStorageSettings()), mockFactory.Object, NullLogger<SupabaseVehicleImageStorage>.Instance);

        await Assert.ThrowsAsync<ServiceUnavailableException>(() => unconfStorage.UploadAsync(vehicleId, sampleBytes, ImageFormat.Jpeg));
        await Assert.ThrowsAsync<ServiceUnavailableException>(() => unconfStorage.DownloadAsync(path));
        await unconfStorage.DeleteAsync(path);
    }

    [Fact]
    public async Task IdentityUserLookupService_CoversAllBranches()
    {
        var mockClient = new Mock<IdentityGrpc.IdentityGrpcClient>();
        var service = new IdentityUserLookupService(mockClient.Object, NullLogger<IdentityUserLookupService>.Instance);
        var ct = CancellationToken.None;

        var userId = Guid.NewGuid();

        // 1. FindUserByEmailAsync: success
        var respEmail = new GetUserByIdResponse
        {
            UserId = userId.ToString(),
            Email = "test@example.com",
            FullName = "Test User",
            PhoneNumber = "0901234567",
            IsActive = true,
            Role = "Customer"
        };
        mockClient.Setup(c => c.GetUserByEmailAsync(It.IsAny<GetUserByEmailRequest>(), null, It.IsAny<DateTime?>(), ct))
            .Returns(CreateAsyncUnaryCall(respEmail));

        var user = await service.FindUserByEmailAsync("test@example.com", ct);
        user.Should().NotBeNull();
        user!.UserId.Should().Be(userId);

        // FindUserByEmailAsync: NotFound returns null
        mockClient.Setup(c => c.GetUserByEmailAsync(It.IsAny<GetUserByEmailRequest>(), null, It.IsAny<DateTime?>(), ct))
            .Throws(new RpcException(new Status(StatusCode.NotFound, "Not found")));

        var userMissing = await service.FindUserByEmailAsync("missing@example.com", ct);
        userMissing.Should().BeNull();

        // 2. FindUserByIdAsync: success
        var respId = new GetUserByIdResponse
        {
            UserId = userId.ToString(),
            Email = "test@example.com",
            FullName = "Test User",
            PhoneNumber = "",
            IsActive = true,
            Role = "Customer"
        };
        mockClient.Setup(c => c.GetUserByIdAsync(It.IsAny<GetUserByIdRequest>(), null, It.IsAny<DateTime?>(), ct))
            .Returns(CreateAsyncUnaryCall(respId));

        var userById = await service.FindUserByIdAsync(userId, ct);
        userById.Should().NotBeNull();
        userById!.PhoneNumber.Should().BeNull();

        // FindUserByIdAsync: NotFound returns null
        mockClient.Setup(c => c.GetUserByIdAsync(It.IsAny<GetUserByIdRequest>(), null, It.IsAny<DateTime?>(), ct))
            .Throws(new RpcException(new Status(StatusCode.NotFound, "Not found")));

        var userByIdMissing = await service.FindUserByIdAsync(Guid.NewGuid(), ct);
        userByIdMissing.Should().BeNull();
    }

    [Fact]
    public async Task VehicleNotificationSender_And_NoOpChecker_Branches()
    {
        // NoOpVehicleUsageChecker always returns false
        var noOp = new NoOpVehicleUsageChecker();
        (await noOp.IsInUseAsync(Guid.NewGuid())).Should().BeFalse();

        // VehicleNotificationSender
        var mockClient = new Mock<NotificationGrpc.NotificationGrpcClient>();
        var sender = new VehicleNotificationSender(mockClient.Object, NullLogger<VehicleNotificationSender>.Instance);
        var ct = CancellationToken.None;

        mockClient.Setup(c => c.SendAsync(It.IsAny<SendNotificationRequest>(), null, It.IsAny<DateTime?>(), ct))
            .Returns(CreateAsyncUnaryCall(new SendNotificationResponse()));

        await sender.SendVehicleShareGrantedNotificationAsync(Guid.NewGuid(), "Owner", "51A-123.45", Guid.NewGuid(), ct);
        await sender.SendVehicleShareRevokedNotificationAsync(Guid.NewGuid(), "Owner", "51A-123.45", Guid.NewGuid(), ct);

        // Exception caught and logged
        mockClient.Setup(c => c.SendAsync(It.IsAny<SendNotificationRequest>(), null, It.IsAny<DateTime?>(), ct))
            .Throws(new Exception("Network failure"));

        await sender.SendVehicleShareGrantedNotificationAsync(Guid.NewGuid(), "Owner", "51A-123.45", Guid.NewGuid(), ct);
        await sender.SendVehicleShareRevokedNotificationAsync(Guid.NewGuid(), "Owner", "51A-123.45", Guid.NewGuid(), ct);
    }

    [Fact]
    public async Task GrpcVehicleUsageChecker_CoversAllBranches()
    {
        var mockRepo = new Mock<IVehicleRepository>();
        var mockSession = new Mock<SessionGrpc.SessionGrpcClient>();
        var mockBooking = new Mock<BookingGrpc.BookingGrpcClient>();
        var checker = new GrpcVehicleUsageChecker(
            mockRepo.Object, mockSession.Object, mockBooking.Object, NullLogger<GrpcVehicleUsageChecker>.Instance);
        var ct = CancellationToken.None;

        var vehicleId = Guid.NewGuid();

        // 1. Vehicle not found -> false
        mockRepo.Setup(r => r.GetByIdAsync(vehicleId, ct)).ReturnsAsync((Domain.Entities.Vehicle?)null);
        (await checker.IsInUseAsync(vehicleId, ct)).Should().BeFalse();

        // 2. Vehicle has active session -> true
        var vehicle = Domain.Entities.Vehicle.Create(Guid.NewGuid(), "51H-123.45", "51H12345", "veh-51h-12345");
        mockRepo.Setup(r => r.GetByIdAsync(vehicleId, ct)).ReturnsAsync(vehicle);

        mockSession.Setup(s => s.HasActiveSessionByPlateAsync(It.IsAny<HasActiveSessionByPlateRequest>(), null, null, ct))
            .Returns(CreateAsyncUnaryCall(new HasActiveSessionByPlateResponse { HasActiveSession = true }));

        (await checker.IsInUseAsync(vehicleId, ct)).Should().BeTrue();

        // 3. Vehicle has active booking -> true
        mockSession.Setup(s => s.HasActiveSessionByPlateAsync(It.IsAny<HasActiveSessionByPlateRequest>(), null, null, ct))
            .Returns(CreateAsyncUnaryCall(new HasActiveSessionByPlateResponse { HasActiveSession = false }));

        mockBooking.Setup(b => b.HasActiveBookingByPlateAsync(It.IsAny<HasActiveBookingByPlateRequest>(), null, null, ct))
            .Returns(CreateAsyncUnaryCall(new HasActiveBookingByPlateResponse { HasActiveBooking = true }));

        (await checker.IsInUseAsync(vehicleId, ct)).Should().BeTrue();

        // 4. Vehicle neither has session nor booking -> false
        mockBooking.Setup(b => b.HasActiveBookingByPlateAsync(It.IsAny<HasActiveBookingByPlateRequest>(), null, null, ct))
            .Returns(CreateAsyncUnaryCall(new HasActiveBookingByPlateResponse { HasActiveBooking = false }));

        (await checker.IsInUseAsync(vehicleId, ct)).Should().BeFalse();

        // 5. Session RpcException propagates
        mockSession.Setup(s => s.HasActiveSessionByPlateAsync(It.IsAny<HasActiveSessionByPlateRequest>(), null, null, ct))
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "Offline")));

        await Assert.ThrowsAsync<RpcException>(() => checker.IsInUseAsync(vehicleId, ct));
    }

    private static AsyncUnaryCall<T> CreateAsyncUnaryCall<T>(T response)
    {
        return new AsyncUnaryCall<T>(
            Task.FromResult(response),
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => new Metadata(),
            () => { });
    }
}
