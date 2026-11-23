namespace SmartParking.Vehicle.Domain.Constants;

/// <summary>
/// Supported vehicle engine type constants and normalization helpers.
/// Only three canonical engine types exist: gas/oil, ev, and hybrid (which carries both gas and EV privileges).
/// </summary>
public static class EngineTypes
{
    public const string EV = "ev";
    public const string GasOil = "gas/oil";
    public const string Hybrid = "hybrid";
    public const string Gasoline = "gasoline";
    public const string Electric = "electric";

    /// <summary>
    /// Normalizes a raw engine type string to its canonical value (<c>gas/oil</c>, <c>ev</c>, or <c>hybrid</c>).
    /// Blank input and legacy fuel aliases (such as diesel) normalize to <c>gas/oil</c>.
    /// </summary>
    /// <param name="engineType">Raw engine type input.</param>
    /// <returns>Normalized engine type string.</returns>
    public static string Normalize(string? engineType)
    {
        if (string.IsNullOrWhiteSpace(engineType))
        {
            return GasOil;
        }

        var normalized = engineType.Trim().ToLowerInvariant();
        return normalized switch
        {
            "ev" or "electric" => EV,
            "hybrid" => Hybrid,
            "gas/oil" or "gas" or "oil" or "gasoline" or "petrol" or "diesel" => GasOil,
            _ => normalized
        };
    }

    /// <summary>
    /// Determines whether an engine type is eligible to use an EV charging bay (<c>ev</c> or <c>hybrid</c>).
    /// </summary>
    /// <param name="engineType">Vehicle engine type string.</param>
    /// <returns><c>true</c> for EV and Hybrid vehicles; otherwise <c>false</c>.</returns>
    public static bool SupportsEvSlot(string? engineType)
    {
        var normalized = Normalize(engineType);
        return normalized is EV or Hybrid;
    }
}
