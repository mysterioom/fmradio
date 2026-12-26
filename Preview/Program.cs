using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Avalonia.Threading;
using Avalonia.Headless;
using Radio;
using Radio.Application;
using Radio.Desktop;
using Radio.Infrastructure;

AppBuilder.Configure<RadioApp>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions
{ UseHeadlessDrawing = false }).SetupWithoutStarting();
var folder = Directory.CreateTempSubdirectory();
try
{
    var store = new FilePresets(folder.FullName);
    var bank = new Presets(false);
    int[] presets = [885, 913, 946, 978, 995, 1012, 1035, 1057];
    for (int i = 0; i < presets.Length; i++) bank[i] = new Fm(presets[i]);
    store.Save(bank);
    var window = new Dashboard(new RadioSession(new RtlTuner(), new FFmpegAudio()), store);
    var favorites = new Presets(true);
    favorites[0] = new Programme("11B", "0x1130", "Radio Północ");
    favorites[1] = new Programme("12C", "0x1012", "Kultura");
    store.Save(favorites);
    window.Show();
    window.ShowSignal(new("Radio Północ", "Wieczór nad morzem  •  Gdańsk", "PI 321A      PTY 10      TP ●      TA ○      AF 4", "", true));
    using var frame = window.CaptureRenderedFrame()!;
    frame.Save("docs/receiver.png");
    void Click(string caption)
    {
        var key = window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, caption));
        key.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }
    Click("DAB+");
    using var dabFrame = window.CaptureRenderedFrame()!;
    dabFrame.Save("docs/dab.png");
    if (!window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "DAB+    /    FAVORITES"))
        throw new Exception("DAB+ screen did not open.");
    Click("FM");
    window.Close();
}
finally { folder.Delete(true); }
