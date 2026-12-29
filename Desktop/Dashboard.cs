using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Radio.Application;
using Radio.Infrastructure;

namespace Radio.Desktop;

public sealed partial class Dashboard : Window
{
    private readonly RadioSession session;
    private readonly IPresetStore store;
    private readonly List<Programme> services = [];
    private readonly Border needle = new() { Width = 3, Height = 14, Background = Brushes.Orange };

    private bool digital;
    private int frequency = 995;
    private int channelIndex;
    private Programme? programme;
    private Reception? reception;
    private CancellationTokenSource? active;
    private bool closing;
    private bool scanning;
    private bool restart;

    private string Channel => Programme.Channels[channelIndex];
    private Station? Selected => digital ? programme : new Fm(frequency);
    private bool Recording => session.RecordingPath != null;

    // Avalonia's XAML loader needs a parameterless entry point. The preview
    // supplies an isolated store through the same dependency-injected constructor.
    public Dashboard() : this(RadioApp.CreateSession(), RadioApp.CreateStore())
    {
    }

    public Dashboard(RadioSession session, IPresetStore store)
    {
        this.session = session;
        this.store = store;
        InitializeComponent();
        CreateScale();
        CreatePresetKeys();

        VolumeDial.Stepped += AdjustVolume;
        TuningDial.Stepped += Tune;
        FmKey.Click += (_, _) => SwitchBand(false);
        DabKey.Click += (_, _) => SwitchBand(true);
        TuneKey.Click += async (_, _) => await EnterFrequency();
        Frequency.PointerPressed += async (_, _) => await EnterFrequency();
        InfoKey.Click += (_, _) => ShowDetails();
        ScanKey.Click += (_, _) => Start([Channel]);
        AutoKey.Click += (_, _) => Start(Programme.Channels);
        ListKey.Click += async (_, _) => await SelectService();
        PlayKey.Click += (_, _) => TogglePlayback();
        RecordKey.Click += async (_, _) => await ToggleRecording();
        Closing += OnClosing;

        AdjustVolume(0);
        SwitchBand(false);
    }

    private void CreateScale()
    {
        var tickColor = Brush.Parse("#9D713D");
        for (int i = 0; i <= 60; i++)
        {
            int height = i % 5 == 0 ? 10 : 5;
            var tick = new Border { Background = tickColor, Width = 1, Height = height };
            Canvas.SetLeft(tick, i * 6);
            Canvas.SetTop(tick, 13 - height);
            Scale.Children.Add(tick);
        }
        Scale.Children.Add(needle);
    }

    private void AdjustVolume(int steps)
    {
        session.Volume += steps;
        VolumeDial.Position = session.Volume / 100d;
        VolumeLabel.Text = $"VOL  {session.Volume:D2}";
    }

    private void SwitchBand(bool useDab)
    {
        digital = useDab;
        FmKey.Classes.Set("active", !digital);
        DabKey.Classes.Set("active", digital);
        FmControls.IsVisible = !digital;
        DabControls.IsVisible = digital;
        BandLabel.Text = digital ? "DAB+   /   BAND III" : "FM   /   MHz";
        RefreshDisplay();
        LoadPresets();
        RefreshControls();
    }

    private void Tune(int steps)
    {
        if (digital)
        {
            int index = Math.Clamp(channelIndex + steps, 0, Programme.Channels.Count - 1);
            if (index != channelIndex)
            {
                SelectChannel(index);
            }
        }
        else
        {
            SetFrequency(Math.Clamp(frequency + steps, Fm.Minimum, Fm.Maximum));
        }
    }

    private void SelectChannel(int index)
    {
        channelIndex = index;
        programme = services.FirstOrDefault(item => item.Channel == Channel);
        RefreshDisplay();
    }

    private void SetFrequency(int tenths)
    {
        if (Recording || frequency == tenths)
        {
            return;
        }

        frequency = tenths;
        RefreshDisplay();
        if (active != null)
        {
            // Release the USB device before opening it again on the latest frequency.
            restart = true;
            active.Cancel();
        }
    }

    private void RefreshDisplay()
    {
        reception = null;
        double fraction = digital
            ? (double)channelIndex / (Programme.Channels.Count - 1)
            : (double)(frequency - Fm.Minimum) / (Fm.Maximum - Fm.Minimum);
        TuningDial.Position = fraction;
        Canvas.SetLeft(needle, fraction * 360);
        Frequency.Text = digital ? Channel : new Fm(frequency).ToString();
        StationName.Text = digital ? programme?.Label : "";
        Mode.Text = "STANDBY";
        Message.Text = digital ? "Scan a channel or choose a service" : "Ready";
        Status.Text = digital ? $"{services.Count} services" : "87.5 – 108.0 MHz";
        RefreshPresets();
    }

    public void ShowSignal(Reception data)
    {
        reception = data;
        StationName.Text = data.Name;
        Message.Text = data.Text;
        ToolTip.SetTip(Message, data.Text);
        Status.Text = data.Status;
        Mode.Text = digital ? "DAB+" : data.Stereo ? "STEREO" : "MONO";
    }

