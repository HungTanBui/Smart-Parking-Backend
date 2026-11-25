namespace SmartParking.Vehicle.Domain.Enums;

/// <summary>
/// Status of a vehicle access sharing authorization (BR-VEH-03).
/// </summary>
public enum VehicleShareStatus
{
    /// <summary>
    /// Share is active and grants Entry-Only gate access (camera/LPR recognition & automatic barrier opening).
    /// </summary>
    Active = 1,

    /// <summary>
    /// Share has been revoked by the vehicle owner.
    /// </summary>
    Revoked = 2
}

