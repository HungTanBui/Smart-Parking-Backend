using SmartParking.Identity.Application.Interfaces.Auth;

namespace SmartParking.Identity.Infrastructure.Authentication;

/// <summary>
/// Fake "registered vehicles" for the VNeID mock citizens. Generated from a fixed seed so every run
/// (and every tester) sees the same vehicles; plates are unique and follow the Vietnamese format.
/// </summary>
public static class VneidMockVehicles
{
    public const int DefaultSeed = 20261115;
    public const int MaxVehiclesPerCitizen = 3;

    private sealed record Model(string VehicleType, string EngineType, string Brand, string Name);

    private static readonly Model[] Models =
    [
        new("Car", "gas/oil", "Toyota", "Vios"),
        new("Car", "hybrid", "Toyota", "Corolla Cross"),
        new("Car", "gas/oil", "Honda", "City"),
        new("Car", "gas/oil", "Hyundai", "Accent"),
        new("Car", "gas/oil", "Mazda", "CX-5"),
        new("Car", "gas/oil", "Ford", "Ranger"),
        new("Car", "gas/oil", "Mitsubishi", "Xpander"),
        new("Car", "ev", "VinFast", "VF 8"),
        new("Car", "ev", "VinFast", "VF 5"),
        new("Motorbike", "gas/oil", "Honda", "Vision"),
        new("Motorbike", "gas/oil", "Honda", "Air Blade"),
        new("Motorbike", "gas/oil", "Yamaha", "Exciter"),
        new("Motorbike", "ev", "VinFast", "Evo200"),
        new("Motorbike", "ev", "Yadea", "Odora")
    ];

    private static readonly string[] Colors = ["Trắng", "Đen", "Bạc", "Đỏ", "Xanh dương", "Xám"];

    // Real province codes (Hà Nội, TP.HCM, Đà Nẵng, Cần Thơ, Hải Phòng, Quảng Nam...)
    private static readonly int[] Provinces = [29, 30, 43, 51, 59, 65, 15, 92, 36, 61];

    // Letters actually used in car series; motorbikes add a digit 1-9 after the letter
    private const string SeriesLetters = "ABCDEFGHKLMNPSTVX";

    /// <summary>
    /// Builds 0..MaxVehiclesPerCitizen vehicles for each citizen; at least one citizen always gets none.
    /// </summary>
    /// <param name="idNumbers">Citizen ID numbers, in a stable order.</param>
    /// <param name="seed">Random seed; the same seed and order give the same result.</param>
    /// <returns>Vehicles by citizen ID number.</returns>
    public static IReadOnlyDictionary<string, IReadOnlyList<VneidVehicle>> Generate(IReadOnlyList<string> idNumbers, int seed = DefaultSeed)
    {
        // Seeded System.Random uses a fixed legacy algorithm, so the sequence is stable across .NET versions
        var random = new Random(seed);
        var counts = idNumbers.Select(_ => random.Next(0, MaxVehiclesPerCitizen + 1)).ToArray();
        // Testers need an account without vehicles, whatever the seed
        if (counts.Length > 0 && !counts.Contains(0)) counts[random.Next(counts.Length)] = 0;

        var usedPlates = new HashSet<string>(StringComparer.Ordinal);
        var result = new Dictionary<string, IReadOnlyList<VneidVehicle>>(StringComparer.Ordinal);
        for (var i = 0; i < idNumbers.Count; i++)
        {
            var vehicles = new List<VneidVehicle>(counts[i]);
            for (var v = 0; v < counts[i]; v++)
            {
                var model = Models[random.Next(Models.Length)];
                string plate;
                do plate = NewPlate(random, model.VehicleType == "Motorbike");
                while (!usedPlates.Add(plate));
                vehicles.Add(new VneidVehicle(plate, model.VehicleType, model.EngineType, model.Brand, model.Name,
                    Colors[random.Next(Colors.Length)]));
            }
            result[idNumbers[i]] = vehicles;
        }
        return result;
    }

    /// <summary>
    /// Formats a plate like "51K-123.45" (car) or "59X1-234.56" (motorbike).
    /// </summary>
    private static string NewPlate(Random random, bool motorbike)
    {
        var series = SeriesLetters[random.Next(SeriesLetters.Length)].ToString();
        if (motorbike) series += random.Next(1, 10);
        var number = random.Next(0, 100_000);
        return $"{Provinces[random.Next(Provinces.Length)]}{series}-{number / 100:D3}.{number % 100:D2}";
    }
}
