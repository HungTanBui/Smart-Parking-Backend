namespace SmartParking.Parking.Application.Common.Constants;

/// <summary>Machine-readable error codes of the parking policy API (see the per-lot parking policy contract).</summary>
public static class ParkingPolicyErrorCodes
{
    /// <summary>404: the lot does not exist (or is deactivated and the caller is not an admin).</summary>
    public const string ParkingLotNotFound = "PARKING_LOT_NOT_FOUND";

    /// <summary>400: the accepted version is no longer the one in force for the lot.</summary>
    public const string PolicyVersionOutdated = "POLICY_VERSION_OUTDATED";

    /// <summary>400: publish was called while the lot has no draft.</summary>
    public const string PolicyDraftNotFound = "POLICY_DRAFT_NOT_FOUND";

    /// <summary>404: the version is not one of the lot's own published or superseded versions.</summary>
    public const string PolicyVersionNotFound = "POLICY_VERSION_NOT_FOUND";
}
