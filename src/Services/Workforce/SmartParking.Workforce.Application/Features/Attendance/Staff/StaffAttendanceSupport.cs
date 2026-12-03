using FluentValidation;
using Microsoft.Extensions.Logging;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Common.Geo;
using SmartParking.Workforce.Application.Common.Security;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Services;

namespace SmartParking.Workforce.Application.Features.StaffAttendance;

/// <summary>
/// Shared validation and evidence helpers for the staff attendance use cases.
/// </summary>
internal static class StaffAttendanceSupport
{
    internal const int MaximumDateRangeDays = 31;
    internal const int MaximumFaceImages = 5;
    internal const int MaximumFaceImageBytes = 2 * 1024 * 1024;

    /// <summary>
    /// Clock-in and clock-out both need the staff member to still be on duty at the shift's lot: a shift left on the
    /// schedule after they were taken off the lot must not record attendance (M31). 403 otherwise.
    /// </summary>
    /// <param name="lotAccess">Per-lot checks.</param>
    /// <param name="assignment">The shift assignment being clocked.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    internal static async Task EnsureOnDutyAsync(LotAccess lotAccess, ShiftAssignment assignment, CancellationToken cancellationToken)
    {
        if (!await lotAccess.IsOnDutyAsync(assignment.StaffUserId, assignment.ParkingLotId, cancellationToken))
        {
            throw new ForbiddenException(ShiftMessages.StaffNotOnDuty, ShiftMessages.StaffNotOnDutyCode);
        }
    }

    /// <summary>
    /// Adds the common inclusive date-range rules to a validator.
    /// </summary>
    /// <typeparam name="T">The validated request type.</typeparam>
    /// <param name="validator">The validator receiving the rules.</param>
    /// <param name="from">A selector for the optional start date.</param>
    /// <param name="to">A selector for the optional end date.</param>
    internal static void AddDateRangeRules<T>(
        AbstractValidator<T> validator,
        Func<T, DateOnly?> from,
        Func<T, DateOnly?> to)
    {
        validator.RuleFor(x => x)
            .Must(x => !from(x).HasValue || !to(x).HasValue || from(x)!.Value <= to(x)!.Value)
            .WithMessage("Khoảng ngày không hợp lệ.")
            .OverridePropertyName("from");

        validator.RuleFor(x => x)
            .Must(x => !from(x).HasValue || !to(x).HasValue ||
                       to(x)!.Value.DayNumber - from(x)!.Value.DayNumber < MaximumDateRangeDays)
            .WithMessage("Khoảng ngày không được vượt quá 31 ngày.")
            .OverridePropertyName("to");
    }

    /// <summary>
    /// Resolves optional range endpoints around the supplied default range.
    /// </summary>
    /// <param name="from">The optional requested start date.</param>
    /// <param name="to">The optional requested end date.</param>
    /// <param name="defaultFrom">The default start date.</param>
    /// <param name="defaultTo">The default end date.</param>
    /// <returns>The resolved inclusive range.</returns>
    internal static (DateOnly From, DateOnly To) ResolveRange(
        DateOnly? from,
        DateOnly? to,
        DateOnly defaultFrom,
        DateOnly defaultTo)
    {
        var span = defaultTo.DayNumber - defaultFrom.DayNumber;
        var resolvedFrom = from ?? (to.HasValue ? to.Value.AddDays(-span) : defaultFrom);
        var resolvedTo = to ?? (from.HasValue ? from.Value.AddDays(span) : defaultTo);
        return (resolvedFrom, resolvedTo);
    }

