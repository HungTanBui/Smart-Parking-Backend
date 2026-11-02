using SmartParking.Session.Domain.Entities;

namespace SmartParking.Session.Application.DTOs;

public sealed record RecognitionResponseDto(
    Guid? SessionId,
    string LicensePlate,
    string EntryLicensePlate,
    double Confidence,
    string FullImageUrl,
    string CroppedPlateUrl,
    string? EntryFullImageUrl,
    string? EntryCroppedPlateUrl,
    string CheckInDate,
    string CheckInTime,
    string AssignedSlot,
    string CheckOutDate,
    string CheckOutTime,
    string TotalDuration,
    long EstimatedFee,
    string Status,
    string? ErrorMessage = null,
    string? BodyType = null,
    bool AutoAccepted = false);

public sealed record ParkingSessionDto(
    Guid Id,
    string SessionCode,
    Guid ParkingLotId,
    Guid SlotId,
    string SlotCode,
    string Status,
    string EntryLicensePlate,
    string EntryDate,
    string EntryTime,
    string EntryFullImageUrl,
    string? EntryCroppedPlateUrl,
    double EntryConfidence,
    string? ExitLicensePlate,
    string? ExitDate,
    string? ExitTime,
    string? ExitFullImageUrl,
    string? ExitCroppedPlateUrl,
    double? ExitConfidence,
    bool? IsPlateMatched,
    string TotalDuration,
    long TotalFeeVnd)
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public static (string DateStr, string TimeStr) FormatVietnamDateTime(DateTime utcTime)
    {
        var vnTime = DateTime.SpecifyKind(utcTime, DateTimeKind.Utc).Add(VietnamOffset);
        return (vnTime.ToString("dd-MM-yyyy"), vnTime.ToString("HH:mm:ss"));
    }

    public static ParkingSessionDto From(ParkingSession session)
    {
        var (entryDate, entryTime) = FormatVietnamDateTime(session.EntryTimeUtc);
        string? exitDate = null;
        string? exitTime = null;
        if (session.ExitTimeUtc.HasValue)
        {
            (exitDate, exitTime) = FormatVietnamDateTime(session.ExitTimeUtc.Value);
        }

        var (_, _, durationStr) = session.EstimateFeeAt(session.ExitTimeUtc ?? DateTime.UtcNow);

        return new ParkingSessionDto(
            Id: session.Id,
            SessionCode: session.SessionCode,
            ParkingLotId: session.ParkingLotId,
            SlotId: session.SlotId,
            SlotCode: session.SlotCode,
            Status: session.Status.ToString(),
            EntryLicensePlate: session.EntryLicensePlate,
            EntryDate: entryDate,
            EntryTime: entryTime,
            EntryFullImageUrl: $"/api/v1/sessions/{session.Id}/images/entry-full",
            EntryCroppedPlateUrl: !string.IsNullOrWhiteSpace(session.EntryCroppedPlatePath)
                ? $"/api/v1/sessions/{session.Id}/images/entry-plate"
                : null,
            EntryConfidence: session.EntryConfidence,
            ExitLicensePlate: session.ExitLicensePlate,
            ExitDate: exitDate,
            ExitTime: exitTime,
            ExitFullImageUrl: !string.IsNullOrWhiteSpace(session.ExitFullImagePath)
                ? $"/api/v1/sessions/{session.Id}/images/exit-full"
                : null,
            ExitCroppedPlateUrl: !string.IsNullOrWhiteSpace(session.ExitCroppedPlatePath)
                ? $"/api/v1/sessions/{session.Id}/images/exit-plate"
                : null,
            ExitConfidence: session.ExitConfidence,
            IsPlateMatched: session.IsPlateMatched,
            TotalDuration: durationStr,
            TotalFeeVnd: session.TotalFeeVnd);
    }

    public long TotalFee => TotalFeeVnd;
    public string CheckInDate => EntryDate;
    public string CheckInTime => EntryTime;
    public string? CheckOutDate => ExitDate;
    public string? CheckOutTime => ExitTime;
}

