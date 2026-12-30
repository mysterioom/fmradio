using System.Text;
using static System.Math;

namespace Radio;

public sealed record Coordinates(double Latitude, double Longitude)
{
    public static bool IsValid(double latitude, double longitude) =>
        latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180;

    public (double Kilometres, double Bearing) DirectionTo(Coordinates destination)
    {
        const double radians = PI / 180;
        double from = Latitude * radians;
        double to = destination.Latitude * radians;
        double delta = (destination.Longitude - Longitude) * radians;
        double a = Pow(Sin((to - from) / 2), 2) + Cos(from) * Cos(to) * Pow(Sin(delta / 2), 2);
        double bearing = Atan2(Sin(delta) * Cos(to), Cos(from) * Sin(to) - Sin(from) * Cos(to) * Cos(delta));
        return (12742 * Asin(Sqrt(Clamp(a, 0, 1))), (bearing / radians + 360) % 360);
    }
}

public sealed record Transmitter(string Programme, string Site, string Address, Coordinates Position,
    string Datum, decimal ErpKw, string Polarization, DateOnly From, DateOnly Until);

public sealed record Candidate(Transmitter Station, bool NameMatches, double? DistanceKm, double? Bearing);

public static class TransmitterMatcher
{
    // PS can scroll or contain advertising. A non-match never excludes a site.
    public static Candidate[] Rank(IEnumerable<Transmitter> stations, string? ps, Coordinates? receiver, DateOnly date)
    {
        string name = Normalize(ps ?? "");
        return stations.Where(site => site.From <= date && site.Until >= date)
            .Select(site =>
            {
                var direction = receiver?.DirectionTo(site.Position);
                bool match = name.Length >= 3 && name == Normalize(site.Programme);
                return new Candidate(site, match, direction?.Kilometres, direction?.Bearing);
            })
            .OrderByDescending(item => item.NameMatches)
            .ThenBy(item => item.DistanceKm)
            .ThenBy(item => item.Station.Programme, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string Normalize(string value)
    {
        string text = value.ToUpperInvariant().Replace('Ł', 'L').Normalize(NormalizationForm.FormD);
        var key = new string(text.Where(char.IsLetterOrDigit).ToArray());
        return key.StartsWith("RADIO", StringComparison.Ordinal) ? key[5..] : key;
    }
}
