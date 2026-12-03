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
    /// <summary>Walk-in ticket number or monthly pass code shown at the exit (whole code or last 6 characters).</summary>
    public string? ExitTicketCode { get; set; }
    /// <summary>Why a walk-in leaves without its ticket (max 200 characters); used instead of the code.</summary>
    public string? LostTicketReason { get; set; }
    /// <summary>Gets or sets uploaded identity document ids required for a lost-ticket check-out.</summary>
    public List<Guid>? LostTicketDocumentIds { get; set; }
    public IFormFile? FullImage { get; set; }
    public string? FullImageDataUrl { get; set; }
    public string? CroppedPlateDataUrl { get; set; }
    public string? StaffName { get; set; }
}

/// <summary>Multipart request for identity images attached to a lost-ticket report.</summary>
public class LostTicketDocumentUploadRequest
{
    /// <summary>Gets or sets one to three JPEG, PNG or WebP image files.</summary>
    public List<IFormFile> Files { get; set; } = [];
}

/// <summary>Request body for releasing the assigned slot of a vehicle parked in the wrong slot.</summary>
public class ReportWrongSlotRequest
{
    /// <summary>Parking lot identifier.</summary>
    public Guid ParkingLotId { get; set; }

    /// <summary>Slot code where the vehicle was found wrongly parked.</summary>
    public string MisplacedSlotCode { get; set; } = string.Empty;

    /// <summary>License plate of the wrong-slot vehicle.</summary>
    public string LicensePlate { get; set; } = string.Empty;

    /// <summary>Optional staff notes.</summary>
    public string? Notes { get; set; }

    /// <summary>Session confirmed by staff when inspecting the vehicle.</summary>
    public Guid? ExpectedSessionId { get; set; }

    /// <summary>Assigned slot code confirmed to be physically empty by staff.</summary>
    public string? ExpectedSlotCode { get; set; }
}

/// <summary>Optional request body for confirming physical relocation into the assigned penalty slot (Step 2).</summary>
public class ConfirmRelocationRequest
{
    /// <summary>Optional relocation completion notes.</summary>
    public string? Notes { get; set; }
}

/// <summary>Optional request body for cancelling a pending wrong-slot report.</summary>
public class CancelWrongSlotReportRequest
{
    /// <summary>Optional cancellation reason.</summary>
    public string? Reason { get; set; }
}