    private void RefreshControls()
    {
        bool idle = active == null;
        bool canTune = idle || (!digital && !Recording);
        FmKey.IsEnabled = DabKey.IsEnabled = idle;
        TuneKey.IsEnabled = TuningDial.IsEnabled = canTune;
        DabControls.IsEnabled = idle;
        SaveKey.IsEnabled = ClearKey.IsEnabled = !scanning;
        PlayKey.Content = idle ? "PLAY" : "STOP";
        PlayKey.Classes.Set("active", !idle);
        RecordKey.IsEnabled = !idle && !scanning;
        RecordKey.Classes.Set("recording", Recording);
        RecordKey.Content = Recording ? "REC ON" : "REC";
        RefreshPresets();
    }

    private void TogglePlayback()
    {
        if (active == null)
        {
            Start();
            return;
        }

        restart = false;
        active.Cancel();
    }

    private async void Start(IEnumerable<string>? channels = null)
    {
        if (active != null)
        {
            return;
        }

        var station = Selected;
        if (channels == null && station == null)
        {
            await SelectService();
            return;
        }

        using var job = new CancellationTokenSource();
        active = job;
        FileLog.Info(channels == null ? $"Starting playback for {station}." : "Starting DAB scan.");
        scanning = channels != null;
        SetPresetAction(PresetAction.Recall);
        RefreshControls();
        Mode.Text = scanning ? "SCANNING" : "TUNING";
        Message.Text = "Waiting for signal…";
        try
        {
            if (channels != null)
            {
                await ScanChannels(channels, job);
            }
            else
            {
                // Capture the UI synchronization context before starting the DSP worker.
                // Discard reports queued by a previous tune or a cancelled job.
                var signal = new Progress<Reception>(data =>
                {
                    if (job == active && !job.IsCancellationRequested)
                    {
                        ShowSignal(data);
                    }
                });
                await Task.Run(() => session.Play(station!, signal, job.Token));
            }
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested)
        {
            FileLog.Info("Playback or scan was cancelled.");
            Message.Text = "Stopped";
        }
        catch (Exception error)
        {
            ShowError(error);
        }
        finally
        {
            active = null;
            scanning = false;
            session.RecordingPath = null;
            Mode.Text = "STANDBY";
            RefreshControls();
            if (closing)
            {
                Close();
            }
            else if (restart)
            {
                restart = false;
                // Rotary controls can emit several detents in one gesture. Let
                // those events settle before reopening the USB device at the final frequency.
                await Task.Delay(TimeSpan.FromMilliseconds(250));
                if (active == null && !closing)
                {
                    FileLog.Info($"Retuning FM receiver to {frequency / 10m:F1} MHz.");
                    Start();
                }
            }
        }
    }

    private async Task ScanChannels(IEnumerable<string> channels, CancellationTokenSource job)
    {
        services.Clear();
        programme = null;
        StationName.Text = "";
        var progress = new Progress<string>(channel =>
        {
            if (job == active)
            {
                Frequency.Text = channel;
                Message.Text = $"Scanning {channel}…";
            }
        });
        var found = new Progress<IReadOnlyList<Programme>>(items =>
        {
            if (job == active)
            {
                services.AddRange(items);
                Status.Text = $"{services.Count} services";
            }
        });

        try
        {
            await Task.Run(() => session.Scan(channels, progress, found, job.Token));
        }
        finally
        {
            // Keep partial results when the user stops a full-band sweep.
            if (services.Count > 0)
            {
                SelectProgramme(services[0]);
            }
            else
            {
                RefreshDisplay();
            }
        }

        Message.Text = services.Count == 0 ? "No services found" : "Press LIST to select a service";
    }

    private async Task ToggleRecording()
    {
        if (Recording)
        {
            session.RecordingPath = null;
            RefreshControls();
            return;
        }

        var job = active;
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new()
            {
                Title = "Record AAC",
                SuggestedFileName = $"Radio-{DateTime.Now:yyyyMMdd-HHmmss}.aac",
                DefaultExtension = "aac",
                FileTypeChoices = [new("AAC") { Patterns = ["*.aac"] }]
            });

            if (job == null || job != active || file?.TryGetLocalPath() is not string path)
            {
                return;
            }

            if (!path.EndsWith(".aac", StringComparison.OrdinalIgnoreCase))
            {
                path += ".aac";
            }

            if (File.Exists(path))
            {
                throw new IOException("Choose a new file name.");
            }

            session.RecordingPath = path;
            RefreshControls();
        }
        catch (Exception error)
        {
            ShowError(error);
        }
    }

    private void ShowError(Exception error)
    {
        FileLog.Error("Radio operation failed.", error);
        Message.Text = error.Message;
        ToolTip.SetTip(Message, error.Message);
    }

    private void OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (active != null)
        {
            // Keep the UI loop alive until FFmpeg has flushed the last AAC frame.
            closing = true;
            args.Cancel = true;
            active.Cancel();
        }
    }
}
