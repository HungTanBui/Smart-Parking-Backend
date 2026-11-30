using System.Net;
using System.Text;
using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Moq.Protected;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Services;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Session.Infrastructure.GrpcClients;
using SmartParking.Session.Infrastructure.Storage;
using SmartParking.Shared.Grpc.Booking;

namespace SmartParking.Session.Tests;

/// <summary>
/// Targeted unit tests covering remaining line and branch gaps across Session layers.
/// </summary>
public class SessionCoverageGapTests
{
    /// <summary>
    /// Verifies exception defaults and <c>ErrorField</c> getters in <see cref="NotFoundException"/>,
    /// <see cref="UnauthorizedException"/>, and <see cref="ForbiddenException"/>.
    /// </summary>
    [Fact]
    public void SessionExceptions_NullErrorCodeAndErrorFields_BehaveAsExpected()
    {
        var notFoundNullCode = new NotFoundException(null, "sessionId", "Missing");
        notFoundNullCode.ErrorCode.Should().Be(ErrorCodes.CODE_NOT_FOUND);
        notFoundNullCode.ErrorField.Should().Be("sessionId");

        var unauthorized = new UnauthorizedException("Unauth");
        unauthorized.ErrorCode.Should().Be(ErrorCodes.CODE_UNAUTHORIZED);
        unauthorized.ErrorField.Should().BeNull();

        var forbidden = new ForbiddenException("Forbidden");
        forbidden.ErrorCode.Should().Be(ErrorCodes.CODE_FORBIDDEN);
        forbidden.ErrorField.Should().BeNull();
    }

    /// <summary>
    /// Verifies all <see cref="SessionNotifications.BarrierOpened"/> trigger reason and null-parameter branches.
    /// </summary>
    [Fact]
    public void SessionNotifications_BarrierOpened_CoversNullTimestampAndMissingReservationCode()
    {
        var staffId = Guid.NewGuid();
        var lotId = Guid.NewGuid();

        var bothWithNullCode = SessionNotifications.BarrierOpened(
            staffId, lotId, "51A12345", BarrierTriggerReason.HighConfidenceAndBookingMatched, reservationCode: null, timestampUtc: null);
        bothWithNullCode.Body.Should().Contain("> 90%").And.Contain("khớp đặt chỗ");

        var bothWithCode = SessionNotifications.BarrierOpened(
            staffId, lotId, "51A12345", BarrierTriggerReason.HighConfidenceAndBookingMatched, "RES-1", DateTime.UtcNow);
        bothWithCode.Body.Should().Contain("RES-1");

        var bookingOnlyNullCode = SessionNotifications.BarrierOpened(
            staffId, lotId, "51A12345", BarrierTriggerReason.BookingMatched, reservationCode: null, timestampUtc: DateTime.UtcNow);
        bookingOnlyNullCode.Body.Should().Contain("Biển số khớp đặt chỗ");
    }