    /// <summary>
    /// Adds coordinate and face-image validation rules to a clock request validator.
    /// </summary>
    /// <typeparam name="T">The clock request type.</typeparam>
    /// <param name="validator">The validator receiving the rules.</param>
    /// <param name="latitude">A selector for latitude.</param>
    /// <param name="longitude">A selector for longitude.</param>
    /// <param name="faceImages">A selector for optional face images.</param>
    internal static void AddClockEvidenceRules<T>(
        AbstractValidator<T> validator,
        Func<T, decimal?> latitude,
        Func<T, decimal?> longitude,
        Func<T, IReadOnlyList<string>?> faceImages)
    {
        validator.RuleFor(x => x)
            .Must(x => latitude(x).HasValue == longitude(x).HasValue)
            .WithMessage("Vĩ độ và kinh độ phải được gửi cùng nhau.")
            .OverridePropertyName("latitude");

        validator.RuleFor(x => x)
            .Must(x => !latitude(x).HasValue || latitude(x) is >= -90 and <= 90)
            .WithMessage("Vĩ độ không hợp lệ.")
            .OverridePropertyName("latitude");

        validator.RuleFor(x => x)
            .Must(x => !longitude(x).HasValue || longitude(x) is >= -180 and <= 180)
            .WithMessage("Kinh độ không hợp lệ.")
            .OverridePropertyName("longitude");

        validator.RuleFor(x => x)
            .Must(x => faceImages(x) == null || faceImages(x)!.Count is >= 1 and <= MaximumFaceImages)
            .WithMessage("Cần gửi từ 1 đến 5 ảnh khuôn mặt.")
            .OverridePropertyName("faceImages");

        validator.RuleFor(x => x)
            .Must(x => faceImages(x) == null || faceImages(x)!.All(IsValidFaceImage))
            .WithMessage("Ảnh khuôn mặt phải là data URL hợp lệ và không vượt quá 2 MB.")
            .OverridePropertyName("faceImages");
    }

    /// <summary>
    /// Calculates the submitted position's distance from the lot entrance or primary coordinates.
    /// </summary>
    /// <param name="lot">The assigned parking lot.</param>
    /// <param name="geofenceEnabled">Whether the geofence check is switched on.</param>
    /// <param name="latitude">The submitted latitude.</param>
    /// <param name="longitude">The submitted longitude.</param>
    /// <returns>The distance and whether the evidence is outside the attendance geofence.</returns>
    internal static (double? DistanceMeters, bool OutsideGeofence) CalculateGeofence(
        bool geofenceEnabled,
        LotInfo lot,
        decimal? latitude,
        decimal? longitude)
    {
        if (!geofenceEnabled)
        {
            return (null, false); // geofence switched off: location never makes a record pending
        }

        if (!latitude.HasValue || !longitude.HasValue)
        {
            return (null, true);
        }

        var lotLatitude = lot.EntranceLatitude ?? lot.Latitude;
        var lotLongitude = lot.EntranceLongitude ?? lot.Longitude;
        var distance = GeoDistanceCalculator.CalculateDistanceMeters(
            (double)latitude.Value,
            (double)longitude.Value,
            (double)lotLatitude,
            (double)lotLongitude);
        return (distance, distance > ShiftClock.GeofenceMeters);
    }

    /// <summary>
    /// Verifies optional face images and converts verifier failures into an unavailable result.
    /// </summary>
    /// <param name="verifier">The configured face verifier.</param>
    /// <param name="staffUserId">The staff user identifier.</param>
    /// <param name="images">The optional face images.</param>
    /// <param name="challenge">The optional liveness challenge.</param>
    /// <param name="logger">The handler logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The face result, or NotChecked when no images were supplied.</returns>
    internal static async Task<FaceVerification> VerifyFaceAsync(
        IFaceVerifier verifier,
        Guid staffUserId,
        IReadOnlyList<string>? images,
        string? challenge,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (images == null)
        {
            return new FaceVerification(FaceCheck.NotChecked, null);
        }

        try
        {
            return await verifier.VerifyAsync(staffUserId, images, challenge, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Face verification was unavailable for staff {StaffUserId}.", staffUserId);
            return new FaceVerification(FaceCheck.Unavailable, null);
        }
    }

    /// <summary>
    /// Determines whether a string is an image data URL whose decoded payload is at most two megabytes.
    /// </summary>
    /// <param name="value">The candidate data URL.</param>
    /// <returns>True when the data URL is valid and within the size limit.</returns>
    private static bool IsValidFaceImage(string value)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            !value.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var separator = value.IndexOf(',');
        if (separator <= 0 ||
            !value[..separator].EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var payload = value[(separator + 1)..];
        if (payload.Length == 0 || payload.Length > ((MaximumFaceImageBytes + 2) / 3) * 4)
        {
            return false;
        }

        try
        {
            return Convert.FromBase64String(payload).Length <= MaximumFaceImageBytes;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
