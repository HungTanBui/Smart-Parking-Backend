using SmartParking.Shared.Contracts.Errors;
using System.Text.RegularExpressions;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Models.Exceptions;
using SmartParking.Parking.Application.Features.ParkingLots.Common;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingStructure.Common;

/// <summary>Rules and helpers shared by the floor / zone / slot use cases.</summary>
public static partial class StructureRules
{
    public const int MinFloorNumber = -10;
    public const int MaxFloorNumber = 200;
    public const int MaxBulkCount = 200;
    public const int MaxSlotNumber = 999;
    public const float MaxCoordinate = 10_000f;

    /// <summary>
    /// Generates slot code formatted as "{floor prefix}-{zone code}{number, at least 2 digits}" or "{zone code}{number:D2}" when slot prefix is empty.
    /// </summary>
    /// <param name="slotPrefix">Floor slot prefix.</param>
    /// <param name="zoneCode">Zone code letter.</param>
    /// <param name="number">Sequential slot number.</param>
    /// <returns>Formatted slot code string.</returns>
    public static string SlotCode(string slotPrefix, string zoneCode, int number) =>
        string.IsNullOrWhiteSpace(slotPrefix) ? $"{zoneCode}{number:D2}" : $"{slotPrefix}-{zoneCode}{number:D2}";

    /// <summary>
    /// Generates slot code prefix formatted as "{floor prefix}-{zone code}" or "{zone code}" when slot prefix is empty.
    /// </summary>
    /// <param name="slotPrefix">Floor slot prefix.</param>
    /// <param name="zoneCode">Zone code letter.</param>
    /// <returns>Formatted slot code prefix string.</returns>
    public static string SlotCodePrefix(string slotPrefix, string zoneCode) =>
        string.IsNullOrWhiteSpace(slotPrefix) ? zoneCode : $"{slotPrefix}-{zoneCode}";

    /// <summary>Highest number used by codes "{prefix}{number}" (deleted slots included), 0 when none.</summary>
    public static int HighestUsedNumber(IEnumerable<string> codes, string codePrefix)
    {
        var max = 0;
        foreach (var code in codes)
        {
            if (code.Length > codePrefix.Length &&
                code.StartsWith(codePrefix, StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(code[codePrefix.Length..], out var n) &&
                code[codePrefix.Length..].All(char.IsDigit))
            {
                max = Math.Max(max, n);
            }
        }

        return max;
    }

    /// <summary>Default prefix like the seed: 0 -> "G", 1 -> "1", -1 -> "B1".</summary>
    public static string DefaultSlotPrefix(int floorNumber) =>
        floorNumber == 0 ? "G" : floorNumber < 0 ? $"B{-floorNumber}" : floorNumber.ToString();

    /// <summary>Default short name like the seed: 0 -> "G", 1 -> "F1", -1 -> "B1".</summary>
    public static string DefaultShortName(int floorNumber) =>
        floorNumber == 0 ? "G" : floorNumber < 0 ? $"B{-floorNumber}" : $"F{floorNumber}";

    public static bool IsValidCodePart(string? value) => value != null && CodePart().IsMatch(value.Trim().ToUpperInvariant());

    /// <summary>Slot type by name only (Standard, EV), case-insensitive.</summary>
    public static bool TryParseSlotType(string? value, out SlotType slotType)
    {
        slotType = SlotType.Standard;
        return !string.IsNullOrWhiteSpace(value)
               && !int.TryParse(value, out _)
               && Enum.TryParse(value.Trim(), ignoreCase: true, out slotType)
               && Enum.IsDefined(slotType);
    }

    /// <summary>Floor status by name only (Open, Maintenance), case-insensitive.</summary>
    public static bool TryParseFloorStatus(string? value, out FloorStatus status)
    {
        status = FloorStatus.Open;
        return !string.IsNullOrWhiteSpace(value)
               && !int.TryParse(value, out _)
               && Enum.TryParse(value.Trim(), ignoreCase: true, out status)
               && Enum.IsDefined(status);
    }

    /// <summary>Slot status by name only (Available, Reserved, Occupied, Maintenance, Unavailable), case-insensitive.</summary>
    public static bool TryParseSlotStatus(string? value, out SlotStatus status)
    {
        status = SlotStatus.Available;
        return !string.IsNullOrWhiteSpace(value)
               && !int.TryParse(value, out _)
               && Enum.TryParse(value.Trim(), ignoreCase: true, out status)
               && Enum.IsDefined(status);
    }

    public static bool IsValidOrientation(string? value) =>
        string.IsNullOrWhiteSpace(value)
        || string.Equals(value.Trim(), "vertical", StringComparison.OrdinalIgnoreCase)
        || string.Equals(value.Trim(), "horizontal", StringComparison.OrdinalIgnoreCase);

    public static bool IsValidCoordinate(float? value) =>
        value == null || (float.IsFinite(value.Value) && Math.Abs(value.Value) <= MaxCoordinate);

    /// <summary>Lot for a public read: 404 when missing, or deactivated and the caller is not an admin.</summary>
    public static async Task<ParkingLot> GetVisibleLotAsync(IParkingLotRepository lots, Guid lotId, bool callerIsAdmin, CancellationToken ct)
    {
        var lot = await lots.GetSummaryAsync(lotId, ct);
        if (lot == null || (!lot.IsActive && !callerIsAdmin))
        {
            throw ParkingLotErrors.NotFound();
        }

        return lot;
    }

    /// <summary>Tracked lot for an admin change (deactivated lots can still be edited): 404 when missing.</summary>
    public static async Task<ParkingLot> GetLotForUpdateAsync(IParkingLotRepository lots, Guid lotId, CancellationToken ct) =>
        await lots.GetForUpdateAsync(lotId, ct) ?? throw ParkingLotErrors.NotFound();

    /// <summary>Creates a 404 exception indicating a parking floor was not found.</summary>
    /// <returns>The constructed <see cref="NotFoundException"/>.</returns>
    public static NotFoundException FloorNotFound() => new(ErrorCodes.CODE_NOT_FOUND, "floorId", ParkingStructureMessages.FloorNotFound);

    /// <summary>Creates a 404 exception indicating a parking zone was not found.</summary>
    /// <returns>The constructed <see cref="NotFoundException"/>.</returns>
    public static NotFoundException ZoneNotFound() => new(ErrorCodes.CODE_NOT_FOUND, "zoneId", ParkingStructureMessages.ZoneNotFound);

    /// <summary>Creates a 404 exception indicating a parking slot was not found.</summary>
    /// <returns>The constructed <see cref="NotFoundException"/>.</returns>
    public static NotFoundException SlotNotFound() => new(ErrorCodes.CODE_NOT_FOUND, "slotId", ParkingStructureMessages.SlotNotFound);

    [GeneratedRegex("^[A-Z0-9]{1,5}$")]
    private static partial Regex CodePart();
}