    /// <summary>
    /// Verifies default interface methods on <see cref="IPrepaidBookingLookup"/>,
    /// <see cref="NoBookingExplanation.ToEarlyBookingInfo"/>, and <see cref="PrepaidBookingLookupExtensions.ResolveEarlyTicketType"/>.
    /// </summary>
    [Fact]
    public async Task PrepaidBookingLookup_DefaultsAndEarlyTicketHelpers_CoverAllBranches()
    {
        IPrepaidBookingLookup minimal = new MinimalPrepaidBookingLookup();
        var id = Guid.NewGuid();
        var now = DateTime.UtcNow;

        (await minimal.LookupByReservationIdAsync(id)).Should().BeNull();
        (await minimal.LookupAsync("51A12345", Guid.NewGuid(), now)).Should().BeNull();
        (await minimal.CompleteReservationWithOutcomeAsync(id, Guid.NewGuid())).Should().BeNull();

        new NoBookingExplanation("TOO_EARLY", "Early").ToEarlyBookingInfo().Should().BeNull();
        new NoBookingExplanation("TOO_EARLY", "Early", ReservationId: Guid.Empty).ToEarlyBookingInfo().Should().BeNull();

        var converted = new NoBookingExplanation(
            "TOO_EARLY",
            "Early",
            ReservationId: id,
            ReservationCode: null,
            BookingType: "  ").ToEarlyBookingInfo();
        converted.Should().NotBeNull();
        converted!.ReservationCode.Should().BeEmpty();
        converted.BookingType.Should().Be("Hourly");

        ((NoBookingExplanation?)null).ResolveEarlyTicketType().Should().Be("Đặt trước");
        new NoBookingExplanation("TOO_EARLY", "Early", BookingType: "Monthly").ResolveEarlyTicketType().Should().Be("Vé tháng");
        new NoBookingExplanation("TOO_EARLY", "Early", BookingType: "Hourly").ResolveEarlyTicketType().Should().Be("Đặt trước");
        new NoBookingExplanation("TOO_EARLY", "Vé tháng chỉ được vào sớm 15 phút.", BookingType: null)
            .ResolveEarlyTicketType().Should().Be("Vé tháng");
        new NoBookingExplanation("TOO_EARLY", "Đặt trước chỉ được vào sớm 15 phút.", BookingType: null)
            .ResolveEarlyTicketType().Should().Be("Đặt trước");
        new NoBookingExplanation("TOO_EARLY", string.Empty, BookingType: null)
            .ResolveEarlyTicketType().Should().Be("Đặt trước");
    }

    /// <summary>
    /// Verifies <see cref="CheckoutSyncProcessor"/> falls back to <see cref="TimeProvider.System"/> when <c>timeProvider</c> is null.
    /// </summary>
    [Fact]
    public async Task CheckoutSyncProcessor_WithNullTimeProvider_UsesSystemClock()
    {
        var syncRepo = new Mock<ICheckoutSyncTaskRepository>();
        syncRepo.Setup(r => r.GetDueTasksAsync(It.IsAny<DateTime>(), 25, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<CheckoutSyncTask>());

        var processor = new CheckoutSyncProcessor(
            syncRepo.Object,
            Mock.Of<IParkingSessionRepository>(),
            Mock.Of<IParkingLotGrpcGateway>(),
            Mock.Of<IUnitOfWork>(),
            Mock.Of<INotificationSender>(),
            NullLogger<CheckoutSyncProcessor>.Instance,
            timeProvider: null);

        var completed = await processor.ProcessDueTasksAsync();
        completed.Should().Be(0);
    }

    /// <summary>
    /// Verifies edge branches in <see cref="CheckoutSyncTask.Create"/>, <see cref="CheckoutSyncTask.SetReservationId"/>,
    /// and <see cref="CheckoutSyncTask.RecordFailure"/>.
    /// </summary>
    [Fact]
    public void CheckoutSyncTask_EdgeBranches_HandleNoOpTasksAndFailures()
    {
        var now = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var noOp = CheckoutSyncTask.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "a1", "51A12345",
            reservationId: Guid.Empty,
            needsFeeReconciliation: false,
            needsSlotRelease: false,
            needsBookingCompletion: false,
            createdAtUtc: now);

        noOp.ReservationId.Should().BeNull();
        noOp.CompletedAtUtc.Should().Be(now);
        noOp.IsFullySynced.Should().BeTrue();

        noOp.SetReservationId(null);
        noOp.SetReservationId(Guid.Empty);
        noOp.ReservationId.Should().BeNull();

        noOp.RecordFailure("   ", now);
        noOp.LastError.Should().Be("Đồng bộ check-out thất bại tạm thời.");

        var longError = new string('E', 600);
        noOp.RecordFailure(longError, now.AddSeconds(10));
        noOp.LastError.Should().HaveLength(500);
    }

