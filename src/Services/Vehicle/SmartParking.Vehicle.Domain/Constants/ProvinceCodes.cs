namespace SmartParking.Vehicle.Domain.Constants;

/// <summary>
/// Valid province codes (first 2 digits) of Vietnamese license plates.
/// TEMPORARY: the official list (Appendix 02 of Circular 79/2024/TT-BCA, replaced by
/// Circular 51/2025/TT-BCA after the 2025 province merger) could not be verified from an
/// official source, so the whole range 11-99 is accepted for now. Replace with the official
/// list once confirmed.
/// </summary>
public static class ProvinceCodes
{
    public const int Min = 11;
    public const int Max = 99;

    public static bool IsValid(int code) => code >= Min && code <= Max;
}
