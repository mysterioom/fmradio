using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.VisualBasic.FileIO;

namespace Radio.Infrastructure;

internal static class UkePermits
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    public static IEnumerable<(int Frequency, Transmitter Site)> Read(Stream stream)
    {
        using var parser = new TextFieldParser(stream);
        parser.SetDelimiters(";");
        var headers = parser.ReadFields() ?? throw new InvalidDataException("Missing UKE headers.");
        var columns = headers.Select((name, index) => (name, index))
            .Where(item => item.name.Length > 0).ToDictionary(item => item.name, item => item.index);

        while (!parser.EndOfData)
        {
            var fields = parser.ReadFields() ?? throw new InvalidDataException("Missing UKE record.");
            string Field(string key) => fields[columns[key]];
            if (Field("Status") == "Uchylenie") continue;

            decimal frequency = decimal.Parse(Field("F [MHz]"), Polish) * 10;
            if (frequency != decimal.Truncate(frequency)) throw new InvalidDataException("Unexpected FM raster.");
            var fm = new Fm((int)frequency);
            var position = new Coordinates(Angle(Field("Sz. geogr.")), Angle(Field("Dł. geogr.")));
            if (!Coordinates.IsValid(position.Latitude, position.Longitude))
                throw new InvalidDataException("Invalid UKE coordinates.");

            yield return (fm.Tenths, new Transmitter(Field("Program"), Field("Nazwa stacji"),
                Field("Lokalizacja stacji"), position, Field("Układ wsp."), decimal.Parse(Field("ERP[kW]"), Polish),
                Field("Pol."), DateOnly.ParseExact(Field("Ważny od"), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                DateOnly.ParseExact(Field("Ważny do"), "yyyy-MM-dd", CultureInfo.InvariantCulture)));
        }
    }

    private static double Angle(string value)
    {
        // UKF_R uses E as a separator even in the latitude column.
        var parts = Regex.Match(value, "^([0-9]{2})[EN]([0-5][0-9])'([0-5][0-9])\"$");
        if (!parts.Success) throw new InvalidDataException($"Invalid UKE coordinate: {value}");
        return int.Parse(parts.Groups[1].Value) + int.Parse(parts.Groups[2].Value) / 60d
            + int.Parse(parts.Groups[3].Value) / 3600d;
    }
}