    /// <summary>
    /// Verifies <see cref="PrepaidBookingGrpcLookup.FindForStayAsync"/>, <see cref="PrepaidBookingGrpcLookup.LookupAsync"/>,
    /// and <see cref="PrepaidBookingGrpcLookup.LookupForStayAsync"/> forward correctly.
    /// </summary>
    [Fact]
    public async Task PrepaidBookingGrpcLookup_StayAndLookupOverloads_ForwardRequests()
    {
        var reservationId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var client = new Mock<BookingGrpc.BookingGrpcClient>();
        client.Setup(c => c.CheckActiveBookingForCheckInAsync(
                It.IsAny<CheckActiveBookingRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Returns(() => new AsyncUnaryCall<CheckActiveBookingResponse>(
                Task.FromResult(new CheckActiveBookingResponse
                {
                    HasActiveBooking = true,
                    ReservationId = reservationId.ToString(),
                    ReservationCode = "RES-99",
                    TotalAmount = 30_000
                }),
                Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess,
                () => new Metadata(),
                () => { }));

        var lookup = new PrepaidBookingGrpcLookup(client.Object, NullLogger<PrepaidBookingGrpcLookup>.Instance);
        var entry = DateTime.UtcNow.AddHours(-1);
        var exit = DateTime.UtcNow;

        (await lookup.FindForStayAsync("51A-12345", lotId, entry, exit))!.ReservationId.Should().Be(reservationId);
        (await lookup.LookupAsync("51A-12345", lotId, entry))!.Status.Should().Be(PrepaidLookupStatus.Found);
        (await lookup.LookupForStayAsync("51A-12345", lotId, entry, exit))!.Status.Should().Be(PrepaidLookupStatus.Found);
    }

    /// <summary>
    /// Verifies <see cref="SupabaseSessionImageStorage"/> handles invalid Supabase URLs and relative local fallback directories.
    /// </summary>
    [Fact]
    public async Task SupabaseSessionImageStorage_InvalidUrlAndRelativeFallbackDir_StoresAndReadsLocally()
    {
        var relativeDir = Path.Combine("tmp_session_images", Guid.NewGuid().ToString("N"));
        var fullExpectedDir = Path.Combine(AppContext.BaseDirectory, relativeDir);
        var settings = new SupabaseSessionStorageSettings
        {
            Url = "not-a-valid-absolute-url",
            ServiceRoleKey = "secret-key",
            SessionBucket = "vehicle-images",
            LocalFallbackDirectory = relativeDir
        };

        var factory = new Mock<IHttpClientFactory>();
        var storage = new SupabaseSessionImageStorage(
            Options.Create(settings),
            factory.Object,
            NullLogger<SupabaseSessionImageStorage>.Instance);

        try
        {
            var payload = Encoding.UTF8.GetBytes("img");
            var path = await storage.UploadAsync(Guid.NewGuid(), "entry", payload, "image/jpeg");
            var loaded = await storage.DownloadAsync(path);
            loaded.Should().NotBeNull();
            loaded!.Bytes.Should().Equal(payload);
        }
        finally
        {
            if (Directory.Exists(fullExpectedDir))
            {
                Directory.Delete(fullExpectedDir, true);
            }
        }
    }

    private sealed class MinimalPrepaidBookingLookup : IPrepaidBookingLookup
    {
        public Task<PrepaidBookingInfo?> FindAsync(string plate, Guid parkingLotId, DateTime entryTimeUtc, CancellationToken cancellationToken = default) =>
            Task.FromResult<PrepaidBookingInfo?>(null);

        public Task<PrepaidBookingInfo?> FindForStayAsync(string plate, Guid parkingLotId, DateTime entryTimeUtc, DateTime untilUtc, CancellationToken cancellationToken = default) =>
            Task.FromResult<PrepaidBookingInfo?>(null);

        public Task CompleteReservationAsync(Guid reservationId, Guid sessionId, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<string?> ExplainNoBookingAsync(string plate, Guid parkingLotId, DateTime atUtc, CancellationToken cancellationToken = default) =>
            Task.FromResult<string?>(null);
    }
}
