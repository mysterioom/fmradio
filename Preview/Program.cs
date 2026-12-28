using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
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

    var window = new Dashboard(new RadioSession(new RtlTuner(), new FFmpegAudio()), store);
    window.Show();
    window.ShowSignal(new Reception(
        "Radio Północ", "Wieczór nad morzem  •  Gdańsk",
        "PI 321A      PTY 10      TP ●      TA ○      AF 4", "", true));
    Capture("receiver");
    Click("BankKey");
    CheckText("06");
    Click("DabKey");
    CheckText("DAB+   /   BAND III");
    Capture("dab");
    Click("BankKey");
    CheckText("10");
    Click("FmKey");
    CheckText(new Fm(995).ToString());
    window.Close();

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
