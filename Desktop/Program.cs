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
        Name = "FM Radio";
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }

    internal static RadioSession CreateSession() => new(new RtlTuner(), new FFmpegAudio());

    internal static IPresetStore CreateStore()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new FilePresets(Path.Combine(root, "FMRadio"));
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new Dashboard();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
