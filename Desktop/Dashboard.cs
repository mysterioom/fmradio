using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Radio.Application;
using Radio.Infrastructure;
using System.Threading.Channels;

namespace Radio.Desktop;

public sealed partial class Dashboard : Window
{
    private readonly RadioSession session;
    private readonly ITransmitterDirectory transmitters;
    private readonly IPresetStore store;
    private readonly IRadioSettingsStore settingsStore;
    private readonly RadioSettings settings;
    private readonly List<Programme> services = [];
    private readonly Border needle = new() { Width = 3, Height = 14, Background = Brushes.Orange };

    private bool digital;
    private int frequency;
    private int channelIndex;
    private Programme? programme;
    private Reception? reception;
    private CancellationTokenSource? active;
    private bool closing;
    private bool scanning;
    private Channel<Station>? retunes;

    private string Channel => Programme.Channels[channelIndex];
    private Station? Selected => digital ? programme : new Fm(frequency);
    private bool Recording => session.RecordingPath != null;

    // Avalonia's XAML loader needs a parameterless entry point. The preview
    // supplies an isolated store through the same dependency-injected constructor.
    public Dashboard() : this(RadioApp.CreateSession(), RadioApp.CreateStore())
    {
    }

    public Dashboard(RadioSession session, IPresetStore store, IRadioSettingsStore? settingsStore = null,
        ITransmitterDirectory? transmitters = null)
    {
        this.session = session;
        this.transmitters = transmitters ?? RadioApp.CreateDirectory();
        this.store = store;
        this.settingsStore = settingsStore ?? store as IRadioSettingsStore
            ?? throw new ArgumentException("A settings store is required.", nameof(settingsStore));
        settings = this.settingsStore.LoadSettings();
        frequency = Math.Clamp(settings.FmTenths, Fm.Minimum, Fm.Maximum);
        channelIndex = Math.Max(0, Programme.Channels.IndexOf(settings.DabChannel));
        if (settings.Digital && !string.IsNullOrWhiteSpace(settings.DabServiceId))
        {
            programme = new Programme(settings.DabChannel, settings.DabServiceId, settings.DabServiceId);
            services.Add(programme);
        }
        if (!Receiver.SupportedInputRates.Contains(settings.SampleRate))
        {
            settings.SampleRate = 1_140_000;
        }
        session.SampleRate = settings.SampleRate;
        session.OutputDevice = settings.OutputDevice;
        InitializeComponent();
        CreateScale();
        CreatePresetKeys();

        ConfigureAudioControls();
        FmKey.Click += (_, _) => SwitchBand(false);
        DabKey.Click += (_, _) => SwitchBand(true);
        TxKey.Click += async (_, _) => await ShowTransmitters();
        InfoKey.Click += (_, _) => ShowDetails();
        if (OperatingSystem.IsMacOS())
        {
            SettingsKey.IsVisible = false;
            FmControls.ColumnDefinitions = new ColumnDefinitions("*,*");
        }
        SettingsKey.Click += async (_, _) => await ShowSettings();
        ScanKey.Click += (_, _) => Start([Channel]);
        AutoKey.Click += (_, _) => Start(Programme.Channels);
        ListKey.Click += async (_, _) => await SelectService();
        PlayKey.Click += (_, _) => TogglePlayback();
        RecordKey.Click += async (_, _) => await ToggleRecording();
        Closing += OnClosing;

        SwitchBand(settings.Digital);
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

    private void SwitchBand(bool useDab)
    {
        digital = useDab;
        settings.Digital = useDab;
        PersistSettings();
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
        settings.DabChannel = Channel;
        PersistSettings();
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
        settings.FmTenths = tenths;
        PersistSettings();
        RefreshDisplay();
        if (active != null && !digital)
        {
            // Keep the audio backend alive and retune only the RTL-SDR input.
            retunes?.Writer.TryWrite(new Fm(tenths));
        }
    }

    private void RefreshDisplay()
    {
        reception = null;
        double fraction = digital
            ? (double)channelIndex / (Programme.Channels.Count - 1)
            : (double)(frequency - Fm.Minimum) / (Fm.Maximum - Fm.Minimum);
        RefreshTuning();
        Canvas.SetLeft(needle, fraction * 360);
        StationName.Text = digital ? programme?.Label ?? "DAB+" : "FM Radio";
        Mode.Text = "STANDBY";
        Message.Text = digital ? "Scan a channel or choose a service" : "Ready";
        Status.Text = digital ? $"{services.Count} services" : "87.5 – 108.0 MHz";
        RefreshPresets();
    }

    public void ShowSignal(Reception data)
    {
        reception = data;
        StationName.Text = string.IsNullOrWhiteSpace(data.Name) ? Selected?.ToString() : data.Name;
        Message.Text = data.Text;
        ToolTip.SetTip(Message, data.Text);
        Status.Text = data.Status;
        Mode.Text = digital ? "DAB+" : data.Stereo ? "STEREO" : "MONO";
    }

    private void RefreshControls()
    {
        bool idle = active == null;
        FmKey.IsEnabled = DabKey.IsEnabled = idle;
        RefreshTuning();
        SettingsKey.IsEnabled = idle;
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

        retunes?.Writer.TryComplete();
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
        retunes = channels == null && !digital ? System.Threading.Channels.Channel.CreateUnbounded<Station>() : null;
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
                    if (job == active && !job.IsCancellationRequested &&
                        (data.FmTenths == null || data.FmTenths == frequency))
                    {
                        ShowSignal(data);
                    }
                });
                await Task.Run(() => session.Play(station!, retunes?.Reader, signal, job.Token));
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
            retunes?.Writer.TryComplete();
            retunes = null;
            scanning = false;
            session.RecordingPath = null;
            Mode.Text = "STANDBY";
            RefreshControls();
            if (closing)
            {
                Close();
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
                StationName.Text = $"Scanning {channel}";
                Message.Text = "Searching for services…";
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

    private void PersistSettings()
    {
        try
        {
            settingsStore.SaveSettings(settings);
        }
        catch (Exception error)
        {
            FileLog.Error("Could not save radio settings.", error);
        }
    }

    private bool settingsOpen;

    internal async Task ShowSettings()
    {
        if (settingsOpen || closing) return;
        settingsOpen = true;
        try
        {
            await EditSettings();
        }
        catch (Exception error)
        {
            ShowError(error);
        }
        finally
        {
            settingsOpen = false;
        }
    }

    private async Task EditSettings()
    {
        if (active != null)
        {
            Message.Text = "Stop playback before changing audio settings.";
            return;
        }

        var rates = new ComboBox
        {
            ItemsSource = Receiver.SupportedInputRates,
            SelectedItem = session.SampleRate
        };
        string[] outputs = ["Default system output", .. FFmpegAudio.ListOutputs()];
        var device = new ComboBox
        {
            ItemsSource = outputs,
            SelectedIndex = Math.Max(0, Array.IndexOf(outputs, session.OutputDevice)),
            MaxWidth = 308
        };
        var location = new LocationEditor(settings.ReceiverLocation);
        var panel = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = "RTL-SDR sample rate" }, rates,
                new TextBlock { Text = "Audio output device" }, device, location
            }
        };

        var save = new Button { Content = "Apply" };
        var dialog = new Window
        {
            Title = "Radio settings",
            Width = 340,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel { Margin = new Thickness(14), Spacing = 12, Children = { panel, save } }
        };
        save.Click += (_, _) =>
        {
            if (location.TryRead(out var point))
            {
                settings.ReceiverLocation = point;
                dialog.Close(true);
            }
        };
        if (!await dialog.ShowDialog<bool>(this)) return;

        if (rates.SelectedItem is int sampleRate)
        {
            session.SampleRate = sampleRate;
            settings.SampleRate = sampleRate;
        }
        session.OutputDevice = device.SelectedIndex > 0 ? outputs[device.SelectedIndex] : "";
        settings.OutputDevice = session.OutputDevice;
        PersistSettings();
        Message.Text = $"Audio settings saved · {settings.SampleRate / 1000} kHz";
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
