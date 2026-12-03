namespace SmartParking.Workforce.Application.Common.Geo;

/// <summary>
/// Great-circle distance between two WGS84 points (Haversine), used by the attendance location check.
/// </summary>
public static class GeoDistanceCalculator
{
    private const double EarthRadiusMeters = 6371000.0;

    /// <summary>
    /// Computes the great-circle (straight-line) distance between two WGS84 coordinates.
    /// </summary>
    /// <param name="lat1">Latitude of the first point, in degrees.</param>
    /// <param name="lon1">Longitude of the first point, in degrees.</param>
    /// <param name="lat2">Latitude of the second point, in degrees.</param>
    /// <param name="lon2">Longitude of the second point, in degrees.</param>
    /// <returns>The distance in meters.</returns>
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
    /// Converts degrees to radians.
    /// </summary>
    /// <param name="degrees">An angle in degrees.</param>
    /// <returns>The angle in radians.</returns>
    private static double ToRadians(double degrees) => degrees * Math.PI / 180.0;
}
