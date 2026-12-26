using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Radio.Application;

namespace Radio.Desktop;

public sealed class Dashboard : Window
{
    static readonly IBrush Amber = Brush.Parse("#FFBD60"), Muted = Brush.Parse("#A4B3BE"),
        Panel = Brush.Parse("#242E38"), Ink = Brush.Parse("#10161D");
    readonly RadioSession session;
    readonly IPresetStore store;
    readonly TextBlock name = Text("", 29), message = Text("", 16), status = Text("", 13, Amber),
        mode = Text("", 13, Amber), info = Text("", 13, Muted), heading = Text("", 13, Muted);
    readonly NumericUpDown frequency = new()
    {
        Minimum = 87.5m,
        Maximum = 108m,
        Increment = .1m,
        Value = 99.5m,
        FormatString = "F1",
        Width = 179,
        FontSize = 39,
        Foreground = Amber,
        Height = 72
    };
    readonly ComboBox channel = new() { ItemsSource = Programme.Channels, SelectedIndex = 0, Width = 95 };
    readonly ComboBox service = new() { Width = 296, PlaceholderText = "Select a service" };
    readonly List<Programme> results = [];
    readonly StackPanel memory = new() { Spacing = 7 };
    readonly Button fm = Key("FM", 84), dab = Key("DAB+", 84), play = Key("▶   PLAY", 116),
        record = Key("●   REC", 106), save = Key("SAVE", 84), remove = Key("CLEAR", 84);
    readonly StackPanel analog, digital;
    readonly Button detail = Key("RDS INFO", 124);
    CancellationTokenSource? active;
    bool isDigital, closing;
    Presets bank = new(false);
    Button? edit;
    Station? Selected => isDigital ? service.SelectedItem as Programme :
        frequency.Value is decimal value ? new Fm((int)Math.Round(value * 10)) : null;

