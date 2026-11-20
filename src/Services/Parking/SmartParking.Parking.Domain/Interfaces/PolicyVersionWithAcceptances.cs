using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Domain.Interfaces;

/// <summary>A published (or superseded) policy version with the number of customers who accepted it (read-only).</summary>
/// <param name="Version">The version, not tracked.</param>
/// <param name="AcceptanceCount">Number of acceptances recorded for this exact version.</param>
public sealed record PolicyVersionWithAcceptances(ParkingPolicyVersion Version, int AcceptanceCount);