public sealed record SessionHistoryItemDto(
    Guid Id,
    string SessionCode,
    string EntryLicensePlate,
    string? ExitLicensePlate,
    string SlotCode,
    string VehicleType,
    string CheckInDate,
    string CheckInTime,
    string? CheckOutDate,
    string? CheckOutTime,
    string TotalDuration,
    long TotalFee,
    string Status,
    string? CheckInStaffName,
    string? CheckOutStaffName,
    double EntryConfidence,
    double? ExitConfidence,
    bool? IsPlateMatched,
    string EntryFullImageUrl,
    string? EntryCroppedPlateUrl,
    string? ExitFullImageUrl,
    string? ExitCroppedPlateUrl)
{
    public static SessionHistoryItemDto From(ParkingSession session)
    {
        var (entryDate, entryTime) = ParkingSessionDto.FormatVietnamDateTime(session.EntryTimeUtc);
        string? exitDate = null;
        string? exitTime = null;
        if (session.ExitTimeUtc.HasValue)
        {
            (exitDate, exitTime) = ParkingSessionDto.FormatVietnamDateTime(session.ExitTimeUtc.Value);
        }

        var (_, _, durationStr) = session.EstimateFeeAt(session.ExitTimeUtc ?? DateTime.UtcNow);

        return new SessionHistoryItemDto(
            Id: session.Id,
            SessionCode: session.SessionCode,
            EntryLicensePlate: session.EntryLicensePlate,
            ExitLicensePlate: session.ExitLicensePlate,
            SlotCode: session.SlotCode,
            VehicleType: session.VehicleType,
            CheckInDate: entryDate,
            CheckInTime: entryTime,
            CheckOutDate: exitDate,
            CheckOutTime: exitTime,
            TotalDuration: durationStr,
            TotalFee: session.TotalFeeVnd,
            Status: session.Status.ToString(),
            CheckInStaffName: session.CheckInStaffName,
            CheckOutStaffName: session.CheckOutStaffName,
            EntryConfidence: session.EntryConfidence,
            ExitConfidence: session.ExitConfidence,
            IsPlateMatched: session.IsPlateMatched,
            EntryFullImageUrl: $"/api/v1/sessions/{session.Id}/images/entry-full",
            EntryCroppedPlateUrl: !string.IsNullOrWhiteSpace(session.EntryCroppedPlatePath)
                ? $"/api/v1/sessions/{session.Id}/images/entry-plate"
                : null,
            ExitFullImageUrl: !string.IsNullOrWhiteSpace(session.ExitFullImagePath)
                ? $"/api/v1/sessions/{session.Id}/images/exit-full"
                : null,
            ExitCroppedPlateUrl: !string.IsNullOrWhiteSpace(session.ExitCroppedPlatePath)
                ? $"/api/v1/sessions/{session.Id}/images/exit-plate"
                : null);
    }

    public long TotalFeeVnd => TotalFee;
    public string EntryDate => CheckInDate;
    public string EntryTime => CheckInTime;
    public string? ExitDate => CheckOutDate;
    public string? ExitTime => CheckOutTime;
}

public sealed record PagedSessionHistoryDto(
    IReadOnlyList<SessionHistoryItemDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages)
{
    public int PageNumber => Page;
}

public sealed record ParkingSessionDetailDto(
    Guid Id,
    string SessionCode,
    Guid ParkingLotId,
    Guid SlotId,
    string SlotCode,
    string VehicleType,
    string? BodyType,
    string Status,
    string EntryLicensePlate,
    double EntryConfidence,
    string EntryDate,
    string EntryTime,
    string EntryFullImageUrl,
    string? EntryCroppedPlateUrl,
    Guid? CheckInStaffId,
    string? CheckInStaffName,
    string? ExitLicensePlate,
    double? ExitConfidence,
    string? ExitDate,
    string? ExitTime,
    string? ExitFullImageUrl,
    string? ExitCroppedPlateUrl,
    Guid? CheckOutStaffId,
    string? CheckOutStaffName,
    bool? IsPlateMatched,
    string TotalDuration,
    long TotalFeeVnd,
    string? Notes)
{
    public static ParkingSessionDetailDto From(ParkingSession session)
    {
        var (entryDate, entryTime) = ParkingSessionDto.FormatVietnamDateTime(session.EntryTimeUtc);
        string? exitDate = null;
        string? exitTime = null;
        if (session.ExitTimeUtc.HasValue)
        {
            (exitDate, exitTime) = ParkingSessionDto.FormatVietnamDateTime(session.ExitTimeUtc.Value);
        }

        var (_, _, durationStr) = session.EstimateFeeAt(session.ExitTimeUtc ?? DateTime.UtcNow);

        return new ParkingSessionDetailDto(
            Id: session.Id,
            SessionCode: session.SessionCode,
            ParkingLotId: session.ParkingLotId,
            SlotId: session.SlotId,
            SlotCode: session.SlotCode,
            VehicleType: session.VehicleType,
            BodyType: session.BodyType,
            Status: session.Status.ToString(),
            EntryLicensePlate: session.EntryLicensePlate,
            EntryConfidence: session.EntryConfidence,
            EntryDate: entryDate,
            EntryTime: entryTime,
            EntryFullImageUrl: $"/api/v1/sessions/{session.Id}/images/entry-full",
            EntryCroppedPlateUrl: !string.IsNullOrWhiteSpace(session.EntryCroppedPlatePath)
                ? $"/api/v1/sessions/{session.Id}/images/entry-plate"
                : null,
            CheckInStaffId: session.CheckInStaffId,
            CheckInStaffName: session.CheckInStaffName,
            ExitLicensePlate: session.ExitLicensePlate,
            ExitConfidence: session.ExitConfidence,
            ExitDate: exitDate,
            ExitTime: exitTime,
            ExitFullImageUrl: !string.IsNullOrWhiteSpace(session.ExitFullImagePath)
                ? $"/api/v1/sessions/{session.Id}/images/exit-full"
                : null,
            ExitCroppedPlateUrl: !string.IsNullOrWhiteSpace(session.ExitCroppedPlatePath)
                ? $"/api/v1/sessions/{session.Id}/images/exit-plate"
                : null,
            CheckOutStaffId: session.CheckOutStaffId,
            CheckOutStaffName: session.CheckOutStaffName,
            IsPlateMatched: session.IsPlateMatched,
            TotalDuration: durationStr,
            TotalFeeVnd: session.TotalFeeVnd,
            Notes: session.Notes);
    }

    public long TotalFee => TotalFeeVnd;
    public string CheckInDate => EntryDate;
    public string CheckInTime => EntryTime;
    public string? CheckOutDate => ExitDate;
    public string? CheckOutTime => ExitTime;
}
