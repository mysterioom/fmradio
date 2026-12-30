using System.Globalization;
using Avalonia.Controls;
using Avalonia.Media;

namespace Radio.Desktop;

internal sealed class LocationEditor : StackPanel
{
    private readonly TextBox latitude = new() { Watermark = "Latitude (e.g. 52.23)" };
    private readonly TextBox longitude = new() { Watermark = "Longitude (e.g. 21.01)" };
    private readonly TextBlock error = new() { Foreground = Brushes.Salmon, IsVisible = false };

    public LocationEditor(Coordinates? location)
    {
        Spacing = 6;
        latitude.Text = location?.Latitude.ToString(CultureInfo.CurrentCulture);
        longitude.Text = location?.Longitude.ToString(CultureInfo.CurrentCulture);
        Children.Add(new TextBlock { Text = "Receiver location · optional, stored locally" });
        Children.Add(latitude);
        Children.Add(longitude);
        error.Text = "Enter valid latitude and longitude or clear both.";
        error.TextWrapping = TextWrapping.Wrap;
        Children.Add(error);
    }

    public bool TryRead(out Coordinates? result)
    {
        result = null;
        error.IsVisible = false;
        if (string.IsNullOrWhiteSpace(latitude.Text) && string.IsNullOrWhiteSpace(longitude.Text)) return true;

        if (Parse(latitude.Text, out double lat) && Parse(longitude.Text, out double lon)
            && Coordinates.IsValid(lat, lon))
        {
            result = new Coordinates(lat, lon);
            return true;
        }

        error.IsVisible = true;
        return false;
    }

    private static bool Parse(string? input, out double value) =>
        double.TryParse(input?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
