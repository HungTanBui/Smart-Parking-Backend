namespace SmartParking.Session.API.DTOs;

/// <summary>
/// Multipart form request for vehicle recognition via AI Vision.
/// </summary>
public class RecognizeVehicleRequest
{
    public IFormFile? Image { get; set; }
    public string Mode { get; set; } = "checkin";
    public Guid? LotId { get; set; }
}

/// <summary>
/// Multipart form request for confirming vehicle check-in.
/// </summary>
public class CheckInFormRequest
{
    public string LicensePlate { get; set; } = string.Empty;
    public string AssignedSlot { get; set; } = string.Empty;
    public double Confidence { get; set; }
    public IFormFile? FullImage { get; set; }
    public string? FullImageDataUrl { get; set; }
    public string? CroppedPlateDataUrl { get; set; }
    public string? BodyType { get; set; }
    public Guid? LotId { get; set; }
    public string? StaffName { get; set; }
}

/// <summary>
/// Multipart form request for confirming vehicle check-out.
/// </summary>
public class CheckOutFormRequest
{
    public Guid? SessionId { get; set; }
    public Guid? LotId { get; set; }
    public string? EntryLicensePlate { get; set; }
    public string ExitLicensePlate { get; set; } = string.Empty;
    public string? AssignedSlot { get; set; }
    public double Confidence { get; set; }
    /// <summary>Fee override in VND; used only for Manager/Admin together with <see cref="FeeOverrideReason"/>.</summary>
    public long? TotalFee { get; set; }
    /// <summary>Why the fee is overridden (max 200 characters).</summary>
    public string? FeeOverrideReason { get; set; }
    /// <summary>Set to true to close a session whose exit plate differs from the entry plate.</summary>
    public bool ConfirmPlateMismatch { get; set; }
    public IFormFile? FullImage { get; set; }
    public string? FullImageDataUrl { get; set; }
    public string? CroppedPlateDataUrl { get; set; }
    public string? StaffName { get; set; }
}
