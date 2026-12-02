namespace MatchingPricing.Domain.Geography;

public static class GeoDistance
{
    public static double KilometersBetween(decimal latitude1, decimal longitude1, decimal latitude2, decimal longitude2)
    {
        const double radians = Math.PI / 180;
        const double earthRadiusKm = 6371;
        var latitudeDelta = (double)(latitude2 - latitude1) * radians;
        var longitudeDelta = (double)(longitude2 - longitude1) * radians;
        var a = Math.Pow(Math.Sin(latitudeDelta / 2), 2)
            + Math.Cos((double)latitude1 * radians) * Math.Cos((double)latitude2 * radians)
            * Math.Pow(Math.Sin(longitudeDelta / 2), 2);

        return 2 * earthRadiusKm * Math.Asin(Math.Sqrt(Math.Clamp(a, 0, 1)));
    }
}