    static TextBlock Text(string text, int size, IBrush? color = null) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = color ?? Brushes.WhiteSmoke,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };
    static Button Key(string label, int width) => new()
    {
        Content = label,
        Width = width,
        Height = 42,
        Background = Panel,
        CornerRadius = new(6),
        HorizontalContentAlignment = HorizontalAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center,
        FontWeight = FontWeight.SemiBold
    };
    static StackPanel Row(params Control[] items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        row.Children.AddRange(items);
        return row;
    }
    static Control Expand(Control control, double width) { control.Width = width; return control; }

    public Dashboard(RadioSession session, IPresetStore store)
    {
        this.session = session;
        this.store = store;
        Title = "FM Radio";
        Width = 784; Height = 625; CanResize = false;
        Background = Ink;
        var scan = Key("SCAN", 104);
        var all = Key("AUTO SCAN", 152);
        analog = Row(frequency, Text("MHz", 18, Amber));
        digital = Row(channel, scan, all, service);
        var volume = new Slider { Minimum = 0, Maximum = 100, Value = session.Volume, Width = 204, VerticalAlignment = VerticalAlignment.Center };
        volume.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) session.Volume = (int)volume.Value; };

        detail.Click += (_, _) => new Window
        {
            Title = "RDS",
            Width = 600,
            Height = 440,
            Content = new TextBox { Text = info.Text, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap }
        }.Show(this);
        var display = new StackPanel { Spacing = 8 };
        display.Children.Add(Row(Expand(analog, 270), Expand(name, 406)));
        display.Children.Add(digital);
        display.Children.Add(message);
        display.Children.Add(status);
        var body = new StackPanel { Margin = new Thickness(25, 20), Spacing = 16 };
        body.Children.Add(Row(Expand(Text("◉    FM RADIO", 21), 350), Expand(mode, 180), fm, dab));
        body.Children.Add(new Border
        {
            Background = Brush.Parse("#18232C"),
            Padding = new(20, 14),
            CornerRadius = new(10),
            Height = 165,
            Child = display
        });
        body.Children.Add(Row(play, record, Expand(Text("     VOL", 13, Muted), 62), volume, Expand(new Border(), 72), detail));
        body.Children.Add(Row(Expand(heading, 546), save, remove));
        body.Children.Add(memory);
        Content = body;
        fm.Click += (_, _) => Switch(false);
        dab.Click += (_, _) => Switch(true);
        scan.Click += (_, _) => Run([(string)channel.SelectedItem!]);
        all.Click += (_, _) => Run(Programme.Channels);
        play.Click += (_, _) => { if (active != null) active.Cancel(); else Run(null); };
        record.Click += async (_, _) =>
        {
            try { await Record(); }
            catch (Exception ex) { message.Text = ex.Message; }
        };
        save.Click += (_, _) => Edit(save);
        remove.Click += (_, _) => Edit(remove);
        frequency.ValueChanged += (_, _) => DrawKeys();
        service.SelectionChanged += (_, _) => { name.Text = Selected?.ToString(); DrawKeys(); };
        Closing += (_, e) => { if (active != null) { e.Cancel = true; closing = true; active.Cancel(); } };
        Switch(false);
        Busy(false, false);
    }

    void Switch(bool digitalBand)
    {
        isDigital = digitalBand;
        fm.Background = isDigital ? Panel : Amber; fm.Foreground = isDigital ? Brushes.White : Ink;
        dab.Background = isDigital ? Amber : Panel; dab.Foreground = isDigital ? Ink : Brushes.White;
        analog.IsVisible = !isDigital;
        digital.IsVisible = isDigital;
        name.IsVisible = !isDigital;
        detail.IsVisible = !isDigital;
        name.Text = "Ready";
        mode.Text = "STANDBY";
        status.Text = isDigital ? "BAND III    /    5A – 13F" : "87.5 – 108.0 MHz     /     RDS";
        message.Text = isDigital ? "Choose a channel and scan, or scan the full band." : "Tune a frequency and press Play.";
        info.Text = "";
        try { bank = store.Load(isDigital); }
        catch (Exception ex) { bank = new(isDigital); message.Text = ex.Message; }
        Edit(null);
    }

    void Edit(Button? button)
    {
        edit = edit == button ? null : button;
        heading.Text = edit == null ? (isDigital ? "DAB+    /    FAVORITES" : "FM    /    PRESETS") :
            edit == save ? "Select a slot to save the current station" : "Select a slot to clear";
        save.Foreground = edit == save ? Amber : Brushes.White;
        remove.Foreground = edit == remove ? Amber : Brushes.White;
        DrawKeys();
    }

    void DrawKeys()
    {
        memory.Children.Clear();
        int columns = isDigital ? 3 : 5;
        for (int i = 0; i < bank.Count; i += columns)
        {
            var row = Row();
            for (int j = i; j < Math.Min(i + columns, bank.Count); j++)
            {
                int slot = j;
                var text = Text(bank[j]?.ToString() ?? "—", 14, bank[j] != null && bank[j] == Selected ? Amber : Brushes.WhiteSmoke);
                text.Width = isDigital ? 178 : 75;
                var key = Key("", isDigital ? 237 : 138);
                key.Content = Row(Text($"{j + 1:00}", 11, Muted), text);
                key.IsEnabled = edit != null || active == null;
                if (bank[j] == null && edit == null) key.Opacity = .55;
                ToolTip.SetTip(key, bank[j]?.ToString() ?? "Empty");
                key.Click += (_, _) => UseSlot(slot);
                row.Children.Add(key);
            }
            memory.Children.Add(row);
        }
    }

    void UseSlot(int index)
    {
        if (edit != null)
        {
            var old = bank[index];
            if (edit == save && Selected == null) { message.Text = "Select a station first."; return; }
            bank[index] = edit == save ? Selected : null;
            try { store.Save(bank); }
            catch (Exception ex) { bank[index] = old; message.Text = ex.Message; }
            Edit(null);
            return;
        }
        if (bank[index] == null) return;
        if (bank[index] is Fm tuning) frequency.Value = tuning.Tenths / 10m;
        if (bank[index] is Programme p)
        {
            channel.SelectedItem = p.Channel;
            AddServices([p]);
            service.SelectedItem = p;
        }
        Run(null);
    }

    void AddServices(IReadOnlyList<Programme> list)
    {
        if (list.Count == 0) return;
        var previous = service.SelectedItem;
        foreach (var p in list) if (!results.Contains(p)) results.Add(p);
        service.ItemsSource = results.ToArray();
        service.SelectedItem = previous ?? results[0];
    }

    public void ShowSignal(Reception data)
    {
        name.Text = string.IsNullOrEmpty(data.Name) ? "FM" : data.Name;
        message.Text = data.Text;
        status.Text = data.Status;
        info.Text = data.Details;
        mode.Text = isDigital ? "DAB+" : data.Stereo ? "STEREO" : "MONO";
    }

    void Busy(bool busy, bool scanning)
    {
        fm.IsEnabled = dab.IsEnabled = analog.IsEnabled = digital.IsEnabled = !busy;
        play.Content = busy ? "■   STOP" : "▶   PLAY";
        play.Background = busy ? Amber : Panel;
        play.Foreground = busy ? Ink : Brushes.White;
        record.IsEnabled = busy && !scanning;
        DrawKeys();
    }

    async void Run(IEnumerable<string>? channels)
    {
        if (active != null) return;
        var station = Selected;
        if (channels == null && station == null) { message.Text = "Select a station first."; return; }
        using var job = new CancellationTokenSource();
        active = job;
        Edit(null);
        Busy(true, channels != null);
        mode.Text = channels == null ? "TUNING" : "SCANNING";
        message.Text = "Waiting for signal…";
        status.Text = channels == null ? station?.ToString() : "Band III";
        try
        {
            if (channels != null)
            {
                results.Clear(); service.ItemsSource = null;
                var progress = new Progress<string>(c => { if (active == job) message.Text = $"Scanning {c}    ·    {results.Count} services"; });
                var found = new Progress<IReadOnlyList<Programme>>(r => { if (active == job) AddServices(r); });
                await Task.Run(() => session.Scan(channels, progress, found, job.Token));
                message.Text = $"{results.Count} services found";
            }
            else
            {
                var signal = new Progress<Reception>(r => { if (active == job) ShowSignal(r); });
                await Task.Run(() => session.Play(station!, signal, job.Token));
            }
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested) { message.Text = "Stopped"; }
        catch (Exception ex) { message.Text = ex.Message; ToolTip.SetTip(message, ex.Message); }
        finally
        {
            active = null; session.RecordingPath = null;
            record.Content = "●   REC"; record.Foreground = Brushes.White;
            mode.Text = "STANDBY";
            Busy(false, false);
            if (closing) Close();
        }
    }

    async Task Record()
    {
        var job = active;
        if (job == null) return;
        if (session.RecordingPath != null)
        {
            session.RecordingPath = null; record.Content = "●   REC"; record.Foreground = Brushes.White;
            return;
        }
        var file = await StorageProvider.SaveFilePickerAsync(new()
        {
            Title = "Record AAC",
            SuggestedFileName = $"Radio-{DateTime.Now:yyyyMMdd-HHmmss}.aac",
            DefaultExtension = "aac",
            FileTypeChoices = [new("AAC") { Patterns = ["*.aac"] }]
        });
        if (active != job || file?.TryGetLocalPath() is not string path) return;
        if (!path.EndsWith(".aac", StringComparison.OrdinalIgnoreCase)) path += ".aac";
        if (File.Exists(path)) { status.Text = "Choose a new file name."; return; }
        session.RecordingPath = path; record.Content = "■   REC"; record.Foreground = Brushes.Salmon;
    }
}
