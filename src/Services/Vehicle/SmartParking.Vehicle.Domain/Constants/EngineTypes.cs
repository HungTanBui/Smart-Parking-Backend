namespace SmartParking.Vehicle.Domain.Constants;

public static class EngineTypes
{
    public const string EV = "ev";
    public const string GasOil = "gas/oil";
    public const string Hybrid = "hybrid";
    public const string Gasoline = "gasoline";
    public const string Diesel = "diesel";
    public const string Electric = "electric";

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
            "gas/oil" or "gas" or "oil" or "gasoline" or "petrol" => GasOil,
            "diesel" => Diesel,
            _ => normalized
        };
    }
}
