namespace SmartParking.Parking.Application.Common.Geo;

/// <summary>
/// Tính toán khoảng cách địa lý (Haversine formula) và định dạng khoảng cách hiển thị.
/// </summary>
public static class GeoDistanceCalculator
{
    private const double EarthRadiusMeters = 6371000.0;

    /// <summary>
    /// Tính khoảng cách đại vòng tròn đường chim bay (Haversine) giữa hai toạ độ WGS84 theo mét.
    /// </summary>
    public static double CalculateDistanceMeters(double lat1, double lon1, double lat2, double lon2)
    {
        double dLat = ToRadians(lat2 - lat1);
        double dLon = ToRadians(lon2 - lon1);

        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                   Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2)) *
                   Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

        double c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return EarthRadiusMeters * c;
    }

    /// <summary>
    /// Định dạng khoảng cách theo mét hoặc km thân thiện với người dùng (ví dụ: "650 m", "1.8 km").
    /// </summary>
    public static string FormatDistance(double meters)
    {
        if (meters < 1000)
        {
            return $"{Math.Round(meters)} m";
        }

        return $"{meters / 1000.0:F1} km";
    }

    private static double ToRadians(double degrees) => degrees * Math.PI / 180.0;
}
