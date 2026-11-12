using System.Net;
using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Grpc.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SmartParking.Parking.API.Controllers.Base;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.API.Middlewares;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Infrastructure.ExternalServices.GoogleMaps;
using SmartParking.Parking.Infrastructure.ExternalServices.GoongMaps;
using Microsoft.Extensions.Configuration;
using SmartParking.Parking.API.Grpc;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.Common.Text;
using SmartParking.Parking.Domain.Services;
using SmartParking.Parking.Application.Features.FaceEnrollment;
using SmartParking.Parking.Application.Features.ParkingStructure.Common;
using SmartParking.Parking.Application.Features.Shifts;
using SmartParking.Parking.Application.Features.StaffAttendance;
using Xunit;

namespace SmartParking.Parking.Tests;

public class ParkingDeepBranchCoverageTests
{
    [Fact]
    public void Attendance_DomainBranchScenarios_Covered()
    {
        var shiftAssignmentId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var staffUserId = Guid.NewGuid();

        // 1. Argument validation on Create
        Assert.Throws<ArgumentException>(() =>
            Attendance.Create(Guid.Empty, lotId, staffUserId, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() =>
            Attendance.Create(shiftAssignmentId, Guid.Empty, staffUserId, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() =>
            Attendance.Create(shiftAssignmentId, lotId, Guid.Empty, DateTimeOffset.UtcNow));

        var attendance = Attendance.Create(shiftAssignmentId, lotId, staffUserId, DateTimeOffset.UtcNow);
        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.PendingReview);

        // 2. ClockIn AutoApproved: inside geofence and FaceMatched
        attendance.ClockIn(DateTimeOffset.UtcNow, 10.5m, 106.5m, 15.0, false, FaceCheck.Matched, 0.95);
        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.AutoApproved);

        // ClockIn PendingReview: outside geofence
        attendance.ClockIn(DateTimeOffset.UtcNow, 10.5m, 106.5m, 150.0, true, FaceCheck.Matched, 0.95);
        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.PendingReview);

