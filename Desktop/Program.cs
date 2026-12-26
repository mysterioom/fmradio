using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Radio.Application;
using Radio.Infrastructure;

namespace Radio.Desktop;

public sealed class RadioApp : Avalonia.Application
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<RadioApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);

    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FMRadio");
            desktop.MainWindow = new Dashboard(new RadioSession(new RtlTuner(), new FFmpegAudio()), new FilePresets(folder));
        }
        base.OnFrameworkInitializationCompleted();
    }
}
