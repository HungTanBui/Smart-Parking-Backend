namespace SmartParking.Parking.Domain.Enums;

/// <summary>
/// Life cycle of a parking policy version. A lot (and the SPACEIN default) has at most one draft and at most one
/// published version at a time; a published version is never edited, it is superseded by the next one.
/// </summary>
public enum ParkingPolicyStatus : byte
{
    Draft = 1,
    Published = 2,
    Superseded = 3
}