        // ClockIn PendingReview: face not matched (Mismatch)
        attendance.ClockIn(DateTimeOffset.UtcNow, 10.5m, 106.5m, 10.0, false, FaceCheck.Mismatch, 0.4);
        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.PendingReview);

        // 3. ClockOut
        // Inside geofence and matched: doesn't degrade AutoApproved
        attendance.ClockIn(DateTimeOffset.UtcNow, 10.5m, 106.5m, 15.0, false, FaceCheck.Matched, 0.95);
        attendance.ClockOut(DateTimeOffset.UtcNow.AddHours(8), 10.5m, 106.5m, 15.0, false, FaceCheck.Matched, 0.95);
        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.AutoApproved);

        // ClockOut outside geofence: degrades to PendingReview
        attendance.ClockOut(DateTimeOffset.UtcNow.AddHours(8), 10.5m, 106.5m, 200.0, true, FaceCheck.Matched, 0.95);
        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.PendingReview);

        // 4. Approve and MarkPending
        var reviewerId = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => attendance.Approve(Guid.Empty, DateTimeOffset.UtcNow, null));
        Assert.Throws<ArgumentException>(() => attendance.Approve(reviewerId, DateTimeOffset.UtcNow, new string('x', 501)));

        attendance.Approve(reviewerId, DateTimeOffset.UtcNow, "Approved by manager");
        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.Approved);

        attendance.MarkPending(DateTimeOffset.UtcNow);
        attendance.ReviewStatus.Should().Be(AttendanceReviewStatus.PendingReview);

        // 5. SetTimes
        var now = DateTimeOffset.UtcNow;
        Assert.Throws<ArgumentException>(() => attendance.SetTimes(now.AddHours(5), now, now));
        attendance.SetTimes(now.AddMinutes(-30), now.AddHours(8), now);
        attendance.ClockInAt.Should().NotBeNull();
        attendance.ClockOutAt.Should().NotBeNull();
    }

    [Fact]
    public void AttendanceCorrection_DomainBranchScenarios_Covered()
    {
        var shiftAssignmentId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var staffUserId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        // 1. Argument validation on Create
        Assert.Throws<ArgumentException>(() =>
            AttendanceCorrection.Create(Guid.Empty, staffUserId, lotId, now, now.AddHours(4), "Valid reason", now));
        Assert.Throws<ArgumentException>(() =>
            AttendanceCorrection.Create(shiftAssignmentId, Guid.Empty, lotId, now, now.AddHours(4), "Valid reason", now));
        Assert.Throws<ArgumentException>(() =>
            AttendanceCorrection.Create(shiftAssignmentId, staffUserId, Guid.Empty, now, now.AddHours(4), "Valid reason", now));

        // Neither clockin nor clockout provided
        Assert.Throws<ArgumentException>(() =>
            AttendanceCorrection.Create(shiftAssignmentId, staffUserId, lotId, null, null, "Valid reason", now));

        // Clockin after clockout
        Assert.Throws<ArgumentException>(() =>
            AttendanceCorrection.Create(shiftAssignmentId, staffUserId, lotId, now.AddHours(5), now, "Valid reason", now));

        // Reason too short or too long
        Assert.Throws<ArgumentException>(() =>
            AttendanceCorrection.Create(shiftAssignmentId, staffUserId, lotId, now, now.AddHours(4), "abc", now));
        Assert.Throws<ArgumentException>(() =>
            AttendanceCorrection.Create(shiftAssignmentId, staffUserId, lotId, now, now.AddHours(4), new string('x', 501), now));

        // 2. Valid creation and review transitions
        var correction = AttendanceCorrection.Create(shiftAssignmentId, staffUserId, lotId, now, now.AddHours(4), "Corrected timestamp", now);
        correction.Status.Should().Be(CorrectionStatus.Pending);

        var reviewerId = Guid.NewGuid();
        correction.Approve(reviewerId, now.AddHours(1), "Looks good");
        correction.Status.Should().Be(CorrectionStatus.Approved);

        var correction2 = AttendanceCorrection.Create(shiftAssignmentId, staffUserId, lotId, now, now.AddHours(4), "Another timestamp", now);
        correction2.Reject(reviewerId, now.AddHours(1), "Rejected invalid attendance proof");
        correction2.Status.Should().Be(CorrectionStatus.Rejected);
    }

    [Fact]
    public void AttendanceChangeLog_DomainBranchScenarios_Covered()
    {
        var shiftAssignmentId = Guid.NewGuid();
        var changerId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        Assert.Throws<ArgumentException>(() =>
            AttendanceChangeLog.Create(Guid.Empty, changerId, now, null, null, now, now.AddHours(4), "Valid reason", AttendanceChangeSource.ManagerEdit));
        Assert.Throws<ArgumentException>(() =>
            AttendanceChangeLog.Create(shiftAssignmentId, Guid.Empty, now, null, null, now, now.AddHours(4), "Valid reason", AttendanceChangeSource.ManagerEdit));
        Assert.Throws<ArgumentException>(() =>
            AttendanceChangeLog.Create(shiftAssignmentId, changerId, now, null, null, now, now.AddHours(4), "bad", AttendanceChangeSource.ManagerEdit));

        var log = AttendanceChangeLog.Create(shiftAssignmentId, changerId, now, null, null, now, now.AddHours(4), "Valid Reason", AttendanceChangeSource.ManagerEdit);
        log.Reason.Should().Be("Valid Reason");
    }

    [Fact]
    public void AttendancePeriodLock_DomainBranchScenarios_Covered()
    {
        var lotId = Guid.NewGuid();
        var from = new DateOnly(2026, 1, 1);
        var to = new DateOnly(2026, 1, 31);
        var user = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() =>
            AttendancePeriodLock.Create(Guid.Empty, from, to, user, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() =>
            AttendancePeriodLock.Create(lotId, from, to, Guid.Empty, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() =>
            AttendancePeriodLock.Create(lotId, to, from, user, DateTimeOffset.UtcNow)); // inverted range (< 1 day)
        Assert.Throws<ArgumentException>(() =>
            AttendancePeriodLock.Create(lotId, from, from.AddDays(70), user, DateTimeOffset.UtcNow)); // > 62 days

        var periodLock = AttendancePeriodLock.Create(lotId, from, to, user, DateTimeOffset.UtcNow);
        periodLock.ParkingLotId.Should().Be(lotId);
        periodLock.FromDate.Should().Be(from);
        periodLock.ToDate.Should().Be(to);
        periodLock.LockedBy.Should().Be(user);
    }

    [Fact]
    public void ShiftAssignment_DomainBranchScenarios_Covered()
    {
        var lotId = Guid.NewGuid();
        var position = LotPosition.Create(lotId, "Pos 1", 1, DateTimeOffset.UtcNow);
        var shift = Shift.Create(lotId, "Morning", new TimeOnly(6, 0), new TimeOnly(14, 0), 30, null, DateTimeOffset.UtcNow);

        var staffId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var workDate = new DateOnly(2026, 5, 1);

        // Mismatched lot between position and shift
        var otherLotPosition = LotPosition.Create(Guid.NewGuid(), "Pos Other", 2, DateTimeOffset.UtcNow);
        Assert.Throws<ArgumentException>(() =>
            ShiftAssignment.Create(shift, staffId, workDate, otherLotPosition, null, managerId, DateTimeOffset.UtcNow));

        // Empty staffId or managerId
        Assert.Throws<ArgumentException>(() =>
            ShiftAssignment.Create(shift, Guid.Empty, workDate, position, null, managerId, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() =>
            ShiftAssignment.Create(shift, staffId, workDate, position, null, Guid.Empty, DateTimeOffset.UtcNow));

        // Long note
        Assert.Throws<ArgumentException>(() =>
            ShiftAssignment.Create(shift, staffId, workDate, position, new string('z', 501), managerId, DateTimeOffset.UtcNow));

        // Valid assignment
        var assignment = ShiftAssignment.Create(shift, staffId, workDate, position, "Normal note", managerId, DateTimeOffset.UtcNow);
        assignment.PositionName.Should().Be("Pos 1");
        assignment.Note.Should().Be("Normal note");
    }

    [Fact]
    public void ParkingSlot_SafetySwitch_And_StatusBranches()
    {
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        var slot = ParkingSlot.Create(lotId, floorId, zoneId, "F1-S01", 1, 0f, 0f, 0f, 0f, SlotType.Standard, false, SlotStatus.Available);

        // 1. Available to Maintenance directly (no safety switch needed)
        slot.ApplyAdminStatus(SlotStatus.Maintenance, false, out var prev1, out var armed1);
        slot.Status.Should().Be(SlotStatus.Maintenance);
        prev1.Should().Be(SlotStatus.Available);
        armed1.Should().BeFalse();

        // 2. Set slot to Occupied
        slot.UpdateStatus(SlotStatus.Occupied, "30A-99999");
        slot.Status.Should().Be(SlotStatus.Occupied);

        // 3. Safety Switch Armed: Occupied slot target is Maintenance with applySafetySwitch = true
        slot.ApplyAdminStatus(SlotStatus.Maintenance, true, out var prev2, out var armed2);
        slot.Status.Should().Be(SlotStatus.Occupied); // remains Occupied until vehicle departs
        slot.PendingStatus.Should().Be(SlotStatus.Maintenance);
        armed2.Should().BeTrue();

        // 4. Override Safety Switch: Occupied slot target is Maintenance with applySafetySwitch = false
        slot.ApplyAdminStatus(SlotStatus.Maintenance, false, out var prev3, out var armed3);
        slot.Status.Should().Be(SlotStatus.Maintenance);
        slot.PendingStatus.Should().BeNull();
        armed3.Should().BeFalse();

        // 5. UpdateAttributes, SetPendingStatus, Delete, MarkAsMaintenance
        slot.SetPendingStatus(SlotStatus.Reserved);
        slot.PendingStatus.Should().Be(SlotStatus.Reserved);

        slot.Delete(Guid.NewGuid());
        slot.IsActive.Should().BeFalse();

        slot.MarkAsMaintenance();
        slot.Status.Should().Be(SlotStatus.Maintenance);

        // UpdateLayout with nulls vs non-nulls
        slot.UpdateLayout(SlotType.VIP, true, null, null, null, null, null, null, null, null, null);
        slot.UpdateLayout(SlotType.EV, false, 1f, 2f, 3f, 90f, 1, 2, "horizontal", 3.0f, 6.0f);
        slot.UpdateLayout(SlotType.Standard, false, 1f, 2f, 3f, 90f, 1, 2, "", -1f, -1f);

        ParkingSlot.EffectiveStatus(SlotStatus.Available, FloorStatus.Maintenance).Should().Be(SlotStatus.Maintenance);
        ParkingSlot.EffectiveStatus(SlotStatus.Occupied, FloorStatus.Maintenance).Should().Be(SlotStatus.Occupied);
        ParkingSlot.EffectiveStatus(SlotStatus.Available, FloorStatus.Open).Should().Be(SlotStatus.Available);

        var h1 = SlotStatusHistory.Create(Guid.NewGuid(), SlotStatus.Available, SlotStatus.Occupied, null, null, null);
        h1.ChangedReason.Should().BeNull();
        var h2 = SlotStatusHistory.Create(Guid.NewGuid(), SlotStatus.Available, SlotStatus.Occupied, "Reason", "Admin", "30A-12345");
        h2.PlateNumber.Should().Be("30A-12345");

        var overnightShift = Shift.Create(lotId, "Night", new TimeOnly(22, 0), new TimeOnly(6, 0), 0, null, DateTimeOffset.UtcNow);
        overnightShift.IsOvernight.Should().BeTrue();
        overnightShift.Update("Night Updated", new TimeOnly(22, 0), new TimeOnly(6, 0), 30, new TimeOnly(2, 0));
        overnightShift.Deactivate();
        overnightShift.IsActive.Should().BeFalse();
    }

    [Fact]
    public void FaceEnrollment_DomainBranchScenarios_Covered()
    {
        var staffId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        Assert.Throws<ArgumentException>(() =>
            FaceEnrollment.Create(Guid.Empty, "encrypted-template", "photos", now, now));
        Assert.Throws<ArgumentException>(() =>
            FaceEnrollment.Create(staffId, "", "photos", now, now));

        var enrollment = FaceEnrollment.Create(staffId, "encrypted-template", "photos", now, now);
        enrollment.StaffUserId.Should().Be(staffId);
        enrollment.Status.Should().Be(FaceEnrollmentStatus.PendingApproval);
        enrollment.EncryptedTemplate.Should().Be("encrypted-template");
        enrollment.EncryptedPhotos.Should().Be("photos");

        var reviewerId = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => enrollment.Reject(Guid.Empty, now, "Invalid"));
        Assert.Throws<ArgumentException>(() => enrollment.Reject(reviewerId, now, ""));

        enrollment.Approve(reviewerId, now);
        enrollment.Status.Should().Be(FaceEnrollmentStatus.Approved);
        enrollment.EncryptedPhotos.Should().BeNull();

        var enrollment2 = FaceEnrollment.Create(staffId, "template2", null, now, now);
        enrollment2.Reject(reviewerId, now, "Photo is blurry");
        enrollment2.Status.Should().Be(FaceEnrollmentStatus.Rejected);
        enrollment2.RejectReason.Should().Be("Photo is blurry");

        enrollment.Revoke(now);
        enrollment.Status.Should().Be(FaceEnrollmentStatus.Revoked);
        enrollment.EncryptedTemplate.Should().BeNull();
    }

    [Fact]
    public async Task GoongMapsService_AllBranches_Covered()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var options = Options.Create(new GoongMapsOptions
        {
            ApiKey = "goong-api-key",
            BaseUrl = "https://rsapi.goong.io/DistanceMatrix"
        });

        // 1. Identical coordinates (< 10m) returns 0 distance immediately
        var service1 = new GoongMapsService(new HttpClient(), options, cache, NullLogger<GoongMapsService>.Instance);
        var resIdentical = await service1.GetTravelEstimateAsync(10.762622, 106.660172, 10.762622, 106.660172);
        resIdentical.Distance.Meters.Should().Be(0);
        resIdentical.IsFallback.Should().BeFalse();

        // 2. Cache Hit branch: pre-populate cache
        var cacheKey = $"parking:eta:goong:10.763:106.66:10.8:106.7:driving";
        var cachedDto = new TravelEstimateDto
        {
            OriginCoordinates = new CoordinatesDto(10.763, 106.66),
            DestinationCoordinates = new CoordinatesDto(10.8, 106.7),
            OriginAddress = "Origin",
            DestinationAddress = "Dest",
            Distance = new DistanceDto(5000, "5 km"),
            Duration = new DurationDto(600, "10 min"),
            TravelMode = "driving",
            Status = "OK",
            IsFallback = false,
            CalculatedAt = DateTime.UtcNow
        };
        cache.Set(cacheKey, cachedDto);

        var resCached = await service1.GetTravelEstimateAsync(10.763, 106.66, 10.8, 106.7, "driving");
        resCached.Distance.Meters.Should().Be(5000);

        // 3. Missing ApiKey branch -> falls back
        var optionsEmptyKey = Options.Create(new GoongMapsOptions { ApiKey = "", BaseUrl = "https://rsapi.goong.io" });
        var serviceEmptyKey = new GoongMapsService(new HttpClient(), optionsEmptyKey, cache, NullLogger<GoongMapsService>.Instance);
        var resFallbackKey = await serviceEmptyKey.GetTravelEstimateAsync(10.1, 106.1, 10.2, 106.2, "driving");
        resFallbackKey.IsFallback.Should().BeTrue();

        // 4. Unsupported mode (e.g. walking) -> falls back
        var resWalking = await service1.GetTravelEstimateAsync(10.1, 106.1, 10.2, 106.2, "walking");
        resWalking.IsFallback.Should().BeTrue();

        // 5. Successful API call
        var fakeHandler = new FakeMapHttpHandler();
        var client = new HttpClient(fakeHandler);
        var serviceHttp = new GoongMapsService(client, options, cache, NullLogger<GoongMapsService>.Instance);

        fakeHandler.ResponseJson = """
        {
            "rows": [
                {
                    "elements": [
                        {
                            "status": "OK",
                            "distance": { "text": "3.5 km", "value": 3500 },
                            "duration": { "text": "8 phút", "value": 480 }
                        }
                    ]
                }
            ]
        }
        """;
        var resOk = await serviceHttp.GetTravelEstimateAsync(10.3, 106.3, 10.4, 106.4, "driving");
        resOk.IsFallback.Should().BeFalse();
        resOk.Distance.Meters.Should().Be(3500);

        // 6. API returns non-OK element status -> falls back
        fakeHandler.ResponseJson = """
        {
            "rows": [
                {
                    "elements": [
                        { "status": "ZERO_RESULTS" }
                    ]
                }
            ]
        }
        """;
        var resZero = await serviceHttp.GetTravelEstimateAsync(10.4, 106.4, 10.5, 106.5, "driving");
        resZero.IsFallback.Should().BeTrue();

        // 7. API returns 500 server error -> falls back + modes
        fakeHandler.StatusCode = HttpStatusCode.InternalServerError;
        var res500 = await serviceHttp.GetTravelEstimateAsync(10.5, 106.5, 10.6, 106.6, "driving");
        res500.IsFallback.Should().BeTrue();
        await serviceHttp.GetTravelEstimateAsync(10.51, 106.51, 10.61, 106.61, "motorcycle");
        await serviceHttp.GetTravelEstimateAsync(10.52, 106.52, 10.62, 106.62, "bicycling");
        await serviceHttp.GetTravelEstimateAsync(10.53, 106.53, 10.63, 106.63, "transit");
        await serviceHttp.GetTravelEstimateAsync(10.54, 106.54, 10.64, 106.64, "");

        // 8. EnableFallback = false -> throws InvalidOperationException
        var noFallbackOpts = Options.Create(new GoongMapsOptions { ApiKey = "key", EnableFallback = false, BaseUrl = "https://rsapi.goong.io/DistanceMatrix" });
        var serviceNoFb = new GoongMapsService(new HttpClient(fakeHandler), noFallbackOpts, cache, NullLogger<GoongMapsService>.Instance);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            serviceNoFb.GetTravelEstimateAsync(10.7, 106.7, 10.8, 106.8, "driving"));
    }

    [Fact]
    public async Task GoogleMapsService_AllBranches_Covered()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var options = Options.Create(new GoogleMapsOptions
        {
            ApiKey = "google-api-key",
            BaseUrl = "https://maps.googleapis.com/maps/api/distancematrix/json"
        });

        // 1. Identical coordinates (< 10m)
        var service1 = new GoogleMapsService(new HttpClient(), options, cache, NullLogger<GoogleMapsService>.Instance);
        var resIdentical = await service1.GetTravelEstimateAsync(10.762622, 106.660172, 10.762622, 106.660172);
        resIdentical.Distance.Meters.Should().Be(0);

        // 2. Cache Hit
        var cacheKey = $"parking:eta:10.763:106.66:10.8:106.7:driving";
        var cachedDto = new TravelEstimateDto
        {
            OriginCoordinates = new CoordinatesDto(10.763, 106.66),
            DestinationCoordinates = new CoordinatesDto(10.8, 106.7),
            OriginAddress = "Origin",
            DestinationAddress = "Dest",
            Distance = new DistanceDto(4200, "4.2 km"),
            Duration = new DurationDto(500, "8 min"),
            TravelMode = "driving",
            Status = "OK",
            IsFallback = false,
            CalculatedAt = DateTime.UtcNow
        };
        cache.Set(cacheKey, cachedDto);

        var resCached = await service1.GetTravelEstimateAsync(10.763, 106.66, 10.8, 106.7, "driving");
        resCached.Distance.Meters.Should().Be(4200);

        // 3. Empty API key -> Fallback
        var optionsEmpty = Options.Create(new GoogleMapsOptions { ApiKey = "" });
        var serviceEmpty = new GoogleMapsService(new HttpClient(), optionsEmpty, cache, NullLogger<GoogleMapsService>.Instance);
        var resFallback = await serviceEmpty.GetTravelEstimateAsync(10.1, 106.1, 10.2, 106.2, "driving");
        resFallback.IsFallback.Should().BeTrue();

        // 4. HTTP response OK
        var fakeHandler = new FakeMapHttpHandler();
        var serviceHttp = new GoogleMapsService(new HttpClient(fakeHandler), options, cache, NullLogger<GoogleMapsService>.Instance);

        fakeHandler.ResponseJson = """
        {
            "status": "OK",
            "origin_addresses": [ "Origin Address" ],
            "destination_addresses": [ "Dest Address" ],
            "rows": [
                {
                    "elements": [
                        {
                            "status": "OK",
                            "distance": { "text": "6.0 km", "value": 6000 },
                            "duration": { "text": "12 mins", "value": 720 },
                            "duration_in_traffic": { "text": "14 mins", "value": 840 }
                        }
                    ]
                }
            ]
        }
        """;
        var resGoogleOk = await serviceHttp.GetTravelEstimateAsync(10.3, 106.3, 10.4, 106.4, "driving");
        resGoogleOk.IsFallback.Should().BeFalse();
        resGoogleOk.Distance.Meters.Should().Be(6000);

        // 5. HTTP response non-OK status + modes
        fakeHandler.ResponseJson = """{ "status": "REQUEST_DENIED" }""";
        var resGoogleFail = await serviceHttp.GetTravelEstimateAsync(10.4, 106.4, 10.5, 106.5, "walking");
        resGoogleFail.IsFallback.Should().BeTrue();
        await serviceHttp.GetTravelEstimateAsync(10.41, 106.41, 10.51, 106.51, "bicycling");
        await serviceHttp.GetTravelEstimateAsync(10.42, 106.42, 10.52, 106.52, "transit");
        await serviceHttp.GetTravelEstimateAsync(10.43, 106.43, 10.53, 106.53, "motorcycle");
        await serviceHttp.GetTravelEstimateAsync(10.44, 106.44, 10.54, 106.54, "");

        // 6. HTTP 500 + EnableFallback = false -> throws InvalidOperationException
        fakeHandler.StatusCode = HttpStatusCode.InternalServerError;
        var res500Fallback = await serviceHttp.GetTravelEstimateAsync(10.5, 106.5, 10.6, 106.6, "driving");
        res500Fallback.IsFallback.Should().BeTrue();

        var noFallbackOptions = Options.Create(new GoogleMapsOptions { ApiKey = "key", EnableFallback = false, BaseUrl = "https://maps.googleapis.com" });
        var serviceNoFallback = new GoogleMapsService(new HttpClient(fakeHandler), noFallbackOptions, cache, NullLogger<GoogleMapsService>.Instance);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            serviceNoFallback.GetTravelEstimateAsync(10.6, 106.6, 10.7, 106.7, "driving"));
    }

    [Fact]
    public async Task SignalRLotStatusChangedNotifier_AllMethods_Covered()
    {
        var mockHubContext = new Mock<IHubContext<ParkingHub, IParkingHubClient>>();
        var mockClients = new Mock<IHubClients<IParkingHubClient>>();
        var mockClientProxy = new Mock<IParkingHubClient>();

        mockHubContext.Setup(h => h.Clients).Returns(mockClients.Object);
        mockClients.Setup(c => c.All).Returns(mockClientProxy.Object);
        mockClients.Setup(c => c.Group(It.IsAny<string>())).Returns(mockClientProxy.Object);

        var notifier = new SignalRLotStatusChangedNotifier(mockHubContext.Object);

        var slot = ParkingSlot.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "F1-S01", 1, 0, 0, 0, 0, SlotType.Standard);
        var slotDto = ParkingSlotDto.From(slot);

        var change = new LotStatusChange(Guid.NewGuid(), ParkingLotStatus.Open, ParkingLotStatus.Closed, true, true, null, Guid.NewGuid(), DateTime.UtcNow);

        await notifier.NotifyAsync(change);
        await notifier.NotifySlotStatusChangedAsync(slotDto);
        await notifier.NotifySlotsBatchUpdatedAsync(Guid.NewGuid(), Guid.NewGuid(), new[] { slotDto });
        await notifier.NotifyFloorStatusChangedAsync(Guid.NewGuid(), new[] { slotDto }, 5, 20);
        await notifier.NotifyFloorLayoutUpdatedAsync(Guid.NewGuid(), Guid.NewGuid());
        await notifier.NotifyStaffAssignmentChangedAsync(new StaffAssignmentChangedNotice(Guid.NewGuid(), Guid.NewGuid(), "Lot A", "LOT-A", "test", DateTimeOffset.UtcNow), broadcastToAll: true);
        await notifier.NotifyStaffAssignmentChangedAsync(new StaffAssignmentChangedNotice(Guid.NewGuid(), Guid.NewGuid(), "Lot A", "LOT-A", "test", DateTimeOffset.UtcNow), broadcastToAll: false);

        mockClientProxy.Verify(p => p.SlotStatusChanged(It.IsAny<ParkingSlotDto>()), Times.AtLeastOnce);
        mockClientProxy.Verify(p => p.SlotsBatchUpdated(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<IReadOnlyList<ParkingSlotDto>>()), Times.AtLeastOnce);
    }

    [Fact]
    public async Task ExceptionHandlingMiddleware_AllExecutionPaths_Covered()
    {
        // 1. InvokeAsync(context, next) without exception
        var middleware = new ExceptionHandlingMiddleware();
        var context1 = new DefaultHttpContext();
        var called = false;
        await middleware.InvokeAsync(context1, ctx => { called = true; return Task.CompletedTask; });
        called.Should().BeTrue();

        // 2. InvokeAsync(context, next) catching exception
        var context2 = new DefaultHttpContext();
        context2.Response.Body = new System.IO.MemoryStream();
        await middleware.InvokeAsync(context2, ctx => throw new KeyNotFoundException("Missing record"));
        context2.Response.StatusCode.Should().Be(StatusCodes.Status404NotFound);

        // 3. InvokeAsync(context) with _next == null
        var context3 = new DefaultHttpContext();
        await middleware.InvokeAsync(context3);

        // 4. InvokeAsync(context) with _next != null
        var mockLogger = new Mock<Microsoft.Extensions.Logging.ILogger<ExceptionHandlingMiddleware>>();
        var middlewareWithNext = new ExceptionHandlingMiddleware(ctx => throw new InvalidOperationException("Fail"), mockLogger.Object);
        var context4 = new DefaultHttpContext();
        context4.Response.Body = new System.IO.MemoryStream();
        await middlewareWithNext.InvokeAsync(context4);
        context4.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
    }

    [Fact]
    public void ManagerAttendanceRules_AllBranches_Covered()
    {
        var now = DateTimeOffset.UtcNow;
        var d1 = new DateOnly(2026, 5, 1);
        var d2 = new DateOnly(2026, 5, 10);

        // ResolveDateRange
        var r1 = ManagerAttendanceRules.ResolveDateRange(d1, d2, now);
        r1.From.Should().Be(d1);
        r1.To.Should().Be(d2);

        var r2 = ManagerAttendanceRules.ResolveDateRange(d1, null, now);
        r2.From.Should().Be(d1);
        r2.To.Should().Be(d1.AddDays(6));

        var r3 = ManagerAttendanceRules.ResolveDateRange(null, d2, now);
        r3.From.Should().Be(d2.AddDays(-6));
        r3.To.Should().Be(d2);

        var r4 = ManagerAttendanceRules.ResolveDateRange(null, null, now);
        r4.From.DayOfWeek.Should().Be(DayOfWeek.Monday);

        // ValidateEditableTimes
        var shift = Shift.Create(Guid.NewGuid(), "Morning", new TimeOnly(8, 0), new TimeOnly(17, 0), 60, null, now);
        var pos = LotPosition.Create(shift.ParkingLotId, "Gate", 1, now);
        var assignment = ShiftAssignment.Create(shift, Guid.NewGuid(), new DateOnly(2026, 5, 1), pos, null, Guid.NewGuid(), now);

        // Neither provided -> throws
        Assert.Throws<BusinessRuleException>(() =>
            ManagerAttendanceRules.ValidateEditableTimes(assignment, null, null));

        // clockIn out of bounds
        Assert.Throws<BusinessRuleException>(() =>
            ManagerAttendanceRules.ValidateEditableTimes(assignment, assignment.StartsAt.AddHours(-3), null));
        Assert.Throws<BusinessRuleException>(() =>
            ManagerAttendanceRules.ValidateEditableTimes(assignment, assignment.EndsAt.AddHours(5), null));

        // clockOut out of bounds
        Assert.Throws<BusinessRuleException>(() =>
            ManagerAttendanceRules.ValidateEditableTimes(assignment, null, assignment.StartsAt.AddHours(-3)));
        Assert.Throws<BusinessRuleException>(() =>
            ManagerAttendanceRules.ValidateEditableTimes(assignment, null, assignment.EndsAt.AddHours(5)));

        // clockIn > clockOut
        Assert.Throws<BusinessRuleException>(() =>
            ManagerAttendanceRules.ValidateEditableTimes(assignment, assignment.StartsAt.AddHours(2), assignment.StartsAt.AddHours(1)));

        // valid calls
        ManagerAttendanceRules.ValidateEditableTimes(assignment, assignment.StartsAt, null);
        ManagerAttendanceRules.ValidateEditableTimes(assignment, null, assignment.EndsAt);
        ManagerAttendanceRules.ValidateEditableTimes(assignment, assignment.StartsAt, assignment.EndsAt);
    }

    [Fact]
    public async Task StaffAttendanceSupport_AllBranches_Covered()
    {
        var d1 = new DateOnly(2026, 5, 1);
        var d2 = new DateOnly(2026, 5, 7);

        // ResolveRange
        var r1 = StaffAttendanceSupport.ResolveRange(d1, d2, d1, d2);
        r1.From.Should().Be(d1);
        var r2 = StaffAttendanceSupport.ResolveRange(d1, null, d1, d2);
        r2.To.Should().Be(d1.AddDays(6));
        var r3 = StaffAttendanceSupport.ResolveRange(null, d2, d1, d2);
        r3.From.Should().Be(d2.AddDays(-6));
        var r4 = StaffAttendanceSupport.ResolveRange(null, null, d1, d2);
        r4.From.Should().Be(d1);

        // CalculateGeofence
        var lot = ParkingLot.Create("test-lot", "Test Lot", "123 St");
        lot.UpdateCoordinates(10.762m, 106.660m);
        var resDisabled = StaffAttendanceSupport.CalculateGeofence(false, lot, 10.762m, 106.660m);
        resDisabled.DistanceMeters.Should().BeNull();
        resDisabled.OutsideGeofence.Should().BeFalse();

        var resNullCoords = StaffAttendanceSupport.CalculateGeofence(true, lot, null, null);
        resNullCoords.OutsideGeofence.Should().BeTrue();

        var resInside = StaffAttendanceSupport.CalculateGeofence(true, lot, 10.762m, 106.660m);
        resInside.OutsideGeofence.Should().BeFalse();

        var resFar = StaffAttendanceSupport.CalculateGeofence(true, lot, 11.0m, 107.0m);
        resFar.OutsideGeofence.Should().BeTrue();

        // VerifyFaceAsync
        var mockVerifier = new Mock<IFaceVerifier>();
        var nullResult = await StaffAttendanceSupport.VerifyFaceAsync(mockVerifier.Object, Guid.NewGuid(), null, null, NullLogger.Instance, CancellationToken.None);
        nullResult.Result.Should().Be(FaceCheck.NotChecked);

        mockVerifier.Setup(v => v.VerifyAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("API Down"));
        var unavailableResult = await StaffAttendanceSupport.VerifyFaceAsync(mockVerifier.Object, Guid.NewGuid(), new[] { "data:image/png;base64,AAAA" }, null, NullLogger.Instance, CancellationToken.None);
        unavailableResult.Result.Should().Be(FaceCheck.Unavailable);
    }

    [Fact]
    public void FaceImageRules_AllBranches_Covered()
    {
        FaceImageRules.IsValidChallenge(null).Should().BeTrue();
        FaceImageRules.IsValidChallenge("turnLeft").Should().BeTrue();
        FaceImageRules.IsValidChallenge("turnRight").Should().BeTrue();
        FaceImageRules.IsValidChallenge("blink").Should().BeFalse();

        FaceImageRules.IsSmallEnough(null).Should().BeFalse();
        FaceImageRules.IsSmallEnough("").Should().BeFalse();
        FaceImageRules.IsSmallEnough("data:image/png;base64,AAAA").Should().BeTrue();
        FaceImageRules.IsSmallEnough("AAAA").Should().BeTrue();
        FaceImageRules.IsSmallEnough(new string('A', 3_000_000)).Should().BeFalse();
    }

    [Fact]
    public void StructureRules_AllBranches_Covered()
    {
        StructureRules.SlotCode("", "A", 1).Should().Be("A01");
        StructureRules.SlotCode("F1", "A", 1).Should().Be("F1-A01");

        StructureRules.SlotCodePrefix("", "A").Should().Be("A");
        StructureRules.SlotCodePrefix("F1", "A").Should().Be("F1-A");

        StructureRules.HighestUsedNumber(new[] { "F1-A01", "F1-A15", "F1-B02", "other" }, "F1-A").Should().Be(15);
        StructureRules.HighestUsedNumber(Array.Empty<string>(), "F1-A").Should().Be(0);

        StructureRules.DefaultSlotPrefix(0).Should().Be("G");
        StructureRules.DefaultSlotPrefix(-2).Should().Be("B2");
        StructureRules.DefaultSlotPrefix(3).Should().Be("3");

        StructureRules.DefaultShortName(0).Should().Be("G");
        StructureRules.DefaultShortName(-1).Should().Be("B1");
        StructureRules.DefaultShortName(2).Should().Be("F2");

        StructureRules.IsValidCodePart(null).Should().BeFalse();
        StructureRules.IsValidCodePart("F1").Should().BeTrue();
        StructureRules.IsValidCodePart("TOOLONGCODE").Should().BeFalse();

        StructureRules.TryParseSlotType(null, out _).Should().BeFalse();
        StructureRules.TryParseSlotType("123", out _).Should().BeFalse();
        StructureRules.TryParseSlotType("invalid", out _).Should().BeFalse();
        StructureRules.TryParseSlotType("VIP", out var st).Should().BeTrue();
        st.Should().Be(SlotType.VIP);

        StructureRules.TryParseFloorStatus(null, out _).Should().BeFalse();
        StructureRules.TryParseFloorStatus("123", out _).Should().BeFalse();
        StructureRules.TryParseFloorStatus("Maintenance", out var fs).Should().BeTrue();
        fs.Should().Be(FloorStatus.Maintenance);

        StructureRules.TryParseSlotStatus(null, out _).Should().BeFalse();
        StructureRules.TryParseSlotStatus("123", out _).Should().BeFalse();
        StructureRules.TryParseSlotStatus("Occupied", out var ss).Should().BeTrue();
        ss.Should().Be(SlotStatus.Occupied);

        StructureRules.IsValidOrientation(null).Should().BeTrue();
        StructureRules.IsValidOrientation("vertical").Should().BeTrue();
        StructureRules.IsValidOrientation("horizontal").Should().BeTrue();
        StructureRules.IsValidOrientation("diagonal").Should().BeFalse();

        StructureRules.IsValidCoordinate(null).Should().BeTrue();
        StructureRules.IsValidCoordinate(500f).Should().BeTrue();
        StructureRules.IsValidCoordinate(20_000f).Should().BeFalse();
        StructureRules.IsValidCoordinate(float.NaN).Should().BeFalse();

        StructureRules.FloorNotFound().Should().NotBeNull();
        StructureRules.ZoneNotFound().Should().NotBeNull();
        StructureRules.SlotNotFound().Should().NotBeNull();
    }

    [Fact]
    public void TextNormalizer_AllBranches_Covered()
    {
        TextNormalizer.CollapseSpaces(null).Should().BeNull();
        TextNormalizer.CollapseSpaces("   Hello   World   ").Should().Be("Hello World");

        TextNormalizer.Slugify(null).Should().Be("bai-do");
        TextNormalizer.Slugify("   ").Should().Be("bai-do");
        TextNormalizer.Slugify("Bãi Đỗ Xe Quận 1").Should().Be("bai-do-xe-quan-1");
        TextNormalizer.Slugify(new string('a', 60)).Length.Should().BeLessThanOrEqualTo(50);

        TextNormalizer.RemoveDiacritics("Đà Nẵng đỗ xe").Should().Be("Da Nang do xe");

        TextNormalizer.NormalizePhone(null).Should().BeNull();
        TextNormalizer.NormalizePhone("").Should().BeNull();
        TextNormalizer.NormalizePhone("+84912345678").Should().Be("0912345678");
        TextNormalizer.NormalizePhone("84912345678").Should().Be("0912345678");
        TextNormalizer.NormalizePhone("0912345678").Should().Be("0912345678");
        TextNormalizer.NormalizePhone("02431234567").Should().Be("02431234567");
        TextNormalizer.NormalizePhone("12345").Should().BeNull();
    }

    [Fact]
    public void GoogleMaps_CalculateHaversineEstimate_AllBranches_Covered()
    {
        var est1 = GoogleMapsService.CalculateHaversineEstimate(10.0, 106.0, 10.01, 106.01, "walking");
        est1.TravelMode.Should().Be("walking");
        var est2 = GoogleMapsService.CalculateHaversineEstimate(10.0, 106.0, 10.01, 106.01, "bicycling");
        est2.TravelMode.Should().Be("bicycling");
        var est3 = GoogleMapsService.CalculateHaversineEstimate(10.0, 106.0, 10.01, 106.01, "transit");
        est3.TravelMode.Should().Be("transit");
        var est4 = GoogleMapsService.CalculateHaversineEstimate(10.0, 106.0, 10.01, 106.01, "motorcycle");
        est4.TravelMode.Should().Be("motorcycle");
        var est5 = GoogleMapsService.CalculateHaversineEstimate(10.0, 106.0, 10.0001, 106.0001, "driving");
        est5.TravelMode.Should().Be("driving");
        var est6 = GoogleMapsService.CalculateHaversineEstimate(10.0, 106.0, 11.0, 107.0, "driving");
        est6.Distance.Meters.Should().BeGreaterThan(1000);
    }

    [Fact]
    public async Task InternalPortInterceptor_AllBranches_Covered()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Kestrel:Endpoints:gRpc:Url"] = "http://localhost:5102"
        }).Build();

        var interceptor = new InternalPortInterceptor(config);

        var contextWrong = new TestServerCallContext(5000);
        await Assert.ThrowsAsync<RpcException>(() =>
            interceptor.UnaryServerHandler<string, string>("req", contextWrong, (r, c) => Task.FromResult("ok")));

        var contextRight = new TestServerCallContext(5102);
        var result = await interceptor.UnaryServerHandler<string, string>("req", contextRight, (r, c) => Task.FromResult("ok"));
        result.Should().Be("ok");

        // empty config -> default port
        var emptyConfig = new ConfigurationBuilder().Build();
        var defaultInterceptor = new InternalPortInterceptor(emptyConfig);
        defaultInterceptor.Should().NotBeNull();
    }

    [Fact]
    public void ShiftClock_AllBranches_Covered()
    {
        var shift = Shift.Create(Guid.NewGuid(), "Morning", new TimeOnly(8, 0), new TimeOnly(17, 0), 60, null, DateTimeOffset.UtcNow);
        var pos = LotPosition.Create(shift.ParkingLotId, "Gate", 1, DateTimeOffset.UtcNow);
        var assignment = ShiftAssignment.Create(shift, Guid.NewGuid(), new DateOnly(2026, 5, 1), pos, null, Guid.NewGuid(), DateTimeOffset.UtcNow);

        // 1. Evaluate with ClockOut -> Finished
        var attFinished = Attendance.Create(assignment.Id, assignment.ParkingLotId, assignment.StaffUserId, DateTimeOffset.UtcNow);
        attFinished.SetTimes(assignment.StartsAt, assignment.EndsAt, DateTimeOffset.UtcNow);
        var evalFinished = ShiftClock.Evaluate(assignment, attFinished, assignment.EndsAt.AddHours(1));
        evalFinished.Phase.Should().Be(AttendancePhase.Finished);

        // 2. Evaluate with ClockIn, missing clockout -> MissingClockOut
        var attClockInOnly = Attendance.Create(assignment.Id, assignment.ParkingLotId, assignment.StaffUserId, DateTimeOffset.UtcNow);
        attClockInOnly.SetTimes(assignment.StartsAt, null, DateTimeOffset.UtcNow);
        var evalMissing = ShiftClock.Evaluate(assignment, attClockInOnly, assignment.EndsAt.AddHours(3));
        evalMissing.Phase.Should().Be(AttendancePhase.MissingClockOut);

        // 3. Evaluate with ClockIn, on duty -> Working
        var evalWorking = ShiftClock.Evaluate(assignment, attClockInOnly, assignment.StartsAt.AddHours(1));
        evalWorking.Phase.Should().Be(AttendancePhase.Working);

        // 4. No ClockIn, before shift -> Upcoming
        var evalUpcoming = ShiftClock.Evaluate(assignment, null, assignment.StartsAt.AddHours(-1));
        evalUpcoming.Phase.Should().Be(AttendancePhase.Upcoming);

        // 5. No ClockIn, during shift -> Open
        var evalOpen = ShiftClock.Evaluate(assignment, null, assignment.StartsAt.AddHours(1));
        evalOpen.Phase.Should().Be(AttendancePhase.Open);

        // 6. No ClockIn, after shift -> Absent
        var evalAbsent = ShiftClock.Evaluate(assignment, null, assignment.EndsAt.AddHours(1));
        evalAbsent.Phase.Should().Be(AttendancePhase.Absent);

        // 7. Late & Early Leave flags
        var attLateEarly = Attendance.Create(assignment.Id, assignment.ParkingLotId, assignment.StaffUserId, DateTimeOffset.UtcNow);
        attLateEarly.SetTimes(assignment.StartsAt.AddMinutes(20), assignment.EndsAt.AddMinutes(-20), DateTimeOffset.UtcNow);
        var evalLateEarly = ShiftClock.Evaluate(assignment, attLateEarly, assignment.EndsAt);
        evalLateEarly.IsLate.Should().BeTrue();
        evalLateEarly.IsEarlyLeave.Should().BeTrue();
        evalLateEarly.LateMinutes.Should().BeGreaterThan(0);
        evalLateEarly.EarlyLeaveMinutes.Should().BeGreaterThan(0);

        // 8. Overlaps
        ShiftClock.Overlaps(assignment.StartsAt, assignment.EndsAt, assignment.StartsAt.AddHours(1), assignment.EndsAt.AddHours(1)).Should().BeTrue();
        ShiftClock.Overlaps(assignment.StartsAt, assignment.EndsAt, assignment.EndsAt.AddHours(1), assignment.EndsAt.AddHours(2)).Should().BeFalse();

        // 9. NightMinutes
        ShiftClock.NightMinutes(assignment.EndsAt, assignment.StartsAt).Should().Be(0); // to <= from
        ShiftClock.NightMinutes(assignment.StartsAt, assignment.EndsAt).Should().BeGreaterOrEqualTo(0);

        // 10. PaidWorkedMinutes & PaidNightMinutes
        var paidMins = ShiftClock.PaidWorkedMinutes(assignment, assignment.StartsAt, assignment.EndsAt);
        paidMins.Should().BeGreaterThan(0);
        var nightMins = ShiftClock.PaidNightMinutes(assignment, assignment.StartsAt, assignment.EndsAt);
        nightMins.Should().BeGreaterOrEqualTo(0);
        ShiftClock.WorkedMinutes(assignment.StartsAt, assignment.EndsAt, 30).Should().BeGreaterThan(0);
    }

    [Fact]
    public void LotPosition_AttendanceCorrection_AttendanceChangeLog_ExtraBranches()
    {
        var lotId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        // LotPosition validation
        Assert.Throws<ArgumentException>(() => LotPosition.Create(lotId, "", 1, now));
        Assert.Throws<ArgumentException>(() => LotPosition.Create(lotId, new string('p', 51), 1, now));
        Assert.Throws<ArgumentException>(() => LotPosition.Create(lotId, "Valid", -1, now));
        Assert.Throws<ArgumentException>(() => LotPosition.Create(lotId, "Valid", 1000, now));

        var pos = LotPosition.Create(lotId, "Pos 1", 1, now);
        pos.Update("Pos Updated", 2);
        pos.Name.Should().Be("Pos Updated");
        pos.Deactivate();
        pos.IsActive.Should().BeFalse();
        pos.Activate();
        pos.IsActive.Should().BeTrue();

        // AttendanceCorrection Review validation
        var corr = AttendanceCorrection.Create(Guid.NewGuid(), Guid.NewGuid(), lotId, now, now.AddHours(4), "Reason 123", now);
        Assert.Throws<ArgumentException>(() => corr.Approve(Guid.Empty, now, "Note"));
        Assert.Throws<ArgumentException>(() => corr.Approve(Guid.NewGuid(), now, new string('n', 501)));

        // AttendanceChangeLog validation
        Assert.Throws<ArgumentException>(() =>
            AttendanceChangeLog.Create(Guid.NewGuid(), Guid.NewGuid(), now, null, null, now.AddHours(5), now, "Valid Reason", AttendanceChangeSource.ManagerEdit));
    }

    [Fact]
    public void ApiControllerBase_AllBranches_Covered()
    {
        var controller = new ConcreteTestApiController();
        var httpContext = new DefaultHttpContext();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

        // 1. Unauthenticated
        controller.CallIsAdmin().Should().BeFalse();
        controller.CallCanSeeLotInternals().Should().BeFalse();
        controller.CallGetLotCallerOrNull().Should().BeNull();
        Assert.Throws<UnauthorizedAccessException>(() => controller.CallGetUserId());

        // 2. Authenticated Admin with NameIdentifier
        var adminId = Guid.NewGuid();
        var claimsAdmin = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, adminId.ToString()),
            new Claim(ClaimTypes.Role, "Admin")
        };
        var identityAdmin = new ClaimsIdentity(claimsAdmin, "TestAuth");
        httpContext.User = new ClaimsPrincipal(identityAdmin);

        controller.CallIsAdmin().Should().BeTrue();
        controller.CallCanSeeLotInternals().Should().BeTrue();
        controller.CallGetUserId().Should().Be(adminId);
        var callerAdmin = controller.CallGetLotCaller();
        callerAdmin.UserId.Should().Be(adminId);
        callerAdmin.IsAdmin.Should().BeTrue();
        controller.CallGetLotCallerOrNull().Should().NotBeNull();

        // 3. Manager route check
        httpContext.Request.Path = "/api/v1/manager/parking-lots";
        controller.CallIsLotManagerRoute().Should().BeTrue();

        // 4. Sub claim fallback
        var staffId = Guid.NewGuid();
        var claimsStaff = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, staffId.ToString()),
            new Claim(ClaimTypes.Role, "Staff")
        };
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claimsStaff, "TestAuth"));
        controller.CallGetUserId().Should().Be(staffId);
    }

    private class ConcreteTestApiController : ApiControllerBase
    {
        public bool CallIsAdmin() => IsAdmin();
        public bool CallIsLotManagerRoute() => IsLotManagerRoute();
        public bool CallCanSeeLotInternals() => CanSeeLotInternals();
        public Guid CallGetUserId() => GetUserId();
        public LotCaller CallGetLotCaller() => GetLotCaller();
        public LotCaller? CallGetLotCallerOrNull() => GetLotCallerOrNull();
    }

    private class TestServerCallContext : ServerCallContext
    {
        private readonly HttpContext _httpContext;

        public TestServerCallContext(int localPort)
        {
            _httpContext = new DefaultHttpContext();
            _httpContext.Connection.LocalPort = localPort;
        }

        protected override string MethodCore => "TestMethod";
        protected override string HostCore => "localhost";
        protected override string PeerCore => "peer";
        protected override DateTime DeadlineCore => DateTime.UtcNow.AddMinutes(1);
        protected override Metadata RequestHeadersCore => new();
        protected override CancellationToken CancellationTokenCore => CancellationToken.None;
        protected override Metadata ResponseTrailersCore => new();
        protected override Status StatusCore { get; set; }
        protected override WriteOptions? WriteOptionsCore { get; set; }
        protected override AuthContext AuthContextCore => null!;

        protected override IDictionary<object, object> UserStateCore => new Dictionary<object, object>
        {
            ["__HttpContext"] = _httpContext
        };

        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => throw new NotImplementedException();
        protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
    }

    private class FakeMapHttpHandler : HttpMessageHandler
    {
        public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;
        public string ResponseJson { get; set; } = "{}";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(StatusCode)
            {
                Content = new StringContent(ResponseJson, Encoding.UTF8, "application/json")
            };
            return Task.FromResult(response);
        }
    }
}
