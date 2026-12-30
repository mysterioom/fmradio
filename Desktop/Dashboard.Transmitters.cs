using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Radio.Application;
using Radio.Infrastructure;

namespace Radio.Desktop;

public sealed partial class Dashboard
{
    private async Task ShowTransmitters()
    {
        var fm = new Fm(frequency);
        var summary = new TextBlock { FontSize = 17, FontWeight = FontWeight.SemiBold };
        var results = new StackPanel { Spacing = 8 };
        var source = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap };
        var update = new Button { Content = "Update from UKE" };
        var close = new Button { Content = "Close" };
        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10, Children = { update, close }
        };
        var header = new StackPanel
        {
            Spacing = 5,
            Children =
            {
                summary,
                new TextBlock
                {
                    Text = settings.ReceiverLocation == null
                        ? "Add receiver coordinates in Settings for distance and bearing."
                        : "Sorted by RDS name match, then distance from the receiver.",
                    TextWrapping = TextWrapping.Wrap
                }
            }
        };
        var scroll = new ScrollViewer { Content = results };
        var layout = new Grid { Margin = new Thickness(16), RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto"), RowSpacing = 12 };
        foreach (var control in new Control[] { header, scroll, source, footer })
        {
            Grid.SetRow(control, layout.Children.Count);
            layout.Children.Add(control);
        }
        var dialog = new Window
        {
            Title = $"FM transmitters · Poland · {fm} MHz", Width = 570, Height = 530,
            MinWidth = 390, MinHeight = 340, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = layout
        };
        using var lifetime = new CancellationTokenSource();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        TransmitterSnapshot? snapshot = null;
        string? lastName = null;

        void Render()
        {
            if (snapshot == null) return;
            lastName = reception?.Name.Trim() ?? "";
            var matches = TransmitterMatcher.Rank(snapshot.Sites, lastName, settings.ReceiverLocation,
                DateOnly.FromDateTime(DateTime.Today));
            string ps = lastName.Length == 0 ? "waiting for PS" : lastName;
            summary.Text = $"{fm} MHz   ·   {ps}   ·   {matches.Length} possible sites";
            results.Children.Clear();
            if (matches.Length == 0)
                results.Children.Add(new TextBlock { Text = "No valid Polish permits in this edition." });
            foreach (var match in matches) results.Children.Add(CreateSiteCard(match, dialog));
        }

        async Task Load(bool refresh)
        {
            update.IsEnabled = false;
            source.Text = refresh ? "Checking UKE for a newer edition…" : "Opening local register…";
            try
            {
                if (refresh) await transmitters.Update(lifetime.Token);
                snapshot = await Task.Run(() => transmitters.Find(fm), lifetime.Token);
                if (lifetime.IsCancellationRequested) return;
                Render();
                source.Text = $"UKE · processed UKF_R permits dated {snapshot.Published:yyyy-MM-dd}, " +
                    $"retrieved {snapshot.Retrieved:yyyy-MM-dd}. ERP is authorized power. Reception is unconfirmed.";
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception error)
            {
                FileLog.Error("Could not load transmitter permits.", error);
                source.Text = "Could not load UKE data. " + error.Message;
            }
            finally
            {
                update.IsEnabled = true;
            }
        }

        timer.Tick += (_, _) =>
        {
            if (lastName != (reception?.Name.Trim() ?? "")) Render();
        };
        dialog.Opened += async (_, _) => await Load(false);
        dialog.Closed += (_, _) =>
        {
            timer.Stop();
            lifetime.Cancel();
        };
        update.Click += async (_, _) => await Load(true);
        close.Click += (_, _) => dialog.Close();
        timer.Start();
        await dialog.ShowDialog(this);
    }

    private static Control CreateSiteCard(Candidate match, Window owner)
    {
        var site = match.Station;
        var point = site.Position;
        string name = string.IsNullOrWhiteSpace(site.Programme) ? "Unnamed programme" : site.Programme;
        string evidence = match.NameMatches ? "Frequency + PS" : "Frequency only";
        string distance = match.DistanceKm is double km ? $"   ·   {km:F1} km   ·   {match.Bearing:F0}°" : "";
        string approximate = site.Datum == "WGS84" ? "" : $" (approx. · {site.Datum})";
        var map = new Button { Content = "OpenStreetMap" };
        map.Click += async (_, _) =>
        {
            var url = FormattableString.Invariant(
                $"https://www.openstreetmap.org/?mlat={point.Latitude:F6}&mlon={point.Longitude:F6}#map=14/{point.Latitude:F6}/{point.Longitude:F6}");
            try
            {
                if (!await owner.Launcher.LaunchUriAsync(new Uri(url))) map.Content = "Map unavailable";
            }
            catch (Exception error)
            {
                FileLog.Error("Could not open map.", error);
                map.Content = "Map unavailable";
            }
        };
        return new Border
        {
            Background = Brush.Parse("#25292D"), CornerRadius = new CornerRadius(6), Padding = new Thickness(12),
            Child = new StackPanel
            {
                Spacing = 5,
                Children =
                {
                    new TextBlock { Text = $"{name}  ·  {site.Site}", FontWeight = FontWeight.SemiBold,
                        Foreground = Brush.Parse("#FFC373"), TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = $"{evidence}   ·   {site.ErpKw:G29} kW ERP   ·   {site.Polarization}{distance}",
                        TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = site.Address, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = $"{point.Latitude:F5}° N   {point.Longitude:F5}° E{approximate}" },
                    map
                }
            }
        };
    }
}
