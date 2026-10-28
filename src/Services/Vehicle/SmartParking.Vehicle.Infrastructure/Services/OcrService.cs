using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Application.Helpers;
using SmartParking.Vehicle.Application.Interfaces;

namespace SmartParking.Vehicle.Infrastructure.Services;

public class OcrService : IOcrService
{
    private readonly ILogger<OcrService> _logger;

    private static readonly Dictionary<string, string[]> BrandModels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["VinFast"] = ["VF 3", "VF 5", "VF 6", "VF 7", "VF 8", "VF 9", "VF e34", "Lux A2.0", "Lux SA2.0", "Fadil"],
        ["Mazda"] = ["CX-5", "CX-8", "CX-30", "Mazda 3", "Mazda 2", "Mazda 6", "BT-50"],
        ["Toyota"] = ["Camry", "Vios", "Corolla Cross", "Fortuner", "Innova", "Raize", "Yaris Cross", "Veloz Cross"],
        ["Honda"] = ["City", "Civic", "CR-V", "HR-V", "BR-V", "Accord"],
        ["Hyundai"] = ["Santa Fe", "Tucson", "Creta", "Accent", "Elantra", "Custin", "Palisade", "Ioniq 5"],
        ["Kia"] = ["Seltos", "Sonet", "Carnival", "Sportage", "K3", "K5", "Carens", "Morning"],
        ["Ford"] = ["Ranger", "Everest", "Territory", "Explorer", "Transit"],
        ["Mercedes-Benz"] = ["C200", "C300", "E200", "E300", "S450", "GLC 200", "GLC 300", "GLE 450"],
        ["BMW"] = ["320i", "330i", "520i", "530i", "X3", "X5", "X7"]
    };

    private static readonly string[] RecognizedColors =
    [
        "Trắng Ngọc Trai",
        "Đen Obsidian",
        "Xanh Deep Ocean",
        "Đỏ Soul Red",
        "Trắng",
        "Đen",
        "Đỏ",
        "Xanh",
        "Bạc",
        "Xám",
        "Nâu",
        "Vàng"
    ];

    public OcrService(ILogger<OcrService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// NOT REAL OCR: this placeholder only looks for text already embedded in the file bytes
    /// (e.g. image metadata) and in the file name. A real OCR engine/service must replace it.
    /// It never invents data: when no valid license plate is found it returns null and the API
    /// answers 422 so the user types the details by hand.
    /// </summary>
    public async Task<OcrVehicleResult?> ExtractCertificateAsync(
        byte[] imageBytes,
        string fileName,
        CancellationToken ct = default)
    {
        _logger.LogInformation("Processing vehicle registration certificate OCR for file: {FileName}, size: {Size} bytes",
            fileName, imageBytes.Length);

        // Try extracting text hints if plain text / metadata is embedded (ASCII runs + UTF-8 text)
        var textContent = ExtractTextFromBytes(imageBytes);
        var combinedSource = $"{fileName} {textContent} {Encoding.UTF8.GetString(imageBytes)}";

        // 1. License Plate Extraction: must be a valid car plate, otherwise nothing was read
        var detectedPlate = ExtractLicensePlate(combinedSource);
        if (string.IsNullOrEmpty(detectedPlate) || !LicensePlateHelper.IsValid(detectedPlate))
        {
            _logger.LogInformation("No valid license plate found in certificate file {FileName}.", fileName);
            await Task.CompletedTask;
            return null;
        }

        detectedPlate = LicensePlateHelper.Format(detectedPlate);

        // 2. Brand & Model Extraction (left empty when not found - no default values)
        var (detectedBrand, detectedModel) = ExtractBrandAndModel(combinedSource);

        // 3. Color Extraction (left empty when not found)
        var detectedColor = ExtractColor(combinedSource);

        // 4. Engine & Chassis Number Extraction
        var engineNumber = ExtractEngineNumber(combinedSource);
        var chassisNumber = ExtractChassisNumber(combinedSource);

        await Task.CompletedTask;

        return new OcrVehicleResult(
            LicensePlate: detectedPlate,
            VehicleBrand: detectedBrand,
            VehicleModel: detectedModel,
            VehicleColor: detectedColor,
            EngineNumber: engineNumber,
            ChassisNumber: chassisNumber,
            RawText: textContent
        );
    }

    private static string ExtractTextFromBytes(byte[] bytes)
    {
        try
        {
            // Check if ASCII or UTF8 readable strings exist in file (e.g. metadata or OCR result)
            var sb = new StringBuilder();
            var currentAscii = new StringBuilder();

            foreach (var b in bytes)
            {
                if (b is >= 32 and <= 126)
                {
                    currentAscii.Append((char)b);
                }
                else
                {
                    if (currentAscii.Length >= 4)
                    {
                        sb.Append(currentAscii).Append(' ');
                    }
                    currentAscii.Clear();
                }
            }

            if (currentAscii.Length >= 4)
            {
                sb.Append(currentAscii);
            }

            return sb.ToString();
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string? ExtractLicensePlate(string source)
    {
        var match = Regex.Match(
            source,
            @"\b(\d{2}[A-Z]{1,2}[- ]?\d{3,5}(\.\d{2})?)\b",
            RegexOptions.IgnoreCase,
            TimeSpan.FromSeconds(2));

        return match.Success ? match.Value.Trim() : null;
    }

    private static (string? Brand, string? Model) ExtractBrandAndModel(string source)
    {
        foreach (var (brand, models) in BrandModels)
        {
            if (source.Contains(brand, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var model in models)
                {
                    if (source.Contains(model, StringComparison.OrdinalIgnoreCase))
                    {
                        return (brand, model);
                    }
                }

                // Brand found but no known model: do not guess one
                return (brand, null);
            }
        }

        return (null, null);
    }

    private static string? ExtractColor(string source)
    {
        foreach (var color in RecognizedColors)
        {
            if (source.Contains(color, StringComparison.OrdinalIgnoreCase))
            {
                return color;
            }
        }

        return null;
    }

    private static string? ExtractEngineNumber(string source)
    {
        var match = Regex.Match(source, @"(?:Số máy|Engine No\.?|Engine)[\s:]*([A-Z0-9]{6,15})", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2));
        return match.Success ? match.Groups[1].Value : null;
    }

    private static string? ExtractChassisNumber(string source)
    {
        var match = Regex.Match(source, @"(?:Số khung|Chassis No\.?|VIN)[\s:]*([A-Z0-9]{9,17})", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2));
        return match.Success ? match.Groups[1].Value : null;
    }
}
