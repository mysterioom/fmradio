using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Radio;
using Radio.Application;
using Radio.Desktop;
using Radio.Infrastructure;

AppBuilder.Configure<RadioApp>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .SetupWithoutStarting();

Directory.CreateDirectory("docs");
var folder = Directory.CreateTempSubdirectory();
try
{
    var store = new FilePresets(folder.FullName);
    var fm = new Presets(false);
    int[] presets = [885, 913, 946, 978, 995, 1012, 1035, 1057];
    for (int i = 0; i < presets.Length; i++)
    {
        fm[i] = new Fm(presets[i]);
    }

    var favorites = new Presets(true);
    favorites[0] = new Programme("11B", "0x1130", "Północ");
    favorites[1] = new Programme("12C", "0x1012", "Kultura");
    store.Save(fm);
    store.Save(favorites);

    var session = new RadioSession(new RtlTuner(), new FFmpegAudio());
    var directory = new UkeDirectory(folder.FullName);
    store.SaveSettings(new RadioSettings { ReceiverLocation = new Coordinates(50.95, 18.21) });
    var window = new Dashboard(session, store, transmitters: directory);
    window.Show();
    window.ShowSignal(new Reception(
        "Radio Północ", "Wieczór nad morzem  •  Gdańsk",
        "PI 321A      PTY 10      TP ●      TA ○      AF 4", "", true));
    Capture("receiver");
    window.ShowSignal(new Reception("RMF FM", "", "", "", true));
    Click("TxKey");
    var tx = window.OwnedWindows.Single();
    bool Loaded() => tx.GetVisualDescendants().OfType<TextBlock>()
        .Any(label => label.Text?.Contains("UKF_R") == true);
    for (int attempt = 0; attempt < 500 && !Loaded(); attempt++)
    {
        Thread.Sleep(10);
        Dispatcher.UIThread.RunJobs();
    }
    Check(Loaded(), "Offline transmitter dialog");
    using (var frame = tx.CaptureRenderedFrame()!)
    {
        frame.Save("docs/transmitters.png");
    }
    tx.Close();
    Dispatcher.UIThread.RunJobs();
    Click("BankKey");
    CheckText("06");
    Click("DabKey");
    CheckText("DAB+   /   BAND III");
    Capture("dab");
    Click("BankKey");
    CheckText("10");
    Click("FmKey");
    var input = window.FindControl<TextBox>("Frequency")!;
    var slider = window.FindControl<Slider>("VolumeSlider")!;
    var picker = window.FindControl<ComboBox>("ChannelPicker")!;

    CheckFrequency(995);
    slider.Value = 37;
    Click("MuteKey");
    Check(session.Volume == 0 && slider.Value == 37, "mute preserves volume");
    Click("MuteKey");
    Check(session.Volume == 37, "unmute restores volume");
    Click("NextKey");
    CheckFrequency(996);
    Click("PreviousKey");
    CheckFrequency(995);

    input.Focus();
    input.Text = "101,7";
    Press(PhysicalKey.Enter);
    CheckFrequency(1017);
    Press(PhysicalKey.ArrowDown);
    CheckFrequency(1016);
    input.Text = "109";
    Press(PhysicalKey.Enter);
    CheckFrequency(1016);
    input.Text = "87.5";
    Press(PhysicalKey.Enter);
    CheckFrequency(875);
    Check(!window.FindControl<Button>("PreviousKey")!.IsEnabled, "lower FM limit");

    Click("DabKey");
    picker.SelectedIndex = 5;
    Click("NextKey");
    Check(store.LoadSettings().DabChannel == Programme.Channels[6], "DAB channel selection");
    Click("FmKey");
    CheckFrequency(875);
    window.Close();

    void CheckFrequency(int tenths) =>
        Check(input.Text == new Fm(tenths).ToString() && store.LoadSettings().FmTenths == tenths,
            $"FM tuning to {tenths} tenths");

    static void Check(bool success, string description)
    {
        if (!success) throw new InvalidOperationException(description);
        Console.WriteLine($"PASS {description}");
    }

    void Press(PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    void Click(string name)
    {
        var key = window.FindControl<Button>(name)!;
        key.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    void CheckText(string text)
    {
        if (!window.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text == text))
        {
            throw new InvalidOperationException($"Missing display text: {text}");
        }
    }

    void Capture(string name)
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame()!;
        frame.Save($"docs/{name}.png");
    }
}
finally
{
    folder.Delete(true);
}
